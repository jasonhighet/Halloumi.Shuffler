using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Halloumi.Common.Helpers;
using Halloumi.Common.Windows.Controls;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioLibrary.Helpers;
using Halloumi.Shuffler.AudioLibrary.Models;
using Halloumi.Shuffler.Forms;

namespace Halloumi.Shuffler.Controls
{
    public partial class PlaylistControl : BaseUserControl
    {
        private readonly Font _font = new Font("Segoe UI", 9, GraphicsUnit.Point);

        private bool _bassPlayerOnTrackChange;

        private bool _doNotBind;

        private bool _loaded;
        public EventHandler PlaylistChanged;
        public EventHandler MixRankAssigned;
        public EventHandler GenerateClicked;
        public EventHandler GenerateNowClicked;
        public EventHandler LeastMixedRouletteClicked;

        /// <summary>
        ///     Initializes a new instance of the PlaylistControl class.
        /// </summary>
        public PlaylistControl()
        {
            InitializeComponent();

            grdPlaylist.CellDoubleClick += grdPlaylist_CellContentDoubleClick;
            grdPlaylist.CellFormatting += grdPlaylist_CellFormatting;
            grdPlaylist.CellValueNeeded += grdPlaylist_CellValueNeeded;
            grdPlaylist.SelectionChanged += grdPlaylist_SelectionChanged;

            mnuOpenFileLocation.Click += mnuOpenFileLocation_Click;
            mnuUpdateTrackDetails.Click += mnuUpdateTrackDetails_Click;
            mnuUpdateShufflerDetails.Click += mnuUpdateShufflerDetails_Click;
            mnuPlay.Click += mnuPlay_Click;

            // stems (docs/stems.md): split the selected tracks into vocals and instrumental
            var mnuCreateStems = new ToolStripMenuItem("Create &Stems...");
            mnuCreateStems.Click += (s, e) =>
                FrmCreateStems.CreateStems(FindForm(), ShufflerApplication, GetSelectedTracks().Select(t => t.Filename));
            mnuTrack.Items.Insert(mnuTrack.Items.IndexOf(mnuRemoveShufflerDetails) + 1, mnuCreateStems);

            // ...and copy them out as WAVs, for Ableton etc.
            var mnuExportStems = new ToolStripMenuItem("E&xport Stems...");
            mnuExportStems.Click += (s, e) =>
                FrmCreateStems.ExportStems(FindForm(), ShufflerApplication, GetSelectedTracks().Select(t => t.Filename));
            mnuTrack.Items.Insert(mnuTrack.Items.IndexOf(mnuCreateStems) + 1, mnuExportStems);

            mnuTrack.Opening += (s, e) => // one run at a time: Create Stems adds to the open one
            {
                mnuCreateStems.Text = FrmCreateStems.IsRunning ? "Add to Create &Stems" : "Create &Stems...";
                mnuCreateStems.Enabled = FrmCreateStems.CanCreateStems;
                mnuExportStems.Enabled = !FrmCreateStems.IsRunning;
            };
            mnuTrack.Opening += mnuTrack_Opening;

            btnClear.Click += btnClear_Click;
            btnRemove.Click += btnRemove_Click;
            btnGenerate.Click += btnGenerate_Click;
            btnGenerateNow.Click += btnGenerateNow_Click;
            btnLeastMixedRoulette.Click += btnLeastMixedRoulette_Click;

            Load += PlaylistControl_Load;
            TrackModels = new List<TrackModel>();
        }

        /// <summary>
        ///     Gets or sets the tool strip label.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ToolStripLabel ToolStripLabel { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowMixableTracks
        {
            get => !splTopBottom.Panel2Collapsed;
            set
            {
                splTopBottom.Panel2Collapsed = !value;
                trackDetails.MixableTracksShown = value;
                ShowCurrentTrackDetails();
            }
        }

        public event EventHandler MixableTracksToggled;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowTrackDetails
        {
            set
            {
                trackDetails.Visible = value;
                ShowCurrentTrackDetails();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowTrackDetailsAlbumArt
        {
            set => trackDetails.AlbumArtShown = value;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        private ShufflerApplication ShufflerApplication { get; set; }

        /// <summary>
        ///     Gets the tracks.
        /// </summary>
        private List<TrackModel> TrackModels { get; set; }

        /// <summary>
        ///     Gets the current play-list file.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string CurrentPlaylistFile { get; internal set; }

        private void mnuRemoveShufflerDetails_Click(object sender, EventArgs e)
        {
            var track = GetSelectedTrack();
            if (track == null) return;

            var message = $"Are you sure you wish to remove the shuffler details for '{track.Description}'?";
            if (!MessageBoxHelper.Confirm(message)) return;
            ShufflerApplication.RemoveShufflerDetails(track);
            BindData();
        }

        private void SetToolStripLabel()
        {
            if (ToolStripLabel == null) return;

            var text =
                $"{TrackModels.Count} tracks in playlist ({TimeFormatHelper.GetFormattedHours(TrackModels.Sum(t => t.Length))})";

            ToolStripLabel.Text = text;
        }

        private void SetMixAndKeyRanks()
        {
            for (var i = 0; i < TrackModels.Count; i++)
                UpdateMixRank(i);
        }

        private void UpdateMixRank(int rowIndex)
        {
            if (rowIndex == 0)
            {
                TrackModels[0].MixRankDescription = "";
                return;
            }

            var track1 = GetTrackByIndex(rowIndex - 1);
            var track2 = GetTrackByIndex(rowIndex);

            if (track1 == null || track2 == null)
                return;

            TrackModels[rowIndex].MixRankDescription = ShufflerApplication.GetExtendedMixDescription(track1, track2);
            TrackModels[rowIndex].KeyRankDescription = KeyHelper.GetKeyMixRankDescription(track1.Key, track2.Key);
        }

        private void mnuTrackRank_Click(object sender, EventArgs e)
        {
            var toolStripDropDownItem = sender as ToolStripDropDownItem;
            if (toolStripDropDownItem == null)
                return;

            var trackRankDescription = toolStripDropDownItem.Text;
            var trackRank = ShufflerApplication.GetMixRankFromDescription(trackRankDescription);

            var tracks = GetSelectedLibraryTracks();
            ShufflerApplication.SetTrackRank(tracks, (int) trackRank);

            foreach (var track in tracks)
            {
                var trackModel = TrackModels.FirstOrDefault(t => t.Description == track.Description);
                if (trackModel == null) continue;
                trackModel.TrackRankDescription = trackRankDescription;
            }

            grdPlaylist.InvalidateDisplayedRows();
        }

        private void mnuMixRank_Click(object sender, EventArgs e)
        {
            var toolStripDropDownItem = sender as ToolStripDropDownItem;
            if (toolStripDropDownItem == null) return;

            var mixRankDescription = toolStripDropDownItem.Text;
            var mixRank = ShufflerApplication.GetMixRankFromDescription(mixRankDescription);

            foreach (DataGridViewRow row in grdPlaylist.SelectedRows)
            {
                if (row.Index == 0) continue;
                var track2 = GetTrackByIndex(row.Index);
                var track1 = GetTrackByIndex(row.Index - 1);
                ShufflerApplication.SetMixLevel(track1, track2, (int) mixRank);

                var trackModel = GetTrackModelByIndex(row.Index);
                trackModel.MixRankDescription = mixRankDescription;
            }

            grdPlaylist.InvalidateDisplayedRows();
            MixRankAssigned?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        ///     Handles the CellFormatting event of the grdPlaylist control.
        /// </summary>
        private void grdPlaylist_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex == -1) return;
            if (e.CellStyle == null) return;

            if (e.RowIndex == GetCurrentTrackIndex())
            {
                if (!e.CellStyle.Font.Bold) e.CellStyle.Font = FontHelper.EmboldenFont(_font);
            }
            else
            {
                if (e.CellStyle.Font.Bold) e.CellStyle.Font = _font;
            }
        }

        private void grdPlaylist_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex == -1) return;
            var trackModel = GetTrackModelByIndex(e.RowIndex);

            if (trackModel == null)
            {
                e.Value = "";
            }
            else if (e.ColumnIndex == 0)
            {
                e.Value = trackModel.Description;
            }
            else if (e.ColumnIndex == 1)
            {
                e.Value = trackModel.LengthFormatted;
            }
            else if (e.ColumnIndex == 2)
            {
                e.Value = trackModel.Bpm;
            }
            else if (e.ColumnIndex == 3)
            {
                e.Value = trackModel.MixRankDescription;
            }
            else if (e.ColumnIndex == 4)
            {
                e.Value = trackModel.TrackRankDescription;
            }
            else if (e.ColumnIndex == 5)
            {
                e.Value = trackModel.Key;
            }
            else if (e.ColumnIndex == 6)
            {
                e.Value = trackModel.KeyRankDescription;
            }
            else if (e.ColumnIndex == 7)
            {
                if (trackModel.Stems == null)
                    trackModel.Stems = ShufflerApplication.GetStemsDescription(trackModel.Track);
                e.Value = trackModel.Stems;
            }
        }

        private TrackModel GetTrackModelByIndex(int index)
        {
            if (TrackModels == null) return null;
            if (index < 0 || index >= TrackModels.Count) return null;
            return TrackModels[index];
        }

        public void QueueWorkingFile(string filename)
        {
            ClearTracks();
            QueueFiles(new List<string> {filename});
        }

        public void QueueFiles(List<string> files)
        {
            var tracks = files.Select(file => ShufflerApplication.GetTrackByFilename(file)).Where(track => track != null).ToList();

            QueueTracks(tracks);
        }

        /// <summary>
        ///     Handles the SelectionChanged event of the grdPlaylist control.
        /// </summary>
        private void grdPlaylist_SelectionChanged(object sender, EventArgs e)
        {
            if (_binding) return;

            Debug.WriteLine("start show current");
            ShowCurrentTrackDetails();
            Debug.WriteLine("end show current");
        }

        /// <summary>
        ///     Redraws the mix ranks and the mixable tracks panel, after something that changes which
        ///     tracks are mixable (such as the unranked BPM range).
        /// </summary>
        public void RefreshMixableTracks()
        {
            ShowCurrentTrackDetails();
            grdPlaylist.InvalidateDisplayedRows();
        }

        private void ShowCurrentTrackDetails()
        {
            var track = GetSelectedTrack();
            if (trackDetails.Visible)
                trackDetails.DisplayTrackDetails(track);

            if (!splTopBottom.Panel2Collapsed)
                mixableTracks.DisplayMixableTracks(track);
        }

        /// <summary>
        ///     Handles the CellContentDoubleClick event of the grdPlaylist control.
        /// </summary>
        public void ReplayMix()
        {
            var previousTrack = GetPreviousTrack();
            if (previousTrack == null) return;

            var index = GetCurrentTrackIndex() - 1;
            SetCurrentTrack(index);

            _doNotBind = true;
            ShufflerApplication.ForcePlay(previousTrack.Filename);
            ShufflerApplication.SkipToFadeOut();
            ShufflerApplication.Play();

            _doNotBind = false;

            grdPlaylist.InvalidateDisplayedRows();
        }

        public int GetNumberOfTracksRemaining()
        {
            return TrackModels.Count - (GetCurrentTrackIndex() + 1);
        }

        public void Initialize(TrackLibraryControl trackLibraryControl, ShufflerApplication application)
        {
            ShufflerApplication = application;

            trackDetails.ShufflerApplication = application;
            trackDetails.DisplayTrackDetails(null);
            trackDetails.MixableTracksToggleRequested += (s, e) =>
            {
                ShowMixableTracks = splTopBottom.Panel2Collapsed;
                MixableTracksToggled?.Invoke(this, EventArgs.Empty);
            };

            mixableTracks.PlaylistControl = this;
            mixableTracks.Initialize(ShufflerApplication, trackLibraryControl);

            // the Mixable Tracks panel's height is dragged to suit the screen, and remembered
            SplitterMemory.Remember(ShufflerApplication, splTopBottom, "Playlist.MixableTracks", 0.72);

            ShufflerApplication.OnTrackChanged += Application_OnTrackChanged;
            ShufflerApplication.OnFadeEnded += Application_OnFadeEnded;
            ShufflerApplication.OnMixRankChanged += Application_OnMixRankChanged;
            ShufflerApplication.OnTrackMetadataChanged += Application_OnTrackMetadataChanged;
            ShufflerApplication.OnStemsChanged += Application_OnStemsChanged;
        }

        /// <summary>Stems were created or split: look the Stems column up again.</summary>
        private void Application_OnStemsChanged(object sender, EventArgs e)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(() => Application_OnStemsChanged(sender, e)));
                return;
            }

            if (TrackModels == null) return;
            foreach (var model in TrackModels) model.Stems = null;
            grdPlaylist.InvalidateColumn(colStems.Index);
        }

        private void Application_OnTrackMetadataChanged(object sender, TrackMetadataChangedEventArgs e)
        {
            if (InvokeRequired)
                BeginInvoke(new MethodInvoker(BindData));
            else
                BindData();
        }

        private void Application_OnMixRankChanged(object sender, MixRankChangedEventArgs e)
        {
            for (var i = 1; i < TrackModels.Count; i++)
            {
                var track1 = GetTrackByIndex(i - 1);
                var track2 = GetTrackByIndex(i);
                if (track1 == null || track2 == null) continue;
                if (track1.Filename != e.FromTrack.Filename || track2.Filename != e.ToTrack.Filename) continue;
                UpdateMixRank(i);
                if (InvokeRequired) { Invoke(new Action(() => grdPlaylist.InvalidateDisplayedRows())); return; }
                grdPlaylist.InvalidateDisplayedRows();
                return;
            }
        }

        private void Application_OnFadeEnded(object sender, EventArgs e)
        {
            if (InvokeRequired)
                BeginInvoke(new MethodInvoker(PreloadTrack));
            else PreloadTrack();
        }

        private void PreloadTrack()
        {
            var preloadTrack = GetTrackAfterNext();
            if (preloadTrack != null)
                ShufflerApplication.PreloadTrack(preloadTrack.Filename);
        }

        /// <summary>
        ///     Queues tracks.
        /// </summary>
        /// <param name="queueTracks">The queue tracks.</param>
        public void QueueTracks(List<Track> queueTracks)
        {
            TrackModels.AddRange(TrackModel.ToList(queueTracks, t => ShufflerApplication.GetMixRankDescription(t.Rank)));
            RefreshPlaylist();
        }

        private void RefreshPlaylist()
        {
            if (ShufflerApplication.IsCurrentTrackNull && TrackModels.Count > 0)
            {
                var track = GetTrackByIndex(0);
                ShufflerApplication.QueueTrack(track.Filename);
            }
            SetNextBassPlayerTrack();
            PreloadTrack();

            if (InvokeRequired)
                BeginInvoke(new MethodInvoker(BindData));
            else BindData();

            PlaylistChanged?.Invoke(this, EventArgs.Empty);
            Task.Run(() => SaveWorkingPlaylist());
        }

        private Track GetLibraryTrack(TrackModel trackModel)
        {
            var track = ShufflerApplication.GetTrackByFilename(trackModel.Filename);
            if (track == null || !File.Exists(track.Filename))
                track = ShufflerApplication
                    .GetTracksByDescription(trackModel.Description)
                    .FirstOrDefault(t => File.Exists(t.Filename));

            return track;
        }

        /// <summary>
        ///     Queues a tracks
        /// </summary>
        /// <param name="queueTrack">The queue track.</param>
        public void QueueTrack(Track queueTrack)
        {
            var queueTracks = new List<Track> {queueTrack};
            QueueTracks(queueTracks);
        }

        public void InsertTrackBefore(Track queueTrack)
        {
            var index = 0;
            if (grdPlaylist.SelectedRows.Count > 0)
                index = grdPlaylist.SelectedRows[0].Index;

            var queueTracks = new List<Track> { queueTrack };
            TrackModels.InsertRange(index, TrackModel.ToList(queueTracks, t => ShufflerApplication.GetMixRankDescription(t.Rank)));
            RefreshPlaylist();
        }

        public void InsertTrackAfter(Track queueTrack)
        {
            var index = 0;
            if (grdPlaylist.SelectedRows.Count > 0)
                index = grdPlaylist.SelectedRows[0].Index;
            index++;

            var queueTracks = new List<Track> { queueTrack };
            TrackModels.InsertRange(index, TrackModel.ToList(queueTracks, t => ShufflerApplication.GetMixRankDescription(t.Rank)));
            RefreshPlaylist();
        }

        /// <summary>
        ///     Opens the play-list.
        /// </summary>
        /// <param name="playlistName">Name of the play-list.</param>
        public void OpenPlaylist(string playlistName)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                Application.DoEvents();

                CurrentPlaylistFile = playlistName;
                QueueTracks(ShufflerApplication.GetTracksInPlaylist(playlistName));
            }
            catch (Exception e)
            {
                HandleException(e);
            }
            Cursor = Cursors.Default;
            Application.DoEvents();
        }

        /// <summary>
        ///     Gets the next track.
        /// </summary>
        /// <returns>The next track.</returns>
        public Track GetCurrentTrack()
        {
            return GetTrackByIndex(GetCurrentTrackIndex());
        }

        /// <summary>
        ///     Gets a track by its index
        /// </summary>
        /// <param name="index">The index.</param>
        /// <returns>The track at the index</returns>
        private Track GetTrackByIndex(int index)
        {
            if (index >= 0 && index < TrackModels.Count)
                return GetLibraryTrack(TrackModels[index]);
            return null;
        }

        /// <summary>
        ///     Gets the next track.
        /// </summary>
        /// <returns>The next track.</returns>
        public Track GetNextTrack()
        {
            return GetTrackByIndex(GetCurrentTrackIndex() + 1);
        }

        /// <summary>
        ///     Gets the next track.
        /// </summary>
        /// <returns>The next track.</returns>
        private Track GetTrackAfterNext()
        {
            return GetTrackByIndex(GetCurrentTrackIndex() + 2);
        }

        /// <summary>
        ///     Gets the previous track.
        /// </summary>
        /// <returns>The previous track.</returns>
        public Track GetPreviousTrack()
        {
            return GetTrackByIndex(GetCurrentTrackIndex() - 1);
        }

        /// <summary>
        ///     Gets the selected track from the grid.
        /// </summary>
        /// <returns>The selected track</returns>
        public Track GetSelectedTrack()
        {
            var tracks = GetSelectedTracks();
            return tracks.Count == 0 ? null : GetLibraryTrack(tracks[0]);
        }

        /// <summary>
        ///     Gets the tracks in the play-list
        /// </summary>
        /// <returns>The tracks in the play-list</returns>
        public List<Track> GetTracks()
        {
            return TrackModels.Select(GetLibraryTrack).ToList();
        }

        /// <summary>
        ///     Plays the next track.
        /// </summary>
        public void PlayNextTrack()
        {
            var track = GetNextTrack();
            if (track != null)
            {
                var currentIndex = GetCurrentTrackIndex();
                if (currentIndex != -1)
                    TrackModels[currentIndex].IsCurrent = false;
                TrackModels[currentIndex + 1].IsCurrent = true;
                ShufflerApplication.ForcePlay(track.Filename);
            }
        }

        /// <summary>
        ///     Plays the previous track.
        /// </summary>
        public void PlayPreviousTrack()
        {
            var track = GetPreviousTrack();
            if (track == null) return;
            var currentIndex = GetCurrentTrackIndex();
            TrackModels[currentIndex].IsCurrent = false;
            TrackModels[currentIndex - 1].IsCurrent = true;
            ShufflerApplication.ForcePlay(track.Filename);
        }

        private bool _binding;
        /// <summary>
        ///     Binds the data for the user control to the controls
        /// </summary>
        private void BindData()
        {
            if (_doNotBind) return;
            _binding = true;

            SetMixAndKeyRanks();

            grdPlaylist.SaveSelectedRows();

            var trackCount = TrackModels.Count;

            if (grdPlaylist.RowCount != trackCount)
                grdPlaylist.RowCount = trackCount;

            grdPlaylist.RestoreSelectedRows();

            grdPlaylist.InvalidateDisplayedRows();

            SetToolStripLabel();
            lblCount.Text = $@"{trackCount} tracks";

            _binding = false;

            ShowCurrentTrackDetails();
        }

        /// <summary>
        ///     Queues the next track.
        /// </summary>
        private void SetNextBassPlayerTrack()
        {
            var nextTrack = GetNextTrack();

            if (nextTrack == null) return;
            var nextBassDescription = ShufflerApplication.GetNextTrackDescription();
            if (nextBassDescription == null || nextBassDescription != nextTrack.Description)
                ShufflerApplication.QueueTrack(nextTrack.Filename);
        }

        /// <summary>
        ///     Gets the selected tracks from the grid.
        /// </summary>
        /// <returns>The selected tracks</returns>
        private List<TrackModel> GetSelectedTracks()
        {
            var tracks = new List<TrackModel>();
            for (var i = 0; i < grdPlaylist.Rows.Count; i++)
            {
                var row = grdPlaylist.Rows[i];
                if (row.Selected && row.Index < TrackModels.Count && row.Index >= 0)
                    tracks.Add(TrackModels[row.Index]);
            }
            return tracks;
        }

        /// <summary>
        ///     Gets the selected library tracks.
        /// </summary>
        /// <returns>The selected library tracks</returns>
        private List<Track> GetSelectedLibraryTracks()
        {
            return GetSelectedTracks().Select(GetLibraryTrack).ToList();
        }

        /// <summary>
        ///     Saves the play-list.
        /// </summary>
        /// <param name="playlistFile">The play-list file.</param>
        public void SavePlaylist(string playlistFile)
        {
            try
            {
                ShufflerApplication.SavePlaylist(playlistFile, GetTracks());
                CurrentPlaylistFile = playlistFile;
            }
            catch (Exception e)
            {
                HandleException(e);
            }
        }

        /// <summary>
        ///     Gets the index of the current track.
        /// </summary>
        /// <returns>The index of the current track.</returns>
        public int GetCurrentTrackIndex()
        {
            var currentTrack = TrackModels.FirstOrDefault(t => t.IsCurrent);
            if (currentTrack == null)
                return GetCurrentTrackIndexFromBassPlayer();

            var currentBassTrackDescription = ShufflerApplication.GetCurrentTrackDescription() ?? "";

            if (currentBassTrackDescription == currentTrack.Description)
                return TrackModels.IndexOf(currentTrack);

            var currentIndex = TrackModels.IndexOf(currentTrack);
            var match = TrackModels
                .FirstOrDefault(t => t.Description == currentBassTrackDescription &&
                                     TrackModels.IndexOf(t) >= currentIndex);

            if (match == null)
                return GetCurrentTrackIndexFromBassPlayer();

            currentTrack.IsCurrent = false;
            match.IsCurrent = true;

            return TrackModels.IndexOf(match);
        }

        private int GetCurrentTrackIndexFromBassPlayer()
        {
            var currentDescription = ShufflerApplication.GetCurrentTrackDescription();
            if (currentDescription == null)
            {
                if (TrackModels.Count <= 0) return -1;
                TrackModels[0].IsCurrent = true;
                return 0;
            }
            var currentTrack = TrackModels.FirstOrDefault(t => t.Description == currentDescription);
            if (currentTrack == null) return -1;
            TrackModels.ForEach(t => t.IsCurrent = false);
            currentTrack.IsCurrent = true;
            return TrackModels.IndexOf(currentTrack);
        }

        /// <summary>
        ///     Removes the specified tracks.
        /// </summary>
        /// <param name="tracksToRemove">The tracks to remove.</param>
        private void RemoveTracks(IReadOnlyCollection<TrackModel> tracksToRemove)
        {
            if (tracksToRemove.Count == 0) return;
            var tracks = TrackModels.Except(tracksToRemove).ToList();
            TrackModels = tracks;
            _binding = true;
            grdPlaylist.ClearSelectedRows();
            _binding = false;
            SetNextBassPlayerTrack();
            BindData();

            PlaylistChanged?.Invoke(this, EventArgs.Empty);
            SaveWorkingPlaylist();
        }

        /// <summary>
        ///     Opens the file location of the selected track
        /// </summary>
        private void OpenFileLocation()
        {
            var track = GetSelectedTrack();
            if (track == null) return;
            var directoryName = Path.GetDirectoryName(track.Filename) + "";
            Process.Start(directoryName);
        }

        /// <summary>
        ///     Updates the shuffler details.
        /// </summary>
        private void UpdateShufflerDetails()
        {
            var track = GetSelectedTrack();
            if (track == null) return;
            if (FrmShufflerDetails.OpenForm(track.Filename, ShufflerApplication.BassPlayer, ShufflerApplication.Library, ShufflerApplication) == DialogResult.OK)
            {
                BindData();

                ShufflerDetailsUpdatedEvent?.Invoke(this, new FileEventArgs(track.Filename));
            }
        }

        public event EventHandler<FileEventArgs> ShufflerDetailsUpdatedEvent;

        public class FileEventArgs : EventArgs
        {
            public string FileName { get; }

            public FileEventArgs(string fileName)
            {
                FileName = fileName;
            }
        }

        /// <summary>
        ///     Updates the details of the selected track
        /// </summary>
        private void UpdateTrackDetails()
        {
            if (GetSelectedTrack() == null) return;
            var form = new FrmUpdateTrackDetails
            {
                Application = ShufflerApplication,
                Track = GetSelectedTrack()
            };
            var result = form.ShowDialog();
            if (result == DialogResult.OK) BindData();
        }

        private void btnGenerate_Click(object sender, EventArgs e)
        {
            GenerateClicked?.Invoke(this, EventArgs.Empty);
        }

        private void btnGenerateNow_Click(object sender, EventArgs e)
        {
            GenerateNowClicked?.Invoke(this, EventArgs.Empty);
        }

        private void btnLeastMixedRoulette_Click(object sender, EventArgs e)
        {
            LeastMixedRouletteClicked?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        ///     Handles the Load event of the PlaylistControl control.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.EventArgs" /> instance containing the event data.</param>
        private void PlaylistControl_Load(object sender, EventArgs e)
        {
            if (DesignMode || LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
            if (_loaded) return;

            _loaded = true;
        }

        private void Application_OnTrackChanged(object sender, EventArgs e)
        {
            if (InvokeRequired)
                BeginInvoke(new MethodInvoker(Application_OnTrackChanged));
            else Application_OnTrackChanged();
        }

        private void Application_OnTrackChanged()
        {
            if (_bassPlayerOnTrackChange) return;
            _bassPlayerOnTrackChange = true;

            grdPlaylist.Invalidate();

            var currentTrack = GetCurrentTrack();
            var currentTrackDescription = currentTrack == null ? "" : currentTrack.Description;

            var nextTrack = GetNextTrack();
            var nextTrackDescription = nextTrack == null ? "" : nextTrack.Description;

            var currentBassTrackDescription = ShufflerApplication.GetCurrentTrackDescription() ?? "";
            var nextBassTrackDescription = ShufflerApplication.GetNextTrackDescription() ?? "";

            if (currentBassTrackDescription != currentTrackDescription ||
                nextBassTrackDescription != nextTrackDescription)
            {
                for (var i = 0; i < 10; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }

                SetNextBassPlayerTrack();
            }

            _bassPlayerOnTrackChange = false;
        }

        /// <summary>
        ///     Handles the Click event of the btnClear control.
        /// </summary>
        private void btnClear_Click(object sender, EventArgs e)
        {
            ClearTracks();
        }

        /// <summary>
        ///     Clears the tracks.
        /// </summary>
        public void ClearTracks()
        {
            CurrentPlaylistFile = "";
            var tracks = new List<TrackModel>();
            TrackModels = tracks;
            BindData();
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
            SaveWorkingPlaylist();
        }

        /// <summary>
        ///     Handles the Click event of the btnRemove control.
        /// </summary>
        private void btnRemove_Click(object sender, EventArgs e)
        {
            var tracksToRemove = GetSelectedTracks();
            RemoveTracks(tracksToRemove);
        }

        /// <summary>
        ///     Handles the CellContentDoubleClick event of the grdPlaylist control.
        /// </summary>
        private void grdPlaylist_CellContentDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            var trackModel = GetTrackModelByIndex(e.RowIndex);
            if (trackModel == null) return;

            // Mark the row as current only when the play is forced. Marking it here, before the
            // deferred play, lets a repaint reconcile it against the still-playing old track and
            // move the marker to another copy of that track.
            BeginInvoke(new ForcePlayTrackHandler(ForcePlayTrack), trackModel);
        }

        private void ForcePlayTrack(TrackModel trackModel)
        {
            var index = TrackModels.IndexOf(trackModel);
            if (index == -1) return;

            var track = GetLibraryTrack(trackModel);
            if (track == null) return;

            SetCurrentTrack(index);

            _doNotBind = true;

            ShufflerApplication.ForcePlay(track.Filename);

            _doNotBind = false;

            grdPlaylist.InvalidateDisplayedRows();
        }

        private TrackModel SetCurrentTrack(int trackIndex)
        {
            TrackModels.ForEach(t => t.IsCurrent = false);
            TrackModels[trackIndex].IsCurrent = true;
            return TrackModels[trackIndex];
        }

        /// <summary>
        ///     Handles the Click event of the mnuOpenFileLocation control.
        /// </summary>
        private void mnuOpenFileLocation_Click(object sender, EventArgs e)
        {
            OpenFileLocation();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateShufflerDetails control.
        /// </summary>
        private void mnuUpdateShufflerDetails_Click(object sender, EventArgs e)
        {
            UpdateShufflerDetails();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateTrackDetails control.
        /// </summary>
        public void mnuUpdateTrackDetails_Click(object sender, EventArgs e)
        {
            UpdateTrackDetails();
        }

        /// <summary>
        ///     Handles the Opening event of the mnuTrack control.
        /// </summary>
        private void mnuTrack_Opening(object sender, CancelEventArgs e)
        {
            var singleTrack = GetSelectedTracks().Count == 1;
            mnuPlay.Visible = singleTrack;
            mnuSep1.Visible = singleTrack;
            mnuOpenFileLocation.Visible = singleTrack;
            mnuSep3.Visible = singleTrack;
            mnuUpdateTrackDetails.Visible = singleTrack;
            mnuUpdateShufflerDetails.Visible = singleTrack;
            mnuRemoveShufflerDetails.Visible = singleTrack;
            mnuSep4.Visible = singleTrack;
            mnuMixRank.Visible = grdPlaylist.SelectedRows.Count > 0 && grdPlaylist.SelectedRows[0].Index > 0;

            BeginInvoke(new MethodInvoker(delegate
            {
                BindTrackRankMenu();
                if (mnuMixRank.Visible) BindMixRankMenu();
                BindRemoveTrackFromPlaylistMenu();
                BindAddTrackToPlaylistMenu();
            }));
        }

        /// <summary>
        ///     Binds the rank menu.
        /// </summary>
        private void BindTrackRankMenu()
        {
            var currentTrackRank = -1;
            if (GetSelectedTrack() != null)
                currentTrackRank = GetSelectedTrack().Rank;
            for (var i = 0; i < 6; i++)
            {
                mnuTrackRank.DropDownItems[i].Text = ShufflerApplication.GetMixRankDescription(5 - i);
                ((ToolStripMenuItem) mnuTrackRank.DropDownItems[i]).Checked = 5 - i == currentTrackRank;
            }
        }

        /// <summary>
        ///     Binds the rank menu.
        /// </summary>
        private void BindMixRankMenu()
        {
            var currentMixRank = -1;
            if (GetSelectedTracks().Count == 1 && grdPlaylist.SelectedRows[0].Index > 0)
            {
                var track2 = GetSelectedTrack();
                var track1 = GetTrackByIndex(grdPlaylist.SelectedRows[0].Index - 1);
                var mixRank = ShufflerApplication.GetMixLevel(track1, track2);
                currentMixRank = mixRank;
            }
            for (var i = 0; i < 6; i++)
            {
                mnuMixRank.DropDownItems[i].Text = ShufflerApplication.GetMixRankDescription(5 - i);
                ((ToolStripMenuItem) mnuMixRank.DropDownItems[i]).Checked = 5 - i == currentMixRank;
            }
        }

        private void BindAddTrackToPlaylistMenu()
        {
            var selectedTracks = GetSelectedLibraryTracks();
            var playlists = ShufflerApplication.GetCollectionsTracksArentIn(selectedTracks);

            // generate 'add to playlist' sub menu
            mnuAddTrackToCollection.DropDownItems.Clear();
            foreach (var playlist in playlists)
                mnuAddTrackToCollection.DropDownItems.Add(playlist, null, mnuAddTrackToPlaylist_Click);
            mnuAddTrackToCollection.DropDownItems.Add("(New Playlist)", null, mnuAddNewPlaylist_Click);
            mnuAddTrackToCollection.Visible = mnuAddTrackToCollection.DropDownItems.Count > 0;
        }

        private void BindRemoveTrackFromPlaylistMenu()
        {
            // generate 'remove from playlist' sub menu
            mnuRemoveTrackFromCollection.DropDownItems.Clear();
            var selectedPlaylists = ShufflerApplication.GetCollectionsForTracks(GetSelectedLibraryTracks());
            foreach (var playlist in selectedPlaylists)
                mnuRemoveTrackFromCollection.DropDownItems.Add(playlist, null, mnuRemoveTrackFromPlaylist_Click);
            mnuRemoveTrackFromCollection.Visible = mnuRemoveTrackFromCollection.DropDownItems.Count > 0;
        }

        /// <summary>
        ///     Handles the Click event of the mnuAddTrackToPlaylist control.
        /// </summary>
        private void mnuAddTrackToPlaylist_Click(object sender, EventArgs e)
        {
            var menu = sender as ToolStripMenuItem;
            if (menu == null) return;

            var playlist = menu.Text;
            ShufflerApplication.AddTracksToCollection(playlist, GetSelectedLibraryTracks());
        }

        /// <summary>
        ///     Handles the Click event of the mnuAddNewPlaylist control.
        /// </summary>
        private void mnuAddNewPlaylist_Click(object sender, EventArgs e)
        {
            var tracks = GetSelectedLibraryTracks();
            var form = new FrmAddPlaylist
            {
                Application = ShufflerApplication,
                Tracks = tracks
            };
            var result = form.ShowDialog();
            if (result == DialogResult.OK) BindData();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRemoveTrackFromPlaylist control.
        /// </summary>
        private void mnuRemoveTrackFromPlaylist_Click(object sender, EventArgs e)
        {
            var menu = sender as ToolStripMenuItem;
            if (menu == null) return;

            var playlist = menu.Text;
            ShufflerApplication.RemoveTracksFromCollection(playlist, GetSelectedLibraryTracks());
        }

        /// <summary>
        ///     Handles the Click event of the mnuPlay control.
        /// </summary>
        private void mnuPlay_Click(object sender, EventArgs e)
        {
            var trackModel = GetSelectedTracks().FirstOrDefault();
            if (trackModel == null) return;
            ForcePlayTrack(trackModel);
        }

        private void SaveWorkingPlaylist()
        {
            ShufflerApplication.SaveWorkingPlaylist(TrackModels.Select(x => x.Description).ToList());
        }

        public void LoadWorkingPlaylist()
        {
            var playlistFiles = ShufflerApplication.LoadWorkingPlaylist();
            StepTimer.Startup.Mark("working playlist file read and matched to tracks");
            if (playlistFiles.Count == 0)
                return;

            TrackModels = new List<TrackModel>();
            QueueFiles(playlistFiles);
        }

        private class TrackModel
        {
            private TrackModel(Track track, string trackRankDescription)
            {
                Description = track.Description;
                Filename = track.Filename;
                LengthFormatted = track.LengthFormatted;
                IsCurrent = false;
                Bpm = track.Bpm;
                Length = track.Length;
                TrackRankDescription = trackRankDescription;
                MixRankDescription = "";
                KeyRankDescription = "";
                Key = KeyHelper.GetDisplayKey(track.Key);
                Track = track;
            }

            public Track Track { get; }

            /// <summary>Which stems the track has ("", "Instrumental", "Split"); null until first shown.</summary>
            public string Stems { get; set; }

            public string Description { get; }

            public string Filename { get; }

            public string LengthFormatted { get; }

            public decimal Bpm { get; }

            public decimal Length { get; }

            public bool IsCurrent { get; set; }

            public string MixRankDescription { get; set; }

            public string TrackRankDescription { get; set; }

            public string Key { get; }

            public string KeyRankDescription { get; set; }

            public static IEnumerable<TrackModel> ToList(IEnumerable<Track> tracks, Func<Track, string> getRankDescription)
            {
                return tracks.Select(t => new TrackModel(t, getRankDescription(t))).ToList();
            }
        }

        private delegate void ForcePlayTrackHandler(TrackModel trackModel);
    }
}