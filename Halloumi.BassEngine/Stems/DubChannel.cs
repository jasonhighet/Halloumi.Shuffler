using System.Collections.Generic;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>What a dub channel's send button does (docs/stems.md, "Dub channels").</summary>
    public enum StemSendKind
    {
        /// <summary>No delay send (bass, and the instrumental of a track that isn't split).</summary>
        None,

        /// <summary>While held the channel plays and goes to the delay; let go, the channel drops out and the echoes ring on.</summary>
        Throw,

        /// <summary>While held the channel goes to the delay; it carries on playing either way (a snare push).</summary>
        Push
    }

    /// <summary>
    ///     The dub channels a track's stems give, and what each one can do. A split track has four (Vocals, Drums,
    ///     Bass, Other); a track with only vocals and instrumental has two (Vocals, and the instrumental as Music).
    /// </summary>
    public static class DubChannel
    {
        public static readonly IReadOnlyList<StemType> Split = new[] { StemType.Vocals, StemType.Drums, StemType.Bass, StemType.Other };

        public static readonly IReadOnlyList<StemType> Unsplit = new[] { StemType.Vocals, StemType.Instrumental };

        /// <summary>The channels a track has, by whether its stems are split.</summary>
        public static IReadOnlyList<StemType> For(bool split) => split ? Split : Unsplit;

        public static StemSendKind SendKind(StemType channel)
        {
            switch (channel)
            {
                case StemType.Vocals:
                case StemType.Other:
                    return StemSendKind.Throw;
                case StemType.Drums:
                    return StemSendKind.Push;
                default:
                    return StemSendKind.None;
            }
        }

        /// <summary>Vocals, drums and other have a reverb send; bass and an unsplit instrumental don't.</summary>
        public static bool HasReverb(StemType channel)
        {
            return channel == StemType.Vocals || channel == StemType.Drums || channel == StemType.Other;
        }

        /// <summary>The channel's name on the Stems strip.</summary>
        public static string Name(StemType channel)
        {
            return channel == StemType.Instrumental ? "Music" : channel.ToString();
        }
    }
}
