using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Halloumi.Common.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Plugins;

namespace Halloumi.Shuffler.Forms
{
    public partial class FrmSettings : BaseForm
    {
        private const string WindowsOutput = "Windows (default device)";

        public FrmSettings()
        {
            InitializeComponent();
        }

        private void frmSettings_Load(object sender, EventArgs e)
        {
            var settings = Settings.Default;
            txtLibraryFolder.Text = settings.LibraryFolder;
            txtShufflerFolder.Text = settings.ShufflerFolder;
            txtWinampPluginFolder.Text = settings.WaPluginsFolder;
            if (!PluginHelper.WinampSupported)
            {
                // WinAmp DSP plug-ins are 32-bit only (docs/64-bit.md)
                txtWinampPluginFolder.IsRequired = false;
                txtWinampPluginFolder.Enabled = false;
                label3.Text = "Winamp Plugins Folder (32-bit only):";
            }
            txtVSTPluginFolder.Text = settings.VstPluginsFolder;
            txtAnalogXScratchFolder.Text = settings.AnalogXScratchFolder;
            txtKeyFinderFolder.Text = settings.KeyFinderFolder;
            txtLoopFolder.Text = settings.LoopLibraryFolder;
            txtStemsFolder.Text = settings.StemsFolder;
            var buffer = settings.OutputBufferMilliseconds.ToString();
            if (!cmbOutputBuffer.Items.Contains(buffer)) cmbOutputBuffer.Items.Add(buffer);
            cmbOutputBuffer.SelectedItem = buffer;

            LoadOutputs(settings);
        }

        // ---------- output (Windows or ASIO) ----------

        /// <summary>
        ///     Lists Windows and the installed ASIO drivers. A saved driver that isn't installed now (the interface
        ///     is unplugged) is still listed, so saving doesn't quietly switch back to Windows.
        /// </summary>
        private void LoadOutputs(Settings settings)
        {
            cmbOutput.Items.Clear();
            cmbOutput.Items.Add(WindowsOutput);
            foreach (var driver in AsioOutput.GetDriverNames())
                cmbOutput.Items.Add(driver);

            var saved = settings.AsioDriver ?? "";
            if (saved != "" && !cmbOutput.Items.Contains(saved))
                cmbOutput.Items.Add(saved);

            cmbOutput.SelectedItem = saved == "" ? WindowsOutput : saved;
        }

        private string SelectedAsioDriver
        {
            get
            {
                var selected = cmbOutput.SelectedItem as string;
                return selected == null || selected == WindowsOutput ? "" : selected;
            }
        }

        private void cmbOutput_SelectedIndexChanged(object sender, EventArgs e)
        {
            LoadAsioDriverDetails();
        }

        /// <summary>
        ///     Fills the output pair and buffer size lists from the chosen driver, keeping the saved choices where the
        ///     driver still offers them.
        /// </summary>
        private void LoadAsioDriverDetails()
        {
            var driver = SelectedAsioDriver;
            var isAsio = driver != "";

            cmbOutputBuffer.Enabled = !isAsio;
            cmbAsioOutputs.Enabled = isAsio;
            cmbAsioBuffer.Enabled = isAsio;
            btnAsioPanel.Enabled = isAsio;

            var settings = Settings.Default;
            var firstChannel = cmbAsioOutputs.SelectedItem is AsioOutputPair pair ? pair.FirstChannel : settings.AsioFirstChannel;
            var bufferSamples = cmbAsioBuffer.SelectedItem is BufferChoice choice ? choice.Samples : settings.AsioBufferSamples;

            cmbAsioOutputs.Items.Clear();
            cmbAsioBuffer.Items.Clear();
            if (!isAsio) return;

            Cursor = Cursors.WaitCursor;
            var details = AsioOutput.GetDriverDetails(driver);
            Cursor = Cursors.Default;

            if (details == null || details.OutputPairs.Count == 0)
            {
                cmbAsioOutputs.Items.Add(new AsioOutputPair
                {
                    FirstChannel = firstChannel,
                    Name = "Driver not available now (unplugged, or in use)"
                });
                cmbAsioOutputs.SelectedIndex = 0;
                cmbAsioBuffer.Items.Add(new BufferChoice(bufferSamples, 0, false));
                cmbAsioBuffer.SelectedIndex = 0;
                return;
            }

            foreach (var outputPair in details.OutputPairs)
                cmbAsioOutputs.Items.Add(outputPair);
            cmbAsioOutputs.SelectedItem = details.OutputPairs.FirstOrDefault(x => x.FirstChannel == firstChannel)
                                          ?? details.OutputPairs[0];

            var onlyOneSize = details.BufferSizes.Count <= 1;
            foreach (var size in details.BufferSizes)
                cmbAsioBuffer.Items.Add(new BufferChoice(size, details.SampleRate, onlyOneSize));

            var nearest = details.BufferSizes
                .OrderBy(x => Math.Abs(x - bufferSamples))
                .ThenByDescending(x => x)
                .First();
            cmbAsioBuffer.SelectedIndex = details.BufferSizes.IndexOf(nearest);
        }

        private void btnAsioPanel_Click(object sender, EventArgs e)
        {
            var driver = SelectedAsioDriver;
            if (driver == "") return;

            if (!AsioOutput.ShowControlPanel(driver))
            {
                MessageBox.Show(this, "The driver's control panel didn't open. The interface may be unplugged, or "
                                      + "the driver has no panel.", "Settings", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            // a panel that waits until it is closed may have changed the buffer sizes on offer
            LoadAsioDriverDetails();
        }

        /// <summary>
        ///     An ASIO buffer size, shown with how long it lasts.
        /// </summary>
        private class BufferChoice
        {
            private readonly string _text;

            public BufferChoice(int samples, double sampleRate, bool setInDriverPanel)
            {
                Samples = samples;
                _text = samples + " samples";
                if (sampleRate > 0)
                    _text += " (" + (samples * 1000D / sampleRate).ToString("0.0", CultureInfo.InvariantCulture) + " ms)";
                if (setInDriverPanel)
                    _text += " - change it in the ASIO Panel";
            }

            public int Samples { get; }

            public override string ToString() => _text;
        }

        // ---------- saving ----------

        private void btnOK_Click(object sender, EventArgs e)
        {
            var settings = Settings.Default;
            settings.LibraryFolder = txtLibraryFolder.Text;
            settings.ShufflerFolder = txtShufflerFolder.Text;
            settings.VstPluginsFolder = txtVSTPluginFolder.Text;
            settings.WaPluginsFolder = txtWinampPluginFolder.Text;
            settings.AnalogXScratchFolder = txtAnalogXScratchFolder.Text;
            settings.KeyFinderFolder = txtKeyFinderFolder.Text;
            settings.LoopLibraryFolder = txtLoopFolder.Text;
            settings.StemsFolder = txtStemsFolder.Text;

            var restartNeeded = false;

            int buffer;
            if (int.TryParse(cmbOutputBuffer.SelectedItem as string, out buffer) && buffer != settings.OutputBufferMilliseconds)
            {
                settings.OutputBufferMilliseconds = buffer;
                restartNeeded = true;
            }

            var driver = SelectedAsioDriver;
            var firstChannel = cmbAsioOutputs.SelectedItem is AsioOutputPair pair ? pair.FirstChannel : settings.AsioFirstChannel;
            var bufferSamples = cmbAsioBuffer.SelectedItem is BufferChoice choice ? choice.Samples : settings.AsioBufferSamples;
            if (driver != (settings.AsioDriver ?? "")
                || (driver != "" && (firstChannel != settings.AsioFirstChannel || bufferSamples != settings.AsioBufferSamples)))
            {
                settings.AsioDriver = driver;
                if (driver != "")
                {
                    settings.AsioFirstChannel = firstChannel;
                    settings.AsioBufferSamples = bufferSamples;
                }

                restartNeeded = true;
            }

            if (restartNeeded)
                MessageBox.Show(this, "The output changes when Shuffler restarts. If the audio clicks or crackles, " +
                                      "choose a bigger buffer (Help > Audio Diagnostics shows whether the output keeps up).",
                    "Settings", MessageBoxButtons.OK, MessageBoxIcon.Information);

            settings.Save();
            DialogResult = DialogResult.OK;
            Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            Close();
        }
    }
}
