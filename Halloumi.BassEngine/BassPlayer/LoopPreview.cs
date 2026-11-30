using System;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Loops;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     A rendered piece of loop mixed into a track's audio where it belongs, for auditioning loops over a track
    ///     (docs/loop-stems.md, "The list and auditioning").
    ///     <para>
    ///         A DSP on the track's file decode stream, like <see cref="BeatClicker" />: under the reverse and tempo
    ///         streams, so the loop is in file time like the render, and follows every jump.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread and takes no locks. The loop and its level are single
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
        private volatile RenderedLoop _loop;
        private volatile float _level;

        public LoopPreview(int source)
        {
            var info = Bass.BASS_ChannelGetInfo(source);
            if (info == null) throw new InvalidOperationException("The track's audio isn't loaded.");

            _source = source;
            _channels = Math.Max(1, info.chans);
            _rate = info.freq;
            _dsp = Process;
            _dspHandle = Bass.BASS_ChannelSetDSP(source, _dsp, IntPtr.Zero, 0);
            if (_dspHandle == 0) throw new InvalidOperationException("Can't add the loop preview: " + Bass.BASS_ErrorGetCode());
        }

        /// <summary>The loop heard. It must be at the track's sample rate and channels.</summary>
        public RenderedLoop Loop
        {
            get { return _loop; }
            set
            {
                if (value != null && (value.Rate != _rate || value.Channels != _channels))
                    throw new InvalidOperationException("The loop was rendered at " + value.Rate + " Hz, " + value.Channels +
                                                        " channels, but the track is " + _rate + " Hz, " + _channels + ".");
                _loop = value;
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
            var loop = _loop;
            var level = _level;
            if (loop == null || level <= 0 || length <= 0 || buffer == IntPtr.Zero) return;

            var frameBytes = 4 * _channels;
            var frames = length / frameBytes;
            var samples = frames * _channels;
            var end = Bass.BASS_ChannelGetPosition(channel, BASSMode.BASS_POS_BYTE);
            var startFrame = end / frameBytes - frames; // the position is the end of the block

            // the part of the block the loop covers
            var from = Math.Max(0, loop.StartFrame - startFrame);
            var to = Math.Min(frames, loop.StartFrame + loop.Frames - startFrame);
            if (to <= from) return;

            if (_block.Length < samples) _block = new float[samples];
            Marshal.Copy(buffer, _block, 0, samples);

            var offset = (startFrame - loop.StartFrame) * _channels;
            for (var i = from * _channels; i < to * _channels; i++)
                _block[i] += loop.Samples[offset + i] * level;

            Marshal.Copy(_block, 0, buffer, samples);
        }
    }
}
