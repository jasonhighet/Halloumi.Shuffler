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
    ///     starts with a setup step (preset + existing-stems handling, for Playlist/Library) or starts immediately
    ///     (for Edit Shuffler Details). From Playlist/Library it isn't modal, so DJing carries on while it works;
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
        ///     True while a Create Stems window is open (setting up or separating). Everything that starts
        ///     creating stems is disabled meanwhile, so two separations never share the GPU.
        /// </summary>
        public static bool IsRunning => _openForm != null && !_openForm.IsDisposed;

        /// <summary>Raised on the UI thread when <see cref="IsRunning" /> changes.</summary>
        public static event EventHandler RunningChanged;

        private readonly ShufflerApplication _application;
        private readonly List<string> _allFilenames;
        private readonly HashSet<string> _existingFilenames;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Stopwatch _trackTime = new Stopwatch();
        private readonly Stopwatch _totalTime = new Stopwatch();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly List<string> _failed = new List<string>();
        private readonly bool _isBatch;
        private readonly bool _startImmediately;

        /// <summary>Export Stems: where the WAVs go. Null when only creating stems.</summary>
        private readonly string _exportFolder;

        private readonly System.Windows.Forms.Panel _setupPanel;
        private readonly KryptonRadioButton _rbGeneral;
        private readonly KryptonRadioButton _rbRock;
        private readonly KryptonRadioButton _rbSkipExisting;

        private readonly System.Windows.Forms.Panel _progressHeaderPanel;
        private readonly Label _lblTrack;
        private readonly ProgressBar _progressBar;
        private readonly Label _lblTime;

        private readonly ListView _lstTracks;
        private readonly Label _lblSummary;
        private readonly Button _btnPrimary;
        private readonly Button _btnSecondary;

        private List<int> _queuedIndices = new List<int>();

        /// <summary>The queued tracks whose stems are created (the rest are only exported).</summary>
        private HashSet<int> _createIndices = new HashSet<int>();

        private StemPreset _preset;
        private string _current = "";
        private string _activity = "Separating the vocals and instrumental...";
        private int _done;
        private int _succeeded;
        private double _completedSeconds;
        private bool _running;
        private bool _finished;

        private bool IsExport => _exportFolder != null;

        private FrmCreateStems(ShufflerApplication application, List<string> filenames, StemPreset preset, bool startImmediately,
            string exportFolder = null)
        {
            _application = application;
            _allFilenames = filenames;
            _preset = preset;
            _startImmediately = startImmediately;
            _exportFolder = exportFolder;
            _isBatch = filenames.Count > 1;
            _existingFilenames = new HashSet<string>(
                filenames.Where(application.HasStems),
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
                : new Size(620, startImmediately ? 175 : (_existingFilenames.Count > 0 ? 250 : 195));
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

            var missingCount = filenames.Count - _existingFilenames.Count;
            string presetCaption;
            if (IsExport)
                presetCaption = (_isBatch
                    ? missingCount + " of " + filenames.Count + " tracks have no stems."
                    : GetTrackDisplayName(filenames[0]) + " has no stems.") + " Model to create them with:";
            else
                presetCaption = _isBatch
                    ? "Separation model for " + filenames.Count + " tracks:"
                    : "Separation model for " + GetTrackDisplayName(filenames[0]) + ":";
            var lblPreset = CreateCaption(presetCaption);

            _rbGeneral = CreateRadioButton("General (BS-Roformer: vocals and instrumental)", preset == StemPreset.General);
            _rbRock = CreateRadioButton("Rock (RiffForge: vocals and instrumental for guitar-driven rock and metal)",
                preset == StemPreset.Rock);
            var presetChoices = CreateChoicesPanel(FlowDirection.TopDown);
            presetChoices.Controls.Add(_rbGeneral);
            presetChoices.Controls.Add(_rbRock);

            var existingPanel = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 0),
                Visible = !startImmediately && _existingFilenames.Count > 0
            };

            var allHaveStems = _existingFilenames.Count == filenames.Count;
            var lblExisting = CreateCaption(allHaveStems
                ? (_isBatch ? "All " + filenames.Count + " tracks already have stems:" : "This track already has stems:")
                : _existingFilenames.Count + " of " + filenames.Count + " tracks already have stems:");

            // creating: skipping only makes sense when some are missing. Exporting: existing stems are used unless
            // they're to be made again
            var keepExisting = IsExport || !allHaveStems;
            _rbSkipExisting = CreateRadioButton(IsExport ? "Use existing" : "Skip existing", keepExisting);
            _rbSkipExisting.Enabled = keepExisting;
            var rbReplaceExisting = CreateRadioButton("Replace existing", !keepExisting);
            var existingChoices = CreateChoicesPanel(FlowDirection.LeftToRight);
            existingChoices.Controls.Add(_rbSkipExisting);
            existingChoices.Controls.Add(rbReplaceExisting);

            // docked controls added last sit on top
            existingPanel.Controls.Add(existingChoices);
            existingPanel.Controls.Add(lblExisting);

            _setupPanel.Controls.Add(existingPanel);
            _setupPanel.Controls.Add(presetChoices);
            _setupPanel.Controls.Add(lblPreset);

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

            // ── Track list (for multi-track batches) ──
            if (_isBatch)
            {
                _lstTracks = new ListView
                {
                    Dock = DockStyle.Fill,
                    Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0),
                    View = View.Details,
                    FullRowSelect = true,
                    GridLines = true,
                    HeaderStyle = ColumnHeaderStyle.Nonclickable,
                    HideSelection = false,
                    MultiSelect = false
                };
                _lstTracks.Columns.Add("Track", 420);
                _lstTracks.Columns.Add("Status", 185);
                _lstTracks.Columns.Add("Time", 80);

                foreach (var filename in filenames)
                {
                    var item = new ListViewItem(GetTrackDisplayName(filename));
                    item.SubItems.Add(_existingFilenames.Contains(filename) ? "Has stems" : "Pending");
                    item.SubItems.Add("");
                    _lstTracks.Items.Add(item);
                }
            }

            if (_lstTracks != null) pnlMain.Controls.Add(_lstTracks);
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
                    _createIndices = new HashSet<int>(_queuedIndices.Where(i =>
                        !IsExport || !_existingFilenames.Contains(_allFilenames[i])));
                    await Run();
                }
            };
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
            if (tracks.Count == 0 || IsRunning) return;

            // Check basic environment availability (use General as baseline; preset-specific model is checked on Start)
            var envReason = application.WhyStemsCantBeCreated(StemPreset.General);
            if (envReason != null && application.WhyStemsCantBeCreated(StemPreset.Rock) != null)
            {
                MessageBox.Show(owner, envReason, "Create Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Open(owner, new FrmCreateStems(application, tracks, application.StemPreset, startImmediately: false));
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
            Open(owner, new FrmCreateStems(application, tracks, application.StemPreset, allHaveStems, folder));
        }

        /// <summary>
        ///     Immediately creates stems for a single track using the given preset (from Edit Shuffler Details),
        ///     asking only if the track already has stems. Modal: returns when finished or stopped.
        /// </summary>
        public static void CreateStemsNow(IWin32Window owner, ShufflerApplication application, string filename, StemPreset preset)
        {
            if (string.IsNullOrEmpty(filename) || IsRunning) return;

            var reason = application.WhyStemsCantBeCreated(preset);
            if (reason != null)
            {
                MessageBox.Show(owner, reason, "Create Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (application.HasStems(filename))
            {
                var answer = MessageBox.Show(owner, "This track already has stems. Replace them?", "Create Stems",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
            }

            application.StemPreset = preset;
            using (var form = new FrmCreateStems(application, new List<string> { filename }, preset, startImmediately: true))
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

            // Setup -> Running. Which tracks get stems made, and which are queued at all: when exporting, every
            // track is (existing stems are exported as they are); when only creating, kept ones are skipped
            var keepExisting = _existingFilenames.Count > 0 && _rbSkipExisting.Checked;
            var create = new HashSet<int>();
            var queued = new List<int>();
            for (var i = 0; i < _allFilenames.Count; i++)
            {
                var keep = keepExisting && _existingFilenames.Contains(_allFilenames[i]);
                if (!keep) create.Add(i);
                if (!keep || IsExport) queued.Add(i);
            }

            var preset = _rbRock.Checked ? StemPreset.Rock : StemPreset.General;
            if (create.Count > 0)
            {
                var reason = _application.WhyStemsCantBeCreated(preset);
                if (reason != null)
                {
                    MessageBox.Show(this, reason, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                _preset = preset;
                _application.StemPreset = preset;
            }

            _queuedIndices = queued;
            _createIndices = create;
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

            for (var q = 0; q < _queuedIndices.Count; q++)
            {
                var rowIndex = _queuedIndices[q];
                if (_cancel.IsCancellationRequested)
                {
                    MarkRemainingCancelled(q);
                    break;
                }

                var filename = _allFilenames[rowIndex];
                _current = GetTrackDisplayName(filename);
                _lblTrack.Text = (_queuedIndices.Count > 1 ? "Track " + (q + 1) + " of " + _queuedIndices.Count + ": " : "") + _current;
                _trackTime.Restart();

                try
                {
                    if (_createIndices.Contains(rowIndex))
                    {
                        _activity = "Separating the vocals and instrumental...";
                        SetRowStatus(rowIndex, "Separating...", "", SystemColors.HighlightText, SystemColors.Highlight);
                        ShowTime();
                        await _application.CreateStemsAsync(filename, _cancel.Token, _preset);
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
                if (_queuedIndices.Count > 1)
                {
                    _progressBar.Value = Math.Min(_done, _progressBar.Max);
                    _lblSummary.Text = _done + " of " + _queuedIndices.Count + " completed" +
                                       (_failed.Count > 0 ? " (" + _failed.Count + " failed)" : "");
                }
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
