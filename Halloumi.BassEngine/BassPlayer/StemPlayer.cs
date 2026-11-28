using System;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;
using Un4seen.Bass;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Dub mode (docs/stems.md, steps 2 and 3): switches the current track between its original and its
    ///     instrumental stem, and throws its vocals to the vocal send. The stems themselves are mixed into each
    ///     track's audio by its <see cref="StemSet" />.
    ///     <list type="bullet">
    ///         <item>Only the current track: from when it becomes current (its fade-in, pre-fade-in and fade-in
    ///             loops included) until its fade-out starts. The stems are mixed into the track's own audio, so the
    ///             fade-in's volume and loops apply to them.</item>
    ///         <item>When the current track changes (a transition starts), every other track goes back to Full and its
    ///             send closes: the outgoing track's fade-out always plays the original. The new current track is left
    ///             alone, so a button pressed as its fade-in starts isn't undone.</item>
    ///         <item>A vocal throw: while it's held the track plays Full and its vocals go to the vocal send; when it's
    ///             let go the send closes and the track goes to Instrumental, leaving the echoes. Both switch in 20 ms.</item>
    ///     </list>
    /// </summary>
    internal class StemPlayer
    {
        private readonly TrackDeck _deck;
        private readonly TrackLoader _loader;
        private readonly MixingDesk _desk;
        private volatile Track _throwTrack;

        public StemPlayer(TrackDeck deck, TrackLoader loader, MixingDesk desk, Playback playback)
        {
            _deck = deck;
            _loader = loader;
            _desk = desk;
            playback.TrackChanged += (sender, e) => ResetOtherTracks();
        }

        /// <summary>Raised when the current track's stem mode or throw changes, or a track change resets them.</summary>
        public event EventHandler StemsChanged;

        private Track CurrentTrack => _deck.Current;

        public bool HasStems => CurrentTrack?.Stems != null;

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string Status => CurrentTrack?.StemStatus ?? "";

        public StemMode Mode => CurrentTrack?.Stems?.Mode ?? StemMode.Full;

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

        /// <summary>True while a vocal throw is held on the current track.</summary>
        public bool IsThrowing
        {
            get
            {
                var track = _throwTrack;
                return track != null && ReferenceEquals(track, CurrentTrack);
            }
        }

        /// <summary>The vocal send's delay length in notes (0.25 = a quarter note; 0 = the delay is bypassed).</summary>
        public decimal VocalSendDelayNotes
        {
            get { return _desk.VocalSendMixer.SyncNotes; }
            set { _desk.VocalSendMixer.SyncNotes = value; }
        }

        /// <summary>
        ///     Switches the current track's stems. Going back to Full always works; anything else only while
        ///     <see cref="CanSwitch" />. Returns whether the mode was set.
        /// </summary>
        public bool SetMode(StemMode mode)
        {
            var stems = CurrentTrack?.Stems;
            if (stems == null) return false;
            if (mode != StemMode.Full && !CanSwitch) return false;
            if (stems.Mode == mode) return true;

            stems.Mode = mode;
            StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
            return true;
        }

        /// <summary>
        ///     Starts a vocal throw (the Vocal FX button is pressed): the current track plays Full and its vocals go to
        ///     the vocal send. Only while <see cref="CanSwitch" />. Returns whether it started.
        /// </summary>
        public bool StartVocalThrow()
        {
            var track = CurrentTrack;
            var stems = track?.Stems;
            if (stems == null || !CanSwitch) return false;

            // the track mixer doesn't resample a track at its own rate, so its blocks hold exactly that many frames
            if (stems.SampleRate != VocalSend.SampleRate) return false;

            // the send queues the vocals for the frames the track mixer takes from this track
            var send = _desk.VocalSend;
            var channelId = track.ChannelId;
            var frameBytes = 4L * Math.Max(1, Bass.BASS_ChannelGetInfo(channelId).chans);
            send.TrackPosition = () =>
            {
                var bytes = Bass.BASS_ChannelGetPosition(channelId, BASSMode.BASS_POS_BYTE);
                return bytes < 0 ? -1 : bytes / frameBytes;
            };

            _desk.VocalSendMixer.SetPluginBpm();

            stems.VocalSend = send;
            stems.SetMode(StemMode.Full, StemSet.ThrowRampSeconds);
            stems.SendOpen = true;
            _throwTrack = track;

            StemsChanged?.Invoke(track, EventArgs.Empty);
            return true;
        }

        /// <summary>
        ///     Ends a vocal throw (the Vocal FX button is let go): the send closes (its echoes ring out) and the track
        ///     goes to Instrumental. If the track has started fading out meanwhile, it stays Full.
        /// </summary>
        public void EndVocalThrow()
        {
            var track = _throwTrack;
            _throwTrack = null;
            var stems = track?.Stems;
            if (stems == null) return;

            stems.SendOpen = false;
            if (ReferenceEquals(track, CurrentTrack) && CanSwitch)
                stems.SetMode(StemMode.Instrumental, StemSet.ThrowRampSeconds);

            StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
        }

        /// <summary>
        ///     Opens a track's stems again (after they were imported), if its audio is loaded. It starts in Full.
        /// </summary>
        public void Reload(string filename)
        {
            var track = _loader.Find(filename);
            if (track == null || !track.IsAudioLoaded()) return;

            StemSet.Attach(track);
            if (TrackHelper.IsSameTrack(track, CurrentTrack))
                StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
        }

        /// <summary>
        ///     A transition has started (or a track was queued with nothing playing): every track but the new current
        ///     one goes back to Full with its send closed. The current track keeps what it has.
        /// </summary>
        private void ResetOtherTracks()
        {
            var current = CurrentTrack;

            var throwTrack = _throwTrack;
            if (throwTrack != null && !ReferenceEquals(throwTrack, current)) _throwTrack = null;

            foreach (var track in _loader.GetLoadedTracks().Where(t => t.Stems != null && !ReferenceEquals(t, current)))
            {
                track.Stems.SendOpen = false;
                track.Stems.Mode = StemMode.Full;
            }

            StemsChanged?.Invoke(current, EventArgs.Empty);
        }
    }
}
