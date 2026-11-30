using System;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Fx;

namespace Halloumi.Shuffler.AudioEngine.Channels
{
    public class MixerChannel : Channel
    {
        internal MixerChannelOutputType OutputType { get; set; }

        private int _eqChannel = int.MinValue;

        private int _gainChannel;
        private float _gain;

        public MixerChannel(IBpmProvider bpmProvider = null, MixerChannelOutputType outputType = MixerChannelOutputType.SingleOutput)
            : base(bpmProvider)
        {
            ChannelId = ChannelHelper.InitializeMixerChannel();
            OutputType = outputType;
            SetVolume(100);
        }

        /// <summary>
        ///     A gain on the mixer's output in dB, after its plug-ins (0 = none). Unlike the volume it can boost:
        ///     a reverb at 100% wet comes out well below the dry signal.
        /// </summary>
        public float Gain
        {
            get { return _gain; }
            set
            {
                _gain = value;
                if (_gainChannel == 0)
                {
                    if (value == 0) return;
                    // the volume FX is bass_fx's, and it may not be loaded yet (this is set at start-up, before any
                    // track has made a tempo stream): without it the FX isn't created and nothing is boosted
                    BassFx.BASS_FX_GetVersion();
                    // lowest priority: after the plug-ins (VSTs are 1 and up) and the bass cut (0)
                    _gainChannel = Bass.BASS_ChannelSetFX(ChannelId, BASSFXType.BASS_FX_BFX_VOLUME, -100);
                    if (_gainChannel == 0) return;
                }
                var volume = (float)Math.Pow(10, value / 20.0);
                Bass.BASS_FXSetParameters(_gainChannel, new BASS_BFX_VOLUME(volume, BASSFXChan.BASS_BFX_CHANALL));
            }
        }

        public void CutBass()
        {
            if (!IsMixerEqIntialised())
                InitialiseMixerEq();

            SetBassEq(-15);
        }

        private void InitialiseMixerEq()
        {
            _eqChannel = Bass.BASS_ChannelSetFX(ChannelId, BASSFXType.BASS_FX_DX8_PARAMEQ, 0);
        }

        private bool IsMixerEqIntialised()
        {
            return (_eqChannel != int.MinValue);
        }

        private void SetBassEq(decimal gain)
        {
            // 3-band EQ
            var eq = new BASS_DX8_PARAMEQ
            {
                fBandwidth = 18f,
                fCenter = 100f,
                fGain = (float) gain
            };
            Bass.BASS_FXSetParameters(_eqChannel, eq);
        }
    }

    public enum MixerChannelOutputType
    {
        SingleOutput,
        MultipleOutputs
    }
}