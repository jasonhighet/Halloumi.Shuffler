using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Plugins;
using Halloumi.Common.Helpers;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Mix;
using Un4seen.Bass.AddOn.Vst;
using Un4seen.Bass.AddOn.WaDsp;
using System.Threading;

namespace Halloumi.Shuffler.AudioEngine.Channels
{
    public abstract class Channel
    {
        /// <summary>
        ///     Set to true once the WinAmp DSP engine has been initialized
        /// </summary>
        private static bool _waDspLoaded;

        private decimal _syncNotes = 0.25M;

        private readonly VstHostTempo _hostTempo = new VstHostTempo();

        private float? _feedback;

        protected Channel(IBpmProvider bpmProvider = null)
        {
            BpmProvider = bpmProvider;
            VstPlugins = new List<VstPlugin>();
        }

        public IBpmProvider BpmProvider { get; }

        public int ChannelId { get; internal set; }

        public List<VstPlugin> VstPlugins { get; internal set; }

        public VstPlugin GetVstPlugin(int index)
        {
            return index >= VstPlugins.Count() ? null : VstPlugins[index];
        }

        /// <summary>The plug-in slots switched off (bypassed) in Plugin Settings: kept when the slot's plug-in changes.</summary>
        private readonly HashSet<int> _disabledVstSlots = new HashSet<int>();

        /// <summary>False when the slot is switched off: its plug-in stays loaded, with its settings, but is bypassed.</summary>
        public bool IsVstPluginEnabled(int index)
        {
            lock (this)
            {
                return !_disabledVstSlots.Contains(index);
            }
        }

        public void SetVstPluginEnabled(int index, bool enabled)
        {
            lock (this)
            {
                if (enabled)
                    _disabledVstSlots.Remove(index);
                else
                    _disabledVstSlots.Add(index);
                ApplyBypass(GetVstPlugin(index));
            }
        }

        /// <summary>
        ///     Bypasses the plug-in when its slot is switched off, or when its BPM sync is set to no note length
        ///     (a delay set to 0 notes is muted).
        /// </summary>
        private void ApplyBypass(VstPlugin plugin)
        {
            if (plugin == null) return;
            var syncMuted = BpmProvider != null && plugin.Parameters.Any(p => p.SyncToBpm && p.SyncNotes == 0);
            var disabled = _disabledVstSlots.Contains(VstPlugins.IndexOf(plugin));
            BassVst.BASS_VST_SetBypass(plugin.Id, disabled || syncMuted);
        }

        public decimal SyncNotes
        {
            get { return _syncNotes; }
            set
            {
                if (value < 0 || value > 1) return;

                _syncNotes = value;

                foreach (var plugin in VstPlugins)
                {
                    SetPluginSyncNotes(plugin, _syncNotes);
                }

                SetPluginBpm();
            }
        }

        public WaPlugin WaPlugin { get; private set; }

        /// <summary>
        ///     The feedback of this channel's delay plug-ins (how long the echoes hang around), 0 to 1 across the
        ///     feedback parameter's usable range (up to its FeedbackMax). Null until set: the plug-ins keep their own
        ///     setting. Plug-ins whose feedback parameter isn't known (<see cref="VstParameterPresets" />) are left alone.
        /// </summary>
        public float? Feedback
        {
            get
            {
                if (_feedback.HasValue) return _feedback;
                var plugin = VstPlugins.FirstOrDefault(x => x != null && x.Parameters.Any(p => p.IsFeedback));
                if (plugin == null) return null;
                var parameter = plugin.Parameters.First(p => p.IsFeedback);
                var value = BassVst.BASS_VST_GetParam(plugin.Id, parameter.Id) / parameter.FeedbackMax;
                return Math.Max(0f, Math.Min(1f, value));
            }
            set
            {
                _feedback = value.HasValue ? Math.Max(0f, Math.Min(1f, value.Value)) : (float?)null;
                foreach (var plugin in VstPlugins) SetPluginFeedback(plugin);
            }
        }

        /// <summary>Whether one of this channel's plug-ins has a feedback parameter Shuffler knows.</summary>
        public bool HasFeedback => VstPlugins.Any(x => x != null && x.Parameters.Any(p => p.IsFeedback));

        private void SetPluginFeedback(VstPlugin plugin)
        {
            if (plugin == null || !_feedback.HasValue) return;
            foreach (var parameter in plugin.Parameters.Where(x => x.IsFeedback))
                BassVst.BASS_VST_SetParam(plugin.Id, parameter.Id, _feedback.Value * parameter.FeedbackMax);
        }

        private static void SetPluginSyncNotes(VstPlugin plugin, decimal syncNotes)
        {
            if (plugin == null)
                return;

            foreach (var parameter in plugin.Parameters.Where(x => x.SyncToBpm && x.VariableSyncNotes))
            {
                parameter.SyncNotes = syncNotes;
            }
        }

        public void AddInputChannel(MixerChannel inputChannel)
        {
            switch (inputChannel.OutputType)
            {
                case MixerChannelOutputType.SingleOutput:
                    ChannelHelper.AddChannelToMixer(ChannelId, inputChannel.ChannelId);
                    break;
                case MixerChannelOutputType.MultipleOutputs:
                    var splitOutputChannel = ChannelHelper.SplitDecoderMixer(inputChannel.ChannelId);
                    ChannelHelper.AddChannelToMixer(ChannelId, splitOutputChannel);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        /// <summary>
        ///     Sets the volume (A value between 0 and 100)
        /// </summary>
        /// <param name="volume">A value between 0 and 100</param>
        public virtual void SetVolume(decimal volume)
        {
            AudioStreamHelper.SetVolume(ChannelId, volume);
        }

        /// <summary>
        ///     Gets the volume (A value between 0 and 100)
        /// </summary>
        /// <returns>A value between 0 and 100</returns>
        public decimal GetVolume()
        {
            return AudioStreamHelper.GetVolume(ChannelId);
        }

        /// <summary>
        ///     Gets the current volume levels.
        /// </summary>
        /// <returns>A VolumeLevels object containing the left and right volume levels (0 - 32768)</returns>
        public VolumeLevels GetVolumeLevels()
        {
            var levels = new VolumeLevels();
            var level = Bass.BASS_ChannelGetLevel(ChannelId);
            levels.Left = Utils.LowWord32(level);
            levels.Right = Utils.HighWord32(level);
            return levels;
        }

        /// <summary>
        ///     Loads a VST plug-in into a slot of this channel's chain.
        /// </summary>
        /// <param name="location">The plug-in's DLL.</param>
        /// <param name="index">The slot.</param>
        /// <param name="priority">
        ///     Where it runs in the chain: higher runs first. Null for index + 1, so slot 2 runs before slot 1.
        /// </param>
        public VstPlugin LoadVstPlugin(string location, int index, int? priority = null)
        {
            if (VstPlugins.Count() > index
                && VstPlugins[index] != null
                && VstPlugins[index].Location == location)
                return VstPlugins[index];

            ClearVstPlugin(index);

            for (var i = VstPlugins.Count(); i < index + 1; i++)
            {
                VstPlugins.Add(null);
            }

            VstPlugins[index] = LoadAndApplyVstPlugin(location, priority ?? index + 1);

            SetPluginBpm(VstPlugins[index]);
            SetPluginFeedback(VstPlugins[index]);
            ApplyBypass(VstPlugins[index]);
            return VstPlugins[index];
        }

        public void ClearVstPlugin(int index)
        {
            if (index >= VstPlugins.Count() || VstPlugins[index] == null) return;

            RemoveVstPlugin(VstPlugins[index]);
            VstPlugins[index] = null;
        }

        private void RemoveVstPlugin(VstPlugin plugin)
        {
            if (plugin == null) return;
            if (plugin.Form != null)
            {
                if (!plugin.Form.IsDisposed)
                {
                    plugin.Form.CanClose = true;
                    plugin.Form.Close();
                    plugin.Form.Dispose();
                    plugin.Form = null;
                }
            }

            BassVst.BASS_VST_ChannelRemoveDSP(ChannelId, plugin.Id);
        }

        /// <summary>
        ///     Loads a VST plug-in and applies it to the mixer
        /// </summary>
        /// <param name="location">The file location of the VST DLL</param>
        /// <param name="priority">The priority.</param>
        /// <returns>The VST plug-in</returns>
        private VstPlugin LoadAndApplyVstPlugin(string location, int priority)
        {
            if (location == "") return null;

            if (!File.Exists(location)) return null;

            var plugin = new VstPlugin
            {
                Id = BassVst.BASS_VST_ChannelSetDSP(ChannelId, location, BASSVSTDsp.BASS_VST_DEFAULT, priority)
            };

            if (plugin.Id == 0)
                throw new Exception("Cannot load plug-in " + Path.GetFileNameWithoutExtension(location));

            _hostTempo.Attach(plugin.Id);

            var info = BassVst.BASS_VST_GetInfo(plugin.Id);
            if (info != null)
            {
                plugin.Name = info.effectName;
                plugin.EditorWidth = info.editorWidth;
                plugin.EditorHeight = info.editorHeight;
            }
            else
            {
                var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(location);
                if (fileNameWithoutExtension != null)
                    plugin.Name = StringHelper.TitleCase(fileNameWithoutExtension.Replace("_", " "));
            }

            if (plugin.EditorWidth == 0) plugin.EditorWidth = 400;
            if (plugin.EditorHeight == 0) plugin.EditorHeight = 600;

            plugin.Location = location;
            LoadPluginParameters(plugin);

            SetPluginBpm(plugin);

            return plugin;
        }

        private static void LoadPluginParameters(VstPlugin plugin)
        {
            plugin.Parameters = new List<VstPlugin.VstPluginParameter>();

            if (plugin.Name.Contains("mania"))
                Console.WriteLine("mani");

            var parameterCount = BassVst.BASS_VST_GetParamCount(plugin.Id);
            for (var i = 0; i < parameterCount; i++)
            {
                var parameterInfo = BassVst.BASS_VST_GetParamInfo(plugin.Id, i);

                var name = parameterInfo.name.Trim();
                if (string.IsNullOrWhiteSpace(name) || name.ToLower().StartsWith("unused"))
                    continue;

                var parameter = new VstPlugin.VstPluginParameter
                {
                    Id = i,
                    Name = parameterInfo.name
                };

                VstParameterPresets.Apply(plugin, parameter);

                plugin.Parameters.Add(parameter);
            }
        }

        /// <summary>
        ///     Sets the delay by BPM.
        /// </summary>
        public void SetPluginBpm()
        {
            lock (this)
            {
                foreach (var plugin in VstPlugins)
                {
                    SetPluginBpm(plugin);
                }
            }
        }

        private void SetPluginBpm(VstPlugin plugin)
        {
            if (plugin == null)
                return;
            if (BpmProvider == null)
                return;

            var bpm = BpmProvider.GetCurrentBpm();
            _hostTempo.Bpm = (float)bpm;

            foreach (var parameter in plugin.Parameters.Where(x => x.HoldAt.HasValue))
                BassVst.BASS_VST_SetParam(plugin.Id, parameter.Id, parameter.HoldAt.Value);

            if (!plugin.Parameters.Any(x => x.SyncToBpm))
                return;
            var quarterNoteLength = BpmHelper.GetDefaultDelayLength(bpm);
            var fullNoteLength = quarterNoteLength*4;

            var syncParameters = plugin.Parameters.Where(p => p.SyncToBpm).ToList();

            var mutePlugin = syncParameters.Any(p => p.SyncNotes == 0);
            ApplyBypass(plugin);

            if (mutePlugin)
                return;

            foreach (var parameter in syncParameters)
            {
                // a knob of note lengths: the plug-in times it from the host tempo, set above
                if (parameter.SyncNoteValues != null)
                {
                    var notes = parameter.SyncNoteValues.Keys
                        .OrderBy(x => Math.Abs(x - parameter.SyncNotes)).ThenByDescending(x => x).First();
                    BassVst.BASS_VST_SetParam(plugin.Id, parameter.Id, parameter.SyncNoteValues[notes]);
                    continue;
                }

                var syncLength = fullNoteLength*(double) parameter.SyncNotes;
                var vstDelayValue = GetVstSyncValue(syncLength, parameter);
                BassVst.BASS_VST_SetParam(plugin.Id, parameter.Id, vstDelayValue);
            }
        }

        /// <summary>
        ///     Converts a sync length value to a VST specific percentage (based on the parameter max/min milliseconds)
        /// </summary>
        /// <param name="syncLength">Length of the delay in milliseconds.</param>
        /// <param name="parameter">The parameter.</param>
        /// <returns>
        ///     The VST specific percentage
        /// </returns>
        private static float GetVstSyncValue(double syncLength, VstPlugin.VstPluginParameter parameter)
        {
            var minMs = (double) parameter.MinSyncMilliSeconds;
            var maxMs = (double) parameter.MaxSyncMilliSeconds;

            if (minMs > maxMs)
            {
                minMs = (double)parameter.MaxSyncMilliSeconds;
                maxMs = (double)parameter.MinSyncMilliSeconds;
            }

            if (syncLength < minMs) syncLength = minMs;
            if (syncLength > maxMs) syncLength = maxMs;

            return parameter.SyncUsingLogScale
                ? (float) (Math.Log10(syncLength/minMs)/Math.Log10(maxMs/minMs))
                : (float) ((syncLength - minMs)/(maxMs - minMs));
        }

        /// <summary>
        ///     Loads a WinAmp DSP plug-in and applies it to the mixer
        /// </summary>
        /// <param name="location">The file location of the WinAmp DSP DLL</param>
        public WaPlugin LoadWaPlugin(string location)
        {
            if (location == "" || !PluginHelper.WinampSupported) return null;

            if (WaPlugin != null && WaPlugin.Location == location) return WaPlugin;

            if (!File.Exists(location)) return null;

            BassMix.BASS_Mixer_ChannelPause(ChannelId);

            if (!_waDspLoaded) StartWaDspEngine();

            var id = BassWaDsp.BASS_WADSP_Load(location, 10, 10, 300, 300, null);
            Thread.Sleep(20);

            var plugin = new WaPlugin
            {
                Id = id,
                Module = 0
            };

            plugin.Name = BassWaDsp.BASS_WADSP_GetName(plugin.Id);
            Thread.Sleep(20);
            plugin.Location = location;

            BassWaDsp.BASS_WADSP_Start(plugin.Id, plugin.Module, ChannelId);
            Thread.Sleep(20);

            BassWaDsp.BASS_WADSP_ChannelSetDSP(plugin.Id, ChannelId, 1);
            Thread.Sleep(20);

            WaPlugin = plugin;

            BassMix.BASS_Mixer_ChannelPlay(ChannelId);
            Thread.Sleep(20);

            return plugin;
        }

        /// <summary>
        ///     Takes the WinAmp DSP plug-in off this channel and stops it.
        /// </summary>
        /// <param name="freePlugin">
        ///     Whether to also unload the plug-in's DLL. Pass false when the application is exiting: some plug-ins
        ///     (iZotope Ozone) still have threads or windows running their code after they stop, and unloading the DLL
        ///     under them crashes the process. Windows releases it when the process ends.
        /// </param>
        public void ClearWaPlugin(bool freePlugin = true)
        {
            var plugin = WaPlugin;
            if (plugin == null)
                return;

            // forgotten first, so that if the plug-in hangs while stopping, a second unload doesn't call into it again
            WaPlugin = null;

            try
            {
                // detached from the channel first, so the mixer thread stops calling into it before it is stopped
                BassWaDsp.BASS_WADSP_ChannelRemoveDSP(plugin.Id);
                Thread.Sleep(20);

                BassWaDsp.BASS_WADSP_Stop(plugin.Id);
                Thread.Sleep(20);

                if (freePlugin)
                {
                    BassWaDsp.BASS_WADSP_FreeDSP(plugin.Id);
                    Thread.Sleep(20);
                }
            }
            catch
            {
                // ignored
            }
        }

        /// <summary>
        ///     Initialises the WinAmp DSP engine
        /// </summary>
        private static void StartWaDspEngine()
        {
            BassWaDsp.BASS_WADSP_Init(IntPtr.Zero);
            Thread.Sleep(20);
            _waDspLoaded = true;
        }
    }

    public interface IBpmProvider
    {
        decimal GetCurrentBpm();
    }
}