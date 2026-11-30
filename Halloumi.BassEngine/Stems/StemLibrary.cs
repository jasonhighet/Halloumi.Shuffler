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
    ///     &lt;Folder&gt;\&lt;Artist&gt;\&lt;Title&gt; [Vocals].flac. A track has stems when its Vocals and
    ///     Instrumental are there, and is split when its Drums, Bass and Other are there too; every stem used must be
    ///     exactly the track's length. Stems are aligned to the track when they're imported
    ///     (<see cref="StemImporter" />), so a length that doesn't match means a stem that wasn't imported that way.
    ///     See docs/stems.md.
    /// </summary>
    public static class StemLibrary
    {
        public const string Extension = ".flac";

        /// <summary>The stems library folder. Empty means no stems.</summary>
        public static string Folder { get; set; } = "";

        public static IReadOnlyList<StemType> AllTypes { get; } =
            Enum.GetValues(typeof(StemType)).Cast<StemType>().ToList();

        /// <summary>The stems every track with stems has.</summary>
        public static IReadOnlyList<StemType> BasicTypes { get; } = new[] { StemType.Vocals, StemType.Instrumental };

        /// <summary>The stems a split track also has, made from its instrumental.</summary>
        public static IReadOnlyList<StemType> SplitTypes { get; } = new[] { StemType.Drums, StemType.Bass, StemType.Other };

        /// <summary>
        ///     Which stems to use, from the ones found: all five when the track is split, otherwise vocals and
        ///     instrumental. Null (and why) when the vocals or instrumental are missing.
        /// </summary>
        internal static IReadOnlyList<StemType> UsableTypes(ICollection<StemType> found, out string note)
        {
            note = null;
            if (found.Count == 0)
            {
                note = "No stems.";
                return null;
            }

            var missing = BasicTypes.Where(x => !found.Contains(x)).ToList();
            if (missing.Count > 0)
            {
                note = "Missing the " + string.Join(", ", missing) + " stem.";
                return null;
            }

            var splitFound = SplitTypes.Where(found.Contains).ToList();
            if (splitFound.Count == SplitTypes.Count) return AllTypes;

            if (splitFound.Count > 0)
                note = "Missing the " + string.Join(", ", SplitTypes.Except(splitFound)) + " stem, so it isn't split.";
            return BasicTypes;
        }

        /// <summary>Where a track's stem is, or would be saved. Null when no stems folder is set.</summary>
        public static string GetStemFile(string artist, string title, StemType type)
        {
            if (string.IsNullOrWhiteSpace(Folder)) return null;
            return Path.Combine(Folder, CleanName(artist), CleanName(title) + " [" + type + "]" + Extension);
        }

        /// <summary>
        ///     Which stems the track has in the library, from which files are there: quick enough for a list of tracks,
        ///     as nothing is decoded, so the stems' lengths aren't checked (<see cref="GetStatus" /> does that).
        /// </summary>
        public static StemKind GetKind(string artist, string title)
        {
            if (string.IsNullOrWhiteSpace(Folder)) return StemKind.None;

            if (!BasicTypes.All(x => File.Exists(GetStemFile(artist, title, x)))) return StemKind.None;
            return SplitTypes.All(x => File.Exists(GetStemFile(artist, title, x)))
                ? StemKind.Split
                : StemKind.VocalsAndInstrumental;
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

            string note;
            var types = UsableTypes(status.Found, out note);
            if (types == null) return status.Fail(note);

            var track = AudioInfo.Read(trackFile);
            if (track == null) return status.Fail("Can't open the track: " + Bass.BASS_ErrorGetCode());

            foreach (var type in types)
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
            status.Types.AddRange(types);
            status.Message = Describe(types) + (note == null ? "" : " " + note);
            return status;
        }

        /// <summary>"Stems: Vocals, Drums, Bass, Other." or "Stems: Vocals, Instrumental."</summary>
        internal static string Describe(IReadOnlyList<StemType> types)
        {
            return "Stems: " + string.Join(", ", DubChannel.For(types.Count == AllTypes.Count)) + ".";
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

    /// <summary>Which stems a track has in the stems library (<see cref="StemLibrary.GetKind" />).</summary>
    public enum StemKind
    {
        /// <summary>No stems, or not its vocals and instrumental both.</summary>
        None,

        /// <summary>Vocals and instrumental.</summary>
        VocalsAndInstrumental,

        /// <summary>Vocals and instrumental, with the instrumental split into drums, bass and other.</summary>
        Split
    }

    /// <summary>Whether a track has stems that can be used, and if not, why not.</summary>
    public class StemStatus
    {
        public bool Available { get; set; }

        /// <summary>The stems that are in the library (whether or not they can be used).</summary>
        public List<StemType> Found { get; } = new List<StemType>();

        /// <summary>The stems that are used: vocals and instrumental, plus drums, bass and other when split. Empty when not <see cref="Available" />.</summary>
        public List<StemType> Types { get; } = new List<StemType>();

        /// <summary>Has drums, bass and other as well as vocals and instrumental.</summary>
        public bool IsSplit => Available && Types.Count == StemLibrary.AllTypes.Count;

        /// <summary>Has its vocals and instrumental in the library (whether or not they can be used), so it can be split.</summary>
        public bool HasBasicStems => StemLibrary.BasicTypes.All(Found.Contains);

        /// <summary>Has drums, bass and other in the library (whether or not they can be used).</summary>
        public bool HasSplitStems => StemLibrary.SplitTypes.All(Found.Contains);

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
