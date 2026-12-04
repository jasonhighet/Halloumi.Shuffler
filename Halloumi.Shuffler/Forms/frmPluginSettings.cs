using Halloumi.Shuffler.AudioEngine.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Halloumi.Common.Helpers;
using Halloumi.Common.Windows.Forms;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.BassPlayer;
using Halloumi.Shuffler.AudioEngine.Plugins;
using AE = Halloumi.Shuffler.AudioEngine;

namespace Halloumi.Shuffler.Forms
{
    // ReSharper disable once InconsistentNaming
    public partial class frmPluginSettings : BaseForm
    {
        private bool _binding;

        private ComponentFactory.Krypton.Toolkit.KryptonNumericUpDown _dubReverbGain;

        /// <summary>The On box at the end of each VST row, and the slot it switches on and off.</summary>
        private readonly Dictionary<Halloumi.Common.Windows.Controls.CheckBox, VstPluginSlot> _onSwitches =
            new Dictionary<Halloumi.Common.Windows.Controls.CheckBox, VstPluginSlot>();

        /// <summary>Each VST list, and where to find the plug-in its slot has loaded now.</summary>
        private readonly Dictionary<ComponentFactory.Krypton.Toolkit.KryptonComboBox, Func<string>> _vstLists =
            new Dictionary<ComponentFactory.Krypton.Toolkit.KryptonComboBox, Func<string>>();

        /// <summary>Every VST plug-in in the VST folder, found once per BindData.</summary>
        private List<VstPluginModel> _vstPlugins = new List<VstPluginModel>();

        public frmPluginSettings(BassPlayer bassPlayer)
        {
            InitializeComponent();
            BassPlayer = bassPlayer;
            AddDubReverbGain();
            SetUpVstLists();
            AddOnSwitches();
            BindData();
        }

        /// <summary>
        ///     The Main Mixer DSP Effect row: WinAmp DSP plug-ins in the 32-bit build. WinAmp plug-ins are 32-bit
        ///     only, so in the 64-bit build the same row lists VST plug-ins, for the main DSP slot, which runs last
        ///     on the main mixer, where the WinAmp DSP was (docs/64-bit.md).
        /// </summary>
        private static bool DspRowIsVst => !PluginHelper.WinampSupported;

        /// <summary>
        ///     The dub reverb's boost (dB), on its own row under the reverb's plug-in: a reverb at 100% wet is far
        ///     quieter than the dry track. Heard straight away; saved with OK, and in Export.
        /// </summary>
        private void AddDubReverbGain()
        {
            _dubReverbGain = new ComponentFactory.Krypton.Toolkit.KryptonNumericUpDown
            {
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left,
                Margin = cmbDubReverbVSTPlugins.Margin,
                Minimum = 0,
                Maximum = 24,
                Width = 80
            };
            _dubReverbGain.ValueChanged += (sender, e) =>
            {
                if (!_binding) BassPlayer.DubReverbGain = (float)_dubReverbGain.Value;
            };
            var label = new Halloumi.Common.Windows.Controls.Label
            {
                Dock = lblDubReverb.Dock,
                Font = lblDubReverb.Font,
                ForeColor = lblDubReverb.ForeColor,
                Margin = lblDubReverb.Margin,
                Padding = lblDubReverb.Padding,
                Size = lblDubReverb.Size,
                Style = lblDubReverb.Style,
                Text = "Dub Reverb Gain (dB):"
            };

            var rowHeight = tblMain.Height / tblMain.RowCount;
            tblMain.RowCount++;
            tblMain.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 10F));
            tblMain.Controls.Add(label, 0, tblMain.RowCount - 1);
            tblMain.Controls.Add(_dubReverbGain, 1, tblMain.RowCount - 1);
            ClientSize = new System.Drawing.Size(ClientSize.Width, ClientSize.Height + rowHeight);
        }

        private BassPlayer BassPlayer { get; }

        public string MainVstPluginLocation
        {
            get
            {
                return BassPlayer.MainVstPlugin == null
                    ? ""
                    : BassPlayer.MainVstPlugin.Location;
            }
        }

        public string MainVstPluginLocation2
        {
            get
            {
                return BassPlayer.MainVstPlugin2 == null
                    ? ""
                    : BassPlayer.MainVstPlugin2.Location;
            }
        }

        public string CurrentSamplerVstPluginLocation
        {
            get
            {
                return BassPlayer.SamplerVstPlugin == null
                    ? ""
                    : BassPlayer.SamplerVstPlugin.Location;
            }
        }

        public string CurrentSamplerVstPluginLocation2
        {
            get
            {
                return BassPlayer.SamplerVstPlugin2 == null
                    ? ""
                    : BassPlayer.SamplerVstPlugin2.Location;
            }
        }

        public string CurrentTrackVstPluginLocation
        {
            get
            {
                return BassPlayer.TrackVstPlugin == null
                    ? ""
                    : BassPlayer.TrackVstPlugin.Location;
            }
        }

        public string CurrentTrackFxvstPluginLocation
        {
            get
            {
                return BassPlayer.TrackSendFxVstPlugin == null
                    ? ""
                    : BassPlayer.TrackSendFxVstPlugin.Location;
            }
        }

        public string CurrentTrackFxvstPluginLocation2
        {
            get
            {
                return BassPlayer.TrackSendFxVstPlugin2 == null
                    ? ""
                    : BassPlayer.TrackSendFxVstPlugin2.Location;
            }
        }

        public string CurrentDubDelayVstPluginLocation =>
            BassPlayer.DubDelayVstPlugin == null ? "" : BassPlayer.DubDelayVstPlugin.Location;

        public string CurrentDubReverbVstPluginLocation =>
            BassPlayer.DubReverbVstPlugin == null ? "" : BassPlayer.DubReverbVstPlugin.Location;

        public string MainDspVstPluginLocation =>
            BassPlayer.MainDspVstPlugin == null ? "" : BassPlayer.MainDspVstPlugin.Location;

        public string CurrentWaPluginLocation
        {
            get { return BassPlayer.WaPlugin == null ? "" : BassPlayer.WaPlugin.Location; }
        }

        private void cmbVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbVSTPlugins.SelectedIndex == -1) return;
            LoadMainMixerVstPlugin(cmbVSTPlugins.SelectedValue.ToString());
        }

        private void cmbWAPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbWAPlugins.SelectedIndex == -1) return;
            if (DspRowIsVst)
                LoadMainDspVstPlugin(cmbWAPlugins.SelectedValue.ToString());
            else
                LoadWaPlugin(cmbWAPlugins.SelectedValue.ToString());
        }

        private void cmbSampleVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbSamplerVSTPlugins.SelectedIndex == -1) return;
            LoadSamplerVstPlugin(cmbSamplerVSTPlugins.SelectedValue.ToString());
        }

        private void cmbTrackVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbTrackVSTPlugins.SelectedIndex == -1) return;
            LoadTrackVstPlugin(cmbTrackVSTPlugins.SelectedValue.ToString());
        }

        private void cmbSamplerVSTPlugins2_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbSamplerVSTPlugins2.SelectedIndex == -1) return;
            LoadSamplerVstPlugin2(cmbSamplerVSTPlugins2.SelectedValue.ToString());
        }

        // the dub delay keeps the vocal send's control names (it was the vocal send before the dub channels)
        private void cmbVocalSendVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbVocalSendVSTPlugins.SelectedIndex == -1) return;
            LoadDubDelayVstPlugin(cmbVocalSendVSTPlugins.SelectedValue.ToString());
        }

        private void btnVocalSendVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.DubDelayVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.DubDelayVstPlugin);
        }

        private void cmbDubReverbVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbDubReverbVSTPlugins.SelectedIndex == -1) return;
            LoadDubReverbVstPlugin(cmbDubReverbVSTPlugins.SelectedValue.ToString());
        }

        private void btnDubReverbVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.DubReverbVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.DubReverbVstPlugin);
        }

        public void LoadDubDelayVstPlugin(string location)
        {
            try
            {
                if (location == CurrentDubDelayVstPluginLocation) return;
                BassPlayer.ClearDubDelayVstPlugin();
                if (location != "") BassPlayer.LoadDubDelayVstPlugin(location);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadDubReverbVstPlugin(string location)
        {
            try
            {
                if (location == CurrentDubReverbVstPluginLocation) return;
                BassPlayer.ClearDubReverbVstPlugin();
                if (location != "") BassPlayer.LoadDubReverbVstPlugin(location);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        /// <summary>
        ///     Fills one VST list with the plug-ins that match the Find box. The plug-in already loaded in that
        ///     slot stays in its list even when it doesn't match, so filtering never changes what is loaded.
        /// </summary>
        private void BindVstPlugins(ComponentFactory.Krypton.Toolkit.KryptonComboBox comboBox, string current)
        {
            var plugins = new List<VstPluginModel>
            {
                new VstPluginModel
                {
                    Location = "",
                    Name = "(None)"
                }
            };
            plugins.AddRange(_vstPlugins);

            comboBox.DataSource = null;
            comboBox.Items.Clear();
            comboBox.DisplayMember = "Name";
            comboBox.ValueMember = "Location";
            comboBox.DataSource = plugins;

            comboBox.SelectedIndex = 0;
            for (var i = 0; i < comboBox.Items.Count; i++)
            {
                var plugin = comboBox.Items[i] as VstPluginModel;
                if (plugin != null && plugin.Location != current) continue;
                comboBox.SelectedIndex = i;
                break;
            }
            ClearHighlight(comboBox);
        }

        /// <summary>
        ///     Windows highlights all the text of a list that can be typed in when its choice is set: leave the
        ///     text plain, with nothing selected.
        /// </summary>
        private static void ClearHighlight(ComponentFactory.Krypton.Toolkit.KryptonComboBox comboBox)
        {
            if (comboBox.DropDownStyle != System.Windows.Forms.ComboBoxStyle.DropDown) return;
            comboBox.SelectionStart = comboBox.Text.Length;
            comboBox.SelectionLength = 0;
        }

        private void cmbTrackFXVSTPlugins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbTrackFXVSTPlugins.SelectedIndex == -1) return;
            LoadTrackFxVstPlugin(cmbTrackFXVSTPlugins.SelectedValue.ToString());
        }

        private void btnWAPluginConfig_Click(object sender, EventArgs e)
        {
            if (DspRowIsVst)
            {
                if (BassPlayer.MainDspVstPlugin != null) PluginHelper.ShowVstPluginConfig(BassPlayer.MainDspVstPlugin);
                return;
            }

            if (BassPlayer.WaPlugin == null) return;
            PluginHelper.ShowWaPluginConfig(BassPlayer.WaPlugin);
        }

        private void btnVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.MainVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.MainVstPlugin);
        }

        public void LoadWaPlugin(string location)
        {
            try
            {
                if (location == CurrentWaPluginLocation) return;
                BassPlayer.UnloadAllWaPlugins();
                if (location != "") BassPlayer.LoadWaPlugin(location);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadMainDspVstPlugin(string location)
        {
            try
            {
                if (location == MainDspVstPluginLocation) return;
                BassPlayer.ClearMainDspVstPlugin();
                if (location != "") BassPlayer.LoadMainDspVstPlugin(location);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadMainMixerVstPlugin(string location)
        {
            try
            {
                if (location == MainVstPluginLocation) return;
                BassPlayer.ClearMainVstPlugin(0);
                if (location != "") BassPlayer.LoadMainVstPlugin(location, 0);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadMainMixerVstPlugin2(string location)
        {
            try
            {
                if (location == MainVstPluginLocation2) return;
                BassPlayer.ClearMainVstPlugin(1);
                if (location != "") BassPlayer.LoadMainVstPlugin(location, 1);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadSamplerVstPlugin(string location)
        {
            try
            {
                if (location == CurrentSamplerVstPluginLocation) return;
                BassPlayer.ClearSamplerVstPlugin(0);
                if (location != "") BassPlayer.LoadSamplerVstPlugin(location, 0);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadSamplerVstPlugin2(string location)
        {
            try
            {
                if (location == CurrentSamplerVstPluginLocation2) return;
                BassPlayer.ClearSamplerVstPlugin(1);
                if (location != "") BassPlayer.LoadSamplerVstPlugin(location, 1);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadTrackVstPlugin(string location)
        {
            try
            {
                if (location == CurrentTrackVstPluginLocation) return;
                BassPlayer.ClearTracksVstPlugin(0);
                if (location != "") BassPlayer.LoadTracksVstPlugin(location, 0);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadTrackFxVstPlugin(string location)
        {
            try
            {
                if (location == CurrentTrackFxvstPluginLocation) return;
                BassPlayer.ClearTrackSendFxvstPlugin(0);
                if (location != "") BassPlayer.LoadTrackSendFxvstPlugin(location, 0);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        public void LoadTrackFxVstPlugin2(string location)
        {
            try
            {
                if (location == CurrentTrackFxvstPluginLocation2) return;
                BassPlayer.ClearTrackSendFxvstPlugin(1);
                if (location != "") BassPlayer.LoadTrackSendFxvstPlugin(location, 1);
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        private void BindData()
        {
            _binding = true;

            _vstPlugins = PluginHelper.FindVstPlugins()
                .Select(plugin => new VstPluginModel
                {
                    Location = plugin.Location,
                    Name = plugin.Name
                })
                .OrderBy(plugin => plugin.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!DspRowIsVst) BindWaPlugins();
            BindAllVstPlugins();
            foreach (var onSwitch in _onSwitches)
                onSwitch.Key.Checked = BassPlayer.IsVstPluginEnabled(onSwitch.Value);
            _dubReverbGain.Value = Math.Max(0, Math.Min(24, (decimal)Math.Round(BassPlayer.DubReverbGain)));

            _binding = false;
        }

        private void BindAllVstPlugins()
        {
            BindVstPlugins(cmbVSTPlugins, MainVstPluginLocation);
            BindVstPlugins(cmbMainMixerPlugins2, MainVstPluginLocation2);
            if (DspRowIsVst) BindVstPlugins(cmbWAPlugins, MainDspVstPluginLocation);
            BindVstPlugins(cmbSamplerVSTPlugins, CurrentSamplerVstPluginLocation);
            BindVstPlugins(cmbSamplerVSTPlugins2, CurrentSamplerVstPluginLocation2);
            BindVstPlugins(cmbTrackVSTPlugins, CurrentTrackVstPluginLocation);
            BindVstPlugins(cmbTrackFXVSTPlugins, CurrentTrackFxvstPluginLocation);
            BindVstPlugins(cmbTrackFXVSTPlugins2, CurrentTrackFxvstPluginLocation2);
            BindVstPlugins(cmbVocalSendVSTPlugins, CurrentDubDelayVstPluginLocation);
            BindVstPlugins(cmbDubReverbVSTPlugins, CurrentDubReverbVstPluginLocation);
        }

        /// <summary>
        ///     An On box at the end of each VST row: untick it to switch the effect off without choosing (None).
        ///     The plug-in stays chosen and loaded, with its settings, but is bypassed; tick it to hear it again.
        ///     Saved with OK, and in Export.
        /// </summary>
        private void AddOnSwitches()
        {
            var rows = new List<KeyValuePair<int, VstPluginSlot>>
            {
                new KeyValuePair<int, VstPluginSlot>(1, new VstPluginSlot(PluginChannel.Main, 0)),
                new KeyValuePair<int, VstPluginSlot>(2, new VstPluginSlot(PluginChannel.Main, 1)),
                new KeyValuePair<int, VstPluginSlot>(3, new VstPluginSlot(PluginChannel.Tracks, 0)),
                new KeyValuePair<int, VstPluginSlot>(4, new VstPluginSlot(PluginChannel.TrackSendFx, 0)),
                new KeyValuePair<int, VstPluginSlot>(5, new VstPluginSlot(PluginChannel.TrackSendFx, 1)),
                new KeyValuePair<int, VstPluginSlot>(6, new VstPluginSlot(PluginChannel.Sampler, 0)),
                new KeyValuePair<int, VstPluginSlot>(7, new VstPluginSlot(PluginChannel.Sampler, 1)),
                new KeyValuePair<int, VstPluginSlot>(8, new VstPluginSlot(PluginChannel.DubDelay, 0)),
                new KeyValuePair<int, VstPluginSlot>(9, new VstPluginSlot(PluginChannel.DubReverb, 0))
            };
            // the WinAmp DSP (32-bit) has no bypass, so its row has no On box
            if (DspRowIsVst) rows.Insert(0, new KeyValuePair<int, VstPluginSlot>(0, VstPluginSlot.MainDsp));

            const int columnWidth = 70;
            tblMain.ColumnCount++;
            tblMain.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, columnWidth));
            ClientSize = new System.Drawing.Size(ClientSize.Width + columnWidth, ClientSize.Height);

            foreach (var row in rows)
            {
                var onSwitch = new Halloumi.Common.Windows.Controls.CheckBox
                {
                    AutoSize = false,
                    Dock = System.Windows.Forms.DockStyle.Fill,
                    Margin = new System.Windows.Forms.Padding(8, 8, 0, 0)
                };
                onSwitch.Values.Text = "On";
                var slot = row.Value;
                onSwitch.CheckedChanged += (sender, e) =>
                {
                    if (!_binding) BassPlayer.SetVstPluginEnabled(slot, onSwitch.Checked);
                };
                _onSwitches.Add(onSwitch, slot);
                tblMain.Controls.Add(onSwitch, tblMain.ColumnCount - 1, row.Key);
            }
        }

        /// <summary>
        ///     Every VST list can be typed in to search it: the list drops down showing only the plug-ins whose name,
        ///     or path under the VST folder (so a vendor's folder name finds all its plug-ins), has every word typed.
        ///     Click one, or press Enter for the first, to load it. Leaving the list, or Escape, puts back the
        ///     plug-in that is loaded. Clicking the arrow still shows the whole list, as before.
        /// </summary>
        private void SetUpVstLists()
        {
            if (DspRowIsVst) _vstLists.Add(cmbWAPlugins, () => MainDspVstPluginLocation);
            _vstLists.Add(cmbVSTPlugins, () => MainVstPluginLocation);
            _vstLists.Add(cmbMainMixerPlugins2, () => MainVstPluginLocation2);
            _vstLists.Add(cmbTrackVSTPlugins, () => CurrentTrackVstPluginLocation);
            _vstLists.Add(cmbTrackFXVSTPlugins, () => CurrentTrackFxvstPluginLocation);
            _vstLists.Add(cmbTrackFXVSTPlugins2, () => CurrentTrackFxvstPluginLocation2);
            _vstLists.Add(cmbSamplerVSTPlugins, () => CurrentSamplerVstPluginLocation);
            _vstLists.Add(cmbSamplerVSTPlugins2, () => CurrentSamplerVstPluginLocation2);
            _vstLists.Add(cmbVocalSendVSTPlugins, () => CurrentDubDelayVstPluginLocation);
            _vstLists.Add(cmbDubReverbVSTPlugins, () => CurrentDubReverbVstPluginLocation);

            // the lists' windows are made when the form is shown, which highlights their text again
            Shown += (sender, e) =>
            {
                foreach (var list in _vstLists.Keys) ClearHighlight(list);
                ActiveControl = btnOK;
            };

            foreach (var comboBox in _vstLists.Keys)
            {
                var list = comboBox;
                list.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDown;
                list.MaxDropDownItems = 20;
                list.TextUpdate += (sender, e) => SearchVstList(list);
                list.Leave += (sender, e) => ResetVstList(list);
                list.KeyDown += (sender, e) =>
                {
                    if (e.KeyCode == System.Windows.Forms.Keys.Escape)
                    {
                        list.DroppedDown = false;
                        ResetVstList(list);
                        e.Handled = true;
                    }
                    else if (e.KeyCode == System.Windows.Forms.Keys.Enter && list.SelectedIndex == -1 && list.Items.Count > 0)
                    {
                        list.DroppedDown = false;
                        list.SelectedIndex = 0;
                        e.Handled = true;
                    }
                };
            }
        }

        /// <summary>Narrows one list to the plug-ins matching what has been typed in it.</summary>
        private void SearchVstList(ComponentFactory.Krypton.Toolkit.KryptonComboBox comboBox)
        {
            var text = comboBox.Text;
            var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0)
            {
                ResetVstList(comboBox);
                return;
            }

            var matches = _vstPlugins.Where(plugin => MatchesWords(plugin, words)).ToList();

            _binding = true;
            comboBox.DataSource = null;
            comboBox.Items.Clear();
            comboBox.DisplayMember = "Name";
            comboBox.ValueMember = "Location";
            comboBox.DataSource = matches;
            comboBox.SelectedIndex = -1;
            if (matches.Count > 0 && !comboBox.DroppedDown)
            {
                comboBox.DroppedDown = true;
                System.Windows.Forms.Cursor.Current = System.Windows.Forms.Cursors.Default;
            }
            // dropping down or re-binding replaces the typed text: put it back, with the caret at the end
            comboBox.Text = text;
            comboBox.SelectionStart = text.Length;
            comboBox.SelectionLength = 0;
            _binding = false;
        }

        /// <summary>The whole list again, showing the plug-in that is loaded.</summary>
        private void ResetVstList(ComponentFactory.Krypton.Toolkit.KryptonComboBox comboBox)
        {
            _binding = true;
            BindVstPlugins(comboBox, _vstLists[comboBox]());
            _binding = false;
        }

        /// <summary>
        ///     True when every word is in the plug-in's name or its path under the VST folder.
        /// </summary>
        private static bool MatchesWords(VstPluginModel plugin, string[] words)
        {
            var searchable = plugin.Name + " " + plugin.Location;
            var folder = PluginHelper.VstPluginsFolder;
            if (!string.IsNullOrEmpty(folder) && plugin.Location.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                searchable = plugin.Name + " " + plugin.Location.Substring(folder.Length);

            return words.All(word => searchable.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public void BindWaPlugins()
        {
            var plugins = new List<WaPluginModel>
            {
                new WaPluginModel
                {
                    Location = "",
                    Name = "(None)"
                }
            };
            plugins.AddRange(PluginHelper.FindWaPlugins()
                .Select(plugin => new WaPluginModel
                {
                    Location = plugin.Location,
                    Name = plugin.Name
                }));

            cmbWAPlugins.DataSource = null;
            cmbWAPlugins.Items.Clear();
            cmbWAPlugins.DisplayMember = "Name";
            cmbWAPlugins.ValueMember = "Location";
            cmbWAPlugins.DataSource = plugins;

            cmbWAPlugins.SelectedIndex = 0;
            for (var i = 0; i < cmbWAPlugins.Items.Count; i++)
            {
                var plugin = cmbWAPlugins.Items[i] as WaPluginModel;
                if (plugin != null && plugin.Location != CurrentWaPluginLocation) continue;
                cmbWAPlugins.SelectedIndex = i;
                break;
            }
        }

        private void btnSamplerVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.SamplerVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.SamplerVstPlugin);
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            var settings = Settings.Default;

            var winampPlugin = "";
            if (BassPlayer.WaPlugin != null) winampPlugin = BassPlayer.WaPlugin.Location;
            settings.WaPlugin = winampPlugin;

            var mainVstPlugin = "";
            if (BassPlayer.MainVstPlugin != null) mainVstPlugin = BassPlayer.MainVstPlugin.Location;
            settings.MainMixerVstPlugin = mainVstPlugin;

            var mainVstPluginParameters = "";
            if (BassPlayer.MainVstPlugin != null)
                mainVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.MainVstPlugin);
            settings.MainMixerVstPluginParameters = mainVstPluginParameters;

            var mainVstPlugin2 = "";
            if (BassPlayer.MainVstPlugin2 != null) mainVstPlugin2 = BassPlayer.MainVstPlugin2.Location;
            settings.MainMixerVstPlugin2 = mainVstPlugin2;

            var mainVstPluginParameters2 = "";
            if (BassPlayer.MainVstPlugin2 != null)
                mainVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.MainVstPlugin2);
            settings.MainMixerVstPlugin2Parameters = mainVstPluginParameters2;

            settings.MainMixerDspVstPlugin = MainDspVstPluginLocation;
            settings.MainMixerDspVstPluginParameters = BassPlayer.MainDspVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.MainDspVstPlugin);

            var samplerVstPlugin = "";
            if (BassPlayer.SamplerVstPlugin != null) samplerVstPlugin = BassPlayer.SamplerVstPlugin.Location;
            settings.SamplerVstPlugin = samplerVstPlugin;

            var samplerVstPluginParameters = "";
            if (BassPlayer.SamplerVstPlugin != null)
                samplerVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.SamplerVstPlugin);
            settings.SamplerVstPluginParameters = samplerVstPluginParameters;

            var samplerVstPlugin2 = "";
            if (BassPlayer.SamplerVstPlugin2 != null) samplerVstPlugin2 = BassPlayer.SamplerVstPlugin2.Location;
            settings.SamplerVstPlugin2 = samplerVstPlugin2;

            var samplerVstPluginParameters2 = "";
            if (BassPlayer.SamplerVstPlugin2 != null)
                samplerVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.SamplerVstPlugin2);
            settings.SamplerVstPlugin2Parameters = samplerVstPluginParameters2;

            var trackVstPlugin = "";
            if (BassPlayer.TrackVstPlugin != null) trackVstPlugin = BassPlayer.TrackVstPlugin.Location;
            settings.TrackVstPlugin = trackVstPlugin;

            var trackVstPluginParameters = "";
            if (BassPlayer.TrackVstPlugin != null)
                trackVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.TrackVstPlugin);
            settings.TrackVstPluginParameters = trackVstPluginParameters;

            var trackFxVstPlugin = "";
            if (BassPlayer.TrackSendFxVstPlugin != null) trackFxVstPlugin = BassPlayer.TrackSendFxVstPlugin.Location;
            settings.TrackFxvstPlugin = trackFxVstPlugin;

            var trackFxVstPluginParameters = "";
            if (BassPlayer.TrackSendFxVstPlugin != null)
                trackFxVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin);
            settings.TrackFxvstPluginParameters = trackFxVstPluginParameters;

            var trackFxVstPlugin2 = "";
            if (BassPlayer.TrackSendFxVstPlugin2 != null) trackFxVstPlugin2 = BassPlayer.TrackSendFxVstPlugin2.Location;
            settings.TrackFxvstPlugin2 = trackFxVstPlugin2;

            var trackFxVstPluginParameters2 = "";
            if (BassPlayer.TrackSendFxVstPlugin2 != null)
                trackFxVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin2);
            settings.TrackFxvstPlugin2Parameters = trackFxVstPluginParameters2;

            settings.VocalSendVstPlugin = CurrentDubDelayVstPluginLocation;
            settings.VocalSendVstPluginParameters = BassPlayer.DubDelayVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.DubDelayVstPlugin);
            settings.DubReverbVstPlugin = CurrentDubReverbVstPluginLocation;
            settings.DubReverbVstPluginParameters = BassPlayer.DubReverbVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.DubReverbVstPlugin);
            settings.DubReverbGain = (int)_dubReverbGain.Value;
            settings.DisabledVstPluginSlots = BassPlayer.DisabledVstPluginSlots;

            settings.Save();
            Close();
        }

        private void btnTrackVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.TrackVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.TrackVstPlugin);
        }

        private void btnTrackFXVSTPluginConfig_Click(object sender, EventArgs e)
        {
            if (BassPlayer.TrackSendFxVstPlugin == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.TrackSendFxVstPlugin);
        }

        private void btnSamplerVSTPlugin2Config_Click(object sender, EventArgs e)
        {
            if (BassPlayer.SamplerVstPlugin2 == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.SamplerVstPlugin2);
        }

        private void cmbTrackFXVSTPlugins2_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbTrackFXVSTPlugins2.SelectedIndex == -1) return;
            LoadTrackFxVstPlugin2(cmbTrackFXVSTPlugins2.SelectedValue.ToString());
        }

        private void btnTrackFXVSTPluginConfig2_Click(object sender, EventArgs e)
        {
            if (BassPlayer.TrackSendFxVstPlugin2 == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.TrackSendFxVstPlugin2);
        }

        private void btnMainMixerPluginConfig2_Click(object sender, EventArgs e)
        {
            if (BassPlayer.MainVstPlugin2 == null) return;
            PluginHelper.ShowVstPluginConfig(BassPlayer.MainVstPlugin2);
        }

        private void cmbMainMixerPlugins2_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_binding) return;
            if (cmbMainMixerPlugins2.SelectedIndex == -1) return;
            LoadMainMixerVstPlugin2(cmbMainMixerPlugins2.SelectedValue.ToString());
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            var settings = new PluginSettings();

            var winampPlugin = "";
            if (BassPlayer.WaPlugin != null) winampPlugin = BassPlayer.WaPlugin.Location;
            settings.WaPlugin = winampPlugin;

            var mainVstPlugin = "";
            if (BassPlayer.MainVstPlugin != null) mainVstPlugin = BassPlayer.MainVstPlugin.Location;
            settings.MainMixerVstPlugin = mainVstPlugin;

            var mainVstPluginParameters = "";
            if (BassPlayer.MainVstPlugin != null)
                mainVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.MainVstPlugin);
            settings.MainMixerVstPluginParameters = mainVstPluginParameters;

            var mainVstPlugin2 = "";
            if (BassPlayer.MainVstPlugin2 != null) mainVstPlugin2 = BassPlayer.MainVstPlugin2.Location;
            settings.MainMixerVstPlugin2 = mainVstPlugin2;

            var mainVstPluginParameters2 = "";
            if (BassPlayer.MainVstPlugin2 != null)
                mainVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.MainVstPlugin2);
            settings.MainMixerVstPlugin2Parameters = mainVstPluginParameters2;

            settings.MainMixerDspVstPlugin = MainDspVstPluginLocation;
            settings.MainMixerDspVstPluginParameters = BassPlayer.MainDspVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.MainDspVstPlugin);

            var samplerVstPlugin = "";
            if (BassPlayer.SamplerVstPlugin != null) samplerVstPlugin = BassPlayer.SamplerVstPlugin.Location;
            settings.SamplerVstPlugin = samplerVstPlugin;

            var samplerVstPluginParameters = "";
            if (BassPlayer.SamplerVstPlugin != null)
                samplerVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.SamplerVstPlugin);
            settings.SamplerVstPluginParameters = samplerVstPluginParameters;

            var samplerVstPlugin2 = "";
            if (BassPlayer.SamplerVstPlugin2 != null) samplerVstPlugin2 = BassPlayer.SamplerVstPlugin2.Location;
            settings.SamplerVstPlugin2 = samplerVstPlugin2;

            var samplerVstPluginParameters2 = "";
            if (BassPlayer.SamplerVstPlugin2 != null)
                samplerVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.SamplerVstPlugin2);
            settings.SamplerVstPlugin2Parameters = samplerVstPluginParameters2;

            var trackVstPlugin = "";
            if (BassPlayer.TrackVstPlugin != null) trackVstPlugin = BassPlayer.TrackVstPlugin.Location;
            settings.TrackVstPlugin = trackVstPlugin;

            var trackVstPluginParameters = "";
            if (BassPlayer.TrackVstPlugin != null)
                trackVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.TrackVstPlugin);
            settings.TrackVstPluginParameters = trackVstPluginParameters;

            var trackFxVstPlugin = "";
            if (BassPlayer.TrackSendFxVstPlugin != null) trackFxVstPlugin = BassPlayer.TrackSendFxVstPlugin.Location;
            settings.TrackFxVstPlugin = trackFxVstPlugin;

            var trackFxVstPluginParameters = "";
            if (BassPlayer.TrackSendFxVstPlugin != null)
                trackFxVstPluginParameters = PluginHelper.GetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin);
            settings.TrackFxvstPluginParameters = trackFxVstPluginParameters;

            var trackFxVstPlugin2 = "";
            if (BassPlayer.TrackSendFxVstPlugin2 != null) trackFxVstPlugin2 = BassPlayer.TrackSendFxVstPlugin2.Location;
            settings.TrackFxVstPlugin2 = trackFxVstPlugin2;

            var trackFxVstPluginParameters2 = "";
            if (BassPlayer.TrackSendFxVstPlugin2 != null)
                trackFxVstPluginParameters2 = PluginHelper.GetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin2);
            settings.TrackFxvstPlugin2Parameters = trackFxVstPluginParameters2;

            settings.VocalSendVstPlugin = CurrentDubDelayVstPluginLocation;
            settings.VocalSendVstPluginParameters = BassPlayer.DubDelayVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.DubDelayVstPlugin);
            settings.DubReverbVstPlugin = CurrentDubReverbVstPluginLocation;
            settings.DubReverbVstPluginParameters = BassPlayer.DubReverbVstPlugin == null
                ? ""
                : PluginHelper.GetVstPluginParameters(BassPlayer.DubReverbVstPlugin);
            settings.DubReverbGain = (int)_dubReverbGain.Value;
            settings.DisabledVstPluginSlots = BassPlayer.DisabledVstPluginSlots;

            var filename = FileDialogHelper.SaveAs("Plugin Settings (*.PluginSettings.xml)|*.PluginSettings.xml", "");
            if (filename != "")
                SafeFile.ToXmlFile<PluginSettings>(settings, filename);
        }

        private void btnImport_Click(object sender, EventArgs e)
        {
            var filename = FileDialogHelper.OpenSingle("Plugin Settings (*.PluginSettings.xml)|*.PluginSettings.xml");
            if (!File.Exists(filename))
                return;

            var settings = SerializationHelper<PluginSettings>.FromXmlFile(filename);

            var waPlugin = PluginHelper.FindWaPluginByLocation(settings.WaPlugin);
            if (waPlugin != null)
                LoadWaPlugin(waPlugin.Location);

            var mainMixerVstPlugin = PluginHelper.FindVstPluginByLocation(settings.MainMixerVstPlugin);
            if (mainMixerVstPlugin != null)
            {
                LoadMainMixerVstPlugin(mainMixerVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.MainVstPlugin, settings.MainMixerVstPluginParameters);
            }

            var mainMixerVstPlugin2 = PluginHelper.FindVstPluginByLocation(settings.MainMixerVstPlugin2);
            if (mainMixerVstPlugin2 != null)
            {
                LoadMainMixerVstPlugin2(mainMixerVstPlugin2.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.MainVstPlugin2, settings.MainMixerVstPlugin2Parameters);
            }

            var mainMixerDspVstPlugin = DspRowIsVst ? PluginHelper.FindVstPluginByLocation(settings.MainMixerDspVstPlugin) : null;
            if (mainMixerDspVstPlugin != null)
            {
                LoadMainDspVstPlugin(mainMixerDspVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.MainDspVstPlugin, settings.MainMixerDspVstPluginParameters ?? "");
            }

            var samplerVstPlugin = PluginHelper.FindVstPluginByLocation(settings.SamplerVstPlugin);
            if (samplerVstPlugin != null)
            {
                LoadSamplerVstPlugin(samplerVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.SamplerVstPlugin, settings.SamplerVstPluginParameters);
            }

            var samplerVstPlugin2 = PluginHelper.FindVstPluginByLocation(settings.SamplerVstPlugin2);
            if (samplerVstPlugin2 != null)
            {
                LoadSamplerVstPlugin2(samplerVstPlugin2.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.SamplerVstPlugin2, settings.SamplerVstPlugin2Parameters);
            }

            var trackVstPlugin = PluginHelper.FindVstPluginByLocation(settings.TrackVstPlugin);
            if (trackVstPlugin != null)
            {
                LoadTrackVstPlugin(trackVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.TrackVstPlugin, settings.TrackVstPluginParameters);
            }

            var trackFxVstPlugin = PluginHelper.FindVstPluginByLocation(settings.TrackFxVstPlugin);
            if (trackFxVstPlugin != null)
            {
                LoadTrackFxVstPlugin(trackFxVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin, settings.TrackFxvstPluginParameters);
            }

            var trackFxVstPlugin2 = PluginHelper.FindVstPluginByLocation(settings.TrackFxVstPlugin2);
            if (trackFxVstPlugin2 != null)
            {
                LoadTrackFxVstPlugin2(trackFxVstPlugin2.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.TrackSendFxVstPlugin2, settings.TrackFxvstPlugin2Parameters);
            }

            var dubDelayVstPlugin = PluginHelper.FindVstPluginByLocation(settings.VocalSendVstPlugin);
            if (dubDelayVstPlugin != null)
            {
                LoadDubDelayVstPlugin(dubDelayVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.DubDelayVstPlugin, settings.VocalSendVstPluginParameters);
            }

            var dubReverbVstPlugin = PluginHelper.FindVstPluginByLocation(settings.DubReverbVstPlugin);
            if (dubReverbVstPlugin != null)
            {
                LoadDubReverbVstPlugin(dubReverbVstPlugin.Location);
                PluginHelper.SetVstPluginParameters(BassPlayer.DubReverbVstPlugin, settings.DubReverbVstPluginParameters);
            }
            if (settings.DubReverbGain.HasValue) BassPlayer.DubReverbGain = settings.DubReverbGain.Value;
            if (settings.DisabledVstPluginSlots != null) BassPlayer.DisabledVstPluginSlots = settings.DisabledVstPluginSlots;

            BindData();
        }

        private class VstPluginModel
        {
            public string Location { get; set; }

            // ReSharper disable once UnusedAutoPropertyAccessor.Local
            public string Name { get; set; }
        }

        public class WaPluginModel
        {
            public string Location { get; set; }

            public string Name { get; set; }
        }
    }
}