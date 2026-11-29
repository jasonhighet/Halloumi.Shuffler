# Replay gain

Tracks are levelled to each other with ReplayGain 2.0 tags in the mp3s.

## When a track is measured

The first time **Shuffler Details** is opened for an mp3 that has no ReplayGain 2.0 tags, the track is measured in
the background and the tags are written to the file. The window shows `Replay gain: measuring...`, then the
result. Once a track has ReplayGain 2.0 tags it is never measured again.

**Library > Measure Replay Gain (Shuffler Tracks)...** does every shuffler track (mp3s only) in one go, for a
library tagged before this existed. It isn't modal, so DJing carries on; Stop (or closing it) finishes the track
in hand. Tracks that already have ReplayGain 2.0 tags are skipped, so running it again carries on where it
stopped, and a second run over a finished library only reads tags. Non-shuffler tracks are never measured; they
keep whatever tags they had.

"ReplayGain 2.0 tags" means `REPLAYGAIN_TRACK_GAIN` plus `REPLAYGAIN_REFERENCE_LOUDNESS = -18.00 LUFS`, so tags
from another ReplayGain 2.0 tool (rsgain, foobar2000 2.x) count as measured too. Older tags (ReplayGain 1,
mp3gain's APE tags) are measured again: on three library tracks they differed from ReplayGain 2.0 by 0.3–2.4 dB.

## Measuring

`LoudnessMeter` (`Halloumi.BassEngine/Helpers/`) decodes the file with BASS and measures its integrated loudness
to ITU-R BS.1770-4 / EBU R128 (K-weighting, 400 ms blocks every 100 ms, gates at −70 LUFS and −10 LU) and its
sample peak. Gain = −18 LUFS − loudness. On test tracks it agreed with ffmpeg's `ebur128` filter within 0.05 LU,
and took under a second a track.

`ReplayGain.WriteTags` writes three ID3v2 `TXXX` frames: `REPLAYGAIN_TRACK_GAIN` (`-6.98 dB`),
`REPLAYGAIN_TRACK_PEAK` (`0.787077`) and `REPLAYGAIN_REFERENCE_LOUDNESS` (`-18.00 LUFS`), replacing any ID3
`REPLAYGAIN_*` frames. It tags a copy and swaps it in (`File.Replace`), so a failure never leaves a broken mp3,
and retries for a minute if the file is in use. The audio is untouched (decoded audio hashes the same). Any
APE tag an older tool left in the file is left alone; BASS reads the ID3 frames first.

## Playing

The gain a track plays with (`ReplayGain.PlaybackGain`) is:

- tagged: track gain + **6 dB preamp** (`ReplayGain.PreampDb`), but never boosted past full scale by its peak
  (a cut is never limited);
- untagged: 0 dB, as before.

Most of the library measures about −6 dB, so with the preamp tracks are levelled to each other while the
library plays about as loud as it did before replay gain worked.

`AudioStreamHelper.SetReplayGain` applies `AudioStream.Gain` (dB) with a BASS_FX volume effect on the track's top
(tempo) stream. The stems DSP is on the file stream underneath, so the stems get the gain too. The vocal send
taps the vocals before that, so `StemSet.SendScale` carries the same gain. When a track is measured while it is
loaded (or playing), `TrackLoader.MeasureReplayGain` updates it straight away.

Track samples (`TrackSamplePlayer`) play at their track's gain; external loops at 0 dB.

## Units

`AudioStream.Gain` (the engine's tracks, samples and loops) is dB. The sample library's `Sample.Gain` is a
volume multiplier (peak normalisation, set when samples are saved in Edit Track Samples), but the saved values
can't be trusted: of the 2,380 suggested FadeIn/FadeOut samples, 1,132 hold a track's peak tag (0.47–1), saved
by the old tag bug, and 30 hold −1 (no peak tag). So Export Samples ignores it and normalises each sample's peak
to full scale from the audio (`AudioExportHelper.GetNormalizationGainDb`), which is what Edit Track Samples
meant the value to be. The saved values are left as they are.

## History

Before 2026-11-29 replay gain was never applied: `AudioStream.IsGainChannelInitialized()` was inverted (so the
volume effect was never made), `TagHelper` read the peak as the gain, and `UnloadAudio` left a stale effect
handle.
