using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>Separation model preset for creating stems.</summary>
    public enum StemPreset
    {
        General,
        Rock,

        /// <summary>RiffForge and unwa's Inst V1e blended (Max Spec): keeps the guitars under shouted vocals.</summary>
        Metal
    }

    /// <summary>
    ///     Creates a track's stems (docs/stems.md, "Creating stems") and saves them in the stems library:
    ///     <list type="bullet">
    ///         <item>vocals and instrumental, with BS-Roformer (General), RiffForge (Rock), or RiffForge and unwa's
    ///             Inst V1e blended (Metal);</item>
    ///         <item>optionally split: drums, bass and other too, from htdemucs_ft run on that instrumental. Other is
    ///             the instrumental minus drums and bass, so the three add up to it exactly;</item>
    ///         <item>or only the split, for a track that already has vocals and instrumental
    ///             (<see cref="SplitStems" />): its instrumental stem is split, and its vocals and instrumental are
    ///             kept.</item>
    ///     </list>
    ///     How:
    ///     <list type="number">
    ///         <item>The track (or its instrumental stem) is decoded by BASS, as it's played, to a 32-bit float WAV, so
    ///             the stems line up with it from the first sample.</item>
    ///         <item>Separator\separate_stems.py (next to the exe) runs in TalentScout's separator environment
    ///             (%LOCALAPPDATA%\TalentScout\separator: Python with audio-separator, CUDA torch, the models and
    ///             ffmpeg; made by TalentScout's tools\setup-separator.ps1). It writes the stems at the track's rate,
    ///             length and level.</item>
    ///         <item><see cref="StemImporter.Analyse" /> checks that they line up and match, and
    ///             <see cref="StemImporter.Import" /> writes the FLACs.</item>
    ///     </list>
    ///     Slow (a minute or two a track on the GPU, more when split), so call it off the UI thread, and not while
    ///     playing: heavy GPU work makes the audio glitch.
    /// </summary>
    public static class StemSeparator
    {
        private const string GeneralModelFile = "model_bs_roformer_ep_317_sdr_12.9755.ckpt";
        private const string RockModelFile = "mbr_inst_rifforge_meskvlla33.ckpt";
        private const string RockConfigFile = "mbr_inst_rifforge_meskvlla33_config.yaml";
        private const string MetalModelFile = "melband_roformer_inst_v1e.ckpt";
        private const string DemucsConfigFile = "htdemucs_ft.yaml";

        /// <summary>The least vocals + instrumental must cancel the track by (see <see cref="CreateStems" />).</summary>
        private const double MinimumMatchDb = 20;

        /// <summary>
        ///     The least drums + bass + other must cancel the instrumental by. Other is the instrumental minus the
        ///     other two, so they cancel it almost completely (only 16-bit rounding is left); less means a broken run.
        /// </summary>
        private const double MinimumSplitMatchDb = 60;

        public static string Root =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TalentScout", "separator");

        private static string PythonExe => Path.Combine(Root, "venv", "Scripts", "python.exe");

        private static string ModelsFolder => Path.Combine(Root, "models");

        private static string BinFolder => Path.Combine(Root, "bin");

        private static string Script =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Separator", "separate_stems.py");

        /// <summary>The separator's output from the last run (Python's log), for when something goes wrong.</summary>
        public static string LogFile => Path.Combine(Path.GetTempPath(), "Halloumi.Shuffler.StemSeparator.log");

        /// <summary>Null if stems can be created here for the chosen preset (and split, if asked), otherwise why not.</summary>
        public static string WhyNotAvailable(StemPreset preset = StemPreset.General, bool split = false)
        {
            var reason = WhyEnvironmentNotAvailable();
            if (reason != null) return reason;

            if (preset == StemPreset.Rock || preset == StemPreset.Metal)
            {
                if (!File.Exists(Path.Combine(ModelsFolder, RockModelFile)) ||
                    !File.Exists(Path.Combine(ModelsFolder, RockConfigFile)))
                    return "The RiffForge model (" + RockModelFile + ") is missing from " + ModelsFolder +
                           ". Install it in UVR and run TalentScout's tools\\setup-separator.ps1.";
                if (preset == StemPreset.Metal && !File.Exists(Path.Combine(ModelsFolder, MetalModelFile)))
                    return "unwa's Inst V1e model (" + MetalModelFile + ") is missing from " + ModelsFolder +
                           ". Run TalentScout's tools\\setup-separator.ps1 (it downloads it).";
            }
            else
            {
                if (!File.Exists(Path.Combine(ModelsFolder, GeneralModelFile)))
                    return "The BS-Roformer model is missing from " + ModelsFolder + ". Run TalentScout's tools\\setup-separator.ps1.";
            }

            return split ? WhySplitNotAvailable() : null;
        }

        /// <summary>Null if existing vocal and instrumental stems can be split here, otherwise why not.</summary>
        public static string WhySplitNotAvailable()
        {
            var reason = WhyEnvironmentNotAvailable();
            if (reason != null) return reason;

            if (!File.Exists(Path.Combine(ModelsFolder, DemucsConfigFile)))
                return "The htdemucs_ft model (" + DemucsConfigFile + ") is missing from " + ModelsFolder +
                       ". Run TalentScout's tools\\setup-separator.ps1.";
            return null;
        }

        private static string WhyEnvironmentNotAvailable()
        {
            if (string.IsNullOrWhiteSpace(StemLibrary.Folder)) return "No stems folder is set (Settings).";
            if (!File.Exists(PythonExe))
                return "TalentScout's stem separator isn't installed (" + Root + "). Run tools\\setup-separator.ps1 from TalentScout.";
            if (!File.Exists(Script)) return "Separator\\separate_stems.py is missing from Shuffler's folder.";
            return null;
        }

        /// <summary>
        ///     Creates the track's stems in the stems library: vocals and instrumental, and drums, bass and other too
        ///     when <paramref name="split" />. Replaces the stems it makes; when not split, any drums, bass and other
        ///     the track had are deleted (they were made from the old instrumental). Throws if anything goes wrong,
        ///     or <see cref="OperationCanceledException" /> if cancelled (the separation is stopped; nothing is saved).
        /// </summary>
        public static void CreateStems(string trackFile, string artist, string title, CancellationToken cancel,
            StemPreset preset = StemPreset.General, bool split = false)
        {
            var reason = WhyNotAvailable(preset, split);
            if (reason != null) throw new InvalidOperationException(reason);

            var work = CreateWorkFolder();
            try
            {
                var input = Path.Combine(work, "track.wav");
                var stems = new Dictionary<StemType, string>
                {
                    { StemType.Vocals, Path.Combine(work, "vocals.wav") },
                    { StemType.Instrumental, Path.Combine(work, "instrumental.wav") }
                };
                var parts = split ? SplitFiles(work) : null;

                WavWriter.Write(trackFile, input, asFloat: true); // the track as the engine plays it
                cancel.ThrowIfCancellationRequested();

                RunSeparator(input, stems, parts, preset, cancel);
                cancel.ThrowIfCancellationRequested();

                // made from what BASS plays, so they should line up exactly: check rather than trust. The bar is lower
                // than for imported stems: BS-Roformer predicts each stem on its own, so vocals + instrumental cancel
                // the track by about 40 dB (UVR's instrumental is the track minus the vocals: 70+ dB). A wrong or
                // broken result is far below 20 dB.
                Check(StemImporter.Analyse(trackFile, stems), MinimumMatchDb, "The separated stems don't match the track");
                if (split)
                    Check(StemImporter.Analyse(stems[StemType.Instrumental], parts), MinimumSplitMatchDb,
                        "The drums, bass and other don't add up to the instrumental");

                cancel.ThrowIfCancellationRequested();
                var all = parts == null ? stems : stems.Concat(parts).ToDictionary(x => x.Key, x => x.Value);
                StemImporter.Import(trackFile, artist, title, all, 0);

                // drums, bass and other made from an older instrumental no longer add up to the new one
                if (!split) DeleteSplitStems(artist, title);
            }
            finally
            {
                DeleteWorkFolder(work);
            }
        }

        /// <summary>
        ///     Splits a track's existing instrumental stem into drums, bass and other (htdemucs_ft) and saves them in
        ///     the stems library, keeping its vocals and instrumental. The track must have usable vocal and
        ///     instrumental stems. Throws if anything goes wrong, or <see cref="OperationCanceledException" /> if
        ///     cancelled (nothing is saved).
        /// </summary>
        public static void SplitStems(string trackFile, string artist, string title, CancellationToken cancel)
        {
            var reason = WhySplitNotAvailable();
            if (reason != null) throw new InvalidOperationException(reason);

            var status = StemLibrary.GetStatus(trackFile, artist, title);
            if (!status.Available)
                throw new InvalidOperationException("The vocal and instrumental stems can't be used: " + status.Message);

            var instrumentalStem = StemLibrary.GetStemFile(artist, title, StemType.Instrumental);
            var work = CreateWorkFolder();
            try
            {
                var input = Path.Combine(work, "instrumental.wav");
                var parts = SplitFiles(work);

                WavWriter.Write(instrumentalStem, input, asFloat: true);
                cancel.ThrowIfCancellationRequested();

                RunSeparator(input, null, parts, StemPreset.General, cancel);
                cancel.ThrowIfCancellationRequested();

                Check(StemImporter.Analyse(instrumentalStem, parts), MinimumSplitMatchDb,
                    "The drums, bass and other don't add up to the instrumental");

                cancel.ThrowIfCancellationRequested();
                StemImporter.Import(trackFile, artist, title, parts, 0);
            }
            finally
            {
                DeleteWorkFolder(work);
            }
        }

        private static Dictionary<StemType, string> SplitFiles(string work)
        {
            return StemLibrary.SplitTypes.ToDictionary(x => x, x => Path.Combine(work, x.ToString().ToLowerInvariant() + ".wav"));
        }

        private static void Check(StemImportAnalysis analysis, double minimumDb, string problem)
        {
            if (!analysis.Consistent || analysis.OffsetFrames != 0 || analysis.MatchDb < minimumDb)
                throw new InvalidOperationException(string.Format(
                    "{0} (offset {1} samples, {2:0} dB). Nothing was saved.", problem, analysis.OffsetFrames, analysis.MatchDb));
        }

        private static void DeleteSplitStems(string artist, string title)
        {
            foreach (var type in StemLibrary.SplitTypes)
            {
                var file = StemLibrary.GetStemFile(artist, title, type);
                if (file != null && File.Exists(file)) File.Delete(file);
            }
        }

        private static string CreateWorkFolder()
        {
            var work = Path.Combine(Path.GetTempPath(), "Halloumi.Shuffler.Stems", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            return work;
        }

        private static void DeleteWorkFolder(string work)
        {
            try { Directory.Delete(work, true); }
            catch { /* a temporary file still open; Windows clears the temp folder */ }
        }

        /// <summary>Runs separate_stems.py: the vocal stage when <paramref name="stems" /> is given, the split stage when <paramref name="parts" /> is.</summary>
        private static void RunSeparator(string input, IDictionary<StemType, string> stems, IDictionary<StemType, string> parts,
            StemPreset preset, CancellationToken cancel)
        {
            var presetArg = preset.ToString().ToLowerInvariant();
            var arguments = new StringBuilder();
            arguments.AppendFormat("-I -u \"{0}\" --input \"{1}\" --models \"{2}\" --bin \"{3}\" --preset {4}",
                Script, input, ModelsFolder, BinFolder, presetArg);
            if (stems != null)
                arguments.AppendFormat(" --vocals \"{0}\" --instrumental \"{1}\"", stems[StemType.Vocals], stems[StemType.Instrumental]);
            if (parts != null)
                arguments.AppendFormat(" --drums \"{0}\" --bass \"{1}\" --other \"{2}\"",
                    parts[StemType.Drums], parts[StemType.Bass], parts[StemType.Other]);

            var log = new StringBuilder();
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(PythonExe, arguments.ToString())
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Root
                }
            })
            {
                process.OutputDataReceived += (s, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch { /* it may already have finished */ }

                using (cancel.Register(() => { try { if (!process.HasExited) process.Kill(); } catch { /* already gone */ } }))
                {
                    process.WaitForExit();
                }
                process.WaitForExit(); // flush the output handlers

                string text;
                lock (log) text = log.ToString();
                try { File.WriteAllText(LogFile, text); }
                catch { /* logging is best effort */ }

                cancel.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                {
                    var error = LastErrorLine(text);
                    throw new InvalidOperationException("The stem separator failed" + (error == null ? "" : ": " + error) +
                                                        ". Its log: " + LogFile);
                }
            }
        }

        private static string LastErrorLine(string log)
        {
            string last = null;
            foreach (var line in log.Split('\n'))
                if (line.StartsWith("ERROR:", StringComparison.Ordinal)) last = line.Substring(6).Trim();
            return last;
        }
    }
}
