using System;
using System.Runtime.InteropServices;
using Halloumi.Shuffler.AudioEngine.Channels;
using Un4seen.Bass;
using Un4seen.Bass.AddOn.Mix;

namespace Halloumi.Shuffler.AudioEngine.Stems
{
    /// <summary>
    ///     A dub send bus (docs/stems.md, "Dub sends"): carries what the current track's <see cref="StemSet" /> DSP
    ///     sends (its stems × their send levels) to a send mixer (the dub delay or the dub reverb), lined up to the
    ///     sample with the dry track.
    ///     <para>
    ///         Two steps, because the track is decoded ahead of what is heard:
    ///         <list type="number">
    ///             <item>The <see cref="StemSet" /> DSP (on the track's file stream, which runs ahead) writes the sent
    ///                 audio into a ring indexed by track frame (<see cref="Write" />).</item>
    ///             <item>A DSP on the track mixer runs each time the track mixer makes a block. The track has just been
    ///                 read for that block, so its position says which frames are in it; the sent audio for exactly
    ///                 those frames (or silence) is queued for the send stream. So the queue fills when the dry track's
    ///                 output buffer fills, by the same amount, and both are emptied by the speaker output at the same
    ///                 rate: the send stays in step with the dry track by construction, through pauses, jumps and
    ///                 silence.</item>
    ///         </list>
    ///         When the track mixer stops making blocks (paused, nothing playing) the dry track's output buffer stands
    ///         still, and so does the queue: the send stream stalls, like the dry track. Frames with nothing sent
    ///         are queued as silence, so while the track plays the effect's tail rings out. Frames that have been
    ///         queued are never queued again, so a jump back (a fade loop) after a send has closed hears silence, not
    ///         the old send.
    ///     </para>
    ///     <para>
    ///         Only for tracks at the mixer's sample rate (<see cref="SampleRate" />): the track mixer doesn't resample
    ///         them, so a mixer block holds exactly that many track frames.
    ///     </para>
    ///     <para>Threading: all three callbacks run on BASS threads and share one short lock.</para>
    /// </summary>
    internal sealed class StemSend
    {
        /// <summary>The track mixer's sample rate (ChannelHelper.InitializeMixerChannel).</summary>
        public const int SampleRate = 44100;

        /// <summary>About 1.5 s at 44.1 kHz, for each of the two rings.</summary>
        private const int CapacityFrames = 65536;

        private readonly object _lock = new object();

        // the sent audio by track frame, written ahead by the StemSet DSP
        private readonly float[] _byPosition = new float[CapacityFrames * 2];
        private long _writtenFrom = -1;
        private long _writtenTo = -1;

        // the sent audio in the order the track mixer made them, read by the send stream
        private readonly float[] _queue = new float[CapacityFrames * 2];
        private long _queued;
        private long _played;

        private long _lastTrackFrame = -1;
        private float[] _block = new float[0];

        private readonly STREAMPROC _streamProc;
        private readonly DSPPROC _mixerDsp;
        private volatile Func<long> _trackPosition;

        public StemSend(MixerChannel trackMixer, MixerChannel sendMixer)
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
        ///     Adds the sent audio for track frames from <paramref name="startFrame" /> (stereo, already × the send level).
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

        /// <summary>The track mixer has made a block: queue the sent audio for the track frames in it.</summary>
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

                // what has been queued is never queued again (a jump back hears silence, not an old send)
                if (end > _writtenFrom && end <= _writtenTo) _writtenFrom = end;
            }
        }

        /// <summary>
        ///     The send stream: the queued audio, in step with the dry track's output buffer. It only gives what
        ///     the track mixer has made, so when the track mixer stalls (nothing playing, paused) the send stalls
        ///     too, like every other mixer source. It must not play silence instead: an always-busy source keeps the
        ///     speaker output processing with nothing playing, which runs the WinAmp DSP plug-in all the time, and
        ///     that deadlocks with loading a VST on the speaker output at start-up (the plug-in waits for the UI
        ///     thread while the UI thread waits for the speaker output).
        /// </summary>
        private int ReadQueue(int handle, IntPtr buffer, int length, IntPtr user)
        {
            var frames = length / 8;
            int available;

            lock (_lock)
            {
                if (_queued - _played > CapacityFrames) _played = _queued - CapacityFrames;

                available = (int)Math.Min(frames, Math.Max(0, _queued - _played));
                if (_block.Length < available * 2) _block = new float[available * 2];
                for (var f = 0; f < available; f++)
                {
                    var slot = (int)((_played + f) % CapacityFrames) * 2;
                    _block[f * 2] = _queue[slot];
                    _block[f * 2 + 1] = _queue[slot + 1];
                }

                _played += available;
            }

            if (available > 0) Marshal.Copy(_block, 0, buffer, available * 2);
            return available * 8; // 0: nothing made yet, the source stalls
        }
    }
}
