using System;
using System.Collections.Generic;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Loops;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     The current track's loop channels in dub mode (docs/loop-stems.md, "Playing them live"): Perc 1, Perc 2,
    ///     Extra 1 and Extra 2, each brought in or out, with sends to the dub delay and dub reverb. The loops
    ///     themselves are added to each track's audio by its <see cref="LoopSet" />. Kept separate from the stems
    ///     (<see cref="StemPlayer" />), and works the same way:
    ///     <list type="bullet">
    ///         <item>Only the current track, until its fade-out starts. Taking a loop out always works.</item>
    ///         <item>Loops start out: added to a track, not part of it. When the current track changes, every other
    ///             track's loops are taken out and their sends cut.</item>
    ///         <item>A push (Perc slots): while held the loop goes to the delay; it plays on (or stays out) either way.</item>
    ///         <item>A throw (Extra slots): while held the loop plays and goes to the delay; let go, the send closes
    ///             and the loop drops out, leaving the echoes.</item>
    ///         <item>Reverb send levels belong to the desk, as the stems' do.</item>
    ///     </list>
    ///     It also auditions loops over the current track for the Find Loops window (a <see cref="LoopPreview" />
    ///     on it), taken out when the current track changes.
    /// </summary>
    internal class LoopPlayer
    {
        private readonly TrackDeck _deck;
        private readonly TrackLoader _loader;
        private readonly MixingDesk _desk;
        private readonly Func<Track> _rawLoopTrack;
        private readonly Playback _playback;
        private readonly object _lock = new object();

        // auditioning (Find Loops): on the current track only
        private readonly object _auditionLock = new object();
        private LoopPreview _audition;
        private Track _auditionTrack;

        private readonly Dictionary<LoopSlotType, float> _reverbLevels = new Dictionary<LoopSlotType, float>();
        private readonly Dictionary<LoopSlotType, Track> _held = new Dictionary<LoopSlotType, Track>();

        public LoopPlayer(TrackDeck deck, TrackLoader loader, MixingDesk desk, Playback playback, Func<Track> rawLoopTrack)
        {
            _deck = deck;
            _loader = loader;
            _desk = desk;
            _rawLoopTrack = rawLoopTrack;
            _playback = playback;
            playback.TrackChanged += (sender, e) =>
            {
                SetAudition(null, 0);
                ResetOtherTracks();
            };
        }

        private Track CurrentTrack => _deck.Current;

        public bool HasLoops => CurrentTrack?.Loops != null;

        public string Status => CurrentTrack?.LoopStatus ?? "";

        /// <summary>True while the current track has loops and hasn't reached its fade-out.</summary>
        public bool CanSwitch
        {
            get
            {
                var track = CurrentTrack;
                if (track?.Loops == null || !track.IsAudioLoaded()) return false;
                return AudioStreamHelper.GetPosition(track) < track.FadeOutStart;
            }
        }

        public static StemSendKind SendKind(LoopSlotType slot)
        {
            return slot == LoopSlotType.Perc1 || slot == LoopSlotType.Perc2 ? StemSendKind.Push : StemSendKind.Throw;
        }

        public List<LoopChannelState> GetChannels()
        {
            var track = CurrentTrack;
            var loops = track?.Loops;
            if (loops == null) return new List<LoopChannelState>();

            return loops.Slots.Select(x => new LoopChannelState
            {
                Slot = x,
                Name = LoopSlots.NameOf(x),
                LoopName = loops.LoopName(x),
                On = loops.IsOn(x),
                SendKind = SendKind(x),
                Sending = IsSending(x, track),
                ReverbLevel = GetReverbLevel(x)
            }).ToList();
        }

        private bool IsSending(LoopSlotType slot, Track track)
        {
            lock (_lock)
            {
                Track held;
                return _held.TryGetValue(slot, out held) && ReferenceEquals(held, track);
            }
        }

        /// <summary>Brings a loop in or takes it out. Taking out always works; bringing in only while <see cref="CanSwitch" />.</summary>
        public bool SetChannelOn(LoopSlotType slot, bool on)
        {
            var loops = CurrentTrack?.Loops;
            if (loops == null || !loops.Slots.Contains(slot)) return false;
            if (on && !CanSwitch) return false;
            loops.SetOn(slot, on);
            return true;
        }

        public bool StartSend(LoopSlotType slot)
        {
            var track = CurrentTrack;
            var loops = track?.Loops;
            if (loops == null || !loops.Slots.Contains(slot) || !CanSwitch) return false;
            if (!Route(track)) return false;

            _desk.DubDelayMixer.SetPluginBpm();

            if (SendKind(slot) == StemSendKind.Throw) loops.SetOn(slot, true, StemSet.ThrowRampSeconds);
            loops.SetDelayOpen(slot, true);
            lock (_lock) _held[slot] = track;
            return true;
        }

        public void EndSend(LoopSlotType slot)
        {
            Track track;
            lock (_lock)
            {
                if (!_held.TryGetValue(slot, out track)) return;
                _held.Remove(slot);
            }

            var loops = track?.Loops;
            if (loops == null) return;

            loops.SetDelayOpen(slot, false);
            if (SendKind(slot) == StemSendKind.Throw && ReferenceEquals(track, CurrentTrack))
                loops.SetOn(slot, false, StemSet.ThrowRampSeconds);
        }

        public float GetReverbLevel(LoopSlotType slot)
        {
            lock (_lock)
            {
                float level;
                return _reverbLevels.TryGetValue(slot, out level) ? level : 0f;
            }
        }

        public void SetReverbLevel(LoopSlotType slot, float level)
        {
            level = Math.Max(0f, Math.Min(1f, level));
            lock (_lock) _reverbLevels[slot] = level;

            var track = CurrentTrack;
            if (track?.Loops != null && Route(track)) track.Loops.SetReverbLevel(slot, level);
        }

        /// <summary>
        ///     Closes the loop renders of every loaded copy of a track (the decks' and Shuffler Details'), so they can
        ///     be written again. <see cref="Reload" /> opens them again.
        /// </summary>
        public void Release(string artist, string title)
        {
            foreach (var track in TracksFor(artist, title)) LoopSet.Detach(track);
        }

        /// <summary>Opens a track's loop renders again (after they were rendered or removed), on every loaded copy.</summary>
        public void Reload(string artist, string title)
        {
            foreach (var track in TracksFor(artist, title))
            {
                LoopSet.Attach(track);
                if (ReferenceEquals(track, CurrentTrack)) Route(track);
            }
        }

        private IEnumerable<Track> TracksFor(string artist, string title)
        {
            var tracks = _loader.GetLoadedTracks().ToList();
            var raw = _rawLoopTrack();
            if (raw != null && raw.IsAudioLoaded() && !tracks.Contains(raw)) tracks.Add(raw);
            return tracks.Where(t => string.Equals(t.Artist, artist, StringComparison.OrdinalIgnoreCase) &&
                                     string.Equals(t.Title, title, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // ---------- auditioning (Find Loops) ----------

        public LoopAuditionTrack GetAuditionTrack()
        {
            var track = CurrentTrack;
            if (track == null || !track.IsAudioLoaded()) return null;
            return new LoopAuditionTrack
            {
                Filename = track.Filename,
                IsPlaying = AudioStreamHelper.IsPlaying(track),
                IsLooping = _playback.LoopTrack,
                PositionSeconds = track.SamplesToSeconds(AudioStreamHelper.GetPosition(track)),
                FadeInStartSeconds = track.SamplesToSeconds(track.FadeInStart),
                FadeOutStartSeconds = track.SamplesToSeconds(track.FadeOutStart)
            };
        }

        public void SetAudition(RenderedLoop[] pieces, float level)
        {
            var track = CurrentTrack;
            lock (_auditionLock)
            {
                var none = pieces == null || pieces.Length == 0 || track == null || !track.IsAudioLoaded();
                if (_audition != null && (none || !ReferenceEquals(track, _auditionTrack) || _audition.Source != track.SourceChannelId))
                {
                    _audition.Dispose();
                    _audition = null;
                    _auditionTrack = null;
                }
                if (none) return;

                if (_audition == null)
                {
                    _audition = new LoopPreview(track.SourceChannelId);
                    _auditionTrack = track;
                }
                _audition.Level = level;
                _audition.Loops = pieces;
            }
        }

        public void SetAuditionLevel(float level)
        {
            lock (_auditionLock)
            {
                if (_audition != null) _audition.Level = level;
            }
        }

        /// <summary>Points the loop sends at a track (the current one) and gives it the desk's reverb levels.</summary>
        private bool Route(Track track)
        {
            var loops = track?.Loops;
            if (loops == null || loops.SampleRate != StemSend.SampleRate) return false;
            if (loops.DelaySend != null) return true;

            var channelId = track.ChannelId;
            var frameBytes = 4L * Math.Max(1, Bass.BASS_ChannelGetInfo(channelId).chans);
            Func<long> position = () =>
            {
                var bytes = Bass.BASS_ChannelGetPosition(channelId, BASSMode.BASS_POS_BYTE);
                return bytes < 0 ? -1 : bytes / frameBytes;
            };
            _desk.LoopDelaySend.TrackPosition = position;
            _desk.LoopReverbSend.TrackPosition = position;

            lock (_lock)
            {
                foreach (var level in _reverbLevels) loops.SetReverbLevel(level.Key, level.Value);
            }
            loops.DelaySend = _desk.LoopDelaySend;
            loops.ReverbSend = _desk.LoopReverbSend;
            return true;
        }

        /// <summary>The current track has changed: every other track's loops out and their sends cut.</summary>
        private void ResetOtherTracks()
        {
            var current = CurrentTrack;

            lock (_lock)
            {
                foreach (var held in _held.Where(x => !ReferenceEquals(x.Value, current)).ToList())
                    _held.Remove(held.Key);
            }

            foreach (var track in _loader.GetLoadedTracks().Where(t => t.Loops != null && !ReferenceEquals(t, current)))
            {
                track.Loops.DelaySend = null;
                track.Loops.ReverbSend = null;
                track.Loops.Reset();
            }

            Route(current);
        }
    }
}
