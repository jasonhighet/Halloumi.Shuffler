using System;
using System.IO;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.AudioEngine.Stems;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.EncFlac;
using Un4seen.Bass.AddOn.Enc;
using Un4seen.Bass.AddOn.Fx;

namespace Halloumi.Shuffler.AudioEngine.Loops
{
    /// <summary>A loop to put onto a track (docs/loop-stems.md, "Rendering").</summary>
    public sealed class LoopSource
    {
        /// <summary>The loop's file.</summary>
        public string File { get; set; }

        /// <summary>How many bars long the loop is.</summary>
        public int Bars { get; set; } = 1;

        /// <summary>
        ///     The loop's tempo, if known. Its bar length is its file's length divided by its bars, unless that's more
        ///     than 4% off this tempo (a file with a tail), when this tempo gives it.
        /// </summary>
        public double? Bpm { get; set; }

        /// <summary>Where the loop's first beat is in its file, in seconds.</summary>
        public double OffsetSeconds { get; set; }

        /// <summary>The track bar the loop's bar 1 lines up with (0 is the tempo map's bar 1). No loop before it.</summary>
        public int StartBar { get; set; }

        /// <summary>Transpose, in semitones.</summary>
        public double Semitones { get; set; }

        /// <summary>
        ///     Drums and percussion (the Perc slots): stretched in short pieces, which keeps hits within a few ms of
        ///     where they belong. Tonal loops keep the stretcher's longer defaults, which sound smoother.
        /// </summary>
        public bool Percussive { get; set; }
    }

    /// <summary>A rendered piece of loop: interleaved float samples, starting at a frame of the track.</summary>
    public sealed class RenderedLoop
    {
        public long StartFrame { get; set; }

        public int Frames { get; set; }

        public int Channels { get; set; }

        public int Rate { get; set; }

        public float[] Samples { get; set; }
    }

    /// <summary>
    ///     Puts a loop onto a track's tempo map, bar by bar (docs/loop-stems.md, "Rendering"): each bar of the track
    ///     gets the matching bar of the loop, time-stretched to the bar's length and transposed in one pass of
    ///     BASS_FX's tempo processing. Each bar is stretched with some of the loop either side of it, so the
    ///     stretcher has run in, and joins the bar before with a short crossfade that ends on the bar line.
    ///     <para>
    ///         Each bar is rendered on its own from the same input, so any range of the track renders the same
    ///         samples however it's split up (<see cref="RenderRange" />).
    ///     </para>
    ///     <para>Uses decode streams only (no mixers, no playback): safe on any thread, with BASS initialised.</para>
    /// </summary>
    public sealed class LoopRenderer : IDisposable
    {
        /// <summary>The join between bars: this long, ending on the bar line.</summary>
        private const double CrossfadeSeconds = 0.005;

        /// <summary>Loop audio stretched before and after each bar, so the stretcher has run in.</summary>
        private const double PreRollSeconds = 0.25;

        private const double PostRollSeconds = 0.1;

        /// <summary>The loop's length gives its bar length when it's within this of its tagged tempo's.</summary>
        private const double FileLengthTolerance = 0.04;

        private readonly LoopSource _loop;
        private readonly TempoMap _map;
        private readonly int _rate;
        private readonly int _channels;
        private readonly int _crossfadeFrames;

        // the loop, decoded, in the output's channels, from its first beat
        private float[] _loopSamples;
        private int _loopFrames;
        private int _loopRate;
        private double _loopBarFrames;
        private double _pitchCorrection;

        /// <summary>
        ///     Opens the loop for rendering onto a track at a sample rate and channel count. The map is copied, so
        ///     later changes to it don't affect this renderer.
        /// </summary>
        public LoopRenderer(LoopSource loop, TempoMap map, int rate, int channels)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (loop.Bars < 1) throw new ArgumentOutOfRangeException(nameof(loop), "A loop is at least one bar long.");

            _loop = loop;
            _map = map.Clone();
            _rate = rate;
            _channels = Math.Max(1, channels);
            _crossfadeFrames = Math.Max(1, (int) (CrossfadeSeconds * rate));
            LoadLoop();
        }

        /// <summary>A renderer for a track's file: at the rate and channels the track plays at.</summary>
        public static LoopRenderer ForTrack(LoopSource loop, TempoMap map, string trackFile)
        {
            var track = AudioInfo.Read(trackFile);
            if (track == null) throw new InvalidOperationException("Can't open the track: " + Bass.BASS_ErrorGetCode());
            return new LoopRenderer(loop, map, track.Rate, track.Channels);
        }

        public void Dispose()
        {
            _loopSamples = null;
        }

        /// <summary>The frame of the track a bar starts at (bar 0 is the tempo map's bar 1).</summary>
        public long BarStartFrame(int bar)
        {
            return (long) Math.Round(_map.TimeOfBeat(_map.BeatOfBar(bar)) * _rate);
        }

        /// <summary>The bar a frame of the track is in.</summary>
        public int BarAt(long frame)
        {
            return _map.BarAtBeat(_map.BeatAt(frame / (double) _rate));
        }

        /// <summary>Renders some whole bars of the track (for auditioning): from a bar, for a number of bars.</summary>
        public RenderedLoop RenderBars(int fromBar, int bars)
        {
            var start = BarStartFrame(fromBar);
            var end = BarStartFrame(fromBar + bars);
            return RenderRange(start, (int) (end - start));
        }

        /// <summary>
        ///     Renders a range of the track's frames: every bar that sounds in it, the parts that fall inside it.
        ///     Silent where the loop doesn't play (before its start bar).
        /// </summary>
        public RenderedLoop RenderRange(long startFrame, int frames)
        {
            var result = new RenderedLoop
            {
                StartFrame = startFrame,
                Frames = Math.Max(0, frames),
                Channels = _channels,
                Rate = _rate,
                Samples = new float[Math.Max(0, frames) * _channels]
            };
            if (frames <= 0) return result;

            var endFrame = startFrame + frames;
            var firstBar = Math.Max(_loop.StartBar, BarAt(startFrame));
            for (var bar = firstBar; ; bar++)
            {
                var barStart = BarStartFrame(bar);
                if (barStart - _crossfadeFrames >= endFrame) break;
                var barEnd = BarStartFrame(bar + 1);
                if (barEnd <= startFrame) continue;
                RenderBar(bar, barStart, barEnd, result);
            }

            return result;
        }

        /// <summary>
        ///     Renders the loop over a whole track to a FLAC file: exactly the track's length, at its rate and with its
        ///     channels. Written to a temporary file and swapped in, so a failure leaves any old render as it was.
        /// </summary>
        public static void RenderTrackFile(LoopSource loop, TempoMap map, string trackFile, string target)
        {
            var track = AudioInfo.Read(trackFile);
            if (track == null) throw new InvalidOperationException("Can't open the track: " + Bass.BASS_ErrorGetCode());

            var folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var temporary = target + ".rendering";

            using (var renderer = new LoopRenderer(loop, map, track.Rate, track.Channels))
            {
                renderer.WriteFlac(track.Frames, temporary);
            }

            if (System.IO.File.Exists(target)) System.IO.File.Replace(temporary, target, null);
            else System.IO.File.Move(temporary, target);
        }

        private void WriteFlac(long totalFrames, string file)
        {
            var output = 0;
            var encoder = 0;
            try
            {
                // the encoder is fed by hand, so it sits on a push stream that's never played (as StemImporter)
                output = Bass.BASS_StreamCreatePush(_rate, _channels, BASSFlag.BASS_STREAM_DECODE, IntPtr.Zero);
                if (output == 0) throw new InvalidOperationException("Can't create the encoder's stream: " + Bass.BASS_ErrorGetCode());

                encoder = BassEnc_Flac.BASS_Encode_FLAC_StartFile(output, "--compression-level-5", BASSEncode.BASS_ENCODE_DEFAULT, file);
                if (encoder == 0) throw new InvalidOperationException("Can't start the FLAC encoder: " + Bass.BASS_ErrorGetCode());

                var blockFrames = _rate * 20;
                var bytes = new byte[blockFrames * _channels * 2];
                for (long position = 0; position < totalFrames; position += blockFrames)
                {
                    var frames = (int) Math.Min(blockFrames, totalFrames - position);
                    var block = RenderRange(position, frames);
                    var count = frames * _channels;
                    for (var i = 0; i < count; i++)
                    {
                        var value = block.Samples[i] * 32767f;
                        var sample = value >= 32767f ? (short) 32767 : value <= -32768f ? (short) -32768 : (short) Math.Round(value);
                        bytes[i * 2] = (byte) sample;
                        bytes[i * 2 + 1] = (byte) (sample >> 8);
                    }

                    if (!BassEnc.BASS_Encode_Write(encoder, bytes, count * 2))
                        throw new InvalidOperationException("The FLAC encoder stopped: " + Bass.BASS_ErrorGetCode());
                }

                BassEnc.BASS_Encode_Stop(encoder);
                encoder = 0;
            }
            finally
            {
                if (encoder != 0) BassEnc.BASS_Encode_Stop(encoder);
                if (output != 0) Bass.BASS_StreamFree(output);
            }
        }

        // ---------- the loop ----------

        private void LoadLoop()
        {
            var handle = Bass.BASS_StreamCreateFile(_loop.File, 0, 0,
                BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_STREAM_PRESCAN);
            if (handle == 0)
                throw new InvalidOperationException("Can't open the loop " + Path.GetFileName(_loop.File) + ": " + Bass.BASS_ErrorGetCode());

            try
            {
                var info = Bass.BASS_ChannelGetInfo(handle);
                var sourceChannels = Math.Max(1, info.chans);
                _loopRate = info.freq;

                var offsetFrames = (long) Math.Round(Math.Max(0, _loop.OffsetSeconds) * _loopRate);
                if (offsetFrames > 0)
                    Bass.BASS_ChannelSetPosition(handle, offsetFrames * 4L * sourceChannels, BASSMode.BASS_POS_BYTE);

                var totalFrames = Bass.BASS_ChannelGetLength(handle) / (4L * sourceChannels) - offsetFrames;
                if (totalFrames <= 0) throw new InvalidOperationException("The loop " + Path.GetFileName(_loop.File) + " is empty.");
                if (totalFrames > _loopRate * 600L) throw new InvalidOperationException("The loop " + Path.GetFileName(_loop.File) + " is over 10 minutes long.");

                var source = new float[totalFrames * sourceChannels];
                var read = 0;
                var buffer = new float[65536 - 65536 % sourceChannels];
                while (read < source.Length)
                {
                    var wanted = Math.Min(buffer.Length, source.Length - read);
                    var got = Bass.BASS_ChannelGetData(handle, buffer, (wanted * 4) | (int) BASSData.BASS_DATA_FLOAT);
                    if (got <= 0) break;
                    Array.Copy(buffer, 0, source, read, got / 4);
                    read += got / 4;
                }

                _loopFrames = read / sourceChannels;
                _loopSamples = ToChannels(source, _loopFrames, sourceChannels, _channels);
            }
            finally
            {
                Bass.BASS_StreamFree(handle);
            }

            // loops are nearly always trimmed to whole bars, and tagged BPMs are often rounded or guessed (a file of
            // exactly 2 bars at 75 tagged 75.59), so the file's length gives the bar unless it's well off the tag (a tail)
            var fileBar = _loopFrames / (double) _loop.Bars;
            _loopBarFrames = fileBar;
            if (_loop.Bpm.HasValue && _loop.Bpm.Value > 20)
            {
                var tagBar = 240.0 / _loop.Bpm.Value * _loopRate;
                if (Math.Abs(fileBar / tagBar - 1) > FileLengthTolerance) _loopBarFrames = tagBar;
            }

            // the loop is stretched as if it were at the track's rate: move the pitch back by the difference
            _pitchCorrection = -12 * Math.Log(_rate / (double) _loopRate, 2);
        }

        /// <summary>Mono to every channel; more channels to fewer by taking the first ones (stereo to mono averages).</summary>
        private static float[] ToChannels(float[] source, int frames, int from, int to)
        {
            if (from == to) return source;

            var result = new float[frames * to];
            for (var f = 0; f < frames; f++)
            {
                for (var c = 0; c < to; c++)
                {
                    float value;
                    if (from == 1) value = source[f];
                    else if (to == 1) value = (source[f * from] + source[f * from + 1]) / 2;
                    else value = source[f * from + Math.Min(c, from - 1)];
                    result[f * to + c] = value;
                }
            }
            return result;
        }

        // ---------- one bar ----------

        /// <summary>
        ///     Stretches the loop's bar for a track bar and adds it to the output, with the crossfade in before the
        ///     bar line and out before the next.
        /// </summary>
        private void RenderBar(int bar, long barStart, long barEnd, RenderedLoop output)
        {
            var outFrames = barEnd - barStart;
            if (outFrames <= _crossfadeFrames) return;

            // the loop starts again from its bar 1 on every bar marker, so its phrase lines up with the track's
            // after a 7-bar phrase or a short bar
            var phraseStart = Math.Max(_loop.StartBar, _map.SectionStartBar(bar));
            var loopBar = ((bar - phraseStart) % _loop.Bars + _loop.Bars) % _loop.Bars;

            // a short bar (2 beats of 4) gets the start of the loop's bar, not all of it squeezed in
            var beats = _map.BeatOfBar(bar + 1) - _map.BeatOfBar(bar);
            var barFrames = _loopBarFrames * Math.Min(1.0, beats / (double) TempoMap.BeatsPerBar);
            var speed = barFrames / outFrames; // loop frames per output frame

            var pre = (int) Math.Ceiling(Math.Max(PreRollSeconds * _loopRate, (_crossfadeFrames + 64) * speed));
            var post = (int) Math.Ceiling(PostRollSeconds * _loopRate);
            var from = loopBar * _loopBarFrames - pre;
            var inputFrames = (int) Math.Ceiling(barFrames) + pre + post;

            var input = ReadLoop(from, inputFrames);
            var stretched = Stretch(input, inputFrames, speed);

            // where the bar line is in what came out: where it should be, then lined up by the hits
            var inputLine = pre + (loopBar * _loopBarFrames - Math.Floor(loopBar * _loopBarFrames));
            var line = (int) Math.Round(inputLine / speed);
            line += AlignmentShift(input, (int) Math.Round(inputLine), (int) Math.Round(barFrames), stretched, line, speed);

            for (long f = -_crossfadeFrames; f < outFrames; f++)
            {
                var target = barStart + f - output.StartFrame;
                if (target < 0) continue;
                if (target >= output.Frames) break;

                var sourceIndex = line + f;
                if (sourceIndex < 0 || sourceIndex >= stretched.Length / _channels) continue;

                float gain = 1;
                if (f < 0) gain = (f + _crossfadeFrames) / (float) _crossfadeFrames;
                else if (f >= outFrames - _crossfadeFrames) gain = (outFrames - f) / (float) _crossfadeFrames;

                var to = (int) target * _channels;
                var src = (int) sourceIndex * _channels;
                for (var c = 0; c < _channels; c++) output.Samples[to + c] += stretched[src + c] * gain;
            }
        }

        /// <summary>
        ///     How far the stretched bar's hits are from where they should be, in output frames. The stretcher
        ///     works in pieces, and slowing down tends to bring hits early (by up to 50 ms with its defaults). The
        ///     onsets (rises in level, 1 ms steps) of the loop's bar, placed where they belong, are matched against
        ///     the stretched audio's within ±40 ms. 0 when the bar has no clear hits (then timing barely matters).
        /// </summary>
        private int AlignmentShift(float[] input, int inputLine, int inputBarFrames, float[] output, int outputLine, double speed)
        {
            var step = Math.Max(1, _rate / 1000);
            var maxLag = 40;
            var steps = (int) (inputBarFrames / speed / step);
            if (steps < 2 * maxLag) return 0;

            var expected = Onsets(input, inputLine, step * speed, steps);
            var actual = Onsets(output, outputLine - maxLag * step, step, steps + 2 * maxLag);

            double best = 0, total = 0;
            var bestLag = 0;
            for (var lag = -maxLag; lag <= maxLag; lag++)
            {
                double score = 0;
                for (var k = 0; k < steps; k++) score += expected[k] * actual[k + lag + maxLag];
                total += score;
                if (score > best)
                {
                    best = score;
                    bestLag = lag;
                }
            }

            // a clear peak, not a flat match (pads, silence)
            var mean = total / (2 * maxLag + 1);
            return best > 0 && best > mean * 1.5 ? bestLag * step : 0;
        }

        /// <summary>Onset strength per step: how much the level rises from one step to the next.</summary>
        private float[] Onsets(float[] samples, int start, double step, int count)
        {
            var result = new float[count];
            var frames = samples.Length / _channels;
            float previous = 0;
            for (var k = 0; k < count; k++)
            {
                float level = 0;
                var from = start + (int) Math.Round(k * step);
                var to = start + (int) Math.Round((k + 1) * step);
                for (var f = from; f < to; f++)
                {
                    if (f < 0 || f >= frames) continue;
                    level += Math.Abs(samples[f * _channels]);
                }
                result[k] = Math.Max(0, level - previous);
                previous = level;
            }
            return result;
        }

        /// <summary>The loop's frames from a position (whole frames from its floor), going round the loop.</summary>
        private float[] ReadLoop(double from, int frames)
        {
            var cycle = Math.Max(1, (int) Math.Round(_loopBarFrames * _loop.Bars));
            var start = (int) Math.Floor(from);
            var result = new float[frames * _channels];
            for (var f = 0; f < frames; f++)
            {
                var position = ((start + f) % cycle + cycle) % cycle;
                if (position >= _loopFrames) continue; // a loop shorter than its bars: silence to the end of the bar
                Array.Copy(_loopSamples, position * _channels, result, f * _channels, _channels);
            }
            return result;
        }

        /// <summary>Time-stretches (speed: input frames per output frame) and transposes, with BASS_FX.</summary>
        private float[] Stretch(float[] input, int frames, double speed)
        {
            var push = Bass.BASS_StreamCreatePush(_rate, _channels, BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE, IntPtr.Zero);
            if (push == 0) throw new InvalidOperationException("Can't create a stream to stretch the loop: " + Bass.BASS_ErrorGetCode());

            var tempo = BassFx.BASS_FX_TempoCreate(push, BASSFlag.BASS_STREAM_DECODE | BASSFlag.BASS_FX_FREESOURCE);
            if (tempo == 0)
            {
                Bass.BASS_StreamFree(push);
                throw new InvalidOperationException("Can't stretch the loop: " + Bass.BASS_ErrorGetCode());
            }

            try
            {
                Bass.BASS_ChannelSetAttribute(tempo, BASSAttribute.BASS_ATTRIB_TEMPO, (float) ((speed - 1) * 100));
                Bass.BASS_ChannelSetAttribute(tempo, BASSAttribute.BASS_ATTRIB_TEMPO_PITCH, (float) (_loop.Semitones + _pitchCorrection));
                if (_loop.Percussive)
                {
                    Bass.BASS_ChannelSetAttribute(tempo, BASSAttribute.BASS_ATTRIB_TEMPO_OPTION_SEQUENCE_MS, 12f);
                    Bass.BASS_ChannelSetAttribute(tempo, BASSAttribute.BASS_ATTRIB_TEMPO_OPTION_SEEKWINDOW_MS, 6f);
                    Bass.BASS_ChannelSetAttribute(tempo, BASSAttribute.BASS_ATTRIB_TEMPO_OPTION_OVERLAP_MS, 3f);
                }

                Bass.BASS_StreamPutData(push, input, input.Length * 4);
                Bass.BASS_StreamPutData(push, IntPtr.Zero, (int) BASSStreamProc.BASS_STREAMPROC_END);

                var expected = (int) (frames / speed) + _rate;
                var result = new float[expected * _channels];
                var read = 0;
                var buffer = new float[16384 - 16384 % _channels];
                while (read < result.Length)
                {
                    var got = Bass.BASS_ChannelGetData(tempo, buffer, (buffer.Length * 4) | (int) BASSData.BASS_DATA_FLOAT);
                    if (got <= 0) break;
                    var count = Math.Min(got / 4, result.Length - read);
                    Array.Copy(buffer, 0, result, read, count);
                    read += count;
                }

                if (read < result.Length) Array.Resize(ref result, read - read % _channels);
                return result;
            }
            finally
            {
                Bass.BASS_StreamFree(tempo);
            }
        }
    }
}
