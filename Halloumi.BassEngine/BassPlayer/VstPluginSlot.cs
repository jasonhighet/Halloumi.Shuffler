using System.Collections.Generic;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     The mixer channels that can host VST plug-ins.
    /// </summary>
    public enum PluginChannel
    {
        /// <summary>The speaker output (everything).</summary>
        Main,

        /// <summary>The sampler mixer.</summary>
        Sampler,

        /// <summary>The track mixer (current and previous tracks).</summary>
        Tracks,

        /// <summary>The track FX send, routed back into the speaker output.</summary>
        TrackSendFx,

        /// <summary>The dub delay (the current track's stems, sent), routed into the speaker output.</summary>
        DubDelay,

        /// <summary>The dub reverb (the current track's stems, sent), routed into the speaker output.</summary>
        DubReverb
    }

    /// <summary>
    ///     One VST plug-in slot: a channel and a position in that channel's plug-in chain.
    /// </summary>
    public struct VstPluginSlot
    {
        public VstPluginSlot(PluginChannel channel, int index)
        {
            Channel = channel;
            Index = index;
        }

        public PluginChannel Channel { get; }

        public int Index { get; }

        /// <summary>
        ///     The main output's DSP slot: in the 64-bit build, a VST in place of the WinAmp DSP (which is 32-bit
        ///     only), run last of the main output's plug-ins. Shown as "Main Mixer DSP Effect" (docs/64-bit.md).
        /// </summary>
        public static readonly VstPluginSlot MainDsp = new VstPluginSlot(PluginChannel.Main, 2);

        /// <summary>
        ///     The ten slots BassPlayer offers: three on the main output (two, plus the DSP slot), two on the
        ///     sampler, one on the tracks, two on the track FX send, one on the dub delay and one on the dub reverb.
        /// </summary>
        public static readonly IReadOnlyList<VstPluginSlot> All = new[]
        {
            new VstPluginSlot(PluginChannel.Main, 0),
            new VstPluginSlot(PluginChannel.Main, 1),
            MainDsp,
            new VstPluginSlot(PluginChannel.Sampler, 0),
            new VstPluginSlot(PluginChannel.Sampler, 1),
            new VstPluginSlot(PluginChannel.Tracks, 0),
            new VstPluginSlot(PluginChannel.TrackSendFx, 0),
            new VstPluginSlot(PluginChannel.TrackSendFx, 1),
            new VstPluginSlot(PluginChannel.DubDelay, 0),
            new VstPluginSlot(PluginChannel.DubReverb, 0)
        };

        public override string ToString()
        {
            return Channel + " " + (Index + 1);
        }
    }
}
