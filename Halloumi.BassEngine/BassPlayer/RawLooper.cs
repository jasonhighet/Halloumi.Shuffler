using System;
using System.Collections.Generic;
using System.IO;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.AudioEngine.Models;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Loops a section of a track on its own mixer, separate from the track slots. Used for
    ///     auditioning loops and samples.
    /// </summary>
    internal class RawLooper
    {
        private readonly MixingDesk _desk;
        private readonly TrackLoader _loader;
        private readonly SyncDispatcher _syncs;
        private BeatClicker _clicker;
        private LoopPreview _preview;

        public RawLooper(MixingDesk desk, TrackLoader loader, SyncDispatcher syncs)
        {
            _desk = desk;
            _loader = loader;
            _syncs = syncs;

            syncs.On(TrackSyncType.EndRawLoop, track => LoopBack());
        }

        /// <summary>
        ///     The track being looped, or null.
        /// </summary>
        public Track Track { get; private set; }

        /// <summary>
        ///     Loads a track to loop, replacing the one loaded. The whole track is the loop until
        ///     SetPositions is called.
        /// </summary>
        public Track Load(string filename)
        {
            if (!File.Exists(filename)) throw new Exception("Cannot find file " + filename);

            if (Track != null) Unload();

            var track = _loader.CreateUncachedTrack(filename);
            _loader.LoadTagData(track);
            ExtendedAttributesHelper.LoadExtendedAttributes(track);
            _loader.LoadTrackAudioData(track);

            track.SyncProc = _syncs.Callback;
            track.CurrentStartLoop = 0;
            track.CurrentEndLoop = 0;
            track.RawLoopStart = 0;
            track.RawLoopEnd = track.Length;

            AudioStreamHelper.AddToMixer(track, _desk.RawLoopMixer);
            Track = track;

            SetPositions(0, track.Length, 0);

            return Track;
        }

        public void Unload()
        {
            if (Track == null) return;
            SetClicks(null);
            SetPreview(null, 0);
            _loader.Unload(Track);
            Track = null;
        }

        /// <summary>
        ///     Sets the loop section and jumps to the offset.
        /// </summary>
        /// <param name="start">The loop start (samples).</param>
        /// <param name="end">The loop end (samples); capped just short of the end of the track.</param>
        /// <param name="offset">Where to start playing the first time round; the start if outside the loop.</param>
        public void SetPositions(long start, long end, long offset)
        {
            var track = Track;
            if (track == null) return;
            if (start < 0 || end > track.Length) return;
            if (end <= 0 || end <= start) return;

            var maxEnd = track.Length - 500;
            if (end > maxEnd) end = maxEnd;

            if (offset < start || offset > end)
                offset = start;

            track.RawLoopStart = start;
            track.RawLoopEnd = end;
            track.RawLoopOffset = offset;

            AudioStreamHelper.SetPosition(track, track.RawLoopOffset);

            SetSyncs(track);
        }

        /// <summary>
        ///     Moves the loop section without restarting it, so that a loop can be adjusted while it plays.
        ///     Playback carries on from where it is (or from the new start, if it is now outside the section),
        ///     and the loop wraps back to the new start.
        /// </summary>
        public void UpdatePositions(long start, long end)
        {
            var track = Track;
            if (track == null) return;
            if (start < 0 || end > track.Length) return;
            if (end <= 0 || end <= start) return;

            var maxEnd = track.Length - 500;
            if (end > maxEnd) end = maxEnd;
            if (end <= start) return;

            track.RawLoopStart = start;
            track.RawLoopEnd = end;
            track.RawLoopOffset = start;

            var position = AudioStreamHelper.GetPosition(track);
            if (position < start || position >= end)
                AudioStreamHelper.SetPosition(track, start);

            SetSyncs(track);
        }

        /// <summary>
        ///     Plays from the loop offset.
        /// </summary>
        public void Play()
        {
            var track = Track;
            if (track == null) return;

            AudioStreamHelper.Pause(track);
            AudioStreamHelper.SetPosition(track, track.RawLoopOffset);
            AudioStreamHelper.Play(track);
        }

        /// <summary>
        ///     The loop end has been reached: jump back to the loop offset. Runs on the mixer thread, so it only
        ///     moves the position (no pause and replay, which would sleep on the mixer thread).
        /// </summary>
        private void LoopBack()
        {
            var track = Track;
            if (track == null) return;

            AudioStreamHelper.SetPosition(track, track.RawLoopOffset);
        }

        public void Stop()
        {
            if (Track == null) return;
            AudioStreamHelper.Pause(Track);
        }

        /// <summary>
        ///     Clicks on every beat of a tempo map while the loop plays (null for none), to check the map by ear
        ///     (docs/loop-stems.md, "Click track"). The map is copied: change it, then call this again.
        /// </summary>
        public void SetClicks(TempoMap map)
        {
            if (map == null || Track == null)
            {
                _clicker?.Dispose();
                _clicker = null;
                return;
            }

            if (_clicker == null) _clicker = new BeatClicker(Track.SourceChannelId, map.Clone());
            else _clicker.Map = map.Clone();
        }

        /// <summary>
        ///     Mixes a rendered piece of loop into the track where it belongs (auditioning loops, docs/loop-stems.md).
        ///     Null stops it.
        /// </summary>
        public void SetPreview(Loops.RenderedLoop loop, float level)
        {
            if (loop == null || Track == null)
            {
                _preview?.Dispose();
                _preview = null;
                return;
            }

            if (_preview == null) _preview = new LoopPreview(Track.SourceChannelId);
            _preview.Level = level;
            _preview.Loop = loop;
        }

        public void SetPreviewLevel(float level)
        {
            if (_preview != null) _preview.Level = level;
        }

        private static void SetSyncs(Track track)
        {
            track.Syncs.ReplaceAll(new[]
            {
                new KeyValuePair<TrackSyncType, long>(TrackSyncType.TrackEnd, track.Length),
                new KeyValuePair<TrackSyncType, long>(TrackSyncType.EndRawLoop, track.RawLoopEnd)
            });
        }
    }
}
