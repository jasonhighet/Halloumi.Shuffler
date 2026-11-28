using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Enc;
using Un4seen.Bass.AddOn.EncFlac;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     Puts stems made elsewhere (e.g. UVR's WAVs) into the stems library, lined up to the sample with the
    ///     track as BASS plays it. Different MP3 decoders trim the start of a file differently (UVR's stems for
    ///     one test track were 529 samples late), so <see cref="Analyse" /> finds the offset by lining the stems up
    ///     against the track, and <see cref="Import" /> trims or pads each stem's start by it, cuts it to the
    ///     track's length and writes a 16-bit FLAC. See docs/stems.md.
    /// </summary>
    public static class StemImporter
    {
        /// <summary>How far apart (in samples, either way) the stems and the track are searched for: ±113 ms.</summary>
        public const int MaxOffset = 5000;

        /// <summary>Lined-up stems that cancel the track by less than this probably aren't from the same audio.</summary>
        public const double GoodMatchDb = 40;

        private const double WindowSeconds = 2;
        private const double SilenceDb = -50;

        /// <summary>
        ///     Finds how far the stems are from the track. Checks two places in the track (a third and two thirds
        ///     in) and reports whether they agree. Slow-ish (a few seconds): call it off the UI thread.
        /// </summary>
        public static StemImportAnalysis Analyse(string trackFile, IDictionary<StemType, string> stemFiles)
        {
            if (stemFiles == null || stemFiles.Count == 0) throw new ArgumentException("No stems to analyse.");

            var track = AudioInfo.Read(trackFile);
            if (track == null) throw new InvalidOperationException("Can't open the track: " + Bass.BASS_ErrorGetCode());

            var analysis = new StemImportAnalysis { TrackFrames = track.Frames, SampleRate = track.Rate };
            foreach (var stem in stemFiles)
            {
                var info = AudioInfo.Read(stem.Value);
                if (info == null)
                    throw new InvalidOperationException("Can't open " + Path.GetFileName(stem.Value) + ": " + Bass.BASS_ErrorGetCode());
                if (info.Rate != track.Rate)
                    throw new InvalidOperationException(Path.GetFileName(stem.Value) + " is " + info.Rate +
                                                        " Hz but the track is " + track.Rate + " Hz.");
                analysis.StemFrames[stem.Key] = info.Frames;
            }

            var window = (int)(WindowSeconds * track.Rate);
            var places = new[] { track.Frames / 3, track.Frames * 2 / 3 };
            foreach (var start in places)
            {
                if (start - MaxOffset < 0 || start + window + MaxOffset > track.Frames) continue;
                var place = MeasurePlace(trackFile, stemFiles.Values, start, window, track.Rate);
                if (place != null) analysis.Places.Add(place);
            }

            if (analysis.Places.Count == 0)
                throw new InvalidOperationException("The track is too short or too quiet to line the stems up.");

            return analysis;
        }

        /// <summary>
        ///     Writes each stem into the stems library, <paramref name="offsetFrames" /> later in the stem than in
        ///     the track (a positive offset trims the stem's start, a negative one pads it with silence), cut or
        ///     padded to the track's length. Replaces existing stems; each file is swapped in only once written.
        ///     A source can be a stem already in the library (to re-align it). Call it off the UI thread.
        /// </summary>
        public static void Import(string trackFile, string artist, string title, IDictionary<StemType, string> stemFiles,
            int offsetFrames)
        {
            var track = AudioInfo.Read(trackFile);
            if (track == null) throw new InvalidOperationException("Can't open the track: " + Bass.BASS_ErrorGetCode());

            var targets = stemFiles.ToDictionary(x => x.Key, x => StemLibrary.GetStemFile(artist, title, x.Key));
            if (targets.Values.Any(x => x == null)) throw new InvalidOperationException("No stems folder is set.");

            var written = new List<KeyValuePair<string, string>>(); // temp file -> target
            try
            {
                foreach (var stem in stemFiles)
                {
                    var target = targets[stem.Key];
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    var temp = target + ".importing";
                    WriteStem(stem.Value, temp, offsetFrames, track.Frames);

                    var check = AudioInfo.Read(temp);
                    if (check == null || check.Frames != track.Frames)
                        throw new InvalidOperationException("The " + stem.Key + " stem didn't come out the track's length.");
                    written.Add(new KeyValuePair<string, string>(temp, target));
                }

                // every stem is written: swap them all in
                foreach (var file in written)
                {
                    if (File.Exists(file.Value)) File.Replace(file.Key, file.Value, null, true);
                    else File.Move(file.Key, file.Value);
                }
            }
            finally
            {
                foreach (var file in written.Where(x => File.Exists(x.Key)))
                {
                    try { File.Delete(file.Key); }
                    catch { /* a stray .importing file is harmless */ }
                }
            }
        }

        // ---------- lining up ----------

        /// <summary>
        ///     At one place in the track: the offset where the track minus the sum of the stems is quietest,
        ///     and how much quieter it is than the track there. Null if the track is silent there.
        /// </summary>
        private static StemImportPlace MeasurePlace(string trackFile, IEnumerable<string> stemFiles, long start, int window,
            int rate)
        {
            // track from start - MaxOffset, so every offset in range is covered; the stems from start
            var original = ReadLeft(trackFile, start - MaxOffset, window + 2 * MaxOffset);
            var stems = new float[window];
            foreach (var file in stemFiles)
            {
                var stem = ReadLeft(file, start, window);
                for (var i = 0; i < stem.Length; i++) stems[i] += stem[i];
            }

            double trackEnergy = 0;
            for (var i = 0; i < window; i++)
            {
                var x = original[MaxOffset + i];
                trackEnergy += x * x;
            }
            var trackDb = Db(trackEnergy / window);
            if (trackDb < SilenceDb) return null;

            // offset d: stem frame (start + i) lines up with track frame (start + i - d)
            var best = 0;
            var bestEnergy = double.MaxValue;
            for (var d = -MaxOffset; d <= MaxOffset; d++)
            {
                var from = MaxOffset - d;
                double energy = 0;
                for (var i = 0; i < window && energy < bestEnergy; i++)
                {
                    var x = original[from + i] - stems[i];
                    energy += x * x;
                }
                if (energy < bestEnergy)
                {
                    bestEnergy = energy;
                    best = d;
                }
            }

            return new StemImportPlace
            {
                Seconds = (double)start / rate,
                OffsetFrames = best,
                MatchDb = trackDb - Db(bestEnergy / window)
            };
        }

        /// <summary>The left (or only) channel of <paramref name="frames" /> frames from a frame position, as float.</summary>
        private static float[] ReadLeft(string file, long startFrame, int frames)
        {
            var handle = Bass.BASS_StreamCreateFile(file, 0, 0,
                BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN);
            if (handle == 0) throw new InvalidOperationException("Can't open " + Path.GetFileName(file) + ": " + Bass.BASS_ErrorGetCode());

            try
            {
                var channels = Math.Max(1, Bass.BASS_ChannelGetInfo(handle).chans);
                Bass.BASS_ChannelSetPosition(handle, startFrame * 4L * channels, BASSMode.BASS_POS_BYTE);

                var data = new float[frames * channels];
                var buffer = new float[16384 * channels];
                var offset = 0;
                while (offset < data.Length)
                {
                    var got = Bass.BASS_ChannelGetData(handle, buffer, Math.Min(buffer.Length, data.Length - offset) * 4);
                    if (got <= 0) break;
                    Array.Copy(buffer, 0, data, offset, got / 4);
                    offset += got / 4;
                }

                var left = new float[frames];
                for (var i = 0; i < frames && i * channels < offset; i++) left[i] = data[i * channels];
                return left;
            }
            finally
            {
                Bass.BASS_StreamFree(handle);
            }
        }

        private static double Db(double meanSquare)
        {
            return 10 * Math.Log10(meanSquare + 1e-20);
        }

        // ---------- writing ----------

        /// <summary>
        ///     Decodes the source as 16-bit (so a 16-bit WAV's samples pass through untouched), skips or pads its
        ///     start by the offset and encodes exactly <paramref name="frames" /> frames to a FLAC file.
        /// </summary>
        private static void WriteStem(string source, string target, int offsetFrames, long frames)
        {
            var input = Bass.BASS_StreamCreateFile(source, 0, 0, BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN);
            if (input == 0) throw new InvalidOperationException("Can't open " + Path.GetFileName(source) + ": " + Bass.BASS_ErrorGetCode());

            var output = 0;
            var encoder = 0;
            try
            {
                var info = Bass.BASS_ChannelGetInfo(input);
                var channels = Math.Max(1, info.chans);
                var frameBytes = 2 * channels;

                // the encoder is fed by hand (BASS_Encode_Write), so it sits on a push stream that's never played
                output = Bass.BASS_StreamCreatePush(info.freq, channels, BASSFlag.BASS_STREAM_DECODE, IntPtr.Zero);
                if (output == 0) throw new InvalidOperationException("Can't create the encoder's stream: " + Bass.BASS_ErrorGetCode());

                encoder = BassEnc_Flac.BASS_Encode_FLAC_StartFile(output, "--compression-level-8", BASSEncode.BASS_ENCODE_DEFAULT, target);
                if (encoder == 0) throw new InvalidOperationException("Can't start the FLAC encoder: " + Bass.BASS_ErrorGetCode());

                long remaining = frames;
                var buffer = new byte[65536 - 65536 % frameBytes];

                if (offsetFrames > 0)
                    Bass.BASS_ChannelSetPosition(input, (long)offsetFrames * frameBytes, BASSMode.BASS_POS_BYTE);
                else if (offsetFrames < 0)
                    remaining -= WriteSilence(encoder, Math.Min(-offsetFrames, remaining), frameBytes, buffer);

                while (remaining > 0)
                {
                    var wanted = (int)Math.Min(buffer.Length, remaining * frameBytes);
                    var got = Bass.BASS_ChannelGetData(input, buffer, wanted);
                    if (got <= 0) break;
                    got -= got % frameBytes;
                    Write(encoder, buffer, got);
                    remaining -= got / frameBytes;
                }

                if (remaining > 0) WriteSilence(encoder, remaining, frameBytes, buffer); // the stem ended early

                BassEnc.BASS_Encode_Stop(encoder);
                encoder = 0;
            }
            finally
            {
                if (encoder != 0) BassEnc.BASS_Encode_Stop(encoder);
                if (output != 0) Bass.BASS_StreamFree(output);
                Bass.BASS_StreamFree(input);
            }
        }

        private static long WriteSilence(int encoder, long frames, int frameBytes, byte[] buffer)
        {
            Array.Clear(buffer, 0, buffer.Length);
            var left = frames;
            while (left > 0)
            {
                var bytes = (int)Math.Min(buffer.Length, left * frameBytes);
                Write(encoder, buffer, bytes);
                left -= bytes / frameBytes;
            }
            return frames;
        }

        private static void Write(int encoder, byte[] buffer, int length)
        {
            if (!BassEnc.BASS_Encode_Write(encoder, buffer, length))
                throw new InvalidOperationException("The FLAC encoder stopped: " + Bass.BASS_ErrorGetCode());
        }
    }

    /// <summary>How a set of stems lines up with a track.</summary>
    public class StemImportAnalysis
    {
        public long TrackFrames { get; set; }

        public int SampleRate { get; set; }

        public Dictionary<StemType, long> StemFrames { get; } = new Dictionary<StemType, long>();

        /// <summary>The places in the track that were measured (silent ones are left out).</summary>
        public List<StemImportPlace> Places { get; } = new List<StemImportPlace>();

        /// <summary>The offset to import with: how many samples later the audio is in the stems than in the track.</summary>
        public int OffsetFrames => Places[0].OffsetFrames;

        public double OffsetMilliseconds => OffsetFrames * 1000.0 / SampleRate;

        /// <summary>The worst place's match: how much quieter track − stems is than the track.</summary>
        public double MatchDb => Places.Min(x => x.MatchDb);

        /// <summary>Every place measured gives the same offset (no drift).</summary>
        public bool Consistent => Places.All(x => x.OffsetFrames == OffsetFrames);

        public bool IsGoodMatch => Consistent && MatchDb >= StemImporter.GoodMatchDb;
    }

    public class StemImportPlace
    {
        public double Seconds { get; set; }

        public int OffsetFrames { get; set; }

        public double MatchDb { get; set; }
    }
}
