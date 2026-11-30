using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Common.Windows.Controls;
using Halloumi.Common.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.Stems;
using Button = Halloumi.Common.Windows.Controls.Button;
using Label = Halloumi.Common.Windows.Controls.Label;
using LabelStyle = Halloumi.Common.Windows.Controls.LabelStyle;
using ListView = Halloumi.Common.Windows.Controls.ListView;
using Panel = Halloumi.Common.Windows.Controls.Panel;
using ProgressBar = Halloumi.Common.Windows.Controls.ProgressBar;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    ///     Creates stems for one or more tracks (docs/stems.md, step 5): a minimizable window that either
    ///     starts with a setup step (model, whether to split into drums, bass and other, and existing-stems
    ///     handling, for Playlist/Library) or starts immediately (for Edit Shuffler Details). A track that already
    ///     has vocals and instrumental can be split on its own, keeping them. From Playlist/Library it isn't modal, so DJing carries on while it works;
    ///     it's owned by the main window, and only one is open at a time so two separations never share the GPU.
    ///     From Edit Shuffler Details it's modal over that window, as before.
    ///     Export Stems (Playlist/Library) uses the same window with an export folder: tracks without stems are
    ///     created first, then every track's stems are written to the folder as WAVs (StemExporter).
    ///     Built in code, but laid out like the designer-built dialogs: a Content panel, a bevelled line and a
    ///     ButtonStrip with 116 x 38 buttons on the right, Krypton radio buttons and bold Segoe UI captions.
    /// </summary>
    public class FrmCreateStems : BaseForm
    {
        private const int ProgressBarHeight = 20;

        /// <summary>The open Create Stems window, if any: only one runs at a time.</summary>
        private static FrmCreateStems _openForm;

        /// <summary>
        ///     True while a Create Stems window is open (setting up or separating). Only one runs at a time, so two
        ///     separations never share the GPU: Create Stems from Playlist/Library adds to the open window instead
        ///     (see <see cref="CanCreateStems" />), and everything else that starts creating stems is disabled.
        /// </summary>
        public static bool IsRunning => _openForm != null && !_openForm.IsDisposed;

        /// <summary>
        ///     Whether Create Stems (Playlist/Library) can be chosen: no window is open, or the open one takes more
        ///     tracks (a Create Stems window that isn't stopping; not an export, which has its own folder).
        /// </summary>
        public static bool CanCreateStems => !IsRunning || _openForm.AcceptsMoreTracks;

        private bool AcceptsMoreTracks => !IsExport && !_cancel.IsCancellationRequested;

        /// <summary>Raised on the UI thread when <see cref="IsRunning" /> changes.</summary>
        public static event EventHandler RunningChanged;

        private readonly ShufflerApplication _application;
        private readonly List<string> _allFilenames;
        private readonly HashSet<string> _existingFilenames;

        /// <summary>The tracks that already have drums, bass and other.</summary>
        private readonly HashSet<string> _splitFilenames;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Stopwatch _trackTime = new Stopwatch();
        private readonly Stopwatch _totalTime = new Stopwatch();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly List<string> _failed = new List<string>();

        /// <summary>More than one track: the window shows the track list (and becomes so when tracks are added).</summary>
        private bool _isBatch;
        private readonly bool _startImmediately;
        private readonly StemJob _immediateJob;

        /// <summary>Export Stems: where the WAVs go. Null when only creating stems.</summary>
        private readonly string _exportFolder;

        private readonly System.Windows.Forms.Panel _setupPanel;
        private readonly KryptonRadioButton _rbGeneral;
        private readonly KryptonRadioButton _rbRock;
        private readonly KryptonRadioButton _rbSkipExisting;
        private readonly KryptonRadioButton _rbSplit;
        private readonly KryptonRadioButton _rbReplaceExisting;
        private readonly Label _lblPreset;
        private readonly Label _lblExisting;
        private readonly System.Windows.Forms.Panel _existingPanel;

        private readonly System.Windows.Forms.Panel _progressHeaderPanel;
        private readonly Label _lblTrack;
        private readonly ProgressBar _progressBar;
        private readonly Label _lblTime;

        private readonly ListView _lstTracks;
        private readonly Label _lblSummary;
        private readonly Button _btnPrimary;
        private readonly Button _btnSecondary;

        private List<int> _queuedIndices = new List<int>();

        /// <summary>What's done to each queued track (by row): its stems made, split, or neither (only exported).</summary>
        private Dictionary<int, StemJob> _jobs = new Dictionary<int, StemJob>();

        private StemPreset _preset;
        private bool _split;

        /// <summary>Whether "skip/use existing" was chosen at Start: tracks added later are treated the same way.</summary>
        private bool _keepExisting;
        private string _current = "";
        private string _activity = "Separating...";
        private int _done;
        private int _succeeded;
        private double _completedSeconds;
        private bool _running;
        private bool _finished;

        private bool IsExport => _exportFolder != null;

        /// <summary>What happens to one track.</summary>
        private enum StemJob
        {
            /// <summary>Nothing: it's only exported.</summary>
            None,

            /// <summary>All its stems are made (vocals and instrumental, and drums, bass and other when splitting).</summary>
            Create,

            /// <summary>Its existing instrumental is split into drums, bass and other.</summary>
            Split
        }

        private FrmCreateStems(ShufflerApplication application, List<string> filenames, StemPreset preset, bool split,
            bool startImmediately, string exportFolder = null, StemJob immediateJob = StemJob.Create)
        {
            _application = application;
            _allFilenames = filenames;
            _preset = preset;
            _split = split;
            _startImmediately = startImmediately;
            _immediateJob = immediateJob;
            _exportFolder = exportFolder;
            _isBatch = filenames.Count > 1;

            var statuses = filenames.ToDictionary(x => x, application.GetStemStatus, StringComparer.OrdinalIgnoreCase);
            _existingFilenames = new HashSet<string>(
                filenames.Where(x => statuses[x].Found.Count > 0),
                StringComparer.OrdinalIgnoreCase);
            _splitFilenames = new HashSet<string>(
                filenames.Where(x => statuses[x].HasSplitStems),
                StringComparer.OrdinalIgnoreCase);

            SuspendLayout();

            // the sizes below are in the designer-built dialogs' units (8 x 16 font); declaring that here lets
            // WinForms scale them to the screen's DPI, as it does for those dialogs, so text isn't clipped
            AutoScaleDimensions = new SizeF(8F, 16F);
            AutoScaleMode = AutoScaleMode.Font;

            Text = IsExport ? "Export Stems" : "Create Stems";
            AllowFormChrome = false;
            UseApplicationIcon = true;
            FormBorderStyle = _isBatch ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = false;
            ClientSize = _isBatch
                ? new Size(740, 480)
                : new Size(620, startImmediately ? 175 : (_existingFilenames.Count > 0 ? 330 : 275));
            // the minimum is set once the form has been scaled to the screen (see Load below)

            var pnlMain = new Panel
            {
                BackColor = SystemColors.Control,
                Dock = DockStyle.Fill,
                Padding = new Padding(13, 12, 13, 12),
                Style = PanelStyle.Content
            };

            // ── Setup (shown before Start when not startImmediately) ──
            _setupPanel = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(0, 0, 0, 8),
                Visible = !startImmediately
            };

            _lblPreset = CreateCaption("");

            _rbGeneral = CreateRadioButton("General (BS-Roformer: vocals and instrumental)", preset == StemPreset.General);
            _rbRock = CreateRadioButton("Rock (RiffForge: vocals and instrumental for guitar-driven rock and metal)",
                preset == StemPreset.Rock);
            var presetChoices = CreateChoicesPanel(FlowDirection.TopDown);
            presetChoices.Controls.Add(_rbGeneral);
            presetChoices.Controls.Add(_rbRock);

            var splitPanel = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 0)
            };
            var lblSplit = CreateCaption("Stems:");
            var rbNoSplit = CreateRadioButton("Vocals and instrumental", !split);
            _rbSplit = CreateRadioButton("Vocals, drums, bass and other (htdemucs_ft on the instrumental: about twice as long)", split);
            var splitChoices = CreateChoicesPanel(FlowDirection.TopDown);
            splitChoices.Controls.Add(rbNoSplit);
            splitChoices.Controls.Add(_rbSplit);
            splitPanel.Controls.Add(splitChoices);
            splitPanel.Controls.Add(lblSplit);

            _existingPanel = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 0)
            };

            _lblExisting = CreateCaption("");

            // creating: keeping only makes sense when some are missing (or, splitting, some aren't split yet).
            // Exporting: existing stems are used unless they're to be made again
            var keepExisting = CanKeepExisting(split);
            _rbSkipExisting = CreateRadioButton(KeepExistingText(split), keepExisting);
            _rbReplaceExisting = CreateRadioButton("Replace existing", !keepExisting);
            _rbSplit.CheckedChanged += (s, e) => RefreshSetup();
            var existingChoices = CreateChoicesPanel(FlowDirection.LeftToRight);
            existingChoices.Controls.Add(_rbSkipExisting);
            existingChoices.Controls.Add(_rbReplaceExisting);

            // docked controls added last sit on top
            _existingPanel.Controls.Add(existingChoices);
            _existingPanel.Controls.Add(_lblExisting);

            _setupPanel.Controls.Add(_existingPanel);
            _setupPanel.Controls.Add(splitPanel);
            _setupPanel.Controls.Add(presetChoices);
            _setupPanel.Controls.Add(_lblPreset);
            RefreshSetup();

            // ── Progress (shown once running) ──
            _progressHeaderPanel = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                Visible = startImmediately
            };

            _lblTrack = CreateCaption("Starting...");
            _lblTrack.Height = 44;

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Top,
                Height = ProgressBarHeight,
                Min = 0,
                Max = Math.Max(1, filenames.Count),
                Value = 0
            };

            _lblTime = new Label
            {
                Dock = DockStyle.Top,
                Height = 32,
                Padding = new Padding(0, 8, 0, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0),
                Style = LabelStyle.Caption
            };

            _progressHeaderPanel.Controls.Add(_lblTime);
            _progressHeaderPanel.Controls.Add(_progressBar);
            _progressHeaderPanel.Controls.Add(_lblTrack);
            ShowProgressBar(_isBatch);

            // ── Track list (for multi-track batches; hidden for one track until more are added) ──
            _lstTracks = new ListView
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0),
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                HideSelection = false,
                MultiSelect = false,
                Visible = _isBatch
            };
            _lstTracks.Columns.Add("Track", 420);
            _lstTracks.Columns.Add("Status", 185);
            _lstTracks.Columns.Add("Time", 80);

            foreach (var filename in filenames)
                AddRow(filename, SetupStatus(filename));

            pnlMain.Controls.Add(_lstTracks);
            pnlMain.Controls.Add(_progressHeaderPanel);
            pnlMain.Controls.Add(_setupPanel);

            // ── Button strip ──
            _lblSummary = new Label
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                Padding = new Padding(13, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0),
                Style = LabelStyle.Caption,
                Text = startImmediately && _isBatch ? "0 of " + filenames.Count + " completed" : ""
            };

            _btnSecondary = new Button
            {
                Text = "Cancel",
                Size = new Size(116, 38),
                Margin = new Padding(5),
                Visible = !startImmediately
            };
            _btnSecondary.Click += (s, e) => { if (!_running) Close(); };

            _btnPrimary = new Button
            {
                Text = startImmediately ? "Stop" : (exportFolder != null ? "Export" : "Start"),
                Size = new Size(116, 38),
                Margin = new Padding(5)
            };
            _btnPrimary.Click += async (s, e) => await OnPrimaryButtonClick();

            var flpButtons = new FlowLayoutPanel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(7, 2, 7, 6)
            };
            flpButtons.Controls.Add(_btnSecondary);
            flpButtons.Controls.Add(_btnPrimary);

            var pnlButtons = new Panel
            {
                BackColor = SystemColors.Control,
                Dock = DockStyle.Bottom,
                Height = 53,
                Style = PanelStyle.ButtonStrip
            };
            pnlButtons.Controls.Add(_lblSummary);
            pnlButtons.Controls.Add(flpButtons);

            var linLine = new BeveledLine
            {
                Dock = DockStyle.Bottom,
                Height = 2
            };

            Controls.Add(pnlMain);
            Controls.Add(linLine);
            Controls.Add(pnlButtons);

            AcceptButton = startImmediately ? null : _btnPrimary;
            CancelButton = startImmediately ? null : _btnSecondary;

            ResumeLayout(false);
            PerformLayout();

            Load += (s, e) =>
            {
                if (_isBatch) MinimumSize = new Size(Width * 580 / 740, Height * 360 / 480);
            };

            _timer.Tick += (s, e) => ShowTime();
            Shown += async (s, e) =>
            {
                if (_startImmediately)
                {
                    _queuedIndices = Enumerable.Range(0, _allFilenames.Count).ToList();
                    // creating: every track. Exporting: only those without stems (none, when it starts immediately)
                    _jobs = _queuedIndices.ToDictionary(i => i, i =>
                        IsExport && _existingFilenames.Contains(_allFilenames[i]) ? StemJob.None : _immediateJob);
                    await Run();
                }
            };
        }

        /// <summary>Whether "keep existing" leaves anything to do (always, when exporting).</summary>
        private bool CanKeepExisting(bool split)
        {
            if (IsExport) return true;
            var lacking = split ? _allFilenames.Count - _splitFilenames.Count : _allFilenames.Count - _existingFilenames.Count;
            return lacking > 0;
        }

        private string KeepExistingText(bool split)
        {
            var text = IsExport ? "Use existing" : "Skip existing";
            return split ? text + ", only adding drums, bass and other where missing" : text;
        }

        /// <summary>The setup step's captions and existing-stems choice, for the tracks listed so far.</summary>
        private void RefreshSetup()
        {
            var count = _allFilenames.Count;
            var missing = count - _existingFilenames.Count;
            if (IsExport)
                _lblPreset.Text = (_isBatch
                    ? missing + " of " + count + " tracks have no stems."
                    : GetTrackDisplayName(_allFilenames[0]) + " has no stems.") + " Model to create them with:";
            else
                _lblPreset.Text = _isBatch
                    ? "Separation model for " + count + " tracks:"
                    : "Separation model for " + GetTrackDisplayName(_allFilenames[0]) + ":";

            _existingPanel.Visible = !_startImmediately && _existingFilenames.Count > 0;
            _lblExisting.Text = missing == 0
                ? (_isBatch ? "All " + count + " tracks already have stems:" : "This track already has stems:")
                : _existingFilenames.Count + " of " + count + " tracks already have stems:";

            var canKeep = CanKeepExisting(_rbSplit.Checked);
            _rbSkipExisting.Values.Text = KeepExistingText(_rbSplit.Checked);
            _rbSkipExisting.Enabled = canKeep;
            if (!canKeep) _rbReplaceExisting.Checked = true;
        }

        private string SetupStatus(string filename)
        {
            return _splitFilenames.Contains(filename) ? "Has split stems"
                : _existingFilenames.Contains(filename) ? "Has stems" : "Pending";
        }

        private void AddRow(string filename, string status)
        {
            var item = new ListViewItem(GetTrackDisplayName(filename));
            item.SubItems.Add(status);
            item.SubItems.Add("");
            _lstTracks.Items.Add(item);
        }

        /// <summary>What's done to a track: kept ones are skipped, or only split when splitting.</summary>
        private StemJob JobFor(string filename, bool keepExisting, bool split)
        {
            if (keepExisting && _existingFilenames.Contains(filename))
                return split && !_splitFilenames.Contains(filename) ? StemJob.Split : StemJob.None;
            return StemJob.Create;
        }

        /// <summary>
        ///     Create Stems chosen in Playlist/Library while this window is open: the tracks join it. Setting up,
        ///     they're listed with the others. Working, they're queued after the others, done with the settings chosen
        ///     at Start. Finished (showing failures), it starts again on them. Tracks still waiting aren't added twice.
        /// </summary>
        private async void AddTracks(IEnumerable<string> filenames)
        {
            var settingUp = !_running && !_finished;
            var waitingRows = settingUp ? Enumerable.Range(0, _allFilenames.Count) : _queuedIndices.Skip(_done);
            var waiting = new HashSet<string>(waitingRows.Select(i => _allFilenames[i]), StringComparer.OrdinalIgnoreCase);
            var added = filenames.Where(x => !waiting.Contains(x)).ToList();
            if (added.Count == 0) return;

            foreach (var filename in added)
            {
                var status = _application.GetStemStatus(filename);
                if (status.Found.Count > 0) _existingFilenames.Add(filename);
                if (status.HasSplitStems) _splitFilenames.Add(filename);
            }

            if (settingUp)
            {
                foreach (var filename in added)
                {
                    _allFilenames.Add(filename);
                    AddRow(filename, SetupStatus(filename));
                }
                if (_allFilenames.Count > 1) BecomeBatch();
                RefreshSetup();
                return;
            }

            var jobs = added.ToDictionary(x => x, x => JobFor(x, _keepExisting, _split), StringComparer.OrdinalIgnoreCase);
            string reason = null;
            if (jobs.Values.Contains(StemJob.Create)) reason = _application.WhyStemsCantBeCreated(_preset, _split);
            if (reason == null && jobs.Values.Contains(StemJob.Split)) reason = _application.WhyStemsCantBeSplit();
            if (reason != null)
            {
                MessageBox.Show(this, reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            foreach (var filename in added)
            {
                var index = _allFilenames.Count;
                _allFilenames.Add(filename);
                _jobs[index] = jobs[filename];
                if (jobs[filename] != StemJob.None)
                {
                    _queuedIndices.Add(index);
                    AddRow(filename, "Pending");
                }
                else
                {
                    AddRow(filename, "Skipped (has stems)");
                    SetRowStatus(index, "Skipped (has stems)", "", SystemColors.GrayText, SystemColors.Window);
                }
            }

            BecomeBatch();
            _progressBar.Max = Math.Max(1, _queuedIndices.Count);
            ShowProgressBar(_queuedIndices.Count > 1);
            ShowSummary();
            if (_running)
            {
                ShowTrackLabel();
                return;
            }

            // finished, showing failures: carry on with the new tracks
            if (_queuedIndices.Count == _done) return;
            _finished = false;
            _btnPrimary.Text = "Stop";
            await Run();
        }

        /// <summary>Shows the track list once there's more than one track, at the batch window's size.</summary>
        private void BecomeBatch()
        {
            if (_isBatch) return;
            _isBatch = true;
            _lstTracks.Visible = true;
            FormBorderStyle = FormBorderStyle.Sizable;

            // the batch size in the dialog units used above, scaled as the form was
            var scale = CurrentAutoScaleDimensions.Height / 16F;
            ClientSize = new Size(Math.Max(ClientSize.Width, (int)(740 * scale)), Math.Max(ClientSize.Height, (int)(480 * scale)));
            MinimumSize = new Size(Width * 580 / 740, Height * 360 / 480);
        }

        /// <summary>The track being worked on (while running).</summary>
        private void ShowTrackLabel()
        {
            _lblTrack.Text = (_queuedIndices.Count > 1 ? "Track " + (_done + 1) + " of " + _queuedIndices.Count + ": " : "") + _current;
        }

        private void ShowSummary()
        {
            if (_queuedIndices.Count <= 1) return;
            _progressBar.Value = Math.Min(_done, _progressBar.Max);
            _lblSummary.Text = _done + " of " + _queuedIndices.Count + " completed" +
                               (_failed.Count > 0 ? " (" + _failed.Count + " failed)" : "");
        }

        private static Label CreateCaption(string text)
        {
            return new Label
            {
                Dock = DockStyle.Top,
                Height = 27,
                Padding = new Padding(0, 5, 0, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0),
                Style = LabelStyle.Caption,
                Text = text
            };
        }

        private static KryptonRadioButton CreateRadioButton(string text, bool isChecked)
        {
            var radioButton = new KryptonRadioButton
            {
                AutoSize = true,
                Margin = new Padding(0, 2, 16, 2),
                Checked = isChecked
            };
            radioButton.Values.Text = text;
            return radioButton;
        }

        private static FlowLayoutPanel CreateChoicesPanel(FlowDirection direction)
        {
            return new FlowLayoutPanel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = direction,
                WrapContents = false,
                Padding = new Padding(12, 0, 0, 0)
            };
        }

        /// <summary>
        ///     The progress bar counts tracks, so it is only shown when more than one track is queued.
        /// </summary>
        private void ShowProgressBar(bool visible)
        {
            // measured from the labels and bar, which are already scaled to the screen once the form is shown
            _progressBar.Visible = visible;
            _progressHeaderPanel.Height = _lblTrack.Height + _lblTime.Height + (visible ? _progressBar.Height : 0);
        }

        /// <summary>
        ///     Opens the setup + progress window for one or more tracks (from Playlist or Library) and returns
        ///     straight away; the window carries on by itself.
        /// </summary>
        public static void CreateStems(IWin32Window owner, ShufflerApplication application, IEnumerable<string> filenames)
        {
            var tracks = filenames.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tracks.Count == 0) return;

            // one window at a time: the tracks join the open one
            if (IsRunning)
            {
                if (_openForm.AcceptsMoreTracks) _openForm.AddTracks(tracks);
                return;
            }

            // Check basic environment availability (use General as baseline; preset-specific model is checked on Start)
            var envReason = application.WhyStemsCantBeCreated(StemPreset.General);
            if (envReason != null && application.WhyStemsCantBeCreated(StemPreset.Rock) != null)
            {
                MessageBox.Show(owner, envReason, "Create Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Open(owner, new FrmCreateStems(application, tracks, application.StemPreset, application.SplitStems, startImmediately: false));
        }

        /// <summary>
        ///     Asks for a folder, then exports the tracks' stems there as WAVs (for Ableton etc.), creating them
        ///     first for tracks that have none (from Playlist or Library). Returns straight away; the window carries
        ///     on by itself, and opens the folder when it's done.
        /// </summary>
        public static void ExportStems(IWin32Window owner, ShufflerApplication application, IEnumerable<string> filenames)
        {
            var tracks = filenames.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tracks.Count == 0 || IsRunning) return;

            string folder;
            using (var dialog = new FolderBrowserDialog
            {
                Description = "Export the stems as WAV files to:",
                ShowNewFolderButton = true,
                SelectedPath = application.GetExportStemsFolder() ?? ""
            })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                folder = dialog.SelectedPath;
            }
            application.SetExportStemsFolder(folder);

            // tracks without stems are created first, if they can be here
            var withStems = tracks.Where(application.HasStems).ToList();
            if (withStems.Count < tracks.Count)
            {
                var reason = application.WhyStemsCantBeCreated(StemPreset.General);
                if (reason != null && application.WhyStemsCantBeCreated(StemPreset.Rock) != null)
                {
                    var missing = tracks.Count - withStems.Count;
                    var message = (missing == 1 && tracks.Count == 1 ? "This track has" : missing + " of the tracks have") +
                                  " no stems, and stems can't be created here: " + reason;
                    if (withStems.Count == 0)
                    {
                        MessageBox.Show(owner, message, "Export Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    var answer = MessageBox.Show(owner, message + "\n\nExport the " + withStems.Count + " that have stems?",
                        "Export Stems", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                    if (answer != DialogResult.OK) return;
                    tracks = withStems;
                }
            }

            // when every track has stems there's nothing to choose: export straight away
            var allHaveStems = tracks.All(application.HasStems);
            Open(owner, new FrmCreateStems(application, tracks, application.StemPreset, application.SplitStems, allHaveStems, folder));
        }

        /// <summary>
        ///     Immediately creates stems for a single track using the given preset, split into drums, bass and other
        ///     too when <paramref name="split" /> (from Edit Shuffler Details), asking only if the track already has
        ///     stems. A track with vocals and instrumental can then just be split. Modal: returns when finished or
        ///     stopped.
        /// </summary>
        public static void CreateStemsNow(IWin32Window owner, ShufflerApplication application, string filename, StemPreset preset,
            bool split)
        {
            if (string.IsNullOrEmpty(filename) || IsRunning) return;

            var job = StemJob.Create;
            var status = application.GetStemStatus(filename);
            if (split && status.HasBasicStems && !status.HasSplitStems)
            {
                var answer = MessageBox.Show(owner,
                    "This track already has vocal and instrumental stems.\n\n" +
                    "Yes: keep them, and split the instrumental into drums, bass and other.\n" +
                    "No: make all the stems again.",
                    "Create Stems", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.Yes) job = StemJob.Split;
            }
            else if (status.Found.Count > 0)
            {
                var answer = MessageBox.Show(owner, "This track already has stems. Replace them?", "Create Stems",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
            }

            var reason = job == StemJob.Split ? application.WhyStemsCantBeSplit() : application.WhyStemsCantBeCreated(preset, split);
            if (reason != null)
            {
                MessageBox.Show(owner, reason, "Create Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            application.StemPreset = preset;
            application.SplitStems = split;
            using (var form = new FrmCreateStems(application, new List<string> { filename }, preset, split, startImmediately: true,
                       immediateJob: job))
            {
                form.ShowDialog(owner);
            }
        }

        /// <summary>
        ///     Shows the window without blocking, owned by the main window, so DJing carries on while it works.
        ///     A window shown this way disposes itself when it closes.
        /// </summary>
        private static void Open(IWin32Window owner, FrmCreateStems form)
        {
            _openForm = form;
            form.FormClosed += (s, e) =>
            {
                if (_openForm != form) return;
                _openForm = null;
                RunningChanged?.Invoke(null, EventArgs.Empty);
            };
            RunningChanged?.Invoke(null, EventArgs.Empty);

            var mainForm = System.Windows.Forms.Application.OpenForms.OfType<FrmMain>().FirstOrDefault();
            form.Show((IWin32Window)mainForm ?? owner);
        }

        private async System.Threading.Tasks.Task OnPrimaryButtonClick()
        {
            if (_finished)
            {
                Close();
                return;
            }

            if (_running)
            {
                Stop();
                return;
            }

            // Setup -> Running. What's done to each track, and which are queued at all: when exporting, every
            // track is (existing stems are exported as they are); when only creating, kept ones are skipped.
            // Splitting and keeping: a track with vocals and instrumental only has them split
            var keepExisting = _existingFilenames.Count > 0 && _rbSkipExisting.Checked;
            var split = _rbSplit.Checked;
            var jobs = new Dictionary<int, StemJob>();
            var queued = new List<int>();
            for (var i = 0; i < _allFilenames.Count; i++)
            {
                var job = JobFor(_allFilenames[i], keepExisting, split);
                jobs[i] = job;
                if (job != StemJob.None || IsExport) queued.Add(i);
            }

            var preset = _rbRock.Checked ? StemPreset.Rock : StemPreset.General;
            string reason = null;
            if (jobs.Values.Contains(StemJob.Create)) reason = _application.WhyStemsCantBeCreated(preset, split);
            if (reason == null && jobs.Values.Contains(StemJob.Split)) reason = _application.WhyStemsCantBeSplit();
            if (reason != null)
            {
                MessageBox.Show(this, reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _preset = preset;
            _split = split;
            _keepExisting = keepExisting;
            _application.StemPreset = preset;
            _application.SplitStems = split;

            _queuedIndices = queued;
            _jobs = jobs;
            for (var i = 0; i < _allFilenames.Count; i++)
            {
                if (queued.Contains(i))
                    SetRowStatus(i, "Pending", "", SystemColors.WindowText, SystemColors.Window);
                else
                    SetRowStatus(i, "Skipped (has stems)", "", SystemColors.GrayText, SystemColors.Window);
            }

            if (_queuedIndices.Count == 0)
            {
                Close();
                return;
            }

            _setupPanel.Visible = false;
            _progressHeaderPanel.Visible = true;
            _btnSecondary.Visible = false;
            _btnPrimary.Text = "Stop";
            AcceptButton = null;
            CancelButton = null;

            _progressBar.Max = Math.Max(1, _queuedIndices.Count);
            _progressBar.Value = 0;
            ShowProgressBar(_queuedIndices.Count > 1);
            _lblSummary.Text = _queuedIndices.Count > 1 ? "0 of " + _queuedIndices.Count + " completed" : "";

            await Run();
        }

        private string GetTrackDisplayName(string filename)
        {
            var track = _application.GetTrackOrLoadNonLibrary(filename);
            if (track != null && !string.IsNullOrWhiteSpace(track.Description)) return track.Description;
            return Path.GetFileNameWithoutExtension(filename) ?? filename;
        }

        private async System.Threading.Tasks.Task Run()
        {
            _running = true;
            _totalTime.Start();
            _timer.Start();

            // tracks can be queued while this runs (AddTracks), so the count is read each time round; when it starts
            // again after finishing, it picks up where it left off
            for (var q = _done; q < _queuedIndices.Count; q++)
            {
                var rowIndex = _queuedIndices[q];
                if (_cancel.IsCancellationRequested)
                {
                    MarkRemainingCancelled(q);
                    break;
                }

                var filename = _allFilenames[rowIndex];
                _current = GetTrackDisplayName(filename);
                ShowTrackLabel();
                _trackTime.Restart();

                try
                {
                    StemJob job;
                    _jobs.TryGetValue(rowIndex, out job);
                    if (job == StemJob.Create)
                    {
                        _activity = _split
                            ? "Separating the vocals, drums, bass and other..."
                            : "Separating the vocals and instrumental...";
                        SetRowStatus(rowIndex, "Separating...", "", SystemColors.HighlightText, SystemColors.Highlight);
                        ShowTime();
                        await _application.CreateStemsAsync(filename, _cancel.Token, _preset, _split);
                    }
                    else if (job == StemJob.Split)
                    {
                        _activity = "Splitting the instrumental into drums, bass and other...";
                        SetRowStatus(rowIndex, "Splitting...", "", SystemColors.HighlightText, SystemColors.Highlight);
                        ShowTime();
                        await _application.SplitStemsAsync(filename, _cancel.Token);
                    }

                    if (IsExport)
                    {
                        _activity = "Exporting the stems...";
                        SetRowStatus(rowIndex, "Exporting...", "", SystemColors.HighlightText, SystemColors.Highlight);
                        ShowTime();
                        await _application.ExportStemsAsync(filename, _exportFolder);
                    }

                    _succeeded++;
                    _completedSeconds += _trackTime.Elapsed.TotalSeconds;
                    SetRowStatus(rowIndex, IsExport ? "Exported" : "Done", FormatDuration((int)_trackTime.Elapsed.TotalSeconds),
                        Color.DarkGreen, SystemColors.Window);
                }
                catch (OperationCanceledException)
                {
                    SetRowStatus(rowIndex, "Cancelled", FormatDuration((int)_trackTime.Elapsed.TotalSeconds), SystemColors.GrayText, SystemColors.Window);
                    MarkRemainingCancelled(q + 1);
                    break;
                }
                catch (Exception ex)
                {
                    _failed.Add(_current + ": " + ex.Message);
                    _completedSeconds += _trackTime.Elapsed.TotalSeconds;
                    SetRowStatus(rowIndex, "Failed: " + ex.Message, FormatDuration((int)_trackTime.Elapsed.TotalSeconds), Color.DarkRed, SystemColors.Window);
                }

                _done++;
                ShowSummary();
            }

            _timer.Stop();
            _totalTime.Stop();
            _running = false;
            _finished = true;

            // exported: show the WAVs, ready to drag into Ableton
            if (IsExport && _succeeded > 0) OpenExportFolder();

            if (_failed.Count == 0)
            {
                Close();
                return;
            }

            if (_isBatch)
            {
                _progressBar.Value = _progressBar.Max;
                _lblTrack.Text = "Finished with " + _failed.Count + " failure" + (_failed.Count == 1 ? "" : "s") + ".";
                _lblTime.Text = "Total time: " + FormatDuration((int)_totalTime.Elapsed.TotalSeconds);
                _lblSummary.Text = _succeeded + " succeeded, " + _failed.Count + " failed (see status column).";
                _btnPrimary.Text = "Close";
                _btnPrimary.Enabled = true;
            }
            else
            {
                MessageBox.Show(this, "Stems couldn't be " + (IsExport ? "exported" : "created") + " for:\n\n" +
                                      string.Join("\n\n", _failed), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Close();
            }
        }

        private void OpenExportFolder()
        {
            try
            {
                Process.Start("explorer.exe", "\"" + _exportFolder + "\"");
            }
            catch
            {
                // opening Explorer is a convenience; the files are there either way
            }
        }

        private void SetRowStatus(int index, string status, string time, Color foreColor, Color backColor)
        {
            if (_lstTracks == null || index < 0 || index >= _lstTracks.Items.Count) return;
            var item = _lstTracks.Items[index];
            item.SubItems[1].Text = status;
            item.SubItems[2].Text = time;
            item.ForeColor = foreColor;
            item.BackColor = backColor;
            item.EnsureVisible();
        }

        private void MarkRemainingCancelled(int startQueueIndex)
        {
            if (_lstTracks == null) return;
            for (var q = startQueueIndex; q < _queuedIndices.Count; q++)
            {
                SetRowStatus(_queuedIndices[q], "Cancelled", "", SystemColors.GrayText, SystemColors.Window);
            }
        }

        private void ShowTime()
        {
            if (_cancel.IsCancellationRequested)
            {
                _lblTime.Text = "Stopping...";
                return;
            }

            var trackSeconds = (int)_trackTime.Elapsed.TotalSeconds;
            if (_queuedIndices.Count <= 1)
            {
                _lblTime.Text = _activity + " " + FormatDuration(trackSeconds);
                return;
            }

            var totalSeconds = (int)_totalTime.Elapsed.TotalSeconds;
            var text = "Track: " + FormatDuration(trackSeconds) + "   |   Total: " + FormatDuration(totalSeconds);
            if (_done > 0)
            {
                var avgSeconds = _completedSeconds / _done;
                var remainingTracks = Math.Max(0, _queuedIndices.Count - _done);
                var etaSeconds = Math.Max(0, (int)Math.Round(avgSeconds * remainingTracks - trackSeconds));
                text += "   |   Est. remaining: ~" + FormatDuration(etaSeconds);
            }
            _lblTime.Text = text;
        }

        private static string FormatDuration(int totalSeconds)
        {
            if (totalSeconds >= 3600)
                return (totalSeconds / 3600) + ":" + ((totalSeconds % 3600) / 60).ToString("00") + ":" + (totalSeconds % 60).ToString("00");
            return (totalSeconds / 60) + ":" + (totalSeconds % 60).ToString("00");
        }

        private void Stop()
        {
            _cancel.Cancel();
            _btnPrimary.Enabled = false;
            ShowTime();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // closing the window while running stops the separation first; the window closes once it has
            if (_running && !_finished)
            {
                e.Cancel = true;
                Stop();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _cancel.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
