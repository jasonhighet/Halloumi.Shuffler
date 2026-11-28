using System;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Channels;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Mix;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     Carries the current track's vocals (× the send level) from its <see cref="StemSet" /> DSP to the vocal send
    ///     mixer, lined up to the sample with the dry track (docs/stems.md, step 3).
    ///     <para>
    ///         Two steps, because the track is decoded ahead of what is heard:
    ///         <list type="number">
    ///             <item>The <see cref="StemSet" /> DSP (on the track's file stream, which runs ahead) writes the vocals
    ///                 into a ring indexed by track frame (<see cref="Write" />).</item>
    ///             <item>A DSP on the track mixer runs each time the track mixer makes a block. The track has just been
    ///                 read for that block, so its position says which frames are in it; the vocals for exactly those
    ///                 frames (or silence) are queued for the send stream. So the queue fills when the dry track's
    ///                 output buffer fills, by the same amount, and both are emptied by the speaker output at the same
    ///                 rate: the send stays in step with the dry track by construction, through pauses, jumps and
    ///                 silence.</item>
    ///         </list>
    ///         When the track mixer stops making blocks (paused, nothing playing) the dry track's output buffer stands
    ///         still, and so does the queue: the send plays silence without using up the queue, and the effect's tail
    ///         rings out. Frames with no vocals sent read as silence too.
    ///     </para>
    ///     <para>
    ///         Only for tracks at the mixer's sample rate (<see cref="SampleRate" />): the track mixer doesn't resample
    ///         them, so a mixer block holds exactly that many track frames.
    ///     </para>
    ///     <para>Threading: all three callbacks run on BASS threads and share one short lock.</para>
    /// </summary>
    internal sealed class VocalSend
    {
        /// <summary>The track mixer's sample rate (ChannelHelper.InitializeMixerChannel).</summary>
        public const int SampleRate = 44100;

        /// <summary>About 1.5 s at 44.1 kHz, for each of the two rings.</summary>
        private const int CapacityFrames = 65536;

        private readonly object _lock = new object();

        // vocals by track frame, written ahead by the StemSet DSP
        private readonly float[] _byPosition = new float[CapacityFrames * 2];
        private long _writtenFrom = -1;
        private long _writtenTo = -1;

        // vocals in the order the track mixer made them, read by the send stream
        private readonly float[] _queue = new float[CapacityFrames * 2];
        private long _queued;
        private long _played;

        private long _lastTrackFrame = -1;
        private float[] _block = new float[0];

        private readonly STREAMPROC _streamProc;
        private readonly DSPPROC _mixerDsp;
        private volatile Func<long> _trackPosition;

        public VocalSend(MixerChannel trackMixer, MixerChannel sendMixer)
        {
            _streamProc = ReadQueue;
            _mixerDsp = TrackMixerBlock;

            var stream = Bass.BASS_StreamCreate(SampleRate, 2, BASSFlag.BASS_SAMPLE_FLOAT | BASSFlag.BASS_STREAM_DECODE,
                _streamProc, IntPtr.Zero);
            BassMix.BASS_Mixer_StreamAddChannel(sendMixer.ChannelId, stream, BASSFlag.BASS_DEFAULT);

            // watches the track mixer's blocks without changing them
            Bass.BASS_ChannelSetDSP(trackMixer.ChannelId, _mixerDsp, IntPtr.Zero, int.MinValue);
        }

        /// <summary>
        ///     The frame the sending track's stream has reached (its tempo stream position), or a negative number.
        ///     Null: nothing is sent.
        /// </summary>
        public Func<long> TrackPosition
        {
            get { return _trackPosition; }
            set { _trackPosition = value; }
        }

        /// <summary>
        ///     Adds the vocals for track frames from <paramref name="startFrame" /> (stereo, already × the send level).
        ///     A block that doesn't follow on from the last one starts the ring again (a jump).
        /// </summary>
        public void Write(long startFrame, float[] stereo, int frames)
        {
            lock (_lock)
            {
                if (startFrame != _writtenTo) _writtenFrom = startFrame;

                for (var f = 0; f < frames; f++)
                {
                    var slot = (int)((startFrame + f) % CapacityFrames) * 2;
                    _byPosition[slot] = stereo[f * 2];
                    _byPosition[slot + 1] = stereo[f * 2 + 1];
                }

                _writtenTo = startFrame + frames;
                if (_writtenTo - _writtenFrom > CapacityFrames) _writtenFrom = _writtenTo - CapacityFrames;
            }
        }

        /// <summary>The track mixer has made a block: queue the vocals for the track frames in it.</summary>
        private void TrackMixerBlock(int handle, int channel, IntPtr buffer, int length, IntPtr user)
        {
            var frames = length / 8;
            if (frames <= 0) return;

            var position = _trackPosition;
            var end = position == null ? -1 : position();

            lock (_lock)
            {
                // which of this block's frames came from the track, and where in the track they were
                var trackFrames = 0;
                if (end >= 0)
                {
                    var moved = _lastTrackFrame < 0 ? frames : end - _lastTrackFrame;
                    if (moved > 0) trackFrames = moved <= frames ? (int)moved : frames; // more: a jump
                }
                _lastTrackFrame = end;

                var silence = frames - trackFrames; // the track started (or was paused) part-way through
                for (var f = 0; f < frames; f++)
                {
                    var slot = (int)((_queued + f) % CapacityFrames) * 2;
                    var left = 0f;
                    var right = 0f;
                    if (f >= silence)
                    {
                        var trackFrame = end - frames + f;
                        if (trackFrame >= _writtenFrom && trackFrame < _writtenTo)
                        {
                            var from = (int)(trackFrame % CapacityFrames) * 2;
                            left = _byPosition[from];
                            right = _byPosition[from + 1];
                        }
                    }
                    _queue[slot] = left;
                    _queue[slot + 1] = right;
                }
                _queued += frames;
            }
        }

        /// <summary>The send stream: the queued vocals, in step with the dry track's output buffer.</summary>
        private int ReadQueue(int handle, IntPtr buffer, int length, IntPtr user)
        {
            var frames = length / 8;
            var samples = frames * 2;
            if (_block.Length < samples) _block = new float[samples];

            lock (_lock)
            {
                if (_queued - _played > CapacityFrames) _played = _queued - CapacityFrames;

                // only frames the track mixer has made are played: when it stops making blocks (nothing playing,
                // paused), the dry track's output buffer stands still, so the queue does too
                var available = (int)Math.Min(frames, Math.Max(0, _queued - _played));
                for (var f = 0; f < frames; f++)
                {
                    if (f < available)
                    {
                        var slot = (int)((_played + f) % CapacityFrames) * 2;
                        _block[f * 2] = _queue[slot];
                        _block[f * 2 + 1] = _queue[slot + 1];
                    }
                    else
                    {
                        _block[f * 2] = 0f;
                        _block[f * 2 + 1] = 0f;
                    }
                }

                _played += available;
            }

            Marshal.Copy(_block, 0, buffer, samples);
            return length;
        }
    }
}
