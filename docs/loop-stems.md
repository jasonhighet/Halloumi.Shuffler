# Loop stems

Extra layers for dub mode: a loop from the sample library (a percussion loop, a scratch, an instrument riff) assigned to a track, rendered into a full-length stem that plays in time with the track, and played live as a dub channel: dropped in and out, thrown or pushed to the dub delay, sent to the dub reverb.

The music isn't all on a grid. Hip hop, dub, reggae and funk drift, so a loop played at a constant tempo would drift with it. Each track gets a **tempo map** that follows its tempo, and each loop is rendered onto that map bar by bar, so it is in time everywhere, not just at the start.

Step 1 (the tempo map) is built. Steps 2–4 are designed, not built.

| Step | What it adds | Status |
|---|---|---|
| 1 | Tempo map: bar markers set from the right-click menu in Shuffler Details, the grid drawn over the waveform, bar counts per section, a click track | Built (first map: Blackbird, 2026-12-01) |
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

A list of **bar markers**, each "a bar starts at *t* seconds", in the track's **file time** (before Shuffler's own tempo change, so the map doesn't depend on what it's mixed with). Saved as beat markers ("beat *n* is at *t* seconds"), where each marker's beat is a multiple of 4.

- The first marker is beat 0, the **first beat of bar 1** (the "one"). Bars are every 4 beats from there.
- Between two markers the tempo is constant: the beats are spread evenly between them.
- Before the first marker and after the last, the tempo of the nearest section carries on.
- One marker plus a BPM is a constant-tempo track. House and drum and bass need no more, so there's one model for every kind of music.

The important property: **nothing that wasn't marked by hand is fixed in place, and the markers never move unless they're dragged.** The map is worked out from the markers: you put in points you know are the one, and the map follows.

### Editing it, in Shuffler Details

On the waveform's button row, **Beat Map: Off/On** switches beat map mode. While it's on, the map is drawn instead of the fade sections' grids, and the fade sections can't be dragged (switch it off to edit them).

The first version (2026-11-30) let you drag the grid's beat lines. That was hard to use on a drifting track like Blackbird: dragging one beat stretched every beat between its neighbours. So the grid can't be dragged now. You only place bar markers.

1. **The starting map** comes from the **fade sections**, which are set on the beat but not always on the one. There's a bar marker at the start of the fade-in. Each other fade edge gets one only if it comes out a whole number of bars from there: the fades' lengths give their beat counts, and the beats between the fade-in and the fade-out are counted at the average of the two fades' tempos, then checked against the beat detected in between (up to two beats either way). On Blackbird the fade-out comes out at 142 beats, not a whole number of bars, so it gets no marker. Without a fade-in, the map starts from the detected beat at the middle of the track. The suggestion isn't kept unless it's edited: the view details say "(suggested from the fades: right-click where a bar starts, Set Bar Marker)".
2. **Add bar markers:** right-click where a bar starts, **Set Bar Marker**. Like Set Fade-In Start, it goes at the red cursor (which the right-click puts there). It's a menu choice, not a double-click, because a double-click near a marker could move it. A marker is a yellow line with a triangle.
3. **The bars are counted** from the markers either side, at the tempo of the section the new marker lands in (outside the markers, the nearest section's). A count is only wrong if the tempo drifts by half a bar over the section, so markers can be far apart: 16 bars apart allows about 3% drift. Markers after it are renumbered if the count changes; none of them moves.
4. **Check the counts:** each section between markers shows "16 bars · 72.40 BPM". If a count is wrong, right-click in the section, **One More Bar Here** / **One Fewer Bar Here**. The markers after it are renumbered; nothing moves.
5. **Drag a marker** to move it. Its bar counts stay the same. A drag past a neighbouring marker is ignored.
6. **The grid:** a faint line per beat, a heavier one per bar, a pink one on bar 1 (the first marker), with bar numbers along the top. Zoomed out, only bars or every 4 bars are drawn.

Help with seeing and hearing it:

- **Snap:** adding and dragging markers follow the waveform's **Snap** setting (snap to the detected beat, as for the fade edges; Ctrl reverses it). The detected beat is often not quite right on these tracks, so leave Snap off to place markers exactly.
- **Hits:** cyan ticks along the bottom where the drum hits are (taller for stronger hits), when 60 seconds or less is in view (`BeatAnalysis.GetHits`).
- **Click: Off/On** (shown in beat map mode): a click on every beat while playing, higher and louder on the first beat of each bar (`BeatClicker`, a DSP on the audition loop's file stream, so it follows every jump). The ear has the last word.
- **Remove Bar Marker** (right-click on a marker): the sections either side merge. The last marker can't be removed. Removing the first makes the next one bar 1.
- **Clear Beat Map** (right-click): back to the suggestion from the fades.
- The view details show where the red cursor is: "Beat map: bar 12 beat 3 · 87.40 BPM here · 6 bar markers".

Not built: tapping along while the track plays to drop markers. Maybe later.

The map is saved with **OK** on Shuffler Details, like everything else there. **Cancel** keeps the saved one.

Code: `Halloumi.BassEngine/Mixing/TempoMap.cs` (the map, no BASS: `AddBarMarker`, `MoveMarker`, `ChangeSectionBars`, `RemoveMarker`), `Halloumi.Shuffler/Controls/TrackWave.BeatMap.cs` (the editing), `BeatAnalysis.GetHits`, `Halloumi.BassEngine/BassPlayer/BeatClicker.cs` (through `BassPlayer.SetRawLoopClicks`, `RawLooper.SetClicks`). The engine `Track` holds it as `TempoMap`.

Tested headless 2026-12-01: bar markers added between, before and after markers are counted at the local tempo, and the markers after them are renumbered without moving; a marker within half a bar of another is refused; One Fewer Bar and removing the first marker renumber correctly. The click track (tested 2026-11-30) puts its clicks exactly on the map's beats. The editing on the waveform hasn't been tried in the app yet.

### Storing it

Extended attributes (`ExtendedAttributesHelper`) are string key/value pairs, separated by `;` and `=`, saved in the shared `Halloumi.Shuffler.ExtendedAttributes.xml`. So the map uses `,` and `:`:

```
BeatMarkers=-16:10.0000,0:22.1000,16:34.0000,48:58.3000;    (beat:seconds, sorted by beat)
BeatMarkersBpm=79.5030;                                       (tempo when there's only one marker)
```

### The track's BPM

A track with a tempo map has the **map's average tempo as its BPM** in the library: the BPM column, and playlist generation (`ShufflerHelper`, when the library loads the track's attributes). It's normalised into Shuffler's 68–136 range like every other BPM.

**Beat-matching doesn't change.** It keeps using each fade's own BPM (`StartBpm` / `EndBpm`, from the fade lengths), because those are the tempos at the two ends of a mix, and on a drifting track they differ from the average.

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
| Track BPM with a tempo map | The map's average, for the library and playlist generation; beat-matching keeps the fade BPMs |
| Time-stretch or resample between bars | Time-stretch |
| Key filter on Perc slots | No: percussion and drums are atonal |
| Loop files not downloaded from OneDrive | Not a problem: opening the file downloads it |
