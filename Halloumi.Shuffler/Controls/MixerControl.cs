using System;
using System.ComponentModel;
using System.Windows.Forms;
using Halloumi.Shuffler.AudioEngine.BassPlayer;
using Halloumi.Shuffler.AudioLibrary;
using AE = Halloumi.Shuffler.AudioEngine;
using Halloumi.Shuffler;

namespace Halloumi.Shuffler.Controls
{
    public partial class MixerControl : UserControl
    {
        public MixerControl()
        {
            InitializeComponent();
        }

        /// <summary>
        ///     Gets or sets the library.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Library Library { get; set; }

        /// <summary>
        ///     Gets or sets the bass player.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public BassPlayer BassPlayer { get; set; }

        /// <summary>
        ///     Gets or sets the playlist control.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public PlaylistControl PlaylistControl { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ShufflerApplication Application { get; set; }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public SamplerControl SamplerControl { get; private set; }

        public void Initialize()
        {
            SamplerControl.Application = Application;
            SamplerControl.BassPlayer = BassPlayer;
            SamplerControl.PlaylistControl = PlaylistControl;
            trackMixerControl.Application = Application;
            trackMixerControl.BassPlayer = BassPlayer;
            trackMixerControl.Library = Library;
            trackMixerControl.PlaylistControl = PlaylistControl;

            mixOverviewControl.Application = Application;
            stemsControl.Application = Application;

            SamplerControl.Initialize();
            trackMixerControl.Initialize();
            mixOverviewControl.Initialize();
            stemsControl.Initialize();
        }

        public void LoadSettings()
        {
            SamplerControl.LoadSettings();
            trackMixerControl.LoadSettings();

            // the waveform strip's height and the Samples divider are dragged to suit the screen, and remembered
            SplitterMemory.Remember(Application, spltTopBottom, "Mixer.Waveform", 0.25);
            SplitterMemory.Remember(Application, spllLeftRight, "Mixer.Samples", 0.5);
        }

        /// <summary>
        ///     Shows or hides the waveform strip across the top. Hidden, it stops polling the engine.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool WaveformShown
        {
            get { return !spltTopBottom.Panel1Collapsed; }
            set { spltTopBottom.Panel1Collapsed = !value; }
        }

        public void Unload()
        {
        }
    }
}