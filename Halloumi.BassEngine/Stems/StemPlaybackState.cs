namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>What the current track's stems are doing (plain data, for the UI).</summary>
    public class StemPlaybackState
    {
        /// <summary>The current track has stems that can be played.</summary>
        public bool HasStems { get; set; }

        /// <summary>The buttons work now: the current track hasn't reached its fade-out (its fade-in included).</summary>
        public bool CanSwitch { get; set; }

        public StemMode Mode { get; set; }

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string Status { get; set; }

        /// <summary>A vocal throw is held (Vocal FX is down).</summary>
        public bool IsThrowing { get; set; }
    }
}
