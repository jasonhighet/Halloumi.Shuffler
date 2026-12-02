using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.AudioEngine.Loops
{
    /// <summary>A track's four loop slots (docs/loop-stems.md, "Loop slots").</summary>
    public enum LoopSlotType
    {
        Perc1,
        Perc2,
        Extra1,
        Extra2
    }

    /// <summary>
    ///     A loop kept on a track (docs/loop-stems.md, "Loop slots (step 4)"): which loop, how it's laid over the
    ///     track, and the tempo map it was rendered against. Saved with the track's extended attributes, under
    ///     <see cref="Key" />.
    /// </summary>
    public sealed class LoopSlot
    {
        public const float DefaultLevel = 0.8f;

        public LoopSlot(LoopSlotType type)
        {
            Type = type;
        }

        public LoopSlotType Type { get; }

        /// <summary>The loop's file.</summary>
        public string File { get; set; }

        public int Bars { get; set; } = 1;

        /// <summary>The loop's tempo as it lines up with the track (CastingCouch's, halved or doubled), if known.</summary>
        public double? Bpm { get; set; }

        public double OffsetSeconds { get; set; }

        /// <summary>The track bar the loop's bar 1 lines up with (0 is the tempo map's bar 1).</summary>
        public int StartBar { get; set; }

        /// <summary>The transpose: the automatic shift to the track's key plus any change by hand.</summary>
        public int Semitones { get; set; }

        /// <summary>Its level against the track, when played (not rendered in).</summary>
        public float Level { get; set; } = DefaultLevel;

        /// <summary>The tempo map it was rendered against (<see cref="LoopSlots.MapStamp" />); empty if never rendered.</summary>
        public string RenderedMap { get; set; } = "";

        /// <summary>Perc slots are drums and percussion: stretched in short pieces, pushed to the dub delay.</summary>
        public bool IsPercussion => Type == LoopSlotType.Perc1 || Type == LoopSlotType.Perc2;

        /// <summary>"Perc 1", "Extra 2".</summary>
        public string Name => LoopSlots.NameOf(Type);

        /// <summary>The extended attribute it's saved under: "LoopPerc1".</summary>
        public string Key => LoopSlots.KeyOf(Type);

        public LoopSource ToSource()
        {
            return new LoopSource
            {
                File = File,
                Bars = Math.Max(1, Bars),
                Bpm = Bpm,
                OffsetSeconds = OffsetSeconds,
                StartBar = StartBar,
                Semitones = Semitones,
                Percussive = IsPercussion
            };
        }

        public LoopSlot Clone()
        {
            return (LoopSlot) MemberwiseClone();
        }

        // ---------- saving: "file:<escaped path>,bars:4,bpm:75.0000,..." (no ';' or '=': it's an extended attribute) ----------

        public string ToText()
        {
            var parts = new List<string>
            {
                "file:" + Uri.EscapeDataString(File ?? ""),
                "bars:" + Bars.ToString(CultureInfo.InvariantCulture),
                "offset:" + OffsetSeconds.ToString("0.0000", CultureInfo.InvariantCulture),
                "start:" + StartBar.ToString(CultureInfo.InvariantCulture),
                "st:" + Semitones.ToString(CultureInfo.InvariantCulture),
                "level:" + Level.ToString("0.000", CultureInfo.InvariantCulture),
                "map:" + RenderedMap
            };
            if (Bpm.HasValue) parts.Add("bpm:" + Bpm.Value.ToString("0.0000", CultureInfo.InvariantCulture));
            return string.Join(",", parts);
        }

        /// <summary>Reads <see cref="ToText" />; null if it isn't a slot.</summary>
        public static LoopSlot Parse(LoopSlotType type, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            var slot = new LoopSlot(type);
            foreach (var part in text.Split(','))
            {
                var colon = part.IndexOf(':');
                if (colon <= 0) continue;
                var name = part.Substring(0, colon).Trim();
                var value = part.Substring(colon + 1).Trim();

                switch (name)
                {
                    case "file":
                        slot.File = Uri.UnescapeDataString(value);
                        break;
                    case "bars":
                        slot.Bars = Math.Max(1, ParseInt(value, 1));
                        break;
                    case "bpm":
                        double bpm;
                        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out bpm) && bpm > 0) slot.Bpm = bpm;
                        break;
                    case "offset":
                        slot.OffsetSeconds = ParseDouble(value, 0);
                        break;
                    case "start":
                        slot.StartBar = ParseInt(value, 0);
                        break;
                    case "st":
                        slot.Semitones = ParseInt(value, 0);
                        break;
                    case "level":
                        slot.Level = (float) ParseDouble(value, DefaultLevel);
                        break;
                    case "map":
                        slot.RenderedMap = value;
                        break;
                }
            }

            return string.IsNullOrEmpty(slot.File) ? null : slot;
        }

        private static int ParseInt(string value, int fallback)
        {
            int result;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }

        private static double ParseDouble(string value, double fallback)
        {
            double result;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }
    }

    /// <summary>
    ///     Loading, saving and rendering a track's loop slots (docs/loop-stems.md, "Loop slots (step 4)"). Slots
    ///     are saved straight away, with the track's extended attributes; the renders are FLAC files in the stems
    ///     folder, next to the track's stems.
    /// </summary>
    public static class LoopSlots
    {
        public static IReadOnlyList<LoopSlotType> AllTypes { get; } =
            new[] { LoopSlotType.Perc1, LoopSlotType.Perc2, LoopSlotType.Extra1, LoopSlotType.Extra2 };

        /// <summary>The extended attributes the slots are saved under (kept when Shuffler Details saves the rest).</summary>
        public static IReadOnlyList<string> Keys { get; } = AllTypes.Select(KeyOf).ToArray();

        public static string NameOf(LoopSlotType type)
        {
            switch (type)
            {
                case LoopSlotType.Perc1: return "Perc 1";
                case LoopSlotType.Perc2: return "Perc 2";
                case LoopSlotType.Extra1: return "Extra 1";
                default: return "Extra 2";
            }
        }

        public static string KeyOf(LoopSlotType type)
        {
            return "Loop" + type;
        }

        /// <summary>The track's slots that hold a loop.</summary>
        public static Dictionary<LoopSlotType, LoopSlot> Load(string trackDescription)
        {
            var slots = new Dictionary<LoopSlotType, LoopSlot>();
            var attributes = ExtendedAttributesHelper.GetExtendedAttributes(trackDescription);
            if (attributes == null) return slots;

            foreach (var type in AllTypes)
            {
                string text;
                if (!attributes.TryGetValue(KeyOf(type), out text)) continue;
                var slot = LoopSlot.Parse(type, text);
                if (slot != null) slots[type] = slot;
            }
            return slots;
        }

        /// <summary>Saves a slot (null empties it), straight away.</summary>
        public static void Save(string trackDescription, LoopSlotType type, LoopSlot slot)
        {
            ExtendedAttributesHelper.SetExtendedAttribute(trackDescription, KeyOf(type), slot?.ToText());
            ExtendedAttributesHelper.SaveToDatabaseInBackground();
        }

        /// <summary>Where a slot's render is: "&lt;StemsFolder&gt;\Artist\Title [Loop Perc 1].flac". Null without a stems folder.</summary>
        public static string GetRenderFile(string artist, string title, LoopSlotType type)
        {
            if (string.IsNullOrWhiteSpace(StemLibrary.Folder)) return null;
            return Path.Combine(StemLibrary.Folder, StemLibrary.CleanName(artist),
                StemLibrary.CleanName(title) + " [Loop " + NameOf(type) + "]" + StemLibrary.Extension);
        }

        /// <summary>
        ///     The tempo map a loaded track's loops are laid onto: its saved beat map, or, without one, a steady map
        ///     assumed from its fades (<see cref="AssumeSteadyTempo" />). Null if there's nothing to go on.
        /// </summary>
        public static TempoMap GetTempoMap(Models.Track track, out bool assumed)
        {
            assumed = false;
            if (track == null) return null;
            if (track.TempoMap != null) return track.TempoMap;

            var map = AssumeSteadyTempo(track);
            assumed = map != null;
            return map;
        }

        /// <summary>
        ///     A beat map for a track with a steady beat (drum and bass, house), so it needs no bar markers
        ///     (docs/loop-stems.md, "Tracks without a beat map"). Bar 1 is the start of the fade-in. With a fade-out,
        ///     the beats from the fade-in's start to the fade-out's start are counted at the fades' average tempo: a
        ///     whole number of bars puts a second marker there, otherwise the tempo is set so the fade-out still
        ///     lands on a beat. Either way the beat can't drift away over the track. The tempo is Shuffler's
        ///     normalised one (68-136: drum and bass at 174 is 87), as the loops are. Needs the track's audio loaded
        ///     (for the positions in seconds).
        /// </summary>
        public static TempoMap AssumeSteadyTempo(Models.Track track)
        {
            if (track == null || !track.IsAudioLoaded()) return null;

            // normalised to 68-136, as every BPM in Shuffler (and its loop library) is
            if (track.FadeInLengthSeconds <= 0)
                return track.TagBpm > 0 ? new TempoMap(0, (double) BpmHelper.NormaliseBpm(track.TagBpm * track.BpmAdjustmentRatio)) : null;

            var inBpm = (double) track.StartBpm;
            if (inBpm <= 0) return null;
            var outBpm = track.FadeOutLengthSeconds > 0 ? (double) track.EndBpm : inBpm;

            var inStart = track.SamplesToSeconds(track.FadeInStart);
            var map = new TempoMap(inStart, inBpm);

            var outStart = track.SamplesToSeconds(track.FadeOutStart);
            if (track.FadeOutLengthSeconds <= 0 || outStart <= inStart + 1) return map;

            var gap = outStart - inStart;
            var beats = (int) Math.Round(gap / ((60.0 / inBpm + 60.0 / outBpm) / 2));
            if (beats < 4) return map;

            if (TempoMap.IsBarStart(beats) && map.SetMarker(beats, outStart)) return map;
            return new TempoMap(inStart, beats * 60.0 / gap);
        }

        /// <summary>
        ///     A short fingerprint of a tempo map, to notice a render made against a map that has changed since.
        /// </summary>
        public static string MapStamp(TempoMap map)
        {
            if (map == null) return "";
            // "v2": loops restart on every bar marker (2026-12-01), so renders from before are out of date
            var text = "v2|" + map.MarkersText() + "|" + map.BpmText();

            // FNV-1a, 32 bits: stable between runs (string.GetHashCode isn't guaranteed to be)
            unchecked
            {
                var hash = 2166136261;
                foreach (var c in text)
                {
                    hash ^= c;
                    hash *= 16777619;
                }
                return hash.ToString("x8");
            }
        }

        /// <summary>
        ///     Renders a slot's loop over the whole track to its file, against the map, and records the map. Takes
        ///     seconds: call it off the UI thread. Doesn't save the slot.
        /// </summary>
        public static void Render(LoopSlot slot, TempoMap map, string trackFile, string artist, string title)
        {
            var target = GetRenderFile(artist, title, slot.Type);
            if (target == null) throw new InvalidOperationException("No stems folder is set (Settings), so loops can't be rendered.");
            if (!System.IO.File.Exists(slot.File)) throw new InvalidOperationException("The loop file isn't there: " + slot.File);

            LoopRenderer.RenderTrackFile(slot.ToSource(), map, trackFile, target);
            slot.RenderedMap = MapStamp(map);
        }

        /// <summary>Deletes a slot's render, if there is one.</summary>
        public static void DeleteRender(string artist, string title, LoopSlotType type)
        {
            var file = GetRenderFile(artist, title, type);
            if (file != null && System.IO.File.Exists(file)) System.IO.File.Delete(file);
        }
    }
}
