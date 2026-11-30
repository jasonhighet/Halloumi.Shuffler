using System.Collections.Generic;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>What the current track's stems are doing (plain data, for the UI).</summary>
    public class StemPlaybackState
    {
        /// <summary>The current track has stems that can be played.</summary>
        public bool HasStems { get; set; }

        /// <summary>Channels can be dropped out and sent now: the current track hasn't reached its fade-out (its fade-in included).</summary>
        public bool CanSwitch { get; set; }

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string Status { get; set; }

        /// <summary>The current track's dub channels (none without stems).</summary>
        public List<StemChannelState> Channels { get; set; } = new List<StemChannelState>();
    }

    /// <summary>One dub channel (plain data, for the UI).</summary>
    public class StemChannelState
    {
        public StemType Type { get; set; }

        public string Name { get; set; }

        /// <summary>Playing (not dropped out).</summary>
        public bool On { get; set; }

        public StemSendKind SendKind { get; set; }

        /// <summary>The send button is held: the channel is going to the delay.</summary>
        public bool Sending { get; set; }

        public bool HasReverb { get; set; }

        /// <summary>The reverb send level, 0 to 1.</summary>
        public float ReverbLevel { get; set; }
    }
}
