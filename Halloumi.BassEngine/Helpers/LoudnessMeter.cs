using System;
using System.Collections.Generic;
using System.Linq;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Helpers
{
    /// <summary>
    ///     Measures a file's integrated loudness (ITU-R BS.1770-4 / EBU R128), the measure ReplayGain 2.0 is based
    ///     on: K-weighting, 400 ms blocks every 100 ms, an absolute gate at -70 LUFS and a relative gate 10 LU below
    ///     the ungated mean. Also finds the sample peak. See docs/replay-gain.md.
    /// </summary>
    public static class LoudnessMeter
    {
        public class Result
        {
            /// <summary>Integrated loudness in LUFS.</summary>
            public double Lufs { get; set; }

            /// <summary>The largest sample, as a linear amplitude (1 = full scale).</summary>
            public double Peak { get; set; }
        }

        /// <summary>
        ///     Decodes the file and measures it. Null if it can't be decoded or is silent. Needs BASS initialised.
        /// </summary>
        public static Result Measure(string filename)
        {
            var channel = Bass.BASS_StreamCreateFile(filename, 0L, 0L, BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE);
            if (channel == 0) return null;

            try
            {
                var info = Bass.BASS_ChannelGetInfo(channel);
                if (info == null || info.freq <= 0 || info.chans <= 0) return null;

                var channels = info.chans;
                var filters = Enumerable.Range(0, channels).Select(x => new KWeighting(info.freq)).ToArray();
                var weights = Enumerable.Range(0, channels).Select(x => ChannelWeight(x, channels)).ToArray();

                // mean square of each 100 ms sub-block, summed over the channels with their weights
                var subBlockFrames = info.freq / 10;
                var subBlocks = new List<double>();
                var sum = 0.0;
                var framesInSubBlock = 0;
                var peak = 0.0;

                var buffer = new float[16384 * channels];
                while (true)
                {
                    var bytes = Bass.BASS_ChannelGetData(channel, buffer, buffer.Length * 4);
                    if (bytes <= 0) break;

                    var frames = bytes / 4 / channels;
                    for (var f = 0; f < frames; f++)
                    {
                        var i = f * channels;
                        for (var c = 0; c < channels; c++)
                        {
                            double sample = buffer[i + c];
                            var abs = Math.Abs(sample);
                            if (abs > peak) peak = abs;

                            var weighted = filters[c].Process(sample);
                            sum += weights[c] * weighted * weighted;
                        }

                        if (++framesInSubBlock < subBlockFrames) continue;
                        subBlocks.Add(sum / subBlockFrames);
                        sum = 0.0;
                        framesInSubBlock = 0;
                    }
                }

                var lufs = IntegratedLoudness(subBlocks);
                if (double.IsNaN(lufs)) return null;

                return new Result { Lufs = lufs, Peak = peak };
            }
            finally
            {
                Bass.BASS_StreamFree(channel);
            }
        }

        /// <summary>
        ///     The gated loudness from 100 ms sub-block powers (each 400 ms block is four of them). NaN if every
        ///     block is gated out.
        /// </summary>
        private static double IntegratedLoudness(IReadOnlyList<double> subBlocks)
        {
            var blocks = new List<double>();
            for (var i = 0; i + 4 <= subBlocks.Count; i++)
                blocks.Add((subBlocks[i] + subBlocks[i + 1] + subBlocks[i + 2] + subBlocks[i + 3]) / 4);

            var aboveAbsolute = blocks.Where(x => Loudness(x) > -70.0).ToList();
            if (aboveAbsolute.Count == 0) return double.NaN;

            var relativeGate = Loudness(aboveAbsolute.Average()) - 10.0;
            var gated = aboveAbsolute.Where(x => Loudness(x) > relativeGate).ToList();
            if (gated.Count == 0) return double.NaN;

            return Loudness(gated.Average());
        }

        private static double Loudness(double power)
        {
            return power <= 0 ? double.NegativeInfinity : -0.691 + 10.0 * Math.Log10(power);
        }

        /// <summary>Left, right and centre count once; the surrounds of a 5.1 file count 1.41 times; LFE not at all.</summary>
        private static double ChannelWeight(int channel, int channels)
        {
            if (channels < 6) return 1.0;
            if (channel == 3) return 0.0;
            return channel >= 4 ? 1.41 : 1.0;
        }

        /// <summary>
        ///     The BS.1770 K-weighting filter (a high shelf, then a high pass), worked out for any sample rate the
        ///     same way as libebur128.
        /// </summary>
        private sealed class KWeighting
        {
            private readonly double _b0, _b1, _b2, _a1, _a2;
            private readonly double _c0, _c1, _c2, _d1, _d2;
            private double _x1, _x2, _y1, _y2;
            private double _z1, _z2;

            public KWeighting(int rate)
            {
                var f0 = 1681.974450955533;
                const double g = 3.999843853973347;
                var q = 0.7071752369554196;
                var k = Math.Tan(Math.PI * f0 / rate);
                var vh = Math.Pow(10.0, g / 20.0);
                var vb = Math.Pow(vh, 0.4996667741545416);
                var a0 = 1.0 + k / q + k * k;
                _b0 = (vh + vb * k / q + k * k) / a0;
                _b1 = 2.0 * (k * k - vh) / a0;
                _b2 = (vh - vb * k / q + k * k) / a0;
                _a1 = 2.0 * (k * k - 1.0) / a0;
                _a2 = (1.0 - k / q + k * k) / a0;

                f0 = 38.13547087602444;
                q = 0.5003270373238773;
                k = Math.Tan(Math.PI * f0 / rate);
                a0 = 1.0 + k / q + k * k;
                _c0 = 1.0;
                _c1 = -2.0;
                _c2 = 1.0;
                _d1 = 2.0 * (k * k - 1.0) / a0;
                _d2 = (1.0 - k / q + k * k) / a0;
            }

            public double Process(double x)
            {
                // high shelf
                var y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1;
                _x1 = x;

                // high pass, fed by the shelf's output
                var z = _c0 * y + _c1 * _y1 + _c2 * _y2 - _d1 * _z1 - _d2 * _z2;
                _y2 = _y1;
                _y1 = y;
                _z2 = _z1;
                _z1 = z;
                return z;
            }
        }
    }
}
