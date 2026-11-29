using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ComponentFactory.Krypton.Toolkit;
using Halloumi.Common.Windows.Controllers;
using Halloumi.Common.Windows.Forms;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Plugins;
using Halloumi.Shuffler.Controls;
using AE = Halloumi.Shuffler.AudioEngine;
using Track = Halloumi.Shuffler.AudioLibrary.Models.Track;

namespace Halloumi.Shuffler.Forms
{
    /// <summary>
    /// </summary>
    public partial class FrmMain : BaseMinimizeToTrayForm
    {
        [DllImport("user32.dll")]
        private static extern bool SendMessage(IntPtr hWnd, int msg, bool wParam, int lParam);
        private const int WM_SETREDRAW = 0x000B;

        private enum SelectedView { Library = 0, Playlist = 1, Mixer = 2 }

        private readonly ShufflerApplication _application;
        private frmPluginSettings _pluginSettingsForm;
        private FrmGeneratePlaylist _autoGenerateSettings;
        private frmImportShufflerTracks _frmImportShufflerTracks;

        private FrmSampleLibrary _frmLoopLibrary;
        private FrmSampleLibrary _frmSampleLibrary;

        private FrmGeneratePlaylist _generatePlaylist;
        private FrmMonitorSettings _monitorSettings;

        /// <summary>
        // Required by VS designer — runtime always uses the parameterized overload
        public FrmMain() => InitializeComponent();

        ///     Initializes a new instance of the frmMain class.
        /// </summary>
        public FrmMain(ShufflerApplication application)
        {
            InitializeComponent();
            StepTimer.Startup.Mark("main window controls created");

            _application = application;
            _application.BaseForm = this;

            mnuPlugins.Click += mnuPlugins_Click;

            // Library > Measure Replay Gain, after Export Shuffler Tracks (docs/replay-gain.md)
            var mnuMeasureReplayGain = new ToolStripMenuItem("Measure &Replay Gain (Shuffler Tracks)...");
            mnuMeasureReplayGain.Click += (s, e) => FrmMeasureReplayGain.Open(this, _application);
            mnuLibrary.DropDownItems.Insert(mnuLibrary.DropDownItems.IndexOf(mnuExportShufflerTracks) + 1, mnuMeasureReplayGain);
            mnuAbout.Click += mnuAbout_Click;
            mnuSettings.Click += mnuSettings_Click;
            mnuExit.Click += mnuExit_Click;
            mnuExportPlaylistTracks.Click += mnuExportPlaylistTracks_Click;
            mnuConservativeFadeOut.Click += mnuConservativeFadeOut_Click;
            mnuShuffleAfterShuffling.Click += mnuShuffleAfterShuffling_Click;
            mnuMono.Click += (s, e) => _application.Mono = mnuMono.Checked;
            AddSkipToFadeOutBeatsMenu();
            AddUnrankedBpmVarianceMenu();
            AddAudioDiagnosticsMenu();

            mnuWinampDSPConfig.Click += mnuWinampDSPConfig_Click;
            mnuVSTPluginConfig.Click += mnuVSTPluginConfig_Click;
            mnuSamplerVSTPluginConfig.Click += mnuSamplerVSTPluginConfig_Click;
            mnuTrackVSTPluginConfig.Click += mnuTrackVSTPluginConfig_Click;
            mnuSamplerVSTPluginConfig2.Click += mnuSamplerVSTPluginConfig2_Click;
            mnuTrackFXVSTPluginConfig.Click += mnuTrackFXVSTPluginConfig_Click;
            mnuTrackFXVSTPluginConfig2.Click += mnuTrackFXVSTPluginConfig2_Click;

            mnuViewLibrary.Click += mnuViewLibrary_Click;
            mnuViewMixer.Click += mnuViewMixer_Click;
            mnuViewPlaylist.Click += mnuViewPlaylist_Click;

            notificationContextMenu.Opening += notificationContextMenu_Opening;
            mnuPlayPause.Click += mnuPlayPause_Click;
            mnuPause.Click += mnuPause_Click;
            mnuNext.Click += mnuNext_Click;
            mnuPrevious.Click += mnuPrevious_Click;
            mnuSkipToEnd.Click += mnuSkipToEnd_Click;
            NotifyIcon.ContextMenuStrip = notificationContextMenu;

            var settings = Settings.Default;
            
            formStateController.FormStateSettings = settings.FormStateSettings;

            playlistControl.ToolStripLabel = lblPlaylistStatus;

            playlistControl.Initialize(trackLibraryControl, application);
            StepTimer.Startup.Mark("playlist control");
            playlistControl.ShufflerDetailsUpdatedEvent += playlistControl_ShufflerDetailsUpdatedEvent;
            playlistControl.MixRankAssigned += (s, e) => { if (mnuSkipAfterMix.Checked) _application.BassPlayer.SkipToFadeOut(); };
            playlistControl.GenerateClicked += (s, e) => OpenGeneratePlaylistForm();
            playlistControl.GenerateNowClicked += (s, e) => shufflerController.AutoGenerateNow();
            playlistControl.LeastMixedRouletteClicked += (s, e) =>
            {
                var track = _application.GetRandomLeastMixedShufflerTrack(trackLibraryControl.CollectionFilter, trackLibraryControl.ExcludeCollectionFilter);
                if (track == null) return;
                playlistControl.QueueWorkingFile(track.Filename);
                shufflerController.AutoGenerateWorkingPlaylistNow();
            };
            playlistControl.MixableTracksToggled += (s, e) =>
            {
                var shown = playlistControl.ShowMixableTracks;
                mnuShowMixableTracks.Checked = shown;
                trackLibraryControl.ShowMixableTracks = shown;
            };
            trackLibraryControl.MixableTracksToggled += (s, e) =>
            {
                var shown = trackLibraryControl.ShowMixableTracks;
                mnuShowMixableTracks.Checked = shown;
                playlistControl.ShowMixableTracks = shown;
            };

            playerDetails.Initialize(application, playlistControl);
            StepTimer.Startup.Mark("player details");

            playerDetails.ToolStripLabel = lblPlayerStatus;
            
            trackLibraryControl.PlaylistControl = playlistControl;
            trackLibraryControl.ShufflerApplication = application;
            trackLibraryControl.ToolStripLabel = lblLibraryStatus;
            trackLibraryControl.SamplerControl = mixerControl.SamplerControl;
            trackLibraryControl.ShufflerDetailsUpdatedEvent += trackLibraryControl_ShufflerDetailsUpdatedEvent;

            mixerControl.Application = application;
            mixerControl.Library = application.Library;
            mixerControl.BassPlayer = application.BassPlayer;
            mixerControl.PlaylistControl = playlistControl;

            trackLibraryControl.Initialize();
            StepTimer.Startup.Mark("library control");
            mixerControl.Initialize();
            StepTimer.Startup.Mark("mixer control");

            shufflerController.Application = _application;
            shufflerController.PlaylistControl = playlistControl;
            shufflerController.LibraryControl = trackLibraryControl;
            shufflerController.Initialize();
            StepTimer.Startup.Mark("shuffler controller");

            _application.LoadPlaylistGenerationSettings();
            StepTimer.Startup.Mark("playlist generation settings");
            mnuAutoshuffle.Checked = shufflerController.AutoGenerateEnabled;

            toolTipNav.SetToolTip(btnNavLibrary, "Library");
            toolTipNav.SetToolTip(btnNavPlaylist, "Playlist");
            toolTipNav.SetToolTip(btnNavMixer, "Mixer");

            SetView(SelectedView.Library);

            var newMenu = new ToolStripMenuItem(mnuPlayPause.Text, mnuPlayPause.Image);
            newMenu.Click += mnuPlayPause_Click;
            mnuFile.DropDownItems.Insert(0, newMenu);

            newMenu = new ToolStripMenuItem(mnuPause.Text, mnuPause.Image);
            newMenu.Click += mnuPause_Click;
            mnuFile.DropDownItems.Insert(1, newMenu);

            newMenu = new ToolStripMenuItem(mnuNext.Text, mnuNext.Image);
            newMenu.Click += mnuNext_Click;
            mnuFile.DropDownItems.Insert(2, newMenu);

            newMenu = new ToolStripMenuItem(mnuPrevious.Text, mnuPrevious.Image);
            newMenu.Click += mnuPrevious_Click;
            mnuFile.DropDownItems.Insert(3, newMenu);

            newMenu = new ToolStripMenuItem(mnuSkipToEnd.Text, mnuSkipToEnd.Image);
            newMenu.Click += mnuSkipToEnd_Click;
            mnuFile.DropDownItems.Insert(4, newMenu);

            newMenu = new ToolStripMenuItem(mnuReplayMix.Text, mnuReplayMix.Image);
            newMenu.Click += mnuReplayMix_Click;
            mnuFile.DropDownItems.Insert(5, newMenu);

            mnuFile.DropDownItems.Insert(6, new ToolStripSeparator());

            if (_application.StartupWarnings.Count > 0)
            {
                var message = "The following data files were not found at startup:\n\n"
                              + string.Join("\n\n", _application.StartupWarnings);
                MessageBox.Show(message, "Startup Warnings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void mnuShuffleAfterShuffling_Click(object sender, EventArgs e)
        {
            mnuShuffleAfterShuffling.Checked = !mnuShuffleAfterShuffling.Checked;
            _application.ShuffleAfterShuffling = mnuShuffleAfterShuffling.Checked;
        }

        private void trackLibraryControl_ShufflerDetailsUpdatedEvent(object sender, TrackLibraryControl.FileEventArgs e)
        {
            if(_application.ShuffleAfterShuffling)
                QueueWorking(e.FileName);
        }

        private void playlistControl_ShufflerDetailsUpdatedEvent(object sender, PlaylistControl.FileEventArgs e)
        {
            if (_application.ShuffleAfterShuffling)
                QueueWorking(e.FileName);
        }

        /// <summary>
        ///     Handles the LoadDocument event of the fileMenuController control.
        /// </summary>
        private void fileMenuController_LoadDocument(object sender, FileMenuControllerEventArgs e)
        {
            playlistControl.OpenPlaylist(e.FileName);
        }

        /// <summary>
        ///     Handles the SaveDocument event of the fileMenuController control.
        /// </summary>
        private void fileMenuController_SaveDocument(object sender, FileMenuControllerEventArgs e)
        {
            playlistControl.SavePlaylist(e.FileName);
        }

        private void mnuTrackRank_Click(object sender, EventArgs e)
        {
            var toolStripDropDownItem = sender as ToolStripDropDownItem;
            if (toolStripDropDownItem == null) return;

            var mixRankDescription = toolStripDropDownItem.Text;
            var mixRank = _application.GetMixRankFromDescription(mixRankDescription);

            var track = playlistControl.GetCurrentTrack();
            if (track == null)
                return;

            var tracks = new List<Track> { track };
            _application.SetTrackRank(tracks, (int)mixRank);
        }

        private void mnuViewMixerWaveform_Click(object sender, EventArgs e)
        {
            mnuViewMixerWaveform.Checked = !mnuViewMixerWaveform.Checked;
            mixerControl.WaveformShown = mnuViewMixerWaveform.Checked;
        }

        private void mnuViewVisuals_Click(object sender, EventArgs e)
        {
            mnuViewVisuals.Checked = !mnuViewVisuals.Checked;
            playerDetails.VisualsShown = mnuViewVisuals.Checked;
        }

        private void mnuLibrary_DropDownOpening(object sender, EventArgs e)
        {
            mnuUpdateLibrary.Enabled = !trackLibraryControl.IsLibraryUpdating();
            mnuUpdateLibraryFolder.Enabled = !trackLibraryControl.IsLibraryUpdating();
            mnuCancelLibraryUpdate.Enabled = trackLibraryControl.IsLibraryUpdating();
        }

        private void mnuUpdateLibrary_Click(object sender, EventArgs e)
        {
            trackLibraryControl.ImportLibrary();
        }

        private void mnuCancelLibraryUpdate_Click(object sender, EventArgs e)
        {
            trackLibraryControl.CancelLibraryImport();
        }

        private void mnuUpdateLibraryOnStartup_Click(object sender, EventArgs e)
        {
            mnuUpdateLibraryOnStartup.Checked = !mnuUpdateLibraryOnStartup.Checked;
        }

        private void mnuReplayMix_Click(object sender, EventArgs e)
        {
            playlistControl.ReplayMix();
        }

        private void mnuViewAlbumArt_Click(object sender, EventArgs e)
        {
            mnuViewAlbumArt.Checked = !mnuViewAlbumArt.Checked;
            playerDetails.AlbumArtShown = mnuViewAlbumArt.Checked;
            trackLibraryControl.ShowTrackDetailsAlbumArt = mnuViewAlbumArt.Checked;
            playlistControl.ShowTrackDetailsAlbumArt = mnuViewAlbumArt.Checked;
        }

        private void mnuCleanLibrary_Click(object sender, EventArgs e)
        {
            _application.CleanLibrary();
        }

        private void mnuUpdateDuplicateTracks_Click(object sender, EventArgs e)
        {
            var similarTracks = new FrmUpdateSimilarTracks
            {
                Application = _application,
                BassPlayer = _application.BassPlayer,
            };
            similarTracks.ShowDialog();
        }

        private void mnuAutoGenerateSettings_Click(object sender, EventArgs e)
        {
            if (_autoGenerateSettings == null || _autoGenerateSettings.IsDisposed)
            {
                _autoGenerateSettings = new FrmGeneratePlaylist
                {
                    Application = _application,
                    LibraryControl = trackLibraryControl,
                    PlaylistControl = playlistControl
                };
                _autoGenerateSettings.SetScreenMode(FrmGeneratePlaylist.ScreenMode.AutoGenerateSettings);
            }
            if (!_autoGenerateSettings.Visible)
                WindowHelper.ShowDialog(this, _autoGenerateSettings);
        }

        private void mnuAutoshuffle_Click(object sender, EventArgs e)
        {
            // because LoadPlaylistGenerationSettings overwrites AutoGenerateEnabled from the file.
            var request = _application.LoadPlaylistGenerationSettings();
            shufflerController.AutoGenerateEnabled = mnuAutoshuffle.Checked;
            _application.SavePlaylistGenerationSettings(request);
        }

        private void mnuAutoGenerateNow_Click(object sender, EventArgs e)
        {
            shufflerController.AutoGenerateNow();
        }

        private void mnuExportLibraryTracks_Click(object sender, EventArgs e)
        {
            var tracks = trackLibraryControl.DisplayedTracks;
            const string playlistName = "";
            ExportTracks(tracks, playlistName);
        }

        private void mnuSampleLibrary_Click(object sender, EventArgs e)
        {
            if (_frmSampleLibrary == null || _frmSampleLibrary.IsDisposed)
            {
                _frmSampleLibrary = new FrmSampleLibrary();
                _frmSampleLibrary.Initialize(_application, _application.BassPlayer, _application.TrackSampleLibrary);
            }

            if (!_frmSampleLibrary.Visible)
                WindowHelper.ShowDialog(this, _frmSampleLibrary);
        }

        private void navCheckSet_CheckedButtonChanged(object sender, EventArgs e)
        {
            if (navCheckSet.CheckedIndex == 0) SetView(SelectedView.Library);
            else if (navCheckSet.CheckedIndex == 1) SetView(SelectedView.Playlist);
            else SetView(SelectedView.Mixer);
        }

        /// <summary>
        ///     Loads the UI settings.
        /// </summary>
        private void LoadUiSettings()
        {
            var settings = Settings.Default;

            MinimizeToTrayEnabled = settings.MinimizeToTray;
            mnuMinimizeToTray.Checked = settings.MinimizeToTray;
            mnuShowMixableTracks.Checked = settings.ShowMixableTracks;
            mnuShowTrackDetails.Checked = settings.ShowTrackDetails;
            trackLibraryControl.ShowTrackDetails = mnuShowTrackDetails.Checked;
            playlistControl.ShowTrackDetails = mnuShowTrackDetails.Checked;
            playlistControl.ShowMixableTracks = mnuShowMixableTracks.Checked;
            trackLibraryControl.ShowMixableTracks = mnuShowMixableTracks.Checked;
            mnuConservativeFadeOut.Checked = settings.LimitSongLength;
            mnuShuffleAfterShuffling.Checked = settings.ShuffleAfterShuffling;
            playerDetails.VisualsShown = settings.VisualsShown;
            mnuViewVisuals.Checked = settings.VisualsShown;
            playerDetails.AlbumArtShown = settings.AlbumArtShown;
            trackLibraryControl.ShowTrackDetailsAlbumArt = settings.AlbumArtShown;
            playlistControl.ShowTrackDetailsAlbumArt = settings.AlbumArtShown;
            mnuViewAlbumArt.Checked = settings.AlbumArtShown;
            mnuSkipAfterMix.Checked = settings.SkipAfterMix;
            _application.BassPlayer.SkipToFadeOutBeats = settings.SkipToFadeOutBeats;
            mnuMono.Checked = _application.Mono;
            mnuShowPlayer.Checked = settings.ShowPlayer;
            playerDetails.Visible = mnuShowPlayer.Checked;
            pnlTop.AutoSize = !mnuShowPlayer.Checked;

            mixerControl.LoadSettings();
            mixerControl.WaveformShown = !settings.MixOverviewHidden;
            mnuViewMixerWaveform.Checked = !settings.MixOverviewHidden;
            trackLibraryControl.LoadUiSettings();

            mnuUpdateLibraryOnStartup.Checked = settings.UpdateLibraryOnStartup;

            fileMenuController.RecentFiles = settings.RecentFiles;
            StepTimer.Startup.Mark("UI settings and library view");

            playlistControl.LoadWorkingPlaylist();
            StepTimer.Startup.Mark("working playlist queued (first tracks' audio loaded)");
        }

        /// <summary>
        ///     Saves the settings.
        /// </summary>
        private void SaveSettings()
        {
            var settings = Settings.Default;
            settings.SkipAfterMix = mnuSkipAfterMix.Checked;
            settings.SkipToFadeOutBeats = _application.BassPlayer.SkipToFadeOutBeats;
            settings.MinimizeToTray = MinimizeToTrayEnabled;
            settings.FormStateSettings = formStateController.FormStateSettings;
            settings.VisualsShown = playerDetails.VisualsShown;
            settings.MixOverviewHidden = !mixerControl.WaveformShown;
            settings.AlbumArtShown = playerDetails.AlbumArtShown;
            settings.ShowMixableTracks = mnuShowMixableTracks.Checked;
            settings.ShowTrackDetails = mnuShowTrackDetails.Checked;
            settings.UpdateLibraryOnStartup = mnuUpdateLibraryOnStartup.Checked;
            settings.RecentFiles = fileMenuController.RecentFiles;
            settings.ShowPlayer = mnuShowPlayer.Checked;
            settings.Save();

            trackLibraryControl.SaveSettings();
        }

        /// <summary>
        ///     Handles the FormClosed event of the frmMain control.
        /// </summary>
        private void frmMain_FormClosed(object sender, FormClosedEventArgs e)
        {
            StepTimer.Shutdown.Mark("main window closed");
            mixerControl.Unload();

            // save everything first: if a plug-in crashes while shutting down, nothing is lost
            _application.SaveAll();

            // keep pumping messages while the WinAmp plug-in stops, and don't wait forever if it hangs
            var unload = _application.StopWinampPluginForExitAsync();
            var giveUpAt = DateTime.Now.AddSeconds(5);
            while (!unload.IsCompleted && DateTime.Now < giveUpAt)
            {
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            StepTimer.Shutdown.Mark(unload.IsCompleted ? "WinAmp plug-in stopped" : "WinAmp plug-in stop gave up after 5 s");

            _application.Unload();
        }

        /// <summary>
        ///     Handles the Click event of the mnuVSTPluginConfig control.
        /// </summary>
        private void mnuVSTPluginConfig_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.MainVstPlugin;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuWinampDSPConfig control.
        /// </summary>
        private void mnuWinampDSPConfig_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.WaPlugin;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowWaPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuSamplerVSTPluginConfig control.
        /// </summary>
        private void mnuSamplerVSTPluginConfig_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.SamplerVstPlugin;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuTrackVSTPluginConfig control.
        /// </summary>
        private void mnuTrackVSTPluginConfig_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.TrackVstPlugin;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuTrackFXVSTPluginConfig control.
        /// </summary>
        private void mnuTrackFXVSTPluginConfig_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.TrackSendFxVstPlugin;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuTrackFXVSTPluginConfig control.
        /// </summary>
        private void mnuTrackFXVSTPluginConfig2_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.TrackSendFxVstPlugin2;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuSamplerVSTPluginConfig2 control.
        /// </summary>
        private void mnuSamplerVSTPluginConfig2_Click(object sender, EventArgs e)
        {
            var plugin = _application.BassPlayer.SamplerVstPlugin2;
            if (plugin == null) ShowPluginsForm(); else PluginHelper.ShowVstPluginConfig(plugin);
        }

        /// <summary>
        ///     Handles the Click event of the mnuPlugins control.
        /// </summary>
        private void mnuPlugins_Click(object sender, EventArgs e)
        {
            ShowPluginsForm();
        }

        private void ShowPluginsForm()
        {
            if (_pluginSettingsForm == null || _pluginSettingsForm.IsDisposed)
                _pluginSettingsForm = new frmPluginSettings(_application.BassPlayer);
            if (!_pluginSettingsForm.Visible)
                WindowHelper.ShowDialog(_application.BaseForm, _pluginSettingsForm);
        }

        /// <summary>
        ///     Handles the Click event of the mnuViewMixer control.
        /// </summary>
        private void mnuViewMixer_Click(object sender, EventArgs e)
        {
            SetView(SelectedView.Mixer);
        }

        /// <summary>
        ///     Handles the Click event of the mnuViewLibrary control.
        /// </summary>
        private void mnuViewLibrary_Click(object sender, EventArgs e)
        {
            SetView(SelectedView.Library);
        }

        /// <summary>
        ///     Handles the Click event of the mnuViewPlaylist control.
        /// </summary>
        private void mnuViewPlaylist_Click(object sender, EventArgs e)
        {
            SetView(SelectedView.Playlist);
        }

        private bool _settingView;

        private void SetView(SelectedView view)
        {
            if (_settingView) return;
            _settingView = true;
            try
            {
                SendMessage(pnlMain.Handle, WM_SETREDRAW, false, 0);

                trackLibraryControl.Visible = view == SelectedView.Library;
                mnuViewLibrary.Checked = view == SelectedView.Library;

                mixerControl.Visible = view == SelectedView.Mixer;
                mnuViewMixer.Checked = view == SelectedView.Mixer;

                playlistControl.Visible = view == SelectedView.Playlist;
                mnuViewPlaylist.Checked = view == SelectedView.Playlist;

                navCheckSet.CheckedIndex = view == SelectedView.Library ? 0
                                         : view == SelectedView.Playlist ? 1 : 2;

                SendMessage(pnlMain.Handle, WM_SETREDRAW, true, 0);
                pnlMain.Refresh();
            }
            finally
            {
                _settingView = false;
            }
        }

        /// <summary>
        ///     Handles the Click event of the mnuLimitSongLength control.
        /// </summary>
        private void mnuConservativeFadeOut_Click(object sender, EventArgs e)
        {
            mnuConservativeFadeOut.Checked = !mnuConservativeFadeOut.Checked;
            _application.BassPlayer.LimitSongLength = mnuConservativeFadeOut.Checked;
            _application.UseConservativeFadeOut = mnuConservativeFadeOut.Checked;
        }

        /// <summary>
        ///     Handles the FormClosing event of the frmMain control.
        /// </summary>
        private void frmMain_FormClosing(object sender, FormClosingEventArgs e)
        {
            StepTimer.Shutdown.Mark("closing");
            SaveSettings();
            StepTimer.Shutdown.Mark("UI settings and library view saved");
        }

        /// <summary>
        ///     Handles the Click event of the mnuSettings control.
        /// </summary>
        public void mnuSettings_Click(object sender, EventArgs e)
        {
            var settings = new FrmSettings();
            if (settings.ShowDialog() == DialogResult.OK) _application.ApplyStemsFolder();
        }

        /// <summary>
        ///     Handles the Click event of the mnuAbout control.
        /// </summary>
        private void mnuAbout_Click(object sender, EventArgs e)
        {
            aboutDialog.Show();
        }

        /// <summary>
        ///     Handles the Click event of the mnuExit control.
        /// </summary>
        private void mnuExit_Click(object sender, EventArgs e)
        {
            Close();
            NotifyIcon.Visible = false;
        }

        /// <summary>
        ///     Handles the Load event of the frmMain control.
        /// </summary>
        private void frmMain_Load(object sender, EventArgs e)
        {
            LoadUiSettings();

            if (mnuUpdateLibraryOnStartup.Checked) trackLibraryControl.ImportLibrary();
        }

        /// <summary>
        ///     Handles the Resize event of the frmMain control.
        /// </summary>
        private void frmMain_Resize(object sender, EventArgs e)
        {
        }

        /// <summary>
        ///     Handles the Click event of the mnuMinimizeToTray control.
        /// </summary>
        private void mnuShowMixableTracks_Click(object sender, EventArgs e)
        {
            mnuShowMixableTracks.Checked = !mnuShowMixableTracks.Checked;
            trackLibraryControl.ShowMixableTracks = mnuShowMixableTracks.Checked;
            playlistControl.ShowMixableTracks = mnuShowMixableTracks.Checked;

            SaveSettings();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRank control.
        /// </summary>
        private void mnuRank_Click(object sender, EventArgs e)
        {
            var toolStripDropDownItem = sender as ToolStripDropDownItem;
            if (toolStripDropDownItem != null)
            {
                var mixRankDescription = toolStripDropDownItem.Text;
                var mixRank = _application.GetMixRankFromDescription(mixRankDescription);
                playerDetails.SetCurrentMixRank((int)mixRank);
            }
            playerDetails.DisplayCurrentTrackDetails();

            if (mnuSkipAfterMix.Checked) _application.BassPlayer.SkipToFadeOut();
        }

        private static readonly int[] SkipToFadeOutBeatOptions = { 0, 1, 2, 4, 8, 16 };

        private static string DescribeSkipToFadeOutBeats(int beats)
        {
            switch (beats)
            {
                case 0: return "Straight to the fade-out";
                case 1: return "1 beat before the fade-out";
                case 2: return "2 beats before the fade-out";
                case 4: return "1 bar (4 beats) before the fade-out";
                default: return beats / 4 + " bars (" + beats + " beats) before the fade-out";
            }
        }

        /// <summary>
        ///     Adds Help > Audio Diagnostics (Ctrl+Shift+D): press it while the audio is clicking to see whether the
        ///     output buffer is running dry or something is playing that shouldn't be.
        /// </summary>
        private void AddAudioDiagnosticsMenu()
        {
            var menu = new ToolStripMenuItem("Audio &Diagnostics")
            {
                ShortcutKeys = Keys.Control | Keys.Shift | Keys.D
            };
            menu.Click += async (s, e) =>
            {
                menu.Enabled = false;
                try
                {
                    // the capture watches the output for a few seconds: keep the UI responsive meanwhile, so
                    // the UI behaves as it did when the clicking started
                    var report = await System.Threading.Tasks.Task.Run(() => _application.CaptureAudioDiagnostics());
                    MessageBox.Show(this, report + "\nSaved to " + ShufflerApplication.AudioDiagnosticsFilename,
                        "Audio Diagnostics", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Audio Diagnostics", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    menu.Enabled = true;
                }
            };

            mnuHelp.DropDownItems.Insert(0, menu);
        }

        /// <summary>
        ///     Adds the "Skip To End Goes To" submenu after "Skip After Rating Mix": how many beats before the
        ///     fade-out every skip-to-end lands.
        /// </summary>
        private void AddSkipToFadeOutBeatsMenu()
        {
            var menu = new ToolStripMenuItem("Skip To End Goes To");
            foreach (var beats in SkipToFadeOutBeatOptions)
            {
                var item = new ToolStripMenuItem(DescribeSkipToFadeOutBeats(beats)) { Tag = beats };
                item.Click += (s, e) =>
                {
                    _application.BassPlayer.SkipToFadeOutBeats = beats;
                    UpdateSkipToFadeOutBeatsMenu(menu);
                    SaveSettings();
                };
                menu.DropDownItems.Add(item);
            }
            menu.DropDownOpening += (s, e) => UpdateSkipToFadeOutBeatsMenu(menu);

            mnuOptions.DropDownItems.Insert(mnuOptions.DropDownItems.IndexOf(mnuSkipAfterMix) + 1, menu);
        }

        private void UpdateSkipToFadeOutBeatsMenu(ToolStripMenuItem menu)
        {
            foreach (ToolStripMenuItem item in menu.DropDownItems)
                item.Checked = (int)item.Tag == _application.BassPlayer.SkipToFadeOutBeats;
        }

        private static readonly decimal[] UnrankedBpmVarianceOptions = { 5M, 8M, 10M, 15M, 20M, 25M };

        /// <summary>
        ///     Adds the "Unranked BPM Range" submenu before "Mono": how far apart two tracks' BPMs can be
        ///     for an unrated pair to count as unranked rather than forbidden.
        /// </summary>
        private void AddUnrankedBpmVarianceMenu()
        {
            var menu = new ToolStripMenuItem("Unranked BPM Range");
            foreach (var variance in UnrankedBpmVarianceOptions)
            {
                var item = new ToolStripMenuItem("Within " + variance.ToString("0") + "%") { Tag = variance };
                item.Click += (s, e) =>
                {
                    if (_application.UnrankedBpmVariance == variance) return;

                    _application.UnrankedBpmVariance = variance;
                    UpdateUnrankedBpmVarianceMenu(menu);
                    _application.SaveSettings();

                    trackLibraryControl.RefreshMixableTracks();
                    playlistControl.RefreshMixableTracks();
                    playerDetails.DisplayCurrentTrackDetails();
                };
                menu.DropDownItems.Add(item);
            }
            menu.DropDownOpening += (s, e) => UpdateUnrankedBpmVarianceMenu(menu);

            mnuOptions.DropDownItems.Insert(mnuOptions.DropDownItems.IndexOf(mnuMono), menu);
        }

        private void UpdateUnrankedBpmVarianceMenu(ToolStripMenuItem menu)
        {
            foreach (ToolStripMenuItem item in menu.DropDownItems)
                item.Checked = (decimal)item.Tag == _application.UnrankedBpmVariance;
        }

        /// <summary>
        ///     Handles the Click event of the mnuSkipToEnd control.
        /// </summary>
        private void mnuSkipToEnd_Click(object sender, EventArgs e)
        {
            _application.BassPlayer.SkipToFadeOut();
        }

        /// <summary>
        ///     Handles the Click event of the mnuPrevious control.
        /// </summary>
        private void mnuPrevious_Click(object sender, EventArgs e)
        {
            playlistControl.PlayPreviousTrack();
        }

        /// <summary>
        ///     Handles the Click event of the mnuNext control.
        /// </summary>
        private void mnuNext_Click(object sender, EventArgs e)
        {
            playlistControl.PlayNextTrack();
        }

        /// <summary>
        ///     Handles the Click event of the mnuPlayPause control.
        /// </summary>
        private void mnuPlayPause_Click(object sender, EventArgs e)
        {
            _application.BassPlayer.Play();
        }

        /// <summary>
        ///     Handles the Click event of the mnuPlayPause control.
        /// </summary>
        private void mnuPause_Click(object sender, EventArgs e)
        {
            _application.BassPlayer.Pause();
        }

        /// <summary>
        ///     Handles the Click event of the mnuExportPlaylist control.
        /// </summary>
        private void mnuExportPlaylistTracks_Click(object sender, EventArgs e)
        {
            var tracks = playlistControl.GetTracks();

            var playlistName = !string.IsNullOrEmpty(playlistControl.CurrentPlaylistFile)
                ? Path.GetFileNameWithoutExtension(playlistControl.CurrentPlaylistFile)
                : trackLibraryControl.CollectionFilter;

            ExportTracks(tracks, playlistName);
        }

        private void ExportTracks(List<Track> tracks, string playlistName)
        {
            var exportPlaylist = new FrmExportPlaylist
            {
                Application = _application,
                Tracks = tracks,
                PlaylistName = playlistName
            };
            exportPlaylist.ShowDialog();
        }

        /// <summary>
        ///     Handles the Opening event of the notificationContextMenu control.
        /// </summary>
        private void notificationContextMenu_Opening(object sender, CancelEventArgs e)
        {
            if (_application.BassPlayer.PlayState == PlayState.Playing)
            {
                mnuPlayPause.Visible = false;
                mnuPause.Visible = true;
            }
            else
            {
                mnuPlayPause.Visible = true;
                mnuPause.Visible = false;
            }
            BindMixRankMenu();
            BindTrackRankMenu();
        }

        /// <summary>
        ///     Binds the mix rank menu.
        /// </summary>
        private void BindMixRankMenu()
        {
            var currentMixRank = playerDetails.GetCurrentMixRank();
            var rankItems = new[] { mnuRankExcellent, mnuRankVeryGood, mnuRankGood, mnuRankBearable, mnuRankUnranked, mnuRankForbidden };
            for (var i = 0; i < 6; i++)
            {
                rankItems[i].Text = _application.GetMixRankDescription(5 - i);
                rankItems[i].Checked = 5 - i == currentMixRank;
            }
        }

        /// <summary>
        ///     Binds the track rank menu.
        /// </summary>
        private void BindTrackRankMenu()
        {
            var currentMixRank = -1;
            if (playlistControl.GetCurrentTrack() != null)
                currentMixRank = playlistControl.GetCurrentTrack().Rank;
            for (var i = 0; i < 6; i++)
            {
                mnuTrackRank.DropDownItems[i].Text = _application.GetMixRankDescription(5 - i);
                ((ToolStripMenuItem)mnuTrackRank.DropDownItems[i]).Checked = 5 - i == currentMixRank;
            }
        }

        private void mnuGeneratePlaylist_Click(object sender, EventArgs e)
        {
            OpenGeneratePlaylistForm();
        }

        private void OpenGeneratePlaylistForm()
        {
            if (_generatePlaylist == null || _generatePlaylist.IsDisposed)
            {
                _generatePlaylist = new FrmGeneratePlaylist
                {
                    Application = _application,
                    LibraryControl = trackLibraryControl,
                    PlaylistControl = playlistControl
                };
                _generatePlaylist.SetScreenMode(FrmGeneratePlaylist.ScreenMode.GeneratePlaylist);
            }
            if (!_generatePlaylist.Visible)
                WindowHelper.ShowDialog(this, _generatePlaylist);
        }

        private void mnuMonitorSettings_Click(object sender, EventArgs e)
        {
            if (_monitorSettings == null || _monitorSettings.IsDisposed)
                _monitorSettings = new FrmMonitorSettings { BassPlayer = _application.BassPlayer };
            if (!_monitorSettings.Visible)
                WindowHelper.ShowDialog(this, _monitorSettings);
        }

        private void mnuExportShufflerTracks_Click(object sender, EventArgs e)
        {
            var exportPlaylist = new FrmExportShufflerTracks
            {
                Application = _application,
            };
            exportPlaylist.ShowDialog();
        }

        private void FrmMain_Shown(object sender, EventArgs e)
        {
            StepTimer.Startup.Mark("main window loaded");
            trackLibraryControl.InitialBind();
            StepTimer.Startup.Mark("library list filled");
            StepTimer.Startup.Write("main window shown");
        }

        private void mnuShowTrackDetails_Click(object sender, EventArgs e)
        {
            mnuShowTrackDetails.Checked = !mnuShowTrackDetails.Checked;
            trackLibraryControl.ShowTrackDetails = mnuShowTrackDetails.Checked;
            playlistControl.ShowTrackDetails = mnuShowTrackDetails.Checked;

            SaveSettings();
        }

        private void mnuImportCollection_Click(object sender, EventArgs e)
        {
            trackLibraryControl.ImportCollection();
        }

        private void mnuDeleteCollection_Click(object sender, EventArgs e)
        {
            trackLibraryControl.DeleteCollection();
        }

        private void mnuShowPlayer_Click(object sender, EventArgs e)
        {
            mnuShowPlayer.Checked = !mnuShowPlayer.Checked;
            playerDetails.Visible = mnuShowPlayer.Checked;
            pnlTop.AutoSize = !mnuShowPlayer.Checked;

            SaveSettings();
        }

        private void mnuFile_DropDownOpening(object sender, EventArgs e)
        {
            if (_application.BassPlayer.PlayState == PlayState.Playing)
            {
                mnuFile.DropDownItems[0].Visible = false;
                mnuFile.DropDownItems[1].Visible = true;
            }
            else
            {
                mnuFile.DropDownItems[0].Visible = true;
                mnuFile.DropDownItems[1].Visible = false;
            }
        }

        private void mnuImportTracks_Click(object sender, EventArgs e)
        {
            if (_frmImportShufflerTracks == null || _frmImportShufflerTracks.IsDisposed)
            {
                _frmImportShufflerTracks = new frmImportShufflerTracks {Application = _application};
            }

            if (!_frmImportShufflerTracks.Visible)
                WindowHelper.ShowDialog(this, _frmImportShufflerTracks);
        }

        private void MnuResetMidi_Click(object sender, EventArgs e)
        {
            _application.ResetMidi();
        }

        private void MnuLoopLibrary_Click(object sender, EventArgs e)
        {
            if (_frmLoopLibrary == null || _frmLoopLibrary.IsDisposed)
            {
                _frmLoopLibrary = new FrmSampleLibrary();
                _frmLoopLibrary.Initialize(_application, _application.BassPlayer, _application.LoopLibrary);
            }

            if (!_frmLoopLibrary.Visible)
                WindowHelper.ShowDialog(this, _frmLoopLibrary);
        }

        private void mnuUpdateLibraryFolder_Click(object sender, EventArgs e)
        {
            var folder = FileDialogHelper.OpenFolder();
            if (!folder.StartsWith(_application.GetLibraryFolder()))
            {
                MessageBoxHelper.Show("Folder must be in library");
                return;
            }

            _application.ImportTracks(folder);
        }

        private void QueueWorking(string filename)
        {
            SetView(SelectedView.Playlist);
            // mixes are only suggested from tracks shown in the library, so it must be showing shuffler tracks
            trackLibraryControl.SetShufflerFilter(AudioLibrary.Library.ShufflerFilter.ShufflerTracks);
            _application.EnsureTrackHasKey(filename);
            playlistControl.QueueWorkingFile(filename);
            shufflerController.AutoGenerateWorkingPlaylistNow();
        }
    }
}