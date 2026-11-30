using System;
using System.Collections.Generic;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Dub mode (docs/stems.md): the current track's dub channels (vocals, drums, bass and other; or vocals and
    ///     music for a track that isn't split), each dropped out or in, with sends to the dub delay and the dub
    ///     reverb. The stems themselves are mixed into each track's audio by its <see cref="StemSet" />.
    ///     <list type="bullet">
    ///         <item>Only the current track: from when it becomes current (its fade-in, pre-fade-in and fade-in
    ///             loops included) until its fade-out starts. Bringing a channel back always works.</item>
    ///         <item>When the current track changes (a transition starts), every other track has all its channels
    ///             brought back and its sends cut: the outgoing track's fade-out always plays the original. The new
    ///             current track keeps its channels, so a button pressed as its fade-in starts isn't undone, and gets
    ///             the reverb send levels: they belong to the desk, not the track.</item>
    ///         <item>A throw (vocals, other): while held the channel plays and goes to the delay; let go, the send
    ///             closes and the channel drops out, leaving the echoes. Both switch in 20 ms.</item>
    ///         <item>A push (drums): while held the channel goes to the delay; it plays on either way.</item>
    ///     </list>
    /// </summary>
    internal class StemPlayer
    {
        private readonly TrackDeck _deck;
        private readonly TrackLoader _loader;
        private readonly MixingDesk _desk;
        private readonly object _lock = new object();

        /// <summary>The desk's reverb send levels, by channel, 0 to 1.</summary>
        private readonly Dictionary<StemType, float> _reverbLevels = new Dictionary<StemType, float>();

        /// <summary>The sends held down, and the track each was pressed on.</summary>
        private readonly Dictionary<StemType, Track> _held = new Dictionary<StemType, Track>();

        public StemPlayer(TrackDeck deck, TrackLoader loader, MixingDesk desk, Playback playback)
        {
            _deck = deck;
            _loader = loader;
            _desk = desk;
            playback.TrackChanged += (sender, e) => ResetOtherTracks();
        }

        /// <summary>Raised when the current track's channels or sends change, or a track change resets them.</summary>
        public event EventHandler StemsChanged;

        private Track CurrentTrack => _deck.Current;

        public bool HasStems => CurrentTrack?.Stems != null;

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string Status => CurrentTrack?.StemStatus ?? "";

        /// <summary>
        ///     True while the current track has stems and hasn't reached its fade-out (its fade-in included). Once the
        ///     fade-out starts it stops being the current track, so this is only false before then if the track plays
        ///     past its fade-out start with nothing to mix into.
        /// </summary>
        public bool CanSwitch
        {
            get
            {
                var track = CurrentTrack;
                if (track?.Stems == null || !track.IsAudioLoaded()) return false;
                return AudioStreamHelper.GetPosition(track) < track.FadeOutStart;
            }
        }

        /// <summary>The dub delay's length in notes (0.25 = a quarter note; 0 = the delay is bypassed).</summary>
        public decimal DelayNotes
        {
            get { return _desk.DubDelayMixer.SyncNotes; }
            set { _desk.DubDelayMixer.SyncNotes = value; }
        }

        /// <summary>
        ///     The dub delay's feedback, 0 to 1 across the plug-in's feedback knob; null when its plug-in has no
        ///     feedback Shuffler knows. Before it is set, the plug-in's own setting.
        /// </summary>
        public float? DelayFeedback
        {
            get { return _desk.DubDelayMixer.Feedback; }
            set { _desk.DubDelayMixer.Feedback = value; }
        }

        /// <summary>Whether the dub delay's plug-in has a feedback Shuffler knows (docs/audio-engine.md, "Delay plug-ins").</summary>
        public bool HasDelayFeedback => _desk.DubDelayMixer.HasFeedback;

        /// <summary>The current track's dub channels and what each is doing. Empty without stems.</summary>
        public List<StemChannelState> GetChannels()
        {
            var track = CurrentTrack;
            var stems = track?.Stems;
            if (stems == null) return new List<StemChannelState>();

            return stems.Channels.Select(x => new StemChannelState
            {
                Type = x,
                Name = DubChannel.Name(x),
                On = stems.IsOn(x),
                SendKind = DubChannel.SendKind(x),
                Sending = IsSending(x, track),
                HasReverb = DubChannel.HasReverb(x),
                ReverbLevel = GetReverbLevel(x)
            }).ToList();
        }

        private bool IsSending(StemType channel, Track track)
        {
            lock (_lock)
            {
                Track held;
                return _held.TryGetValue(channel, out held) && ReferenceEquals(held, track);
            }
        }

        /// <summary>
        ///     Drops one of the current track's channels out, or brings it back. Bringing it back always works;
        ///     dropping it out only while <see cref="CanSwitch" />. Returns whether it was set.
        /// </summary>
        public bool SetChannelOn(StemType channel, bool on)
        {
            var stems = CurrentTrack?.Stems;
            if (stems == null || !stems.Channels.Contains(channel)) return false;
            if (!on && !CanSwitch) return false;
            if (stems.IsOn(channel) == on) return true;

            stems.SetOn(channel, on);
            StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
            return true;
        }

        /// <summary>
        ///     A send button is pressed: the channel goes to the dub delay (a throw also brings it back if it was
        ///     dropped out). Only while <see cref="CanSwitch" />, and only for tracks at the mixer's rate. Returns
        ///     whether it started.
        /// </summary>
        public bool StartSend(StemType channel)
        {
            var track = CurrentTrack;
            var stems = track?.Stems;
            var kind = DubChannel.SendKind(channel);
            if (stems == null || kind == StemSendKind.None || !stems.Channels.Contains(channel) || !CanSwitch) return false;
            if (!Route(track)) return false;

            _desk.DubDelayMixer.SetPluginBpm();

            if (kind == StemSendKind.Throw) stems.SetOn(channel, true, StemSet.ThrowRampSeconds);
            stems.SetDelayOpen(channel, true);
            lock (_lock) _held[channel] = track;

            StemsChanged?.Invoke(track, EventArgs.Empty);
            return true;
        }

        /// <summary>
        ///     A send button is let go: the send closes (the echoes ring out). After a throw the channel drops out,
        ///     unless the track has started fading out meanwhile.
        /// </summary>
        public void EndSend(StemType channel)
        {
            Track track;
            lock (_lock)
            {
                if (!_held.TryGetValue(channel, out track)) return;
                _held.Remove(channel);
            }

            var stems = track?.Stems;
            if (stems == null) return;

            stems.SetDelayOpen(channel, false);
            if (DubChannel.SendKind(channel) == StemSendKind.Throw && ReferenceEquals(track, CurrentTrack) && CanSwitch)
                stems.SetOn(channel, false, StemSet.ThrowRampSeconds);

            StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
        }

        public float GetReverbLevel(StemType channel)
        {
            lock (_lock)
            {
                float level;
                return _reverbLevels.TryGetValue(channel, out level) ? level : 0f;
            }
        }

        /// <summary>
        ///     Sets a channel's reverb send level (0 to 1). It belongs to the desk: it applies to the current track
        ///     now and to each track that becomes current.
        /// </summary>
        public void SetReverbLevel(StemType channel, float level)
        {
            if (!DubChannel.HasReverb(channel)) return;
            level = Math.Max(0f, Math.Min(1f, level));
            lock (_lock) _reverbLevels[channel] = level;

            var track = CurrentTrack;
            if (track?.Stems != null && Route(track)) track.Stems.SetReverbLevel(channel, level);
        }

        /// <summary>
        ///     Opens a track's stems again (after they were created), if its audio is loaded. Every channel starts on.
        /// </summary>
        public void Reload(string filename)
        {
            var track = _loader.Find(filename);
            if (track == null || !track.IsAudioLoaded()) return;

            StemSet.Attach(track);
            if (TrackHelper.IsSameTrack(track, CurrentTrack))
            {
                Route(CurrentTrack);
                StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
            }
        }

        /// <summary>
        ///     Points the dub sends at a track (the current one) and gives it the desk's reverb levels. False if the
        ///     track can't send: the sends need tracks at the track mixer's rate.
        /// </summary>
        private bool Route(Track track)
        {
            var stems = track?.Stems;
            if (stems == null || stems.SampleRate != StemSend.SampleRate) return false;
            if (stems.DelaySend != null) return true;

            // the sends queue what's sent for the frames the track mixer takes from this track
            var channelId = track.ChannelId;
            var frameBytes = 4L * Math.Max(1, Bass.BASS_ChannelGetInfo(channelId).chans);
            Func<long> position = () =>
            {
                var bytes = Bass.BASS_ChannelGetPosition(channelId, BASSMode.BASS_POS_BYTE);
                return bytes < 0 ? -1 : bytes / frameBytes;
            };
            _desk.DelaySend.TrackPosition = position;
            _desk.ReverbSend.TrackPosition = position;

            lock (_lock)
            {
                foreach (var level in _reverbLevels) stems.SetReverbLevel(level.Key, level.Value);
            }
            stems.DelaySend = _desk.DelaySend;
            stems.ReverbSend = _desk.ReverbSend;
            return true;
        }

        /// <summary>
        ///     A transition has started (or a track was queued with nothing playing): every track but the new current
        ///     one gets all its channels back and its sends cut. The current track keeps its channels and gets the
        ///     sends.
        /// </summary>
        private void ResetOtherTracks()
        {
            var current = CurrentTrack;

            lock (_lock)
            {
                foreach (var held in _held.Where(x => !ReferenceEquals(x.Value, current)).ToList())
                    _held.Remove(held.Key);
            }

            foreach (var track in _loader.GetLoadedTracks().Where(t => t.Stems != null && !ReferenceEquals(t, current)))
            {
                // one track at a time writes to the sends
                track.Stems.DelaySend = null;
                track.Stems.ReverbSend = null;
                track.Stems.Reset();
            }

            Route(current);
            StemsChanged?.Invoke(current, EventArgs.Empty);
        }
    }
}
