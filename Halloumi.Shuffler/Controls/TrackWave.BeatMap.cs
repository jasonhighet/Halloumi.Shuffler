using System;
using System.Drawing;
using System.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Button = Halloumi.Common.Windows.Controls.Button;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    ///     Beat map mode (docs/loop-stems.md, "Editing it, in Shuffler Details"): the track's tempo map drawn over
    ///     the waveform, a line per beat and a heavier one per bar. The map is built from bar markers: right-click
    ///     where a bar starts, Set Bar Marker (it goes at the red cursor, like Set Fade-In Start); drag a marker to
    ///     move it (snaps to the beat if Snap is on; Ctrl reverses it). The bars between markers are counted, and the beats spread evenly between them. The grid
    ///     itself can't be dragged, and nothing that wasn't marked by hand is ever fixed in place.
    ///     Right-click to remove a marker, put a bar more or fewer in a section, or clear the map.
    ///     While beat map mode is on, the fade sections can't be dragged.
    /// </summary>
    public partial class TrackWave
    {
        private const int NoBeat = int.MinValue;

        private static readonly Color MapBeatColor = Color.FromArgb(90, 255, 200, 60);
        private static readonly Color MapBarColor = Color.FromArgb(210, 255, 200, 60);
        private static readonly Color MapBarOneColor = Color.FromArgb(255, 255, 90, 200);
        private static readonly Color MapMarkerColor = Color.FromArgb(255, 255, 240, 120);
        private static readonly Color HitColor = Color.FromArgb(160, 90, 220, 255);

        private bool _beatMapMode;
        private bool _clicks;

        // the map shown before it has been edited (not saved unless it is changed)
        private TempoMap _draftMap;

        private int _dragBeat = NoBeat;
        private long _contextPosition = -1;

        private Button _btnBeatMap;
        private Button _btnFindLoops;
        private Button _btnClicks;
        private ToolStripItem[] _beatMapMenuItems;
        private ToolStripMenuItem _mnuAddMarker;
        private ToolStripMenuItem _mnuRemoveMarker;
        private ToolStripMenuItem _mnuMoreBars;
        private ToolStripMenuItem _mnuFewerBars;

        /// <summary>Find Loops... was clicked: open the loop browser (docs/loop-stems.md, "The loop browser").</summary>
        public event EventHandler FindLoopsRequested;

        /// <summary>The map being shown: the track's, or the starting suggestion until it's edited.</summary>
        private TempoMap Map => BassTrack?.TempoMap ?? _draftMap;

        /// <summary>Beat map mode: the tempo map is drawn and edited instead of the fade sections.</summary>
        public bool BeatMapMode
        {
            get { return _beatMapMode; }
            set
            {
                if (value && !EnsureMap()) value = false;

                _beatMapMode = value;
                if (_btnBeatMap != null) _btnBeatMap.Text = _beatMapMode ? "Beat Map: On" : "Beat Map: Off";
                if (_btnClicks != null) _btnClicks.Visible = _beatMapMode;
                if (!_beatMapMode) Clicks = false;
                InvalidateWave(false);
                UpdateViewText();
            }
        }

        /// <summary>Clicks on every beat of the map while playing, to check it by ear.</summary>
        private bool Clicks
        {
            get { return _clicks; }
            set
            {
                _clicks = value && Map != null;
                if (_btnClicks != null) _btnClicks.Text = _clicks ? "Click: On" : "Click: Off";
                UpdateClicks();
            }
        }

        private void BuildBeatMapControls(ToolTip toolTip)
        {
            _btnBeatMap = NewToolButton("Beat Map: Off", (sender, e) => BeatMapMode = !BeatMapMode);
            _btnClicks = NewToolButton("Click: Off", (sender, e) => Clicks = !Clicks);
            _btnClicks.Visible = false;
            _btnFindLoops = NewToolButton("Find Loops...", (sender, e) => FindLoopsRequested?.Invoke(this, EventArgs.Empty));

            toolTip.SetToolTip(_btnBeatMap,
                "Show the tempo map: right-click where a bar starts, Set Bar Marker. Drag a marker to move it. Right-click for more");
            toolTip.SetToolTip(_btnFindLoops, "Search the sample library for loops to lay over this track, and audition them");
            toolTip.SetToolTip(_btnClicks, "Click on every beat of the map while playing (higher on the first beat of each bar)");

            flpPlaybackButtons.Controls.Add(_btnBeatMap);
            flpPlaybackButtons.Controls.Add(_btnClicks);
            flpPlaybackButtons.Controls.Add(_btnFindLoops);

            _mnuAddMarker = new ToolStripMenuItem("Set Bar Marker (a bar starts at the cursor)");
            _mnuAddMarker.Click += (sender, e) => AddMarkerAtCursor();
            _mnuRemoveMarker = new ToolStripMenuItem("Remove Bar Marker");
            _mnuRemoveMarker.Click += (sender, e) => RemoveMarkerAtContext();
            _mnuMoreBars = new ToolStripMenuItem("One More Bar Here");
            _mnuMoreBars.Click += (sender, e) => ChangeBarsAtContext(1);
            _mnuFewerBars = new ToolStripMenuItem("One Fewer Bar Here");
            _mnuFewerBars.Click += (sender, e) => ChangeBarsAtContext(-1);
            var clear = new ToolStripMenuItem("Clear Beat Map (start again from the fades)");
            clear.Click += (sender, e) => ClearMap();

            _beatMapMenuItems = new ToolStripItem[]
            {
                _mnuAddMarker, _mnuRemoveMarker, new ToolStripSeparator(), _mnuMoreBars, _mnuFewerBars,
                new ToolStripSeparator(), clear, new ToolStripSeparator()
            };
            for (var i = 0; i < _beatMapMenuItems.Length; i++) contextMenuStrip.Items.Insert(i, _beatMapMenuItems[i]);
        }

        /// <summary>A new track: beat map mode starts off, and there's no draft map yet.</summary>
        private void ResetBeatMap()
        {
            _draftMap = null;
            _dragBeat = NoBeat;
            if (_beatMapMode) BeatMapMode = false;
            if (_btnBeatMap != null) _btnBeatMap.Visible = Mode == TrackWaveMode.Shuffler;
            if (_btnFindLoops != null) _btnFindLoops.Visible = Mode == TrackWaveMode.Shuffler;
        }

        /// <summary>
        ///     Makes sure there's a map to show. A track without one gets a suggestion: from its fades (set on the
        ///     beat), otherwise from the detected beat.
        /// </summary>
        private bool EnsureMap()
        {
            if (BassTrack == null || Mode != TrackWaveMode.Shuffler) return false;
            if (Map != null) return true;

            var fromFades = MapFromFades();
            if (fromFades != null)
            {
                _draftMap = fromFades;
                return true;
            }

            if (_beatAnalysis == null)
            {
                MessageBox.Show(FindForm(), "The beats of this track are still being analysed. Try again in a moment.",
                    "Beat Map", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            var middle = (_beatAnalysis.Start + _beatAnalysis.End) / 2;
            var grid = _beatAnalysis.GetGridAt(middle);
            if (grid == null)
            {
                MessageBox.Show(FindForm(), "Could not find a beat in this track to start the beat map from.",
                    "Beat Map", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            _draftMap = new TempoMap(grid.Snap(middle), grid.Bpm);
            return true;
        }

        /// <summary>
        ///     A starting map from the fades: a bar marker at the start of the fade-in, and at each other fade edge
        ///     that comes out a whole number of bars from it. (Fades are set on the beat, but not always on the
        ///     first beat of a bar.) The beats between the fade-in and the fade-out are counted at the average of
        ///     the two fades' tempos, then checked against the beat detected in between. Null without a fade-in.
        /// </summary>
        private TempoMap MapFromFades()
        {
            long inStart, inEnd;
            if (!GetSection(WaveSection.FadeIn, out inStart, out inEnd)) return null;

            double inBpm;
            var inBeat = SectionBeat(inStart, inEnd, out inBpm);
            if (inBeat <= 0) return null;

            var map = new TempoMap(ToSeconds(inStart), inBpm);
            var inBeats = (int) Math.Round((inEnd - inStart) / inBeat);
            if (inBeats > 0 && TempoMap.IsBarStart(inBeats)) map.SetMarker(inBeats, ToSeconds(inEnd));

            long outStart, outEnd;
            if (!GetSection(WaveSection.FadeOut, out outStart, out outEnd) || outStart <= inEnd) return map;

            double outBpm;
            var outBeat = SectionBeat(outStart, outEnd, out outBpm);
            if (outBeat <= 0) return map;

            var gapSeconds = ToSeconds(outStart - inEnd);
            var between = (int) Math.Round(gapSeconds / ((60.0 / inBpm + 60.0 / outBpm) / 2));
            between = CheckBeatCount(between, ToSeconds(inEnd), ToSeconds(outStart));
            if (between <= 0) return map;

            var outFrom = inBeats + between;
            if (TempoMap.IsBarStart(outFrom)) map.SetMarker(outFrom, ToSeconds(outStart));
            var outBeats = (int) Math.Round((outEnd - outStart) / outBeat);
            if (outBeats > 0 && TempoMap.IsBarStart(outFrom + outBeats))
                map.SetMarker(outFrom + outBeats, ToSeconds(outEnd));
            return map;
        }

        /// <summary>
        ///     Of a beat count and two either side, the one whose tempo over the range is nearest the tempo detected
        ///     there (allowing for half or double speed). The count unchanged if there's no clear beat to go on.
        /// </summary>
        private int CheckBeatCount(int beats, double startSeconds, double endSeconds)
        {
            if (_beatAnalysis == null || beats < 2) return beats;

            var grid = _beatAnalysis.GetGrid(startSeconds, endSeconds, 0);
            if (grid == null || grid.Confidence < AudioEngine.Helpers.BeatAnalysis.MinSnapConfidence) return beats;

            var length = endSeconds - startSeconds;
            var best = beats;
            var bestError = double.MaxValue;
            for (var candidate = beats - 2; candidate <= beats + 2; candidate++)
            {
                var tempo = candidate * 60.0 / length;
                foreach (var factor in new[] { 0.5, 1, 2 })
                {
                    var error = Math.Abs(Math.Log(tempo * factor / grid.Bpm));
                    if (error >= bestError) continue;
                    bestError = error;
                    best = candidate;
                }
            }
            return best;
        }

        /// <summary>The map has been edited: it becomes the track's (saved with Shuffler Details' OK).</summary>
        private void MapEdited()
        {
            if (BassTrack != null && BassTrack.TempoMap == null && _draftMap != null)
            {
                BassTrack.TempoMap = _draftMap;
                _draftMap = null;
            }

            UpdateClicks();
            InvalidateWave(false);
            UpdateViewText();
        }

        private void UpdateClicks()
        {
            if (BassPlayer == null || BassPlayer.RawLoopTrack == null) return;
            try
            {
                BassPlayer.SetRawLoopClicks(_clicks ? Map : null);
            }
            catch (InvalidOperationException)
            {
                _clicks = false;
                if (_btnClicks != null) _btnClicks.Text = "Click: Off";
            }
        }

        // ---------- loop auditioning (the loop browser, docs/loop-stems.md) ----------

        /// <summary>
        ///     The tempo map loops are laid onto: the track's, or the suggestion from the fades (not saved unless it's
        ///     edited). Null if there's no beat to go on yet (a message says so).
        /// </summary>
        public TempoMap GetLoopTempoMap()
        {
            return EnsureMap() ? Map : null;
        }

        /// <summary>Where the playhead is while playing, otherwise the red cursor, in seconds.</summary>
        public double PlayheadSeconds => BassTrack == null ? 0 : ToSeconds(PlayheadOrCursor());

        public bool IsPlaying => _playing;

        /// <summary>The track's file, as loaded.</summary>
        public string TrackFile => BassTrack?.Filename;

        /// <summary>Plays from the red cursor, as the Play button does (if it isn't playing already).</summary>
        public void PlayFromCursor()
        {
            if (!_playing) Play();
        }

        /// <summary>Where the fade-in starts, in seconds, or -1 without one.</summary>
        public double FadeInStartSeconds
        {
            get
            {
                long start, end;
                return BassTrack != null && GetSection(WaveSection.FadeIn, out start, out end) ? ToSeconds(start) : -1;
            }
        }

        /// <summary>Loops the fade-in section from its start (as selecting it and pressing Play does). False without one.</summary>
        public bool LoopFadeIn()
        {
            long start, end;
            if (BassTrack == null || !GetSection(WaveSection.FadeIn, out start, out end)) return false;

            if (_playing) Stop();
            SetActiveSection(WaveSection.FadeIn);
            CurrentPosition = start;
            Play();
            return true;
        }

        /// <summary>The audition mixed into playback (null takes it out), without touching playback.</summary>
        public void SetLoopAudition(Halloumi.Shuffler.AudioEngine.Loops.RenderedLoop audition, float level)
        {
            if (BassPlayer == null || BassPlayer.RawLoopTrack == null) return;
            BassPlayer.SetRawLoopPreview(audition, level);
        }

        public void SetLoopAuditionLevel(float level)
        {
            BassPlayer?.SetRawLoopPreviewLevel(level);
        }

        /// <summary>Stops playback and takes the audition out.</summary>
        public void StopLoopAudition()
        {
            if (BassPlayer == null) return;
            if (_playing) Stop();
            if (BassPlayer.RawLoopTrack != null) BassPlayer.SetRawLoopPreview(null, 0);
        }

        // ---------- painting ----------

        /// <summary>How many beats apart the lines drawn are, at this zoom (1, a bar, or 4 bars), or 0 for none.</summary>
        private int MapLineStep(Rectangle area)
        {
            var map = Map;
            if (map == null || ZoomLength <= 0) return 0;

            var viewSeconds = ToSeconds(ZoomLength);
            var pixelsPerBeat = 60.0 / map.BpmAt(ToSeconds(ZoomStart + ZoomLength / 2)) / viewSeconds * area.Width;
            if (pixelsPerBeat >= 6) return 1;
            if (pixelsPerBeat * TempoMap.BeatsPerBar >= 6) return TempoMap.BeatsPerBar;
            if (pixelsPerBeat * TempoMap.BeatsPerBar * 4 >= 6) return TempoMap.BeatsPerBar * 4;
            return 0;
        }

        private void DrawTempoMap(Graphics g, Rectangle area)
        {
            var map = Map;
            if (map == null) return;

            DrawHits(g, area);

            var viewStart = ToSeconds(ZoomStart);
            var viewEnd = ToSeconds(ZoomEnd);
            var step = MapLineStep(area);

            if (step > 0)
            {
                var first = (int) Math.Floor(map.BeatAt(viewStart) / step) * step;
                var last = (int) Math.Ceiling(map.BeatAt(viewEnd));
                using (var beatPen = new Pen(MapBeatColor))
                using (var barPen = new Pen(MapBarColor))
                using (var barOnePen = new Pen(MapBarOneColor, Scale96(2)))
                {
                    for (var beat = first; beat <= last && (last - first) / step < 5000; beat += step)
                    {
                        var x = XAt(ToUnits(map.TimeOfBeat(beat)));
                        if (x < 0 || x > area.Width) continue;
                        var pen = beat == 0 ? barOnePen : TempoMap.IsBarStart(beat) ? barPen : beatPen;
                        g.DrawLine(pen, x, area.Top, x, area.Bottom);
                    }
                }

                DrawBarNumbers(g, area, map, first, last, step);
            }

            // the bar markers: the bars put in by hand
            using (var pen = new Pen(MapMarkerColor, Scale96(2)))
            using (var brush = new SolidBrush(MapMarkerColor))
            {
                var size = Scale96(6);
                foreach (var marker in map.Markers)
                {
                    if (marker.Seconds < viewStart || marker.Seconds > viewEnd) continue;
                    var x = XAt(ToUnits(marker.Seconds));
                    g.DrawLine(pen, x, area.Top + BandHeight, x, area.Bottom);
                    g.FillPolygon(brush, new[]
                    {
                        new Point(x - size, area.Top + BandHeight), new Point(x + size, area.Top + BandHeight),
                        new Point(x, area.Top + BandHeight + size * 2)
                    });
                }
            }

            DrawSectionTempos(g, area, map);
        }

        /// <summary>Bar numbers along the top (bar 1 is the first marker), when there's room for them.</summary>
        private void DrawBarNumbers(Graphics g, Rectangle area, TempoMap map, int first, int last, int step)
        {
            var barStep = Math.Max(TempoMap.BeatsPerBar, step);
            var pixelsPerStep = (XAt(ToUnits(map.TimeOfBeat(first + barStep))) - XAt(ToUnits(map.TimeOfBeat(first))));
            while (pixelsPerStep < Scale96(28) && barStep < 4096)
            {
                barStep *= 2;
                pixelsPerStep *= 2;
            }

            var from = (int) Math.Floor(first / (double) barStep) * barStep;
            for (var beat = from; beat <= last; beat += barStep)
            {
                var x = XAt(ToUnits(map.TimeOfBeat(beat)));
                if (x < 0 || x > area.Width) continue;
                var bar = (int) Math.Floor(beat / (double) TempoMap.BeatsPerBar) + 1;
                if (bar <= 0) bar--; // bars before bar 1 count down: 0 is skipped, as on a score
                TextRenderer.DrawText(g, bar.ToString(), _smallFont, new Point(x + Scale96(2), area.Top + Scale96(1)),
                    beat == 0 ? MapBarOneColor : MapBarColor, TextFormatFlags.NoPadding);
            }
        }

        /// <summary>"16 bars Â· 72.40 BPM" in the middle of each section between markers, where there's room.</summary>
        private void DrawSectionTempos(Graphics g, Rectangle area, TempoMap map)
        {
            var markers = map.Markers;
            for (var i = 0; i + 1 < markers.Count; i++)
            {
                var x1 = XAt(ToUnits(markers[i].Seconds));
                var x2 = XAt(ToUnits(markers[i + 1].Seconds));
                if (x2 < 0 || x1 > area.Width) continue;

                var bars = map.SectionBars(i);
                var bpm = (markers[i + 1].Beat - markers[i].Beat) * 60.0 /
                          (markers[i + 1].Seconds - markers[i].Seconds);
                var text = bars.ToString("0.##") + (Math.Abs(bars - 1) < 0.001 ? " bar Â· " : " bars Â· ") +
                           bpm.ToString("0.00") + " BPM";
                var size = TextRenderer.MeasureText(g, text, _smallFont);
                if (x2 - x1 < size.Width + Scale96(12)) continue;

                var x = Math.Max(Math.Max(0, x1) + Scale96(4), Math.Min((x1 + x2 - size.Width) / 2, Math.Min(x2, area.Width) - size.Width - Scale96(4)));
                var box = new Rectangle(x, area.Top + BandHeight + Scale96(2), size.Width, size.Height);
                using (var brush = new SolidBrush(Color.FromArgb(190, 20, 20, 24)))
                    g.FillRectangle(brush, box);
                TextRenderer.DrawText(g, text, _smallFont, box, MapMarkerColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        /// <summary>Ticks along the bottom where the drum hits are (taller for stronger hits), when zoomed in.</summary>
        private void DrawHits(Graphics g, Rectangle area)
        {
            if (_beatAnalysis == null) return;
            var viewStart = ToSeconds(ZoomStart);
            var viewEnd = ToSeconds(ZoomEnd);
            if (viewEnd - viewStart > 60) return;

            var maxHeight = Math.Max(Scale96(6), area.Height / 4);
            using (var pen = new Pen(HitColor, Scale96(2)))
            {
                foreach (var hit in _beatAnalysis.GetHits(viewStart, viewEnd))
                {
                    var x = XAt(ToUnits(hit.Seconds));
                    var height = (int) Math.Max(Scale96(3), hit.Strength * maxHeight);
                    g.DrawLine(pen, x, area.Bottom - height, x, area.Bottom);
                }
            }
        }

        // ---------- mouse ----------

        /// <summary>The beat of the marker at a point, or NoBeat. Only markers can be grabbed, not the grid.</summary>
        private int HitTestBeat(int x)
        {
            var map = Map;
            if (map == null || ZoomLength <= 0) return NoBeat;

            var grab = GrabPixels + Scale96(2);
            var best = NoBeat;
            var bestDistance = int.MaxValue;
            foreach (var marker in map.Markers)
            {
                var distance = Math.Abs(XAt(ToUnits(marker.Seconds)) - x);
                if (distance > grab || distance >= bestDistance) continue;
                best = marker.Beat;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>Mouse down in beat map mode: starts dragging a marker. False if it's not on one.</summary>
        private bool BeatMapMouseDown(MouseEventArgs e)
        {
            if (!_beatMapMode) return false;

            if (e.Button == MouseButtons.Right)
            {
                _contextPosition = PositionAt(e.X);
                return false;
            }

            if (e.Button != MouseButtons.Left) return false;

            var beat = HitTestBeat(e.X);
            if (beat == NoBeat) return false;

            _drag = DragMode.BeatLine;
            _dragBeat = beat;
            return true;
        }

        private void DragBeatLineTo(long position)
        {
            var map = Map;
            if (map == null || _dragBeat == NoBeat) return;

            if (!map.MoveMarker(_dragBeat, ToSeconds(SnapPosition(position)))) return;
            MapEdited();
        }

        private void EndBeatLineDrag()
        {
            _dragBeat = NoBeat;
            InvalidateWave(false);
        }

        private bool BeatMapHover(int x)
        {
            if (!_beatMapMode) return false;
            picWaveForm.Cursor = HitTestBeat(x) != NoBeat ? Cursors.SizeWE : Cursors.Default;
            return true;
        }

        /// <summary>
        ///     Set Bar Marker: a bar starts at the red cursor (like Set Fade-In Start). The cursor is already on the
        ///     beat if Snap is on.
        /// </summary>
        private void AddMarkerAtCursor()
        {
            var map = Map;
            if (map == null || CurrentPosition < 0) return;

            if (map.AddBarMarker(ToSeconds(CurrentPosition))) MapEdited();
            else
                MessageBox.Show(FindForm(), "A bar marker can't go within half a bar of another one.", "Beat Map",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- context menu ----------

        private void BeatMapMenuOpening()
        {
            if (_beatMapMenuItems == null) return;
            foreach (var item in _beatMapMenuItems) item.Visible = _beatMapMode;
            if (!_beatMapMode) return;

            var map = Map;
            var x = XAt(_contextPosition);
            var onMarker = map != null && HitTestBeat(x) != NoBeat;
            var inSection = map != null && map.SectionIndexAt(ToSeconds(_contextPosition)) >= 0;

            _mnuAddMarker.Enabled = map != null && HitTestBeat(XAt(CurrentPosition)) == NoBeat;
            _mnuRemoveMarker.Enabled = onMarker && map.Markers.Count > 1;
            _mnuMoreBars.Enabled = inSection;
            _mnuFewerBars.Enabled = inSection;
        }

        private void RemoveMarkerAtContext()
        {
            var map = Map;
            if (map == null || _contextPosition < 0) return;

            var beat = HitTestBeat(XAt(_contextPosition));
            if (beat != NoBeat && map.RemoveMarker(beat)) MapEdited();
        }

        private void ChangeBarsAtContext(int bars)
        {
            var map = Map;
            if (map == null || _contextPosition < 0) return;

            if (map.ChangeSectionBars(map.SectionIndexAt(ToSeconds(_contextPosition)), bars)) MapEdited();
        }

        private void ClearMap()
        {
            if (BassTrack == null) return;
            if (BassTrack.TempoMap != null &&
                !Halloumi.Common.Windows.Helpers.MessageBoxHelper.Confirm("Clear this track's beat map? (Cancel on Shuffler Details keeps the saved one.)"))
                return;

            BassTrack.TempoMap = null;
            _draftMap = null;
            if (!EnsureMap())
            {
                BeatMapMode = false;
                return;
            }
            UpdateClicks();
            InvalidateWave(false);
            UpdateViewText();
        }

        /// <summary>"Beat map: bar 12 beat 3 Â· 87.40 BPM here Â· 6 bar markers" for the view details.</summary>
        private string BeatMapText()
        {
            var map = Map;
            if (!_beatMapMode || map == null) return "";

            var seconds = ToSeconds(CurrentPosition);
            var beat = map.NearestBeat(seconds);
            var bar = (int) Math.Floor(beat / (double) TempoMap.BeatsPerBar) + 1;
            if (bar <= 0) bar--;
            var beatInBar = ((beat % TempoMap.BeatsPerBar) + TempoMap.BeatsPerBar) % TempoMap.BeatsPerBar + 1;
            var saved = BassTrack != null && BassTrack.TempoMap != null;

            return $"   Beat map: bar {bar} beat {beatInBar} Â· {map.BpmAt(seconds):0.00} BPM here Â· " +
                   $"{map.Markers.Count} bar marker{(map.Markers.Count == 1 ? "" : "s")}" +
                   (saved ? "" : " (suggested from the fades: right-click where a bar starts, Set Bar Marker)");
        }
    }
}
