using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>Separation model preset for creating stems.</summary>
    public enum StemPreset
    {
        General,
        Rock
    }

    /// <summary>
    ///     Creates a track's stems (docs/stems.md, step 5): splits it into vocals and instrumental with BS-Roformer
    ///     (General) or RiffForge (Rock) and saves them in the stems library.
    ///     <list type="number">
    ///         <item>The track is decoded by BASS, as it's played, to a 32-bit float WAV, so the stems line up with it
    ///             from the first sample.</item>
    ///         <item>Separator\separate_stems.py (next to the exe) runs in TalentScout's separator environment
    ///             (%LOCALAPPDATA%\TalentScout\separator: Python with audio-separator, CUDA torch, the models and
    ///             ffmpeg; made by TalentScout's tools\setup-separator.ps1). It writes the two stems at the track's
    ///             rate, length and level.</item>
    ///         <item><see cref="StemImporter.Analyse" /> checks that they line up and match, and
    ///             <see cref="StemImporter.Import" /> writes the FLACs.</item>
    ///     </list>
    ///     Slow (a minute or two a track, on the GPU), so call it off the UI thread, and not while playing: heavy GPU
    ///     work makes the audio glitch.
    /// </summary>
    public static class StemSeparator
    {
        private const string GeneralModelFile = "model_bs_roformer_ep_317_sdr_12.9755.ckpt";
        private const string RockModelFile = "mbr_inst_rifforge_meskvlla33.ckpt";
        private const string RockConfigFile = "mbr_inst_rifforge_meskvlla33_config.yaml";

        /// <summary>The least vocals + instrumental must cancel the track by (see <see cref="CreateStems" />).</summary>
        private const double MinimumMatchDb = 20;

        public static string Root =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TalentScout", "separator");

        private static string PythonExe => Path.Combine(Root, "venv", "Scripts", "python.exe");

        private static string ModelsFolder => Path.Combine(Root, "models");

        private static string BinFolder => Path.Combine(Root, "bin");

        private static string Script =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Separator", "separate_stems.py");

        /// <summary>The separator's output from the last run (Python's log), for when something goes wrong.</summary>
        public static string LogFile => Path.Combine(Path.GetTempPath(), "Halloumi.Shuffler.StemSeparator.log");

        /// <summary>Null if stems can be created here for the chosen preset, otherwise why not.</summary>
        public static string WhyNotAvailable(StemPreset preset = StemPreset.General)
        {
            if (string.IsNullOrWhiteSpace(StemLibrary.Folder)) return "No stems folder is set (Settings).";
            if (!File.Exists(PythonExe))
                return "TalentScout's stem separator isn't installed (" + Root + "). Run tools\\setup-separator.ps1 from TalentScout.";
            if (!File.Exists(Script)) return "Separator\\separate_stems.py is missing from Shuffler's folder.";

            if (preset == StemPreset.Rock)
            {
                if (!File.Exists(Path.Combine(ModelsFolder, RockModelFile)) ||
                    !File.Exists(Path.Combine(ModelsFolder, RockConfigFile)))
                    return "The RiffForge model (" + RockModelFile + ") is missing from " + ModelsFolder +
                           ". Install it in UVR and run TalentScout's tools\\setup-separator.ps1.";
            }
            else
            {
                if (!File.Exists(Path.Combine(ModelsFolder, GeneralModelFile)))
                    return "The BS-Roformer model is missing from " + ModelsFolder + ". Run TalentScout's tools\\setup-separator.ps1.";
            }

            return null;
        }

        /// <summary>
        ///     Creates the track's stems in the stems library, replacing any it has. Throws if anything goes wrong,
        ///     or <see cref="OperationCanceledException" /> if cancelled (the separation is stopped; nothing is saved).
        /// </summary>
        public static void CreateStems(string trackFile, string artist, string title, CancellationToken cancel,
            StemPreset preset = StemPreset.General)
        {
            var reason = WhyNotAvailable(preset);
            if (reason != null) throw new InvalidOperationException(reason);

            var work = Path.Combine(Path.GetTempPath(), "Halloumi.Shuffler.Stems", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                var input = Path.Combine(work, "track.wav");
                var vocals = Path.Combine(work, "vocals.wav");
                var instrumental = Path.Combine(work, "instrumental.wav");

                DecodeToWav(trackFile, input);
                cancel.ThrowIfCancellationRequested();

                RunSeparator(input, vocals, instrumental, preset, cancel);
                cancel.ThrowIfCancellationRequested();

                var stems = new Dictionary<StemType, string>
                {
                    { StemType.Vocals, vocals },
                    { StemType.Instrumental, instrumental }
                };

                // made from what BASS plays, so they should line up exactly: check rather than trust. The bar is lower
                // than for imported stems: BS-Roformer predicts each stem on its own, so vocals + instrumental cancel
                // the track by about 40 dB (UVR's instrumental is the track minus the vocals: 70+ dB). A wrong or
                // broken result is far below 20 dB.
                var analysis = StemImporter.Analyse(trackFile, stems);
                if (!analysis.Consistent || analysis.OffsetFrames != 0 || analysis.MatchDb < MinimumMatchDb)
                    throw new InvalidOperationException(string.Format(
                        "The separated stems don't match the track (offset {0} samples, {1:0} dB). Nothing was saved.",
                        analysis.OffsetFrames, analysis.MatchDb));

                cancel.ThrowIfCancellationRequested();
                StemImporter.Import(trackFile, artist, title, stems, 0);
            }
            finally
            {
                try { Directory.Delete(work, true); }
                catch { /* a temporary file still open; Windows clears the temp folder */ }
            }
        }

        /// <summary>The track as the engine plays it (same decode flags), as a 32-bit float WAV.</summary>
        private static void DecodeToWav(string trackFile, string target)
        {
            var handle = Bass.BASS_StreamCreateFile(trackFile, 0, 0,
                BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN);
            if (handle == 0) throw new InvalidOperationException("Can't open the track: " + Bass.BASS_ErrorGetCode());

            try
            {
                var info = Bass.BASS_ChannelGetInfo(handle);
                var channels = (short)Math.Max(1, info.chans);
                var dataBytes = Bass.BASS_ChannelGetLength(handle, BASSMode.BASS_POS_BYTE);
                if (dataBytes <= 0 || dataBytes > int.MaxValue - 64) throw new InvalidOperationException("The track is too long to separate.");

                using (var stream = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write((int)(36 + dataBytes));
                    writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    writer.Write(16);
                    writer.Write((short)3); // IEEE float
                    writer.Write(channels);
                    writer.Write(info.freq);
                    writer.Write(info.freq * channels * 4);
                    writer.Write((short)(channels * 4));
                    writer.Write((short)32);
                    writer.Write(Encoding.ASCII.GetBytes("data"));
                    var sizePosition = stream.Position;
                    writer.Write((int)dataBytes);

                    var buffer = new byte[1 << 16];
                    long written = 0;
                    int got;
                    while ((got = Bass.BASS_ChannelGetData(handle, buffer, buffer.Length)) > 0)
                    {
                        writer.Write(buffer, 0, got);
                        written += got;
                    }

                    if (written != dataBytes)
                    {
                        // the length BASS gave was off: fix the header to what was decoded
                        stream.Position = 4;
                        writer.Write((int)(36 + written));
                        stream.Position = sizePosition;
                        writer.Write((int)written);
                    }
                }
            }
            finally
            {
                Bass.BASS_StreamFree(handle);
            }
        }

        private static void RunSeparator(string input, string vocals, string instrumental, StemPreset preset, CancellationToken cancel)
        {
            var presetArg = preset == StemPreset.Rock ? "rock" : "general";
            var arguments = string.Format("-I -u \"{0}\" --input \"{1}\" --vocals \"{2}\" --instrumental \"{3}\" --models \"{4}\" --bin \"{5}\" --preset {6}",
                Script, input, vocals, instrumental, ModelsFolder, BinFolder, presetArg);

            var log = new StringBuilder();
            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo(PythonExe, arguments)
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
