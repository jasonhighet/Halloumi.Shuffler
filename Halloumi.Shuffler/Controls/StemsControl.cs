using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    ///     The Stems panel on the Mixer view (docs/stems.md): switches the current track between Full and
    ///     Instrumental, throws its vocals to the vocal send, and sets the vocal delay length. Mouse only.
    ///     <list type="bullet">
    ///         <item><b>Full / Instrumental</b>: a 200 ms switch.</item>
    ///         <item><b>Vocal FX</b>, while held: the track plays Full and its vocals go to the vocal send's effect.
    ///             Let go: the send closes (the echoes ring out) and the track goes to Instrumental.</item>
    ///         <item><b>Vocal Delay</b>: the vocal send delay's length, for the delays Shuffler can sync to the BPM.</item>
    ///     </list>
    ///     It polls <see cref="ShufflerApplication.GetStemPlayback" /> four times a second, because whether the
    ///     buttons work depends on where the track is (not in a fade).
    /// </summary>
    public partial class StemsControl : UserControl
    {
        private readonly Timer _timer = new Timer { Interval = 250 };
        private bool _binding;
        private bool _throwHeld;

        public StemsControl()
        {
            InitializeComponent();
            _timer.Tick += (sender, e) => Bind();
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ShufflerApplication Application { get; set; }

        private KryptonRadioButton[] DelayButtons => new[]
            { rdbDelay1, rdbDelay2, rdbDelay5, rdbDelay3, rdbDelay6, rdbDelay4, rdbDelayNone };

        public void Initialize()
        {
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

        private void Bind()
        {
            if (Application == null || IsDisposed) return;

            var state = Application.GetStemPlayback();
            _binding = true;
            try
            {
                SetIfChanged(btnFull, state.HasStems && !state.IsThrowing, state.Mode == StemMode.Full && !state.IsThrowing);
                SetIfChanged(btnInstrumental, state.HasStems && !state.IsThrowing && (state.CanSwitch || state.Mode == StemMode.Instrumental),
                    state.Mode == StemMode.Instrumental);
                SetIfChanged(btnVocalFx, state.HasStems && (state.CanSwitch || state.IsThrowing), state.IsThrowing);

                string status;
                if (!state.HasStems)
                    status = string.IsNullOrEmpty(state.Status) ? "No stems." : state.Status;
                else if (state.IsThrowing)
                    status = "Sending the vocals to the vocal effect.";
                else if (!state.CanSwitch && state.Mode == StemMode.Full)
                    status = state.Status + " Not during the fade-out.";
                else
                    status = state.Status;

                if (lblStatus.Text != status) lblStatus.Text = status;
            }
            finally
            {
                _binding = false;
            }
        }

        private static void SetIfChanged(KryptonCheckButton button, bool enabled, bool on)
        {
            if (button.Enabled != enabled) button.Enabled = enabled;
            if (button.Checked != on) button.Checked = on;
        }

        private void BindDelay()
        {
            if (Application == null) return;

            var notes = Application.GetVocalSendDelayNotes();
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

        private void btnFull_Click(object sender, EventArgs e)
        {
            if (_binding) return;
            Application?.SetStemMode(StemMode.Full);
            Bind();
        }

        private void btnInstrumental_Click(object sender, EventArgs e)
        {
            if (_binding) return;
            Application?.SetStemMode(StemMode.Instrumental);
            Bind();
        }

        private void btnVocalFx_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || Application == null) return;
            _throwHeld = Application.StartVocalThrow();
            Bind();
        }

        private void btnVocalFx_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_throwHeld) return;
            _throwHeld = false;
            Application?.EndVocalThrow();
            Bind();
        }

        private void rdbDelay_CheckedChanged(object sender, EventArgs e)
        {
            var button = sender as KryptonRadioButton;
            if (_binding || button == null || !button.Checked || Application == null) return;
            Application.SetVocalSendDelayNotes(DelayNotes(button));
        }
    }
}
