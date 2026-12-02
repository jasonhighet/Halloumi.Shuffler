using System.Collections.Generic;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.AudioEngine.Loops
{
    /// <summary>What the current track's loop channels are doing (plain data, for the UI).</summary>
    public class LoopPlaybackState
    {
        /// <summary>The current track has loops that can be played.</summary>
        public bool HasLoops { get; set; }

        /// <summary>Loops can be brought in and sent now: the current track hasn't reached its fade-out.</summary>
        public bool CanSwitch { get; set; }

        /// <summary>Which loops the current track has, or why one can't be played.</summary>
        public string Status { get; set; }

        /// <summary>The current track's loop channels, in slot order (none without loops).</summary>
        public List<LoopChannelState> Channels { get; set; } = new List<LoopChannelState>();
    }

    /// <summary>The current track, for auditioning loops over it in the Find Loops window (plain data).</summary>
    public class LoopAuditionTrack
    {
        public string Filename { get; set; }

        public bool IsPlaying { get; set; }

        /// <summary>Looping from its fade-out back to its fade-in (the Loop button).</summary>
        public bool IsLooping { get; set; }

        /// <summary>Where it's playing, in the file's seconds (as the tempo map counts).</summary>
        public double PositionSeconds { get; set; }

        public double FadeInStartSeconds { get; set; }

        public double FadeOutStartSeconds { get; set; }
    }

    /// <summary>One loop channel (plain data, for the UI).</summary>
    public class LoopChannelState
    {
        public LoopSlotType Slot { get; set; }

        /// <summary>"Perc 1".</summary>
        public string Name { get; set; }

        /// <summary>The loop's file name.</summary>
        public string LoopName { get; set; }

        /// <summary>Playing (brought in).</summary>
        public bool On { get; set; }

        /// <summary>Push for Perc slots, Throw for Extra slots.</summary>
        public StemSendKind SendKind { get; set; }

        /// <summary>The send button is held.</summary>
        public bool Sending { get; set; }

        /// <summary>The reverb send level, 0 to 1.</summary>
        public float ReverbLevel { get; set; }
    }
}
