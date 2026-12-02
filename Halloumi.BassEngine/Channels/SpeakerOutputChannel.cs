using System;
using System.Linq;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Channels
{
    public class SpeakerOutputChannel : Channel
    {
        private const int SampleRate = 44100;

        private readonly MonoDownmix _monoDownmix;

        public SpeakerOutputChannel()
            : base(null)
        {
            ChannelId = StartAsio();
            if (ChannelId == 0)
            {
                var mainDevice = AudioEngineHelper.GetMainDevice();
                ChannelId = ChannelHelper.InitializeOutputChannel(mainDevice.Id);
            }

            // Runs after every other DSP on the channel (except the tap), so VST and WinAmp plug-ins still
            // see stereo and only the final output is folded down.
            _monoDownmix = new MonoDownmix(ChannelId, OutputTap.Priority + 1);

            // last of all, so meters and visuals see exactly what is played
            Tap = new OutputTap(ChannelId, SampleRate, GetBufferedFrames);
        }

        /// <summary>
        ///     The copy of the output that level meters and visuals read, instead of reading this channel.
        /// </summary>
        public OutputTap Tap { get; }

        /// <summary>
        ///     True when this output plays through an ASIO driver (a decode channel the driver pulls from) rather
        ///     than a Windows device.
        /// </summary>
        public bool IsAsio { get; private set; }

        /// <summary>
        ///     When an ASIO driver is set, makes the output a decode channel and starts the driver pulling from it.
        ///     0 if none is set or it won't start, and the output goes to Windows instead.
        /// </summary>
        private int StartAsio()
        {
            var driver = AudioEngineHelper.AsioDriver;
            if (string.IsNullOrEmpty(driver)) return 0;

            var channel = ChannelHelper.InitializeMixerChannel();
            if (AsioOutput.Start(driver, AudioEngineHelper.AsioFirstChannel, AudioEngineHelper.AsioBufferSamples,
                    channel, out var problem))
            {
                IsAsio = true;
                return channel;
            }

            Bass.BASS_StreamFree(channel);
            AudioEngineHelper.OutputProblem = problem + " Playing to the Windows output instead.";
            return 0;
        }

        /// <summary>
        ///     A decode channel's volume attribute does nothing, so under ASIO the volume is set on the driver's
        ///     outputs instead.
        /// </summary>
        public override void SetVolume(decimal volume)
        {
            base.SetVolume(volume);
            if (IsAsio) AsioOutput.SetVolume((float)(Math.Max(0, Math.Min(100, volume)) / 100));
        }

        /// <summary>
        ///     The output is mixed this many frames ahead of what is heard: what BASS has buffered for the device,
        ///     or the driver's latency under ASIO.
        /// </summary>
        private int GetBufferedFrames()
        {
            if (IsAsio) return AsioOutput.GetLatencyFrames();

            var bytes = Bass.BASS_ChannelGetData(ChannelId, IntPtr.Zero, (int)BASSData.BASS_DATA_AVAILABLE);
            return bytes <= 0 ? 0 : bytes / (sizeof(float) * 2);
        }

        /// <summary>
        ///     Gets or sets whether the output is folded down to mono (left and right averaged).
        /// </summary>
        public bool Mono
        {
            get => _monoDownmix.Enabled;
            set => _monoDownmix.Enabled = value;
        }
    }
}
