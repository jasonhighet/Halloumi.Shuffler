using System;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Channels;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Plugins;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Builds and owns every mixer channel, and the plug-in slots on them.
    ///     <code>
    ///     Tracks (current, previous, next) ──► TrackMixer ──► splitter ──► speaker / monitor
    ///                                               └► TrackSendMixer (muted until a send) ──► TrackSendFxMixer ──► speaker
    ///     Current track's stems (from its StemSet) ──► DelaySend  ──► DubDelayMixer (delay VST, bass cut) ──► speaker
    ///                                              └► ReverbSend ──► DubReverbMixer (reverb VST, bass cut) ──► speaker
    ///     Samples       ──► SamplerMixer ──► splitter ──► speaker / monitor
    ///     Raw loop      ──► RawLoopMixer ──► splitter ──► speaker / monitor
    ///     </code>
    /// </summary>
    internal class MixingDesk
    {
        private readonly OutputSplitter _trackOutputSplitter;
        private readonly OutputSplitter _samplerOutputSplitter;
        private readonly OutputSplitter _rawLoopOutputSplitter;

        public MixingDesk(IBpmProvider bpmProvider)
        {
            SpeakerOutput = new SpeakerOutputChannel();
            MonitorOutput = new MonitorOutputChannel();

            // tracks: every playing track, outgoing and incoming, is on TrackMixer
            TrackMixer = new MixerChannel(bpmProvider, MixerChannelOutputType.MultipleOutputs);
            _trackOutputSplitter = new OutputSplitter(TrackMixer, SpeakerOutput, MonitorOutput);

            // track FX send: a muted copy of the track mix, through the send FX, into the speakers
            TrackSendMixer = new MixerChannel(bpmProvider);
            TrackSendMixer.AddInputChannel(TrackMixer);
            TrackSendMixer.SetVolume(0);

            TrackSendFxMixer = new MixerChannel(bpmProvider);
            TrackSendFxMixer.AddInputChannel(TrackSendMixer);
            TrackSendFxMixer.CutBass();
            TrackSendFxMixer.SetVolume(80);
            SpeakerOutput.AddInputChannel(TrackSendFxMixer);

            // dub sends (docs/stems.md): the current track's stems, through the dub delay and the dub reverb, into
            // the speakers. The bass is cut on both, as on the sampler and the track FX send
            DubDelayMixer = new MixerChannel(bpmProvider);
            DubDelayMixer.CutBass();
            DubDelayMixer.SetVolume(100);
            SpeakerOutput.AddInputChannel(DubDelayMixer);
            DelaySend = new Stems.StemSend(TrackMixer, DubDelayMixer);

            DubReverbMixer = new MixerChannel(bpmProvider);
            DubReverbMixer.CutBass();
            DubReverbMixer.SetVolume(100);
            SpeakerOutput.AddInputChannel(DubReverbMixer);
            ReverbSend = new Stems.StemSend(TrackMixer, DubReverbMixer);

            // the current track's loop slots (docs/loop-stems.md) send to the same delay and reverb, through a pair
            // of sends of their own (each send has one writer)
            LoopDelaySend = new Stems.StemSend(TrackMixer, DubDelayMixer);
            LoopReverbSend = new Stems.StemSend(TrackMixer, DubReverbMixer);

            // sampler (the sample player's output is added by Sampler)
            SamplerMixer = new MixerChannel(bpmProvider);
            SamplerMixer.CutBass();
            _samplerOutputSplitter = new OutputSplitter(SamplerMixer, SpeakerOutput, MonitorOutput);
            SamplerMixer.SetVolume(50);

            // raw loop
            RawLoopMixer = new MixerChannel(bpmProvider, MixerChannelOutputType.MultipleOutputs);
            _rawLoopOutputSplitter = new OutputSplitter(RawLoopMixer, SpeakerOutput, MonitorOutput);
        }

        public SpeakerOutputChannel SpeakerOutput { get; }

        public MonitorOutputChannel MonitorOutput { get; }

        public MixerChannel TrackMixer { get; }

        public MixerChannel TrackSendMixer { get; }

        public MixerChannel TrackSendFxMixer { get; }

        /// <summary>The dub delay: the current track's sent stems, through the dub delay plug-in, into the speakers.</summary>
        public MixerChannel DubDelayMixer { get; }

        /// <summary>Carries the current track's delay sends from its StemSet to <see cref="DubDelayMixer" />.</summary>
        public Stems.StemSend DelaySend { get; }

        /// <summary>The dub reverb: the current track's sent stems, through the dub reverb plug-in, into the speakers.</summary>
        public MixerChannel DubReverbMixer { get; }

        /// <summary>Carries the current track's reverb sends from its StemSet to <see cref="DubReverbMixer" />.</summary>
        public Stems.StemSend ReverbSend { get; }

        /// <summary>Carries the current track's loop delay sends (its LoopSet) to <see cref="DubDelayMixer" />.</summary>
        public Stems.StemSend LoopDelaySend { get; }

        /// <summary>Carries the current track's loop reverb sends (its LoopSet) to <see cref="DubReverbMixer" />.</summary>
        public Stems.StemSend LoopReverbSend { get; }

        public MixerChannel SamplerMixer { get; }

        public MixerChannel RawLoopMixer { get; }

        // ---------- output routing ----------

        public SoundOutput TrackOutput
        {
            get { return _trackOutputSplitter.SoundOutput; }
            set { _trackOutputSplitter.SoundOutput = value; }
        }

        public SoundOutput SamplerOutput
        {
            get { return _samplerOutputSplitter.SoundOutput; }
            set { _samplerOutputSplitter.SoundOutput = value; }
        }

        public SoundOutput RawLoopOutput
        {
            get { return _rawLoopOutputSplitter.SoundOutput; }
            set { _rawLoopOutputSplitter.SoundOutput = value; }
        }

        // ---------- levels ----------

        public VolumeLevels GetVolumeLevels()
        {
            // from the tap, not the output channel: reading the output itself takes audio from it once
            // it is a decode channel (ASIO)
            return SpeakerOutput.Tap.GetLevels();
        }

        /// <summary>
        ///     A decode channel of what is being heard, for drawing visuals. Reading it doesn't touch the output.
        /// </summary>
        public int VisualsChannelId
        {
            get { return SpeakerOutput.Tap.VisualsChannelId; }
        }

        public bool Mono
        {
            get { return SpeakerOutput.Mono; }
            set
            {
                SpeakerOutput.Mono = value;
                MonitorOutput.Mono = value;
            }
        }

        /// <summary>
        ///     Re-times the BPM-synced plug-ins (delays) on the track FX send, the sampler and the dub sends, and
        ///     gives them the BPM as the host tempo.
        /// </summary>
        public void SetDelayByBpm()
        {
            TrackSendFxMixer.SetPluginBpm();
            SamplerMixer.SetPluginBpm();
            DubDelayMixer.SetPluginBpm();
            DubReverbMixer.SetPluginBpm();
        }

        // ---------- plug-ins ----------

        public VstPlugin GetVstPlugin(PluginChannel channel, int index)
        {
            return GetPluginHost(channel).GetVstPlugin(index);
        }

        public VstPlugin LoadVstPlugin(PluginChannel channel, string location, int index)
        {
            // the main DSP slot runs after the main mixer's other plug-ins (priority 1 and 2), as the last thing
            // before the speakers: it takes the WinAmp DSP's place, and an Ozone-style effect ends in a limiter
            var mainDsp = VstPluginSlot.MainDsp;
            int? priority = channel == mainDsp.Channel && index == mainDsp.Index ? 0 : (int?)null;
            return GetPluginHost(channel).LoadVstPlugin(location, index, priority);
        }

        public void ClearVstPlugin(PluginChannel channel, int index)
        {
            GetPluginHost(channel).ClearVstPlugin(index);
        }

        public bool IsVstPluginEnabled(VstPluginSlot slot)
        {
            return GetPluginHost(slot.Channel).IsVstPluginEnabled(slot.Index);
        }

        public void SetVstPluginEnabled(VstPluginSlot slot, bool enabled)
        {
            GetPluginHost(slot.Channel).SetVstPluginEnabled(slot.Index, enabled);
        }

        /// <summary>The slots switched off, as a comma-separated list of their names ("Main 1,Sampler 2").</summary>
        public string DisabledVstPluginSlots
        {
            get { return string.Join(",", VstPluginSlot.All.Where(slot => !IsVstPluginEnabled(slot))); }
            set
            {
                var names = (value ?? "").Split(',').Select(name => name.Trim()).ToList();
                foreach (var slot in VstPluginSlot.All)
                    SetVstPluginEnabled(slot, !names.Contains(slot.ToString()));
            }
        }

        public void UnloadAllVstPlugins()
        {
            foreach (var slot in VstPluginSlot.All)
                ClearVstPlugin(slot.Channel, slot.Index);
        }

        public WaPlugin WaPlugin
        {
            get { return SpeakerOutput.WaPlugin; }
        }

        public WaPlugin LoadWaPlugin(string location)
        {
            return SpeakerOutput.LoadWaPlugin(location);
        }

        public void UnloadAllWaPlugins()
        {
            SpeakerOutput.ClearWaPlugin();
        }

        /// <summary>
        ///     Detaches and stops the WinAmp plug-in on exit without unloading its DLL (see Channel.ClearWaPlugin).
        /// </summary>
        public void StopWaPluginsForExit()
        {
            SpeakerOutput.ClearWaPlugin(false);
        }

        private Channel GetPluginHost(PluginChannel channel)
        {
            switch (channel)
            {
                case PluginChannel.Main:
                    return SpeakerOutput;
                case PluginChannel.Sampler:
                    return SamplerMixer;
                case PluginChannel.Tracks:
                    return TrackMixer;
                case PluginChannel.TrackSendFx:
                    return TrackSendFxMixer;
                case PluginChannel.DubDelay:
                    return DubDelayMixer;
                case PluginChannel.DubReverb:
                    return DubReverbMixer;
                default:
                    throw new ArgumentOutOfRangeException(nameof(channel), channel, null);
            }
        }
    }
}
