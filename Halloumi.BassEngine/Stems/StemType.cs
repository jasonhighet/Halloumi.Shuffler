namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     A separated part of a track. The name is used in the stem's file name: "Title [Vocals].flac".
    ///     Every track with stems has Vocals and Instrumental; a split track also has Drums, Bass and Other, made from
    ///     the instrumental so that the three add up to it. See docs/stems.md.
    /// </summary>
    public enum StemType
    {
        Vocals,
        Instrumental,
        Drums,
        Bass,
        Other
    }
}
