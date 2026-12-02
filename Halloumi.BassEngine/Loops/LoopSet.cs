using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Loops
{
    /// <summary>
    ///     A track's rendered loop slots, added to the track's own audio (docs/loop-stems.md, "Playing them live").
    ///     <para>
    ///         Kept separate from the stems: a DSP of its own on the track's file decode stream, beside the
    ///         <see cref="StemSet" />'s, that <b>adds</b> each loop that's in × its level to the block, whatever the
    ///         stems have made of it. Both sit under the reverse and tempo streams, so Shuffler's tempo change, fades,
    ///         jumps and the rest apply to the loops too. The renders are exactly the track's length, so reading them
    ///         at the block's position keeps them in time.
    ///     </para>
    ///     <para>
    ///         Every loop starts dropped out. Sends read the loops on top, into the dub delay and dub reverb through
    ///         the loops' own pair of <see cref="StemSend" />s (a send has one writer). When nothing is in or sent and
    ///         the ramps are done, the DSP leaves the block alone and doesn't read the files.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread and takes no locks, as <see cref="StemSet" />: the
    ///         controls are single fields written by the LoopPlayer and read by the DSP.
    ///     </para>
    /// </summary>
    internal sealed class LoopSet : IDisposable
    {
        private readonly int _source;
        private readonly int _channels;
        private readonly int _frameBytes;
        private readonly int _rate;
        private readonly Loop[] _loops;
        private readonly int _sendRampFrames;
        private readonly int _reverbRampFrames;
        private readonly DSPPROC _dsp;
        private int _dspHandle;

        // DSP-thread state
        private float[] _block = new float[0];
        private float[] _delayBus = new float[0];
        private float[] _reverbBus = new float[0];

        // controls: written by the LoopPlayer, read by the DSP
        private volatile int _onMask; // a bit per LoopSlotType: in
        private volatile int _delayMask; // a bit per LoopSlotType: delay send open
        private readonly float[] _reverbLevels = new float[4];
        private volatile int _rampFrames;
        private volatile StemSend _delaySend;
        private volatile StemSend _reverbSend;
        private volatile float _sendScale = 1f;

        private LoopSet(int source, int channels, int rate, Loop[] loops)
        {
            _source = source;
            _channels = channels;
            _frameBytes = 4 * channels;
            _rate = rate;
            _loops = loops;
            _rampFrames = Math.Max(1, (int) (StemSet.RampSeconds * rate));
            _sendRampFrames = Math.Max(1, (int) (StemSet.SendRampSeconds * rate));
            _reverbRampFrames = Math.Max(1, (int) (StemSet.ReverbRampSeconds * rate));
            _dsp = Process;
        }

        /// <summary>The slots that have a playable render, in slot order.</summary>
        public IReadOnlyList<LoopSlotType> Slots => _loops.Select(x => x.Type).ToList();

        /// <summary>The loop file's name in a slot (for the dub area).</summary>
        public string LoopName(LoopSlotType type) => _loops.FirstOrDefault(x => x.Type == type)?.Name ?? "";

        public int SampleRate => _rate;

        public bool IsOn(LoopSlotType type) => (_onMask & Bit(type)) != 0;

        public void SetOn(LoopSlotType type, bool on, double rampSeconds = StemSet.RampSeconds)
        {
            if (!Slots.Contains(type)) return;
            _rampFrames = Math.Max(1, (int) (rampSeconds * _rate));
            _onMask = on ? _onMask | Bit(type) : _onMask & ~Bit(type);
        }

        public bool IsDelayOpen(LoopSlotType type) => (_delayMask & Bit(type)) != 0;

        public void SetDelayOpen(LoopSlotType type, bool open)
        {
            if (!Slots.Contains(type)) return;
            _delayMask = open ? _delayMask | Bit(type) : _delayMask & ~Bit(type);
        }

        public void SetReverbLevel(LoopSlotType type, float level)
        {
            _reverbLevels[(int) type] = Math.Max(0f, Math.Min(1f, level));
        }

        /// <summary>Every loop out (ramping), and nothing sent.</summary>
        public void Reset()
        {
            _rampFrames = Math.Max(1, (int) (StemSet.RampSeconds * _rate));
            _onMask = 0;
            _delayMask = 0;
            for (var i = 0; i < _reverbLevels.Length; i++) _reverbLevels[i] = 0f;
        }

        public StemSend DelaySend
        {
            get { return _delaySend; }
            set { _delaySend = value; }
        }

        public StemSend ReverbSend
        {
            get { return _reverbSend; }
            set { _reverbSend = value; }
        }

        /// <summary>What the sent loops are multiplied by: the track's replay gain (as <see cref="StemSet.SendScale" />).</summary>
        public float SendScale
        {
            get { return _sendScale; }
            set { _sendScale = value; }
        }

        private static int Bit(LoopSlotType type) => 1 << (int) type;

        /// <summary>
        ///     Opens the track's rendered loops and hooks them into its audio: each slot whose render is there and
        ///     exactly the track's length and rate. Sets <see cref="Track.LoopStatus" /> either way. Never throws: a
        ///     track always plays, with or without loops.
        /// </summary>
        public static void Attach(Track track)
        {
            Detach(track);
            try
            {
                string status;
                track.Loops = Open(track, out status);
                track.LoopStatus = status;
                if (track.Loops != null) track.Loops.SendScale = ReplayGain.ToLinear(track.Gain);
            }
            catch (Exception ex)
            {
                track.Loops = null;
                track.LoopStatus = "Loops couldn't be opened: " + ex.Message;
            }
        }

        /// <summary>Unhooks and closes the track's loops (before its audio is freed, or to render them again).</summary>
        public static void Detach(Track track)
        {
            var loops = track.Loops;
            track.Loops = null;
            loops?.Dispose();
        }

        private static LoopSet Open(Track track, out string status)
        {
            status = "";
            var slots = LoopSlots.Load(track.Description);
            if (slots.Count == 0) return null;
            if (string.IsNullOrWhiteSpace(StemLibrary.Folder)) return null;
            if (!AudioEngineHelper.FlacSupported)
            {
                status = "bassflac.dll isn't loaded, so loops can't be played.";
                return null;
            }

            var source = track.SourceChannelId;
            var info = Bass.BASS_ChannelGetInfo(source);
            if (info == null) return null;
            var channels = Math.Max(1, info.chans);
            var trackFrames = Bass.BASS_ChannelGetLength(source, BASSMode.BASS_POS_BYTE) / (4L * channels);
            bool assumed;
            var map = LoopSlots.GetTempoMap(track, out assumed);
            var stamp = map == null ? null : LoopSlots.MapStamp(map);

            var loops = new List<Loop>();
            var problems = new List<string>();
            try
            {
                foreach (var slot in slots.Values.OrderBy(x => x.Type))
                {
                    var file = LoopSlots.GetRenderFile(track.Artist, track.Title, slot.Type);
                    if (!File.Exists(file))
                    {
                        problems.Add(slot.Name + " isn't rendered");
                        continue;
                    }

                    var handle = Bass.BASS_StreamCreateFile(file, 0, 0, BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE);
                    if (handle == 0)
                    {
                        problems.Add(slot.Name + " can't be opened (" + Bass.BASS_ErrorGetCode() + ")");
                        continue;
                    }

                    var loop = new Loop(slot.Type, handle, Path.GetFileNameWithoutExtension(slot.File), slot.Level);
                    var loopInfo = Bass.BASS_ChannelGetInfo(handle);
                    var frames = Bass.BASS_ChannelGetLength(handle, BASSMode.BASS_POS_BYTE) / (4L * loop.Channels);
                    if (loopInfo.freq != info.freq || frames != trackFrames)
                    {
                        Bass.BASS_StreamFree(handle);
                        problems.Add(slot.Name + " doesn't match the track (render it again)");
                        continue;
                    }

                    if (stamp != null && slot.RenderedMap != stamp) problems.Add(slot.Name + " is out of date");
                    loops.Add(loop);
                }

                var names = string.Join(", ", loops.Select(x => LoopSlots.NameOf(x.Type)));
                status = (loops.Count > 0 ? "Loops: " + names + "." : "") +
                         (problems.Count > 0 ? (loops.Count > 0 ? " " : "") + string.Join("; ", problems) + "." : "");
                if (loops.Count == 0) return null;

                var set = new LoopSet(source, channels, info.freq, loops.ToArray());
                set._dspHandle = Bass.BASS_ChannelSetDSP(source, set._dsp, IntPtr.Zero, 0);
                if (set._dspHandle == 0)
                {
                    status = "Can't hook the loops into the track: " + Bass.BASS_ErrorGetCode();
                    return null;
                }

                loops.Clear(); // the set owns them now
                return set;
            }
            finally
            {
                foreach (var loop in loops) Bass.BASS_StreamFree(loop.Handle);
            }
        }

        public void Dispose()
        {
            // waits for a DSP call in progress, so the loops aren't freed under it
            if (_dspHandle != 0) Bass.BASS_ChannelRemoveDSP(_source, _dspHandle);
            _dspHandle = 0;
            foreach (var loop in _loops) Bass.BASS_StreamFree(loop.Handle);
        }

        // ---------- the DSP (mixer thread) ----------

        private void Process(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            if (length <= 0 || buffer == IntPtr.Zero) return;

            var onMask = _onMask;
            var delayMask = _delayMask;
            var delaySend = _delaySend;
            var reverbSend = _reverbSend;

            var idle = true;
            foreach (var loop in _loops)
            {
                var bit = Bit(loop.Type);
                loop.DryTarget = (onMask & bit) != 0 ? loop.Level : 0f;
                loop.DelayTarget = delaySend != null && (delayMask & bit) != 0 ? loop.Level : 0f;
                loop.ReverbTarget = reverbSend != null ? _reverbLevels[(int) loop.Type] * loop.Level : 0f;

                // a send that's gone stops at once
                if (delaySend == null) loop.DelayGain = 0f;
                if (reverbSend == null) loop.ReverbGain = 0f;

                idle &= !loop.Audible;
            }

            // nothing in and nothing sent: leave the block alone, and don't read the loops
            if (idle)
            {
                foreach (var loop in _loops) loop.InStep = false;
                return;
            }

            var frames = length / _frameBytes;
            var samples = frames * _channels;
            var end = Bass.BASS_ChannelGetPosition(channel, BASSMode.BASS_POS_BYTE);
            var startFrame = end / _frameBytes - frames; // the position is the end of the block

            if (_block.Length < samples) _block = new float[samples];
            Marshal.Copy(buffer, _block, 0, samples);

            var step = 1f / _rampFrames;
            var delayUsed = false;
            var reverbUsed = false;

            foreach (var loop in _loops)
            {
                if (!loop.Audible)
                {
                    loop.InStep = false;
                    continue;
                }

                var data = loop.Read(startFrame, frames);

                if (loop.Gain != 0f || loop.DryTarget != 0f)
                {
                    var gain = loop.Gain;
                    for (var f = 0; f < frames; f++)
                    {
                        gain = Approach(gain, loop.DryTarget, step);
                        if (gain == 0f) continue;
                        var i = f * _channels;
                        var s = f * loop.Channels;
                        for (var c = 0; c < _channels; c++)
                            _block[i + c] += gain * LoopSample(data, s, c, loop.Channels);
                    }
                    loop.Gain = gain;
                }

                if (loop.DelayGain != 0f || loop.DelayTarget != 0f)
                {
                    if (!delayUsed) _delayBus = Cleared(_delayBus, frames);
                    delayUsed = true;
                    loop.DelayGain = AddToBus(_delayBus, data, loop.Channels, frames, loop.DelayGain, loop.DelayTarget,
                        1f / _sendRampFrames);
                }

                if (loop.ReverbGain != 0f || loop.ReverbTarget != 0f)
                {
                    if (!reverbUsed) _reverbBus = Cleared(_reverbBus, frames);
                    reverbUsed = true;
                    loop.ReverbGain = AddToBus(_reverbBus, data, loop.Channels, frames, loop.ReverbGain, loop.ReverbTarget,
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

        private float AddToBus(float[] bus, float[] data, int loopChannels, int frames, float gain, float target, float step)
        {
            var scale = _sendScale;
            for (var f = 0; f < frames; f++)
            {
                gain = Approach(gain, target, step);
                if (gain == 0f) continue;
                var s = f * loopChannels;
                var left = data[s];
                var right = loopChannels > 1 ? data[s + 1] : left;
                bus[f * 2] += gain * scale * left;
                bus[f * 2 + 1] += gain * scale * right;
            }
            return gain;
        }

        private float LoopSample(float[] data, int frameStart, int trackChannel, int loopChannels)
        {
            if (loopChannels == _channels) return data[frameStart + trackChannel];
            if (_channels == 1)
            {
                var sum = 0f;
                for (var c = 0; c < loopChannels; c++) sum += data[frameStart + c];
                return sum / loopChannels;
            }
            return data[frameStart + Math.Min(trackChannel, loopChannels - 1)];
        }

        private static float Approach(float value, float target, float step)
        {
            if (value < target) return Math.Min(target, value + step);
            if (value > target) return Math.Max(target, value - step);
            return value;
        }

        private sealed class Loop
        {
            private float[] _data = new float[0];
            private float[] _chunk = new float[0];
            private long _nextFrame = -1;

            public Loop(LoopSlotType type, int handle, string name, float level)
            {
                Type = type;
                Handle = handle;
                Name = name;
                Level = Math.Max(0f, Math.Min(2f, level));
                Channels = Math.Max(1, Bass.BASS_ChannelGetInfo(handle).chans);
            }

            public LoopSlotType Type { get; }

            public int Handle { get; }

            public string Name { get; }

            /// <summary>The slot's level against the track.</summary>
            public float Level { get; }

            public int Channels { get; }

            // DSP thread only
            public float Gain { get; set; }

            public float DelayGain { get; set; }

            public float ReverbGain { get; set; }

            public float DryTarget { get; set; }

            public float DelayTarget { get; set; }

            public float ReverbTarget { get; set; }

            public bool Audible => Gain != 0f || DryTarget != 0f || DelayGain != 0f || DelayTarget != 0f ||
                                   ReverbGain != 0f || ReverbTarget != 0f;

            public bool InStep
            {
                get { return _nextFrame >= 0; }
                set { if (!value) _nextFrame = -1; }
            }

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
