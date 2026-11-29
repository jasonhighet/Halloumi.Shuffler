using System;
using System.IO;
using System.Text;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     Decodes an audio file with BASS (the flags the engine plays with) and writes it as a WAV, so it lines up
    ///     with what the engine plays from the first sample.
    /// </summary>
    internal static class WavWriter
    {
        /// <summary>
        ///     Writes <paramref name="source" /> to <paramref name="target" /> as a WAV: 32-bit float, or 16-bit PCM
        ///     (a 16-bit FLAC's samples pass through untouched). Throws if the file can't be decoded or is too long
        ///     for a WAV.
        /// </summary>
        public static void Write(string source, string target, bool asFloat)
        {
            var flags = BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN;
            if (asFloat) flags |= BASSFlag.BASS_SAMPLE_FLOAT;

            var handle = Bass.BASS_StreamCreateFile(source, 0, 0, flags);
            if (handle == 0)
                throw new InvalidOperationException("Can't open " + Path.GetFileName(source) + ": " + Bass.BASS_ErrorGetCode());

            try
            {
                var info = Bass.BASS_ChannelGetInfo(handle);
                var channels = (short)Math.Max(1, info.chans);
                var bytesPerSample = (short)(asFloat ? 4 : 2);
                var dataBytes = Bass.BASS_ChannelGetLength(handle, BASSMode.BASS_POS_BYTE);
                if (dataBytes <= 0 || dataBytes > int.MaxValue - 64)
                    throw new InvalidOperationException(Path.GetFileName(source) + " is too long for a WAV file.");

                using (var stream = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                    writer.Write((int)(36 + dataBytes));
                    writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                    writer.Write(16);
                    writer.Write((short)(asFloat ? 3 : 1)); // IEEE float or PCM
                    writer.Write(channels);
                    writer.Write(info.freq);
                    writer.Write(info.freq * channels * bytesPerSample);
                    writer.Write((short)(channels * bytesPerSample));
                    writer.Write((short)(bytesPerSample * 8));
                    writer.Write(Encoding.ASCII.GetBytes("data"));
                    var sizePosition = stream.Position;
                    writer.Write((int)dataBytes);

                    var buffer = new byte[1 << 16];
                    long written = 0;
                    int got;
                    while ((got = Bass.BASS_ChannelGetData(handle, buffer, buffer.Length)) > 0)
                    {
                        writer.Write(buffer, 0, got);
                        written += got;
                    }

                    if (written != dataBytes)
                    {
                        // the length BASS gave was off: fix the header to what was decoded
                        stream.Position = 4;
                        writer.Write((int)(36 + written));
                        stream.Position = sizePosition;
                        writer.Write((int)written);
                    }
                }
            }
            finally
            {
                Bass.BASS_StreamFree(handle);
            }
        }
    }
}
