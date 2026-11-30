using System;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     A click on every beat of a tempo map, mixed into a track's audio, so a tempo map can be checked by ear
    ///     (docs/loop-stems.md, "Click track"). A higher, louder click on the first beat of each bar.
    ///     <para>
    ///         A DSP on the track's file decode stream (under its reverse and tempo streams, like StemSet), so it
    ///         follows every jump in the file and the clicks are in file time, the same as the map.
    ///     </para>
    ///     <para>
    ///         Threading: the DSP runs on BASS's mixer thread and takes no locks. The map is a private copy, swapped
    ///         in whole (<see cref="Map" />).
    ///     </para>
    /// </summary>
    internal sealed class BeatClicker : IDisposable
    {
        private const double ClickSeconds = 0.025;
        private const double BeatFrequency = 1500;
        private const double BarFrequency = 2500;
        private const float BeatLevel = 0.35f;
        private const float BarLevel = 0.6f;

        private readonly int _source;
        private readonly int _channels;
        private readonly int _rate;
        private readonly DSPPROC _dsp;
        private readonly int _dspHandle;
        private float[] _block = new float[0];
        private volatile TempoMap _map;

        public BeatClicker(int source, TempoMap map)
        {
            var info = Bass.BASS_ChannelGetInfo(source);
            if (info == null) throw new InvalidOperationException("The track's audio isn't loaded.");

            _source = source;
            _channels = Math.Max(1, info.chans);
            _rate = info.freq;
            _map = map;
            _dsp = Process;
            _dspHandle = Bass.BASS_ChannelSetDSP(source, _dsp, IntPtr.Zero, 0);
            if (_dspHandle == 0) throw new InvalidOperationException("Can't add the click track: " + Bass.BASS_ErrorGetCode());
        }

        /// <summary>The map clicked to. Give it a copy that nothing else changes.</summary>
        public TempoMap Map
        {
            get { return _map; }
            set { _map = value; }
        }

        public void Dispose()
        {
            // waits for a DSP call in progress
            Bass.BASS_ChannelRemoveDSP(_source, _dspHandle);
        }

        private void Process(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            var map = _map;
            if (map == null || length <= 0 || buffer == IntPtr.Zero) return;

            var frameBytes = 4 * _channels;
            var frames = length / frameBytes;
            var samples = frames * _channels;
            var end = Bass.BASS_ChannelGetPosition(channel, BASSMode.BASS_POS_BYTE);
            var startFrame = end / frameBytes - frames; // the position is the end of the block

            var blockStart = startFrame / (double) _rate;
            var blockEnd = (startFrame + frames) / (double) _rate;

            // the beats whose clicks sound in this block
            var firstBeat = (int) Math.Ceiling(map.BeatAt(blockStart - ClickSeconds));
            var lastBeat = (int) Math.Floor(map.BeatAt(blockEnd));
            if (lastBeat < firstBeat || lastBeat - firstBeat > 64) return;

            if (_block.Length < samples) _block = new float[samples];
            Marshal.Copy(buffer, _block, 0, samples);

            var clickFrames = (int) (ClickSeconds * _rate);
            for (var beat = firstBeat; beat <= lastBeat; beat++)
            {
                var bar = TempoMap.IsBarStart(beat);
                var frequency = bar ? BarFrequency : BeatFrequency;
                var level = bar ? BarLevel : BeatLevel;
                var clickStart = (long) Math.Round(map.TimeOfBeat(beat) * _rate);

                var from = Math.Max(0, clickStart - startFrame);
                var to = Math.Min(frames, clickStart + clickFrames - startFrame);
                for (var f = from; f < to; f++)
                {
                    var t = (startFrame + f - clickStart) / (double) _rate;
                    var envelope = Math.Exp(-t / (ClickSeconds / 5));
                    var value = (float) (level * envelope * Math.Sin(2 * Math.PI * frequency * t));
                    var index = (int) f * _channels;
                    for (var c = 0; c < _channels; c++) _block[index + c] += value;
                }
            }

            Marshal.Copy(_block, 0, buffer, samples);
        }
    }
}
