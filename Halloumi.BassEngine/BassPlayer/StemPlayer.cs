using System;
using System.Linq;
using Halloumi.Shuffler.AudioEngine.Helpers;
using Halloumi.Shuffler.AudioEngine.Models;
using Halloumi.Shuffler.AudioEngine.Stems;

namespace Halloumi.Shuffler.AudioEngine.BassPlayer
{
    /// <summary>
    ///     Dub mode (docs/stems.md, step 2): switches the current track between its original and its
    ///     instrumental stem. The stems themselves are mixed into each track's audio by its <see cref="StemSet" />.
    ///     <list type="bullet">
    ///         <item>Only the current track, and only between the end of its fade-in and the start of its fade-out.</item>
    ///         <item>When a transition starts, every track other than the new current track goes back to Full,
    ///             so fades always play the original.</item>
    ///     </list>
    /// </summary>
    internal class StemPlayer
    {
        private readonly TrackDeck _deck;
        private readonly TrackLoader _loader;

        public StemPlayer(TrackDeck deck, TrackLoader loader, Playback playback)
        {
            _deck = deck;
            _loader = loader;
            playback.TrackChanged += (sender, e) => ResetAllTracks();
        }

        /// <summary>Raised when the current track's stem mode changes, or a track change resets it.</summary>
        public event EventHandler StemsChanged;

        private Track CurrentTrack => _deck.Current;

        public bool HasStems => CurrentTrack?.Stems != null;

        /// <summary>Which stems the current track has, or why it has none.</summary>
        public string Status => CurrentTrack?.StemStatus ?? "";

        public StemMode Mode => CurrentTrack?.Stems?.Mode ?? StemMode.Full;

        /// <summary>True while the current track has stems and is between its fade-in and fade-out.</summary>
        public bool CanSwitch
        {
            get
            {
                var track = CurrentTrack;
                if (track?.Stems == null || !track.IsAudioLoaded()) return false;
                var position = AudioStreamHelper.GetPosition(track);
                return position >= track.FadeInEnd && position < track.FadeOutStart;
            }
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

        private void ResetAllTracks()
        {
            foreach (var track in _loader.GetLoadedTracks().Where(t => t.Stems != null))
                track.Stems.Mode = StemMode.Full;

            StemsChanged?.Invoke(CurrentTrack, EventArgs.Empty);
        }
    }
}
