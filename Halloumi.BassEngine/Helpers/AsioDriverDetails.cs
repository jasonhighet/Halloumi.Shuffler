using System.Collections.Generic;

namespace Halloumi.Shuffler.AudioEngine.Helpers
{
    /// <summary>
    ///     What an ASIO driver offers, for the Settings screen: its output pairs and the buffer sizes it allows.
    /// </summary>
    public class AsioDriverDetails
    {
        public string Name { get; set; }

        public List<AsioOutputPair> OutputPairs { get; set; } = new List<AsioOutputPair>();

        /// <summary>
        ///     The buffer sizes (in samples) the driver accepts, smallest first. A single entry means the driver only
        ///     takes the size set in its own control panel.
        /// </summary>
        public List<int> BufferSizes { get; set; } = new List<int>();

        /// <summary>
        ///     The buffer size the driver's control panel is set to.
        /// </summary>
        public int PreferredBufferSamples { get; set; }

        /// <summary>
        ///     The driver's sample rate now, for showing a buffer size as milliseconds.
        /// </summary>
        public double SampleRate { get; set; }
    }

    /// <summary>
    ///     Two neighbouring ASIO outputs used as left and right.
    /// </summary>
    public class AsioOutputPair
    {
        /// <summary>
        ///     The left output's index (0-based); the right is the next one.
        /// </summary>
        public int FirstChannel { get; set; }

        public string Name { get; set; }

        public override string ToString() => Name;
    }
}
