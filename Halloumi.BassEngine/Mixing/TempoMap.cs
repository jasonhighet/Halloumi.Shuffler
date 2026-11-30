using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Halloumi.Shuffler.AudioEngine.Mixing
{
    /// <summary>"Beat n of the track is at this many seconds" (docs/loop-stems.md, "The tempo map").</summary>
    public sealed class BeatMarker
    {
        public BeatMarker(int beat, double seconds)
        {
            Beat = beat;
            Seconds = seconds;
        }

        public int Beat { get; }

        public double Seconds { get; }
    }

    /// <summary>
    ///     Where every beat of a track is, so something can play in time with it even if its tempo drifts
    ///     (docs/loop-stems.md, "The tempo map"). A list of beat markers, in the track's file time (before
    ///     Shuffler's tempo change). Beat 0 is the first beat of a bar (4/4: a bar every 4 beats from there).
    ///     Edited as bar markers (<see cref="AddBarMarker" />): each marker is the first beat of a bar, and the first
    ///     marker is beat 0.
    ///     <para>
    ///         Between two markers the tempo is constant; before the first and after the last, the tempo of the
    ///         nearest section carries on. With one marker the tempo is <see cref="Bpm" />. So a marker only
    ///         changes the two sections either side of it.
    ///     </para>
    ///     <para>Pure arithmetic, no BASS. Not thread-safe: hand another thread a <see cref="Clone" />.</para>
    /// </summary>
    public sealed class TempoMap
    {
        public const int BeatsPerBar = 4;

        /// <summary>Two markers can't be closer than this many seconds per beat between them (300 BPM).</summary>
        private const double MinBeatSeconds = 0.2;

        private readonly List<BeatMarker> _markers = new List<BeatMarker>();
        private double _bpm;

        /// <summary>A map with one marker: beat 0 at the position, at a constant tempo.</summary>
        public TempoMap(double barOneSeconds, double bpm)
        {
            if (bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
            _bpm = bpm;
            _markers.Add(new BeatMarker(0, barOneSeconds));
        }

        private TempoMap()
        {
        }

        /// <summary>The markers, in beat order (always at least one).</summary>
        public IReadOnlyList<BeatMarker> Markers => _markers;

        /// <summary>The tempo when there is only one marker (and the tempo it was made with).</summary>
        public double Bpm => _bpm;

        /// <summary>
        ///     The average tempo: beats from the first marker to the last over the time between them, or
        ///     <see cref="Bpm" /> with only one marker.
        /// </summary>
        public double AverageBpm
        {
            get
            {
                if (_markers.Count < 2) return _bpm;
                var first = _markers[0];
                var last = _markers[_markers.Count - 1];
                return (last.Beat - first.Beat) * 60.0 / (last.Seconds - first.Seconds);
            }
        }

        public TempoMap Clone()
        {
            var clone = new TempoMap { _bpm = _bpm };
            clone._markers.AddRange(_markers);
            return clone;
        }

        /// <summary>Where a beat is, in seconds (a fraction of a beat gives a position between beats).</summary>
        public double TimeOfBeat(double beat)
        {
            var section = SectionAtBeat(beat);
            return section.Item1.Seconds + (beat - section.Item1.Beat) * section.Item2;
        }

        /// <summary>Which beat a position is at, as a fraction (2.5 is halfway between beats 2 and 3).</summary>
        public double BeatAt(double seconds)
        {
            var section = SectionAtTime(seconds);
            return section.Item1.Beat + (seconds - section.Item1.Seconds) / section.Item2;
        }

        /// <summary>The tempo at a position.</summary>
        public double BpmAt(double seconds)
        {
            return 60.0 / SectionAtTime(seconds).Item2;
        }

        /// <summary>The beat nearest a position.</summary>
        public int NearestBeat(double seconds)
        {
            return (int) Math.Round(BeatAt(seconds));
        }

        public static bool IsBarStart(int beat)
        {
            return ((beat % BeatsPerBar) + BeatsPerBar) % BeatsPerBar == 0;
        }

        /// <summary>The marker on a beat, or null.</summary>
        public BeatMarker MarkerAt(int beat)
        {
            return _markers.FirstOrDefault(x => x.Beat == beat);
        }

        /// <summary>
        ///     Puts a beat at a position: adds a marker for it, or moves the one it has. Refused (false) if the
        ///     beat would end up at or before an earlier beat's marker, or at or after a later one's (closer than
        ///     300 BPM), because markers must stay in order.
        /// </summary>
        public bool SetMarker(int beat, double seconds)
        {
            var before = _markers.LastOrDefault(x => x.Beat < beat);
            var after = _markers.FirstOrDefault(x => x.Beat > beat);
            if (before != null && (seconds - before.Seconds) / (beat - before.Beat) < MinBeatSeconds) return false;
            if (after != null && (after.Seconds - seconds) / (after.Beat - beat) < MinBeatSeconds) return false;

            if (_markers.Count == 1 && _markers[0].Beat == beat)
            {
                _markers[0] = new BeatMarker(beat, seconds);
                return true;
            }

            _markers.RemoveAll(x => x.Beat == beat);
            _markers.Add(new BeatMarker(beat, seconds));
            _markers.Sort((x, y) => x.Beat.CompareTo(y.Beat));

            // keep the one-marker tempo in step, for if markers are removed down to one again
            if (_markers.Count >= 2) _bpm = AverageBpm;
            return true;
        }

        /// <summary>Removes a marker. The last one can't be removed. Beats around it follow its neighbours.</summary>
        public bool RemoveMarker(int beat)
        {
            if (_markers.Count <= 1) return false;

            // with one marker left, the tempo is the tempo there was around the one removed
            var tempo = 60.0 / SectionAtBeat(beat).Item2;
            if (_markers.RemoveAll(x => x.Beat == beat) == 0) return false;
            _bpm = _markers.Count >= 2 ? AverageBpm : tempo;
            Renumber();
            return true;
        }

        /// <summary>
        ///     Adds a bar marker: the first beat of a bar is at this position (docs/loop-stems.md, "Editing it").
        ///     Nothing already marked moves. The bars from the markers either side are counted at the tempo of the
        ///     section it lands in (or, outside the markers, of the nearest section), so the markers after it are
        ///     renumbered if the new count differs. Refused (false) if it's within half a bar of a marker.
        /// </summary>
        public bool AddBarMarker(double seconds)
        {
            if (_markers.Any(x => Math.Abs(x.Seconds - seconds) < 1e-6)) return false;

            var barSeconds = BeatsPerBar * SectionAtTime(seconds).Item2;
            var first = _markers[0];
            var last = _markers[_markers.Count - 1];

            if (seconds < first.Seconds)
            {
                var bars = (int) Math.Round((first.Seconds - seconds) / barSeconds);
                if (bars < 1) return false;
                _markers.Insert(0, new BeatMarker(first.Beat - bars * BeatsPerBar, seconds));
            }
            else if (seconds > last.Seconds)
            {
                var bars = (int) Math.Round((seconds - last.Seconds) / barSeconds);
                if (bars < 1) return false;
                _markers.Add(new BeatMarker(last.Beat + bars * BeatsPerBar, seconds));
            }
            else
            {
                var index = SectionIndexAt(seconds);
                var from = _markers[index];
                var to = _markers[index + 1];
                var barsBefore = (int) Math.Round((seconds - from.Seconds) / barSeconds);
                var barsAfter = (int) Math.Round((to.Seconds - seconds) / barSeconds);
                if (barsBefore < 1 || barsAfter < 1) return false;

                var beat = from.Beat + barsBefore * BeatsPerBar;
                var shift = beat + barsAfter * BeatsPerBar - to.Beat;
                for (var i = index + 1; i < _markers.Count; i++)
                    _markers[i] = new BeatMarker(_markers[i].Beat + shift, _markers[i].Seconds);
                _markers.Insert(index + 1, new BeatMarker(beat, seconds));
            }

            Renumber();
            if (_markers.Count >= 2) _bpm = AverageBpm;
            return true;
        }

        /// <summary>
        ///     Moves a marker to a new position, keeping its beat (the bar count either side stays the same). Refused
        ///     if it would pass a neighbour.
        /// </summary>
        public bool MoveMarker(int beat, double seconds)
        {
            return MarkerAt(beat) != null && SetMarker(beat, seconds);
        }

        /// <summary>
        ///     The section (from marker index to index + 1) a position is in, or -1 before the first marker or after
        ///     the last.
        /// </summary>
        public int SectionIndexAt(double seconds)
        {
            for (var i = 0; i + 1 < _markers.Count; i++)
            {
                if (seconds >= _markers[i].Seconds && seconds < _markers[i + 1].Seconds) return i;
            }
            return -1;
        }

        /// <summary>Bars from marker index to index + 1 (a fraction if they aren't a whole number of bars apart).</summary>
        public double SectionBars(int index)
        {
            return (_markers[index + 1].Beat - _markers[index].Beat) / (double) BeatsPerBar;
        }

        /// <summary>
        ///     One more bar (or one fewer) between marker index and index + 1: the markers after it are renumbered,
        ///     and none of them moves. Refused if it would leave no bar, or a tempo over 300 BPM.
        /// </summary>
        public bool ChangeSectionBars(int index, int bars)
        {
            if (index < 0 || index + 1 >= _markers.Count) return false;

            var from = _markers[index];
            var to = _markers[index + 1];
            var beats = to.Beat - from.Beat + bars * BeatsPerBar;
            if (beats < 1 || (to.Seconds - from.Seconds) / beats < MinBeatSeconds) return false;

            for (var i = index + 1; i < _markers.Count; i++)
                _markers[i] = new BeatMarker(_markers[i].Beat + bars * BeatsPerBar, _markers[i].Seconds);
            _bpm = AverageBpm;
            return true;
        }

        /// <summary>The first marker is beat 0: the first beat of bar 1.</summary>
        private void Renumber()
        {
            var first = _markers[0].Beat;
            if (first == 0) return;
            for (var i = 0; i < _markers.Count; i++)
                _markers[i] = new BeatMarker(_markers[i].Beat - first, _markers[i].Seconds);
        }

        // ---------- saving: "beat:seconds,beat:seconds" (no ';' or '=': it's stored in the extended attributes) ----------

        public string MarkersText()
        {
            var text = new StringBuilder();
            foreach (var marker in _markers)
            {
                if (text.Length > 0) text.Append(',');
                text.Append(marker.Beat.ToString(CultureInfo.InvariantCulture));
                text.Append(':');
                text.Append(marker.Seconds.ToString("0.0000", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        public string BpmText()
        {
            return _bpm.ToString("0.0000", CultureInfo.InvariantCulture);
        }

        /// <summary>Reads a map saved with <see cref="MarkersText" /> and <see cref="BpmText" />; null if it isn't one.</summary>
        public static TempoMap Parse(string markers, string bpm)
        {
            if (string.IsNullOrWhiteSpace(markers)) return null;

            double tempo;
            if (!double.TryParse(bpm, NumberStyles.Float, CultureInfo.InvariantCulture, out tempo) || tempo <= 0)
                return null;

            var map = new TempoMap { _bpm = tempo };
            foreach (var item in markers.Split(','))
            {
                var parts = item.Split(':');
                int beat;
                double seconds;
                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out beat) ||
                    !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
                    return null;
                if (map._markers.Any(x => x.Beat == beat)) continue;
                map._markers.Add(new BeatMarker(beat, seconds));
            }
            if (map._markers.Count == 0) return null;

            map._markers.Sort((x, y) => x.Beat.CompareTo(y.Beat));
            for (var i = 1; i < map._markers.Count; i++)
            {
                if (map._markers[i].Seconds <= map._markers[i - 1].Seconds) return null;
            }
            return map;
        }

        // ---------- sections ----------

        /// <summary>The marker a beat is counted from, and the seconds per beat there.</summary>
        private Tuple<BeatMarker, double> SectionAtBeat(double beat)
        {
            if (_markers.Count == 1) return Tuple.Create(_markers[0], 60.0 / _bpm);

            var index = 0;
            while (index < _markers.Count - 2 && beat >= _markers[index + 1].Beat) index++;
            return Section(index);
        }

        private Tuple<BeatMarker, double> SectionAtTime(double seconds)
        {
            if (_markers.Count == 1) return Tuple.Create(_markers[0], 60.0 / _bpm);

            var index = 0;
            while (index < _markers.Count - 2 && seconds >= _markers[index + 1].Seconds) index++;
            return Section(index);
        }

        /// <summary>The section from marker index to index + 1 (the first and last carry on past the ends).</summary>
        private Tuple<BeatMarker, double> Section(int index)
        {
            var from = _markers[index];
            var to = _markers[index + 1];
            return Tuple.Create(from, (to.Seconds - from.Seconds) / (to.Beat - from.Beat));
        }
    }
}
