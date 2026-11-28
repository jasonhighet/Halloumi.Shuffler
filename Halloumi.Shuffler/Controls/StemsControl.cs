using System;
using System.ComponentModel;
using System.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    ///     The Stems panel on the Mixer view (docs/stems.md, step 4): switches the current track between Full and
    ///     Instrumental. Mouse only. It polls <see cref="ShufflerApplication.GetStemPlayback" /> four times a second,
    ///     because whether the mode can be changed depends on where the track is (not in a fade).
    /// </summary>
    public partial class StemsControl : UserControl
    {
        private readonly Timer _timer = new Timer { Interval = 250 };
        private bool _binding;

        public StemsControl()
        {
            InitializeComponent();
            _timer.Tick += (sender, e) => Bind();
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ShufflerApplication Application { get; set; }

        public void Initialize()
        {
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
                SetIfChanged(btnFull, state.HasStems, state.Mode == StemMode.Full);
                SetIfChanged(btnInstrumental, state.HasStems && (state.CanSwitch || state.Mode == StemMode.Instrumental),
                    state.Mode == StemMode.Instrumental);

                string status;
                if (!state.HasStems)
                    status = string.IsNullOrEmpty(state.Status) ? "No stems." : state.Status;
                else if (!state.CanSwitch && state.Mode == StemMode.Full)
                    status = state.Status + " Not during fades.";
                else
                    status = state.Status;

                if (lblStatus.Text != status) lblStatus.Text = status;
            }
            finally
            {
                _binding = false;
            }
        }

        private static void SetIfChanged(ComponentFactory.Krypton.Toolkit.KryptonCheckButton button, bool enabled, bool on)
        {
            if (button.Enabled != enabled) button.Enabled = enabled;
            if (button.Checked != on) button.Checked = on;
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
    }
}
