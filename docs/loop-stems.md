# Loop stems (design)

Extra layers for dub mode: a loop from the sample library (a percussion loop, a scratch, an instrument riff) assigned to a track, rendered into a full-length stem that plays in time with the track, and played live as a dub channel: dropped in and out, thrown or pushed to the dub delay, sent to the dub reverb.

The music isn't all on a grid. Hip hop, dub, reggae and funk drift, so a loop played at a constant tempo would drift with it. Each track gets a **tempo map** that follows its tempo, and each loop is rendered onto that map bar by bar, so it is in time everywhere, not just at the start.

Nothing here is built yet.

| Step | What it adds | Status |
|---|---|---|
| 1 | Tempo map: beat markers in Shuffler Details, the grid drawn over the waveform, drag lines onto the hits, snapping, a click track | Planned |
| 2 | Loop slots on a track, rendering loop stems, playing them as dub channels | Planned |
| 3 | Loop picker reading CastingCouch's sample database: search, tempo and key filters, preview over the track | Planned |
| 4 | Dragging a loop from CastingCouch onto a slot | Planned |

Step 1 is useful on its own (snapping, fade suggestions, beat-matching tracks whose tempo drifts), so it comes first.

## What it does

A track can have up to four **loop slots**:

| Slot | For | Delay send | Reverb send |
|---|---|---|---|
| **Perc 1**, **Perc 2** | percussion loops | **Push** (plays on, like Drums) | yes |
| **Extra 1**, **Extra 2** | scratches, instrument loops | **Throw** (drops out, the echoes ring on, like Other) | yes |

- Loops are chosen and rendered **while preparing**, at home, not live. They're auditioned live.
- A loop stem plays over the whole track, from its first bar to the end. Where it plays is decided live by dropping it in and out, not by editing it.
- Loop stems are **added to** the track, unlike the separated stems, which make up the track. So a loop channel **starts dropped out** on every track, and you bring it in.
- A track doesn't need separated stems to have loop stems. A funk track with no stems can still have a percussion layer.
- Assumed 4/4 throughout. On tracks with a live drummer the loop can be a little loose between markers, and that's acceptable.

## The tempo map (step 1)

### What it is

A list of **beat markers**, each "beat *n* of the track is at *t* seconds", in the track's **file time** (before Shuffler's own tempo change, so the map doesn't depend on what it's mixed with).

- Beat 0 is the **first beat of a bar** (the "one"). Bars are every 4 beats from there.
- Between two markers the tempo is constant: beat positions are spread evenly between them.
- Before the first marker and after the last, the tempo of the nearest section carries on.
- One marker plus a BPM is a constant-tempo track. House and drum and bass need no more, so there's one model for every kind of music.

The important property: **a marker only changes the two sections either side of it.** Bars already checked stay where they are, so the map can be put right from left to right, and you stop when it's right.

### Editing it, in Shuffler Details

1. The map starts from the detected `BeatGrid` (`Halloumi.BassEngine/Helpers/BeatAnalysis.cs`): one tempo and one anchor beat.
2. **Mark bar 1:** click the first beat of a bar. The detected anchor can be half a beat out (it can lock on to the off-beats), so this is always set by hand.
3. The grid is drawn over the waveform: a thin line per beat, a heavier one per bar.
4. Where a line has drifted off its kick or snare, **drag it onto the hit**. That adds a marker for that beat. Its beat number comes from the line that was dragged, so beats are never counted or typed.
5. Carry on until the lines sit on the hits all the way through. A steady track is done after step 2, and a drifting one might need 10–20 markers.

Help with seeing and hearing it:

- **Hits shown on the waveform:** small ticks where `BeatAnalysis`'s onset envelope peaks, so a 20 ms error is visible.
- **Snap:** a dropped line snaps to the strongest hit within about ±50 ms. Hold a key to place it freely.
- **Click track:** a click on every beat (accent on the one), played over the track from the playhead. Once loops are assigned, the loop itself can be played instead. The ear has the last word.
- **Snap every line** (maybe): moves every beat to its nearest hit in one go. It's a suggestion to check by ear, and risky on loose tracks.
- **Halve / double:** hip hop is often detected at double speed and reggae at half speed. One toggle on the grid fixes it.

All mouse, no keyboard needed apart from the snap modifier.

### Storing it

Extended attributes (`ExtendedAttributesHelper`) are string key/value pairs, saved in the shared `Halloumi.Shuffler.ExtendedAttributes.xml`. The map goes in one key, for example:

```
BeatMarkers = "0:1.234;32:17.880;96:51.002;..."    (beat:seconds, sorted by beat)
BeatMarkersBpm = "88.42"                              (tempo when there's only one marker)
```

Once a track has a tempo map, **its BPM is the map's average tempo**: beats from the first marker to the last, divided by the time between them (or the map's BPM when there's one marker). Saving the map updates the BPM, so mixing, the BPM column and playlist generation all use it.

## Loop slots (step 2)

### What a slot holds

Per track, per slot, saved with the track's extended attributes (`Loop.Perc1 = ...` and so on):

| Field | What it is |
|---|---|
| File | The loop's full path |
| Bars | The loop's length in bars (1, 2, 4, 8, ...) |
| Offset | Where the loop's first beat is in its file, in seconds (usually 0) |
| Start bar | Which bar of the track the loop's bar 1 lines up with (usually 0) |
| Gain | The loop's level against the track |
| Rendered | Changed time of the map and the loop when it was rendered, so a stale render is noticed |

The loop's own BPM isn't needed: bars and file length give it. CastingCouch's BPM (step 3) is used to suggest the bar count.

### Rendering

For each bar of the track, from the tempo map:

1. take the matching bar of the loop (bar *k* mod Bars, from Offset);
2. stretch it to the bar's length in the track (using BASS_FX tempo on a decode stream, which Shuffler already uses in `AudioStreamHelper`);
3. write it at the bar's start, with a short crossfade at the joins so there are no clicks.

The result is exactly the track's length in samples, at its sample rate, silent before the first bar. It's written to the stems folder, so it's copied to the live machine with the other stems, but `StemLibrary` doesn't count it as a stem:

```
<StemsFolder>\<Artist>\<Title> [Loop Perc 1].flac
<StemsFolder>\<Artist>\<Title> [Loop Extra 1].flac
```

Because it's lined up with the track sample for sample, everything that already works for stems works for it: seeking, skip sections, fade loops, raw loops, Shuffler's tempo change and extended mixes all stay in time with no extra code.

- Bars are **time-stretched** (tempo changes, pitch doesn't), so loops stay in key however far the tempo moves.
- Rendering needs no GPU, and should take seconds. It's done at home anyway.
- Loop files can be OneDrive placeholders. Opening one downloads it, so rendering just opens the file. A file that really can't be opened is reported by name and the slot left as it was.
- When the tempo map or a slot changes, the render is marked out of date in Shuffler Details, and re-rendered with one click.

### Playback: separate from stems

Loop channels are kept **separate from the stems**. They have their own type and their own DSP, and `StemType`, `StemLibrary`, `StemSet` and `DubChannel` don't change. A track's separated stems and its loop stems are opened, played and checked independently, so either can be missing without affecting the other.

- **`LoopSlot`**: `Perc1`, `Perc2`, `Extra1`, `Extra2`, with its own `SendKind` (Perc push, Extra throw) and reverb (all four), next to `DubChannel` but not part of it.
- **`LoopSet`**: a DSP on the track's file decode stream, alongside `StemSet`'s. It **adds** each loop stem × its gain to the block, whatever `StemSet` has made of it. Because both DSPs sit under the reverse and tempo streams, Shuffler's tempo change, fades and the rest apply to the loops too. Same rules as `StemSet`: no locks, controls in single fields, ramps for on/off and sends, re-seek when the position jumps. When every loop channel is dropped out and nothing is sent, it leaves the block alone and doesn't read the files.
- **Its own sends.** A `StemSend` has one ring, written by one DSP, so `LoopSet` can't share `StemSet`'s. It gets its own pair of `StemSend`s, feeding the **same** dub delay and dub reverb mixers. There are still only two plug-ins, and the loops' echoes mix with the stems' in the same delay.
- `LoopSet` opens when the track has at least one loop stem of exactly the track's length and sample rate, the same check as stems. A bad loop stem is left out and the panel says why. The others still play.

`StemPlayer` (or a `LoopPlayer` beside it) drives it: loop channels on and off, throws, pushes, reverb levels, all reset to dropped out on every new track.

### The Stems panel and MIDI

- The loop channels appear on the Stems panel after the track's channels, only when the track has loop stems, so the panel looks as it does now otherwise. A track with loop stems but no separated stems shows only the loop channels.
- MIDI (`BassPlayerMidiMapper`) needs on/off and send controls for the four slots.

## Choosing loops: CastingCouch (steps 3 and 4)

CastingCouch (`E:\Github\CastingCouch`) is a separate JUCE app for auditioning and stacking samples. Its index already holds what the picker needs.

`%LOCALAPPDATA%\CastingCouch\CastingCouchLibrary.db` (SQLite, WAL), table `samples`:

| Column | Use here |
|---|---|
| `file_path` | the loop's file |
| `bpm` | to suggest the bar count, and to filter by tempo |
| `duration_sec` | with BPM, the bar count |
| `root_pitch_class` (0–11), `mode` | key filter for Extra slots |
| `sample_type` (`loop` / `oneshot`) | only loops |
| `metadata_source` | how much to trust the BPM: `ASD` (Ableton) > `HEADER` > `REGEX` > `INFERRED` |
| `file_name`, `parent_folder`, `genre_folder` | text search (`sample_fts`, FTS5) |

On 2026-11-30 it held about 223,000 loops, 219,000 with a BPM.

**It has no bar count or first-beat position.** Bars come from `duration_sec × bpm / 240`, rounded, and usually come out whole (`Retro2_064Drum Loop Full.wav`: 115 BPM, 4.17 s, 2 bars). Some don't (`{614}__Drum Sample_.wav`: 120 BPM, 8.35 s, 4.2 bars, so a tail or a wrong BPM). So the picker suggests the bar count and you confirm it by ear. Offset defaults to 0.

### The picker (step 3)

In Shuffler Details, per slot:

- **Search** by text (FTS).
- **Tempo filter** near the track's tempo, counting half and double speed, so hip hop at 90 finds loops at 90 and 180.
- **Key filter** for Extra slots, against the track's `Key` (the library `Track` already has one), with the same "how far apart" choice as CastingCouch (exact, relative major/minor, a tolerance in semitones).
- **Perc slots don't filter by key.** Percussion and drum loops are atonal (CastingCouch has the same idea), so key doesn't come into it.
- **Preview:** the loop stretched onto the tempo map, played over the track from the playhead. A quick render of a few bars, not the whole track.
- **Assign** sets the slot (file, suggested bars, offset 0) and renders.

Shuffler only **reads** CastingCouch's database, read-only, and never writes to it. If it isn't there, the picker falls back to choosing a file, with bars entered by hand.

The database belongs to CastingCouch, so its schema can change under Shuffler. Read only the columns above, and treat a missing column as "not known".

### Dragging from CastingCouch (step 4)

CastingCouch's raw drag (the default) drags the original file. Dropping it on a slot in Shuffler Details looks the path up in the database for BPM and key, then works like Assign. No change to CastingCouch is needed. Its rendered drag (Ctrl-drag) gives a bounce at a constant tempo, which isn't what's wanted here. The raw file is what gets rendered onto the map.

## Not part of this

- Sharing CastingCouch's stretching code (Signalsmith Stretch, C++). It only renders at one tempo, and Shuffler renders bar by bar itself with BASS_FX. Revisit only if BASS_FX sounds too rough on drums.
- Loops that start and stop at set points (an arrangement). Where they play is decided live.
- Choosing loops at the decks.
- Time signatures other than 4/4.
- Recording the drop-ins and throws (same as [stems.md, Saving switch points](stems.md#saving-switch-points-later)).

## Decisions

Settled 2026-11-30:

| Question | Decision |
|---|---|
| Loop channels in `StemType`, or separate? | Separate: `LoopSlot` and `LoopSet`, with their own sends ([Playback](#playback-separate-from-stems)) |
| Track BPM with a tempo map | The map's average tempo |
| Time-stretch or resample between bars | Time-stretch |
| Key filter on Perc slots | No: percussion and drums are atonal |
| Loop files not downloaded from OneDrive | Not a problem: opening the file downloads it |
