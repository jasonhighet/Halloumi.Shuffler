using System;
using System.Linq;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Loops;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Rendered pieces of loop mixed into the current track's audio where they belong, for auditioning loops over
    ///     the playing track in the Find Loops window (docs/loop-stems.md, "The list and auditioning"). Usually one
    ///     piece; two while the track loops (<see cref="Playback.LoopTrack" />), the second ready at its fade-in.
    ///     <para>
    ///         A DSP on the track's file decode stream, like <see cref="BeatClicker" />: under the reverse and tempo
    ///         streams, so the loop is in file time like the render, and follows every jump. It runs after the
    ///         track's stems (<see cref="Stems.StemSet" /> replaces each block), so it's heard whichever stems are in.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread and takes no locks. The pieces and the level are single
    ///         fields, swapped in whole.
    ///     </para>
    /// </summary>
    internal sealed class LoopPreview : IDisposable
    {
        private readonly int _source;
        private readonly int _channels;
        private readonly int _rate;
        private readonly DSPPROC _dsp;
        private readonly int _dspHandle;
        private float[] _block = new float[0];
        private volatile RenderedLoop[] _loops = new RenderedLoop[0];
        private volatile float _level;

        public LoopPreview(int source)
        {
            var info = Bass.BASS_ChannelGetInfo(source);
            if (info == null) throw new InvalidOperationException("The track's audio isn't loaded.");

            _source = source;
            _channels = Math.Max(1, info.chans);
            _rate = info.freq;
            _dsp = Process;
            // below the stems' and loops' priority (0): called after them
            _dspHandle = Bass.BASS_ChannelSetDSP(source, _dsp, IntPtr.Zero, -1);
            if (_dspHandle == 0) throw new InvalidOperationException("Can't add the loop preview: " + Bass.BASS_ErrorGetCode());
        }

        /// <summary>The track it's on (its file decode stream).</summary>
        public int Source => _source;

        /// <summary>The pieces heard. They must be at the track's sample rate and channels.</summary>
        public RenderedLoop[] Loops
        {
            get { return _loops; }
            set
            {
                var loops = (value ?? new RenderedLoop[0]).Where(x => x != null).ToArray();
                foreach (var loop in loops)
                    if (loop.Rate != _rate || loop.Channels != _channels)
                        throw new InvalidOperationException("The loop was rendered at " + loop.Rate + " Hz, " + loop.Channels +
                                                            " channels, but the track is " + _rate + " Hz, " + _channels + ".");
                _loops = loops;
            }
        }

        /// <summary>The loop's level (1 = as rendered).</summary>
        public float Level
        {
            get { return _level; }
            set { _level = Math.Max(0, value); }
        }

        public void Dispose()
        {
            // waits for a DSP call in progress
            Bass.BASS_ChannelRemoveDSP(_source, _dspHandle);
        }

        private void Process(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            var loops = _loops;
            var level = _level;
            if (loops.Length == 0 || level <= 0 || length <= 0 || buffer == IntPtr.Zero) return;

            var frameBytes = 4 * _channels;
            var frames = length / frameBytes;
            var samples = frames * _channels;
            var end = Bass.BASS_ChannelGetPosition(channel, BASSMode.BASS_POS_BYTE);
            var startFrame = end / frameBytes - frames; // the position is the end of the block

            var copied = false;
            foreach (var loop in loops)
            {
                // the part of the block the piece covers
                var from = Math.Max(0, loop.StartFrame - startFrame);
                var to = Math.Min(frames, loop.StartFrame + loop.Frames - startFrame);
                if (to <= from) continue;

                if (!copied)
                {
                    if (_block.Length < samples) _block = new float[samples];
                    Marshal.Copy(buffer, _block, 0, samples);
                    copied = true;
                }

                var offset = (startFrame - loop.StartFrame) * _channels;
                for (var i = from * _channels; i < to * _channels; i++)
                    _block[i] += loop.Samples[offset + i] * level;
            }

            if (copied) Marshal.Copy(_block, 0, buffer, samples);
        }
    }
}
