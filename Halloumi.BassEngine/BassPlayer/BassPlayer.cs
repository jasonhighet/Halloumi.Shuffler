using System;
using System.Collections.Generic;
using Halloumi.Shuffler.AudioEngine.Channels;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Plugins;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     The audio engine's public face. It builds the components below and passes calls through
    ///     to them; it holds no logic of its own.
    ///     <list type="bullet">
    ///         <item><see cref="MixingDesk" /> - every mixer channel, output routing, plug-in slots</item>
    ///         <item><see cref="TrackLoader" /> - loading tracks and their audio</item>
    ///         <item><see cref="Playback" /> - track slots, play/pause, seeking, transitions</item>
    ///         <item><see cref="ManualMixer" /> - manual mix mode and extended-mix recording</item>
    ///         <item><see cref="TrackFxSend" /> - the track FX send</item>
    ///         <item><see cref="Sampler" /> - samples</item>
    ///         <item><see cref="AutomationPlayer" /> - playing and editing saved automation</item>
    ///         <item><see cref="RawLooper" /> - looping a section of a track</item>
    ///         <item><see cref="StemPlayer" /> - dub mode: the current track's stems (docs/stems.md)</item>
    ///     </list>
    ///     BASS syncs reach the components through <see cref="SyncDispatcher" />; each component
    ///     registers the sync types it handles.
    /// </summary>
    public class BassPlayer : IDisposable, IBpmProvider
    {
        private readonly MixingDesk _desk;
        private readonly TrackDeck _deck = new TrackDeck();
        private readonly TriggerRecorder _recorder = new TriggerRecorder();
        private readonly TrackLoader _loader;
        private readonly TrackFxSend _fxSend;
        private readonly Sampler _sampler;
        private readonly RawLooper _rawLooper;
        private readonly AutomationPlayer _automation;
        private readonly ManualMixer _manualMixer;
        private readonly BackgroundQueue _background = new BackgroundQueue();
        private readonly Playback _playback;
        private readonly StemPlayer _stems;
        private readonly LoopPlayer _loops;
        private readonly AudioDiagnostics _diagnostics;

        public BassPlayer()
            : this(IntPtr.Zero)
        {
        }

        public BassPlayer(IntPtr windowHandle)
        {
            AudioEngineHelper.StartAudioEngine(windowHandle);

            _desk = new MixingDesk(this);
            var syncs = new SyncDispatcher(_deck.FindByChannel);

            _loader = new TrackLoader(_desk);
            _fxSend = new TrackFxSend(_desk, _deck, _recorder);
            _sampler = new Sampler(this, _desk, _deck, _recorder);
            _rawLooper = new RawLooper(_desk, _loader, syncs);
            _automation = new AutomationPlayer(syncs, _deck, _fxSend, _sampler, _recorder,
                () => _playback.ResetTrackSyncPositions());
            _manualMixer = new ManualMixer(_deck, _loader.FadeDefaults, _recorder,
                () => _playback.PlayState == PlayState.Playing);
            _playback = new Playback(_desk, _deck, _loader, syncs, _automation, _sampler, _fxSend, _manualMixer,
                _background);
            _diagnostics = new AudioDiagnostics(_desk, _deck, _loader, _sampler);
            _stems = new StemPlayer(_deck, _loader, _desk, _playback);
            _loops = new LoopPlayer(_deck, _loader, _desk, _playback, () => _rawLooper.Track);

            _sampler.SamplesChanged += (sender, e) => OnTrackSamplesChanged?.Invoke(this, e);

            ExtendedAttributesHelper.ShufflerFolder = "";
        }

        public void Dispose() => Dispose(null);

        /// <param name="step">Called after each step with what was done, for timing the shutdown.</param>
        public void Dispose(Action<string> step)
        {
            _playback.Stop();
            step?.Invoke("playback stopped");

            // let queued work (events, freeing audio) finish before the audio is freed
            _background.WaitUntilIdle(2000);
            step?.Invoke("background work finished (gives up at 2 s)");

            _desk.StopWaPluginsForExit();
            _desk.UnloadAllVstPlugins();
            step?.Invoke("VST plug-ins unloaded");

            _loader.UnloadAll();
            step?.Invoke("track audio freed");

            AudioEngineHelper.StopAudioEngine();
            step?.Invoke("audio engine stopped");
        }

        // ---------- events ----------

        /// <summary>
        ///     Raised when a new track becomes current. The sender is the current track. When a
        ///     transition causes it, it arrives on a background thread just after the transition starts.
        /// </summary>
        public event EventHandler OnTrackChange
        {
            add { _playback.TrackChanged += value; }
            remove { _playback.TrackChanged -= value; }
        }

        /// <summary>Raised when a track is queued. The sender is the current track.</summary>
        public event EventHandler OnTrackQueued
        {
            add { _playback.TrackQueued += value; }
            remove { _playback.TrackQueued -= value; }
        }

        /// <summary>
        ///     Raised when the current track's fade-in ends (on a background thread), or when a manual
        ///     mix is recorded.
        /// </summary>
        public event EventHandler OnEndFadeIn
        {
            add
            {
                _playback.FadeInEnded += value;
                _manualMixer.MixRecorded += value;
            }
            remove
            {
                _playback.FadeInEnded -= value;
                _manualMixer.MixRecorded -= value;
            }
        }

        /// <summary>Raised when playback skips to the end or to the fade-out.</summary>
        public event EventHandler OnSkipToEnd
        {
            add { _playback.SkippedToEnd += value; }
            remove { _playback.SkippedToEnd -= value; }
        }

        public event EventHandler OnManualMixModeChanged
        {
            add { _manualMixer.ModeChanged += value; }
            remove { _manualMixer.ModeChanged -= value; }
        }

        public event EventHandler OnManualMixVolumeChanged
        {
            add { _manualMixer.VolumeChanged += value; }
            remove { _manualMixer.VolumeChanged -= value; }
        }

        /// <summary>Raised when the mixer volume is set. The sender is the current track.</summary>
        public event EventHandler OnVolumeChanged;

        /// <summary>Raised (on a worker thread) when the loaded samples change. The sender is this player.</summary>
        public event EventHandler OnTrackSamplesChanged;

        /// <summary>
        ///     Raised when the current track's dub channels or sends change, or a track change resets them (on a
        ///     worker thread then). The sender is the current track.
        /// </summary>
        public event EventHandler OnStemsChanged
        {
            add { _stems.StemsChanged += value; }
            remove { _stems.StemsChanged -= value; }
        }

        // ---------- tracks ----------

        public Track CurrentTrack => _deck.Current;

        public Track NextTrack => _deck.Next;

        public Track PreviousTrack => _deck.Previous;

        public Track LoadTrack(string filename) => _loader.LoadTrack(filename);

        public Track LoadTrackAndAudio(string filename) => _loader.LoadTrackAndAudio(filename);

        public bool IsTrackLoaded(string filename) => _loader.IsTrackLoaded(filename);

        /// <summary>Measures an mp3's ReplayGain 2.0 and tags it, unless it already has it (slow: off the UI thread).</summary>
        public ReplayGain.Status MeasureReplayGain(string filename) => _loader.MeasureReplayGain(filename);

        public Track LoadTrackAudioData(Track track) => _loader.LoadTrackAudioData(track);

        public void UnloadTrackAudioData(Track track) => _loader.UnloadTrackAudioData(track);

        public void ReloadTrack(string filename) => _playback.ReloadTrack(filename);

        public Track QueueTrack(string filename) => _playback.QueueTrack(filename);

        public void QueueTrack(Track track) => _playback.QueueTrack(track);

        public void PreloadTrack(string filename) => _playback.PreloadTrack(filename);

        public void ClearTracks() => _playback.ClearTracks();

        // ---------- stems (dub mode) ----------

        /// <summary>True when the current track has stems that can be played.</summary>
        public bool CurrentTrackHasStems => _stems.HasStems;

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string CurrentTrackStemStatus => _stems.Status;

        /// <summary>True while the current track has stems and hasn't reached its fade-out (its fade-in included).</summary>
        public bool CanSwitchStems => _stems.CanSwitch;

        /// <summary>The current track's dub channels and what each is doing. Empty without stems.</summary>
        public List<Stems.StemChannelState> GetStemChannels() => _stems.GetChannels();

        /// <summary>Drops one of the current track's dub channels out, or brings it back. Returns whether it was set.</summary>
        public bool SetStemChannelOn(Stems.StemType channel, bool on) => _stems.SetChannelOn(channel, on);

        /// <summary>A dub channel's send pressed: it goes to the dub delay. Returns whether it started.</summary>
        public bool StartStemSend(Stems.StemType channel) => _stems.StartSend(channel);

        /// <summary>A dub channel's send let go: the send closes (a throw then drops the channel out).</summary>
        public void EndStemSend(Stems.StemType channel) => _stems.EndSend(channel);

        /// <summary>A dub channel's reverb send level, 0 to 1 (the desk's: it carries on to the next track).</summary>
        public float GetStemReverbLevel(Stems.StemType channel) => _stems.GetReverbLevel(channel);

        public void SetStemReverbLevel(Stems.StemType channel, float level) => _stems.SetReverbLevel(channel, level);

        /// <summary>Opens a track's stems again after they were created (if its audio is loaded).</summary>
        public void ReloadStems(string filename) => _stems.Reload(filename);

        // ---------- loop channels (LoopPlayer, docs/loop-stems.md "Playing them live") ----------

        public bool CurrentTrackHasLoops => _loops.HasLoops;

        public string CurrentTrackLoopStatus => _loops.Status;

        public bool CanSwitchLoops => _loops.CanSwitch;

        public List<Loops.LoopChannelState> GetLoopChannels() => _loops.GetChannels();

        public bool SetLoopChannelOn(Loops.LoopSlotType slot, bool on) => _loops.SetChannelOn(slot, on);

        public bool StartLoopSend(Loops.LoopSlotType slot) => _loops.StartSend(slot);

        public void EndLoopSend(Loops.LoopSlotType slot) => _loops.EndSend(slot);

        public float GetLoopReverbLevel(Loops.LoopSlotType slot) => _loops.GetReverbLevel(slot);

        public void SetLoopReverbLevel(Loops.LoopSlotType slot, float level) => _loops.SetReverbLevel(slot, level);

        /// <summary>Closes a track's loop renders on every loaded copy, so they can be written again.</summary>
        public void ReleaseLoops(string artist, string title) => _loops.Release(artist, title);

        /// <summary>Opens a track's loop renders again on every loaded copy (after rendering or removing one).</summary>
        public void ReloadLoops(string artist, string title) => _loops.Reload(artist, title);

        /// <summary>Where the current track is, for auditioning loops over it (Find Loops); null without one.</summary>
        public Loops.LoopAuditionTrack GetLoopAuditionTrack() => _loops.GetAuditionTrack();

        /// <summary>
        ///     Mixes rendered pieces of loop into the current track where they belong (Find Loops). Null or none
        ///     takes them out; so does the current track changing.
        /// </summary>
        public void SetLoopAudition(Loops.RenderedLoop[] pieces, float level) => _loops.SetAudition(pieces, level);

        public void SetLoopAuditionLevel(float level) => _loops.SetAuditionLevel(level);

        /// <summary>The dub delay's length in notes (0.25 = a quarter note; 0 = bypassed).</summary>
        public decimal DubDelayNotes
        {
            get { return _stems.DelayNotes; }
            set { _stems.DelayNotes = value; }
        }

        /// <summary>The dub delay's feedback, 0 to 1 across its plug-in's feedback knob (null: none known).</summary>
        public float? DubDelayFeedback
        {
            get { return _stems.DelayFeedback; }
            set { _stems.DelayFeedback = value; }
        }

        /// <summary>
        ///     A boost (dB) on the dub reverb's output, after its plug-in: a per-slot setting in Plugin Settings,
        ///     because a reverb at 100% wet is much quieter than the dry track.
        /// </summary>
        public float DubReverbGain
        {
            get { return _desk.DubReverbMixer.Gain; }
            set { _desk.DubReverbMixer.Gain = value; }
        }

        /// <summary>Whether the dub delay's plug-in has a feedback Shuffler can move.</summary>
        public bool DubDelayHasFeedback => _stems.HasDelayFeedback;

        // ---------- playback ----------

        public PlayState PlayState => _playback.PlayState;

        public bool IsPlaying() => _playback.IsPlaying();

        public void Play() => _playback.Play();

        public void Pause() => _playback.Pause();

        public void Stop() => _playback.Stop();

        public void ForcePlay(string filename) => _playback.ForcePlay(filename);

        public void ForcePlay(Track track) => _playback.ForcePlay(track.Filename);

        public TrackPosition GetTrackPosition() => _playback.GetTrackPosition();

        public MixOverview GetMixOverview() => _playback.GetMixOverview();

        public bool MoveFadeOut(int sections) => _playback.MoveFadeOut(sections);

        public bool MoveFadeIn(int sections) => _playback.MoveFadeIn(sections);

        public void SetAdjustedTrackPosition(long position) => _playback.SetAdjustedTrackPosition(position);

        public void JumpBack() => _playback.JumpBack();

        public void SkipToEnd() => _playback.SkipToEnd();

        public void SkipToFadeOut() => _playback.SkipToFadeOut();

        public int SkipToFadeOutBeats
        {
            get { return _playback.SkipToFadeOutBeats; }
            set { _playback.SkipToFadeOutBeats = value; }
        }

        public decimal GetCurrentBpm() => _playback == null ? BpmHelper.NormaliseBpm(100M) : _playback.GetCurrentBpm();

        public bool LoopFadeInForever
        {
            get { return _playback.LoopFadeInForever; }
            set { _playback.LoopFadeInForever = value; }
        }

        /// <summary>
        ///     If true, the current track loops from its fade-out back to its fade-in, at full volume, instead of
        ///     mixing into the next track.
        /// </summary>
        public bool LoopTrack
        {
            get { return _playback.LoopTrack; }
            set { _playback.LoopTrack = value; }
        }

        /// <summary>Raised when <see cref="LoopTrack" /> changes; may arrive on a worker thread.</summary>
        public event EventHandler OnLoopTrackChanged
        {
            add { _playback.LoopTrackChanged += value; }
            remove { _playback.LoopTrackChanged -= value; }
        }

        // ---------- fades ----------

        public bool LimitSongLength
        {
            get { return _loader.FadeDefaults.LimitSongLength; }
            set { _loader.FadeDefaults.LimitSongLength = value; }
        }

        /// <summary>Maximum song length in seconds when LimitSongLength is set.</summary>
        public double MaxSongLength
        {
            get { return _loader.FadeDefaults.MaxSongLength; }
            set { _loader.FadeDefaults.MaxSongLength = value; }
        }

        public void SetConservativeFadeOutSettings() => _playback.SetConservativeFadeOutSettings();

        public void ForceFadeNow(ForceFadeType fadeType) => _playback.ForceFadeNow(fadeType);

        public void PowerOffCurrentTrack() => _playback.PowerOffCurrentTrack();

        public bool HasExtendedMixAttributes(Track fadeOutTrack, Track fadeInTrack) =>
            _playback.HasExtendedMixAttributes(fadeOutTrack, fadeInTrack);

        public ExtendedFadeType GetExtendedFadeType(Track fromTrack, Track toTrack) =>
            _playback.GetExtendedFadeType(fromTrack, toTrack);

        public double GetExtendedFadeOutLength(Track fromTrack, Track toTrack) =>
            _playback.GetExtendedFadeOutLength(fromTrack, toTrack);

        // ---------- manual mixing ----------

        public bool IsManualMixMode => _manualMixer.IsOn;

        /// <summary>In manual mix mode, the fade type for the transition out of the current track.</summary>
        public ExtendedFadeType CurrentManualExtendedFadeType
        {
            get { return _manualMixer.FadeTypeOut; }
            set { _manualMixer.FadeTypeOut = value; }
        }

        public void ToggleManualMixMode() => _manualMixer.Toggle();

        public void EnableManualMixMode() => _manualMixer.Enable();

        public void DisableManualMixMode() => _manualMixer.Disable();

        public void SetManualMixVolume(decimal value) => _manualMixer.SetVolume(value);

        public decimal GetManualMixVolume() => _manualMixer.GetVolume();

        public void PowerOffPreviousTrack() => _manualMixer.PowerOffPreviousTrack();

        public void PausePreviousTrack() => _manualMixer.PausePreviousTrack();

        public void SaveExtendedMix() => _manualMixer.SaveMix();

        public void ClearExtendedMix() => _manualMixer.ClearMix();

        // ---------- volume and outputs ----------

        /// <summary>Gets or sets the BASS output volume (0 - 100).</summary>
        public decimal Volume
        {
            get { return AudioEngineHelper.Volume; }
            set { AudioEngineHelper.Volume = value; }
        }

        public SpeakerOutputChannel SpeakerOutput => _desk.SpeakerOutput;

        public MonitorOutputChannel MonitorOutput => _desk.MonitorOutput;

        public SoundOutput TrackOutput
        {
            get { return _desk.TrackOutput; }
            set { _desk.TrackOutput = value; }
        }

        public SoundOutput SamplerOutput
        {
            get { return _desk.SamplerOutput; }
            set { _desk.SamplerOutput = value; }
        }

        public SoundOutput RawLoopOutput
        {
            get { return _desk.RawLoopOutput; }
            set { _desk.RawLoopOutput = value; }
        }

        /// <summary>Gets the output levels (0 - 32768).</summary>
        public VolumeLevels GetVolumeLevels() => _desk.GetVolumeLevels();

        /// <summary>
        ///     A decode channel of what is being heard, for drawing visuals (spectrum, levels). Read this, never
        ///     <see cref="SpeakerOutput" /> itself.
        /// </summary>
        public int VisualsChannelId => _desk.VisualsChannelId;

        /// <summary>
        ///     Watches the output buffer for a while, then reports what is playing, for tracking down
        ///     glitches. Blocks for the sampling time, so call it off the UI thread.
        /// </summary>
        public string CaptureDiagnostics(int sampleMilliseconds) => _diagnostics.Capture(sampleMilliseconds);

        public decimal GetMixerVolume() => _desk.SpeakerOutput.GetVolume();

        public void SetMixerVolume(decimal volume)
        {
            _desk.SpeakerOutput.SetVolume(volume);
            OnVolumeChanged?.Invoke(CurrentTrack, EventArgs.Empty);
        }

        public decimal GetMonitorVolume() => _desk.MonitorOutput.GetVolume();

        public void SetMonitorVolume(decimal volume) => _desk.MonitorOutput.SetVolume(volume);

        /// <summary>Gets or sets whether the speaker and monitor outputs play in mono.</summary>
        public bool Mono
        {
            get { return _desk.Mono; }
            set { _desk.Mono = value; }
        }

        // ---------- plug-ins ----------

        public VstPlugin GetVstPlugin(PluginChannel channel, int index) => _desk.GetVstPlugin(channel, index);

        public VstPlugin LoadVstPlugin(PluginChannel channel, string location, int index) =>
            _desk.LoadVstPlugin(channel, location, index);

        public void ClearVstPlugin(PluginChannel channel, int index) => _desk.ClearVstPlugin(channel, index);

        /// <summary>
        ///     False when a plug-in slot is switched off in Plugin Settings: its plug-in stays loaded, with its
        ///     settings, but is bypassed.
        /// </summary>
        public bool IsVstPluginEnabled(VstPluginSlot slot) => _desk.IsVstPluginEnabled(slot);

        public void SetVstPluginEnabled(VstPluginSlot slot, bool enabled) => _desk.SetVstPluginEnabled(slot, enabled);

        /// <summary>The slots switched off, as their names ("Main 1,Sampler 2"), for saving in the settings.</summary>
        public string DisabledVstPluginSlots
        {
            get => _desk.DisabledVstPluginSlots;
            set => _desk.DisabledVstPluginSlots = value;
        }

        // Named slot members, kept for the plug-in settings screen.

        public VstPlugin MainVstPlugin => GetVstPlugin(PluginChannel.Main, 0);
        public VstPlugin MainVstPlugin2 => GetVstPlugin(PluginChannel.Main, 1);
        public VstPlugin MainDspVstPlugin => GetVstPlugin(VstPluginSlot.MainDsp.Channel, VstPluginSlot.MainDsp.Index);
        public VstPlugin SamplerVstPlugin => GetVstPlugin(PluginChannel.Sampler, 0);
        public VstPlugin SamplerVstPlugin2 => GetVstPlugin(PluginChannel.Sampler, 1);
        public VstPlugin TrackVstPlugin => GetVstPlugin(PluginChannel.Tracks, 0);
        public VstPlugin TrackSendFxVstPlugin => GetVstPlugin(PluginChannel.TrackSendFx, 0);
        public VstPlugin TrackSendFxVstPlugin2 => GetVstPlugin(PluginChannel.TrackSendFx, 1);
        public VstPlugin DubDelayVstPlugin => GetVstPlugin(PluginChannel.DubDelay, 0);
        public VstPlugin DubReverbVstPlugin => GetVstPlugin(PluginChannel.DubReverb, 0);

        public VstPlugin LoadMainVstPlugin(string location, int index) => LoadVstPlugin(PluginChannel.Main, location, index);
        public VstPlugin LoadMainDspVstPlugin(string location) => LoadVstPlugin(VstPluginSlot.MainDsp.Channel, location, VstPluginSlot.MainDsp.Index);
        public VstPlugin LoadSamplerVstPlugin(string location, int index) => LoadVstPlugin(PluginChannel.Sampler, location, index);
        public VstPlugin LoadTracksVstPlugin(string location, int index) => LoadVstPlugin(PluginChannel.Tracks, location, index);
        public VstPlugin LoadTrackSendFxvstPlugin(string location, int index) => LoadVstPlugin(PluginChannel.TrackSendFx, location, index);
        public VstPlugin LoadDubDelayVstPlugin(string location) => LoadVstPlugin(PluginChannel.DubDelay, location, 0);
        public VstPlugin LoadDubReverbVstPlugin(string location) => LoadVstPlugin(PluginChannel.DubReverb, location, 0);

        public void ClearMainVstPlugin(int index) => ClearVstPlugin(PluginChannel.Main, index);
        public void ClearMainDspVstPlugin() => ClearVstPlugin(VstPluginSlot.MainDsp.Channel, VstPluginSlot.MainDsp.Index);
        public void ClearSamplerVstPlugin(int index) => ClearVstPlugin(PluginChannel.Sampler, index);
        public void ClearTracksVstPlugin(int index) => ClearVstPlugin(PluginChannel.Tracks, index);
        public void ClearTrackSendFxvstPlugin(int index) => ClearVstPlugin(PluginChannel.TrackSendFx, index);
        public void ClearDubDelayVstPlugin() => ClearVstPlugin(PluginChannel.DubDelay, 0);
        public void ClearDubReverbVstPlugin() => ClearVstPlugin(PluginChannel.DubReverb, 0);

        public WaPlugin WaPlugin => _desk.WaPlugin;

        /// <summary>
        ///     Loads a WinAmp DSP plug-in onto the main output (pausing playback while it loads).
        /// </summary>
        public WaPlugin LoadWaPlugin(string location)
        {
            var playing = PlayState == PlayState.Playing;
            if (playing) Pause();

            var plugin = _desk.LoadWaPlugin(location);

            if (playing) Play();

            return plugin;
        }

        public void UnloadAllWaPlugins() => _desk.UnloadAllWaPlugins();

        public void StopWaPluginsForExit() => _desk.StopWaPluginsForExit();

        // ---------- track FX send ----------

        public decimal TrackSendFxDelayNotes
        {
            get { return _fxSend.DelayNotes; }
            set { _fxSend.DelayNotes = value; }
        }

        public void StartTrackFxSend() => _fxSend.Start();

        public void StartTrackFxSendHalf() => _fxSend.Start(0.5M);

        public void StartTrackFxSendQuarter() => _fxSend.Start(0.25M);

        public void StartTrackFxSendEighth() => _fxSend.Start(0.125M);

        public void StartTrackFxSendDottedEighth() => _fxSend.Start(0.1875M);

        public void StartTrackFxSendDottedQuarter() => _fxSend.Start(0.375M);

        public void StartTrackFxSendSixteenth() => _fxSend.Start(0.0625M);

        public void StopTrackFxSend() => _fxSend.Stop();

        // ---------- samples ----------

        public string LoopFolder
        {
            get { return _sampler.LoopFolder; }
            set { _sampler.LoopFolder = value; }
        }

        public decimal SamplerDelayNotes
        {
            get { return _sampler.DelayNotes; }
            set { _sampler.DelayNotes = value; }
        }

        public List<Sample> GetSamples() => _sampler.GetSamples();

        public void PlaySample(Sample sample) => _sampler.Play(sample);

        public void PlaySample(int sampleIndex) => _sampler.Play(_sampler.GetSample(sampleIndex));

        public void PlaySample(int trackIndex, int sampleIndex) => _sampler.Play(_sampler.GetSample(trackIndex, sampleIndex));

        public void PauseSample(Sample sample) => _sampler.Pause(sample);

        public void PauseSample(int sampleIndex) => _sampler.Pause(_sampler.GetSample(sampleIndex));

        public void PauseSample(int trackIndex, int sampleIndex) => _sampler.Pause(_sampler.GetSample(trackIndex, sampleIndex));

        public void StopSamples() => _sampler.StopAll();

        public void LinkLoopSampleToTrack(string loopKey, Track track) => _sampler.LinkLoopSampleToTrack(loopKey, track);

        // ---------- automation ----------

        /// <summary>If false, saved track FX triggers are not played.</summary>
        public bool TrackFxAutomationEnabled
        {
            get { return _automation.TrackFxEnabled; }
            set { _automation.TrackFxEnabled = value; }
        }

        /// <summary>If false, saved sample triggers are not played.</summary>
        public bool SampleAutomationEnabled
        {
            get { return _automation.SamplesEnabled; }
            set { _automation.SamplesEnabled = value; }
        }

        public void SaveLastTrackFxTrigger() => _automation.SaveTrackFxTrigger();

        public void ClearTrackFxTriggers(Track track) => _automation.ClearTrackFxTriggers(track);

        public void RemovePreviousTrackFxTrigger() => _automation.RemovePreviousTrackFxTrigger();

        public void SaveLastSampleTrigger() => _automation.SaveSampleTrigger();

        public void ClearSampleTriggers() => _automation.ClearSampleTriggers();

        public void RemovePreviousSampleTrigger() => _automation.RemovePreviousSampleTrigger();

        // ---------- raw loop ----------

        public Track RawLoopTrack => _rawLooper.Track;

        public Track LoadRawLoopTrack(string filename) => _rawLooper.Load(filename);

        public void UnloadRawLoopTrack() => _rawLooper.Unload();

        public void SetRawLoopPositions(long start, long end, long offset) => _rawLooper.SetPositions(start, end, offset);

        public void UpdateRawLoopPositions(long start, long end) => _rawLooper.UpdatePositions(start, end);

        public void PlayRawLoop() => _rawLooper.Play();

        public void StopRawLoop() => _rawLooper.Stop();

        public void SetRawLoopClicks(Mixing.TempoMap map) => _rawLooper.SetClicks(map);
    }
}
