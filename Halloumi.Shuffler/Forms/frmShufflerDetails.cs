using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Shuffler.AudioEngine.Channels;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Common.Windows.Forms;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.BassPlayer;
using Halloumi.Shuffler.AudioEngine.Stems;
using AE = Halloumi.Shuffler.AudioEngine;
using Halloumi.Shuffler.AudioLibrary;
using Halloumi.Shuffler;

// ReSharper disable CompareOfFloatsByEqualityOperator

namespace Halloumi.Shuffler.Forms
{
    public partial class FrmShufflerDetails : BaseForm
    {
        private bool _bindingData;

        private bool _saved;

        /// <summary>
        ///     Initializes a new instance of the <see cref="FrmShufflerDetails" /> class.
        /// </summary>
        public FrmShufflerDetails()
        {
            InitializeComponent();

            cmbCustomFadeInLength.TextChanged += cmbCustomFadeInLength_TextChanged;
            cmbCustomFadeOutLength.TextChanged += cmbCustomFadeOutLength_TextChanged;
            txtFadeInPosition.TextChanged += txtFadeInPosition_TextChanged;
            txtFadeOutStartPosition.TextChanged += txtFadeOutStartPosition_TextChanged;
            trackWave.PositionsChanged += trackWave_PositionsChanged;

            cmbSampleLength.SelectedIndexChanged += cmbSampleLength_SelectedIndexChanged;
            txtSampleStartPosition.TextChanged += txtSampleStartPosition_TextChanged;
            cmbSampleLength.TextChanged += cmbSampleLength_TextChanged;
            chkLoopSample.CheckedChanged += chkLoopSample_CheckedChanged;

            cmbTrackRank.Items.AddRange(new object[] { "Excellent", "Very Good", "Good", "Bearable", "Unranked", "Forbidden" });
            cmbTrackRank.SelectedIndexChanged += (s, e) => UpdateData();
        }

        public static DialogResult OpenForm(string filename, BassPlayer bassPlayer, Library library, ShufflerApplication application = null)
        {
            var track = library.GetTrackByFilename(filename);

            if (track == null) return DialogResult.Cancel;

            var form = new FrmShufflerDetails
            {
                Application = application,
                BassPlayer = bassPlayer,
                Filename = filename
            };

            var result = form.ShowDialog();
            if (result == DialogResult.OK) 
            
            {
                library.LoadTrack(filename);
                bassPlayer.ReloadTrack(filename);
            }
            return result;
        }

        public Track Track { get; private set; }

        public ShufflerApplication Application { get; set; }

        public BassPlayer BassPlayer { get; set; }

        public string Filename { get; set; }

        private AutomationAttributes AutomationAttributes { get; set; }

        private TrackSample CurrentSample { get; set; }

        private List<TrackSample> CurrentSamples { get; set; }

        private void btnDeleteTrackFX_Click(object sender, EventArgs e)
        {
            var trackFx = GetSelectedTrackFx();
            if (trackFx == null) return;

            AutomationAttributes.TrackFXTriggers.Remove(trackFx);

            PopulateTrackFxComboBox();
            trackWave.RefreshPositions();
        }

        private void btnUpdateTrackFX_Click(object sender, EventArgs e)
        {
            var trackFx = GetSelectedTrackFx();
            if (trackFx == null) return;

            if (rdbDelay1.Checked) trackFx.DelayNotes = 0.5M;
            if (rdbDelay2.Checked) trackFx.DelayNotes = 0.25M;
            if (rdbDelay3.Checked) trackFx.DelayNotes = 0.125M;
            if (rdbDelay4.Checked) trackFx.DelayNotes = 0.0625M;

            trackFx.Start = Track.SamplesToSeconds(trackWave.ZoomStart);
            trackFx.Length = Track.SamplesToSeconds(trackWave.ZoomLength);

            PopulateTrackFxComboBox();
            trackWave.RefreshPositions();
        }

        private void btnAddTrackFX_Click(object sender, EventArgs e)
        {
            var trackFx = new TrackFXTrigger();

            if (rdbDelay1.Checked) trackFx.DelayNotes = 0.5M;
            if (rdbDelay2.Checked) trackFx.DelayNotes = 0.25M;
            if (rdbDelay3.Checked) trackFx.DelayNotes = 0.125M;
            if (rdbDelay4.Checked) trackFx.DelayNotes = 0.0625M;

            trackFx.Start = Track.SamplesToSeconds(trackWave.ZoomStart);
            trackFx.Length = Track.SamplesToSeconds(trackWave.ZoomLength);

            AutomationAttributes.TrackFXTriggers.Add(trackFx);

            PopulateTrackFxComboBox();
            trackWave.RefreshPositions();
        }

        private void btnClearTrackFX_Click(object sender, EventArgs e)
        {
            var message = "Are you sure you wish to clear all Track FX triggers for " + Track.Description + "?";
            if (!MessageBoxHelper.Confirm(message)) return;

            AutomationAttributes.TrackFXTriggers.Clear();

            PopulateTrackFxComboBox();
            trackWave.RefreshPositions();
        }

        /// <summary>
        ///     Handles the Click event of the btnTrackFXZoom control.
        /// </summary>
        private void btnTrackFXZoom_Click(object sender, EventArgs e)
        {
            var trackFx = GetSelectedTrackFx();
            if (trackFx == null) return;

            var start = Track.SecondsToSamples(trackFx.Start);
            var end = Track.SecondsToSamples(trackFx.Start + trackFx.Length);

            trackWave.Zoom(start, end);
        }

        private void chkUseSkipSection_CheckedChanged(object sender, EventArgs e)
        {
            if (!chkUseSkipSection.Checked)
            {
                cmbSkipLength.Seconds = 0;
                txtSkipStart.Seconds = 0;
            }

            SetControlStates();
            UpdateData();
        }

        private void btnSkipUpdate_Click(object sender, EventArgs e)
        {
            txtSkipStart.Seconds = Track.SamplesToSeconds(trackWave.ZoomStart);
            cmbSkipLength.Seconds = Track.SamplesToSeconds(trackWave.ZoomLength);
            UpdateData();
        }

        private void btnSkipZoom_Click(object sender, EventArgs e)
        {
            trackWave.Zoom(Track.SkipStart, Track.SkipEnd);
        }

        private void cmbSkipLength_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void cmbSkipLength_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void txtSkipStart_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the lstSamples control.
        /// </summary>
        private void lstSamples_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateCurrentSample();
            if (lstSamples.SelectedItems.Count == 0)
            {
                CurrentSample = null;
            }
            else
            {
                var description = lstSamples.SelectedItems[0].Text;
                CurrentSample = CurrentSamples.FirstOrDefault(s => s.Description == description);
            }
            BindSample();
            ZoomToSample();
        }

        private void btnAddSample_Click(object sender, EventArgs e)
        {
            AddSample();
        }

        private void btnRemoveSample_Click(object sender, EventArgs e)
        {
            RemoveSample();
        }

        private void btnRenameSample_Click(object sender, EventArgs e)
        {
            RenameSample();
        }

        private void Initialise()
        {
            trackWave.SetModeAndBassPlayer(Shuffler.Controls.TrackWave.TrackWaveMode.Shuffler, BassPlayer);

            // suggested fade positions are steered by where the fades are on tracks of the same genre
            trackWave.FadeProfile = Application?.GetFadeProfile(Application.GetTrackByFilename(Filename)?.Genre);

            Track = trackWave.LoadTrack(Filename);

            if (!ExtendedAttributesHelper.HasExtendedAttributes(Track.Description))
            {
                if (Track.TagBpm == 0 || Track.TagBpm == 100)
                {
                    var bpm = BpmCalculator.CalculateBpm(Track.Filename);
                    if (bpm > 0)
                    {
                        Track.TagBpm = BpmHelper.NormaliseBpm(Convert.ToDecimal(bpm));
                        TagHelper.ClearCache(Track.Filename);
                    }
                }

                if (Track.TagBpm > 0 && Track.TagBpm != 100)
                {
                    var defaultFadeLength = Track.SecondsToSamples(BpmHelper.GetDefaultLoopLength(Track.TagBpm) / 2);
                    Track.FadeInStart = 0;
                    Track.FadeInEnd = defaultFadeLength;
                    Track.FadeOutEnd = Track.Length;
                    Track.FadeOutStart = Math.Max(0, Track.Length - defaultFadeLength);
                }

                // a track that has never been set up gets beat-aligned fades suggested once its beats have
                // been analysed (unless the fades have been changed by then)
                trackWave.SuggestFadesWhenAnalysed = true;
            }

            AutomationAttributes = AutomationAttributesHelper.GetAutomationAttributes(Track.Description);

            cmbOutput.SelectedIndex = 0;

            CurrentSamples = new List<TrackSample>();
            foreach (var trackSample in AutomationAttributes.TrackSamples)
            {
                CurrentSamples.Add(trackSample.Clone());
            }
            trackWave.SetTrackSamples(CurrentSamples);

            SetControlStates();
            BindData();
            SetBpmValues();
            PopulateTrackFxComboBox();
        }

        private static string GetRankDescription(int rank)
        {
            if (rank == 5) return "Excellent";
            if (rank == 4) return "Very Good";
            if (rank == 3) return "Good";
            if (rank == 2) return "Bearable";
            if (rank == 0) return "Forbidden";
            return "Unranked";
        }

        private static int GetRankFromDescription(string description)
        {
            switch (description)
            {
                case "Excellent": return 5;
                case "Very Good": return 4;
                case "Good": return 3;
                case "Bearable": return 2;
                case "Forbidden": return 0;
                default: return 1;
            }
        }

        /// <summary>
        ///     Loads the settings.
        /// </summary>
        public void LoadSettings()
        {
            try
            {
                var rawLoopOutput = Application.GetRawLoopOutput();
                BassPlayer.RawLoopOutput = rawLoopOutput;
                if (rawLoopOutput == SoundOutput.Speakers) cmbOutput.SelectedIndex = 0;
                if (rawLoopOutput == SoundOutput.Monitor) cmbOutput.SelectedIndex = 1;
                if (rawLoopOutput == SoundOutput.Both) cmbOutput.SelectedIndex = 2;
            }
            catch
            {
                // ignored
            }
        }

        /// <summary>
        ///     Binds the data.
        /// </summary>
        private void BindData()
        {
            _bindingData = true;

            var loopLengths = BpmHelper.GetLoopLengths(Track.StartBpm);
            cmbCustomFadeInLength.PopulateItemsFromSecondsList(loopLengths);

            loopLengths = BpmHelper.GetLoopLengths(Track.EndBpm);
            cmbCustomFadeOutLength.PopulateItemsFromSecondsList(loopLengths);

            lblStartBPM.Text = Track.StartBpm.ToString("0.00");
            lblEndBPM.Text = Track.EndBpm.ToString("0.00");

            Text = "Shuffler Details: " + Track.Description;

            chkUsePreFadeIn.Checked = Track.UsePreFadeIn;

            chkUseSkipSection.Checked = Track.HasSkipSection;
            txtSkipStart.Seconds = Track.SamplesToSeconds(Track.SkipStart);
            cmbSkipLength.Seconds = Track.SkipLengthSeconds;
            cmbSkipLength.PopulateItemsFromSecondsList(loopLengths);

            txtFadeInPosition.Seconds = Track.SamplesToSeconds(Track.FadeInStart);
            txtFadeOutStartPosition.Seconds = Track.SamplesToSeconds(Track.FadeOutStart);
            txtPreFadeInStartPosition.Seconds = Track.SamplesToSeconds(Track.PreFadeInStart);

            if (Track.FadeInEnd != 0)
                cmbCustomFadeInLength.Seconds = Track.SamplesToSeconds(Track.FadeInEnd - Track.FadeInStart);

            if (Track.FadeOutEnd != 0)
                cmbCustomFadeOutLength.Seconds = Track.SamplesToSeconds(Track.FadeOutEnd - Track.FadeOutStart);
 
            cmbPreFadeInStartVolume.Text = (Track.PreFadeInStartVolume*100).ToString(CultureInfo.InvariantCulture);

            cmbFadeInLoopCount.Text = !Track.IsLoopedAtStart ? "0" : Track.StartLoopCount.ToString();

            cmbFadeOutLoopCount.Text = !Track.IsLoopedAtEnd ? "0" : Track.EndLoopCount.ToString();

            chkPowerDown.Checked = Track.PowerDownOnEnd;

            var rankToShow = !ExtendedAttributesHelper.HasExtendedAttributes(Track.Description)
                ? "Good"
                : GetRankDescription(Track.Rank);
            cmbTrackRank.SelectedItem = rankToShow;

            BindSamples();
            BindSample();

            _bindingData = false;
        }

        /// <summary>
        ///     Populates the volume drop down.
        /// </summary>
        /// <param name="comboBox">The combo box.</param>
        private static void PopulateVolumeDropDown(KryptonComboBox comboBox)
        {
            comboBox.Items.Clear();
            comboBox.Items.Add("100");
            comboBox.Items.Add("95");
            comboBox.Items.Add("90");
            comboBox.Items.Add("80");
            comboBox.Items.Add("75");
            comboBox.Items.Add("70");
            comboBox.Items.Add("60");
            comboBox.Items.Add("50");
            comboBox.Items.Add("40");
            comboBox.Items.Add("30");
            comboBox.Items.Add("25");
            comboBox.Items.Add("20");
            comboBox.Items.Add("10");
            comboBox.Items.Add("5");
            comboBox.Items.Add("0");
        }

        /// <summary>
        ///     Sets the control states.
        /// </summary>
        private void SetControlStates()
        {
            txtPreFadeInStartPosition.Enabled = chkUsePreFadeIn.Checked;
            cmbPreFadeInStartVolume.Enabled = chkUsePreFadeIn.Checked;

            txtSkipStart.Enabled = chkUseSkipSection.Checked;
            cmbSkipLength.Enabled = chkUseSkipSection.Checked;
        }

        /// <summary>
        ///     Sets the BPM values.
        /// </summary>
        private void SetBpmValues()
        {
            if (_bindingData) return;

            var fadeInLength = BpmHelper.GetDefaultLoopLength(Track.TagBpm);
            if (cmbCustomFadeInLength.Seconds != 0D)
            {
                fadeInLength = cmbCustomFadeInLength.Seconds;
            }
            var startBpm = BpmHelper.GetBpmFromLoopLength(fadeInLength);
            lblStartBPM.Text = startBpm.ToString("0.00");

            var fadeOutLength = BpmHelper.GetDefaultLoopLength(Track.TagBpm);
            if (cmbCustomFadeOutLength.Seconds != 0D)
            {
                fadeOutLength = cmbCustomFadeOutLength.Seconds;
            }
            var endBpm = BpmHelper.GetBpmFromLoopLength(fadeOutLength);
            lblEndBPM.Text = endBpm.ToString("0.00");

            PopulateVolumeDropDown(cmbPreFadeInStartVolume);
        }

        /// <summary>
        ///     Saves the track.
        /// </summary>
        private void SaveTrack()
        {
            UpdateData();
            UpdateCurrentSample();

            AutomationAttributes.TrackSamples.Clear();
            foreach (var sample in CurrentSamples.Where(sample => sample.Length != 0 || sample.Start != 0))
            {
                AutomationAttributes.TrackSamples.Add(sample);
            }
                       
            ExtendedAttributesHelper.SaveExtendedAttributes(Track);
            AutomationAttributesHelper.SaveAutomationAttributes(Track.Description, AutomationAttributes);
            Application?.CalculateKeyForTrack(Filename);
            BassPlayer.ReloadTrack(Track.Filename);

            var libraryTrack = Application?.GetTrackByFilename(Filename);
            if (libraryTrack != null)
                libraryTrack.Rank = Track.Rank;

            _saved = true;

            Close();
        }

        /// <summary>
        ///     Updates the track from the controls
        /// </summary>
        private void UpdateData()
        {
            if (_bindingData) return;

            Track.FadeInStart = Track.SecondsToSamples(txtFadeInPosition.Seconds);
            Track.FadeInEnd = Track.FadeInStart + Track.SecondsToSamples(cmbCustomFadeInLength.Seconds);

            Track.FadeOutStart = Track.SecondsToSamples(txtFadeOutStartPosition.Seconds);
            Track.FadeOutEnd = Track.FadeOutStart + Track.SecondsToSamples(cmbCustomFadeOutLength.Seconds);

            Track.UsePreFadeIn = chkUsePreFadeIn.Checked;
            if (chkUsePreFadeIn.Checked)
            {
                Track.PreFadeInStart = Track.SecondsToSamples(txtPreFadeInStartPosition.Seconds);
                Track.PreFadeInStartVolume = float.Parse(cmbPreFadeInStartVolume.Text)/100F;
            }
            else
            {
                Track.PreFadeInStart = 0;
                Track.PreFadeInStartVolume = 0F;
            }

            Track.PowerDownOnEnd = chkPowerDown.Checked;

            if (cmbFadeInLoopCount.Text == "") cmbFadeInLoopCount.Text = @"0";
            if (cmbFadeOutLoopCount.Text == "") cmbFadeOutLoopCount.Text = @"0";

            Track.StartLoopCount = int.Parse(cmbFadeInLoopCount.Text);
            Track.EndLoopCount = int.Parse(cmbFadeOutLoopCount.Text);

            Track.SkipStart = Track.SecondsToSamples(txtSkipStart.Seconds);
            if (Track.SkipStart != 0)
                Track.SkipEnd = Track.SkipStart + Track.SecondsToSamples(cmbSkipLength.Seconds);
            else
                Track.SkipEnd = 0;

            if (cmbTrackRank.SelectedItem is string rankDesc)
                Track.Rank = GetRankFromDescription(rankDesc);

            trackWave.RefreshPositions();

            SetBpmValues();
            SetControlStates();
        }

        /// <summary>
        ///     Populates the track FX combo box.
        /// </summary>
        private void PopulateTrackFxComboBox()
        {
            cmbTrackFX.Items.Clear();

            foreach (var trigger in AutomationAttributes.TrackFXTriggers.OrderBy(t => t.Start).ToList())
            {
                cmbTrackFX.Items.Add(TimeFormatHelper.GetFormattedSeconds(trigger.Start));
            }

            if (cmbTrackFX.Items.Count > 0) cmbTrackFX.SelectedIndex = 0;
        }

        /// <summary>
        ///     Gets the selected track FX.
        /// </summary>
        /// <returns>The selected track FX.</returns>
        private TrackFXTrigger GetSelectedTrackFx()
        {
            if (cmbTrackFX.Items.Count == 0 || cmbTrackFX.SelectedIndex < 0) return null;

            var selectedText = cmbTrackFX.SelectedItem.ToString();

            return AutomationAttributes
                .TrackFXTriggers
                .OrderBy(t => t.Start)
                .FirstOrDefault(trackFx => selectedText == TimeFormatHelper.GetFormattedSeconds(trackFx.Start));
        }

        private void BindSamples()
        {
            lstSamples.SuspendLayout();
            lstSamples.Items.Clear();
            foreach (var trackSample in CurrentSamples)
            {
                var item = new ListViewItem(trackSample.Description);
                lstSamples.Items.Add(item);
                item.Selected = (trackSample == CurrentSample);
            }
            lstSamples.ResumeLayout();
            trackWave.RefreshPositions();
        }

        private void BindSample()
        {
            List<double> loopLengths;
            if (CurrentSample == null)
            {
                txtSampleStartPosition.Seconds = 0;
                loopLengths = BpmHelper.GetLoopLengths(Track.Bpm);
                cmbSampleLength.Seconds = 0;
                chkLoopSample.Checked = false;
            }
            else
            {
                txtSampleStartPosition.Seconds = CurrentSample.Start;
                loopLengths = BpmHelper.GetLoopLengths(CurrentSample.CalculateBpm(Track));
                cmbSampleLength.Seconds = CurrentSample.Length;
                chkLoopSample.Checked = CurrentSample.IsLooped;
            }
            cmbSampleLength.PopulateItemsFromSecondsList(loopLengths);
        }

        private void AddSample()
        {
            var sampleName = UserInputHelper.GetUserInput("Sample Name", "", this);
            if (sampleName == "") return;

            var sampleKey = "";
            for (var i = 0; i < 2000; i++)
            {
                sampleKey = "Sample" + (i + 1);
                if (!CurrentSamples.Exists(s => s.Key == sampleKey))
                {
                    break;
                }
            }

            var trackSample = new TrackSample
            {
                Description = sampleName,
                Key = sampleKey
            };
            CurrentSamples.Add(trackSample);
            CurrentSample = trackSample;

            BindSamples();
            BindSample();
        }

        private void RemoveSample()
        {
            if (CurrentSample == null) return;

            var message = "Are you sure you wish to delete sample '" + CurrentSample.Description + "'?";
            if (!MessageBoxHelper.Confirm(message)) return;

            CurrentSamples.Remove(CurrentSample);
            CurrentSample = null;
            BindSamples();
            BindSample();
        }

        private void RenameSample()
        {
            if (CurrentSample == null) return;
            var sampleName = UserInputHelper.GetUserInput("Rename Sample", CurrentSample.Description, this);
            if (sampleName == CurrentSample.Description) return;

            CurrentSample.Description = sampleName;
            BindSamples();
            BindSample();
        }

        private void UpdateCurrentSample()
        {
            if (CurrentSample == null) return;

            CurrentSample.IsLooped = chkLoopSample.Checked;
            if (txtSampleStartPosition.Seconds != 0D) CurrentSample.Start = txtSampleStartPosition.Seconds;
            if (cmbSampleLength.Seconds != 0D) CurrentSample.Length = cmbSampleLength.Seconds;
        }

        /// <summary>
        ///     Handles the Click event of the btnOK control.
        /// </summary>
        private void btnOK_Click(object sender, EventArgs e)
        {
            SaveTrack();
        }

        /// <summary>
        ///     Handles the CheckedChanged event of the chkUsePreFadeIn control.
        /// </summary>
        private void chkUsePreFadeIn_CheckedChanged(object sender, EventArgs e)
        {
            if (chkUsePreFadeIn.Checked)
            {
                if (cmbPreFadeInStartVolume.Text == @"0")
                    cmbPreFadeInStartVolume.Text = @"75";
            }
            else
            {
                cmbPreFadeInStartVolume.Text = @"0";
            }

            SetControlStates();
            UpdateData();
        }

        /// <summary>
        ///     Handles the Click event of the btnCancel control.
        /// </summary>
        private void btnCancel_Click(object sender, EventArgs e)
        {
            Close();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbFadeInLoopCount control.
        /// </summary>
        private void cmbFadeInLoopCount_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbFadeOutLoopCount control.
        /// </summary>
        private void cmbFadeOutLoopCount_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbCustomFadeInLength control.
        /// </summary>
        private void cmbCustomFadeInLength_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbCustomFadeOutLength control.
        /// </summary>
        private void cmbCustomFadeOutLength_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the FormClosed event of the frmTrack control.
        /// </summary>
        private void frmTrack_FormClosed(object sender, FormClosedEventArgs e)
        {
            trackWave.Unload();
            if (!_saved) return;

            BassPlayer.ReloadTrack(Track.Filename);
        }

        /// <summary>
        ///     Handles the TextChanged event of the txtFadeOutStartPosition control.
        /// </summary>
        private void txtFadeOutStartPosition_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the TextChanged event of the txtFadeInPosition control.
        /// </summary>
        private void txtFadeInPosition_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the TextChanged event of the cmbCustomFadeOutLength control.
        /// </summary>
        private void cmbCustomFadeOutLength_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the TextChanged event of the cmbCustomFadeInLength control.
        /// </summary>
        private void cmbCustomFadeInLength_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the TextChanged event of the trackWave control.
        /// </summary>
        private void trackWave_PositionsChanged(object sender, EventArgs e)
        {
            _bindingData = true;

            chkUsePreFadeIn.Checked = Track.UsePreFadeIn;
            txtFadeInPosition.Seconds = Track.SamplesToSeconds(Track.FadeInStart);
            txtFadeOutStartPosition.Seconds = Track.SamplesToSeconds(Track.FadeOutStart);
            txtPreFadeInStartPosition.Seconds = Track.SamplesToSeconds(Track.PreFadeInStart);
            if (Track.FadeInEnd != 0)
                cmbCustomFadeInLength.Seconds = Track.SamplesToSeconds(Track.FadeInEnd - Track.FadeInStart);
            if (Track.FadeOutEnd != 0)
                cmbCustomFadeOutLength.Seconds = Track.SamplesToSeconds(Track.FadeOutEnd - Track.FadeOutStart);

            chkUseSkipSection.Checked = Track.HasSkipSection;
            txtSkipStart.Seconds = Track.SamplesToSeconds(Track.SkipStart);
            if (Track.SkipEnd != 0) cmbSkipLength.Seconds = Track.SamplesToSeconds(Track.SkipEnd - Track.SkipStart);

            // the BPMs follow the fade lengths, which may have just been dragged on the waveform
            lblStartBPM.Text = Track.StartBpm.ToString("0.00");
            lblEndBPM.Text = Track.EndBpm.ToString("0.00");
            RefreshBpmDropdowns();

            _bindingData = false;
        }

        /// <summary>
        ///     Handles the Click event of the btnFadeInUpdate control.
        /// </summary>
        private void btnFadeInUpdate_Click(object sender, EventArgs e)
        {
            txtFadeInPosition.Seconds = Track.SamplesToSeconds(trackWave.ZoomStart);
            cmbCustomFadeInLength.Seconds = Track.SamplesToSeconds(trackWave.ZoomLength);
            UpdateData();
        }

        /// <summary>
        ///     Handles the Click event of the btnFadeOutUpdate control.
        /// </summary>
        private void btnFadeOutUpdate_Click(object sender, EventArgs e)
        {
            txtFadeOutStartPosition.Seconds = Track.SamplesToSeconds(trackWave.ZoomStart);
            cmbCustomFadeOutLength.Seconds = Track.SamplesToSeconds(trackWave.ZoomLength);
            UpdateData();
        }

        private void btnSampleUpdate_Click(object sender, EventArgs e)
        {
            txtSampleStartPosition.Seconds = Track.SamplesToSeconds(trackWave.ZoomStart);
            cmbSampleLength.Seconds = Track.SamplesToSeconds(trackWave.ZoomLength);
            UpdateCurrentSample();
        }

        private void btnZoomSample_Click(object sender, EventArgs e)
        {
            ZoomToSample();
        }

        private void ZoomToSample()
        {
            if (CurrentSample == null) return;
            trackWave.Zoom(CurrentSample.Start, CurrentSample.Length);
        }

        private void cmbSampleLength_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void txtSampleStartPosition_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void cmbSampleLength_TextChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void chkLoopSample_CheckedChanged(object sender, EventArgs e)
        {
            UpdateData();
        }

        /// <summary>
        ///     Handles the Load event of the frmShufflerDetails control.
        /// </summary>
        private void frmShufflerDetails_Load(object sender, EventArgs e)
        {
            Initialise();
            BindStems();

            // start with the focus on the waveform, so that its keyboard shortcuts work straight away
            ActiveControl = trackWave;
        }

        // ---------- stems (docs/stems.md) ----------

        private static string _stemsImportFolder = "";

        /// <summary>Shows whether the track has stems in the stems library.</summary>
        private void BindStems()
        {
            if (Application == null)
            {
                btnImportStems.Visible = false;
                lblStems.Visible = false;
                return;
            }

            var status = Application.GetStemStatus(Filename);
            lblStems.Text = status.Message;
            btnImportStems.Enabled = Application.GetStemFile(Filename, StemType.Vocals) != null;
        }

        private async void btnImportStems_Click(object sender, EventArgs e)
        {
            var stemFiles = ChooseStemFiles();
            if (stemFiles == null) return;

            btnImportStems.Enabled = false;
            UseWaitCursor = true;
            try
            {
                lblStems.Text = "Lining the stems up with the track...";
                var analysis = await Application.AnalyseStemsAsync(Filename, stemFiles);

                if (!ConfirmStemImport(analysis)) return;

                lblStems.Text = "Importing the stems...";
                await Application.ImportStemsAsync(Filename, stemFiles, analysis.OffsetFrames);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Import Stems", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed)
                {
                    UseWaitCursor = false;
                    BindStems();
                }
            }
        }

        /// <summary>
        ///     Asks for one file per stem type. Each file is matched to its type by name, as UVR names them
        ///     ("..._(Vocals).wav", "..._(Instrumental).wav"). Null if cancelled or a type is missing.
        /// </summary>
        private Dictionary<StemType, string> ChooseStemFiles()
        {
            var types = string.Join(" and ", Enum.GetNames(typeof(StemType)).Select(x => x.ToLowerInvariant()));
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose the " + types + " stems for " + Track.Description,
                Filter = "Stems (*.wav;*.flac)|*.wav;*.flac|All files (*.*)|*.*",
                Multiselect = true,
                InitialDirectory = System.IO.Directory.Exists(_stemsImportFolder) ? _stemsImportFolder : ""
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                _stemsImportFolder = System.IO.Path.GetDirectoryName(dialog.FileName);

                var stemFiles = new Dictionary<StemType, string>();
                foreach (var type in Enum.GetValues(typeof(StemType)).Cast<StemType>())
                {
                    var matches = dialog.FileNames
                        .Where(x => System.IO.Path.GetFileNameWithoutExtension(x)
                            .IndexOf(type.ToString(), StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList();
                    if (matches.Count == 1) stemFiles[type] = matches[0];
                }

                if (stemFiles.Count == Enum.GetValues(typeof(StemType)).Length
                    && stemFiles.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == stemFiles.Count)
                    return stemFiles;

                MessageBox.Show(this,
                    "Choose one file for each stem, with the stem's name in the file name: " + types + ".",
                    "Import Stems", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
        }

        /// <summary>Shows how the stems line up and asks whether to import them.</summary>
        private bool ConfirmStemImport(StemImportAnalysis analysis)
        {
            var offset = analysis.OffsetFrames;
            var lineUp = offset == 0
                ? "The stems line up with the track exactly"
                : string.Format("The stems are {0} samples ({1:0.0} ms) {2} than the track", Math.Abs(offset),
                    Math.Abs(analysis.OffsetMilliseconds), offset > 0 ? "later" : "earlier");

            var places = string.Join(Environment.NewLine, analysis.Places.Select(x => string.Format(
                "  at {0}: offset {1} samples, cancels by {2:0} dB", TimeSpan.FromSeconds(x.Seconds).ToString(@"m\:ss"),
                x.OffsetFrames, x.MatchDb)));

            var targets = string.Join(Environment.NewLine,
                Enum.GetValues(typeof(StemType)).Cast<StemType>().Select(x => "  " + Application.GetStemFile(Filename, x)));

            string message;
            MessageBoxIcon icon;
            if (!analysis.Consistent)
            {
                MessageBox.Show(this,
                    "The stems don't line up with the track by the same amount all the way through, so they can't be " +
                    "imported. They may be from a different version of the track." + Environment.NewLine +
                    Environment.NewLine + places, "Import Stems", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (analysis.IsGoodMatch)
            {
                message = lineUp + (offset == 0 ? "" : ", and will be lined up") + "." + Environment.NewLine +
                          Environment.NewLine + places + Environment.NewLine + Environment.NewLine +
                          "Import them as:" + Environment.NewLine + targets;
                icon = MessageBoxIcon.Question;
            }
            else
            {
                message = "The stems don't cancel against the track well (" + analysis.MatchDb.ToString("0") +
                          " dB, a good match is over " + StemImporter.GoodMatchDb + " dB). They may be from a " +
                          "different version of the track." + Environment.NewLine + Environment.NewLine + places +
                          Environment.NewLine + Environment.NewLine + "Import them anyway, as:" + Environment.NewLine + targets;
                icon = MessageBoxIcon.Warning;
            }

            if (Application.GetStemStatus(Filename).Found.Count > 0)
                message += Environment.NewLine + Environment.NewLine + "This replaces the track's existing stems.";

            return MessageBox.Show(this, message, "Import Stems", MessageBoxButtons.YesNo, icon,
                       analysis.IsGoodMatch ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2)
                   == DialogResult.Yes;
        }

        /// <summary>
        ///     Passes keys to the waveform's shortcuts (Space, S, E, [, ], etc.) unless something is being typed.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!IsTyping() && trackWave.HandleKey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        ///     True if the focus is on a control that needs the keyboard for itself (text, drop-downs, lists, ticks).
        /// </summary>
        private bool IsTyping()
        {
            Control control = this;
            while (control is ContainerControl container && container.ActiveControl != null)
                control = container.ActiveControl;

            if (control is TextBoxBase || control is ComboBox || control is ListView || control is UpDownBase) return true;

            var typeName = control.GetType().Name;
            return typeName.Contains("TextBox") || typeName.Contains("ComboBox") || typeName.Contains("ListView")
                   || typeName.Contains("CheckBox") || typeName.Contains("RadioButton");
        }

        /// <summary>
        ///     Handles the Click event of the btnZoomFadeIn control.
        /// </summary>
        private void btnZoomFadeIn_Click(object sender, EventArgs e)
        {
            trackWave.Zoom(Track.FadeInStart, Track.FadeInEnd);
        }

        /// <summary>
        ///     Handles the Click event of the btnZoomPreFade control.
        /// </summary>
        private void btnZoomPreFade_Click(object sender, EventArgs e)
        {
            trackWave.Zoom(Track.PreFadeInStart, Track.FadeInStart);
        }

        /// <summary>
        ///     Handles the Click event of the btnZoomFadeOut control.
        /// </summary>
        private void btnZoomFadeOut_Click(object sender, EventArgs e)
        {
            trackWave.Zoom(Track.FadeOutStart, Track.FadeOutEnd);
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbOutput control.
        /// </summary>
        private void cmbOutput_SelectedIndexChanged(object sender, EventArgs e)
        {
            var outputType = cmbOutput.ParseEnum<SoundOutput>();
            BassPlayer.RawLoopOutput = outputType;
        }

        /// <summary>
        ///     Handles the Click event of the btnPreFadeInUpdate control.
        /// </summary>
        private void btnPreFadeInUpdate_Click(object sender, EventArgs e)
        {
            if (trackWave.ZoomStart >= Track.FadeInStart) return;
            txtPreFadeInStartPosition.Seconds = Track.SamplesToSeconds(trackWave.ZoomStart);
            UpdateData();
        }

        /// <summary>
        ///     Handles the CheckedChanged event of the chkShowTrackFX control.
        /// </summary>
        private void chkShowTrackFX_CheckedChanged(object sender, EventArgs e)
        {
            trackWave.ShowTrackFx = chkShowTrackFX.Checked;
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbTrackFX control.
        /// </summary>
        private void cmbTrackFX_SelectedIndexChanged(object sender, EventArgs e)
        {
            var trackFx = GetSelectedTrackFx();
            if (trackFx == null) rdbDelay2.Checked = true;
            else if (trackFx.DelayNotes == 0.5M) rdbDelay1.Checked = true;
            else if (trackFx.DelayNotes == 0.25M) rdbDelay2.Checked = true;
            else if (trackFx.DelayNotes == 0.125M) rdbDelay3.Checked = true;
            else if (trackFx.DelayNotes == 0.0625M) rdbDelay4.Checked = true;
            else rdbDelay2.Checked = true;
        }

        private void btnCopyLeft_Click(object sender, EventArgs e)
        {
            cmbCustomFadeOutLength.Seconds = cmbCustomFadeInLength.Seconds;
            RefreshBpmDropdowns();
            UpdateData();
        }

        private void btnCopyRight_Click(object sender, EventArgs e)
        {
            cmbCustomFadeInLength.Seconds = cmbCustomFadeOutLength.Seconds;
            RefreshBpmDropdowns();
            UpdateData();
        }

        private void cmbCustomFadeInLength_Leave(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void cmbCustomFadeOutLength_Leave(object sender, EventArgs e)
        {
            UpdateData();
        }

        private void btnCalcStartBPM_Click(object sender, EventArgs e)
        {
            var length = DetectFadeLength(Track.FadeInStart);
            if (length == 0) return;

            cmbCustomFadeInLength.Seconds = length;

            RefreshBpmDropdowns();
            UpdateData();
        }

        /// <summary>
        ///     Detects the tempo of the audio around the start of a fade section, and returns the length of
        ///     16 beats at that tempo (0 if no tempo could be detected).
        /// </summary>
        private double DetectFadeLength(long fadeStart)
        {
            double detected;
            Cursor = Cursors.WaitCursor;
            try
            {
                detected = trackWave.DetectBpmAround(Track.SamplesToSeconds(fadeStart));
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            if (detected <= 0)
            {
                MessageBox.Show(this, "Could not detect a tempo in the audio around this section.", "Calculate",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            return BpmHelper.GetDefaultLoopLength(BpmHelper.NormaliseBpm((decimal) detected));
        }

        private void RefreshBpmDropdowns()
        {
            if (cmbCustomFadeInLength.Seconds != 0) 
            {
                var bpm = BpmHelper.GetBpmFromLoopLength(cmbCustomFadeInLength.Seconds);
                bpm = BpmHelper.NormaliseBpm(bpm);
                var loopLengths = BpmHelper.GetLoopLengths(bpm);
                cmbCustomFadeInLength.PopulateItemsFromSecondsList(loopLengths);
            }
            if (cmbCustomFadeOutLength.Seconds != 0)
            {
                var bpm = BpmHelper.GetBpmFromLoopLength(cmbCustomFadeOutLength.Seconds);
                bpm = BpmHelper.NormaliseBpm(bpm);
                var loopLengths = BpmHelper.GetLoopLengths(bpm);
                cmbCustomFadeOutLength.PopulateItemsFromSecondsList(loopLengths);
            }
        }

        private void btnCalcEndBPM_Click(object sender, EventArgs e)
        {
            var length = DetectFadeLength(Track.FadeOutStart);
            if (length == 0) return;

            cmbCustomFadeOutLength.Seconds = length;
            RefreshBpmDropdowns();

            UpdateData();
        }
    }
}