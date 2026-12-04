using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Halloumi.Shuffler.AudioEngine.Plugins
{
    /// <summary>
    ///     What Shuffler knows about the delay plug-ins it controls: which parameter is the delay time (and how to set
    ///     it from the BPM and a note length) and which is the feedback. Each plug-in names its parameters its own way,
    ///     so they are listed by hand. The values were measured by sending a click through each plug-in and timing the
    ///     echoes (docs/audio-engine.md, "Delay plug-ins").
    /// </summary>
    internal static class VstParameterPresets
    {
        private sealed class Preset
        {
            /// <summary>The plug-in's own name (BASS_VST effectName) or its file name, without .dll.</summary>
            public string Plugin;

            public string Parameter;

            public bool SyncToBpm;
            public decimal MinSyncMilliSeconds;
            public decimal MaxSyncMilliSeconds;
            public bool SyncUsingLogScale;
            public Dictionary<decimal, float> SyncNoteValues;

            public bool IsFeedback;

            /// <summary>The feedback's value at the top of the slider (see VstPluginParameter.FeedbackMax).</summary>
            public float FeedbackMax = 1f;

            /// <summary>A switch held at this value whenever the BPM is applied (see VstPluginParameter.HoldAt).</summary>
            public float? HoldAt;
        }

        private static readonly List<Preset> Presets = new List<Preset>
        {
            // Classic Delay (Kjaerhus): Time 50 ms to 5 s, log; keep its own Sync switch off
            new Preset { Plugin = "Classic Delay", Parameter = "Time", SyncToBpm = true, MinSyncMilliSeconds = 50M, MaxSyncMilliSeconds = 5000M, SyncUsingLogScale = true },
            new Preset { Plugin = "Classic Delay", Parameter = "Feedback", IsFeedback = true },

            // Tape Delay (SynthEdit): 60 to 1500 ms, linear. It ignores parameters set by the host (only its own
            // editor changes it), so neither of these is heard; kept so it works if a version does listen
            new Preset { Plugin = "Tape Delay", Parameter = "time", SyncToBpm = true, MinSyncMilliSeconds = 60M, MaxSyncMilliSeconds = 1500M },
            new Preset { Plugin = "Tape Delay", Parameter = "feedb", IsFeedback = true },

            // Bionic Supa Delay: the time knob picks a note of the host tempo in four steps
            new Preset
            {
                Plugin = "Bionic Supa Delay - ED 1_0", Parameter = "delay time", SyncToBpm = true,
                SyncNoteValues = new Dictionary<decimal, float> { { 0.5M, 0.125f }, { 0.25M, 0.375f }, { 0.125M, 0.625f }, { 0.0625M, 0.875f } }
            },
            new Preset { Plugin = "Bionic Supa Delay - ED 1_0", Parameter = "delay feedback", IsFeedback = true },

            // Echomania: four delay lines, each timed by its own numerator and denominator, so only the feedback
            new Preset { Plugin = "Echomania v1_2", Parameter = "master feedback", IsFeedback = true },

            // Outer Space (AudioThing, 64-bit; it calls itself "Outer Space", the file is OuterSpace.dll). With its
            // Sync switch on, the global repeat rate knob picks one of 14 note lengths of the host tempo, evenly
            // spaced (step k at k/13): 1/1, 1/2D, 1/1T, 1/2, 1/4D, 1/2T, 1/4, 1/8D, 1/4T, 1/8, 1/16D, 1/8T, 1/16,
            // 1/16T. The triplets aren't used. Intensity is the repeats: one echo at 0, about 3.5 s at 20%, 7.5 s at
            // 40%; at 60% the echoes stop fading and above it they grow, so the feedback slider tops out at 60%.
            // Measured 2026-12-04 (docs/audio-engine.md)
            new Preset { Plugin = "Outer Space", Parameter = "Sync", HoldAt = 1f },
            new Preset
            {
                Plugin = "Outer Space", Parameter = "Repeat Rate Glo", SyncToBpm = true,
                SyncNoteValues = new Dictionary<decimal, float>
                {
                    { 1M, 0f / 13 }, { 0.75M, 1f / 13 }, { 0.5M, 3f / 13 }, { 0.375M, 4f / 13 }, { 0.25M, 6f / 13 },
                    { 0.1875M, 7f / 13 }, { 0.125M, 9f / 13 }, { 0.09375M, 10f / 13 }, { 0.0625M, 12f / 13 }
                }
            },
            new Preset { Plugin = "Outer Space", Parameter = "Intensity", IsFeedback = true, FeedbackMax = 0.6f }
        };

        /// <summary>Applies what is known about this parameter of this plug-in, if anything.</summary>
        public static void Apply(VstPlugin plugin, VstPlugin.VstPluginParameter parameter)
        {
            var file = WithoutBridgeMarks(Path.GetFileNameWithoutExtension(plugin.Location ?? ""));
            var name = WithoutBridgeMarks(plugin.Name);
            var preset = Presets.FirstOrDefault(p =>
                (Same(name, p.Plugin) || Same(file, p.Plugin)) && Same(parameter.Name?.Trim(), p.Parameter));
            if (preset == null) return;

            parameter.IsFeedback = preset.IsFeedback;
            parameter.FeedbackMax = preset.FeedbackMax;
            parameter.HoldAt = preset.HoldAt;
            if (!preset.SyncToBpm) return;

            parameter.SyncToBpm = true;
            parameter.MinSyncMilliSeconds = preset.MinSyncMilliSeconds;
            parameter.MaxSyncMilliSeconds = preset.MaxSyncMilliSeconds;
            parameter.SyncUsingLogScale = preset.SyncUsingLogScale;
            parameter.SyncNoteValues = preset.SyncNoteValues;
            parameter.VariableSyncNotes = true;
            parameter.SyncNotes = 0.25M;
        }

        /// <summary>
        ///     A 32-bit plug-in wrapped for 64-bit by jBridge calls itself "[jBridge]Classic Delay" and its file is
        ///     "Classic Delay.64.dll": both are the same plug-in as "Classic Delay" (docs/64-bit.md).
        /// </summary>
        private static string WithoutBridgeMarks(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            const string bridge = "[jBridge]";
            if (name.StartsWith(bridge, StringComparison.OrdinalIgnoreCase)) name = name.Substring(bridge.Length);
            if (name.EndsWith(".64", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 3);
            return name.Trim();
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
