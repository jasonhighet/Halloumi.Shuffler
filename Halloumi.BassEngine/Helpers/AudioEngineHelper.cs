using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Helpers
{
    public static class AudioEngineHelper
    {
        private const int DefaultSampleRate = 44100;
        private static bool _engineStarted;

        /// <summary>
        ///     Gets or sets the volume of the bass player as decimal 0 - 100.
        /// </summary>
        public static decimal Volume
        {
            get
            {
                var value = (decimal)(Bass.BASS_GetVolume() * 100);
                Thread.Sleep(1);
                return value;
            }
            set
            {
                if (value < 0 || value > 100) return;
                Bass.BASS_SetVolume((float)(value / 100));
                Thread.Sleep(1);
            }
        }

        /// <summary>
        ///     How much audio is queued ahead of the speakers, in milliseconds (BASS_CONFIG_BUFFER). Everything - pause,
        ///     stems, sends, samples, MIDI - is heard this much after it happens; less can crackle on a busy machine.
        ///     Set before the engine starts (the Output Buffer setting; takes effect on restart). 50 - 1000, default 200.
        /// </summary>
        public static int OutputBufferMilliseconds
        {
            get { return _outputBufferMilliseconds; }
            set { _outputBufferMilliseconds = Math.Max(50, Math.Min(1000, value)); }
        }

        private static int _outputBufferMilliseconds = 200;

        /// <summary>
        ///     The ASIO driver to play the main output through, as <see cref="AsioOutput.GetDriverNames" /> lists it.
        ///     Empty plays it to the default Windows device. Set before the engine starts (the Output setting; takes
        ///     effect on restart). If the driver won't start, the Windows device is used and
        ///     <see cref="OutputProblem" /> says why.
        /// </summary>
        public static string AsioDriver { get; set; } = "";

        /// <summary>
        ///     The left output of the ASIO output pair (0 = outputs 1 and 2).
        /// </summary>
        public static int AsioFirstChannel { get; set; }

        /// <summary>
        ///     The ASIO buffer size wanted, in samples; the nearest size the driver allows is used. 0 = the driver's
        ///     own size.
        /// </summary>
        public static int AsioBufferSamples { get; set; } = 512;

        /// <summary>
        ///     Why the main output isn't on the ASIO driver it was set to (it fell back to Windows); null if it is,
        ///     or none was set.
        /// </summary>
        public static string OutputProblem { get; internal set; }

        /// <summary>
        ///     Initializes the Bass audio engine.
        /// </summary>
        public static void StartAudioEngine(IntPtr windowHandle)
        {
            if (_engineStarted) return;

            BassNet.Registration("jason.highet@gmail.com", "2X1931822152222");

            var mainDevice = GetMainDevice();
            if (mainDevice == null)
                throw new Exception("No sound card");

            InitialiseDevice(mainDevice.Id, windowHandle);

            var monitorDevice = GetMonitorDevice();
            if (monitorDevice != null)
                InitialiseDevice(monitorDevice.Id, windowHandle);

            SetDevice(mainDevice);

            LoadFlacPlugin();

            _engineStarted = true;
        }

        /// <summary>
        ///     True when bassflac.dll is loaded. Without it BASS opens FLAC through Media Foundation, which
        ///     gets the length of a stem wrong, so stems are only used when this is true.
        /// </summary>
        public static bool FlacSupported { get; private set; }

        private static void LoadFlacPlugin()
        {
            var plugin = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bassflac.dll");
            FlacSupported = System.IO.File.Exists(plugin) && Bass.BASS_PluginLoad(plugin) != 0;
        }

        /// <summary>
        ///     Stops the Bass audio engine.
        /// </summary>
        public static void StopAudioEngine()
        {
            if (!_engineStarted) return;

            // the driver's thread pulls from the speaker output, which BASS_Free is about to free
            AsioOutput.Stop();

            Bass.BASS_Stop();
            Bass.BASS_Free();

            _engineStarted = false;
        }

        /// <summary>
        ///     Initializes the monitor device.
        /// </summary>
        /// <param name="deviceId">The monitor device Id.</param>
        public static void InitialiseDevice(int deviceId)
        {
            InitialiseDevice(deviceId, IntPtr.Zero);
        }

        /// <summary>
        ///     Initializes the monitor device.
        /// </summary>
        /// <param name="deviceId">The monitor device Id.</param>
        /// <param name="windowHandle"></param>
        public static void InitialiseDevice(int deviceId, IntPtr windowHandle)
        {
            var deviceInfo = Bass.BASS_GetDeviceInfos()[deviceId];
            if (deviceInfo.IsInitialized) return;

            if (!Bass.BASS_Init(deviceId, DefaultSampleRate, BASSInit.BASS_DEVICE_DEFAULT, windowHandle))
                throw new Exception("Cannot initialize device.");

            Bass.BASS_SetDevice(deviceId);

            Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_BUFFER, OutputBufferMilliseconds);
            Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, 20);
        }

        public static List<Device> GetDevices()
        {
            var bassDevices = Bass.BASS_GetDeviceInfos().ToList();
            return bassDevices.Select(x => new Device
                {
                    Name = x.name,
                    Id = bassDevices.IndexOf(x),
                    IsDefault = x.IsDefault,
                    IsInitialized = x.IsInitialized
                })
                .Where(x => x.Name != "No sound")
                .ToList();
        }

        public static Device GetMonitorDevice()
        {
            return GetDevices().FirstOrDefault(x => !x.IsDefault);
        }

        public static Device GetMainDevice()
        {
            return GetDevices().FirstOrDefault(x => x.IsDefault);
        }

        public static void SetDevice(Device device)
        {
            if(device == null) return;
            SetDevice(device.Id);
        }

        public static void SetDevice(int deviceId)
        {
            if (!Bass.BASS_SetDevice(deviceId))
            {
                throw new Exception("Can't set device");
            }
        }

        public static int GetCurrentDeviceId()
        {
            return Bass.BASS_GetDevice();
        }

        public class Device
        {
            public string Name { get; set; }
            public int Id { get; set; }
            public bool IsDefault { get; set; }
            public bool IsInitialized { get; set; }
        }
    }
}