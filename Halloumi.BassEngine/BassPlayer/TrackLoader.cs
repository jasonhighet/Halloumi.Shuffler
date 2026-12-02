using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Mixing;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Loads tracks (details, tags, saved attributes, audio) and unloads their audio.
    ///     A track's details stay cached for the life of the player; its audio is loaded when it is
    ///     needed and freed when it is no longer in a slot or among the last few loaded.
    /// </summary>
    [SuppressMessage("ReSharper", "CompareOfFloatsByEqualityOperator")]
    internal class TrackLoader
    {
        private readonly TrackCache _cache = new TrackCache();
        private readonly MixingDesk _desk;

        public TrackLoader(MixingDesk desk)
        {
            _desk = desk;
        }

        /// <summary>
        ///     Fade settings for tracks with no hand-set fade points.
        /// </summary>
        public FadeDefaults FadeDefaults { get; } = new FadeDefaults();

        /// <summary>
        ///     Loads the details and meta data about a track (not its audio). Returns the cached
        ///     track if it is already loaded.
        /// </summary>
        public Track LoadTrack(string filename)
        {
            var cachedTrack = _cache.Find(filename);
            if (cachedTrack != null) return cachedTrack;

            if (!File.Exists(filename)) throw new Exception("Cannot find file " + filename);

            var track = _cache.CreateTrack(filename);

            GuessArtistAndTitleFromFilename(track);

            ExtendedAttributesHelper.LoadExtendedAttributes(track);

            _cache.Add(track);

            LoadTagData(track);

            return track;
        }

        public Track LoadTrackAndAudio(string filename)
        {
            var track = LoadTrack(filename);

            if (track.IsAudioLoaded()) return track;

            LoadTrackAudioData(track);
            ExtendedAttributesHelper.LoadExtendedAttributes(track);

            return track;
        }

        /// <summary>
        ///     Makes a track that is not cached (the raw-loop track).
        /// </summary>
        public Track CreateUncachedTrack(string filename)
        {
            var track = _cache.CreateTrack(filename);
            GuessArtistAndTitleFromFilename(track);
            return track;
        }

        public Track Find(string filename)
        {
            return _cache.Find(filename);
        }

        public bool IsTrackLoaded(string filename)
        {
            return _cache.Contains(filename);
        }

        /// <summary>
        ///     Loads data for a track from its mp3 tags
        /// </summary>
        public void LoadTagData(Track track)
        {
            if (track == null) return;

            if ((Path.GetExtension(track.Filename) + "").ToLower() == ".wav") return;

            lock (track)
            {
                if (track.TagDataLoaded) return;

                var tags = TagHelper.LoadTags(track.Filename);

                track.Title = tags.Title;
                track.Artist = tags.Artist;

                if (track.Title == "" || track.Artist == "")
                    GuessArtistAndTitleFromFilename(track);

                track.Gain = tags.PlaybackGain;

                if (!string.IsNullOrEmpty(tags.Key))
                    track.Key = tags.Key;

                if (tags.Bpm.HasValue)
                    track.TagBpm = tags.Bpm.Value;

                if (tags.Length.HasValue)
                    track.Length = (long) tags.Length.Value * 1000;

                track.TagDataLoaded = true;
            }
        }

        /// <summary>
        ///     Measures an mp3's ReplayGain 2.0 and writes it to its tags, unless it already has ReplayGain 2.0 tags.
        ///     A loaded copy of the track plays with the new gain straight away. Slow (decodes the whole file):
        ///     call it off the UI thread. Returns the track's replay gain afterwards. docs/replay-gain.md
        /// </summary>
        public ReplayGain.Status MeasureReplayGain(string filename)
        {
            if ((Path.GetExtension(filename) + "").ToLower() != ".mp3")
                return new ReplayGain.Status { Problem = "Only mp3s are levelled." };
            if (!File.Exists(filename))
                return new ReplayGain.Status { Problem = "The file wasn't found." };

            if (ReplayGain.IsMeasured(filename))
                return GetReplayGainStatus(filename, false);

            var measurement = ReplayGain.Measure(filename);
            if (measurement == null)
                return new ReplayGain.Status { Problem = "It couldn't be measured (silent, or it can't be decoded)." };

            ReplayGain.WriteTags(filename, measurement);
            TagHelper.ClearCache(filename);

            var track = _cache.Find(filename);
            if (track != null)
            {
                lock (track)
                {
                    track.Gain = ReplayGain.PlaybackGain(measurement.GainDb, measurement.Peak);
                    AudioStreamHelper.SetReplayGain(track);
                    if (track.Stems != null) track.Stems.SendScale = ReplayGain.ToLinear(track.Gain);
                }
            }

            return GetReplayGainStatus(filename, true);
        }

        private static ReplayGain.Status GetReplayGainStatus(string filename, bool justMeasured)
        {
            var tags = TagHelper.LoadTags(filename);
            return new ReplayGain.Status
            {
                GainDb = tags?.Gain,
                PlaybackGainDb = tags?.PlaybackGain ?? 0f,
                IsReplayGain2 = true,
                JustMeasured = justMeasured
            };
        }

        /// <summary>
        ///     Loads the track audio data, then its saved attributes, then fills in any fade points
        ///     the attributes did not set.
        /// </summary>
        public Track LoadTrackAudioData(Track track)
        {
            if (track.IsAudioLoaded()) return track;

            if (!track.TagDataLoaded) LoadTagData(track);

            lock (track)
            {
                AudioStreamHelper.LoadAudio(track);

                // the fade points are set from scratch below, so any live move is gone
                track.ForgetLiveShifts();
                FadeDefaults.ResetFades(track);

                ExtendedAttributesHelper.LoadExtendedAttributes(track);

                FadeDefaults.FillMissingFadePoints(track);

                // the track's stems, if it has any (docs/stems.md); never stops the track loading
                StemSet.Attach(track);

                // its rendered loop slots (docs/loop-stems.md), likewise
                Loops.LoopSet.Attach(track);
            }

            _cache.MarkRecent(track);

            return track;
        }

        /// <summary>
        ///     Unloads the track's audio data (and its syncs).
        /// </summary>
        public void UnloadTrackAudioData(Track track)
        {
            if (!track.IsAudioLoaded()) return;

            // a fade moved live was for that play only
            track.RemoveLiveShifts();

            track.Syncs.Clear();

            AudioStreamHelper.RemoveFromMixer(track, _desk.TrackMixer);

            // unhook the stems before the audio they're mixed into is freed
            StemSet.Detach(track);
            Loops.LoopSet.Detach(track);

            AudioStreamHelper.UnloadAudio(track);
            track.SyncProc = null;
        }

        /// <summary>
        ///     Unloads a track's audio and drops it from the cache.
        /// </summary>
        public void Unload(Track track)
        {
            AudioStreamHelper.Pause(track);
            UnloadTrackAudioData(track);
            _cache.Remove(track);
        }

        /// <summary>
        ///     Unloads the audio of tracks that are not in use and were not loaded recently.
        /// </summary>
        public void UnloadUnusedAudioData(Func<Track, bool> isInUse)
        {
            try
            {
                foreach (var track in _cache.GetUnloadable(isInUse))
                    UnloadTrackAudioData(track);
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine("UnloadUnusedAudioData failed: " + e.Message);
            }
        }

        /// <summary>
        ///     Gets every track whose audio is loaded, whether or not it is in a slot.
        /// </summary>
        public List<Track> GetLoadedTracks()
        {
            return _cache.GetAll().Where(t => t.IsAudioLoaded()).ToList();
        }

        /// <summary>
        ///     Unloads every track's audio and empties the cache.
        /// </summary>
        public void UnloadAll()
        {
            foreach (var track in _cache.RemoveAll())
                UnloadTrackAudioData(track);
        }

        private static void GuessArtistAndTitleFromFilename(Track track)
        {
            var trackDetails = TrackHelper.GuessTrackDetailsFromFilename(track.Filename);
            track.Title = trackDetails.Title;
            track.Artist = trackDetails.Artist;
        }
    }
}
