using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Shuffler.AudioEngine.Loops;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    ///     The Stems panel on the Mixer view (docs/stems.md, "Controls"): the current track's dub channels, one row
    ///     each (Vocals, Drums, Bass, Other; or Vocals and Music for a track that isn't split). Mouse only.
    ///     <list type="bullet">
    ///         <item><b>Channel button</b> (lit = playing): drops the channel out or brings it back, a 50 ms fade.</item>
    ///         <item><b>Throw</b> (vocals, other), while held: the channel plays and goes to the dub delay. Let go: the
    ///             send closes (the echoes ring out) and the channel drops out.</item>
    ///         <item><b>Push</b> (drums), while held: the drums go to the dub delay; they play on either way.</item>
    ///         <item><b>Reverb</b> slider (vocals, drums, other): how much goes to the dub reverb. The levels belong to
    ///             the desk, so they carry on to the next track.</item>
    ///         <item><b>Delay</b>: the dub delay's length, for the delays Shuffler can sync to the BPM.</item>
    ///         <item><b>Feedback</b> slider: how long the echoes hang around, across the delay plug-in's whole
    ///             feedback knob. Greyed out for a plug-in whose feedback Shuffler doesn't know.</item>
    ///     </list>
    ///     After the track's channels come its loop channels (docs/loop-stems.md, "Playing them live"): a row for
    ///     each loop slot the current track has rendered (Perc 1, Perc 2, Extra 1, Extra 2), shown only when it has
    ///     some. Each starts out: click to bring it in. Push (Perc) or Throw (Extra), and Reverb, as for the stems.
    ///     The panel grows by a row for each.
    ///     <para>
    ///     It polls <see cref="ShufflerApplication.GetStemPlayback" /> and <see cref="ShufflerApplication.GetLoopPlayback" />
    ///     four times a second, because whether the buttons work depends on where the track is (not in the fade-out).
    ///     </para>
    /// </summary>
    public partial class StemsControl : UserControl
    {
        private readonly Timer _timer = new Timer { Interval = 250 };
        private readonly List<ChannelRow> _rows = new List<ChannelRow>();
        private bool _binding;

        /// <summary>The send held down with the mouse, if any.</summary>
        private StemType? _held;

        // the loop rows, under the channel rows
        private const int RowHeight = 38;
        private readonly List<LoopRow> _loopRows = new List<LoopRow>();
        private LoopSlotType? _heldLoop;
        private int _loopRowsShown;

        private Slider _feedback;
        private int _feedbackShown = -1;

        // Find Loops... (docs/loop-stems.md, "The loop browser"): one window, for the track it was opened on
        private Halloumi.Common.Windows.Controls.Button _btnFindLoops;
        private Forms.FrmFindLoops _findLoops;
        private string _findLoopsTrack;

        public StemsControl()
        {
            InitializeComponent();
            for (var i = 0; i < DubChannel.Split.Count; i++) _rows.Add(CreateRow(i));
            for (var i = 0; i < LoopSlots.AllTypes.Count; i++) _loopRows.Add(CreateLoopRow(DubChannel.Split.Count + i));
            CreateFeedbackRow();
            CreateFindLoopsRow();
            _timer.Tick += (sender, e) => Bind();
        }

        private const int FindLoopsRowHeight = 44;

        /// <summary>The Find Loops... button, under the feedback row (the panel grows to fit it in Initialize).</summary>
        private void CreateFindLoopsRow()
        {
            const int height = FindLoopsRowHeight;
            var row = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                Height = height,
                Padding = new Padding(6, 4, 6, 4)
            };
            _btnFindLoops = new Halloumi.Common.Windows.Controls.Button
            {
                Text = "Find Loops...",
                Dock = DockStyle.Left,
                Width = 170,
                Enabled = false
            };
            _btnFindLoops.Click += (sender, e) => OpenFindLoops();
            row.Controls.Add(_btnFindLoops);

            // docked under the feedback row: the status label (index 0, Fill) docks last
            pnlStems.Controls.Add(row);
            pnlStems.Controls.SetChildIndex(row, 1);
        }

        /// <summary>
        ///     Opens the loop browser for the current track, or brings it to the front. A window left open on an
        ///     earlier track is closed first.
        /// </summary>
        private void OpenFindLoops()
        {
            var track = Application?.GetLoopAuditionTrack();
            if (track == null) return;

            if (_findLoops != null && !_findLoops.IsDisposed)
            {
                if (string.Equals(_findLoopsTrack, track.Filename, StringComparison.OrdinalIgnoreCase))
                {
                    _findLoops.Activate();
                    return;
                }
                _findLoops.Close();
            }

            _findLoops = new Forms.FrmFindLoops(Application, track.Filename);
            _findLoopsTrack = track.Filename;
            _findLoops.FormClosed += (sender, e) => _findLoops = null;
            _findLoops.Show(FindForm());
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ShufflerApplication Application { get; set; }

        private KryptonRadioButton[] DelayButtons => new[]
            { rdbDelay1, rdbDelay2, rdbDelay5, rdbDelay3, rdbDelay6, rdbDelay4, rdbDelayNone };

        public void Initialize()
        {
            // the mixer sets the panel's height after it's built: make room for the Find Loops row
            Height += FindLoopsRowHeight;
            BindDelay();
            Bind();
            _timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                components?.Dispose();
            }
            base.Dispose(disposing);
        }

        // ---------- the rows ----------

        private sealed class ChannelRow
        {
            public StemType? Channel;
            public KryptonCheckButton Toggle;
            public KryptonCheckButton Send;
            public KryptonLabel ReverbLabel;
            public Slider Reverb;
            public int ReverbShown = -1;
        }

        private ChannelRow CreateRow(int index)
        {
            var row = new ChannelRow
            {
                Toggle = new KryptonCheckButton
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(4, 2, 4, 2),
                    Enabled = false
                },
                Send = new KryptonCheckButton
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(4, 2, 4, 2),
                    Enabled = false
                },
                ReverbLabel = new KryptonLabel
                {
                    // the column sizes to the label, so the whole word shows at any screen scaling
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    LabelStyle = ComponentFactory.Krypton.Toolkit.LabelStyle.NormalControl,
                    Margin = new Padding(8, 0, 4, 0),
                    Values = { Text = "Reverb" }
                },
                Reverb = CreateSlider()
            };
            row.Toggle.Values.Text = DubChannel.Name(DubChannel.Split[index]);
            row.Send.Values.Text = SendText(DubChannel.SendKind(DubChannel.Split[index]));

            row.Toggle.Click += (sender, e) => ToggleClicked(row);
            row.Send.MouseDown += (sender, e) => SendPressed(row, e);
            row.Send.MouseUp += (sender, e) => SendReleased(e);
            row.Reverb.Scrolled += (sender, e) => ReverbMoved(row);
            row.Reverb.Slid += (sender, e) =>
            {
                ReverbMoved(row);
                Application?.SaveStemReverbLevels();
            };

            tblChannels.Controls.Add(row.Toggle, 0, index);
            tblChannels.Controls.Add(row.Send, 1, index);
            tblChannels.Controls.Add(row.ReverbLabel, 2, index);
            tblChannels.Controls.Add(row.Reverb, 3, index);
            return row;
        }

        /// <summary>A small 0–100 slider, styled like the sample library's volume.</summary>
        private static Slider CreateSlider()
        {
            return new Slider
            {
                Animated = false,
                BackColor = Color.White,
                ButtonAccentColor = Color.FromArgb(128, 64, 64, 64),
                ButtonColor = Color.FromArgb(160, 0, 0, 0),
                ButtonCornerRadius = 2u,
                ButtonSize = new Size(24, 12),
                ButtonStyle = MediaSlider.MediaSlider.ButtonType.GlassInline,
                Dock = DockStyle.Fill,
                LargeChange = 10,
                Margin = new Padding(0, 2, 6, 2),
                Maximum = 100,
                Minimum = 0,
                Orientation = Orientation.Horizontal,
                ShowButtonOnHover = false,
                SliderFlyOut = MediaSlider.MediaSlider.FlyOutStyle.None,
                SmallChange = 2,
                SmoothScrolling = false,
                TickStyle = TickStyle.None,
                TrackDepth = 6,
                TrackFillColor = Color.Transparent,
                TrackShadow = false,
                TrackStyle = MediaSlider.MediaSlider.TrackType.Progress,
                Value = 0,
                WheelScrollTicks = 3,
                Enabled = false
            };
        }

        /// <summary>The Feedback row, under the delay lengths.</summary>
        private void CreateFeedbackRow()
        {
            var row = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Top,
                Height = 34,
                Padding = new Padding(6, 0, 6, 0)
            };
            _feedback = CreateSlider();
            _feedback.Margin = new Padding(0);
            var label = new Halloumi.Common.Windows.Controls.Label
            {
                Dock = DockStyle.Left,
                Font = lblDelay.Font,
                Margin = new Padding(4, 0, 4, 0),
                Style = Halloumi.Common.Windows.Controls.LabelStyle.Caption,
                Text = "Feedback:",
                TextAlign = ContentAlignment.MiddleLeft,
                Width = lblDelay.Width + 8
            };
            var slider = new System.Windows.Forms.Panel
            {
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 6, 8, 6)
            };
            slider.Controls.Add(_feedback);
            row.Controls.Add(slider);
            row.Controls.Add(label);

            _feedback.Scrolled += (sender, e) => FeedbackMoved();
            _feedback.Slid += (sender, e) =>
            {
                FeedbackMoved();
                Application?.SaveDubDelayFeedback();
            };

            // docked under the delay lengths: the status label (index 0, Fill) docks last, this just before it
            pnlStems.Controls.Add(row);
            pnlStems.Controls.SetChildIndex(row, 1);
        }

        private void FeedbackMoved()
        {
            if (_binding || Application == null) return;
            _feedbackShown = _feedback.ScrollValue;
            Application.SetDubDelayFeedback(_feedbackShown / 100f);
        }

        /// <summary>Greyed out when the delay plug-in has no feedback Shuffler knows (it can change in Plugin Settings).</summary>
        private void BindFeedback()
        {
            var feedback = Application.GetDubDelayFeedback();
            if (_feedback.Enabled != feedback.HasValue) _feedback.Enabled = feedback.HasValue;
            if (!feedback.HasValue) return;
            var level = (int)Math.Round(feedback.Value * 100);
            if (_feedbackShown == level) return;
            _feedbackShown = level;
            _feedback.Value = level;
        }

        private static string SendText(StemSendKind kind)
        {
            return kind == StemSendKind.Push ? "Push" : kind == StemSendKind.Throw ? "Throw" : "";
        }

        // ---------- binding ----------

        private void Bind()
        {
            if (Application == null || IsDisposed) return;

            var state = Application.GetStemPlayback();
            _binding = true;
            try
            {
                for (var i = 0; i < _rows.Count; i++)
                {
                    var channel = i < state.Channels.Count ? state.Channels[i] : null;
                    if (channel == null && state.Channels.Count == 0)
                        BindEmptyRow(_rows[i], DubChannel.Split[i]); // no stems: the four channels, greyed out
                    else
                        BindRow(_rows[i], channel, state);
                }

                string status;
                if (!state.HasStems)
                    status = string.IsNullOrEmpty(state.Status) ? "No stems." : state.Status;
                else if (state.Channels.Any(x => x.Sending))
                    status = "Sending " + string.Join(" and ", state.Channels.Where(x => x.Sending).Select(x => x.Name.ToLowerInvariant())) +
                             " to the delay.";
                else if (!state.CanSwitch && state.Channels.All(x => x.On))
                    status = state.Status + " Not during the fade-out.";
                else
                    status = state.Status;

                status = BindLoops(status);
                if (lblStatus.Text != status) lblStatus.Text = status;

                var hasTrack = !Application.IsCurrentTrackNull;
                if (_btnFindLoops.Enabled != hasTrack) _btnFindLoops.Enabled = hasTrack;

                BindFeedback();
            }
            finally
            {
                _binding = false;
            }
        }

        private static void BindEmptyRow(ChannelRow row, StemType type)
        {
            row.Channel = null;
            SetText(row.Toggle, DubChannel.Name(type));
            SetIfChanged(row.Toggle, false, false);
            SetVisible(row.Toggle, true);

            var kind = DubChannel.SendKind(type);
            SetText(row.Send, SendText(kind));
            SetIfChanged(row.Send, false, false);
            SetVisible(row.Send, kind != StemSendKind.None);

            var reverb = DubChannel.HasReverb(type);
            SetVisible(row.ReverbLabel, reverb);
            SetVisible(row.Reverb, reverb);
            if (row.Reverb.Enabled) row.Reverb.Enabled = false;
        }

        private void BindRow(ChannelRow row, StemChannelState channel, StemPlaybackState state)
        {
            row.Channel = channel?.Type;
            var shown = channel != null;
            SetVisible(row.Toggle, shown);
            SetVisible(row.Send, shown && channel.SendKind != StemSendKind.None);
            SetVisible(row.ReverbLabel, shown && channel.HasReverb);
            SetVisible(row.Reverb, shown && channel.HasReverb);
            if (!shown) return;

            var anySending = state.Channels.Any(x => x.Sending);

            // dropping out needs the track before its fade-out; bringing back always works. Not while a throw on
            // this channel is held (letting go decides)
            SetText(row.Toggle, channel.Name);
            SetIfChanged(row.Toggle, !channel.Sending && (state.CanSwitch || !channel.On), channel.On);

            SetText(row.Send, SendText(channel.SendKind));
            SetIfChanged(row.Send, channel.Sending || (state.CanSwitch && !anySending), channel.Sending);

            if (!row.Reverb.Enabled) row.Reverb.Enabled = true;
            var level = (int)Math.Round(channel.ReverbLevel * 100);
            if (row.ReverbShown != level)
            {
                row.ReverbShown = level;
                row.Reverb.Value = level;
            }
        }

        private static void SetIfChanged(KryptonCheckButton button, bool enabled, bool on)
        {
            if (button.Enabled != enabled) button.Enabled = enabled;
            if (button.Checked != on) button.Checked = on;
        }

        private static void SetText(KryptonCheckButton button, string text)
        {
            if (button.Values.Text != text) button.Values.Text = text;
        }

        private static void SetVisible(Control control, bool visible)
        {
            if (control.Visible != visible) control.Visible = visible;
        }

        // ---------- the controls ----------

        private void ToggleClicked(ChannelRow row)
        {
            if (_binding || Application == null || row.Channel == null) return;
            var channel = Application.GetStemPlayback().Channels.FirstOrDefault(x => x.Type == row.Channel);
            if (channel != null) Application.SetStemChannelOn(channel.Type, !channel.On);
            Bind();
        }

        private void SendPressed(ChannelRow row, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || Application == null || row.Channel == null || _held != null) return;
            if (Application.StartStemSend(row.Channel.Value)) _held = row.Channel;
            Bind();
        }

        private void SendReleased(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _held == null) return;
            var channel = _held.Value;
            _held = null;
            Application?.EndStemSend(channel);
            Bind();
        }

        private void ReverbMoved(ChannelRow row)
        {
            if (_binding || Application == null || row.Channel == null) return;
            var level = row.Reverb.ScrollValue;
            row.ReverbShown = level;
            Application.SetStemReverbLevel(row.Channel.Value, level / 100f);
        }

        // ---------- the loop rows (docs/loop-stems.md, "Playing them live") ----------

        private sealed class LoopRow
        {
            public LoopSlotType? Slot;
            public KryptonCheckButton Toggle;
            public KryptonCheckButton Send;
            public KryptonLabel ReverbLabel;
            public Slider Reverb;
            public int ReverbShown = -1;
        }

        private LoopRow CreateLoopRow(int index)
        {
            var row = new LoopRow
            {
                Toggle = new KryptonCheckButton { Dock = DockStyle.Fill, Margin = new Padding(4, 2, 4, 2), Enabled = false },
                Send = new KryptonCheckButton { Dock = DockStyle.Fill, Margin = new Padding(4, 2, 4, 2), Enabled = false },
                ReverbLabel = new KryptonLabel
                {
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    LabelStyle = ComponentFactory.Krypton.Toolkit.LabelStyle.NormalControl,
                    Margin = new Padding(8, 0, 4, 0),
                    Values = { Text = "Reverb" }
                },
                Reverb = CreateSlider()
            };

            row.Toggle.Click += (sender, e) => LoopToggleClicked(row);
            row.Send.MouseDown += (sender, e) => LoopSendPressed(row, e);
            row.Send.MouseUp += (sender, e) => LoopSendReleased(e);
            row.Reverb.Scrolled += (sender, e) => LoopReverbMoved(row);
            row.Reverb.Slid += (sender, e) =>
            {
                LoopReverbMoved(row);
                Application?.SaveStemReverbLevels();
            };

            tblChannels.RowCount = Math.Max(tblChannels.RowCount, index + 1);
            while (tblChannels.RowStyles.Count <= index) tblChannels.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            tblChannels.Controls.Add(row.Toggle, 0, index);
            tblChannels.Controls.Add(row.Send, 1, index);
            tblChannels.Controls.Add(row.ReverbLabel, 2, index);
            tblChannels.Controls.Add(row.Reverb, 3, index);
            foreach (var control in new Control[] { row.Toggle, row.Send, row.ReverbLabel, row.Reverb }) control.Visible = false;
            return row;
        }

        /// <summary>Shows a row for each of the current track's loops; returns the status line with theirs added.</summary>
        private string BindLoops(string status)
        {
            var state = Application.GetLoopPlayback();
            var anySending = state.Channels.Any(x => x.Sending);

            for (var i = 0; i < _loopRows.Count; i++)
            {
                var row = _loopRows[i];
                var channel = i < state.Channels.Count ? state.Channels[i] : null;
                row.Slot = channel?.Slot;
                var shown = channel != null;
                SetVisible(row.Toggle, shown);
                SetVisible(row.Send, shown);
                SetVisible(row.ReverbLabel, shown);
                SetVisible(row.Reverb, shown);
                if (!shown) continue;

                SetText(row.Toggle, channel.Name);
                // taking a loop out always works; bringing it in needs the track before its fade-out
                SetIfChanged(row.Toggle, !channel.Sending && (state.CanSwitch || channel.On), channel.On);
                SetText(row.Send, SendText(channel.SendKind));
                SetIfChanged(row.Send, channel.Sending || (state.CanSwitch && !anySending), channel.Sending);

                if (!row.Reverb.Enabled) row.Reverb.Enabled = true;
                var level = (int)Math.Round(channel.ReverbLevel * 100);
                if (row.ReverbShown != level)
                {
                    row.ReverbShown = level;
                    row.Reverb.Value = level;
                }
            }

            ShowLoopRows(state.Channels.Count);

            if (string.IsNullOrEmpty(state.Status)) return status;
            if (state.Channels.Any(x => x.Sending))
                return "Sending " + string.Join(" and ", state.Channels.Where(x => x.Sending).Select(x => x.Name)) + " to the delay.";
            return (status ?? "").TrimEnd() + "  " + state.Status;
        }

        /// <summary>Opens up rows for the loops shown (the panel grows by a row for each).</summary>
        private void ShowLoopRows(int count)
        {
            if (count == _loopRowsShown) return;
            var change = (count - _loopRowsShown) * RowHeight;
            for (var i = 0; i < _loopRows.Count; i++)
                tblChannels.RowStyles[DubChannel.Split.Count + i].Height = i < count ? RowHeight : 0;
            tblChannels.Height += change;
            Height += change;
            _loopRowsShown = count;
        }

        private void LoopToggleClicked(LoopRow row)
        {
            if (_binding || Application == null || row.Slot == null) return;
            var channel = Application.GetLoopPlayback().Channels.FirstOrDefault(x => x.Slot == row.Slot);
            if (channel != null) Application.SetLoopChannelOn(channel.Slot, !channel.On);
            Bind();
        }

        private void LoopSendPressed(LoopRow row, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || Application == null || row.Slot == null || _heldLoop != null) return;
            if (Application.StartLoopSend(row.Slot.Value)) _heldLoop = row.Slot;
            Bind();
        }

        private void LoopSendReleased(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _heldLoop == null) return;
            var slot = _heldLoop.Value;
            _heldLoop = null;
            Application?.EndLoopSend(slot);
            Bind();
        }

        private void LoopReverbMoved(LoopRow row)
        {
            if (_binding || Application == null || row.Slot == null) return;
            var level = row.Reverb.ScrollValue;
            row.ReverbShown = level;
            Application.SetLoopReverbLevel(row.Slot.Value, level / 100f);
        }


        private void BindDelay()
        {
            if (Application == null) return;

            var notes = Application.GetDubDelayNotes();
            _binding = true;
            try
            {
                var button = DelayButtons.FirstOrDefault(x => DelayNotes(x) == notes) ?? rdbDelay2;
                button.Checked = true;
            }
            finally
            {
                _binding = false;
            }
        }

        private static decimal DelayNotes(KryptonRadioButton button)
        {
            return decimal.Parse((string)button.Tag, CultureInfo.InvariantCulture);
        }

        private void rdbDelay_CheckedChanged(object sender, EventArgs e)
        {
            var button = sender as KryptonRadioButton;
            if (_binding || button == null || !button.Checked || Application == null) return;
            Application.SetDubDelayNotes(DelayNotes(button));
        }
    }
}
