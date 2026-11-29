using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using IdSharp.Tagging.ID3v2;

namespace Halloumi.Shuffler.AudioEngine.Helpers
{
    /// <summary>
    ///     ReplayGain 2.0: measuring a track, writing its tags, and the gain a track plays with (docs/replay-gain.md).
    /// </summary>
    public static class ReplayGain
    {
        /// <summary>The loudness ReplayGain 2.0 levels every track to.</summary>
        public const double ReferenceLufs = -18.0;

        private const string TrackGainTag = "REPLAYGAIN_TRACK_GAIN";
        private const string TrackPeakTag = "REPLAYGAIN_TRACK_PEAK";
        private const string ReferenceTag = "REPLAYGAIN_REFERENCE_LOUDNESS";
        private const string ReferenceValue = "-18.00 LUFS";

        /// <summary>
        ///     Added to every tagged track's gain. Most of the library is mastered about 6 dB louder than
        ///     -18 LUFS, so the plain gain would make everything about 6 dB quieter; with this, tracks are levelled
        ///     to each other while the library plays about as loud as it did before.
        /// </summary>
        public static float PreampDb { get; set; } = 6f;

        /// <summary>
        ///     The gain (dB) a track plays with: its tag's gain plus <see cref="PreampDb" />, but never boosted past
        ///     full scale (by its peak). An untagged track plays as it is (0 dB).
        /// </summary>
        public static float PlaybackGain(float? trackGainDb, float? peak)
        {
            if (!trackGainDb.HasValue) return 0f;

            var gain = trackGainDb.Value + PreampDb;
            if (gain > 0 && peak.HasValue && peak.Value > 0)
                gain = Math.Min(gain, Math.Max(0f, (float)(-20.0 * Math.Log10(peak.Value))));

            return gain;
        }

        /// <summary>A gain in dB as a volume multiplier.</summary>
        public static float ToLinear(float decibels)
        {
            return (float)Math.Pow(10, 0.05 * decibels);
        }

        /// <summary>A volume multiplier in dB (0 if it isn't positive).</summary>
        public static float ToDecibels(float linear)
        {
            return linear > 0 ? (float)(20.0 * Math.Log10(linear)) : 0f;
        }

        /// <summary>
        ///     True if the mp3 already has ReplayGain 2.0 tags (a track gain measured against -18 LUFS), from this or
        ///     any other ReplayGain 2.0 tool. Older tags (ReplayGain 1, mp3gain) don't count.
        /// </summary>
        public static bool IsMeasured(string filename)
        {
            var tag = new ID3v2Tag(filename);
            var frames = tag.UserDefinedText;
            return frames.Any(x => IsTag(x.Description, TrackGainTag)) &&
                   frames.Any(x => IsTag(x.Description, ReferenceTag) && (x.Value ?? "").Trim() == ReferenceValue);
        }

        /// <summary>
        ///     Measures the file. Returns the track gain (dB) and peak, or null if it can't be measured (silent or
        ///     undecodable).
        /// </summary>
        public static Measurement Measure(string filename)
        {
            var result = LoudnessMeter.Measure(filename);
            if (result == null) return null;

            return new Measurement
            {
                GainDb = (float)Math.Round(ReferenceLufs - result.Lufs, 2),
                Peak = (float)Math.Round(result.Peak, 6)
            };
        }

        /// <summary>
        ///     Writes the ReplayGain tags into the mp3's ID3v2 tag, replacing any ID3 ReplayGain frames there. The
        ///     tag is saved to a copy that then replaces the file, so a failure never leaves a broken mp3. Retries
        ///     for a while if the file is in use (the waveform or beat analysis may be reading it).
        /// </summary>
        public static void WriteTags(string filename, Measurement measurement)
        {
            var fullPath = Path.GetFullPath(filename);
            var tempPath = fullPath + ".saving";

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Copy(fullPath, tempPath, true);

                    var tag = new ID3v2Tag(tempPath);
                    var frames = tag.UserDefinedText;
                    foreach (var frame in frames.Where(x => x.Description != null &&
                                                            x.Description.StartsWith("REPLAYGAIN_", StringComparison.OrdinalIgnoreCase)).ToList())
                        frames.Remove(frame);

                    AddFrame(tag, TrackGainTag, measurement.GainDb.ToString("0.00", CultureInfo.InvariantCulture) + " dB");
                    AddFrame(tag, TrackPeakTag, measurement.Peak.ToString("0.000000", CultureInfo.InvariantCulture));
                    AddFrame(tag, ReferenceTag, ReferenceValue);
                    tag.Save(tempPath);

                    File.Replace(tempPath, fullPath, null);
                    return;
                }
                catch (IOException) when (attempt < 30)
                {
                    TryDelete(tempPath);
                    Thread.Sleep(2000);
                }
                catch
                {
                    TryDelete(tempPath);
                    throw;
                }
            }
        }

        private static void AddFrame(ID3v2Tag tag, string description, string value)
        {
            var frame = tag.UserDefinedText.AddNew();
            frame.Description = description;
            frame.Value = value;
        }

        private static bool IsTag(string description, string name)
        {
            return string.Equals((description ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // left behind; the next attempt overwrites it
            }
        }

        /// <summary>A track's replay gain, as its tags have it.</summary>
        public class Status
        {
            /// <summary>The tag's track gain (dB), or null if it has none.</summary>
            public float? GainDb { get; set; }

            /// <summary>The gain it plays with (dB): <see cref="GainDb" /> plus the preamp, capped by the peak.</summary>
            public float PlaybackGainDb { get; set; }

            /// <summary>True if the tag is ReplayGain 2.0 (measured against -18 LUFS).</summary>
            public bool IsReplayGain2 { get; set; }

            /// <summary>True if it was measured (and tagged) by this call.</summary>
            public bool JustMeasured { get; set; }

            /// <summary>Why it has no gain (not an mp3, couldn't be measured), or null.</summary>
            public string Problem { get; set; }
        }

        public class Measurement
        {
            /// <summary>The ReplayGain 2.0 track gain in dB (-18 LUFS minus the track's loudness).</summary>
            public float GainDb { get; set; }

            /// <summary>The sample peak (1 = full scale).</summary>
            public float Peak { get; set; }
        }
    }
}
