using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Common.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.Loops;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.AudioLibrary.LoopSamples;
using Halloumi.Shuffler.Controls;
using Button = Halloumi.Common.Windows.Controls.Button;
using CheckBox = Halloumi.Common.Windows.Controls.CheckBox;
using ComboBox = Halloumi.Common.Windows.Controls.ComboBox;
using Label = Halloumi.Common.Windows.Controls.Label;
using Panel = Halloumi.Common.Windows.Controls.Panel;
using TextBox = Halloumi.Common.Windows.Controls.TextBox;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    ///     The loop browser (docs/loop-stems.md, "The loop browser"): searches CastingCouch's sample library for
    ///     loops to lay over the track open in Shuffler Details, and auditions them over it, rendered onto its tempo
    ///     map. Opened from the waveform's Find Loops... button; not modal, so the waveform stays usable.
    ///     <para>
    ///         Big buttons and lists, no double-clicks or drags (docs/ui.md, "Designing for the user").
    ///     </para>
    /// </summary>
    public sealed partial class FrmFindLoops : BaseForm
    {
        /// <summary>Bars rendered ahead of the playhead at a time.</summary>
        private const int RenderBars = 16;

        /// <summary>When this few rendered bars are left ahead of the playhead, the next ones are rendered.</summary>
        private const int RefillBars = 4;

        /// <summary>Time allowed to render before the loop comes in: it comes in on the first bar after this.</summary>
        private const double LeadSeconds = 0.5;
        private const string AllGenres = "All genres";

        private static readonly int[] KeyTolerances = { 0, 1, 2, 4, 5, 6 };
        private static readonly int[] TempoTolerances = { 10, 20, 30, 40, 50 };
        private static readonly int[] BarChoices = LoopSampleIndex.BarCounts;

        private readonly ShufflerApplication _application;
        private readonly TrackWave _trackWave;
        private readonly string _trackFile;

        private readonly Label _lblTrack = new Label();
        private readonly Button _btnPerc = new Button();
        private readonly Button _btnExtra = new Button();
        private readonly TextBox _txtSearch = new TextBox();
        private readonly ComboBox _cmbGenre = new ComboBox();
        private readonly ComboBox _cmbKeyScope = new ComboBox();
        private readonly ComboBox _cmbKeyTolerance = new ComboBox();
        private readonly ComboBox _cmbTempo = new ComboBox();
        private readonly CheckBox _chkHalfDouble = new CheckBox();
        private readonly ListView _lstLoops = new ListView();
        private readonly Button _btnLoopIn = new Button();
        private readonly Button _btnLoopFadeIn = new Button();
        private readonly Button _btnLoopOut = new Button();
        private readonly Button _btnStop = new Button();
        private readonly Timer _follow = new Timer { Interval = 100 };
        private readonly KryptonTrackBar _trkLevel = new KryptonTrackBar();
        private readonly ComboBox _cmbBars = new ComboBox();
        private readonly Label _lblStatus = new Label();
        private readonly Timer _searchDelay = new Timer { Interval = 350 };

        private List<LoopSample> _results = new List<LoopSample>();
        private bool _percussion = true;
        private bool _loading;
        private int _trackRoot = -1;
        private bool _trackMinor;
        private int _searchVersion;
        private int _renderVersion;

        // the loop being auditioned: rendered ahead of the playhead, bars [_renderedFromBar, _renderedToBar)
        private bool _loopOn;
        private LoopSource _source;
        private RenderedLoop _rendered;
        private int _renderedFromBar;
        private int _renderedToBar;
        private bool _rendering;

        // looping the fade-in section: the loop is rendered from the fade-in's bar, and a new loop replaces it there
        private bool _fadeInMode;
        private int _fadeInBar;

        public FrmFindLoops(ShufflerApplication application, TrackWave trackWave, string trackFile)
        {
            _application = application;
            _trackWave = trackWave;
            _trackFile = trackFile;

            Text = "Find Loops";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1120, 860);
            MinimumSize = new Size(800, 500);
            ShowInTaskbar = false;
            KeyPreview = false;

            BuildLayout();

            _searchDelay.Tick += (sender, e) =>
            {
                _searchDelay.Stop();
                Search();
            };
            Load += (sender, e) => Initialise();
            _follow.Tick += (sender, e) => FollowPlayhead();
            FormClosing += (sender, e) =>
            {
                _searchDelay.Stop();
                _follow.Stop();
                LoopOut();
            };
        }

        // ---------- layout ----------

        private void BuildLayout()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = 150, Padding = new Padding(10, 8, 10, 4) };
            var rows = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            top.Controls.Add(rows);

            _lblTrack.AutoSize = true;
            _lblTrack.Margin = new Padding(0, 0, 0, 6);
            rows.Controls.Add(_lblTrack);

            // what for, and the text search
            var row1 = Row();
            row1.Controls.Add(Caption("Looking for:"));
            SetupButton(_btnPerc, "Perc loops (atonal)", 170, (sender, e) => SetPercussion(true));
            SetupButton(_btnExtra, "Extra loops (in key)", 170, (sender, e) => SetPercussion(false));
            row1.Controls.Add(_btnPerc);
            row1.Controls.Add(_btnExtra);
            row1.Controls.Add(Caption("    Search:"));
            _txtSearch.Width = 320;
            _txtSearch.Margin = new Padding(3, 10, 3, 3);
            _txtSearch.TextChanged += (sender, e) => SearchSoon();
            row1.Controls.Add(_txtSearch);
            rows.Controls.Add(row1);

            // the filters
            var row2 = Row();
            row2.Controls.Add(Caption("Genre:"));
            SetupCombo(_cmbGenre, 170);
            row2.Controls.Add(_cmbGenre);
            row2.Controls.Add(Caption("   Key:"));
            SetupCombo(_cmbKeyScope, 200);
            row2.Controls.Add(_cmbKeyScope);
            SetupCombo(_cmbKeyTolerance, 120);
            foreach (var tolerance in KeyTolerances)
                _cmbKeyTolerance.Items.Add(tolerance == 0 ? "Exact" : tolerance == 6 ? "± 6 st (all)" : "± " + tolerance + " st");
            row2.Controls.Add(_cmbKeyTolerance);
            row2.Controls.Add(Caption("   Tempo:"));
            SetupCombo(_cmbTempo, 100);
            foreach (var tolerance in TempoTolerances) _cmbTempo.Items.Add("± " + tolerance + "%");
            row2.Controls.Add(_cmbTempo);
            _chkHalfDouble.Text = "Half / double time";
            _chkHalfDouble.AutoSize = true;
            _chkHalfDouble.Margin = new Padding(10, 12, 3, 3);
            _chkHalfDouble.CheckedChanged += (sender, e) => SearchSoon();
            row2.Controls.Add(_chkHalfDouble);
            rows.Controls.Add(row2);

            // the results
            _lstLoops.Dock = DockStyle.Fill;
            _lstLoops.View = View.Details;
            _lstLoops.FullRowSelect = true;
            _lstLoops.MultiSelect = false;
            _lstLoops.HideSelection = false;
            _lstLoops.Font = new Font(Font.FontFamily, 10F);
            _lstLoops.Columns.Add("Loop", 330);
            _lstLoops.Columns.Add("Genre", 110);
            _lstLoops.Columns.Add("Key", 120);
            _lstLoops.Columns.Add("BPM", 90);
            _lstLoops.Columns.Add("Bars", 50);
            _lstLoops.Columns.Add("Folder", 360);
            _lstLoops.SelectedIndexChanged += (sender, e) => SelectionChanged();

            // playing
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 64, Padding = new Padding(10, 6, 10, 6) };
            var row3 = Row();
            row3.Dock = DockStyle.Fill;
            SetupButton(_btnLoopIn, "Loop In (next bar)", 180, (sender, e) => LoopIn());
            SetupButton(_btnLoopFadeIn, "Loop Over Fade-In", 180, (sender, e) => LoopOverFadeIn());
            SetupButton(_btnLoopOut, "Loop Out", 110, (sender, e) => LoopOut());
            SetupButton(_btnStop, "Stop", 90, (sender, e) => StopAll());
            row3.Controls.Add(_btnLoopIn);
            row3.Controls.Add(_btnLoopFadeIn);
            row3.Controls.Add(_btnLoopOut);
            row3.Controls.Add(_btnStop);
            row3.Controls.Add(Caption("   Level:"));
            _trkLevel.Minimum = 0;
            _trkLevel.Maximum = 100;
            _trkLevel.Value = 80;
            _trkLevel.TickStyle = TickStyle.None;
            _trkLevel.Width = 180;
            _trkLevel.Margin = new Padding(3, 10, 3, 3);
            _trkLevel.ValueChanged += (sender, e) => _trackWave.SetLoopAuditionLevel(Level);
            row3.Controls.Add(_trkLevel);
            row3.Controls.Add(Caption("   Bars:"));
            SetupCombo(_cmbBars, 70);
            foreach (var bars in BarChoices) _cmbBars.Items.Add(bars.ToString());
            _cmbBars.SelectedIndexChanged += (sender, e) =>
            {
                if (!_loading && _loopOn) SwapLoop();
            };
            row3.Controls.Add(_cmbBars);
            _lblStatus.AutoSize = true;
            _lblStatus.Margin = new Padding(20, 13, 3, 3);
            row3.Controls.Add(_lblStatus);
            bottom.Controls.Add(row3);

            Controls.Add(_lstLoops);
            Controls.Add(BuildSlots());
            Controls.Add(bottom);
            Controls.Add(top);
        }

        private static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                Margin = new Padding(0),
                BackColor = Color.Transparent
            };
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 12, 3, 3) };
        }

        private static void SetupButton(Button button, string text, int width, EventHandler click)
        {
            button.Text = text;
            button.Size = new Size(width, 40);
            button.Margin = new Padding(3, 3, 6, 3);
            button.Click += click;
        }

        private void SetupCombo(ComboBox combo, int width)
        {
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.Width = width;
            combo.Margin = new Padding(3, 10, 3, 3);
            combo.SelectedIndexChanged += (sender, e) => SearchSoon();
        }

        // ---------- starting ----------

        private void Initialise()
        {
            _loading = true;
            try
            {
                var track = _application.GetTrackByFilename(_trackFile);
                var hasKey = _application.GetTrackKeyRoot(_trackFile, out _trackRoot, out _trackMinor);

                var keyName = hasKey ? LoopSampleIndex.RootNames[_trackRoot] + (_trackMinor ? " min" : " maj") : "no key";
                _lblTrack.Text = (track == null ? System.IO.Path.GetFileNameWithoutExtension(_trackFile) : track.Artist + " - " + track.Title) +
                                 "    ·    " + keyName + (track != null && !string.IsNullOrEmpty(track.Genre) ? "    ·    " + track.Genre : "");

                var root = hasKey ? LoopSampleIndex.RootNames[_trackRoot] : "";
                var mode = _trackMinor ? " min" : " maj";
                _cmbKeyScope.Items.Add(hasKey ? root + mode : "Any key");
                _cmbKeyScope.Items.Add(hasKey ? root + mode + " + " + root : "-");
                _cmbKeyScope.Items.Add(hasKey ? root + " min + " + root + " + " + root + " maj" : "-");
                _cmbKeyScope.Items.Add("Atonal only (drums / breaks)");
                _cmbKeyTolerance.SelectedIndex = Array.IndexOf(KeyTolerances, 2);
                _cmbTempo.SelectedIndex = Array.IndexOf(TempoTolerances, 30);
                _cmbBars.SelectedIndex = -1;

                if (!_application.IsLoopSampleLibraryAvailable())
                {
                    _lblStatus.Text = "CastingCouch's sample library isn't there: " + _application.GetLoopSampleLibraryPath();
                    EnableAll(false);
                    return;
                }

                var genres = _application.GetLoopSampleGenres();
                _cmbGenre.Items.Add(AllGenres);
                foreach (var genre in genres) _cmbGenre.Items.Add(genre);
                var start = _application.GetLoopBrowserGenre(track?.Genre, genres);
                _cmbGenre.SelectedIndex = string.IsNullOrEmpty(start) ? 0 : _cmbGenre.Items.IndexOf(start);

                SetPercussion(true);
            }
            finally
            {
                _loading = false;
            }

            RefreshSlots();
            Search();
        }

        private void EnableAll(bool enabled)
        {
            foreach (Control control in new Control[]
                     {
                         _btnPerc, _btnExtra, _txtSearch, _cmbGenre, _cmbKeyScope, _cmbKeyTolerance, _cmbTempo,
                         _chkHalfDouble, _lstLoops, _btnLoopIn, _btnLoopFadeIn, _btnLoopOut, _btnStop, _cmbBars
                     })
                control.Enabled = enabled;
        }

        /// <summary>Perc loops are searched atonal; Extra loops in the track's key (mode or no mode marked).</summary>
        private void SetPercussion(bool percussion)
        {
            _percussion = percussion;
            _btnPerc.Text = (percussion ? "● " : "") + "Perc loops (atonal)";
            _btnExtra.Text = (!percussion ? "● " : "") + "Extra loops (in key)";

            var loading = _loading;
            _loading = true;
            _cmbKeyScope.SelectedIndex = percussion ? 3 : _trackRoot >= 0 ? 1 : 0;
            _loading = loading;
            UpdateKeyControls();
            SearchSoon();
        }

        private void UpdateKeyControls()
        {
            _cmbKeyTolerance.Enabled = _trackRoot >= 0 && _cmbKeyScope.SelectedIndex != 3;
        }

        // ---------- searching ----------

        private void SearchSoon()
        {
            if (_loading) return;
            UpdateKeyControls();
            _searchDelay.Stop();
            _searchDelay.Start();
        }

        /// <summary>The track's tempo where the playhead (or cursor) is, from the tempo map.</summary>
        private double TrackBpm(out TempoMap map)
        {
            map = _trackWave.GetLoopTempoMap();
            if (map == null) return 0;
            var bpm = map.BpmAt(_trackWave.PlayheadSeconds);
            return bpm > 0 && bpm < 400 ? bpm : 0;
        }

        private void Search()
        {
            TempoMap map;
            var bpm = TrackBpm(out map);
            var scope = _cmbKeyScope.SelectedIndex;

            var query = new LoopSampleQuery
            {
                Text = _txtSearch.Text,
                Genre = _cmbGenre.SelectedIndex > 0 ? (string) _cmbGenre.SelectedItem : "",
                TrackRoot = _trackRoot,
                TrackMinor = _trackMinor,
                KeyScope = scope == 3 ? LoopKeyScope.Atonal
                    : scope == 2 ? LoopKeyScope.AnyMode
                    : scope == 1 ? LoopKeyScope.SameModeAndUnmarked
                    : LoopKeyScope.SameMode,
                KeyTolerance = KeyTolerances[Math.Max(0, _cmbKeyTolerance.SelectedIndex)],
                TrackBpm = bpm,
                BpmTolerancePercent = TempoTolerances[Math.Max(0, _cmbTempo.SelectedIndex)],
                HalfAndDoubleTime = _chkHalfDouble.Checked
            };
            if (_trackRoot < 0 && query.KeyScope != LoopKeyScope.Atonal) query.TrackRoot = -1;

            _application.SetLoopBrowserGenre(query.Genre);

            var version = ++_searchVersion;
            _lblStatus.Text = "Searching...";
            Task.Run(() => _application.SearchLoopSamples(query)).ContinueWith(task =>
            {
                if (IsDisposed || version != _searchVersion) return;
                if (task.Exception != null)
                {
                    _lblStatus.Text = "Search failed: " + task.Exception.GetBaseException().Message;
                    return;
                }
                ShowResults(task.Result, bpm);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void ShowResults(List<LoopSample> results, double bpm)
        {
            _results = results;
            _lstLoops.BeginUpdate();
            _lstLoops.Items.Clear();
            foreach (var sample in results)
            {
                var key = sample.KeyText;
                if (key.Length > 0 && sample.Transpose != 0) key += "  → " + (sample.Transpose > 0 ? "+" : "") + sample.Transpose;
                var tempo = sample.Bpm.HasValue ? sample.Bpm.Value.ToString("0.#", CultureInfo.InvariantCulture) : "?";
                if (sample.MatchBpm.HasValue && sample.Bpm.HasValue && Math.Abs(sample.MatchBpm.Value - sample.Bpm.Value) > 0.01)
                    tempo += sample.MatchBpm.Value < sample.Bpm.Value ? " (½)" : " (×2)";

                var item = new ListViewItem(new[]
                {
                    sample.FileName, sample.Genre, key, tempo, sample.Bars > 0 ? sample.Bars.ToString() : "?", sample.Folder
                }) { Tag = sample };
                _lstLoops.Items.Add(item);
            }
            _lstLoops.EndUpdate();

            _lblStatus.Text = results.Count.ToString("#,0") + " loop" + (results.Count == 1 ? "" : "s") +
                              (bpm > 0 ? " near " + bpm.ToString("0.0") + " BPM" : "") +
                              (results.Count >= 2000 ? " (the first 2,000: narrow the search)" : "");
        }

        // ---------- auditioning ----------
        //
        // Loop In starts playback from the cursor (if it isn't playing) and brings the loop in on the next bar
        // of the tempo map. The loop is rendered 16 bars at a time ahead of the playhead, so it plays on for as
        // long as the track does. The loop's bar 1 is the tempo map's bar 1, so a 4-bar loop's phrase starts on
        // bars 1, 5, 9... as it will in the full render. Choosing another loop swaps it at the next bar line.

        private LoopSample Selected =>
            _lstLoops.SelectedItems.Count == 0 ? null : (LoopSample) _lstLoops.SelectedItems[0].Tag;

        private float Level => _trkLevel.Value / 100f;

        private void SelectionChanged()
        {
            var sample = Selected;
            if (sample == null) return;

            _loading = true;
            _cmbBars.SelectedIndex = Array.IndexOf(BarChoices, BarsFor(sample));
            _loading = false;

            if (_loopOn) SwapLoop();
        }

        /// <summary>The loop's bars: its own, or from its length at the track's tempo when its tempo isn't known.</summary>
        private int BarsFor(LoopSample sample)
        {
            if (sample.Bars > 0) return sample.Bars;
            TempoMap map;
            var bpm = TrackBpm(out map);
            if (bpm <= 0 || sample.DurationSeconds <= 0) return 1;
            var bars = sample.DurationSeconds * bpm / 240;
            return BarChoices.OrderBy(x => Math.Abs(Math.Log(Math.Max(0.01, bars) / x))).First();
        }

        private LoopSource SourceFor(LoopSample sample)
        {
            return new LoopSource
            {
                File = sample.FilePath,
                Bars = _cmbBars.SelectedIndex >= 0 ? BarChoices[_cmbBars.SelectedIndex] : BarsFor(sample),
                Bpm = sample.MatchBpm,
                Semitones = sample.Transpose,
                Percussive = _percussion,
                StartBar = 0
            };
        }

        private void LoopIn()
        {
            var sample = Selected;
            if (sample == null)
            {
                _lblStatus.Text = "Choose a loop in the list first.";
                return;
            }
            StartLoop(SourceFor(sample));
        }

        /// <summary>Starts playback from the cursor if needed, and brings a loop in on the next bar.</summary>
        private void StartLoop(LoopSource source)
        {
            if (_trackWave.GetLoopTempoMap() == null) return;

            _source = source;
            _loopOn = true;
            _fadeInMode = false;
            _rendered = null;
            _trackWave.SetLoopAudition(null, 0);
            _trackWave.PlayFromCursor();
            _follow.Start();
            Render(NextBar(), false);
        }

        /// <summary>
        ///     Loops the fade-in section with the loop over all of it, from its first bar: the loop is rendered
        ///     first, then the fade-in starts playing, so it's in from the first beat every time round.
        /// </summary>
        private void LoopOverFadeIn()
        {
            var sample = Selected;
            if (sample == null)
            {
                _lblStatus.Text = "Choose a loop in the list first.";
                return;
            }

            var fadeIn = _trackWave.FadeInStartSeconds;
            if (fadeIn < 0)
            {
                _lblStatus.Text = "This track has no fade-in section.";
                return;
            }

            var map = _trackWave.GetLoopTempoMap();
            if (map == null) return;

            // the fade-in is set on the beat: its nearest bar
            var bar = map.BarAtBeat(Math.Round(map.BeatAt(fadeIn)));

            _source = SourceFor(sample);
            _loopOn = true;
            _fadeInMode = true;
            _fadeInBar = bar;
            _rendered = null;
            _trackWave.StopLoopAudition();
            _follow.Start();
            Render(bar, false, () =>
            {
                if (!_trackWave.LoopFadeIn()) _lblStatus.Text = "This track has no fade-in section.";
            });
        }

        /// <summary>Takes the loop out now; the track plays on.</summary>
        private void LoopOut()
        {
            _loopOn = false;
            _fadeInMode = false;
            _follow.Stop();
            _renderVersion++;
            _rendering = false;
            _rendered = null;
            _trackWave.SetLoopAudition(null, 0);
            if (!IsDisposed) _lblStatus.Text = "Loop out.";
        }

        private void StopAll()
        {
            LoopOut();
            _trackWave.StopLoopAudition();
        }

        /// <summary>Another loop chosen while one is in: it comes in at the next bar line.</summary>
        private void SwapLoop()
        {
            var sample = Selected;
            if (sample == null) return;
            _source = SourceFor(sample);
            if (_fadeInMode) Render(_fadeInBar, false); // looping the fade-in: the new loop over all of it
            else Render(NextBar(), _rendered != null);
        }

        /// <summary>The first bar that starts after the playhead plus the time to render.</summary>
        private int NextBar()
        {
            var map = _trackWave.GetLoopTempoMap();
            if (map == null) return 0;
            return map.BarAtBeat(map.BeatAt(_trackWave.PlayheadSeconds + LeadSeconds)) + 1;
        }

        /// <summary>Keeps bars rendered ahead of the playhead, and starts again after a jump.</summary>
        private void FollowPlayhead()
        {
            if (!_loopOn || _rendering || !_trackWave.IsPlaying) return;

            var map = _trackWave.GetLoopTempoMap();
            if (map == null) return;
            var bar = map.BarAtBeat(map.BeatAt(_trackWave.PlayheadSeconds));

            if (_rendered == null || bar < _renderedFromBar - 1 || bar >= _renderedToBar)
                Render(NextBar(), false); // a jump (or the start): in again at the next bar
            else if (_renderedToBar - bar <= RefillBars)
                Render(Math.Max(_renderedFromBar, bar), false); // more ahead: the bars already playing render the same
        }

        /// <summary>
        ///     Renders 16 bars of the loop from a bar, off the UI thread, and puts it in. Merged: the loop already in
        ///     plays up to that bar, then the new one.
        /// </summary>
        private void Render(int fromBar, bool merge, Action then = null)
        {
            var map = _trackWave.GetLoopTempoMap();
            if (map == null || _source == null) return;

            var source = _source;
            var mapCopy = map.Clone();
            var version = ++_renderVersion;
            _rendering = true;
            var name = System.IO.Path.GetFileName(source.File);

            Task.Run(() => _application.RenderLoopAudition(source, mapCopy, _trackFile, fromBar, RenderBars)).ContinueWith(task =>
            {
                if (IsDisposed || version != _renderVersion) return;
                _rendering = false;
                if (task.Exception != null)
                {
                    _lblStatus.Text = task.Exception.GetBaseException().Message;
                    _loopOn = false;
                    _follow.Stop();
                    return;
                }

                var rendered = task.Result;
                if (merge && _rendered != null && rendered.StartFrame > _rendered.StartFrame)
                {
                    _rendered = Merge(_rendered, rendered);
                    _renderedToBar = fromBar + RenderBars;
                }
                else
                {
                    _rendered = rendered;
                    _renderedFromBar = fromBar;
                    _renderedToBar = fromBar + RenderBars;
                }

                _trackWave.SetLoopAudition(_rendered, Level);
                then?.Invoke();
                _lblStatus.Text = name + ": in from bar " + (fromBar + 1) +
                                  (source.Semitones != 0 ? ", moved " + (source.Semitones > 0 ? "+" : "") + source.Semitones + " st" : "") +
                                  " (" + source.Bars + " bar" + (source.Bars == 1 ? "" : "s") + ")";
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>
        ///     The old loop up to where the new one starts (fading out over the last 5 ms), then the new one. Keeps no
        ///     more than 10 seconds of the old one.
        /// </summary>
        private static RenderedLoop Merge(RenderedLoop old, RenderedLoop next)
        {
            var channels = old.Channels;
            var start = Math.Max(old.StartFrame, next.StartFrame - old.Rate * 10L);
            var boundary = (int) (next.StartFrame - start);
            var frames = boundary + next.Frames;
            var samples = new float[frames * channels];

            var fade = Math.Max(1, old.Rate / 200);
            for (var f = 0; f < boundary; f++)
            {
                var source = start + f - old.StartFrame;
                if (source < 0 || source >= old.Frames) continue;
                var gain = f >= boundary - fade ? (boundary - f) / (float) fade : 1f;
                for (var c = 0; c < channels; c++) samples[f * channels + c] = old.Samples[source * channels + c] * gain;
            }
            Array.Copy(next.Samples, 0, samples, boundary * channels, next.Frames * channels);

            return new RenderedLoop { StartFrame = start, Frames = frames, Channels = channels, Rate = old.Rate, Samples = samples };
        }
    }
}
