namespace Halloumi.Shuffler.Forms
{
    public class PluginSettings
    {
        public string WaPlugin { get; set; }

        public string MainMixerVstPlugin { get; set; }

        public string MainMixerVstPlugin2 { get; set; }

        public string MainMixerDspVstPlugin { get; set; }

        public string SamplerVstPlugin { get; set; }

        public string TrackVstPlugin { get; set; }

        public string TrackFxVstPlugin { get; set; }

        public string SamplerVstPlugin2 { get; set; }

        public string TrackFxVstPlugin2 { get; set; }

        public string MainMixerVstPluginParameters { get; set; }

        public string MainMixerVstPlugin2Parameters { get; set; }

        public string MainMixerDspVstPluginParameters { get; set; }

        public string SamplerVstPluginParameters { get; set; }

        public string TrackVstPluginParameters { get; set; }

        public string TrackFxvstPluginParameters { get; set; }

        public string SamplerVstPlugin2Parameters { get; set; }

        public string TrackFxvstPlugin2Parameters { get; set; }

        public string VocalSendVstPlugin { get; set; }

        public string VocalSendVstPluginParameters { get; set; }

        public string DubReverbVstPlugin { get; set; }

        public string DubReverbVstPluginParameters { get; set; }

        /// <summary>The dub reverb's boost in dB. Null in files exported before it existed: the current one is kept.</summary>
        public int? DubReverbGain { get; set; }

        /// <summary>The VST slots switched off, by name. Null in files exported before it existed: the current ones are kept.</summary>
        public string DisabledVstPluginSlots { get; set; }
    }
}