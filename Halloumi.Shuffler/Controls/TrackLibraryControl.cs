using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Halloumi.Common.Helpers;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.BassPlayer;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioLibrary;
using Halloumi.Shuffler.AudioLibrary.Helpers;
using Halloumi.Shuffler.AudioLibrary.Models;
using Halloumi.Shuffler.AudioLibrary.Samples;
using Halloumi.Shuffler.Forms;
using static Halloumi.Shuffler.AudioLibrary.Library;
using AE = Halloumi.Shuffler.AudioEngine;

namespace Halloumi.Shuffler.Controls
{
    /// <summary>
    /// </summary>
    public partial class TrackLibraryControl : UserControl
    {
        private readonly Font _font = new Font("Segoe UI", 9, GraphicsUnit.Point);

        private BackgroundWorker _calculateKeyWorker;
        private BackgroundWorker _reloadMetadataWorker;

        private bool _binding;

        private bool _neverBind = true;
        public EventHandler DisplayedTracksChanging;

        public EventHandler SelectedTracksChanged;

        public TrackLibraryControl()
        {
            InitializeComponent();

            DisplayedTracks = new List<Track>();
            AvailableTracks = new List<Track>();

            MinBpm = 0;
            MaxBpm = 1000;
            grdTracks.VirtualMode = true;

            txtMinBPM.TextChanged += txtMinBPM_TextChanged;
            txtMaxBPM.TextChanged += txtMaxBPM_TextChanged;

            grdArtist.RowEnter += grdArtist_RowEnter;
            grdGenre.RowEnter += grdGenre_RowEnter;
            grdTracks.CellDoubleClick += grdTracks_CellDoubleClick;
            grdTracks.SelectionChanged += grdTracks_SelectionChanged;
            grdTracks.CellFormatting += grdTracks_CellFormatting;

            lstAlbum.SelectedIndexChanged += lstAlbum_SelectedIndexChanged;
            lstAlbum.MouseClick += lstAlbum_MouseClick;
            mnuOpenFileLocation.Click += mnuOpenFileLocation_Click;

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

            mnuRenameGenre.Click += mnuRenameGenre_Click;
            mnuUpdateGenre.Click += mnuUpdateGenre_Click;
            mnuRenameAlbum.Click += mnuRenameAlbum_Click;
            mnuUpdateAlbum.Click += mnuUpdateAlbum_Click;
            mnuRenameArtist.Click += mnuRenameArtist_Click;
            mnuUpdateArtist.Click += mnuUpdateArtist_Click;
            mnuUpdateAlbumArtist.Click += mnuUpdateAlbumArtist_Click;
            mnuUpdateTrackDetails.Click += mnuUpdateTrackDetails_Click;
            mnuUpdateAudio.Click += mnuUpdateAudio_Click;
            mnuUpdateShufflerDetails.Click += mnuUpdateShufflerDetails_Click;
            mnuRemoveShufflerDetails.Click += mnuRemoveShufflerDetails_Click;
            btnUnshuffledRoulette.Click += btnUnshuffledRoulette_Click;

            mnuQueue.Click += mnuQueue_Click;
            mnuPlay.Click += mnuPlay_Click;
            mnuTrack.Opening += mnuTrack_Opening;

            backgroundWorker.DoWork += backgroundWorker_DoWork;
            backgroundWorker.RunWorkerCompleted += backgroundWorker_RunWorkerCompleted;

            _calculateKeyWorker = new BackgroundWorker();
            _calculateKeyWorker.DoWork += CalculateKey_DoWork;
            _calculateKeyWorker.RunWorkerCompleted += CalculateKey_RunWorkerCompleted;

            _reloadMetadataWorker = new BackgroundWorker();
            _reloadMetadataWorker.DoWork += ReloadMetadata_DoWork;
            _reloadMetadataWorker.RunWorkerCompleted += ReloadMetadata_RunWorkerCompleted;

            lstAlbum.Scroll += lstAlbum_Scroll;
            txtSearch.KeyPress += txtSearch_KeyPress;
            txtSearch.TextChanged += txtSearch_TextChanged;
            cmbCollection.SelectedIndexChanged += CmbCollectionSelectedIndexChanged;
            cmbExcludedCollection.SelectedIndexChanged += CmbExcludedCollectionSelectedIndexChanged;
            cmbShufflerFilter.SelectedIndexChanged += cmbShufflerFilter_SelectedIndexChanged;
            cmbQueued.SelectedIndexChanged += cmbQueued_SelectedIndexChanged;
            cmbTrackRankFilter.SelectedIndexChanged += cmbTrackRankFilter_SelectedIndexChanged;

            grdTracks.SortOrderChanged += grdTracks_SortOrderChanged;
            grdTracks.CellValueNeeded += grdTracks_CellValueNeeded;            grdTracks.SortColumnIndex = -1;

            lstAlbum.BackColor = grdArtist.StateNormal.Background.Color1;
            lstAlbum.ForeColor = grdArtist.ForeColor;

            var defaults = TrackFilter.Default();
            CollectionFilter = defaults.Collection;
            ExcludeCollectionFilter = defaults.ExcludeCollection;
            SearchFilter = defaults.SearchText;
            ShufflerFilter = defaults.ShufflerFilter;
            TrackRankFilter = defaults.TrackRankFilter;

            grdTracks.DefaultCellStyle.Font = _font;

            SetShufflerFilter();
            SetTrackRankFilter();
        }

        public TrackFilter Filter { get; } = TrackFilter.Default();

        private string SearchFilter
        {
            get => Filter.SearchText;
            set => Filter.SearchText = value;
        }

        public string CollectionFilter
        {
            get => Filter.Collection;
            set => Filter.Collection = value;
        }

        public string ExcludeCollectionFilter
        {
            get => Filter.ExcludeCollection;
            set => Filter.ExcludeCollection = value;
        }

        private Library.ShufflerFilter ShufflerFilter
        {
            get => Filter.ShufflerFilter;
            set => Filter.ShufflerFilter = value;
        }

        private Library.TrackRankFilter TrackRankFilter
        {
            get => Filter.TrackRankFilter;
            set => Filter.TrackRankFilter = value;
        }

        private int MinBpm
        {
            get => Filter.MinBpm;
            set => Filter.MinBpm = value;
        }

        private int MaxBpm
        {
            get => Filter.MaxBpm;
            set => Filter.MaxBpm = value;
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public SamplerControl SamplerControl { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ShufflerApplication ShufflerApplication { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<Track> DisplayedTracks { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<Track> AvailableTracks { get; set; }

        /// <summary>
        ///     Gets the playlist control.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public PlaylistControl PlaylistControl { get; set; }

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
            get => !splLibraryMixable.Panel2Collapsed;
            set
            {
                splLibraryMixable.Panel2Collapsed = !value;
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

        private List<TrackModel> TrackModels { get; set; }

        /// <summary>
        ///     Handles the Click event of the mnuRank control.
        /// </summary>
        private void mnuRank_Click(object sender, EventArgs e)
        {
            var dropDownItem = sender as ToolStripDropDownItem;
            if (dropDownItem == null) return;

            var mixRankDescription = dropDownItem.Text;
            var mixRank = ShufflerApplication.GetMixRankFromDescription(mixRankDescription);

            var tracks = GetSelectedTracks();
            ShufflerApplication.SetTrackRank(tracks, (int) mixRank);

            DebugHelper.WriteLine("mnuRank");
            BindData();
        }

        /// <summary>
        ///     Determines whether the library is currently updating.
        /// </summary>
        /// <returns>True if the library is updating; otherwise, false.</returns>
        public bool IsLibraryUpdating()
        {
            return backgroundWorker.IsBusy;
        }

        /// <summary>
        ///     Cancels the library import.
        /// </summary>
        public void CancelLibraryImport()
        {
            ShufflerApplication.CancelLibraryImport();
        }

        /// <summary>
        ///     Imports the library.
        /// </summary>
        public void ImportLibrary()
        {
            if (backgroundWorker.IsBusy) return;

            backgroundWorker.RunWorkerAsync();
        }

        private void mnuCalculateKey_Click(object sender, EventArgs e)
        {
            if (_calculateKeyWorker.IsBusy) return;
            var tracks = GetSelectedTracks();
            Cursor = Cursors.WaitCursor;
            _calculateKeyWorker.RunWorkerAsync(tracks);
        }

        private void CalculateKey_DoWork(object sender, DoWorkEventArgs e)
        {
            var tracks = (List<Track>)e.Argument;
            foreach (var track in tracks)
            {
                try
                {
                    ShufflerApplication.CalculateKeyForTrack(track.Filename);
                }
                catch
                {
                    // ignored
                }
            }
            DebugHelper.WriteLine("CalcKey");
        }

        private void CalculateKey_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            Cursor = Cursors.Default;
        }

        private void mnuReloadMetadata_Click(object sender, EventArgs e)
        {
            if (_reloadMetadataWorker.IsBusy) return;
            var tracks = GetSelectedTracks();
            Cursor = Cursors.WaitCursor;
            _reloadMetadataWorker.RunWorkerAsync(tracks);
        }

        private void ReloadMetadata_DoWork(object sender, DoWorkEventArgs e)
        {
            var tracks = (List<Track>)e.Argument;
            foreach (var track in tracks)
            {
                try
                {
                    ShufflerApplication.LoadTrack(track.Filename);
                }
                catch
                {
                    // ignored
                }
            }
            DebugHelper.WriteLine("ReloadMeta");
        }

        private void ReloadMetadata_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            Cursor = Cursors.Default;
            BindData(false, false, false);
        }

        private void mnuEditSamples_Click(object sender, EventArgs e)
        {
            EditSamples();
        }

        public void Initialize()
        {
            trackDetails.ShufflerApplication = ShufflerApplication;
            trackDetails.MixableTracksToggleRequested += (s, e) =>
            {
                ShowMixableTracks = splLibraryMixable.Panel2Collapsed;
                MixableTracksToggled?.Invoke(this, EventArgs.Empty);
            };

            mixableTracks.PlaylistControl = PlaylistControl;
            mixableTracks.Initialize(ShufflerApplication, this);

            trackDetails.DisplayTrackDetails(null);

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
            grdTracks.InvalidateColumn(colStems.Index);
        }

        private void Application_OnTrackMetadataChanged(object sender, TrackMetadataChangedEventArgs e)
        {
            if (InvokeRequired)
                BeginInvoke(new MethodInvoker(() => BindData(false, false, false)));
            else
                BindData(false, false, false);
        }

        private List<Track> GetAvailableTracks()
        {
            DebugHelper.WriteLine("AVAILABLE TRACS");
            var filter = new TrackFilter
            {
                Collection        = CollectionFilter,
                ExcludeCollection = ExcludeCollectionFilter,
                ShufflerFilter    = ShufflerFilter,
                TrackRankFilter   = TrackRankFilter
            };
            return ShufflerApplication.GetTracks(filter);
        }

        private List<Track> GetDisplayedTracks()
        {
            DebugHelper.WriteLine("DISPLAYED TRACS");
            var filter = new TrackFilter
            {
                Genres            = GetSelectedGenres(),
                Artists           = GetSelectedArtists(),
                Albums            = GetSelectedAlbums(),
                SearchText        = SearchFilter,
                Collection        = CollectionFilter,
                ExcludeCollection = ExcludeCollectionFilter,
                ShufflerFilter    = ShufflerFilter,
                MinBpm            = MinBpm,
                MaxBpm            = MaxBpm,
                TrackRankFilter   = TrackRankFilter,
                Queued            = GetQueuedFilter()
            };

            var sort = BuildTrackSort();
            var playlist = PlaylistControl?.GetTracks();

            return ShufflerApplication.GetTracks(filter, sort, playlist);
        }

        /// <summary>
        ///     Binds the data.
        /// </summary>
        /// <param name="bindGenres">If set to true, binds the genres.</param>
        /// <param name="bindArtists">If set to true, binds the artists.</param>
        /// <param name="bindAlbums">If set to true, binds the albums.</param>
        /// <param name="bindTracks">If set to true, binds the tracks.</param>
        private void BindData(bool bindGenres = true, bool bindArtists = true, bool bindAlbums = true,
            bool bindTracks = true)
        {
            if (_binding || _neverBind) return;

            DebugHelper.WriteLine("BIND LIBRARY");

            var selectedGenres = GetSelectedGenres();
            var selectedArtists = GetSelectedArtists();
            var selectedAlbums = GetSelectedAlbums();

            if (bindTracks) BindCollections();
            if (bindTracks) BindExcludedCollections();

            AvailableTracks = GetAvailableTracks();
            DisplayedTracks = GetDisplayedTracks();
            ShufflerApplication.SetMixLibraryAvailableTracks(AvailableTracks);

            if (bindGenres)
            {
                var genres = ShufflerApplication.GetGenresFromTracks(AvailableTracks);
                BindGenres(selectedGenres, genres);
            }

            if (bindArtists)
            {
                var artists = ShufflerApplication.GetAlbumArtistsFromTracks(DisplayedTracks);
                BindArtists(selectedArtists, artists);
            }

            if (bindAlbums)
            {
                var albums = ShufflerApplication.GetAlbumsFromTracks(DisplayedTracks);
                BindAlbums(selectedAlbums, albums);
            }

            if (bindTracks)
            {
                BindTracks(AvailableTracks, DisplayedTracks);
                SaveSettings();
            }

            DebugHelper.WriteLine("END BIND LIBRARY");
        }

        /// <summary>
        ///     Binds the play-lists.
        /// </summary>
        private void BindCollections()
        {
            if (_neverBind) return;
            _binding = true;

            var selectedPlaylist = CollectionFilter;
            if (cmbCollection.SelectedItem != null) selectedPlaylist = cmbCollection.SelectedItem.ToString();

            cmbCollection.Items.Clear();
            cmbCollection.Items.Add("");
            foreach (var playlist in CollectionHelper.GetAllCollections())
                cmbCollection.Items.Add(playlist);

            var index = cmbCollection.FindString(selectedPlaylist);
            if (index != -1) cmbCollection.SelectedIndex = index;

            _binding = false;
        }

        /// <summary>
        ///     Binds the excluded play-lists.
        /// </summary>
        private void BindExcludedCollections()
        {
            if (_neverBind) return;
            _binding = true;

            var selectedExcludedPlaylist = ExcludeCollectionFilter;
            if (cmbExcludedCollection.SelectedItem != null)
                selectedExcludedPlaylist = cmbExcludedCollection.SelectedItem.ToString();

            cmbExcludedCollection.Items.Clear();
            cmbExcludedCollection.Items.Add("");
            foreach (var excludedExcludedPlaylist in CollectionHelper.GetAllCollections())
                cmbExcludedCollection.Items.Add(excludedExcludedPlaylist);

            var index = cmbExcludedCollection.FindString(selectedExcludedPlaylist);
            if (index != -1) cmbExcludedCollection.SelectedIndex = index;

            _binding = false;
        }

        /// <summary>
        ///     Binds the genres.
        /// </summary>
        /// <param name="selectedGenres">The selected genres.</param>
        /// <param name="genres">The genres.</param>
        private void BindGenres(List<string> selectedGenres, IList<Genre> genres)
        {
            if (_neverBind) return;
            _binding = true;

            genres.Insert(0, new Genre("(All)"));

            grdGenre.DataSource = genres;
            SetSelectedGenres(selectedGenres);

            _binding = false;
        }

        internal void InitialBind()
        {
            _neverBind = false;
            BindData();
        }

        /// <summary>
        ///     Binds the artists.
        /// </summary>
        /// <param name="selectedArtists">The selected artists.</param>
        /// <param name="artists">The artists.</param>
        private void BindArtists(List<string> selectedArtists, IList<Artist> artists)
        {
            if (_neverBind) return;
            _binding = true;

            artists.Insert(0, new Artist("(All)"));

            grdArtist.DataSource = artists;
            SetSelectedArtists(selectedArtists);

            _binding = false;
        }

        /// <summary>
        ///     Binds the albums.
        /// </summary>
        /// <param name="selectedAlbums">The selected albums.</param>
        /// <param name="albums">The albums.</param>
        private void BindAlbums(ICollection<string> selectedAlbums, List<Album> albums)
        {
            if (_neverBind) return;
            _binding = true;

            var items = new List<ListViewItem>();
            foreach (var album in albums)
            {
                if (album.Name == "(All)" || album.Name == "(None)" || album.Name == "") continue;
                var item = new ListViewItem(album.Name) {Tag = album};
                item.SubItems.Add(album.AlbumArtist);
                items.Add(item);
            }

            lstAlbum.BeginUpdate();
            lstAlbum.Items.Clear();
            lstAlbum.Items.AddRange(items.ToArray());
            SetSelectedAlbums(selectedAlbums);
            lstAlbum.EndUpdate();

            LoadVisibleAlbumCovers();

            _binding = false;
        }

        /// <summary>
        ///     Binds the tracks.
        /// </summary>
        private void BindTracks(IReadOnlyCollection<Track> availableTracks, IReadOnlyCollection<Track> displayedTracks)
        {
            if (_neverBind) return;
            _binding = true;

            DisplayedTracksChanging?.Invoke(this, EventArgs.Empty);

            grdTracks.SaveSelectedRows();

            var trackModels = displayedTracks
                .Take(2000)
                .Select(t => new TrackModel(t))
                .ToList();

            // Sorting is handled by ShufflerApplication.GetTracks — the displayedTracks list
            // is already in the correct order when it arrives here.
            //
            // Pre-populate InCount/OutCount when sorted by those columns so that
            // grdTracks_CellValueNeeded doesn't call MixLibrary a second time per visible row
            // (ShufflerApplication already paid the cost to sort, so cache the result here).
            var sortPropertyName = grdTracks.SortedColumn?.DataPropertyName;
            if (sortPropertyName == "InCount")
                foreach (var m in trackModels.Where(m => m.InCount == -1))
                    m.InCount = ShufflerApplication.GetMixInCount(m.Track);
            if (sortPropertyName == "OutCount")
                foreach (var m in trackModels.Where(m => m.OutCount == -1))
                    m.OutCount = ShufflerApplication.GetMixOutCount(m.Track);

            TrackModels = trackModels;

            if (trackModels.Count != grdTracks.RowCount)
            {
                grdTracks.RowCount = 0;
                grdTracks.RowCount = trackModels.Count;
            }

            grdTracks.RestoreSelectedRows();
            grdTracks.InvalidateDisplayedRows();

            SetToolStripLabel(ShufflerApplication.GetLibraryTrackCount(), availableTracks.Count, displayedTracks.Count);

            _binding = false;

            TrackSelectionChanged();
        }

        private void grdTracks_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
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
                e.Value = trackModel.Album;
            }
            else if (e.ColumnIndex == 2)
            {
                e.Value = trackModel.Genre;
            }
            else if (e.ColumnIndex == 3)
            {
                e.Value = trackModel.LengthFormatted;
            }
            else if (e.ColumnIndex == 4)
            {
                e.Value = trackModel.StartBpm;
            }
            else if (e.ColumnIndex == 5)
            {
                e.Value = trackModel.Bpm;
            }
            else if (e.ColumnIndex == 6)
            {
                e.Value = trackModel.TrackNumberFormatted;
            }
            else if (e.ColumnIndex == 7)
            {
                if (trackModel.InCount == -1)
                    trackModel.InCount = ShufflerApplication.GetMixInCount(trackModel.Track);
                e.Value = trackModel.InCount;
            }

            else if (e.ColumnIndex == 8)
            {
                if (trackModel.OutCount == -1)
                    trackModel.OutCount = ShufflerApplication.GetMixOutCount(trackModel.Track);
                e.Value = trackModel.OutCount;
            }
            else if (e.ColumnIndex == 10)
            {
                e.Value = trackModel.RankDescription;
            }
            else if (e.ColumnIndex == 11)
            {
                e.Value = KeyHelper.GetDisplayKey(trackModel.Key);
            }
            else if (e.ColumnIndex == 12)
            {
                e.Value = trackModel.Bitrate;
            }
            else if (e.ColumnIndex == 13)
            {
                e.Value = trackModel.DateShuffledFormatted;
            }
            else if (e.ColumnIndex == 14)
            {
                if (trackModel.Stems == null)
                    trackModel.Stems = ShufflerApplication.GetStemsDescription(trackModel.Track);
                e.Value = trackModel.Stems;
            }
        }

        /// <summary>
        ///     Handles the CellFormatting event of the grdTracks control.
        /// </summary>
        private void grdTracks_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            var trackModel = GetTrackModelByIndex(e.RowIndex);
            if (trackModel == null) return;
            if (e.CellStyle == null) return;

            if (ShufflerFilter == Library.ShufflerFilter.ShufflerTracks &&
                (trackModel.InCount == 0 || trackModel.OutCount == 0))
            {
                if (!e.CellStyle.Font.Italic) e.CellStyle.Font = FontHelper.ItalicizeFont(_font);
            }
            else
            {
                if (e.CellStyle.Font.Italic) e.CellStyle.Font = _font;
            }
        }

        /// <summary>
        ///     Sets the selected genres.
        /// </summary>
        /// <param name="selectedGenres">The selected genres.</param>
        private void SetSelectedGenres(List<string> selectedGenres)
        {
            // select selected artist
            DataGridViewRow firstRow = null;
            foreach (DataGridViewRow row in grdGenre.Rows)
                if (selectedGenres.Contains(row.Cells[0].Value.ToString()))
                {
                    row.Selected = true;
                    if (firstRow == null) firstRow = row;
                }
                else
                {
                    row.Selected = false;
                }
            if (firstRow != null) grdGenre.FirstDisplayedScrollingRowIndex = firstRow.Index;
            else if (grdGenre.Rows.Count > 0) grdGenre.Rows[0].Selected = true;
        }

        /// <summary>
        ///     Sets the selected artists.
        /// </summary>
        /// <param name="selectedArtists">The selected artists.</param>
        private void SetSelectedArtists(List<string> selectedArtists)
        {
            // select selected artist
            DataGridViewRow firstRow = null;
            foreach (DataGridViewRow row in grdArtist.Rows)
                if (selectedArtists.Contains(row.Cells[0].Value.ToString()))
                {
                    row.Selected = true;
                    if (firstRow == null) firstRow = row;
                }
                else
                {
                    row.Selected = false;
                }
            if (firstRow != null) grdArtist.FirstDisplayedScrollingRowIndex = firstRow.Index;
            else if (grdArtist.Rows.Count > 0) grdArtist.Rows[0].Selected = true;
        }

        /// <summary>
        ///     Sets the selected albums.
        /// </summary>
        /// <param name="selectedAlbums">The selected albums.</param>
        private void SetSelectedAlbums(ICollection<string> selectedAlbums)
        {
            // select selected album
            ListViewItem firstItem = null;
            foreach (var item in lstAlbum.Items.Cast<ListViewItem>().Where(item => selectedAlbums.Contains(item.Text)))
            {
                item.Selected = true;
                if (firstItem == null) firstItem = item;
            }
            firstItem?.EnsureVisible();
        }

        /// <summary>
        ///     Gets the selected genre.
        /// </summary>
        /// <returns>The selected genre</returns>
        private string GetSelectedGenre()
        {
            return grdGenre.SelectedRows.Count == 0 ? "" : grdGenre.SelectedRows[0].Cells[0].Value.ToString();
        }

        /// <summary>
        ///     Gets the selected genres.
        /// </summary>
        /// <returns>The selected genres.</returns>
        private List<string> GetSelectedGenres()
        {
            return (from DataGridViewRow row in grdGenre.SelectedRows select row.Cells[0].Value.ToString()).ToList();
        }

        /// <summary>
        ///     Gets the selected artist.
        /// </summary>
        /// <returns>The selected artist.</returns>
        private string GetSelectedArtist()
        {
            return grdArtist.SelectedRows.Count == 0 ? "" : grdArtist.SelectedRows[0].Cells[0].Value.ToString();
        }

        /// <summary>
        ///     Gets the selected artists.
        /// </summary>
        /// <returns></returns>
        private List<string> GetSelectedArtists()
        {
            return (from DataGridViewRow row in grdArtist.SelectedRows select row.Cells[0].Value.ToString()).ToList();
        }

        /// <summary>
        ///     Gets the selected album.
        /// </summary>
        /// <returns>The selected album</returns>
        private string GetSelectedAlbum()
        {
            // select selected album
            foreach (var item in lstAlbum.Items.Cast<ListViewItem>().Where(item => item.Selected))
                return item.Text;
            return "";
        }

        /// <summary>
        ///     Gets the selected albums.
        /// </summary>
        /// <returns>The selected albums</returns>
        private List<string> GetSelectedAlbums()
        {
            // select selected album
            return (from ListViewItem item in lstAlbum.Items where item.Selected select item.Text).ToList();
        }

        /// <summary>
        ///     Gets the selected track.
        /// </summary>
        /// <returns>The selected track</returns>
        public Track GetSelectedTrack()
        {
            var tracks = GetSelectedTracks();
            return tracks.Count == 0 ? null : tracks[0];
        }

        /// <summary>
        ///     Gets the selected tracks.
        /// </summary>
        /// <returns>The selected tracks</returns>
        private List<Track> GetSelectedTracks()
        {
            var tracks = new List<Track>();

            foreach (var index in grdTracks.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Index)
                .OrderBy(i => i))
            {
                var track = GetTrackByIndex(index);
                if (track != null) tracks.Add(track);
            }

            return tracks;
        }

        /// <summary>
        ///     Gets the index of the track model by.
        /// </summary>
        /// <param name="index">The index.</param>
        /// <returns></returns>
        private TrackModel GetTrackModelByIndex(int index)
        {
            if (TrackModels == null) return null;
            if (index < 0 || index >= TrackModels.Count) return null;
            return TrackModels[index];
        }

        /// <summary>
        ///     Gets a track by its index
        /// </summary>
        /// <param name="index">The index.</param>
        /// <returns>The track at the index</returns>
        private Track GetTrackByIndex(int index)
        {
            var trackModel = GetTrackModelByIndex(index);
            if (trackModel == null) return null;
            var track = ShufflerApplication.GetTrackByFilename(trackModel.Filename) ??
                        ShufflerApplication.GetTracksByDescription(trackModel.Description).FirstOrDefault();

            return track;
        }

        /// <summary>
        ///     Gets the selected playlist.
        /// </summary>
        /// <returns>The selected playlist, or null if there isn't one</returns>
        private string GetSelectedPlaylist()
        {
            var selectedPlaylist = "";
            if (cmbCollection.SelectedItem != null) selectedPlaylist = cmbCollection.SelectedItem.ToString();

            return selectedPlaylist;
        }

        /// <summary>
        ///     Loads the images for the albums currently visible in the album list.
        /// </summary>
        private void LoadVisibleAlbumCovers()
        {
            var firstTile = lstAlbum.GetFirstDisplayedTile();
            if (firstTile == null) return;

            var tileSize = lstAlbum.LargeImageList.ImageSize.Width + 50;
            var imageCount = (lstAlbum.Width / tileSize + 1) * (lstAlbum.Height / tileSize + 1) * 3;
            if (imageCount < 20) imageCount = 20;

            var startIndex = firstTile.Index;
            var endIndex = startIndex + imageCount;
            if (endIndex > lstAlbum.Items.Count) endIndex = lstAlbum.Items.Count;

            var itemCount = lstAlbum.Items.Count;
            for (var i = startIndex; i < endIndex; i++)
            {
                if (itemCount != lstAlbum.Items.Count) break;

                var item = lstAlbum.Items[i];
                if (item.ImageKey != "") continue;

                var album = item.Tag as Album;
                if (album == null) continue;

                if (!imlAlbumArt.Images.ContainsKey(album.Name))
                {
                    var image = ShufflerApplication.GetAlbumCover(album.Name, AvailableTracks);
                    if (image == null) continue;

                    using (var graphics = Graphics.FromImage(image))
                    {
                        graphics.DrawRectangle(Pens.Gray, 0, 0, image.Width - 1, image.Height - 1);
                    }

                    imlAlbumArt.Images.Add(album.Name, image);
                }
                item.ImageKey = album.Name;
            }
        }

        /// <summary>
        ///     Opens the file location of the selected track
        /// </summary>
        private void OpenFileLocation()
        {
            var track = GetSelectedTrack();
            var directoryName = Path.GetDirectoryName(track?.Filename);
            if (directoryName != null) Process.Start(directoryName);
        }

        /// <summary>
        ///     Renames the selected genre.
        /// </summary>
        private void RenameGenre()
        {
            var genre = GetSelectedGenre();
            ChooseValue("Rename Genre", ShufflerApplication.GetAllGenres(), genre,
                value => ShufflerApplication.RenameGenre(genre, value));
        }

        /// <summary>
        ///     Asks for a new artist, album or genre name from the existing ones, applies it, then refreshes the library.
        /// </summary>
        private void ChooseValue(string title, object names, string initialName, Action<string> apply,
            bool rebindFilters = true)
        {
            var form = new FrmChooseValue
            {
                Text = title,
                Items = names,
                ItemDisplayMember = "Name",
                ItemValueMember = "Name",
                InitialText = initialName,
                Apply = f => apply(f.SelectedText)
            };
            if (form.ShowDialog() == DialogResult.OK) BindData(rebindFilters);
        }

        /// <summary>
        ///     Updates the selected genre.
        /// </summary>
        private void UpdateGenre()
        {
            var tracks = GetSelectedTracks();
            if (tracks.Count == 0) return;

            ChooseValue("Update Genre", ShufflerApplication.GetAllGenres(), tracks[0].Genre,
                value => ShufflerApplication.UpdateGenre(tracks, value));
        }

        /// <summary>
        ///     Renames the selected album.
        /// </summary>
        private void RenameAlbum()
        {
            var album = GetSelectedAlbum();
            ChooseValue("Rename Album", ShufflerApplication.GetAllAlbums(), album,
                value => ShufflerApplication.RenameAlbum(album, value));
        }

        /// <summary>
        ///     Updates the album of the selected tracks
        /// </summary>
        private void UpdateAlbum()
        {
            var tracks = GetSelectedTracks();
            if (tracks.Count == 0) return;

            ChooseValue("Update Album", ShufflerApplication.GetAllAlbums(), tracks[0].Album,
                value => ShufflerApplication.UpdateAlbum(tracks, value));
        }

        /// <summary>
        ///     Updates the album artist of the selected tracks
        /// </summary>
        private void UpdateAlbumArtist()
        {
            var album = GetSelectedAlbum();
            if (string.IsNullOrEmpty(album)) return;

            var albumTracks = ShufflerApplication.GetAllTracksForAlbum(album);
            var albumArtist = albumTracks.Count > 0 ? albumTracks[0].AlbumArtist : "";
            ChooseValue("Update Album Artist", ShufflerApplication.GetAllArtists(), albumArtist,
                value => ShufflerApplication.UpdateAlbumArtist(album, value));
        }

        /// <summary>
        ///     Updates the artist of the selected tracks
        /// </summary>
        private void UpdateArtist()
        {
            var tracks = GetSelectedTracks();
            if (tracks.Count == 0) return;

            ChooseValue("Update Artist", ShufflerApplication.GetAllArtists(), tracks[0].Artist,
                value => ShufflerApplication.UpdateArtist(tracks, value));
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

        private string _initialFolder = string.Empty;
        private void UpdateTrackAudio()
        {
            var track = GetSelectedTrack();
            if (track == null) return;

            // Create the OpenFileDialog and set its properties
            using (var openFileDialog = new OpenFileDialog
            {
                Filter = "MP3 files (*.mp3)|*.mp3",
                Title = "Select an MP3 file",
                InitialDirectory = !string.IsNullOrEmpty(_initialFolder) && System.IO.Directory.Exists(_initialFolder)
                    ? _initialFolder
                    : string.Empty
            })
            {
                if (openFileDialog.ShowDialog() != DialogResult.OK) return;

                // Get the selected file path
                string selectedFilePath = openFileDialog.FileName;

                // Ensure the selected file is an MP3 file
                if (!selectedFilePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("The selected file must be an MP3 file.", "Invalid File", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // Extract filenames (without paths) for the confirmation dialog
                string sourceFileName = System.IO.Path.GetFileName(selectedFilePath);
                string destinationFileName = System.IO.Path.GetFileName(track.Filename);

                // Show confirmation dialog
                DialogResult result = MessageBox.Show(
                    $"Are you sure you want to copy the audio from '{sourceFileName}' to '{destinationFileName}'?",
                    "Confirm File Copy",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result != DialogResult.Yes) return;

                // Update the last selected folder in settings
                _initialFolder = System.IO.Path.GetDirectoryName(selectedFilePath);

                Cursor = Cursors.WaitCursor;
                Application.DoEvents();

                try
                {
                    ShufflerApplication.CopyAudioFromAnotherTrack(track, selectedFilePath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"An error occurred while copying the audio file: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    Cursor = Cursors.Default;
                    Application.DoEvents();
                }

                BindData(false, false, false);
            }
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

        private void btnUnshuffledRoulette_Click(object sender, EventArgs e)
        {
            var filter = new TrackFilter
            {
                Collection = CollectionFilter,
                ExcludeCollection = ExcludeCollectionFilter,
                ShufflerFilter = Library.ShufflerFilter.NonShufflerTracks
            };
            var unshuffled = ShufflerApplication.GetTracks(filter);
            if (unshuffled == null || unshuffled.Count == 0) return;
            var track = unshuffled[new Random().Next(unshuffled.Count)];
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
        ///     Edits the samples for the selected track
        /// </summary>
        private void EditSamples()
        {
            if (GetSelectedTrack() == null) return;

            var form = new FrmEditTrackSamples
            {
                Application = ShufflerApplication,
                BassPlayer = ShufflerApplication.BassPlayer,
                Filename = GetSelectedTrack().Filename,
                TrackSampleLibrary = ShufflerApplication.TrackSampleLibrary,
                Library = ShufflerApplication.Library
            };

            form.ShowDialog();
        }

        /// <summary>
        ///     Shows the Rename Artist screen.
        /// </summary>
        private void RenameArtist()
        {
            var artist = GetSelectedArtist();
            ChooseValue("Rename Artist", ShufflerApplication.GetAllArtists(), artist,
                value => ShufflerApplication.RenameArtist(artist, value), false);
        }

        /// <summary>
        ///     Sets the search filter and performs a search
        /// </summary>
        private void Search()
        {
            if (SearchFilter == txtSearch.Text.Trim()) return;
            if (txtSearch.Text.Trim().Length <= 2 && txtSearch.Text.Trim().Length != 0) return;

            SearchFilter = txtSearch.Text.Trim();
            DebugHelper.WriteLine("Search");
            BindData();
        }

        private void SetToolStripLabel(int libraryCount, int availableCount, int displayedCount)
        {
            if (ToolStripLabel == null) return;

            var text =
                $"{availableCount} tracks in collection.";

            ToolStripLabel.Text = text;
        }

        /// <summary>
        ///     Loads the settings.
        /// </summary>
        public void LoadUiSettings()
        {
            // the Genre / Artist / Album columns, the browsers' height and the Mixable Tracks panel are dragged to
            // suit the screen, and remembered. Until then: columns at 1/5, 1/5, 3/5 of the width.
            SplitterMemory.Remember(ShufflerApplication, splLeftRight, "Library.Columns", 0.4);
            SplitterMemory.Remember(ShufflerApplication, splLeftMiddle, "Library.GenreArtist", 0.5);
            SplitterMemory.Remember(ShufflerApplication, splLibrary, "Library.Browsers", 0.42);
            SplitterMemory.Remember(ShufflerApplication, splLibraryMixable, "Library.MixableTracks", 0.77);

            try
            {
                var filename = UiSettingsFilename;
                // these settings used to be kept in the temp folder
                var oldFilename = Path.Combine(Path.GetTempPath(), "Halloumi.Shuffler.Library.xml");
                if (!File.Exists(filename) && File.Exists(oldFilename)) filename = oldFilename;
                if (!File.Exists(filename)) return;
                var settings = SerializationHelper<Settings>.FromXmlFile(filename);

                txtSearch.Text = settings.TxtSearchText;
                Filter.SearchText = settings.TxtSearchText;

                txtMinBPM.Text = settings.TxtMinBpmText;
                Filter.MinBpm = ConversionHelper.ToInt(settings.TxtMinBpmText, TrackFilter.Default().MinBpm);

                txtMaxBPM.Text = settings.TxtMaxBpmText;
                Filter.MaxBpm = ConversionHelper.ToInt(settings.TxtMaxBpmText, TrackFilter.Default().MaxBpm);

                cmbQueued.SelectedIndex = settings.CmbQueuedSelectedIndex;
                cmbShufflerFilter.SelectedIndex = settings.CmbShufflerFilterSelectedIndex;
                cmbTrackRankFilter.SelectedIndex = settings.CmbTrackRankFilterSelectedIndex;

                Filter.Collection = settings.Collection;
                Filter.ExcludeCollection = settings.ExcludedCollection;

                if (settings.SortColumnName != "")
                    for (var i = 0; i < grdTracks.Columns.Count; i++)
                    {
                        var column = grdTracks.Columns[i];
                        if (column.DataPropertyName != settings.SortColumnName) continue;
                        grdTracks.SetSortColumn(column.Index, settings.SortOrder);
                        break;
                    }

                DebugHelper.WriteLine("LoadUiSettings");
                BindData();
            }
            catch
            {
                // ignored
            }
        }

        /// <summary>
        ///     Saves the settings.
        /// </summary>
        public void SaveSettings()
        {
            var settings = new Settings
            {
                TxtSearchText = txtSearch.Text,
                TxtMinBpmText = txtMinBPM.Text,
                TxtMaxBpmText = txtMaxBPM.Text,
                CmbTrackRankFilterSelectedIndex = cmbTrackRankFilter.SelectedIndex,
                CmbShufflerFilterSelectedIndex = cmbShufflerFilter.SelectedIndex,
                CmbQueuedSelectedIndex = cmbQueued.SelectedIndex,
                SortColumnName = grdTracks.SortedColumn != null ? grdTracks.SortedColumn.DataPropertyName : "",
                SortOrder = grdTracks.SortOrder,
                Collection = cmbCollection.SelectedText,
                ExcludedCollection = cmbExcludedCollection.SelectedText
            };

            if (cmbCollection.SelectedIndex > 0)
                settings.Collection = cmbCollection.SelectedItem.ToString();

            settings.ExcludedCollection = "";
            if (cmbExcludedCollection.SelectedIndex > 0)
                settings.ExcludedCollection = cmbExcludedCollection.SelectedItem.ToString();

            SafeFile.ToXmlFile<Settings>(settings, UiSettingsFilename);
        }

        private static string UiSettingsFilename =>
            Path.Combine(ApplicationHelper.GetUserDataPath(), "Halloumi.Shuffler.LibraryView.xml");

        /// <summary>
        ///     Handles the RowEnter event of the grdGenre control.
        /// </summary>
        private void grdGenre_RowEnter(object sender, DataGridViewCellEventArgs e)
        {
            DebugHelper.WriteLine("GenreRowEnter");
            BindData(false);
        }

        /// <summary>
        ///     Handles the RowEnter event of the grdArtist control.
        /// </summary>
        private void grdArtist_RowEnter(object sender, DataGridViewCellEventArgs e)
        {
            DebugHelper.WriteLine("ArtistRowEnter");
            BindData(false, false);
        }

        /// <summary>
        ///     Handles the MouseClick event of the lstAlbum control.
        /// </summary>
        private void lstAlbum_MouseClick(object sender, MouseEventArgs e)
        {
            BindData(false, false, false);
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the lstAlbum control.
        /// </summary>
        private void lstAlbum_SelectedIndexChanged(object sender, EventArgs e)
        {
            DebugHelper.WriteLine("lstAlbumChange");
            BindData(false, false, false);
        }

        /// <summary>
        ///     Handles the Click event of the mnuOpenFileLocation control.
        /// </summary>
        private void mnuOpenFileLocation_Click(object sender, EventArgs e)
        {
            OpenFileLocation();
        }

        /// <summary>
        ///     Handles the DoWork event of the backgroundWorker control.
        /// </summary>
        private void backgroundWorker_DoWork(object sender, DoWorkEventArgs e)
        {
            ShufflerApplication.ImportAndCleanLibrary();
        }

        /// <summary>
        ///     Handles the RunWorkerCompleted event of the backgroundWorker control.
        /// </summary>
        private void backgroundWorker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            BindData();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRenameGenre control.
        /// </summary>
        private void mnuRenameGenre_Click(object sender, EventArgs e)
        {
            RenameGenre();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateGenre control.
        /// </summary>
        private void mnuUpdateGenre_Click(object sender, EventArgs e)
        {
            UpdateGenre();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRenameAlbum control.
        /// </summary>
        private void mnuRenameAlbum_Click(object sender, EventArgs e)
        {
            RenameAlbum();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateAlbum control.
        /// </summary>
        private void mnuUpdateAlbum_Click(object sender, EventArgs e)
        {
            UpdateAlbum();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateAlbumArtist control.
        /// </summary>
        private void mnuUpdateAlbumArtist_Click(object sender, EventArgs e)
        {
            UpdateAlbumArtist();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateArtist control.
        /// </summary>
        private void mnuUpdateArtist_Click(object sender, EventArgs e)
        {
            UpdateArtist();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRenameArtist control.
        /// </summary>
        private void mnuRenameArtist_Click(object sender, EventArgs e)
        {
            RenameArtist();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateTrackDetails control.
        /// </summary>
        public void mnuUpdateTrackDetails_Click(object sender, EventArgs e)
        {
            UpdateTrackDetails();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateAudio control.
        /// </summary>
        public void mnuUpdateAudio_Click(object sender, EventArgs e)
        {
            UpdateTrackAudio();
        }

        /// <summary>
        ///     Handles the Click event of the mnuUpdateShufflerDetails control.
        /// </summary>
        private void mnuUpdateShufflerDetails_Click(object sender, EventArgs e)
        {
            UpdateShufflerDetails();
        }

        /// <summary>
        ///     Handles the Click event of the mnuRemoveShufflerDetails control.
        /// </summary>
        private void mnuRemoveShufflerDetails_Click(object sender, EventArgs e)
        {
            var tracks = GetSelectedTracks();
            if (tracks.Count == 0) return;

            var message = $"Are you sure you wish to remove the shuffler details for these track(s)?";
            if (!MessageBoxHelper.Confirm(message)) return;

            foreach (var track in tracks)
                ShufflerApplication.RemoveShufflerDetails(track);

            BindData();
        }

        /// <summary>
        ///     Handles the Opening event of the mnuTrack control.
        /// </summary>
        private void mnuTrack_Opening(object sender, CancelEventArgs e)
        {
            mnuUpdateAlbum.Visible = GetSelectedTracks().Count > 1;
            mnuUpdateArtist.Visible = GetSelectedTracks().Count > 1;
            mnuUpdateGenre.Visible = GetSelectedTracks().Count > 1;
            mnuUpdateTrackDetails.Visible = GetSelectedTracks().Count == 1;
            mnuUpdateAudio.Visible = GetSelectedTracks().Count == 1;
            mnuUpdateShufflerDetails.Visible = GetSelectedTracks().Count == 1;
            mnuEditSamples.Visible = GetSelectedTracks().Count == 1;
            mnuAddToSampler.Visible = false;

            BeginInvoke(new MethodInvoker(delegate
            {
                BindRankMenu();
                BindRemoveTrackFromPlaylistMenu();
                BindAddTrackToPlaylistMenu();
            }));
        }

        /// <summary>
        ///     Binds the rank menu.
        /// </summary>
        private void BindRankMenu()
        {
            var currentMixRank = -1;
            if (GetSelectedTracks().Count == 1)
                currentMixRank = GetSelectedTrack().Rank;
            for (var i = 0; i < 6; i++)
            {
                mnuRank.DropDownItems[i].Text = ShufflerApplication.GetMixRankDescription(5 - i);
                ((ToolStripMenuItem) mnuRank.DropDownItems[i]).Checked = 5 - i == currentMixRank;
            }
        }

        /// <summary>
        ///     Binds the add track to playlist menu.
        /// </summary>
        private void BindAddTrackToPlaylistMenu()
        {
            var selectedTracks = GetSelectedTracks();
            var playlists = CollectionHelper.GetCollectionsTracksArentIn(selectedTracks);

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
            var selectedPlaylists = CollectionHelper.GetCollectionsForTracks(GetSelectedTracks());
            foreach (var playlist in selectedPlaylists)
                mnuRemoveTrackFromCollection.DropDownItems.Add(playlist, null, mnuRemoveTrackFromPlaylist_Click);
            mnuRemoveTrackFromCollection.Visible = mnuRemoveTrackFromCollection.DropDownItems.Count > 0;
        }

        /// <summary>
        ///     Handles the Scroll event of the lstAlbum control.
        /// </summary>
        private void lstAlbum_Scroll(object sender, EventArgs e)
        {
            var loadVisibleAlbumCovers = new LoadVisibleAlbumCoversHandler(LoadVisibleAlbumCovers);
            lstAlbum.BeginInvoke(loadVisibleAlbumCovers);
        }

        /// <summary>
        ///     Handles the Click event of the mnuAddTrackToPlaylist control.
        /// </summary>
        private void mnuAddTrackToPlaylist_Click(object sender, EventArgs e)
        {
            var menu = sender as ToolStripMenuItem;
            if (menu == null) return;

            var playlist = menu.Text;
            CollectionHelper.AddTracksToCollection(playlist, GetSelectedTracks());

            if (GetSelectedPlaylist() == null || GetSelectedPlaylist() != playlist) return;

            BindData();
        }

        /// <summary>
        ///     Handles the Click event of the mnuAddNewPlaylist control.
        /// </summary>
        private void mnuAddNewPlaylist_Click(object sender, EventArgs e)
        {
            var tracks = GetSelectedTracks();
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
            CollectionHelper.RemoveTracksFromCollection(menu.Text, GetSelectedTracks());

            if (GetSelectedPlaylist() == null || GetSelectedPlaylist() != menu.Text) return;
            BindData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbPlaylist control.
        /// </summary>
        private void CmbCollectionSelectedIndexChanged(object sender, EventArgs e)
        {
            if (cmbCollection.SelectedItem.ToString() == CollectionFilter) return;
            CollectionFilter = cmbCollection.SelectedItem.ToString();
            SearchFilter = "";
            BindData();

            SaveSettings();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbExcludedPlaylist control.
        /// </summary>
        private void CmbExcludedCollectionSelectedIndexChanged(object sender, EventArgs e)
        {
            if (cmbExcludedCollection.SelectedItem.ToString() == ExcludeCollectionFilter) return;
            ExcludeCollectionFilter = cmbExcludedCollection.SelectedItem.ToString();
            SearchFilter = "";
            DebugHelper.WriteLine("ExcPlaylistChaneg");
            BindData();

            SaveSettings();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbShufflerFilter control.
        /// </summary>
        private void cmbShufflerFilter_SelectedIndexChanged(object sender, EventArgs e)
        {
            SetShufflerFilter();
        }

        public void SetShufflerFilter(Library.ShufflerFilter filter) 
        {
            int comboIndex = 0;
            if (filter == ShufflerFilter.ShufflerTracks) comboIndex = 1;
            if (filter == ShufflerFilter.NonShufflerTracks) comboIndex = 2;
            if (filter == ShufflerFilter.None) comboIndex = 0;
            cmbShufflerFilter.SelectedIndex = comboIndex;
        }

        /// <summary>
        ///     Sets the shuffler filter.
        /// </summary>
        private void SetShufflerFilter()
        {
            var shufflerFilter = Library.ShufflerFilter.None;
            var comboIndex = cmbShufflerFilter.SelectedIndex;
            
            if (comboIndex == 1) shufflerFilter = Library.ShufflerFilter.ShufflerTracks;
            else if (comboIndex == 2) shufflerFilter = Library.ShufflerFilter.NonShufflerTracks;

            colTrackAlbum.Visible = shufflerFilter != Library.ShufflerFilter.ShufflerTracks;

            colTrackNumber.Visible = shufflerFilter != Library.ShufflerFilter.ShufflerTracks;
            colInCount.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;
            colOutCount.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;
            colTrackKey.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;

            colTrackStartBPM.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;
            colTrackEndBPM.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;
            colTrackRank.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;
            colDateShuffled.Visible = shufflerFilter == Library.ShufflerFilter.ShufflerTracks;

            colUnrankedCount.Visible = false;

            if (shufflerFilter == ShufflerFilter) return;
            ShufflerFilter = shufflerFilter;
            DebugHelper.WriteLine("setShufflerFilter");
            BindData();
        }

        /// <summary>
        ///     Maps the cmbQueued combo box selection to a <see cref="TrackFilter.QueuedFilter"/> value.
        /// </summary>
        private TrackFilter.QueuedFilter GetQueuedFilter()
        {
            if (PlaylistControl == null || cmbQueued.Text == "") return TrackFilter.QueuedFilter.Any;
            if (cmbQueued.Text == @"Yes") return TrackFilter.QueuedFilter.Queued;
            if (cmbQueued.Text == @"No")  return TrackFilter.QueuedFilter.NotQueued;
            return TrackFilter.QueuedFilter.Any;
        }

        /// <summary>
        ///     Maps the currently sorted grid column and sort direction to a <see cref="TrackSort"/>.
        /// </summary>
        private TrackSort BuildTrackSort()
        {
            if (grdTracks.SortedColumn == null) return new TrackSort();

            var field = TrackSortField.Default;
            switch (grdTracks.SortedColumn.DataPropertyName)
            {
                case "Description":     field = TrackSortField.Description; break;
                case "Album":           field = TrackSortField.Album;        break;
                case "LengthFormatted": field = TrackSortField.Length;       break;
                case "Genre":           field = TrackSortField.Genre;        break;
                case "StartBPM":        field = TrackSortField.StartBpm;     break;
                case "EndBPM":          field = TrackSortField.EndBpm;       break;
                case "Bitrate":         field = TrackSortField.Bitrate;      break;
                case "Key":             field = TrackSortField.Key;          break;
                case "InCount":         field = TrackSortField.MixInCount;   break;
                case "OutCount":        field = TrackSortField.MixOutCount;  break;
                case "RankDescription": field = TrackSortField.Rank;         break;
                case "DateShuffled":    field = TrackSortField.DateShuffled; break;
            }

            return new TrackSort
            {
                Field      = field,
                Descending = grdTracks.SortOrder == SortOrder.Descending
            };
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbTrackRankFilter control.
        /// </summary>
        private void cmbTrackRankFilter_SelectedIndexChanged(object sender, EventArgs e)
        {
            SetTrackRankFilter();
        }

        /// <summary>
        ///     Sets the track rank filter.
        /// </summary>
        private void SetTrackRankFilter()
        {
            var trackRankFilter = Library.TrackRankFilter.None;
            var comboIndex = cmbTrackRankFilter.SelectedIndex;

            // ReSharper disable once ConvertIfStatementToSwitchStatement
            if (comboIndex == 1) trackRankFilter = Library.TrackRankFilter.GoodPlus;
            else if (comboIndex == 2) trackRankFilter = Library.TrackRankFilter.BearablePlus;
            else if (comboIndex == 3) trackRankFilter = Library.TrackRankFilter.Unranked;
            else if (comboIndex == 4) trackRankFilter = Library.TrackRankFilter.Forbidden;

            if (trackRankFilter == TrackRankFilter) return;
            TrackRankFilter = trackRankFilter;
            DebugHelper.WriteLine("setTrackRankFilter");
            BindData();
        }

        private void SetBpmFilter()
        {
            var min = 0;
            if (txtMinBPM.Text != "") min = Convert.ToInt32(txtMinBPM.Text);

            var max = 1000;
            if (txtMaxBPM.Text != "") max = Convert.ToInt32(txtMaxBPM.Text);

            if (min == MinBpm && max == MaxBpm) return;

            MinBpm = min;
            MaxBpm = max;
            DebugHelper.WriteLine("BpmFilter");
            BindData();
        }

        /// <summary>
        ///     Handles the SelectedIndexChanged event of the cmbQueued control.
        /// </summary>
        private void cmbQueued_SelectedIndexChanged(object sender, EventArgs e)
        {
            DebugHelper.WriteLine("QueuedIndexChange");
            BindData();
        }

        /// <summary>
        ///     Handles the TextChanged event of the txtSearch control.
        /// </summary>
        private void txtSearch_TextChanged(object sender, EventArgs e)
        {
            Search();
        }

        /// <summary>
        ///     Handles the KeyPress event of the txtSearch control.
        /// </summary>
        private void txtSearch_KeyPress(object sender, KeyPressEventArgs e)
        {
            Search();
        }

        /// <summary>
        ///     Handles the Click event of the mnuPlay control.
        /// </summary>
        private void mnuPlay_Click(object sender, EventArgs e)
        {
            PlaylistControl.QueueTrack(GetSelectedTrack());
        }

        /// <summary>
        ///     Handles the CellDoubleClick event of the grdTracks control.
        /// </summary>
        private void grdTracks_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex == -1) return;

            var track = GetTrackByIndex(e.RowIndex);
            if (track == null) return;

            PlaylistControl.QueueTrack(track);
        }

        /// <summary>
        ///     Handles the Click event of the mnuQueue control.
        /// </summary>
        private void mnuQueue_Click(object sender, EventArgs e)
        {
            PlaylistControl.QueueTracks(GetSelectedTracks());
        }

        /// <summary>
        ///     Handles the SortOrderChanged event of the grdTracks control.
        /// </summary>
        private void grdTracks_SortOrderChanged(object sender, EventArgs e)
        {
            DebugHelper.WriteLine("SortOrderChanged");
            BindData(false, false, false);
        }

        /// <summary>
        ///     Handles the SelectionChanged event of the grdTracks control.
        /// </summary>
        private void grdTracks_SelectionChanged(object sender, EventArgs e)
        {
            TrackSelectionChanged();
        }

        private void TrackSelectionChanged()
        {
            if (_binding || _neverBind) return;
            ShowCurrentTrackDetails();
            RaiseSelectedTracksChanged();
        }

        /// <summary>
        ///     Re-lists the tracks and the mixable tracks panel, after something that changes which
        ///     tracks are mixable (such as the unranked BPM range).
        /// </summary>
        public void RefreshMixableTracks()
        {
            BindData();
            ShowCurrentTrackDetails();
        }

        private void ShowCurrentTrackDetails()
        {
            var track = GetSelectedTrack();

            if (trackDetails.Visible)
                trackDetails.DisplayTrackDetails(track);

            if (!splLibraryMixable.Panel2Collapsed)
                mixableTracks.DisplayMixableTracks(track);
        }

        private void RaiseSelectedTracksChanged()
        {
            SelectedTracksChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        ///     Handles the TextChanged event of the txtMaxBPM control.
        /// </summary>
        private void txtMaxBPM_TextChanged(object sender, EventArgs e)
        {
            SetBpmFilter();
        }

        /// <summary>
        ///     Handles the TextChanged event of the txtMinBPM control.
        /// </summary>
        private void txtMinBPM_TextChanged(object sender, EventArgs e)
        {
            SetBpmFilter();
        }

        private void mnuExportMixSectionsAsSamples_Click(object sender, EventArgs e)
        {
            var tracks = GetSelectedTracks().Where(t => t.IsShufflerTrack);
            foreach (var track in tracks)
                ShufflerApplication.ExportMixSectionsAsSamples(track);
        }

        public void ImportCollection()
        {
            var filename = FileDialogHelper.OpenSingle("Playlists files (*.m3u)|*.m3u|All files (*.*)|*.*");

            if (filename == "")
                return;

            CollectionHelper.ImportPlaylist(filename);

            BindData();
        }

        public void DeleteCollection()
        {
            if (CollectionFilter == "")
                return;

            if (!MessageBoxHelper.Confirm("Are you sure you wish to delete the " + CollectionFilter + " collection?"))
                return;

            CollectionHelper.DeleteCollection(CollectionFilter);

            CollectionFilter = "";
            BindData();
        }

        private class TrackModel
        {
            public TrackModel(Track track)
            {
                Filename = track.Filename;
                Description = track.Description;
                Album = track.Album;
                Genre = track.Genre;
                LengthFormatted = track.LengthFormatted;
                Length = track.Length;
                Bpm = track.Bpm;
                EndBpm = track.EndBpm;
                StartBpm = track.StartBpm;
                TrackNumberFormatted = track.TrackNumberFormatted;
                RankDescription = track.RankDescription;
                Track = track;
                Key = track.Key;
                Bitrate = (int) decimal.Round(track.Bitrate, 0, MidpointRounding.AwayFromZero);
                DateShuffledFormatted = track.DateShuffled?.ToString("yyyy-MM") ?? "";

                InCount = -1;
                OutCount = -1;
            }

            public string DateShuffledFormatted { get; }

            public string Filename { get; }

            public string Description { get; }

            public string Album { get; }

            public string Genre { get; }

            public string LengthFormatted { get; }

            public decimal Length { get; }

            public decimal StartBpm { get; }

            public decimal EndBpm { get; }

            public decimal Bpm { get; }

            public int InCount { get; set; }

            public int OutCount { get; set; }

            public int Bitrate { get; }

            public string TrackNumberFormatted { get; }

            public Track Track { get; }

            public string RankDescription { get; }

            public string Key { get; }

            /// <summary>Which stems the track has ("", "Instrumental", "Split"); null until first shown.</summary>
            public string Stems { get; set; }
        }

        /// <summary>
        ///     Loads the images for the albums currently visible in the album list.
        /// </summary>
        private delegate void LoadVisibleAlbumCoversHandler();

        public class Settings
        {
            public Settings()
            {
                TxtSearchText = "";
                TxtMinBpmText = "";
                TxtMaxBpmText = "";
                CmbTrackRankFilterSelectedIndex = 0;
                CmbShufflerFilterSelectedIndex = 0;
                CmbQueuedSelectedIndex = 0;
                Collection = "";
                ExcludedCollection = "";
                SortColumnName = "";
                SortOrder = SortOrder.None;
            }

            public string TxtSearchText { get; set; }

            public string TxtMinBpmText { get; set; }

            public string TxtMaxBpmText { get; set; }

            public int CmbTrackRankFilterSelectedIndex { get; set; }

            public int CmbShufflerFilterSelectedIndex { get; set; }

            public int CmbQueuedSelectedIndex { get; set; }

            public string Collection { get; set; }

            public string ExcludedCollection { get; set; }

            public string SortColumnName { get; set; }

            public SortOrder SortOrder { get; set; }
        }

        private void lblFilter_Click(object sender, EventArgs e)
        {
            Console.WriteLine(lblFilter.Visible);
        }
    }
}