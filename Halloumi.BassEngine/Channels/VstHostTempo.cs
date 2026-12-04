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
    ///     <para>
    ///         64-bit: BASS_VST's callback passes and returns 32-bit values. The BASS_VST_AUDIO_MASTER_PARAM pointer
    ///         comes split in two (param1 the low half, param2 the high half), and the answer, a pointer to the time
    ///         info, goes back cut to 32 bits, so that block is allocated below 4 GB. See docs/64-bit.md.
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

        /// <summary>BASS_VST_AUDIO_MASTER_PARAM: opcode follows the AEffect pointer; doDefault is the last member.</summary>
        private static readonly int OpcodeOffset = IntPtr.Size;

        private static readonly int DoDefaultOffset = IntPtr.Size == 8 ? 36 : 24;

        private readonly IntPtr _timeInfo = AllocateTimeInfo();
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

        private int Callback(int vstHandle, BASSVSTAction action, int param1, int param2, IntPtr user)
        {
            try
            {
                if (action != BASSVSTAction.BASS_VST_AUDIO_MASTER || param1 == 0) return 0;

                var call = IntPtr.Size == 8
                    ? new IntPtr(((long)(uint)param2 << 32) | (uint)param1)
                    : new IntPtr(param1);
                var opcode = Marshal.ReadInt32(call, OpcodeOffset);
                if (opcode != AudioMasterGetTime) return 0;

                // sampleRate 44.1 kHz, tempo; 4/4; tempo valid, playing. Positions stay 0
                Marshal.WriteInt64(_timeInfo, 8, BitConverter.DoubleToInt64Bits(44100.0));
                Marshal.WriteInt64(_timeInfo, 32, BitConverter.DoubleToInt64Bits(_bpm));
                Marshal.WriteInt32(_timeInfo, 64, 4);
                Marshal.WriteInt32(_timeInfo, 68, 4);
                Marshal.WriteInt32(_timeInfo, 84, TempoValid | TimeSigValid | TransportPlaying);

                // answered here, not by BASS_VST's default
                Marshal.WriteInt32(call, DoDefaultOffset, 0);
                return unchecked((int)_timeInfo.ToInt64());
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        ///     The time info block. In a 64-bit process it must sit below 4 GB, because its address goes back to the
        ///     plug-in through BASS_VST's 32-bit return value: it is reserved at the first free low address. Never freed:
        ///     a plug-in may still read it, and there is one per channel.
        /// </summary>
        private static IntPtr AllocateTimeInfo()
        {
            if (IntPtr.Size == 4) return Marshal.AllocHGlobal(TimeInfoSize);

            for (long address = 0x10000000; address < 0xFFFF0000; address += 0x10000)
            {
                var block = VirtualAlloc(new IntPtr(address), new UIntPtr(TimeInfoSize), MemCommit | MemReserve,
                    PageReadWrite);
                if (block != IntPtr.Zero) return block;
            }

            throw new OutOfMemoryException("No free memory below 4 GB for the VST host tempo.");
        }

        private const uint MemCommit = 0x1000;
        private const uint MemReserve = 0x2000;
        private const uint PageReadWrite = 0x04;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protect);
    }
}
