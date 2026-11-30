using System;
using System.Runtime.InteropServices;
using Un4seen.Bass.AddOn.Vst;

namespace Halloumi.Shuffler.AudioEngine.Channels
{
    /// <summary>
    ///     Tells a channel's VST plug-ins the host tempo: the current BPM. Tempo-synced plug-ins (Bionic Supa Delay's
    ///     time, Classic Delay with its Sync switch on) ask the host for it with audioMasterGetTime; without an answer
    ///     BASS_VST says 120.
    ///     <para>
    ///         The plug-in asks from inside its processing, on BASS's mixer thread, so the answer is a field written
    ///         beforehand (<see cref="Bpm" />) and a block of memory that lives as long as the channel: nothing here
    ///         waits for a lock.
    ///     </para>
    /// </summary>
    internal sealed class VstHostTempo
    {
        private const int AudioMasterGetTime = 7;
        private const int TempoValid = 1 << 10;
        private const int TimeSigValid = 1 << 13;
        private const int TransportPlaying = 1 << 1;

        /// <summary>VstTimeInfo: 8 doubles then 6 ints; a little spare.</summary>
        private const int TimeInfoSize = 128;

        private readonly IntPtr _timeInfo = Marshal.AllocHGlobal(TimeInfoSize);
        private readonly VSTPROC _callback;
        private volatile float _bpm = 120f;

        public VstHostTempo()
        {
            var zero = new byte[TimeInfoSize];
            Marshal.Copy(zero, 0, _timeInfo, TimeInfoSize);
            _callback = Callback; // kept, so the delegate outlives every plug-in it is given to
        }

        /// <summary>The tempo given to the plug-ins.</summary>
        public float Bpm
        {
            get { return _bpm; }
            set { if (value > 0) _bpm = value; }
        }

        /// <summary>Starts answering this plug-in's host calls.</summary>
        public void Attach(int pluginId)
        {
            BassVst.BASS_VST_SetCallback(pluginId, _callback, IntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AudioMasterParam
        {
            public IntPtr AEffect;
            public int Opcode;
            public int Index;
            public int Value;
            public IntPtr Ptr;
            public float Opt;
            public int DoDefault;
        }

        private int Callback(int vstHandle, BASSVSTAction action, int param1, int param2, IntPtr user)
        {
            try
            {
                if (action != BASSVSTAction.BASS_VST_AUDIO_MASTER || param1 == 0) return 0;

                var call = new IntPtr(param1);
                var opcode = Marshal.ReadInt32(call, IntPtr.Size);
                if (opcode != AudioMasterGetTime) return 0;

                // sampleRate 44.1 kHz, tempo; 4/4; tempo valid, playing. Positions stay 0
                Marshal.WriteInt64(_timeInfo, 8, BitConverter.DoubleToInt64Bits(44100.0));
                Marshal.WriteInt64(_timeInfo, 32, BitConverter.DoubleToInt64Bits(_bpm));
                Marshal.WriteInt32(_timeInfo, 64, 4);
                Marshal.WriteInt32(_timeInfo, 68, 4);
                Marshal.WriteInt32(_timeInfo, 84, TempoValid | TimeSigValid | TransportPlaying);

                // answered here, not by BASS_VST's default
                Marshal.WriteInt32(call, Marshal.OffsetOf(typeof(AudioMasterParam), "DoDefault").ToInt32(), 0);
                return _timeInfo.ToInt32();
            }
            catch
            {
                return 0;
            }
        }
    }
}
