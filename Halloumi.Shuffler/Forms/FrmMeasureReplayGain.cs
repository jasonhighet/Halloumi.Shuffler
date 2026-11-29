using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Halloumi.Common.Windows.Controls;
using Halloumi.Common.Windows.Forms;
using Button = Halloumi.Common.Windows.Controls.Button;
using Label = Halloumi.Common.Windows.Controls.Label;
using LabelStyle = Halloumi.Common.Windows.Controls.LabelStyle;
using Panel = Halloumi.Common.Windows.Controls.Panel;
using ProgressBar = Halloumi.Common.Windows.Controls.ProgressBar;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    ///     Library > Measure Replay Gain: measures and tags every shuffler track that has no ReplayGain 2.0 tags yet
    ///     (docs/replay-gain.md). Not modal, so DJing carries on while it works; one at a time. Stop finishes the
    ///     track in hand and stops; running it again carries on from there, as measured tracks are skipped.
    ///     Laid out like Create Stems: a Content panel, a bevelled line and a ButtonStrip.
    /// </summary>
    public class FrmMeasureReplayGain : BaseForm
    {
        private static FrmMeasureReplayGain _openForm;

        private readonly ShufflerApplication _application;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Label _lblTrack;
        private readonly ProgressBar _progressBar;
        private readonly Label _lblSummary;
        private readonly Button _btnStop;
        private readonly List<string> _failed = new List<string>();
        private bool _running;

        private FrmMeasureReplayGain(ShufflerApplication application)
        {
            _application = application;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(8F, 16F);
            AutoScaleMode = AutoScaleMode.Font;

            Text = "Measure Replay Gain";
            AllowFormChrome = false;
            UseApplicationIcon = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = false;
            ClientSize = new Size(620, 175);

            var pnlMain = new Panel
            {
                BackColor = SystemColors.Control,
                Dock = DockStyle.Fill,
                Padding = new Padding(13, 12, 13, 12),
                Style = PanelStyle.Content
            };

            _lblTrack = new Label
            {
                Dock = DockStyle.Top,
                Height = 44,
                Padding = new Padding(0, 5, 0, 0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0),
                Style = LabelStyle.Caption,
                Text = "Finding shuffler tracks..."
            };

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Top,
                Height = 20,
                Min = 0,
                Max = 1,
                Value = 0
            };

            pnlMain.Controls.Add(_progressBar);
            pnlMain.Controls.Add(_lblTrack);

            _lblSummary = new Label
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                Padding = new Padding(13, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point, 0),
                Style = LabelStyle.Caption
            };

            _btnStop = new Button
            {
                Text = "Stop",
                Size = new Size(116, 38),
                Margin = new Padding(5)
            };
            _btnStop.Click += (s, e) =>
            {
                if (_running)
                {
                    _cancel.Cancel();
                    _btnStop.Enabled = false;
                    _lblTrack.Text += " (stopping after this track)";
                }
                else
                {
                    Close();
                }
            };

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
            flpButtons.Controls.Add(_btnStop);

            var pnlButtons = new Panel
            {
                BackColor = SystemColors.Control,
                Dock = DockStyle.Bottom,
                Height = 53,
                Style = PanelStyle.ButtonStrip
            };
            pnlButtons.Controls.Add(_lblSummary);
            pnlButtons.Controls.Add(flpButtons);

            Controls.Add(pnlMain);
            Controls.Add(new BeveledLine { Dock = DockStyle.Bottom, Height = 2 });
            Controls.Add(pnlButtons);

            ResumeLayout(false);
            PerformLayout();

            Shown += async (s, e) => await Run();

            // closing while it runs stops it (after the track in hand)
            FormClosing += (s, e) => _cancel.Cancel();
            FormClosed += (s, e) => _openForm = null;
        }

        /// <summary>Opens the window (or brings the open one forward) and starts measuring.</summary>
        public static void Open(IWin32Window owner, ShufflerApplication application)
        {
            if (_openForm != null && !_openForm.IsDisposed)
            {
                _openForm.WindowState = FormWindowState.Normal;
                _openForm.Activate();
                return;
            }

            _openForm = new FrmMeasureReplayGain(application);
            _openForm.Show(owner);
        }

        private async Task Run()
        {
            _running = true;

            var filenames = await Task.Run(() => _application.GetShufflerTrackFilenames());
            _progressBar.Max = Math.Max(1, filenames.Count);

            int measured = 0, skipped = 0, done = 0;

            foreach (var filename in filenames)
            {
                if (_cancel.IsCancellationRequested || IsDisposed) break;

                // once Stop is pressed the label keeps saying so
                if (_btnStop.Enabled)
                    _lblTrack.Text = "Track " + (done + 1) + " of " + filenames.Count + ": " +
                                      Path.GetFileNameWithoutExtension(filename);

                try
                {
                    var status = await Task.Run(() => _application.MeasureReplayGain(filename));
                    if (status.Problem != null) _failed.Add(Path.GetFileName(filename) + ": " + status.Problem);
                    else if (status.JustMeasured) measured++;
                    else skipped++;
                }
                catch (Exception ex)
                {
                    _failed.Add(Path.GetFileName(filename) + ": " + ex.Message);
                }

                done++;
                if (IsDisposed) return;
                _progressBar.Value = done;
                _lblSummary.Text = Summary(measured, skipped);
            }

            _running = false;
            if (IsDisposed) return;

            _lblTrack.Text = done == filenames.Count
                ? "Done: every shuffler track has ReplayGain 2.0 tags" + (_failed.Count > 0 ? " except those that failed." : ".")
                : "Stopped after " + done + " of " + filenames.Count + ". Run it again to carry on.";
            _lblSummary.Text = Summary(measured, skipped);
            _btnStop.Text = "Close";
            _btnStop.Enabled = true;

            if (_failed.Count > 0)
                MessageBox.Show(this, "These tracks couldn't be measured:" + Environment.NewLine + Environment.NewLine +
                                      string.Join(Environment.NewLine, _failed.GetRange(0, Math.Min(30, _failed.Count))) +
                                      (_failed.Count > 30 ? Environment.NewLine + "... and " + (_failed.Count - 30) + " more." : ""),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private string Summary(int measured, int skipped)
        {
            return measured + " measured, " + skipped + " already done" + (_failed.Count > 0 ? ", " + _failed.Count + " failed" : "");
        }
    }
}
