using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Halloumi.Common.Windows.Forms;
using Label = Halloumi.Common.Windows.Controls.Label;
using Button = Halloumi.Common.Windows.Controls.Button;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    ///     Creates stems for one or more tracks (docs/stems.md, step 5): a modal progress window with the track it's
    ///     on, how long it's taken, and Stop. Used by Edit Shuffler Details and the library's Create Stems menu.
    ///     Modal on purpose: separating works the GPU hard, and audio played meanwhile glitches.
    /// </summary>
    public class FrmCreateStems : BaseForm
    {
        private readonly ShufflerApplication _application;
        private readonly List<string> _filenames;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Stopwatch _trackTime = new Stopwatch();
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly List<string> _failed = new List<string>();
        private readonly Label _lblTrack;
        private readonly Label _lblTime;
        private readonly Button _btnStop;
        private string _current = "";
        private int _done;
        private bool _finished;

        private FrmCreateStems(ShufflerApplication application, List<string> filenames)
        {
            _application = application;
            _filenames = filenames;

            Text = "Create Stems";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(620, 170);
            AutoScaleMode = AutoScaleMode.Font;

            var panel = new Halloumi.Common.Windows.Controls.Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                Style = Halloumi.Common.Windows.Controls.PanelStyle.Content
            };
            _lblTrack = new Label { Dock = DockStyle.Top, Height = 56, Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption, Text = "Starting..." };
            _lblTime = new Label { Dock = DockStyle.Top, Height = 34, Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption };
            _btnStop = new Button { Text = "Stop", Size = new Size(116, 38), Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            _btnStop.Location = new Point(ClientSize.Width - _btnStop.Width - 16, ClientSize.Height - _btnStop.Height - 14);
            _btnStop.Click += (s, e) => Stop();

            panel.Controls.Add(_lblTime);
            panel.Controls.Add(_lblTrack);
            Controls.Add(_btnStop);
            Controls.Add(panel);
            _btnStop.BringToFront();

            _timer.Tick += (s, e) => ShowTime();
            Shown += async (s, e) => await Run();
        }

        /// <summary>
        ///     Creates stems for the tracks, after checking the separator is there and asking what to do with tracks
        ///     that already have stems. Returns when it's finished or stopped.
        /// </summary>
        public static void CreateStems(IWin32Window owner, ShufflerApplication application, IEnumerable<string> filenames)
        {
            var tracks = filenames.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tracks.Count == 0) return;

            var reason = application.WhyStemsCantBeCreated();
            if (reason != null)
            {
                MessageBox.Show(owner, reason, "Create Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var existing = tracks.Where(application.HasStems).ToList();
            if (existing.Count > 0)
            {
                var question = tracks.Count == 1
                    ? "This track already has stems. Replace them?"
                    : existing.Count + " of these " + tracks.Count + " tracks already have stems.\n\n" +
                      "Yes: replace them.\nNo: skip them.";
                var buttons = tracks.Count == 1 ? MessageBoxButtons.OKCancel : MessageBoxButtons.YesNoCancel;
                var answer = MessageBox.Show(owner, question, "Create Stems", buttons, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel) return;
                if (answer == DialogResult.No) tracks = tracks.Except(existing, StringComparer.OrdinalIgnoreCase).ToList();
                if (tracks.Count == 0) return;
            }

            using (var form = new FrmCreateStems(application, tracks))
            {
                form.ShowDialog(owner);
            }
        }

        private async System.Threading.Tasks.Task Run()
        {
            _timer.Start();
            foreach (var filename in _filenames)
            {
                if (_cancel.IsCancellationRequested) break;

                var track = _application.GetTrackByFilename(filename);
                _current = track == null ? filename : track.Description;
                _lblTrack.Text = (_filenames.Count > 1 ? "Track " + (_done + 1) + " of " + _filenames.Count + ": " : "") + _current;
                _trackTime.Restart();
                ShowTime();

                try
                {
                    await _application.CreateStemsAsync(filename, _cancel.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _failed.Add(_current + ": " + ex.Message);
                }
                _done++;
            }

            _timer.Stop();
            _finished = true;

            if (_failed.Count > 0)
                MessageBox.Show(this, "Stems couldn't be created for:\n\n" + string.Join("\n\n", _failed), "Create Stems",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);

            Close();
        }

        private void ShowTime()
        {
            var seconds = (int)_trackTime.Elapsed.TotalSeconds;
            _lblTime.Text = _cancel.IsCancellationRequested
                ? "Stopping..."
                : "Separating the vocals and instrumental... " + seconds / 60 + ":" + (seconds % 60).ToString("00");
        }

        private void Stop()
        {
            _cancel.Cancel();
            _btnStop.Enabled = false;
            ShowTime();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // closing the window stops the separation first; the window closes once it has
            if (!_finished)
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
