using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     A track's stems, mixed into the track's own audio (docs/stems.md, "Playback" and "Dub channels").
    ///     <para>
    ///         A DSP on the track's file decode stream (under its reverse and tempo streams) replaces each block of
    ///         the original with original × gain + Σ stem × gain, reading each stem at the same position. Everything
    ///         the engine does to the track after that (tempo, fades, power down, the high-pass, the mixer, the
    ///         track FX send) applies to the stems too, and no caller needs to know about them.
    ///     </para>
    ///     <para>
    ///         The dub channels (<see cref="Channels" />: vocals, drums, bass and other for a split track; vocals and
    ///         the instrumental otherwise) are each on or dropped out. What plays:
    ///         <list type="bullet">
    ///             <item>every channel on: the original;</item>
    ///             <item>a split track with only the vocals dropped out: the instrumental stem;</item>
    ///             <item>anything else: the channels that are on, each from its own stem.</item>
    ///         </list>
    ///         Sends don't change what plays: they read their stems on top, into the dub delay and dub reverb buses
    ///         (<see cref="StemSend" />), so the dry sound stays the original while every channel is on.
    ///     </para>
    ///     <para>
    ///         The original stays the master. The DSP works out each block's position from the decode stream and
    ///         re-seeks the stems whenever it isn't where they left off, so every jump (seek, fade loop, skip,
    ///         raw loop) is followed. With every channel on and nothing sent, once the ramps are done, the DSP leaves
    ///         the block untouched and doesn't read the stems at all.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread. It takes no locks: the controls are single fields
    ///         written by StemPlayer and read by the DSP; everything else is only touched by the DSP. Changes take
    ///         effect within one decode block (about 46 ms) plus the output buffer.
    ///     </para>
    /// </summary>
    internal sealed class StemSet : IDisposable
    {
        /// <summary>How long dropping a channel out or in takes with the buttons (or MIDI): quick, but a fade, not a click.</summary>
        public const double RampSeconds = 0.05;

        /// <summary>How long a channel takes to drop out or come back during a throw: quick, but not a click.</summary>
        public const double ThrowRampSeconds = 0.02;

        /// <summary>How long opening or closing a delay send takes.</summary>
        public const double SendRampSeconds = 0.015;

        /// <summary>How long a reverb send takes to move from nothing to full (smooths the slider).</summary>
        public const double ReverbRampSeconds = 0.05;

        private readonly int _source;
        private readonly int _channels;
        private readonly int _frameBytes;
        private readonly Stem[] _stems;
        private readonly int _rate;
        private readonly int _sendRampFrames;
        private readonly int _reverbRampFrames;
        private readonly DSPPROC _dsp;
        private int _dspHandle;

        // DSP-thread state
        private float _originalGain = 1f;
        private float[] _block = new float[0];
        private float[] _delayBus = new float[0];
        private float[] _reverbBus = new float[0];

        // controls: written by StemPlayer, read by the DSP
        private volatile int _offMask; // a bit per StemType: dropped out
        private volatile int _delayMask; // a bit per StemType: delay send open
        private readonly float[] _reverbLevels = new float[Enum.GetValues(typeof(StemType)).Length];
        private volatile int _rampFrames;
        private volatile StemSend _delaySend;
        private volatile StemSend _reverbSend;
        private volatile float _sendScale = 1f;

        private StemSet(int source, int channels, int rate, Stem[] stems)
        {
            _source = source;
            _channels = channels;
            _frameBytes = 4 * channels;
            _stems = stems;
            _rate = rate;
            _rampFrames = Math.Max(1, (int)(RampSeconds * rate));
            _sendRampFrames = Math.Max(1, (int)(SendRampSeconds * rate));
            _reverbRampFrames = Math.Max(1, (int)(ReverbRampSeconds * rate));
            _dsp = Process;

            IsSplit = stems.Length == StemLibrary.AllTypes.Count;
            Channels = DubChannel.For(IsSplit);
        }

        public IReadOnlyList<StemType> Types => _stems.Select(x => x.Type).ToList();

        /// <summary>Has drums, bass and other as well as vocals and instrumental.</summary>
        public bool IsSplit { get; }

        /// <summary>The dub channels: vocals, drums, bass and other when split, otherwise vocals and instrumental.</summary>
        public IReadOnlyList<StemType> Channels { get; }

        /// <summary>The track's sample rate.</summary>
        public int SampleRate => _rate;

        /// <summary>Every channel is on (the original plays).</summary>
        public bool AllOn => _offMask == 0;

        public bool IsOn(StemType channel) => (_offMask & Bit(channel)) == 0;

        /// <summary>Drops a channel out or brings it back, ramping over <paramref name="rampSeconds" />.</summary>
        public void SetOn(StemType channel, bool on, double rampSeconds = RampSeconds)
        {
            if (!Channels.Contains(channel)) return;
            _rampFrames = Math.Max(1, (int)(rampSeconds * _rate));
            _offMask = on ? _offMask & ~Bit(channel) : _offMask | Bit(channel);
        }

        public bool IsDelayOpen(StemType channel) => (_delayMask & Bit(channel)) != 0;

        /// <summary>Opens or closes a channel's delay send (ramps over <see cref="SendRampSeconds" />).</summary>
        public void SetDelayOpen(StemType channel, bool open)
        {
            if (!Channels.Contains(channel) || DubChannel.SendKind(channel) == StemSendKind.None) return;
            _delayMask = open ? _delayMask | Bit(channel) : _delayMask & ~Bit(channel);
        }

        /// <summary>Sets a channel's reverb send level, 0 to 1 (ramps over <see cref="ReverbRampSeconds" />).</summary>
        public void SetReverbLevel(StemType channel, float level)
        {
            if (!DubChannel.HasReverb(channel)) return;
            _reverbLevels[(int)channel] = Math.Max(0f, Math.Min(1f, level));
        }

        /// <summary>Every channel back on (ramping), and nothing sent.</summary>
        public void Reset()
        {
            _rampFrames = Math.Max(1, (int)(RampSeconds * _rate));
            _offMask = 0;
            _delayMask = 0;
            for (var i = 0; i < _reverbLevels.Length; i++) _reverbLevels[i] = 0f;
        }

        /// <summary>Where the delay sends go. Null: nowhere (what was being sent stops at once).</summary>
        public StemSend DelaySend
        {
            get { return _delaySend; }
            set { _delaySend = value; }
        }

        /// <summary>Where the reverb sends go. Null: nowhere (what was being sent stops at once).</summary>
        public StemSend ReverbSend
        {
            get { return _reverbSend; }
            set { _reverbSend = value; }
        }

        /// <summary>
        ///     What the sent stems are multiplied by: the track's replay gain. The rest of the track gets it from the
        ///     volume FX on its tempo stream, after this DSP, but the sends tap the stems before that.
        /// </summary>
        public float SendScale
        {
            get { return _sendScale; }
            set { _sendScale = value; }
        }

        private static int Bit(StemType type) => 1 << (int)type;

        /// <summary>
        ///     Opens the track's stems and hooks them into its audio, if every stem is in the stems library and
        ///     exactly the track's length. Sets <see cref="Track.StemStatus" /> either way. Never throws: a track
        ///     always plays, with or without stems.
        /// </summary>
        public static void Attach(Track track)
        {
            Detach(track);
            try
            {
                string reason;
                track.Stems = Open(track, out reason);
                track.StemStatus = reason;
                if (track.Stems != null) track.Stems.SendScale = ReplayGain.ToLinear(track.Gain);
            }
            catch (Exception ex)
            {
                track.Stems = null;
                track.StemStatus = "Stems couldn't be opened: " + ex.Message;
            }
        }

        /// <summary>Unhooks and closes the track's stems (before its audio is freed).</summary>
        public static void Detach(Track track)
        {
            var stems = track.Stems;
            track.Stems = null;
            stems?.Dispose();
        }

        private static StemSet Open(Track track, out string reason)
        {
            if (string.IsNullOrWhiteSpace(StemLibrary.Folder)) { reason = ""; return null; }
            if (!AudioEngineHelper.FlacSupported) { reason = "bassflac.dll isn't loaded, so stems can't be played."; return null; }

            var found = StemLibrary.AllTypes
                .Where(x => File.Exists(StemLibrary.GetStemFile(track.Artist, track.Title, x)))
                .ToList();
            string note;
            var types = StemLibrary.UsableTypes(found, out note);
            if (types == null) { reason = note; return null; }
            var files = types.ToDictionary(x => x, x => StemLibrary.GetStemFile(track.Artist, track.Title, x));

            var source = track.SourceChannelId;
            var info = Bass.BASS_ChannelGetInfo(source);
            if (info == null) { reason = "The track's audio isn't loaded."; return null; }
            var channels = Math.Max(1, info.chans);
            var trackFrames = Bass.BASS_ChannelGetLength(source, BASSMode.BASS_POS_BYTE) / (4L * channels);

            var stems = new List<Stem>();
            try
            {
                foreach (var file in files)
                {
                    var handle = Bass.BASS_StreamCreateFile(file.Value, 0, 0, BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE);
                    if (handle == 0) { reason = "Can't open the " + file.Key + " stem: " + Bass.BASS_ErrorGetCode(); return null; }

                    var stem = new Stem(file.Key, handle);
                    stems.Add(stem);

                    var stemInfo = Bass.BASS_ChannelGetInfo(handle);
                    if (stemInfo.freq != info.freq)
                    {
                        reason = "The " + file.Key + " stem is " + stemInfo.freq + " Hz but the track is " + info.freq + " Hz.";
                        return null;
                    }

                    var frames = Bass.BASS_ChannelGetLength(handle, BASSMode.BASS_POS_BYTE) / (4L * stem.Channels);
                    if (frames != trackFrames)
                    {
                        var difference = frames - trackFrames;
                        reason = "The " + file.Key + " stem is " + Math.Abs(difference) + " samples " +
                                 (difference > 0 ? "longer" : "shorter") + " than the track. Import it again.";
                        return null;
                    }
                }

                var set = new StemSet(source, channels, info.freq, stems.ToArray());
                set._dspHandle = Bass.BASS_ChannelSetDSP(source, set._dsp, IntPtr.Zero, 0);
                if (set._dspHandle == 0) { reason = "Can't hook the stems into the track: " + Bass.BASS_ErrorGetCode(); return null; }

                stems.Clear(); // the set owns them now
                reason = StemLibrary.Describe(set.Types) + (note == null ? "" : " " + note);
                return set;
            }
            finally
            {
                foreach (var stem in stems) Bass.BASS_StreamFree(stem.Handle);
            }
        }

        public void Dispose()
        {
            // waits for a DSP call in progress, so the stems aren't freed under it
            if (_dspHandle != 0) Bass.BASS_ChannelRemoveDSP(_source, _dspHandle);
            _dspHandle = 0;
            foreach (var stem in _stems) Bass.BASS_StreamFree(stem.Handle);
        }

        // ---------- the DSP (mixer thread) ----------

        /// <summary>The dry level a stem is heading for, given which channels are dropped out.</summary>
        private float DryTarget(Stem stem, int offMask)
        {
            if (offMask == 0) return 0f; // every channel on: the original

            if (IsSplit && offMask == Bit(StemType.Vocals))
                return stem.Type == StemType.Instrumental ? 1f : 0f; // only the vocals out: the instrumental

            return Channels.Contains(stem.Type) && (offMask & Bit(stem.Type)) == 0 ? 1f : 0f;
        }

        private void Process(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            if (length <= 0 || buffer == IntPtr.Zero) return;

            var offMask = _offMask;
            var delayMask = _delayMask;
            var delaySend = _delaySend;
            var reverbSend = _reverbSend;
            var originalTarget = offMask == 0 ? 1f : 0f;

            // what each stem is heading for
            var idle = _originalGain == 1f && originalTarget == 1f;
            foreach (var stem in _stems)
            {
                stem.DryTarget = DryTarget(stem, offMask);
                stem.DelayTarget = delaySend != null && (delayMask & Bit(stem.Type)) != 0 ? 1f : 0f;
                stem.ReverbTarget = reverbSend != null && Channels.Contains(stem.Type) ? _reverbLevels[(int)stem.Type] : 0f;

                // a send that's gone stops at once
                if (delaySend == null) stem.DelayGain = 0f;
                if (reverbSend == null) stem.ReverbGain = 0f;

                idle &= !stem.Audible;
            }

            // every channel on and nothing sent: leave the original alone, and don't read the stems
            if (idle)
            {
                foreach (var stem in _stems) stem.InStep = false;
                return;
            }

            var frames = length / _frameBytes;
            var samples = frames * _channels;
            var end = Bass.BASS_ChannelGetPosition(channel, BASSMode.BASS_POS_BYTE);
            var startFrame = end / _frameBytes - frames; // the position is the end of the block

            if (_block.Length < samples) _block = new float[samples];
            Marshal.Copy(buffer, _block, 0, samples);

            var step = 1f / _rampFrames;

            // the original, scaled (ramping towards its target)
            var gain = _originalGain;
            for (var f = 0; f < frames; f++)
            {
                gain = Approach(gain, originalTarget, step);
                var i = f * _channels;
                for (var c = 0; c < _channels; c++) _block[i + c] *= gain;
            }
            _originalGain = gain;

            var delayUsed = false;
            var reverbUsed = false;

            // each stem that is (or is becoming) audible or sent, read once at the same position
            foreach (var stem in _stems)
            {
                if (!stem.Audible)
                {
                    stem.InStep = false;
                    continue;
                }

                var data = stem.Read(startFrame, frames);

                if (stem.Gain != 0f || stem.DryTarget != 0f)
                {
                    gain = stem.Gain;
                    for (var f = 0; f < frames; f++)
                    {
                        gain = Approach(gain, stem.DryTarget, step);
                        if (gain == 0f) continue;
                        var i = f * _channels;
                        var s = f * stem.Channels;
                        for (var c = 0; c < _channels; c++)
                            _block[i + c] += gain * StemSample(data, s, c, stem.Channels);
                    }
                    stem.Gain = gain;
                }

                if (stem.DelayGain != 0f || stem.DelayTarget != 0f)
                {
                    if (!delayUsed) _delayBus = Cleared(_delayBus, frames);
                    delayUsed = true;
                    stem.DelayGain = AddToBus(_delayBus, data, stem.Channels, frames, stem.DelayGain, stem.DelayTarget,
                        1f / _sendRampFrames);
                }

                if (stem.ReverbGain != 0f || stem.ReverbTarget != 0f)
                {
                    if (!reverbUsed) _reverbBus = Cleared(_reverbBus, frames);
                    reverbUsed = true;
                    stem.ReverbGain = AddToBus(_reverbBus, data, stem.Channels, frames, stem.ReverbGain, stem.ReverbTarget,
                        1f / _reverbRampFrames);
                }
            }

            if (delayUsed) delaySend?.Write(startFrame, _delayBus, frames);
            if (reverbUsed) reverbSend?.Write(startFrame, _reverbBus, frames);

            Marshal.Copy(_block, 0, buffer, samples);
        }

        private static float[] Cleared(float[] bus, int frames)
        {
            if (bus.Length < frames * 2) return new float[frames * 2];
            Array.Clear(bus, 0, frames * 2);
            return bus;
        }

        /// <summary>
        ///     Adds a stem × its send level (ramping towards the target) × the replay gain, as stereo, to a send bus.
        ///     Returns the gain it ended on.
        /// </summary>
        private float AddToBus(float[] bus, float[] data, int stemChannels, int frames, float gain, float target, float step)
        {
            var scale = _sendScale;
            for (var f = 0; f < frames; f++)
            {
                gain = Approach(gain, target, step);
                if (gain == 0f) continue;
                var s = f * stemChannels;
                var left = data[s];
                var right = stemChannels > 1 ? data[s + 1] : left;
                bus[f * 2] += gain * scale * left;
                bus[f * 2 + 1] += gain * scale * right;
            }
            return gain;
        }

        /// <summary>The stem's sample for one of the track's channels (a mono stem feeds every channel; a stereo
        ///     stem feeds a mono track with its average).</summary>
        private float StemSample(float[] data, int frameStart, int trackChannel, int stemChannels)
        {
            if (stemChannels == _channels) return data[frameStart + trackChannel];
            if (_channels == 1)
            {
                var sum = 0f;
                for (var c = 0; c < stemChannels; c++) sum += data[frameStart + c];
                return sum / stemChannels;
            }
            return data[frameStart + Math.Min(trackChannel, stemChannels - 1)];
        }

        private static float Approach(float value, float target, float step)
        {
            if (value < target) return Math.Min(target, value + step);
            if (value > target) return Math.Max(target, value - step);
            return value;
        }

        private sealed class Stem
        {
            private float[] _data = new float[0];
            private float[] _chunk = new float[0];
            private long _nextFrame = -1;

            public Stem(StemType type, int handle)
            {
                Type = type;
                Handle = handle;
                Channels = Math.Max(1, Bass.BASS_ChannelGetInfo(handle).chans);
            }

            public StemType Type { get; }

            public int Handle { get; }

            public int Channels { get; }

            /// <summary>The dry gain the last block ended on (DSP thread only).</summary>
            public float Gain { get; set; }

            /// <summary>The delay send gain the last block ended on (DSP thread only).</summary>
            public float DelayGain { get; set; }

            /// <summary>The reverb send gain the last block ended on (DSP thread only).</summary>
            public float ReverbGain { get; set; }

            // what this block is heading for (DSP thread only)
            public float DryTarget { get; set; }

            public float DelayTarget { get; set; }

            public float ReverbTarget { get; set; }

            /// <summary>Heard or sent now, or about to be: it has to be read this block.</summary>
            public bool Audible => Gain != 0f || DryTarget != 0f || DelayGain != 0f || DelayTarget != 0f ||
                                   ReverbGain != 0f || ReverbTarget != 0f;

            /// <summary>False once the stem has skipped blocks, so the next read seeks first.</summary>
            public bool InStep
            {
                get { return _nextFrame >= 0; }
                set { if (!value) _nextFrame = -1; }
            }

            /// <summary>The stem's audio for frames starting at a frame position (silence past its end).</summary>
            public float[] Read(long startFrame, int frames)
            {
                var samples = frames * Channels;
                if (_data.Length < samples) _data = new float[samples];

                if (startFrame != _nextFrame)
                    Bass.BASS_ChannelSetPosition(Handle, startFrame * 4L * Channels, BASSMode.BASS_POS_BYTE);

                var got = 0;
                while (got < samples)
                {
                    var wanted = samples - got;
                    if (_chunk.Length < wanted) _chunk = new float[wanted];
                    var read = Bass.BASS_ChannelGetData(Handle, _chunk, wanted * 4);
                    if (read <= 0) break;
                    Array.Copy(_chunk, 0, _data, got, read / 4);
                    got += read / 4;
                }
                if (got < samples) Array.Clear(_data, got, samples - got);

                _nextFrame = startFrame + frames;
                return _data;
            }
        }

    }
}
