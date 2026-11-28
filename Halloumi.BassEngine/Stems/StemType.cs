namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     A separated part of a track. The name is used in the stem's file name: "Title [Vocals].flac".
    ///     More types (Drums, Bass, Other) come later. See docs/stems.md.
    /// </summary>
    public enum StemType
    {
        Vocals,
        Instrumental
    }
}
