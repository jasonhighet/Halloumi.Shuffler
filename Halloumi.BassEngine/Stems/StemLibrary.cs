using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     The stems library: pre-rendered stems found by artist and title,
    ///     &lt;Folder&gt;\&lt;Artist&gt;\&lt;Title&gt; [Vocals].flac. A track has stems when every
    ///     <see cref="StemType" /> is there and each is exactly the track's length. Stems are aligned to the
    ///     track when they're imported (<see cref="StemImporter" />), so a length that doesn't match means a stem
    ///     that wasn't imported that way. See docs/stems.md.
    /// </summary>
    public static class StemLibrary
    {
        public const string Extension = ".flac";

        /// <summary>The stems library folder. Empty means no stems.</summary>
        public static string Folder { get; set; } = "";

        public static IReadOnlyList<StemType> AllTypes { get; } =
            Enum.GetValues(typeof(StemType)).Cast<StemType>().ToList();

        /// <summary>Where a track's stem is, or would be saved. Null when no stems folder is set.</summary>
        public static string GetStemFile(string artist, string title, StemType type)
        {
            if (string.IsNullOrWhiteSpace(Folder)) return null;
            return Path.Combine(Folder, CleanName(artist), CleanName(title) + " [" + type + "]" + Extension);
        }

        /// <summary>
        ///     Which of the track's stems are there and whether they can be used. Decodes the track's length with
        ///     BASS (the audio engine must be running).
        /// </summary>
        public static StemStatus GetStatus(string trackFile, string artist, string title)
        {
            var status = new StemStatus();

            if (string.IsNullOrWhiteSpace(Folder))
                return status.Fail("No stems folder is set (Settings).");
            if (!AudioEngineHelper.FlacSupported)
                return status.Fail("bassflac.dll isn't loaded, so stems can't be played.");

            foreach (var type in AllTypes)
            {
                var file = GetStemFile(artist, title, type);
                if (File.Exists(file)) status.Found.Add(type);
            }

            if (status.Found.Count == 0) return status.Fail("No stems.");

            var missing = AllTypes.Except(status.Found).ToList();
            if (missing.Count > 0)
                return status.Fail("Missing the " + string.Join(", ", missing) + " stem.");

            var track = AudioInfo.Read(trackFile);
            if (track == null) return status.Fail("Can't open the track: " + Bass.BASS_ErrorGetCode());

            foreach (var type in status.Found)
            {
                var stem = AudioInfo.Read(GetStemFile(artist, title, type));
                if (stem == null) return status.Fail("Can't open the " + type + " stem: " + Bass.BASS_ErrorGetCode());

                if (stem.Rate != track.Rate)
                    return status.Fail("The " + type + " stem is " + stem.Rate + " Hz but the track is " + track.Rate +
                                       " Hz. Import it again.");

                if (stem.Frames != track.Frames)
                {
                    var difference = stem.Frames - track.Frames;
                    return status.Fail("The " + type + " stem is " + Math.Abs(difference) + " samples " +
                                       (difference > 0 ? "longer" : "shorter") + " than the track. Import it again.");
                }
            }

            status.Available = true;
            status.Message = "Stems: " + string.Join(", ", status.Found) + ".";
            return status;
        }

        /// <summary>
        ///     Makes an artist or title usable as a file or folder name. The same everywhere, so stems are found
        ///     where they were saved. Double spaces and the like are kept: the name follows the tags exactly.
        /// </summary>
        public static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_";

            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();

            // Windows drops trailing dots and spaces from file and folder names
            var cleaned = new string(chars).TrimEnd('.', ' ');
            return cleaned.Length == 0 ? "_" : cleaned;
        }
    }

    /// <summary>Whether a track has stems that can be used, and if not, why not.</summary>
    public class StemStatus
    {
        public bool Available { get; set; }

        /// <summary>The stems that are in the library (whether or not they can be used).</summary>
        public List<StemType> Found { get; } = new List<StemType>();

        public string Message { get; set; }

        internal StemStatus Fail(string message)
        {
            Available = false;
            Message = message;
            return this;
        }
    }

    /// <summary>A file's length and format, as BASS decodes it for playback.</summary>
    internal class AudioInfo
    {
        public int Rate { get; private set; }

        public int Channels { get; private set; }

        public long Frames { get; private set; }

        /// <summary>Null if BASS can't open the file.</summary>
        public static AudioInfo Read(string file)
        {
            // the same flags the engine plays with (AudioStreamHelper.LoadAudio), so the length is the same
            var handle = Bass.BASS_StreamCreateFile(file, 0, 0,
                BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN);
            if (handle == 0) return null;

            try
            {
                var info = Bass.BASS_ChannelGetInfo(handle);
                var channels = Math.Max(1, info.chans);
                return new AudioInfo
                {
                    Rate = info.freq,
                    Channels = channels,
                    Frames = Bass.BASS_ChannelGetLength(handle) / (4L * channels)
                };
            }
            finally
            {
                Bass.BASS_StreamFree(handle);
            }
        }
    }
}
