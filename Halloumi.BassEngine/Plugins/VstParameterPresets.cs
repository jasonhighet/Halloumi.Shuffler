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

            new Preset { Plugin = "Outerspace X86", Parameter = "Repeat R", SyncToBpm = true, MinSyncMilliSeconds = 500M, MaxSyncMilliSeconds = 175M }
        };

        /// <summary>Applies what is known about this parameter of this plug-in, if anything.</summary>
        public static void Apply(VstPlugin plugin, VstPlugin.VstPluginParameter parameter)
        {
            var file = Path.GetFileNameWithoutExtension(plugin.Location ?? "");
            var preset = Presets.FirstOrDefault(p =>
                (Same(plugin.Name, p.Plugin) || Same(file, p.Plugin)) && Same(parameter.Name?.Trim(), p.Parameter));
            if (preset == null) return;

            parameter.IsFeedback = preset.IsFeedback;
            if (!preset.SyncToBpm) return;

            parameter.SyncToBpm = true;
            parameter.MinSyncMilliSeconds = preset.MinSyncMilliSeconds;
            parameter.MaxSyncMilliSeconds = preset.MaxSyncMilliSeconds;
            parameter.SyncUsingLogScale = preset.SyncUsingLogScale;
            parameter.SyncNoteValues = preset.SyncNoteValues;
            parameter.VariableSyncNotes = true;
            parameter.SyncNotes = 0.25M;
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}
