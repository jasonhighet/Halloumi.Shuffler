using System.Collections.Generic;

namespace Halloumi.Shuffler.AudioEngine.Plugins
{
    /// <summary>
    ///     Represents a VST plug-in.
    /// </summary>
    public class VstPlugin
    {
        public int EditorHeight;
        public int EditorWidth;
        public VstPluginConfigForm Form;
        public int Id;
        public string Location;
        public string Name;
        public List<VstPluginParameter> Parameters;

        public class VstPluginParameter
        {
            /// <summary>
            ///     The identifier of the parameter
            /// </summary>
            public int Id;

            /// <summary>
            ///     The sync length in milliseconds when the VST knob is set to 100
            ///     Used to convert the current BPM -> milliseconds -> the VST knob value (1-100)
            /// </summary>
            public decimal MaxSyncMilliSeconds;

            /// <summary>
            ///     The sync length in milliseconds when the VST knob is set to 0.
            ///     Used to convert the current BPM -> milliseconds -> the VST knob value (1-100)
            /// </summary>
            public decimal MinSyncMilliSeconds;

            /// <summary>
            ///     The name of the parameter
            /// </summary>
            public string Name;

            /// <summary>
            ///     The note length (1, 1/2, 1/4, 1/8 etc) used to calculated the sync length from the BPM
            /// </summary>
            public decimal SyncNotes = 0.25M;

            /// <summary>
            ///     If true, sync note length can be changed using the UI. If false, is fixed
            /// </summary>
            public bool VariableSyncNotes = false;

            /// <summary>
            ///     If true, synchronize this parameter (in milliseconds) to the current BPM
            /// </summary>
            public bool SyncToBpm;

            /// <summary>
            ///     If true, the range between min and mix milliseconds should be calculated using a logarithmic scale
            /// </summary>
            public bool SyncUsingLogScale = false;

            /// <summary>
            ///     For a delay whose time knob picks a note length of the host tempo (it steps, it isn't in
            ///     milliseconds): the knob value for each note length. The host tempo is the current BPM (see
            ///     <see cref="Channels.VstHostTempo" />), so only the note length is set. Null for a knob in milliseconds.
            /// </summary>
            public Dictionary<decimal, float> SyncNoteValues;

            /// <summary>
            ///     A switch the plug-in needs in one position for the BPM sync to work (Outer Space's Sync on, so its
            ///     time knob picks note lengths): set to this value each time the BPM is applied, so a saved or
            ///     hand-moved setting can't leave it off. Null for every other parameter.
            /// </summary>
            public float? HoldAt;

            /// <summary>
            ///     If true, this is the delay's feedback (how long the echoes hang around), moved by the channel's
            ///     <see cref="Channels.Channel.Feedback" /> from 0 up to <see cref="FeedbackMax" />.
            /// </summary>
            public bool IsFeedback;

            /// <summary>
            ///     The feedback parameter's value at the top of the channel's feedback (1 = its whole range). Lower for
            ///     a delay whose echoes stop fading well before the top of its knob (Outer Space: they hold steady
            ///     at 60% and grow above it), so the whole slider is a usable echo length.
            /// </summary>
            public float FeedbackMax = 1f;
        }
    }
}