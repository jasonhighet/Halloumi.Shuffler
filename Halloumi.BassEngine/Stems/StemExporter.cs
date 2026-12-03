using System;
using System.Collections.Generic;
using System.IO;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     Copies a track's stems out of the stems library as WAVs, for use outside Shuffler (Ableton etc.):
    ///     &lt;Folder&gt;\&lt;Artist&gt; - &lt;Title&gt; [Vocals].wav. The library's stems are 16-bit FLACs
    ///     lined up with the track from the first sample, so the WAVs are an exact copy (16-bit, the track's rate)
    ///     and line up with the track too. See docs/stems.md.
    /// </summary>
    public static class StemExporter
    {
        public const string Extension = ".wav";

        /// <summary>Where a track's exported stem goes in <paramref name="folder" />.</summary>
        public static string GetExportFile(string folder, string artist, string title, StemType type)
        {
            return Path.Combine(folder, StemLibrary.CleanName(artist + " - " + title) + " [" + type + "]" + Extension);
        }

        /// <summary>
        ///     Writes each of the track's stems to <paramref name="folder" /> as a WAV, replacing files of the same
        ///     name. Throws if the track has no usable stems. Each file is written to a temporary name and swapped
        ///     in, so a failed export never leaves half a file. Call it off the UI thread.
        ///     <paramref name="withoutVocals" /> leaves the vocals out (for an instrumental version).
        /// </summary>
        /// <returns>The files written.</returns>
        public static IList<string> Export(string trackFile, string artist, string title, string folder,
            bool withoutVocals = false)
        {
            if (string.IsNullOrWhiteSpace(folder)) throw new ArgumentException("No folder to export the stems to.");

            var status = StemLibrary.GetStatus(trackFile, artist, title);
            if (!status.Available) throw new InvalidOperationException(status.Message);

            Directory.CreateDirectory(folder);
            var files = new List<string>();
            foreach (var type in status.Types)
            {
                if (withoutVocals && type == StemType.Vocals) continue;
                var target = GetExportFile(folder, artist, title, type);
                var temp = target + ".exporting";
                try
                {
                    WavWriter.Write(StemLibrary.GetStemFile(artist, title, type), temp, asFloat: false);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                }
                finally
                {
                    if (File.Exists(temp))
                    {
                        try { File.Delete(temp); }
                        catch { /* a stray .exporting file is harmless */ }
                    }
                }
                files.Add(target);
            }
            return files;
        }
    }
}
