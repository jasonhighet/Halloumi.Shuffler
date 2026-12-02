using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Un4seen.Bass;
using Un4seen.BassAsio;

namespace Halloumi.Shuffler.AudioEngine.Helpers
{
    /// <summary>
    ///     Plays the main output straight to an ASIO driver (bassasio.dll) instead of a Windows device. The speaker
    ///     output is then a decode channel, and the driver's thread pulls each buffer from it: that thread becomes the
    ///     mixer thread. See docs/audio-engine.md, "ASIO output".
    ///     <para>
    ///         One driver at a time, started once at start-up; changing it takes a restart, like the Output Buffer.
    ///     </para>
    /// </summary>
    public static class AsioOutput
    {
        /// <summary>
        ///     The whole mix runs at this rate. The driver is asked for it; if it is fixed at another rate, BASS ASIO
        ///     resamples.
        /// </summary>
        public const int SampleRate = 44100;

        /// <summary>
        ///     Offered when the driver allows any size in a range, rather than listing every step.
        /// </summary>
        private static readonly int[] StandardBufferSizes = { 32, 64, 128, 256, 512, 1024, 2048 };

        // held in a field so the garbage collector cannot free the delegate while the driver still calls it
        private static ASIOPROC _proc;

        private static int _stream;
        private static int _device = -1;
        private static int _firstChannel;

        // callback timing, written only by the driver's thread, read by Audio Diagnostics
        private static long _budgetTicks;
        private static long _callbacks;
        private static long _slowCallbacks;
        private static long _lateCallbacks;
        private static long _maxCallbackTicks;

        /// <summary>
        ///     True when the main output is playing through an ASIO driver.
        /// </summary>
        public static bool IsRunning => _device >= 0;

        public static string DriverName { get; private set; }

        /// <summary>
        ///     The buffer size asked for when starting, in samples (the driver's own size if it decides).
        /// </summary>
        public static int BufferSamples { get; private set; }

        /// <summary>
        ///     The driver's sample rate (44100 unless the driver is fixed at another rate).
        /// </summary>
        public static double DeviceRate { get; private set; }

        public static string OutputPairName { get; private set; }

        /// <summary>
        ///     The names of the ASIO drivers installed. Empty when there are none, or bassasio.dll is missing.
        /// </summary>
        public static List<string> GetDriverNames()
        {
            try
            {
                return BassAsio.BASS_ASIO_GetDeviceInfos().Select(x => x.name).ToList();
            }
            catch (Exception)
            {
                return new List<string>();
            }
        }

        /// <summary>
        ///     Opens a driver briefly to read its outputs and buffer sizes. Null if it isn't there or won't open
        ///     (another program may have it).
        /// </summary>
        public static AsioDriverDetails GetDriverDetails(string driverName)
        {
            var index = IndexOf(driverName);
            if (index < 0) return null;

            return WithDriver(index, () =>
            {
                var info = BassAsio.BASS_ASIO_GetInfo();
                if (info == null) return null;

                var details = new AsioDriverDetails
                {
                    Name = driverName,
                    PreferredBufferSamples = info.bufpref,
                    BufferSizes = GetBufferSizes(info),
                    SampleRate = BassAsio.BASS_ASIO_GetRate()
                };

                for (var channel = 0; channel + 1 < info.outputs; channel += 2)
                    details.OutputPairs.Add(new AsioOutputPair
                    {
                        FirstChannel = channel,
                        Name = PairName(channel)
                    });

                return details;
            });
        }

        /// <summary>
        ///     Opens the driver's own control panel (the Focusrite's, say), where its buffer size and rate are set.
        ///     False if the driver won't open or has no panel.
        /// </summary>
        public static bool ShowControlPanel(string driverName)
        {
            var index = IndexOf(driverName);
            return index >= 0 && WithDriver(index, BassAsio.BASS_ASIO_ControlPanel);
        }

        /// <summary>
        ///     Starts playing a decode channel (a stereo float stream at <see cref="SampleRate" />) to a driver.
        /// </summary>
        /// <param name="driverName">The driver, as <see cref="GetDriverNames" /> lists it.</param>
        /// <param name="firstChannel">The left output of the pair to play to.</param>
        /// <param name="bufferSamples">The buffer size wanted; the nearest size the driver allows is used.</param>
        /// <param name="stream">The decode channel to pull audio from.</param>
        /// <param name="problem">Why it didn't start, for the start-up warning.</param>
        public static bool Start(string driverName, int firstChannel, int bufferSamples, int stream,
            out string problem)
        {
            problem = null;
            if (IsRunning) Stop();

            var index = IndexOf(driverName);
            if (index < 0)
            {
                problem = "The ASIO driver \"" + driverName + "\" wasn't found (is the audio interface plugged in?).";
                return false;
            }

            if (!BassAsio.BASS_ASIO_Init(index, BASSASIOInit.BASS_ASIO_THREAD))
            {
                problem = "The ASIO driver \"" + driverName + "\" wouldn't start (" + BassAsio.BASS_ASIO_ErrorGetCode()
                          + "). Another program may be using it.";
                return false;
            }

            var info = BassAsio.BASS_ASIO_GetInfo();
            if (info == null || info.outputs < 2)
            {
                problem = "The ASIO driver \"" + driverName + "\" has no stereo output.";
                BassAsio.BASS_ASIO_Free();
                return false;
            }

            if (firstChannel < 0 || firstChannel + 1 >= info.outputs) firstChannel = 0;

            // ask for the mix's rate; if the driver is fixed at another, the channel's rate below makes BASS ASIO
            // resample
            BassAsio.BASS_ASIO_SetRate(SampleRate);

            _stream = stream;
            _proc = Fill;
            var buffer = ChooseBufferSize(info, bufferSamples);

            var started = BassAsio.BASS_ASIO_ChannelEnable(false, firstChannel, _proc, IntPtr.Zero)
                          && BassAsio.BASS_ASIO_ChannelJoin(false, firstChannel + 1, firstChannel)
                          && BassAsio.BASS_ASIO_ChannelSetFormat(false, firstChannel,
                              BASSASIOFormat.BASS_ASIO_FORMAT_FLOAT)
                          && BassAsio.BASS_ASIO_ChannelSetRate(false, firstChannel, SampleRate)
                          && BassAsio.BASS_ASIO_Start(buffer, 0);

            if (!started)
            {
                problem = "The ASIO driver \"" + driverName + "\" wouldn't play (" + BassAsio.BASS_ASIO_ErrorGetCode()
                          + ").";
                BassAsio.BASS_ASIO_Free();
                return false;
            }

            _device = index;
            _firstChannel = firstChannel;
            DriverName = driverName;
            DeviceRate = BassAsio.BASS_ASIO_GetRate();
            BufferSamples = buffer > 0 ? buffer : info.bufpref;
            OutputPairName = PairName(firstChannel);
            _budgetTicks = (long)(Stopwatch.Frequency * BufferSamples / DeviceRate);
            ResetTiming();
            return true;
        }

        /// <summary>
        ///     Stops the driver. Call before the decode channel it pulls from is freed.
        /// </summary>
        public static void Stop()
        {
            if (!IsRunning) return;

            BassAsio.BASS_ASIO_SetDevice(_device);
            BassAsio.BASS_ASIO_Stop();
            BassAsio.BASS_ASIO_Free();
            _device = -1;
        }

        /// <summary>
        ///     Sets the volume of the output pair, 0 - 1. The speaker output's own volume does nothing once it is a
        ///     decode channel, so its volume is set here instead (after the meters' copy, as on a Windows device).
        /// </summary>
        public static void SetVolume(float volume)
        {
            if (!IsRunning) return;
            BassAsio.BASS_ASIO_SetDevice(_device);
            BassAsio.BASS_ASIO_ChannelSetVolume(false, _firstChannel, volume);
            BassAsio.BASS_ASIO_ChannelSetVolume(false, _firstChannel + 1, volume);
        }

        /// <summary>
        ///     How far the audio being mixed is ahead of what is heard, in frames at <see cref="SampleRate" />.
        /// </summary>
        public static int GetLatencyFrames()
        {
            if (!IsRunning) return 0;
            BassAsio.BASS_ASIO_SetDevice(_device);
            var samples = BassAsio.BASS_ASIO_GetLatency(false);
            if (samples <= 0 || DeviceRate <= 0) return 0;
            return (int)(samples * SampleRate / DeviceRate);
        }

        /// <summary>
        ///     The driver's output latency in milliseconds.
        /// </summary>
        public static double GetLatencyMilliseconds()
        {
            return GetLatencyFrames() * 1000D / SampleRate;
        }

        /// <summary>
        ///     The time it takes to process an ASIO buffer, as a percentage of the buffer's length.
        /// </summary>
        public static float GetCpu()
        {
            if (!IsRunning) return 0;
            BassAsio.BASS_ASIO_SetDevice(_device);
            return BassAsio.BASS_ASIO_GetCPU();
        }

        /// <summary>
        ///     Starts counting callbacks afresh, for Audio Diagnostics' watching window.
        /// </summary>
        public static void ResetTiming()
        {
            Interlocked.Exchange(ref _callbacks, 0);
            Interlocked.Exchange(ref _slowCallbacks, 0);
            Interlocked.Exchange(ref _lateCallbacks, 0);
            Interlocked.Exchange(ref _maxCallbackTicks, 0);
        }

        /// <summary>
        ///     How the driver's callbacks have gone since <see cref="ResetTiming" />.
        /// </summary>
        public static AsioTiming GetTiming()
        {
            var budget = _budgetTicks <= 0 ? 1 : _budgetTicks;
            return new AsioTiming
            {
                Callbacks = Interlocked.Read(ref _callbacks),
                SlowCallbacks = Interlocked.Read(ref _slowCallbacks),
                LateCallbacks = Interlocked.Read(ref _lateCallbacks),
                BufferMilliseconds = budget * 1000D / Stopwatch.Frequency,
                MaxCallbackMilliseconds = Interlocked.Read(ref _maxCallbackTicks) * 1000D / Stopwatch.Frequency
            };
        }

        /// <summary>
        ///     The driver's callback, on its own thread: mixes the next buffer of the output. Takes no lock and
        ///     allocates nothing. Times itself, because a callback that takes longer than the buffer lasts is a click.
        /// </summary>
        private static int Fill(bool input, int channel, IntPtr buffer, int length, IntPtr user)
        {
            var start = Stopwatch.GetTimestamp();

            var filled = Bass.BASS_ChannelGetData(_stream, buffer, length);
            if (filled < 0) filled = 0;
            if (filled < length) ZeroMemory(buffer + filled, new IntPtr(length - filled));

            var elapsed = Stopwatch.GetTimestamp() - start;
            Interlocked.Increment(ref _callbacks);
            if (elapsed > _budgetTicks / 2) Interlocked.Increment(ref _slowCallbacks);
            if (elapsed > _budgetTicks) Interlocked.Increment(ref _lateCallbacks);
            if (elapsed > Interlocked.Read(ref _maxCallbackTicks)) Interlocked.Exchange(ref _maxCallbackTicks, elapsed);

            return length;
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlZeroMemory")]
        private static extern void ZeroMemory(IntPtr destination, IntPtr length);

        private static int IndexOf(string driverName)
        {
            if (string.IsNullOrEmpty(driverName)) return -1;
            return GetDriverNames().IndexOf(driverName);
        }

        /// <summary>
        ///     Runs something with a driver open: the running one as it is, or another opened just for this.
        /// </summary>
        private static T WithDriver<T>(int index, Func<T> action)
        {
            try
            {
                if (index == _device)
                {
                    BassAsio.BASS_ASIO_SetDevice(index);
                    return action();
                }

                if (!BassAsio.BASS_ASIO_Init(index, BASSASIOInit.BASS_ASIO_THREAD)) return default(T);
                try
                {
                    return action();
                }
                finally
                {
                    BassAsio.BASS_ASIO_Free();
                    if (IsRunning) BassAsio.BASS_ASIO_SetDevice(_device);
                }
            }
            catch (Exception)
            {
                return default(T);
            }
        }

        private static string PairName(int firstChannel)
        {
            var left = BassAsio.BASS_ASIO_ChannelGetInfo(false, firstChannel)?.name;
            var right = BassAsio.BASS_ASIO_ChannelGetInfo(false, firstChannel + 1)?.name;
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
                return "Outputs " + (firstChannel + 1) + " + " + (firstChannel + 2);
            return left + " + " + right;
        }

        private static List<int> GetBufferSizes(BASS_ASIO_INFO info)
        {
            var sizes = new SortedSet<int> { info.bufpref };

            if (info.bufgran == -1)
            {
                // powers of two between the minimum and maximum
                for (var size = info.bufmin; size > 0 && size <= info.bufmax; size *= 2)
                    sizes.Add(size);
            }
            else if (info.bufgran > 0)
            {
                sizes.Add(info.bufmin);
                sizes.Add(info.bufmax);
                foreach (var size in StandardBufferSizes)
                    if (size >= info.bufmin && size <= info.bufmax && (size - info.bufmin) % info.bufgran == 0)
                        sizes.Add(size);
            }

            return sizes.Where(x => x > 0).ToList();
        }

        /// <summary>
        ///     The allowed size nearest the one wanted (the bigger, on a tie). 0 lets the driver use its own size.
        /// </summary>
        private static int ChooseBufferSize(BASS_ASIO_INFO info, int wanted)
        {
            if (wanted <= 0) return 0;
            var sizes = GetBufferSizes(info);
            if (sizes.Count <= 1) return 0;

            return sizes
                .OrderBy(x => Math.Abs(x - wanted))
                .ThenByDescending(x => x)
                .First();
        }
    }

    /// <summary>
    ///     How long the ASIO driver's callbacks took, for Audio Diagnostics.
    /// </summary>
    public class AsioTiming
    {
        public long Callbacks { get; set; }

        /// <summary>
        ///     Callbacks that took more than half the buffer's length: close calls.
        /// </summary>
        public long SlowCallbacks { get; set; }

        /// <summary>
        ///     Callbacks that took longer than the buffer lasts: almost certainly a click.
        /// </summary>
        public long LateCallbacks { get; set; }

        public double BufferMilliseconds { get; set; }

        public double MaxCallbackMilliseconds { get; set; }
    }
}
