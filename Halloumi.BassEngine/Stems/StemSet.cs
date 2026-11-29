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
    ///     A track's stems, mixed into the track's own audio (docs/stems.md, step 2).
    ///     <para>
    ///         A DSP on the track's file decode stream (under its reverse and tempo streams) replaces each block of
    ///         the original with original × gain + Σ stem × gain, reading each stem at the same position. Everything
    ///         the engine does to the track after that (tempo, fades, power down, the high-pass, the mixer, the
    ///         track FX send) applies to the stems too, and no caller needs to know about them.
    ///     </para>
    ///     <para>
    ///         The original stays the master. The DSP works out each block's position from the decode stream and
    ///         re-seeks the stems whenever it isn't where they left off, so every jump (seek, fade loop, skip,
    ///         raw loop) is followed. In Full mode, once the ramp is done, the DSP leaves the block untouched and
    ///         doesn't read the stems at all.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread. It takes no locks: the mode is a single field written
    ///         by <see cref="Mode" /> and read by the DSP; everything else is only touched by the DSP.
    ///         Gain changes take effect within one decode block (about 46 ms) plus the output buffer.
    ///     </para>
    /// </summary>
    internal sealed class StemSet : IDisposable
    {
        /// <summary>How long switching between Full and Instrumental takes with the buttons (or MIDI): quick, but a fade, not a click.</summary>
        public const double RampSeconds = 0.05;

        /// <summary>How long the switch takes during a vocal throw: quick, but not a click.</summary>
        public const double ThrowRampSeconds = 0.02;

        /// <summary>How long opening or closing the vocal send takes.</summary>
        public const double SendRampSeconds = 0.015;

        private readonly int _source;
        private readonly int _channels;
        private readonly int _frameBytes;
        private readonly Stem[] _stems;
        private readonly int _rate;
        private readonly int _sendRampFrames;
        private readonly DSPPROC _dsp;
        private int _dspHandle;

        // DSP-thread state
        private float _originalGain = 1f;
        private float _sendGain;
        private float[] _block = new float[0];
        private float[] _send = new float[0];

        private volatile int _mode = (int)StemMode.Full;
        private volatile int _rampFrames;
        private volatile bool _sendOpen;
        private volatile VocalSend _vocalSend;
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
            _dsp = Process;
        }

        public IReadOnlyList<StemType> Types => _stems.Select(x => x.Type).ToList();

        /// <summary>What the track plays. Setting it ramps over <see cref="RampSeconds" />.</summary>
        public StemMode Mode
        {
            get { return (StemMode)_mode; }
            set { SetMode(value, RampSeconds); }
        }

        /// <summary>The track's sample rate.</summary>
        public int SampleRate => _rate;

        /// <summary>Switches what the track plays, ramping over <paramref name="rampSeconds" />.</summary>
        public void SetMode(StemMode mode, double rampSeconds)
        {
            _rampFrames = Math.Max(1, (int)(rampSeconds * _rate));
            _mode = (int)mode;
        }

        /// <summary>Where the vocals go when the send is open. Null: nowhere.</summary>
        public VocalSend VocalSend
        {
            get { return _vocalSend; }
            set { _vocalSend = value; }
        }

        /// <summary>
        ///     What the sent vocals are multiplied by: the track's replay gain. The rest of the track gets it from the
        ///     volume FX on its tempo stream, after this DSP, but the send taps the vocals before that.
        /// </summary>
        public float SendScale
        {
            get { return _sendScale; }
            set { _sendScale = value; }
        }

        /// <summary>Whether the vocals are being sent (ramps over <see cref="SendRampSeconds" />).</summary>
        public bool SendOpen
        {
            get { return _sendOpen; }
            set { _sendOpen = value; }
        }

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

            var files = StemLibrary.AllTypes.ToDictionary(x => x, x => StemLibrary.GetStemFile(track.Artist, track.Title, x));
            if (!files.Values.Any(File.Exists)) { reason = "No stems."; return null; }

            var missing = files.Where(x => !File.Exists(x.Value)).Select(x => x.Key).ToList();
            if (missing.Count > 0) { reason = "Missing the " + string.Join(", ", missing) + " stem."; return null; }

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
                reason = "Stems: " + string.Join(", ", set.Types) + ".";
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

        private float TargetGain(Stem stem, StemMode mode)
        {
            return mode == StemMode.Instrumental && stem.Type == StemType.Instrumental ? 1f : 0f;
        }

        private void Process(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            if (length <= 0 || buffer == IntPtr.Zero) return;

            var mode = (StemMode)_mode;
            var originalTarget = mode == StemMode.Full ? 1f : 0f;
            var send = _vocalSend;
            var sendTarget = _sendOpen && send != null ? 1f : 0f;

            // Full, settled and not sending: leave the original alone, and don't read the stems
            var idle = _originalGain == 1f && originalTarget == 1f && _sendGain == 0f && sendTarget == 0f;
            foreach (var stem in _stems)
                idle &= stem.Gain == 0f && TargetGain(stem, mode) == 0f;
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

            var sending = _sendGain > 0f || sendTarget > 0f;

            // each stem that is (or is becoming) audible or sent, read once at the same position
            foreach (var stem in _stems)
            {
                var target = TargetGain(stem, mode);
                var toSend = sending && stem.Type == StemType.Vocals;
                if (stem.Gain == 0f && target == 0f && !toSend)
                {
                    stem.InStep = false;
                    continue;
                }

                var data = stem.Read(startFrame, frames);

                if (stem.Gain != 0f || target != 0f)
                {
                    gain = stem.Gain;
                    for (var f = 0; f < frames; f++)
                    {
                        gain = Approach(gain, target, step);
                        if (gain == 0f) continue;
                        var i = f * _channels;
                        var s = f * stem.Channels;
                        for (var c = 0; c < _channels; c++)
                            _block[i + c] += gain * StemSample(data, s, c, stem.Channels);
                    }
                    stem.Gain = gain;
                }

                if (toSend) Send(send, data, stem.Channels, startFrame, frames, sendTarget);
            }

            if (!sending) _sendGain = 0f;

            Marshal.Copy(_block, 0, buffer, samples);
        }

        /// <summary>The vocals x the send level (ramping), as stereo, to the vocal send.</summary>
        private void Send(VocalSend send, float[] vocals, int vocalChannels, long startFrame, int frames, float target)
        {
            if (send == null)
            {
                _sendGain = 0f;
                return;
            }

            if (_send.Length < frames * 2) _send = new float[frames * 2];
            var step = 1f / _sendRampFrames;
            var gain = _sendGain;
            var scale = _sendScale;
            for (var f = 0; f < frames; f++)
            {
                gain = Approach(gain, target, step);
                var s = f * vocalChannels;
                var left = vocals[s];
                var right = vocalChannels > 1 ? vocals[s + 1] : left;
                _send[f * 2] = gain * scale * left;
                _send[f * 2 + 1] = gain * scale * right;
            }
            _sendGain = gain;

            send.Write(startFrame, _send, frames);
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

            /// <summary>The gain the last block ended on (DSP thread only).</summary>
            public float Gain { get; set; }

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
