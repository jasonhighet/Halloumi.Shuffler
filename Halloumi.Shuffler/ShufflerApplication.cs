using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Halloumi.Common.Helpers;
using Halloumi.Common.Windows.Forms;
using Halloumi.Common.Windows.Helpers;
using Halloumi.Shuffler.AudioEngine.BassPlayer;
using Halloumi.Shuffler.AudioEngine.Channels;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Midi;
using Halloumi.Shuffler.AudioEngine.Plugins;
using Halloumi.Shuffler.AudioEngine.Stems;
using Halloumi.Shuffler.AudioLibrary;
using Halloumi.Shuffler.AudioLibrary.Helpers;
using Halloumi.Shuffler.AudioLibrary.Models;
using Halloumi.Shuffler.AudioLibrary.Samples;
using Halloumi.Shuffler.AudioLibrary.LoopSamples;
using Halloumi.Shuffler.AudioEngine.Loops;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.Forms;

namespace Halloumi.Shuffler
{
    public class ShufflerApplication
    {
        private bool _useConservativeFadeOut;

        private readonly TrackSelector _trackSelector = new TrackSelector();

        private static string PlaylistSettingsFilename
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Halloumi",
                    "Halloumi.Shuffler.PlaylistGenerationSettings.xml");
            }
        }

        public ShufflerApplication()
        {
            AudioEngineHelper.OutputBufferMilliseconds = Settings.Default.OutputBufferMilliseconds;
            AudioEngineHelper.AsioDriver = Settings.Default.AsioDriver ?? "";
            AudioEngineHelper.AsioFirstChannel = Settings.Default.AsioFirstChannel;
            AudioEngineHelper.AsioBufferSamples = Settings.Default.AsioBufferSamples;
            BassPlayer = new BassPlayer();
            if (AudioEngineHelper.OutputProblem != null)
                StartupWarnings.Add(AudioEngineHelper.OutputProblem);
            StepTimer.Startup.Mark("audio engine");
            Library = new Library(BassPlayer);

            CollectionHelper.Library = Library;

            LoopLibrary = new LoopLibrary(BassPlayer);
            LoadSettings();
            StepTimer.Startup.Mark("settings and plug-ins");

            MixLibrary = new MixLibrary(Library.ShufflerFolder);
            UnrankedBpmVariance = Settings.Default.UnrankedBpmVariance;
            TrackSampleLibrary = new TrackSampleLibrary(BassPlayer, Library);

            MidiManager = new MidiManager();
            MidiMapper = new BassPlayerMidiMapper(BassPlayer, MidiManager);
            StepTimer.Startup.Mark("MIDI");

            LoadFromDatabase();

            BassPlayer.OnTrackQueued += BassPlayer_OnTrackQueued;
            BassPlayer.OnTrackChange += BassPlayer_OnTrackChange;
            BassPlayer.OnSkipToEnd += BassPlayer_OnFadeEnded;
            BassPlayer.OnEndFadeIn += BassPlayer_OnFadeEnded;
        }

        public List<string> StartupWarnings { get; } = new List<string>();

        /// <summary>
        /// Raised when a mix rank is changed via <see cref="SetMixLevel"/>.
        /// </summary>
        public event EventHandler<MixRankChangedEventArgs> OnMixRankChanged;

        /// <summary>
        /// Raised when BassPlayer changes the current track.
        /// </summary>
        public event EventHandler OnTrackChanged;

        /// <summary>
        /// Raised when a fade ends (BassPlayer.OnSkipToEnd or BassPlayer.OnEndFadeIn).
        /// </summary>
        public event EventHandler OnFadeEnded;

        private const int AutoGenerateTracksRemainingThreshold = 1;

        /// <summary>
        /// Raised when auto-generation should run because 5 or fewer tracks remain in
        /// the playlist (as reported by <see cref="PlaylistTrackCountProvider"/>).
        /// Only fires when <see cref="AutoGenerateEnabled"/> is true and
        /// <see cref="PlaylistTrackCountProvider"/> is set.
        /// </summary>
        public event EventHandler OnAutoGenerateRequired;

        /// <summary>
        /// Raised when a track's metadata (key, BPM, length) is updated in the library.
        /// </summary>
        public event EventHandler<TrackMetadataChangedEventArgs> OnTrackMetadataChanged;

        /// <summary>
        /// Raised (on a worker thread) when stems have been created or split for a track, so lists showing which
        /// tracks have stems can refresh.
        /// </summary>
        public event EventHandler OnStemsChanged;

        /// <summary>
        /// Whether auto-generation is enabled.
        /// When true, ShufflerApplication checks the playlist track count on every fade
        /// end and fires <see cref="OnAutoGenerateRequired"/> when 5 or fewer tracks remain.
        /// </summary>
        public bool AutoGenerateEnabled { get; set; }

        /// <summary>
        /// Callback that returns the number of tracks remaining in the playlist.
        /// Set by the UI at startup so ShufflerApplication can evaluate the threshold
        /// without holding a WinForms reference.
        /// </summary>
        public Func<int> PlaylistTrackCountProvider { get; set; }

        private void BassPlayer_OnTrackChange(object sender, EventArgs e)
        {
            OnTrackChanged?.Invoke(this, EventArgs.Empty);
        }

        private void BassPlayer_OnFadeEnded(object sender, EventArgs e)
        {
            OnFadeEnded?.Invoke(this, EventArgs.Empty);
            if (!AutoGenerateEnabled) return;
            if (PlaylistTrackCountProvider == null) return;
            if (PlaylistTrackCountProvider() <= AutoGenerateTracksRemainingThreshold)
                OnAutoGenerateRequired?.Invoke(this, EventArgs.Empty);
        }

        public BaseMinimizeToTrayForm BaseForm { get; set; }

        public bool UseConservativeFadeOut
        {
            get { return _useConservativeFadeOut; }
            set
            {
                _useConservativeFadeOut = value;
                SetConservativeFadeOutSettings();
            }
        }

        public BassPlayerMidiMapper MidiMapper { get; }

        public MixLibrary MixLibrary { get; }

        public Library Library { get; }

        public TrackSampleLibrary TrackSampleLibrary { get; }

        public BassPlayer BassPlayer { get; }

        public MidiManager MidiManager { get; }
        public LoopLibrary LoopLibrary { get; internal set; }
        public bool ShuffleAfterShuffling { get; internal set; }

        /// <summary>
        ///     Gets or sets whether the speaker output plays in mono.
        /// </summary>
        public bool Mono
        {
            get => BassPlayer.Mono;
            set => BassPlayer.Mono = value;
        }

        private void LoadFromDatabase()
        {
            Library.LoadFromDatabase();
            StepTimer.Startup.Mark("library database");
            TrackSampleLibrary.LoadFromCache();
            StepTimer.Startup.Mark("track sample library");

            MixLibrary.AvailableTracks = Library.GetTracks();
            MixLibrary.LoadFromDatabase();
            StepTimer.Startup.Mark("mix library");

            ExtendedAttributesHelper.ShufflerFolder = Library.ShufflerFolder;
            WarnIfMissing(Library.ShufflerFolder, "Halloumi.Shuffler.ExtendedAttributes.xml", "Extended attributes");
            ExtendedAttributesHelper.LoadFromDatabase();
            StepTimer.Startup.Mark("extended attributes file");
            Library.LoadAllExtendedAttributes();
            StepTimer.Startup.Mark("extended attributes applied to tracks");

            AutomationAttributesHelper.ShufflerFolder = Library.ShufflerFolder;
            WarnIfMissing(Library.ShufflerFolder, "Halloumi.Shuffler.AutomationAttributes.xml", "Automation attributes");
            AutomationAttributesHelper.LoadFromDatabase();
            StepTimer.Startup.Mark("automation attributes");

            WarnIfMissing(Library.ShufflerFolder, "Halloumi.Shuffler.Collections.xml", "Collections");
            CollectionHelper.LoadFromDatabase();
            StepTimer.Startup.Mark("collections");

            WarnIfMissing(Library.ShufflerFolder, "Halloumi.Shuffler.MixLibrary.xml", "Mix library");

            LoopLibrary.LoadFromCache();
            StepTimer.Startup.Mark("loop library");
        }

        private void WarnIfMissing(string folder, string filename, string label)
        {
            if (string.IsNullOrEmpty(folder)) return;
            var path = Path.Combine(folder, filename);
            if (!File.Exists(path))
                StartupWarnings.Add($"{label} file not found:\n{path}");
        }

        /// <summary>
        ///     Stops the WinAmp DSP plug-in for exit on a worker thread. Some plug-ins message the main window while
        ///     stopping, so the UI thread must keep pumping messages until this completes, or the two wait on each other.
        /// </summary>
        public Task StopWinampPluginForExitAsync()
        {
            return Task.Run(() => BassPlayer.StopWaPluginsForExit());
        }

        /// <summary>
        ///     Saves settings, the library, mix ratings and the loop library. Called on exit before any plug-in is
        ///     stopped, so a plug-in crashing during shutdown can't lose the data.
        /// </summary>
        public void SaveAll()
        {
            SaveSettings();
            StepTimer.Shutdown.Mark("settings saved");
            Library.SaveToDatabase();
            StepTimer.Shutdown.Mark("library database saved");
            MixLibrary.SaveIfChanged(StepTimer.Shutdown.Mark);
            LoopLibrary.SaveToCache();
            StepTimer.Shutdown.Mark("loop library saved");
        }

        public void Unload()
        {
            BassPlayer.Dispose(StepTimer.Shutdown.Mark);
            MidiManager.Dispose();
            StepTimer.Shutdown.Mark("MIDI closed");
        }

        // ── Plugin load/save helpers ─────────────────────────────────────────

        /// <summary>
        /// Calls <paramref name="loader"/> with <paramref name="path"/> if the path is non-empty,
        /// swallowing any exception (plugin not found / incompatible version).
        /// </summary>
        private static void TryLoadPlugin(string path, Action<string> loader)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { loader(path); } catch { /* ignored */ }
        }

        /// <summary>
        /// Loads a plugin via <paramref name="loader"/> and then applies stored
        /// <paramref name="parameters"/> to <paramref name="getPlugin"/>() when available.
        /// </summary>
        private static void TryLoadPluginWithParams(
            string path, Action<string> loader,
            string parameters, Func<VstPlugin> getPlugin)
        {
            TryLoadPlugin(path, loader);
            if (!string.IsNullOrEmpty(parameters))
            {
                var plugin = getPlugin();
                if (plugin != null)
                    try { PluginHelper.SetVstPluginParameters(plugin, parameters); } catch { /* ignored */ }
            }
        }

        /// <summary>
        /// Returns the plugin's location, or <see cref="string.Empty"/> if the plugin is null.
        /// </summary>
        private static string SavePlugin(VstPlugin plugin)
            => plugin?.Location ?? string.Empty;

        /// <summary>
        /// Returns the plugin's serialised parameter string, or <see cref="string.Empty"/> if null.
        /// </summary>
        private static string SavePluginParams(VstPlugin plugin)
            => plugin != null ? PluginHelper.GetVstPluginParameters(plugin) : string.Empty;

        // ── Settings ─────────────────────────────────────────────────────────

        /// <summary>
        ///     Loads the settings.
        /// </summary>
        public void LoadSettings()
        {
            var s = Settings.Default;
            Library.LibraryFolder = s.LibraryFolder;

            ExtendedAttributesHelper.ShufflerFolder = s.ShufflerFolder;
            PluginHelper.WaPluginsFolder            = s.WaPluginsFolder;
            PluginHelper.VstPluginsFolder           = s.VstPluginsFolder;
            BassPlayer.TrackFxAutomationEnabled     = s.EnableTrackFxAutomation;
            BassPlayer.SampleAutomationEnabled      = s.EnableSampleAutomation;
            KeyHelper.SetApplicationFolder(s.KeyFinderFolder);

            TryLoadPlugin(s.WaPlugin,                                  p => BassPlayer.LoadWaPlugin(p));
            TryLoadPluginWithParams(s.MainMixerVstPlugin,  p => BassPlayer.LoadMainVstPlugin(p, 0),        s.MainMixerVstPluginParameters,  () => BassPlayer.MainVstPlugin);
            TryLoadPluginWithParams(s.MainMixerVstPlugin2, p => BassPlayer.LoadMainVstPlugin(p, 1),        s.MainMixerVstPlugin2Parameters, () => BassPlayer.MainVstPlugin2);
            // the main DSP slot stands in for the WinAmp DSP, so only where WinAmp can't run (the 64-bit build)
            if (!PluginHelper.WinampSupported)
                TryLoadPluginWithParams(s.MainMixerDspVstPlugin, p => BassPlayer.LoadMainDspVstPlugin(p), s.MainMixerDspVstPluginParameters, () => BassPlayer.MainDspVstPlugin);
            TryLoadPluginWithParams(s.SamplerVstPlugin,    p => BassPlayer.LoadSamplerVstPlugin(p, 0),    s.SamplerVstPluginParameters,    () => BassPlayer.SamplerVstPlugin);
            TryLoadPluginWithParams(s.SamplerVstPlugin2,   p => BassPlayer.LoadSamplerVstPlugin(p, 1),    s.SamplerVstPlugin2Parameters,   () => BassPlayer.SamplerVstPlugin2);
            TryLoadPluginWithParams(s.TrackVstPlugin,      p => BassPlayer.LoadTracksVstPlugin(p, 0),     s.TrackVstPluginParameters,      () => BassPlayer.TrackVstPlugin);
            TryLoadPluginWithParams(s.TrackFxvstPlugin,    p => BassPlayer.LoadTrackSendFxvstPlugin(p, 0), s.TrackFxvstPluginParameters,   () => BassPlayer.TrackSendFxVstPlugin);
            TryLoadPluginWithParams(s.TrackFxvstPlugin2,   p => BassPlayer.LoadTrackSendFxvstPlugin(p, 1), s.TrackFxvstPlugin2Parameters,  () => BassPlayer.TrackSendFxVstPlugin2);
            TryLoadPluginWithParams(s.VocalSendVstPlugin,  p => BassPlayer.LoadDubDelayVstPlugin(p),       s.VocalSendVstPluginParameters, () => BassPlayer.DubDelayVstPlugin);
            TryLoadPluginWithParams(s.DubReverbVstPlugin,  p => BassPlayer.LoadDubReverbVstPlugin(p),      s.DubReverbVstPluginParameters, () => BassPlayer.DubReverbVstPlugin);
            BassPlayer.DubReverbGain = s.DubReverbGain;
            BassPlayer.DisabledVstPluginSlots = s.DisabledVstPluginSlots;
            BassPlayer.DubDelayNotes = s.VocalSendDelayNotes;
            // after the plug-in's saved parameters, which include its feedback knob
            if (s.DubDelayFeedback >= 0) BassPlayer.DubDelayFeedback = s.DubDelayFeedback / 100f;
            BassPlayer.SetStemReverbLevel(StemType.Vocals, s.DubReverbVocals / 100f);
            BassPlayer.SetStemReverbLevel(StemType.Drums, s.DubReverbDrums / 100f);
            BassPlayer.SetStemReverbLevel(StemType.Other, s.DubReverbOther / 100f);
            foreach (var level in ParseLoopReverbLevels()) BassPlayer.SetLoopReverbLevel(level.Key, level.Value / 100f);

            BassPlayer.LimitSongLength = s.LimitSongLength;
            BassPlayer.SetMonitorVolume(s.MonitorVolume);
            UseConservativeFadeOut = s.LimitSongLength;

            LoopLibrary.Initialize(s.LoopLibraryFolder);
            BassPlayer.LoopFolder = s.LoopLibraryFolder;
            ApplyStemsFolder();

            ShuffleAfterShuffling = s.ShuffleAfterShuffling;
            Mono = s.Mono;
        }

        /// <summary>
        ///     How far apart (percent) two tracks' BPMs can be for an unrated pair to count as unranked
        ///     rather than forbidden.
        /// </summary>
        public decimal UnrankedBpmVariance
        {
            get => MixLibrary.UnrankedBpmVariance;
            set => MixLibrary.UnrankedBpmVariance = value > 0 ? value : 5M;
        }

        public void SaveSettings()
        {
            var s = Settings.Default;

            s.WaPlugin = BassPlayer.WaPlugin?.Location ?? string.Empty;

            s.MainMixerVstPlugin            = SavePlugin(BassPlayer.MainVstPlugin);
            s.MainMixerVstPlugin2           = SavePlugin(BassPlayer.MainVstPlugin2);
            s.MainMixerVstPluginParameters  = SavePluginParams(BassPlayer.MainVstPlugin);
            s.MainMixerVstPlugin2Parameters = SavePluginParams(BassPlayer.MainVstPlugin2);
            s.MainMixerDspVstPlugin           = SavePlugin(BassPlayer.MainDspVstPlugin);
            s.MainMixerDspVstPluginParameters = SavePluginParams(BassPlayer.MainDspVstPlugin);

            s.SamplerVstPlugin            = SavePlugin(BassPlayer.SamplerVstPlugin);
            s.SamplerVstPlugin2           = SavePlugin(BassPlayer.SamplerVstPlugin2);
            s.SamplerVstPluginParameters  = SavePluginParams(BassPlayer.SamplerVstPlugin);
            s.SamplerVstPlugin2Parameters = SavePluginParams(BassPlayer.SamplerVstPlugin2);

            s.TrackVstPlugin           = SavePlugin(BassPlayer.TrackVstPlugin);
            s.TrackVstPluginParameters = SavePluginParams(BassPlayer.TrackVstPlugin);

            s.TrackFxvstPlugin            = SavePlugin(BassPlayer.TrackSendFxVstPlugin);
            s.TrackFxvstPlugin2           = SavePlugin(BassPlayer.TrackSendFxVstPlugin2);
            s.TrackFxvstPluginParameters  = SavePluginParams(BassPlayer.TrackSendFxVstPlugin);
            s.TrackFxvstPlugin2Parameters = SavePluginParams(BassPlayer.TrackSendFxVstPlugin2);

            s.VocalSendVstPlugin           = SavePlugin(BassPlayer.DubDelayVstPlugin);
            s.VocalSendVstPluginParameters = SavePluginParams(BassPlayer.DubDelayVstPlugin);
            s.VocalSendDelayNotes          = BassPlayer.DubDelayNotes;
            s.DubReverbVstPlugin           = SavePlugin(BassPlayer.DubReverbVstPlugin);
            s.DubReverbVstPluginParameters = SavePluginParams(BassPlayer.DubReverbVstPlugin);
            s.DisabledVstPluginSlots       = BassPlayer.DisabledVstPluginSlots;

            s.ShuffleAfterShuffling    = ShuffleAfterShuffling;
            s.Mono                     = Mono;
            s.UnrankedBpmVariance      = UnrankedBpmVariance;
            s.LimitSongLength          = UseConservativeFadeOut;
            s.Volume                   = BassPlayer.GetMixerVolume();
            s.SamplerDelayNotes        = BassPlayer.SamplerDelayNotes;
            s.TrackFxDelayNotes        = BassPlayer.TrackSendFxDelayNotes;
            s.SamplerOutput            = BassPlayer.SamplerOutput;
            s.TrackOutput              = BassPlayer.TrackOutput;
            s.MonitorVolume            = Convert.ToInt32(BassPlayer.GetMonitorVolume());
            s.RawLoopOutput            = BassPlayer.RawLoopOutput;
            s.EnableTrackFxAutomation  = BassPlayer.TrackFxAutomationEnabled;
            s.EnableSampleAutomation   = BassPlayer.SampleAutomationEnabled;

            s.Save();
        }

        public List<Track> GeneratePlaylist(
            PlaylistGenerationRequest request,
            List<Track> availableTracks,
            List<Track> currentPlaylist)
        {
            Dictionary<string, Dictionary<string, Track>> excludedMixes = null;

            if (!string.IsNullOrEmpty(request.ExcludeFromPlaylistFile)
                && File.Exists(request.ExcludeFromPlaylistFile))
            {
                var excludeTracks = PlaylistHelper
                    .GetFilesInPlaylist(request.ExcludeFromPlaylistFile)
                    .Select(f => Library.GetTrackByFilename(f))
                    .Where(t => t != null)
                    .ToList();

                if (request.ExcludeMixesOnly)
                {
                    if (excludeTracks.Count > 1)
                        excludedMixes = MixLibrary.ConvertPlaylistToMixDictionary(excludeTracks);
                }
                else
                {
                    var excludeTitles = excludeTracks.Select(t => t.Title).ToList();
                    availableTracks.RemoveAll(t => excludeTitles.Contains(t.Title));
                }
            }

            _trackSelector.FavourRecentTracks = request.FavourRecentTracks;
            _trackSelector.SpreadQualityEvenly = request.SpreadQualityEvenly;

            return _trackSelector.GeneratePlayList(
                availableTracks,
                MixLibrary,
                currentPlaylist,
                request.BpmDirection,
                request.ApproximateLengthMinutes,
                request.AllowBearable,
                request.Strategy,
                request.UseExtendedMixes,
                excludedMixes,
                request.RestrictArtistClumping,
                request.RestrictGenreClumping,
                request.RestrictTitleClumping,
                request.ContinueMix,
                request.KeyMixStrategy,
                request.MaxTracksToAdd,
                request.Direction);
        }

        public void StopPlaylistGeneration()
        {
            _trackSelector.StopGeneratePlayList();
        }

        public void CancelPlaylistGeneration()
        {
            _trackSelector.CancelGeneratePlayList();
        }

        public string PlaylistGenerationStatus
        {
            get { return _trackSelector.GeneratePlayListStatus; }
        }

        public void SavePlaylistGenerationSettings(PlaylistGenerationRequest request)
        {
            request.AutoGenerateEnabled = AutoGenerateEnabled;

            Directory.CreateDirectory(Path.GetDirectoryName(PlaylistSettingsFilename));
            SafeFile.ToXmlFile<PlaylistGenerationRequest>(request, PlaylistSettingsFilename);
        }

        public PlaylistGenerationRequest LoadPlaylistGenerationSettings()
        {
            var request = GetPlaylistGenerationRequest();

            AutoGenerateEnabled = request.AutoGenerateEnabled;

            return request;
        }

        public PlaylistGenerationRequest GetPlaylistGenerationRequest()
        {
            return File.Exists(PlaylistSettingsFilename)
                ? SerializationHelper<PlaylistGenerationRequest>.FromXmlFile(PlaylistSettingsFilename)
                : PlaylistGenerationRequest.Default();
        }

        public void ResetMidi()
        {
            MidiManager.Reset();
        }

        private void SetConservativeFadeOutSettings()
        {
            if (!_useConservativeFadeOut) return;
            if (BassPlayer.CurrentTrack == null || BassPlayer.NextTrack == null) return;

            var track1 = Library.GetTrackByFilename(BassPlayer.CurrentTrack.Filename);
            var track2 = Library.GetTrackByFilename(BassPlayer.NextTrack.Filename);
            var mixRank = MixLibrary.GetMixLevel(track1, track2);
            var hasExtendedMix = MixLibrary.HasExtendedMix(track1, track2);

            if (mixRank <= 2 && !hasExtendedMix)
                BassPlayer.SetConservativeFadeOutSettings();
        }

        /// <summary>
        ///     Handles the OnTrackQueued event of the BassPlayer control.
        /// </summary>
        private void BassPlayer_OnTrackQueued(object sender, EventArgs e)
        {
            SetConservativeFadeOutSettings();
        }

        /// <summary>
        ///     Returns a filtered and sorted list of tracks.
        ///     Handles <see cref="TrackSortField.MixInCount"/> and <see cref="TrackSortField.MixOutCount"/>
        ///     sorts (which require MixLibrary) and the <see cref="TrackFilter.QueuedFilter"/> intersection
        ///     (which requires a playlist snapshot) — neither of which can be done in the Library layer.
        /// </summary>
        /// <param name="filter">Filter parameters.</param>
        /// <param name="sort">Optional sort; defaults to library default sort when null.</param>
        /// <param name="currentPlaylist">
        ///     Snapshot of the current playlist, used only when <paramref name="filter"/>.Queued is not Any.
        ///     Pass null or an empty list to skip the queued filter.
        /// </param>
        public List<Track> GetTracks(
            TrackFilter filter,
            TrackSort sort = null,
            List<Track> currentPlaylist = null)
        {
            List<Track> tracks;

            // MixInCount / MixOutCount sorts need MixLibrary — cannot be done in Library layer
            if (sort != null &&
                (sort.Field == TrackSortField.MixInCount || sort.Field == TrackSortField.MixOutCount))
            {
                tracks = Library.GetTracks(filter);
                tracks = sort.Field == TrackSortField.MixInCount
                    ? tracks.OrderByDescending(t => MixLibrary.GetMixInCount(t)).ToList()
                    : tracks.OrderByDescending(t => MixLibrary.GetMixOutCount(t)).ToList();

                if (sort.Descending) tracks.Reverse();
            }
            else
            {
                tracks = Library.GetTracks(filter, sort);
            }

            // Queued filter — intersect or exclude based on playlist membership
            if (currentPlaylist != null &&
                currentPlaylist.Count > 0 &&
                filter.Queued != TrackFilter.QueuedFilter.Any)
            {
                tracks = filter.Queued == TrackFilter.QueuedFilter.Queued
                    ? tracks.Where(t => currentPlaylist.Contains(t)).ToList()
                    : tracks.Except(currentPlaylist).ToList();
            }

            return tracks;
        }

        /// <summary>
        ///     Returns a filtered list of <see cref="MixableTrackResult"/> objects for a given parent track.
        ///     Handles: MixLibrary lookup, intersection with the candidate pool, key-rank filtering,
        ///     queued-track exclusion, deduplication, result model construction, and default sort.
        ///     Column-based re-sorting is a UI concern and is NOT done here.
        /// </summary>
        public List<MixableTrackResult> GetMixableTracks(
            Track parentTrack,
            MixableTrackFilter filter,
            IEnumerable<Track> candidateTracks,
            IEnumerable<Track> currentPlaylist = null)
        {
            if (parentTrack == null) return new List<MixableTrackResult>();
            if (filter == null) filter = new MixableTrackFilter();

            var isFrom = filter.Direction == MixableTrackFilter.TrackDirection.From;

            // Step 1 - get mixable track descriptions from MixLibrary
            var mixableDescriptions = new HashSet<string>(
                isFrom
                    ? MixLibrary.GetMixableFromTracks(parentTrack, filter.MixRankLevels).Select(t => t.Description)
                    : MixLibrary.GetMixableToTracks(parentTrack, filter.MixRankLevels).Select(t => t.Description));

            // Step 2 - intersect with candidate pool
            var candidates = (candidateTracks ?? Enumerable.Empty<Track>())
                .Where(t => mixableDescriptions.Contains(t.Description))
                .ToList();

            // Step 3 - apply key rank filter
            if (filter.MinKeyRank == 0)
                candidates = candidates.Where(t => KeyHelper.GetKeyMixRank(parentTrack.Key, t.Key) <= 1).ToList();
            else if (filter.MinKeyRank > 0)
                candidates = candidates.Where(t => KeyHelper.GetKeyMixRank(parentTrack.Key, t.Key) >= filter.MinKeyRank).ToList();

            // Step 4 - exclude queued tracks
            if (filter.ExcludeQueued && currentPlaylist != null)
            {
                var queued = new HashSet<string>(currentPlaylist.Where(t => t != null).Select(t => t.Description));
                if (queued.Count > 0)
                    candidates = candidates.Where(t => !queued.Contains(t.Description)).ToList();
            }

            // Step 5 - deduplicate, build result models
            var seen = new HashSet<string>();
            var results = new List<MixableTrackResult>();
            foreach (var track in candidates)
            {
                if (!seen.Add(track.Description)) continue;

                var mixRank = isFrom
                    ? MixLibrary.GetExtendedMixLevel(track, parentTrack)
                    : MixLibrary.GetExtendedMixLevel(parentTrack, track);

                var mixRankDescription = MixLibrary.GetRankDescription(Convert.ToInt32(Math.Floor(mixRank)));
                var hasExtended = isFrom ? MixLibrary.HasExtendedMix(parentTrack, track) : MixLibrary.HasExtendedMix(track, parentTrack);
                if (hasExtended) mixRankDescription += "*";

                results.Add(new MixableTrackResult
                {
                    Track              = track,
                    Description        = track.Description,
                    Bpm                = track.Bpm,
                    Diff               = BpmHelper.GetAbsoluteBpmPercentChange(parentTrack.EndBpm, track.StartBpm),
                    MixRank            = mixRank,
                    MixRankDescription = mixRankDescription,
                    Rank               = track.Rank,
                    RankDescription    = track.RankDescription,
                    Key                = KeyHelper.GetDisplayKey(track.Key),
                    KeyDiff            = KeyHelper.GetKeyDifference(parentTrack.Key, track.Key),
                    KeyRankDescription = KeyHelper.GetKeyMixRankDescription(track.Key, parentTrack.Key)
                });
            }

            // Step 6 - default sort
            return results
                .OrderByDescending(t => t.MixRank)
                .ThenBy(t => t.KeyDiff)
                .ThenBy(t => t.Diff)
                .ThenByDescending(t => t.Rank)
                .ThenBy(t => t.Description)
                .ToList();
        }

        // ── BassPlayer wrappers ──────────────────────────────────────────────

        public bool IsCurrentTrackNull => BassPlayer.CurrentTrack == null;

        public string GetCurrentTrackDescription() => BassPlayer.CurrentTrack?.Description;

        public string GetNextTrackDescription() => BassPlayer.NextTrack?.Description;

        public void QueueTrack(string filename) => BassPlayer.QueueTrack(filename);

        public void PreloadTrack(string filename) => BassPlayer.PreloadTrack(filename);

        public void ForcePlay(string filename) => BassPlayer.ForcePlay(filename);

        public void SkipToFadeOut() => BassPlayer.SkipToFadeOut();

        public void Play() => BassPlayer.Play();

        /// <summary>
        ///     True while the current track loops from its fade-out back to its fade-in (full volume, no mix).
        ///     Switches off by itself when the track changes, on "fade now" and on skipping to the end.
        /// </summary>
        public bool IsTrackLooping => BassPlayer.LoopTrack;

        public void SetTrackLooping(bool loop) => BassPlayer.LoopTrack = loop;

        /// <summary>Raised when the current track's loop is switched on or off; may arrive on a worker thread.</summary>
        public event EventHandler OnTrackLoopingChanged
        {
            add { BassPlayer.OnLoopTrackChanged += value; }
            remove { BassPlayer.OnLoopTrackChanged -= value; }
        }

        // ── Mixer waveform overview (docs/mixer-waveform.md) ─────────────────

        private const int WaveformPeaksCacheSize = 6;
        private readonly List<KeyValuePair<string, WaveformPeaks>> _waveformPeaksCache =
            new List<KeyValuePair<string, WaveformPeaks>>();

        /// <summary>
        ///     The outgoing and incoming tracks as heard, lined up on the transition. Cheap: safe to poll.
        /// </summary>
        public AudioEngine.Models.MixOverview GetMixOverview() => BassPlayer.GetMixOverview();

        /// <summary>
        ///     Moves the current track's fade-out, for the coming mix, to a number of whole sections from its own place
        ///     (negative is earlier). Manual mix mode only; kept if the manual mix is saved. False if it can't go there.
        /// </summary>
        public bool MoveFadeOut(int sections) => BassPlayer.MoveFadeOut(sections);

        /// <summary>
        ///     Moves the next track's fade-in, for the coming mix, to a number of whole sections from its own place.
        /// </summary>
        public bool MoveFadeIn(int sections) => BassPlayer.MoveFadeIn(sections);

        /// <summary>
        ///     A track's overview waveform peaks, or null if the file cannot be decoded. The first call for a file
        ///     decodes it, which takes about a second: call it from a worker thread. Recent files are cached.
        /// </summary>
        public WaveformPeaks GetWaveformPeaks(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return null;

            lock (_waveformPeaksCache)
            {
                var cached = _waveformPeaksCache.FindIndex(x => x.Key == filename);
                if (cached >= 0) return _waveformPeaksCache[cached].Value;
            }

            var peaks = WaveformPeaks.Compute(filename);

            lock (_waveformPeaksCache)
            {
                _waveformPeaksCache.RemoveAll(x => x.Key == filename);
                _waveformPeaksCache.Add(new KeyValuePair<string, WaveformPeaks>(filename, peaks));
                while (_waveformPeaksCache.Count > WaveformPeaksCacheSize)
                    _waveformPeaksCache.RemoveAt(0);
            }

            return peaks;
        }

        // ── Library wrappers ────────────────────────────────────────────────

        public void SetTrackRank(List<Track> tracks, int rank) => Library.SetRank(tracks, rank);

        public void CancelLibraryImport() => Library.CancelImport();

        public void LoadTrack(string filename) => Library.LoadTrack(filename);

        /// <summary>
        ///     Runs KeyFinder on the track if it has no key: playlist generation filters on key, so a track without
        ///     one gets no suggested mixes.
        /// </summary>
        public void EnsureTrackHasKey(string filename)
        {
            var track = Library.GetTrackByFilename(filename);
            if (track != null && string.IsNullOrEmpty(track.Key)) CalculateKeyForTrack(filename);
        }

        public void CalculateKeyForTrack(string filename)
        {
            KeyHelper.CalculateKey(filename);
            Library.LoadTrack(filename);
            OnTrackMetadataChanged?.Invoke(this, new TrackMetadataChangedEventArgs { Filename = filename });
        }

        /// <summary>
        ///     Works out where fade sections usually go, from the tracks that have already been set up: those of
        ///     the genre if there are at least 15 of them, otherwise all of them. Used to steer the suggested
        ///     fade positions when setting up a new track.
        /// </summary>
        public FadeProfile GetFadeProfile(string genre)
        {
            var genreStarts = new List<double>();
            var genreLengths = new List<double>();
            var allStarts = new List<double>();
            var allLengths = new List<double>();

            foreach (var track in Library.GetTracks())
            {
                if (!track.IsShufflerTrack) continue;

                var attributes = ExtendedAttributesHelper.GetExtendedAttributes(track.Description);
                if (attributes == null) continue;

                double fadeIn, fadeOut, fadeOutLength;
                if (!TryGetSeconds(attributes, "FadeIn", out fadeIn)
                    || !TryGetSeconds(attributes, "FadeOut", out fadeOut)
                    || !TryGetSeconds(attributes, "FadeOutLengthInSeconds", out fadeOutLength)) continue;

                double skipLength;
                TryGetSeconds(attributes, "SkipLengthInSeconds", out skipLength);

                var playedLength = fadeOut + fadeOutLength - fadeIn - skipLength;
                if (playedLength <= 0) continue;

                allStarts.Add(fadeIn);
                allLengths.Add(playedLength);

                if (!string.Equals(track.Genre, genre, StringComparison.OrdinalIgnoreCase)) continue;
                genreStarts.Add(fadeIn);
                genreLengths.Add(playedLength);
            }

            return genreStarts.Count >= 15
                ? FadeProfile.Create(genreStarts, genreLengths)
                : FadeProfile.Create(allStarts, allLengths);
        }

        private static bool TryGetSeconds(Dictionary<string, string> attributes, string key, out double seconds)
        {
            seconds = 0;
            string value;
            return attributes.TryGetValue(key, out value)
                   && double.TryParse(value, System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out seconds);
        }

        public List<Genre> GetGenresFromTracks(List<Track> tracks) => Library.GetGenresFromTracks(tracks);

        public List<Artist> GetAlbumArtistsFromTracks(List<Track> tracks) => Library.GetAlbumArtistsFromTracks(tracks);

        public List<Album> GetAlbumsFromTracks(List<Track> tracks) => Library.GetAlbumsFromTracks(tracks);

        public int GetLibraryTrackCount() => Library.TrackCount();

        public Track GetTrackByFilename(string filename) => Library.GetTrackByFilename(filename);

        public List<Track> GetTracksByDescription(string description) => Library.GetTracksByDescription(description);

        public Image GetAlbumCover(string albumName, List<Track> tracks = null) => Library.GetAlbumCover(albumName, tracks);

        public Track LoadNonLibraryTrack(string filename) => Library.LoadNonLibraryTrack(filename);

        public bool SaveNonLibraryTrack(Track track) => Library.SaveNonLibraryTrack(track);

        public void SetTrackAlbumCover(Track track, Image image) => Library.SetTrackAlbumCover(track, image);

        public List<Artist> GetAllArtists() => Library.GetAllArtists();

        public List<Artist> GetAllAlbumArtists() => Library.GetAllAlbumArtists();

        public List<Genre> GetAllGenres() => Library.GetAllGenres();

        public List<Album> GetAllAlbums() => Library.GetAllAlbums();

        public bool UpdateTrackDetails(Track track, string artist, string title, string album,
            string albumArtist, string genre, int trackNumber, bool updateAuxiliaryFiles)
            => Library.UpdateTrackDetails(track, artist, title, album, albumArtist, genre,
                                          trackNumber, updateAuxiliaryFiles);

        public string GetExportPlaylistFolder() => Settings.Default.ExportPlaylistFolder;

        public void SetExportPlaylistFolder(string folder)
        {
            Settings.Default.ExportPlaylistFolder = folder;
            Settings.Default.Save();
        }

        public void CopyAudioFromAnotherTrack(Track track, string sourceFilename) => Library.CopyAudioFromAnotherTrack(track, sourceFilename);

        public string GetLibraryFolder() => Library.LibraryFolder;

        // ── Stems (docs/stems.md) ────────────────────────────────────────────

        /// <summary>
        ///     Finds a track in the library, or loads its tags/filename without adding it to the library or writing
        ///     any metadata. Returns null if the file doesn't exist.
        /// </summary>
        public Track GetTrackOrLoadNonLibrary(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return null;
            var track = Library.GetTrackByFilename(filename) ?? Library.LoadNonLibraryTrack(filename);
            if (track != null) return track;
            if (!File.Exists(filename)) return null;
            return new Track
            {
                Filename = filename,
                Title = Path.GetFileNameWithoutExtension(filename)
            };
        }

        /// <summary>Points the stems library at the Stems Folder setting (at start-up and after Settings).</summary>
        public void ApplyStemsFolder() => StemLibrary.Folder = Settings.Default.StemsFolder ?? "";

        /// <summary>Whether the track has stems that can be used, and if not, why not.</summary>
        public StemStatus GetStemStatus(string filename)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) return new StemStatus { Message = "The track file wasn't found." };
            return StemLibrary.GetStatus(track.Filename, track.Artist, track.Title);
        }

        /// <summary>Where the track's stem is, or would be imported to. Null when no stems folder is set.</summary>
        public string GetStemFile(string filename, StemType type)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            return track == null ? null : StemLibrary.GetStemFile(track.Artist, track.Title, type);
        }

        /// <summary>True if the track has any stems in the stems library (usable or not).</summary>
        public bool HasStems(string filename) => GetStemStatus(filename).Found.Count > 0;

        /// <summary>
        ///     Which stems the track has, for the library and playlist lists: "" (none), "Instrumental" (vocals and
        ///     instrumental) or "Split" (drums, bass and other too). Quick: only checks which stem files are there.
        /// </summary>
        public string GetStemsDescription(Track track)
        {
            if (track == null) return "";
            switch (StemLibrary.GetKind(track.Artist, track.Title))
            {
                case StemKind.Split: return "Split";
                case StemKind.VocalsAndInstrumental: return "Instrumental";
                default: return "";
            }
        }

        /// <summary>
        ///     Null if stems can be created on this machine for the chosen preset (and split into drums, bass and
        ///     other, if asked), otherwise why not.
        /// </summary>
        public string WhyStemsCantBeCreated(StemPreset preset = StemPreset.General, bool split = false)
            => StemSeparator.WhyNotAvailable(preset, split);

        /// <summary>Null if existing vocal and instrumental stems can be split on this machine, otherwise why not.</summary>
        public string WhyStemsCantBeSplit() => StemSeparator.WhySplitNotAvailable();

        /// <summary>Gets or saves whether Create Stems last split the stems into drums, bass and other too.</summary>
        public bool SplitStems
        {
            get => Settings.Default.SplitStems;
            set
            {
                if (Settings.Default.SplitStems == value) return;
                Settings.Default.SplitStems = value;
                Settings.Default.Save();
            }
        }

        /// <summary>Gets or saves the last-used stem separation preset.</summary>
        public StemPreset StemPreset
        {
            get => Settings.Default.StemPreset;
            set
            {
                if (Settings.Default.StemPreset == value) return;
                Settings.Default.StemPreset = value;
                Settings.Default.Save();
            }
        }

        /// <summary>
        ///     Measures the track's ReplayGain 2.0 and writes it to the mp3's tags, unless it already has ReplayGain 2.0
        ///     tags (done once per track, when Shuffler Details is first opened for it). If the track is loaded it
        ///     plays with the new gain straight away. A few seconds: it decodes the whole file. docs/replay-gain.md
        /// </summary>
        public Task<ReplayGain.Status> MeasureReplayGainAsync(string filename)
        {
            return Task.Run(() => BassPlayer.MeasureReplayGain(filename));
        }

        /// <summary>
        ///     Measures and tags the replay gain of one track, unless it already has ReplayGain 2.0 tags (Library >
        ///     Measure Replay Gain). Slow: call it off the UI thread.
        /// </summary>
        public ReplayGain.Status MeasureReplayGain(string filename) => BassPlayer.MeasureReplayGain(filename);

        /// <summary>The mp3 files of every shuffler track in the library, by artist and title.</summary>
        public List<string> GetShufflerTrackFilenames()
        {
            return Library.GetTracks(new TrackFilter { ShufflerFilter = Library.ShufflerFilter.ShufflerTracks })
                .Where(t => string.Equals(Path.GetExtension(t.Filename), ".mp3", StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Artist).ThenBy(t => t.Title)
                .Select(t => t.Filename)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        ///     Splits the track into vocals and instrumental, and into drums, bass and other too when
        ///     <paramref name="split" /> (through TalentScout's separator), and saves them in the stems library,
        ///     replacing any it has. A minute or two on the GPU, more when split. Cancelling stops it and saves
        ///     nothing.
        /// </summary>
        public Task CreateStemsAsync(string filename, CancellationToken cancel, StemPreset preset = StemPreset.General,
            bool split = false)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) throw new FileNotFoundException("The track file wasn't found.", filename);
            return Task.Run(() =>
            {
                StemSeparator.CreateStems(track.Filename, track.Artist, track.Title, cancel, preset, split);
                BassPlayer.ReloadStems(track.Filename); // if the track is loaded, it picks the new stems up
                OnStemsChanged?.Invoke(this, EventArgs.Empty);
            }, cancel);
        }

        /// <summary>
        ///     Splits the track's existing instrumental stem into drums, bass and other and saves them in the stems
        ///     library, keeping its vocals and instrumental. Cancelling stops it and saves nothing.
        /// </summary>
        public Task SplitStemsAsync(string filename, CancellationToken cancel)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) throw new FileNotFoundException("The track file wasn't found.", filename);
            return Task.Run(() =>
            {
                StemSeparator.SplitStems(track.Filename, track.Artist, track.Title, cancel);
                BassPlayer.ReloadStems(track.Filename);
                OnStemsChanged?.Invoke(this, EventArgs.Empty);
            }, cancel);
        }

        /// <summary>
        ///     Copies the track's stems to <paramref name="folder" /> as WAVs ("Artist - Title [Vocals].wav"), for use
        ///     outside Shuffler. Throws if the track has no usable stems. Returns the files written.
        ///     <paramref name="withoutVocals" /> leaves the vocals out (for an instrumental version).
        /// </summary>
        public Task<IList<string>> ExportStemsAsync(string filename, string folder, bool withoutVocals = false)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) throw new FileNotFoundException("The track file wasn't found.", filename);
            return Task.Run(() => StemExporter.Export(track.Filename, track.Artist, track.Title, folder, withoutVocals));
        }

        /// <summary>Whether Export Stems last left out the vocals.</summary>
        public bool ExportStemsWithoutVocals
        {
            get => Settings.Default.ExportStemsWithoutVocals;
            set
            {
                if (Settings.Default.ExportStemsWithoutVocals == value) return;
                Settings.Default.ExportStemsWithoutVocals = value;
                Settings.Default.Save();
            }
        }

        /// <summary>The folder stems were last exported to.</summary>
        public string GetExportStemsFolder() => Settings.Default.ExportStemsFolder;

        public void SetExportStemsFolder(string folder)
        {
            if (Settings.Default.ExportStemsFolder == folder) return;
            Settings.Default.ExportStemsFolder = folder;
            Settings.Default.Save();
        }

        /// <summary>What the current track's stems are doing, for the Stems panel.</summary>
        public StemPlaybackState GetStemPlayback() => new StemPlaybackState
        {
            HasStems = BassPlayer.CurrentTrackHasStems,
            CanSwitch = BassPlayer.CanSwitchStems,
            Status = BassPlayer.CurrentTrackStemStatus,
            Channels = BassPlayer.GetStemChannels()
        };

        /// <summary>Drops one of the current track's dub channels out, or brings it back. Returns whether it was set.</summary>
        public bool SetStemChannelOn(StemType channel, bool on) => BassPlayer.SetStemChannelOn(channel, on);

        /// <summary>
        ///     A dub channel's send pressed: it goes to the dub delay (a throw brings it back if it was dropped out).
        ///     Returns whether it started (not in the fade-out, or without stems).
        /// </summary>
        public bool StartStemSend(StemType channel) => BassPlayer.StartStemSend(channel);

        /// <summary>A dub channel's send let go: the send closes and the echoes ring out (after a throw the channel drops out).</summary>
        public void EndStemSend(StemType channel) => BassPlayer.EndStemSend(channel);

        /// <summary>Sets a dub channel's reverb send level (0 to 1) and saves it. It carries on to the next track.</summary>
        public void SetStemReverbLevel(StemType channel, float level)
        {
            BassPlayer.SetStemReverbLevel(channel, level);
            var percent = (int)Math.Round(BassPlayer.GetStemReverbLevel(channel) * 100);
            switch (channel)
            {
                case StemType.Vocals:
                    Settings.Default.DubReverbVocals = percent;
                    break;
                case StemType.Drums:
                    Settings.Default.DubReverbDrums = percent;
                    break;
                case StemType.Other:
                    Settings.Default.DubReverbOther = percent;
                    break;
                default:
                    return;
            }
        }

        /// <summary>Saves the reverb send levels (when a slider is let go: saving on every move would be slow).</summary>
        public void SaveStemReverbLevels() => Settings.Default.Save();

        /// <summary>The dub delay's length in notes (0.25 = a quarter note; 0 = bypassed).</summary>
        public decimal GetDubDelayNotes() => BassPlayer.DubDelayNotes;

        public void SetDubDelayNotes(decimal notes)
        {
            BassPlayer.DubDelayNotes = notes;
            Settings.Default.VocalSendDelayNotes = BassPlayer.DubDelayNotes;
            Settings.Default.Save();
        }

        /// <summary>
        ///     The dub delay's feedback (how long the echoes hang around), 0 to 1 across its plug-in's feedback knob.
        ///     Null when the plug-in has no feedback Shuffler knows (docs/audio-engine.md, "Delay plug-ins").
        /// </summary>
        public float? GetDubDelayFeedback() => BassPlayer.DubDelayHasFeedback ? BassPlayer.DubDelayFeedback : null;

        /// <summary>Sets the dub delay's feedback (0 to 1). Saved with <see cref="SaveDubDelayFeedback" />.</summary>
        public void SetDubDelayFeedback(float feedback)
        {
            BassPlayer.DubDelayFeedback = feedback;
            Settings.Default.DubDelayFeedback = (int)Math.Round(Math.Max(0f, Math.Min(1f, feedback)) * 100);
        }

        /// <summary>Saves the feedback (when its slider is let go).</summary>
        public void SaveDubDelayFeedback() => Settings.Default.Save();

        public void ImportExternalShufflerTracks(string folder) => Library.ImportExternalShufflerTracks(folder);

        public void ImportAndCleanLibrary() { Library.ImportTracks(); Library.CleanLibrary(); CollectionHelper.LoadFromDatabase(); }

        public void CleanLibrary() => Library.CleanLibrary();

        public void ImportTracks(string folder) { Library.ImportTracks(folder); CollectionHelper.LoadFromDatabase(); }

        public void RemoveShufflerDetails(Track track) => Library.RemoveShufflerDetails(track);

        public void UpdateTitle(Track track, string title, bool updateAxillaryFiles)
            => Library.UpdateTitle(track, title, updateAxillaryFiles);

        public List<Track> GetAllTracksForAlbum(string albumName)
            => Library.GetAllTracksForAlbum(albumName);

        public void UpdateAlbumArtist(string album, string newAlbumArtist)
            => Library.UpdateAlbumArtist(album, newAlbumArtist);

        public void UpdateArtist(List<Track> tracks, string newArtist)
            => Library.UpdateArtist(tracks, newArtist);

        public void RenameArtist(string oldArtist, string newArtist)
            => Library.RenameArtist(oldArtist, newArtist);

        public void UpdateGenre(List<Track> tracks, string newGenre)
            => Library.UpdateGenre(tracks, newGenre);

        public void RenameGenre(string oldGenre, string newGenre)
            => Library.RenameGenre(oldGenre, newGenre);

        public void UpdateAlbum(List<Track> tracks, string newAlbum)
            => Library.UpdateAlbum(tracks, newAlbum);

        public void RenameAlbum(string oldAlbum, string newAlbum)
            => Library.RenameAlbum(oldAlbum, newAlbum);

        public List<Track> GetDuplicateButDifferentShufflerTracks()
            => Library.GetDuplicateButDifferentShufflerTracks();

        public List<Track> GetAllShufflerTracks()
            => Library.GetTracks(shufflerFilter: Library.ShufflerFilter.ShufflerTracks);

        public List<Track> GetAllSampleTracks()
            => TrackSampleLibrary.GetAllTracks();

        // ── MixLibrary wrappers ─────────────────────────────────────────────

        public int GetMixInCount(Track track) => MixLibrary.GetMixInCount(track);

        public int GetMixInCount(Track track, int minimumLevel) => MixLibrary.GetMixInCount(track, minimumLevel);

        public int GetMixOutCount(Track track) => MixLibrary.GetMixOutCount(track);

        public int GetMixOutCount(Track track, int minimumLevel) => MixLibrary.GetMixOutCount(track, minimumLevel);

        public List<Track> GetLeastMixedShufflerTracks(int count, string collection = "", string excludeCollection = "")
        {
            var filter = new TrackFilter
            {
                Collection = collection,
                ExcludeCollection = excludeCollection,
                ShufflerFilter = Library.ShufflerFilter.ShufflerTracks
            };
            var tracks = GetTracks(filter);

            return tracks
                .Select(t => new
                {
                    Track = t,
                    Mixable = MixLibrary.GetUnrankedToCount(t) + MixLibrary.GetUnrankedFromCount(t),
                    Mixed = MixLibrary.GetMixOutCount(t, 3) + MixLibrary.GetMixInCount(t, 3)
                })
                .Where(x => x.Mixable > 0)
                .OrderBy(x => (double)x.Mixed / x.Mixable)
                .Take(count)
                .Select(x => x.Track)
                .ToList();
        }

        public Track GetRandomLeastMixedShufflerTrack(string collection = "", string excludeCollection = "")
        {
            var scored = GetLeastMixedShufflerTracks(int.MaxValue, collection, excludeCollection);
            if (scored == null || scored.Count == 0) return null;
            var candidateCount = Math.Max(1, (int)Math.Round(scored.Count * 0.1));
            return scored[new Random().Next(candidateCount)];
        }

        public string GetMixRankDescription(int rank) => MixLibrary.GetRankDescription(rank);

        public MixLibrary.MixRank GetMixRankFromDescription(string description) => MixLibrary.GetRankFromDescription(description);

        public void SetMixLibraryAvailableTracks(List<Track> tracks) { MixLibrary.AvailableTracks = tracks; }

        public string GetExtendedMixDescription(Track track1, Track track2)
            => MixLibrary.GetExtendedMixDescription(track1, track2);

        public int GetMixLevel(Track track1, Track track2)
            => MixLibrary.GetMixLevel(track1, track2);

        public void SetMixLevel(Track track1, Track track2, int level)
        {
            MixLibrary.SetMixLevel(track1, track2, level);
            OnMixRankChanged?.Invoke(this, new MixRankChangedEventArgs { FromTrack = track1, ToTrack = track2, MixRank = level });
        }

        // ── TrackSampleLibrary wrappers ─────────────────────────────────────

        public void ExportMixSectionsAsSamples(Track track) => TrackSampleLibrary.ExportMixSectionsAsSamples(track);

        public void ExportShufflerTracks(
            IEnumerable<Track> tracks,
            string destinationFolder,
            bool createSubfolder,
            Func<bool> isCancelled,
            Action<Track> onTrackStarted,
            Action<Track, string, string> onTrackError)
        {
            var exportFolder = destinationFolder;

            if (createSubfolder)
            {
                exportFolder = Path.Combine(destinationFolder,
                    FileSystemHelper.StripInvalidFileNameChars("Library"));

                if (!Directory.Exists(exportFolder))
                    Directory.CreateDirectory(exportFolder);
            }

            try
            {
                FileSystemHelper.DeleteFiles(exportFolder, "*.mp3;*.jpg", true);
            }
            catch
            {
                // ignored
            }

            foreach (var track in tracks.TakeWhile(_ => !isCancelled()))
            {
                onTrackStarted(track);

                var destinationFile = track.Filename.Replace(GetLibraryFolder(), exportFolder);
                var destinationSubFolder = Path.GetDirectoryName(destinationFile) + "";

                var albumArt = Path.Combine(Path.GetDirectoryName(track.Filename) + "", "folder.jpg");
                var destinationAlbumArt = Path.Combine(destinationSubFolder, "folder.jpg");

                try
                {
                    if (!Directory.Exists(destinationSubFolder))
                        Directory.CreateDirectory(destinationSubFolder);

                    if (!File.Exists(destinationAlbumArt) && File.Exists(albumArt))
                        FileSystemHelper.Copy(albumArt, destinationAlbumArt);

                    FileSystemHelper.Copy(track.Filename, destinationFile);
                    if (isCancelled()) break;
                }
                catch (Exception exception)
                {
                    onTrackError(track, exportFolder, exception.Message);

                    if (File.Exists(destinationFile))
                    {
                        try
                        {
                            File.Delete(destinationFile);
                        }
                        catch
                        {
                            // ignored
                        }
                    }
                }
            }

            SetExportPlaylistFolder(destinationFolder);
        }

        // ── Playlist file I/O ────────────────────────────────────────────────

        /// <summary>
        ///     Where <see cref="CaptureAudioDiagnostics" /> appends its reports.
        /// </summary>
        public static string AudioDiagnosticsFilename
        {
            get { return Path.Combine(ApplicationHelper.GetUserDataPath(), "Halloumi.Shuffler.AudioDiagnostics.log"); }
        }

        /// <summary>
        ///     Watches the audio output for a few seconds and reports what is playing, for tracking down
        ///     glitches such as clicking. The report is appended to <see cref="AudioDiagnosticsFilename" />.
        ///     Blocks for the sampling time, so call it off the UI thread.
        /// </summary>
        /// <returns>The report.</returns>
        public string CaptureAudioDiagnostics()
        {
            var report = BassPlayer.CaptureDiagnostics(3000);

            try
            {
                File.AppendAllText(AudioDiagnosticsFilename, report + Environment.NewLine + Environment.NewLine);
            }
            catch (IOException)
            {
                // the report is still returned
            }

            return report;
        }

        private static string WorkingPlaylistFilename
        {
            get { return Path.Combine(ApplicationHelper.GetUserDataPath(), "Halloumi.Shuffler.WorkingPlaylist.xml"); }
        }

        public void SaveWorkingPlaylist(List<string> trackDescriptions)
        {
            SafeFile.ToXmlFile<List<string>>(trackDescriptions, WorkingPlaylistFilename);
        }

        public List<string> LoadWorkingPlaylist()
        {
            if (!File.Exists(WorkingPlaylistFilename))
                return new List<string>();

            return SerializationHelper<List<string>>
                .FromXmlFile(WorkingPlaylistFilename)
                .Select(x => Library.GetTrackByDescription(x))
                .Where(x => x != null)
                .Select(x => x.Filename)
                .ToList();
        }

        public List<Track> GetTracksInPlaylist(string playlistName)
        {
            return CollectionHelper.GetTracksInPlaylistFile(playlistName);
        }

        public void SavePlaylist(string playlistFile, List<Track> tracks)
        {
            CollectionHelper.ExportPlaylist(playlistFile, tracks);
        }

        // ── Collection helpers ───────────────────────────────────────────────

        public IEnumerable<string> GetCollectionsTracksArentIn(List<Track> tracks)
            => CollectionHelper.GetCollectionsTracksArentIn(tracks);

        public IEnumerable<string> GetCollectionsForTracks(List<Track> tracks)
            => CollectionHelper.GetCollectionsForTracks(tracks);

        public void AddTracksToCollection(string collection, List<Track> tracks)
            => CollectionHelper.AddTracksToCollection(collection, tracks);

        public void RemoveTracksFromCollection(string collection, List<Track> tracks)
            => CollectionHelper.RemoveTracksFromCollection(collection, tracks);

        // ── MixableTracks display settings ───────────────────────────────────

        public MixableTracksDisplaySettings LoadMixableTracksSettings()
        {
            var s = Settings.Default;
            return new MixableTracksDisplaySettings
            {
                RankFilterIndex    = s.MixableRankFilterIndex,
                KeyRankFilterIndex = s.MixableKeyRankFilterIndex,
                ViewIndex          = s.MixableViewIndex,
                ExcludeQueued      = s.MixableTracksExcludeQueued
            };
        }

        public void SaveMixableTracksSettings(MixableTracksDisplaySettings settings)
        {
            Settings.Default.MixableRankFilterIndex     = settings.RankFilterIndex;
            Settings.Default.MixableKeyRankFilterIndex  = settings.KeyRankFilterIndex;
            Settings.Default.MixableViewIndex           = settings.ViewIndex;
            Settings.Default.MixableTracksExcludeQueued = settings.ExcludeQueued;
        }

        // ── Settings accessors ───────────────────────────────────────────────

        public decimal GetLoopVolume() => Settings.Default.LoopVolume;
        public void SetLoopVolume(decimal volume) { Settings.Default.LoopVolume = volume; Settings.Default.Save(); }

        public decimal GetVolume() => Settings.Default.Volume;
        public void SetVolume(decimal volume) { Settings.Default.Volume = volume; Settings.Default.Save(); }

        public decimal GetTrackFxDelayNotes() => Settings.Default.TrackFxDelayNotes;
        public bool GetEnableTrackFxAutomation() => Settings.Default.EnableTrackFxAutomation;

        public string GetAnalogXScratchFolder() => Settings.Default.AnalogXScratchFolder;
        public decimal GetSamplerDelayNotes() => Settings.Default.SamplerDelayNotes;

        public SoundOutput GetRawLoopOutput() => Settings.Default.RawLoopOutput;

        // ---------- loop browser (docs/loop-stems.md, "The loop browser") ----------

        /// <summary>True when CastingCouch's sample library is there to search.</summary>
        public bool IsLoopSampleLibraryAvailable() => LoopSampleIndex.IsAvailable;

        /// <summary>Where CastingCouch's sample library is expected.</summary>
        public string GetLoopSampleLibraryPath() => LoopSampleIndex.DatabasePath;

        /// <summary>The sample library's genre folders that have loops, most loops first.</summary>
        public List<string> GetLoopSampleGenres() => LoopSampleIndex.GetGenres();

        public List<LoopSample> SearchLoopSamples(LoopSampleQuery query) => LoopSampleIndex.Search(query);

        /// <summary>
        ///     The genre to open the loop browser on: the track's, if it matches a sample genre (ignoring case and
        ///     spaces), otherwise the last one searched. Empty for all.
        /// </summary>
        public string GetLoopBrowserGenre(string trackGenre, IEnumerable<string> sampleGenres)
        {
            var genres = sampleGenres.ToList();
            var simple = SimpleGenre(trackGenre);
            var match = simple.Length == 0 ? null : genres.FirstOrDefault(x => SimpleGenre(x) == simple);
            if (match != null) return match;

            var last = Settings.Default.LoopBrowserGenre ?? "";
            return genres.Contains(last) ? last : "";
        }

        public void SetLoopBrowserGenre(string genre)
        {
            if ((Settings.Default.LoopBrowserGenre ?? "") == (genre ?? "")) return;
            Settings.Default.LoopBrowserGenre = genre ?? "";
            Settings.Default.Save();
        }

        private static string SimpleGenre(string genre)
        {
            return new string((genre ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        /// <summary>A track's key as a root (0 = C) and mode. False when it has no key.</summary>
        public bool GetTrackKeyRoot(string filename, out int root, out bool minor)
        {
            var track = GetTrackByFilename(filename);
            return LoopSampleIndex.ParseTrackKey(track?.Key, out root, out minor);
        }

        /// <summary>The track's loop slots that hold a loop (docs/loop-stems.md, "Loop slots").</summary>
        public Dictionary<LoopSlotType, LoopSlot> GetLoopSlots(string filename)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            return track == null ? new Dictionary<LoopSlotType, LoopSlot>() : LoopSlots.Load(track.Description);
        }

        /// <summary>
        ///     Saves a loop slot straight away; null empties it and deletes its render. Loaded copies of the track
        ///     pick the change up.
        /// </summary>
        public void SaveLoopSlot(string filename, LoopSlotType type, LoopSlot slot)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) return;

            LoopSlots.Save(track.Description, type, slot);
            if (slot == null)
            {
                BassPlayer.ReleaseLoops(track.Artist, track.Title);
                LoopSlots.DeleteRender(track.Artist, track.Title, type);
            }
            BassPlayer.ReloadLoops(track.Artist, track.Title);
        }

        /// <summary>
        ///     Closes a track's loop renders wherever it's loaded, so they can be rendered again (on the UI thread,
        ///     before <see cref="RenderLoopSlot" />). <see cref="SaveLoopSlot" /> opens them again.
        /// </summary>
        public void ReleaseLoopRenders(string filename)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track != null) BassPlayer.ReleaseLoops(track.Artist, track.Title);
        }

        /// <summary>Opens a track's loop renders again wherever it's loaded (after a render failed).</summary>
        public void ReloadLoopRenders(string filename)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track != null) BassPlayer.ReloadLoops(track.Artist, track.Title);
        }

        // ---------- loop channels on the dub area (docs/loop-stems.md, "Playing them live") ----------

        /// <summary>What the current track's loop channels are doing, for the Stems panel.</summary>
        public LoopPlaybackState GetLoopPlayback() => new LoopPlaybackState
        {
            HasLoops = BassPlayer.CurrentTrackHasLoops,
            CanSwitch = BassPlayer.CanSwitchLoops,
            Status = BassPlayer.CurrentTrackLoopStatus,
            Channels = BassPlayer.GetLoopChannels()
        };

        public bool SetLoopChannelOn(LoopSlotType slot, bool on) => BassPlayer.SetLoopChannelOn(slot, on);

        public bool StartLoopSend(LoopSlotType slot) => BassPlayer.StartLoopSend(slot);

        public void EndLoopSend(LoopSlotType slot) => BassPlayer.EndLoopSend(slot);

        /// <summary>Sets a loop channel's reverb send level (0 to 1). It carries on to the next track; saved with <see cref="SaveStemReverbLevels" />.</summary>
        public void SetLoopReverbLevel(LoopSlotType slot, float level)
        {
            BassPlayer.SetLoopReverbLevel(slot, level);
            var levels = ParseLoopReverbLevels();
            levels[slot] = (int)Math.Round(BassPlayer.GetLoopReverbLevel(slot) * 100);
            Settings.Default.DubReverbLoops = string.Join(";", levels.Select(x => x.Key + "=" + x.Value));
        }

        private static Dictionary<LoopSlotType, int> ParseLoopReverbLevels()
        {
            var levels = new Dictionary<LoopSlotType, int>();
            foreach (var entry in (Settings.Default.DubReverbLoops ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split('=');
                if (parts.Length == 2 && Enum.TryParse(parts[0], out LoopSlotType slot) && int.TryParse(parts[1], out var level))
                    levels[slot] = level;
            }
            return levels;
        }

        /// <summary>
        ///     Renders a slot's loop over the whole track onto the tempo map, to its file next to the track's stems,
        ///     and records the map it was rendered against. Takes seconds: call it off the UI thread.
        /// </summary>
        public void RenderLoopSlot(string filename, LoopSlot slot, TempoMap map)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) throw new InvalidOperationException("The track file wasn't found.");
            LoopSlots.Render(slot, map, track.Filename, track.Artist, track.Title);
        }

        /// <summary>"" when the slot's render is there and was made against this map; otherwise why it needs rendering.</summary>
        public string GetLoopSlotRenderProblem(string filename, LoopSlot slot, TempoMap map)
        {
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) return "track not found";
            var file = LoopSlots.GetRenderFile(track.Artist, track.Title, slot.Type);
            if (file == null) return "no stems folder set";
            if (!File.Exists(file)) return "not rendered";
            return slot.RenderedMap == LoopSlots.MapStamp(map) ? "" : "out of date (the beat map has changed)";
        }

        /// <summary>
        ///     The beat map a track's loops are found and rendered against: its saved one (bar markers set in
        ///     Shuffler Details), or, without one, a steady tempo assumed from its fades (<paramref name="assumed" />),
        ///     which needs the track loaded in the mixer. Null if there's neither.
        /// </summary>
        public TempoMap GetLoopTempoMap(string filename, out bool assumed)
        {
            assumed = false;
            var track = GetTrackOrLoadNonLibrary(filename);
            if (track == null) return null;

            var saved = ExtendedAttributesHelper.GetTempoMap(track.Description);
            if (saved != null) return saved;

            var loaded = new[] { BassPlayer.CurrentTrack, BassPlayer.NextTrack, BassPlayer.PreviousTrack }
                .FirstOrDefault(x => x != null && x.IsAudioLoaded() &&
                                     string.Equals(x.Filename, filename, StringComparison.OrdinalIgnoreCase));
            var map = LoopSlots.AssumeSteadyTempo(loaded);
            assumed = map != null;
            return map;
        }

        /// <summary>The current track's file, whether it's playing and where, for the Find Loops window; null without one.</summary>
        public LoopAuditionTrack GetLoopAuditionTrack() => BassPlayer.GetLoopAuditionTrack();

        /// <summary>
        ///     Mixes rendered pieces of loop into the current track, if it's this file (null or none takes them out).
        ///     They're taken out by themselves when the current track changes.
        /// </summary>
        public void SetLoopAudition(string filename, RenderedLoop[] pieces, float level)
        {
            var current = BassPlayer.CurrentTrack;
            var isCurrent = current != null && string.Equals(current.Filename, filename, StringComparison.OrdinalIgnoreCase);
            BassPlayer.SetLoopAudition(isCurrent ? pieces : null, level);
        }

        public void SetLoopAuditionLevel(float level) => BassPlayer.SetLoopAuditionLevel(level);

        /// <summary>
        ///     Renders some bars of a loop onto a track's tempo map, for auditioning (docs/loop-stems.md, "Rendering").
        ///     Decodes the loop file, so call it off the UI thread.
        /// </summary>
        public RenderedLoop RenderLoopAudition(LoopSource loop, TempoMap map, string trackFile, int fromBar, int bars)
        {
            using (var renderer = LoopRenderer.ForTrack(loop, map, trackFile))
            {
                return renderer.RenderBars(fromBar, bars);
            }
        }

        /// <summary>
        ///     Where the named splitter was last dragged to, in pixels; 0 if it never has been.
        /// </summary>
        public int GetSplitterPosition(string name)
        {
            return ParseSplitterPositions().TryGetValue(name, out var position) ? position : 0;
        }

        /// <summary>
        ///     Remembers where the named splitter was dragged to (see Controls/SplitterMemory.cs).
        /// </summary>
        public void SetSplitterPosition(string name, int position)
        {
            var positions = ParseSplitterPositions();
            if (positions.TryGetValue(name, out var current) && current == position) return;

            positions[name] = position;
            Settings.Default.SplitterPositions = string.Join(";", positions.Select(x => x.Key + "=" + x.Value));
            Settings.Default.Save();
        }

        private static Dictionary<string, int> ParseSplitterPositions()
        {
            var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in (Settings.Default.SplitterPositions ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split('=');
                if (parts.Length == 2 && int.TryParse(parts[1], out var position))
                    positions[parts[0].Trim()] = position;
            }
            return positions;
        }
    }

    public class MixRankChangedEventArgs : EventArgs
    {
        public Track FromTrack { get; set; }
        public Track ToTrack { get; set; }
        public int MixRank { get; set; }
    }

    public class TrackMetadataChangedEventArgs : EventArgs
    {
        public string Filename { get; set; }
    }
}