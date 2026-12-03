using Halloumi.Shuffler.AudioEngine.Helpers;
using System.IO;
using Halloumi.Common.Helpers;
using Halloumi.Shuffler.AudioEngine.Channels;
using Halloumi.Shuffler.AudioEngine.Stems;
using Halloumi.Shuffler.AudioLibrary;

namespace Halloumi.Shuffler.Forms
{
    public class Settings
    {
        private static Settings _default;

        public Settings()
        {
            LibraryFolder = "";
            LoopLibraryFolder = "";
            StemsFolder = "";
            StemPreset = StemPreset.General;
            OutputBufferMilliseconds = 200;
            AsioDriver = "";
            AsioFirstChannel = 0;
            AsioBufferSamples = 512;
            ShufflerFolder = "";
            WaPluginsFolder = "";
            VstPluginsFolder = "";
            WaPlugin = "";
            FormStateSettings = "";
            SplitterPositions = "";
            LoopBrowserGenre = "";
            MinimizeToTray = true;
            LimitSongLength = true;
            ExportPlaylistFolder = "";
            ExportStemsFolder = "";
            Volume = 100;
            LoopVolume = 100;
            ShowMixableTracks = false;
            AnalogXScratchFolder = "";
            KeyFinderFolder = "";
            MainMixerVstPlugin = "";
            MainMixerVstPlugin2 = "";
            SamplerVstPlugin = "";
            TrackVstPlugin = "";
            TrackFxvstPlugin = "";
            SamplerVstPlugin2 = "";
            TrackFxvstPlugin2 = "";
            MainMixerVstPluginParameters = "";
            MainMixerVstPlugin2Parameters = "";
            SamplerVstPluginParameters = "";
            TrackVstPluginParameters = "";
            TrackFxvstPluginParameters = "";
            SamplerVstPlugin2Parameters = "";
            TrackFxvstPlugin2Parameters = "";
            CutSamplerBass = true;
            BypassSamplerEffect1 = false;
            BypassSamplerEffect2 = false;
            SamplerDelayNotes = 0.25M;
            BypassTrackFxEffect1 = false;
            BypassTrackFxEffect2 = false;
            TrackFxDelayNotes = 0.25M;
            VocalSendVstPlugin = "";
            VocalSendVstPluginParameters = "";
            VocalSendDelayNotes = 0.25M;
            DubReverbVstPlugin = "";
            DubReverbVstPluginParameters = "";
            DubReverbVocals = 0;
            DubReverbDrums = 0;
            DubReverbOther = 0;
            DubReverbLoops = "";
            DubDelayFeedback = -1;
            DubReverbGain = 0;
            SamplerOutput = SoundOutput.Speakers;
            TrackOutput = SoundOutput.Speakers;
            MonitorVolume = 5;
            MixableRankFilterIndex = 0;
            MixableKeyRankFilterIndex = 0;
            MixableViewIndex = 0;
            RawLoopOutput = SoundOutput.Speakers;
            EnableTrackFxAutomation = true;
            EnableSampleAutomation = true;
            ShufflerMode = TrackSelector.MixStrategy.None;
            UpdateLibraryOnStartup = true;
            AlbumArtShown = true;
            ImportShufflerFilesFolder = "";
            RecentFiles = "";
            ShowTrackDetails = true;
            ShowPlayer = true;
            SkipToFadeOutBeats = 1;
            UnrankedBpmVariance = 5M;
        }

        public static Settings Default
        {
            get { return _default ?? (_default = LoadSetttings()); }
        }

        public string LibraryFolder { get; set; }

        public string LoopLibraryFolder { get; set; }

        /// <summary>
        ///     The stems library: &lt;StemsFolder&gt;\&lt;Artist&gt;\&lt;Title&gt; [Vocals].flac. Empty means no stems.
        /// </summary>
        public string StemsFolder { get; set; }

        /// <summary>Last-used stem separation model preset (General = BS-Roformer, Rock = RiffForge, Metal = RiffForge + Inst V1e blended).</summary>
        public StemPreset StemPreset { get; set; }

        /// <summary>Create Stems last split the stems into drums, bass and other too.</summary>
        public bool SplitStems { get; set; }

        /// <summary>
        ///     How much audio is queued ahead of the speakers (ms). Lower: pause, stems and sends respond sooner, but a
        ///     busy machine can crackle. Takes effect when Shuffler restarts.
        /// </summary>
        public int OutputBufferMilliseconds { get; set; }

        /// <summary>
        ///     The ASIO driver the main output plays through (an audio interface's, such as the Focusrite's). Empty
        ///     plays to the default Windows device. Takes effect when Shuffler restarts; if the driver is missing then,
        ///     the Windows device is used.
        /// </summary>
        public string AsioDriver { get; set; }

        /// <summary>The left output of the ASIO output pair (0 = outputs 1 and 2).</summary>
        public int AsioFirstChannel { get; set; }

        /// <summary>
        ///     The ASIO buffer size in samples. Smaller responds sooner; bigger leaves more room before a click.
        /// </summary>
        public int AsioBufferSamples { get; set; }

        public string ShufflerFolder { get; set; }

        public string WaPluginsFolder { get; set; }

        public string VstPluginsFolder { get; set; }

        public string MainMixerVstPlugin { get; set; }

        public string MainMixerVstPlugin2 { get; set; }

        public string WaPlugin { get; set; }

        public string SamplerVstPlugin { get; set; }

        public string TrackVstPlugin { get; set; }

        public string TrackFxvstPlugin { get; set; }

        public string SamplerVstPlugin2 { get; set; }

        public string TrackFxvstPlugin2 { get; set; }

        public string MainMixerVstPluginParameters { get; set; }

        public string MainMixerVstPlugin2Parameters { get; set; }

        public string SamplerVstPluginParameters { get; set; }

        public string TrackVstPluginParameters { get; set; }

        public string TrackFxvstPluginParameters { get; set; }

        public string SamplerVstPlugin2Parameters { get; set; }

        public string TrackFxvstPlugin2Parameters { get; set; }

        public string FormStateSettings { get; set; }

        /// <summary>
        ///     Where each remembered splitter was last dragged to, in pixels, as "Name=position;Name=position"
        ///     (e.g. "Mixer.Waveform=420;Library.Columns=860"). See Controls/SplitterMemory.cs. A splitter that
        ///     isn't listed sits at its default.
        /// </summary>
        public string SplitterPositions { get; set; }

        public bool MinimizeToTray { get; set; }

        public bool LimitSongLength { get; set; }

        public string ExportPlaylistFolder { get; set; }

        /// <summary>The folder stems were last exported to as WAVs (Export Stems).</summary>
        public string ExportStemsFolder { get; set; }

        /// <summary>Export Stems leaves out the vocals (for instrumental versions). Missing in older settings: false.</summary>
        public bool ExportStemsWithoutVocals { get; set; }

        public decimal Volume { get; set; }

        public bool ShowMixableTracks { get; set; }

        public string AnalogXScratchFolder { get; set; }

        public string KeyFinderFolder { get; set; }

        public bool CutSamplerBass { get; set; }

        public bool BypassSamplerEffect1 { get; set; }

        public bool BypassSamplerEffect2 { get; set; }

        public decimal SamplerDelayNotes { get; set; }

        public bool BypassTrackFxEffect1 { get; set; }

        public bool BypassTrackFxEffect2 { get; set; }

        public decimal TrackFxDelayNotes { get; set; }

        /// <summary>The dub delay's VST plug-in (docs/stems.md). Named for the vocal send it was before.</summary>
        public string VocalSendVstPlugin { get; set; }

        public string VocalSendVstPluginParameters { get; set; }

        /// <summary>The dub delay's length in notes (0.25 = a quarter note; 0 = bypassed).</summary>
        public decimal VocalSendDelayNotes { get; set; }

        /// <summary>The dub reverb's VST plug-in (docs/stems.md).</summary>
        public string DubReverbVstPlugin { get; set; }

        public string DubReverbVstPluginParameters { get; set; }

        /// <summary>The vocals' reverb send level, 0 to 100.</summary>
        public int DubReverbVocals { get; set; }

        /// <summary>The drums' reverb send level, 0 to 100.</summary>
        public int DubReverbDrums { get; set; }

        /// <summary>The other stem's reverb send level, 0 to 100.</summary>
        public int DubReverbOther { get; set; }

        /// <summary>The loop channels' reverb send levels, as "Perc1=20;Extra1=35" (percent; docs/loop-stems.md).</summary>
        public string DubReverbLoops { get; set; }

        /// <summary>The dub delay's feedback, 0 to 100 across its plug-in's feedback knob; -1: the plug-in's own setting.</summary>
        public int DubDelayFeedback { get; set; }

        /// <summary>The dub reverb's boost in dB, after its plug-in (Plugin Settings), 0 to 24.</summary>
        public int DubReverbGain { get; set; }

        public SoundOutput SamplerOutput { get; set; }

        public SoundOutput TrackOutput { get; set; }

        public int MonitorVolume { get; set; }

        public int MixableRankFilterIndex { get; set; }

        public int MixableViewIndex { get; set; }

        public int MixableKeyRankFilterIndex { get; set; }

        public bool MixableTracksExcludeQueued { get; set; }

        public SoundOutput RawLoopOutput { get; set; }

        /// <summary>The genre folder the Find Loops window last searched (docs/loop-stems.md, "Filters"); empty for all.</summary>
        public string LoopBrowserGenre { get; set; }

        public bool EnableTrackFxAutomation { get; set; }

        public bool EnableSampleAutomation { get; set; }

        public bool VisualsShown { get; set; }

        /// <summary>
        ///     True when the Mixer view's waveform strip is hidden (View > Mixer Waveform).
        /// </summary>
        public bool MixOverviewHidden { get; set; }

        public bool AlbumArtShown { get; set; }

        public bool SkipAfterMix { get; set; }

        public int SkipToFadeOutBeats { get; set; }

        public decimal UnrankedBpmVariance { get; set; }

        public TrackSelector.MixStrategy ShufflerMode { get; set; }

        public bool UpdateLibraryOnStartup { get; set; }

        public string ImportShufflerFilesFolder { get; set; }

        public string RecentFiles { get; set; }
        public bool ShowTrackDetails { get; set; }
        public bool ShowPlayer { get; set; }
        public decimal LoopVolume { get; set; }

        public bool ShuffleAfterShuffling { get; set; }

        public bool Mono { get; set; }

        private static Settings LoadSetttings()
        {
            var settings = new Settings();
            try
            {
                var filename = Path.Combine(ApplicationHelper.GetUserDataPath(), "Halloumi.Shuffler.Settings.xml");
                if (File.Exists(filename))
                    settings = SerializationHelper<Settings>.FromXmlFile(filename);
            }
            catch
            {
                // ignored
            }

            return settings;
        }

        public void Save()
        {
            var filename = Path.Combine(ApplicationHelper.GetUserDataPath(), "Halloumi.Shuffler.Settings.xml");
            SafeFile.ToXmlFile<Settings>(this, filename);
        }
    }
}