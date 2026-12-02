# Loop stems

Extra layers for dub mode: a loop from the sample library (a percussion loop, a scratch, an instrument riff) assigned to a track, rendered into a full-length stem that plays in time with the track, and played live as a dub channel: dropped in and out, thrown or pushed to the dub delay, sent to the dub reverb.

The music isn't all on a grid. Hip hop, dub, reggae and funk drift, so a loop played at a constant tempo would drift with it. Each track gets a **tempo map** that follows its tempo, and each loop is rendered onto that map bar by bar, so it is in time everywhere, not just at the start.

All five steps are built: the tempo map, rendering, the loop browser with auditioning, loop slots, and playing them live from the dub area.

| Step | What it adds | Status |
|---|---|---|
| 1 | Tempo map: bar markers set from the right-click menu in Shuffler Details, the grid drawn over the waveform, bar counts per section, a click track | Built (first map: Blackbird, 2026-12-01) |
| 2 | Rendering: a loop stretched (and transposed) onto the tempo map, bar by bar | Built 2026-12-01 (tested headless) |
| 3 | The loop browser: its own window, searching CastingCouch's sample library by key (or atonal), genre and tempo, auditioning over the track | Built 2026-12-01 (search tested headless; not yet tried in the app) |
| 4 | Loop slots on a track: assigned from the browser, rendered full length, saved with the track | Built 2026-12-01 (not yet tried in the app) |
| 5 | Playing them live: dub channels on the dub area, throws, pushes, reverb, MIDI | Built 2026-12-01 (not yet tried in the app) |

Step 1 is useful on its own (snapping, fade suggestions, beat-matching tracks whose tempo drifts), so it came first. Rendering comes next because the browser's audition and the slots both use it.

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
3. **The bars are counted** from the markers either side, at **the fades' tempo** (the average of the fade-in's and fade-out's BPMs, which are reliable), or without fades at the tempo of the section the new marker lands in. Until 2026-12-01 it was always the local section's tempo, and on Blackbird that went wrong: the fade-in starts on beat 3, so the section from its end to the next marker was 2.48 bars, rounded to 2 (58.8 BPM), and every marker after it was counted from that, so markers 4 bars apart came out as 3 bars at 54.8 BPM, and loops played a quarter too slow from there on. A count is only wrong if the tempo drifts by half a bar over the section, so markers can be far apart: 16 bars apart allows about 3% drift. Markers after it are renumbered if the count changes; none of them moves.
4. **Check the counts:** each section between markers shows "16 bars · 72.40 BPM". A section that isn't within 0.2 of a whole number of bars at the fades' tempo is flagged in orange, "⚠ 2.48 bars at 72.9 BPM": one of its markers isn't on the first beat of a bar, so move or remove it. If a count is wrong, right-click in the section, **One More Bar Here** / **One Fewer Bar Here**. **Recount Bars** (right-click) counts every section again at the fades' tempo, for a map made with the old counting.

   **Short bars** (rare): occasionally a section really isn't a whole number of bars. Blackbird has a quick fade-in loop, then 2½ bars to the next one. Right-click in the section, **Fit to Beats Here**: it's counted in beats at the fades' tempo instead (10 beats: 2 bars and a bar of 2), and the menu says what it will be first. **One More Beat Here** / **One Fewer Beat Here** set it by hand. Every marker starts a bar, so the bars carry on from the next marker as normal (`TempoMap.BarAtBeat` / `BeatOfBar` / `IsBarLine`). In a short bar a loop plays the start of its bar at the normal speed (not the whole bar squeezed in), then starts again from its bar 1 on the marker; the click track's high click follows the bar lines. Recount Bars leaves short bars alone. Nothing makes a short bar unless asked: an odd section stays flagged until you choose. The markers after a change are renumbered; nothing moves. After changing the map, loop slots say **out of date**: Re-render them in Find Loops (Re-render Out of Date does them all).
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

**The delays follow it.** The BPM-synced delays (the dub delay for stem and loop throws and pushes, the track FX send, the sampler) take the tempo when a send starts from `Playback.GetCurrentBpm`. For a track with a saved beat map that's the map's tempo at the play position (normalised to 68–136 like every BPM), so echoes stay on the beat through a drift. Without a map it's as before: the fade-in's BPM during the fade-in, then a straight line to the fade-out's BPM across the track. (2026-12-01.)

**Beat-matching doesn't change.** It keeps using each fade's own BPM (`StartBpm` / `EndBpm`, from the fade lengths), because those are the tempos at the two ends of a mix, and on a drifting track they differ from the average.

## Rendering (step 2)

`LoopRenderer` (`Halloumi.BassEngine/Loops/`) puts a loop onto a track's tempo map. It's used two ways: a few bars from the cursor for the browser's audition, and the whole track for a slot.

**What it's given:** the loop file, its length in bars, the offset of its first beat (usually 0), the track bar the loop's bar 1 lines up with, a transpose in semitones, the tempo map, and the track's sample rate, channels and length.

**For each bar of the track**, from the map:

1. take the matching bar of the loop, counting from the bar marker that starts the section: **a loop starts again from its bar 1 on every bar marker** (`TempoMap.SectionStartBar`), so its phrase lines up with the track's after a 7-bar phrase or a short bar. A 4-bar loop over a 7-bar section plays its bars 1, 2, 3, 4, 1, 2, 3, then starts again on the next marker. (Until 2026-12-01 it counted on through the markers; renders from before then say out of date, because the map fingerprint now includes the renderer's version.)
2. time-stretch it to the bar's length in the track, and transpose it, in one pass of BASS_FX's tempo processing (tempo and pitch change separately: the stretch doesn't change the pitch);
3. write it at the bar's start. Each bar is stretched with a little of the loop before and after it, so the stretcher has run in, and the join to the bar before is a 5 ms crossfade that ends exactly on the bar line. A hit on the one isn't touched.

- **Timing.** BASS_FX stretches in short overlapping pieces, and slowing down brings hits early: by up to 50 ms with its default piece length, which would flam on drums. Two fixes:
  - **Perc slots** stretch in 12 ms pieces (sequence 12 ms, seek window 6 ms, overlap 3 ms). Hits land within about 2 ms, from 80 to 140 BPM for a 120 BPM loop. **Extra slots** keep the stretcher's defaults, which sound smoother on tonal loops but let hits within a bar move by up to ±8 ms (±14 ms slowing by a third).
  - **Each bar is lined up by its hits:** the onsets of the loop's bar, placed where they belong, are matched against the stretched audio within ±40 ms, and the bar is shifted to fit. Bar lines then land within about 1 ms for both. A bar with no clear hits (a pad) isn't shifted.
- **Bar length in the loop:** its file's length (after the offset) divided by its bars, because loops are nearly always trimmed to whole bars and tagged BPMs are often rounded or guessed (2026-12-01: of 7,715 Reggae loops at 50–95 BPM, 865 were more than 5% off their file length; `01 drums 01.wav` is tagged 75.59 but is exactly 2 bars at 75). When the file's length is more than 4% off the tagged BPM (a file with a tail), the tagged BPM gives the bar and the loop wraps there, cutting the tail off, as CastingCouch does.
- **Sample rate:** the loop is resampled to the track's rate in the same pass (it's stretched as if it were at the track's rate, and the pitch is moved back by the difference).
- **Channels:** the output has the track's channels. A mono loop goes to both.
- **Level** isn't rendered in: it's the slot's level, set at playback.

**The full render** is exactly the track's length in samples, at its rate, silent before the loop's first bar. It's a FLAC file in the stems folder, so it's copied to the live machine with the stems, but `StemLibrary` doesn't count it as a stem:

```text
<StemsFolder>\<Artist>\<Title> [Loop Perc 1].flac
<StemsFolder>\<Artist>\<Title> [Loop Extra 1].flac
```

Because it's lined up with the track sample for sample, everything that already works for stems works for it: seeking, skip sections, fade loops, raw loops, Shuffler's tempo change and extended mixes all stay in time with no extra code.

- Rendering needs no GPU, and should take seconds.
- Tested headless 2026-12-01 with a synthetic 1-bar click loop at 120 BPM onto a drifting map (100, 97 and 102 BPM sections): bar lines within 1 ms; rendering a range in pieces gives exactly the same samples as in one go; +2 semitones turns 440 Hz into 494 Hz, with the loop at 44.1 kHz and the output at 48 kHz; the FLAC file is exactly the track's length. Not yet listened to on real loops.
- Loop files can be OneDrive placeholders. Opening one downloads it. A file that really can't be opened is reported by name.

## The loop browser (step 3)

Its **own window** (`Forms/FrmFindLoops.cs`), opened with the **Find Loops...** button on the dub area (the Stems panel in the Mixer view), for the **current track**. Not modal: the mixer stays usable. Loops are auditioned over the track as it plays in the mixer, so they're heard against whichever stems are in: just the drums and bass, or the instrumental. Finding loops is part of dubbing a track, not of adding one, so it moved here from Shuffler Details on 2026-12-02. It's for home, not live DJing: the audition goes to the speakers (there's no headphone cue yet).

- **It stays with the track it was opened for.** When the mixer moves on to another track, auditioning stops and the window says so; the slots still work. Click Find Loops... again for the new track (the old window closes).
- **The beat map:** the track's saved one if it has one (bar markers are set in Shuffler Details, Beat Map), otherwise a **steady tempo assumed from its fades** (below). The top line says which. The map is read again whenever the window is activated, so a map saved meanwhile is picked up.

### Tracks without a beat map

Most tracks don't need one: drum and bass, house and anything else made to a click has a steady beat. Only drifting tracks (live drums: reggae, dub, funk) need bar markers. Without saved markers, loops go onto a steady map worked out from the fades (`LoopSlots.AssumeSteadyTempo`), for Find Loops, rendering slots, and checking renders are up to date:

- **Bar 1 is the start of the fade-in.** If a track's fade-in doesn't start on the one, set markers for it.
- **The tempo is the fade-in's** (its length is 4 bars), and **pinned at the fade-out**: the beats from the fade-in's start to the fade-out's start are counted at the fades' average tempo. A whole number of bars puts a second marker at the fade-out's start; otherwise the tempo is adjusted so the fade-out still lands on a beat. Either way a small tempo error can't build up over the track.
- **Shuffler's normalised tempo** (68–136: drum and bass at 174 is 87), not the track's tag tempo, because the loop library is normalised the same way. A track with no fade-in gets its tag BPM, normalised.
- It's worked out from the track as loaded in the mixer, and isn't saved. Changing the fades changes it, so the slots then say out of date, as after editing a saved map.
- Setting bar markers later replaces it (and the slots say out of date).
- The delays don't use it: for a track without a saved map they follow the fades as before.
- **Loop Track** (in the window, the same as the Loop button in the play area): the track goes round from its fade-out back to its fade-in instead of mixing, so it can be worked on for as long as it takes. The window lights it while it's on.

### The sample library: CastingCouch's

Shuffler reads CastingCouch's index **read-only** (System.Data.SQLite, which Shuffler already uses for its own library). CastingCouch does the scanning; Shuffler never writes to the database, and never indexes anything itself. If the database isn't there, the window says so.

`%LOCALAPPDATA%\CastingCouch\CastingCouchLibrary.db` (SQLite, WAL), table `samples`:

| Column | Use here |
|---|---|
| `file_path`, `file_name` | the loop's file, and its name in the list |
| `genre_folder` | the genre filter |
| `root_pitch_class` (0–11, empty when atonal), `mode` (`major` / `minor` / empty) | the key filter and transpose |
| `bpm` | the tempo filter, the bar count, the bar length when rendering |
| `duration_sec` | with BPM, the bar count |
| `sample_type` (`loop` / `oneshot`) | loops only |
| `metadata_source` | how far to trust the BPM: `ASD` (Ableton) > `HEADER` > `REGEX` > `INFERRED` |
| `sample_fts` (FTS5 over file name, folder, genre) | the text search |

The database belongs to CastingCouch, so its schema can change under Shuffler. Read only these columns, and treat a missing one as "not known".

On 2026-12-01 it held about 223,000 samples. Loops by genre folder: Funk 42k, Synthwave 35k, Drum & Bass 31k, Indian 23k, Reggae 18k, House 15k, Metal 15k, Latin 14k, Hiphop 11k, and smaller ones. About 76,000 loops have no key (atonal).

### Filters

**Key.** The same as CastingCouch's browser (`SampleMetadata.h`, `SampleDatabase.cpp`), so results match between the two:

| Scope (for a D minor track) | Includes |
|---|---|
| **D min** | loops marked with the track's mode only |
| **D min + D** | that, plus loops with a root note but no mode |
| **D min + D + D maj** | any mode with a matching root (D major is the *parallel* major, not the relative one) |
| **Atonal only (drums/breaks)** | loops with no key |

- **Tolerance:** how far a loop's root can be from the track's, in semitones: 0 (exact), ±1, **±2 (the default)**, ±4, ±5, ±6 (all). It's a distance in semitones, not a key relationship: with ±2, D minor finds C, C#, D, D# and E minor. F minor is 3 away, so it needs ±4.
- **Auto-transpose:** a matching loop is moved to the track's root by the shortest way round (−6 to +5 semitones): a C minor loop goes up 2. The list shows it ("C min → +2"). Transposing moves the root only: a major loop stays major.
- **Looking for: Perc loops / Extra loops** (two big buttons at the top). Perc searches Atonal only. Extra searches "D min + D": the track's mode plus loops with no mode marked, because most keyed loops in the library have no mode (2026-12-01: 245,000 samples with no mode, 56,000 minor, 4,000 major), so "D min" alone would hide most of them. The scope can still be changed.
- The track's key comes from its `Key`, turned into a root and a mode. A track with no key has no key filter and no transpose.

**Genre.** The sample library's genres are its folder names, a separate list from the music library's genres, and they often won't match. The window opens on the **track's genre only if it matches one of the sample genres** (ignoring case and spaces, so "Hip Hop" matches "Hiphop"), otherwise on **the last genre used**. Sample genres are never written to the music library. "All" is a choice.

**Tempo.** The same as CastingCouch: within **±30%** of the track's tempo by default, choosable 10, 20, 30, 40 or 50%. The track's tempo is the tempo map's at the cursor (or the track's BPM without a map). **Include half / double time** (off by default) also finds loops at half or double the tempo: a 180 BPM loop fits a 90 BPM track with each loop bar over half a track bar, no stretching.

**Text:** a search box over the file name, folder and genre (FTS).

**Sort:** as CastingCouch: loops with a key first, then the smallest transpose, then the nearest BPM, then by name.

### The list and auditioning

Each row: name, genre, key and transpose, BPM, bars. **Bars** comes from `duration × BPM / 240`, rounded, and usually comes out whole (`Retro2_064Drum Loop Full.wav`: 115 BPM, 4.17 s, 2 bars). Some don't (`{614}__Drum Sample_.wav`: 120 BPM, 8.35 s, 4.2 bars), so the bar count can be changed.

**Audition** (big buttons under the list):

- **Loop In (next bar):** brings the selected loop in over the playing track on the **next bar** of the tempo map (it doesn't start or stop the track: that's the play area's job). It's rendered 16 bars at a time ahead of the play position (step 2's renderer), so it plays for as long as the track does; after a jump it comes back in on the next bar.
- **Looping the track:** while Loop Track is on, the loop's bars from the fade-in are rendered when the track is 8 bars from its fade-out, so the loop is already there when it jumps back. (This replaces the old Loop Over Fade-In button.)
- **Loop Out** takes the loop out (the track plays on).
- Selecting another loop while one is in swaps it **at the next bar line** (a 5 ms crossfade).
- The audition is laid out as the full render will be: the loop starts again from its bar 1 on every bar marker.
- **Level**, and **Bars** (1, 2, 3, 4, 6, 8, 12, 16, 24, 32) for a loop whose count came out wrong. A loop with no BPM gets its bars from its length at the track's tempo.
- The audition is mixed into the current track by `LoopPreview`, a DSP on its file stream, owned by `LoopPlayer`. It runs after the track's stems (`StemSet` replaces each block), so it's heard whichever stems are in, and it's taken out when the current track changes. It can hold two rendered pieces: the bars ahead, and the bars from the fade-in while the track loops.

Code: `Halloumi.Shuffler.Engine/LoopSamples/LoopSampleIndex.cs` (the search, read-only), `ShufflerApplication` (genres, search, the genre setting `LoopBrowserGenre`, `GetSavedTempoMap`, `GetLoopAuditionTrack`, `SetLoopAudition`, rendering an audition), `BassPlayer.GetLoopAuditionTrack` / `SetLoopAudition` (`LoopPlayer`), `Controls/StemsControl.cs` (the button).

Tested headless 2026-12-01 against the real library: genres; Reggae atonal near 72.3 BPM (Blackbird) finds 1,677 loops, D min + D finds 1,746, in about 110 ms; text search (FTS5) and half / double time work; track keys parse (Dm, Eb, Bbm, Gbm).

### Using a loop

A **slots strip** under the list shows the track's four slots, a box each: the loop it holds, its bars, transpose and state (ready, rendering, not rendered, or out of date), with big buttons:

- **Use Selected:** the loop selected in the list goes into the slot (asking first if it replaces another) and is rendered over the whole track. Or right-click the loop in the list, **Use for Perc 1** (Perc 2, Extra 1, Extra 2). Not drag and drop.
- **Listen:** auditions the slot's loop as it's set, on the next bar (as Loop In).
- **Remove:** empties the slot (asking first) and deletes its render.
- **Re-render:** after the beat map changes, when the slot says out of date. **Re-render Out of Date** (under the list) does every slot that needs it, one after another.
- Rendering closes and reopens the track's renders (they're open while it's loaded), so loops brought in on the dub area drop out and have to be brought in again.
- **−1 st / +1 st** (Extra slots): moves it a semitone, and re-renders. Perc slots are atonal, so they have none.

## Loop slots (step 4)

Per track, per slot, saved with the track's extended attributes (`LoopPerc1 = file:<path, URL-escaped>,bars:4,offset:0.0000,start:0,st:-2,level:0.800,map:80bdfd1f,bpm:72.5000`, and `LoopPerc2`, `LoopExtra1`, `LoopExtra2`). The path is URL-escaped so it can't contain the `;` and `=` that separate attributes, or the `,` that separates fields:

| Field | What it is |
|---|---|
| File | The loop's full path |
| Bars | Its length in bars |
| Loop BPM | From CastingCouch, if known (for the bar length) |
| Offset | Where its first beat is in the file, in seconds (usually 0) |
| Start bar | The track bar its bar 1 lines up with (usually bar 1) |
| Transpose | The automatic shift plus any manual change, in semitones |
| Level | Its level against the track |
| Rendered | A fingerprint of the tempo map it was rendered against (FNV-1a of the map's saved text), so a stale render is noticed |

- **Saved straight away** when a loop is used, removed or changed (after its render succeeds), not with Shuffler Details' OK, because the render file is written then anyway. Shuffler Details' OK rebuilds the rest of the track's attributes from the track, and carries the four slot keys over (`ExtendedAttributesHelper.SaveExtendedAttributes`), so it doesn't wipe them.
- The render goes to `<StemsFolder>\<Artist>\<Title> [Loop Perc 1].flac` (the library track's artist and title, as the stems).
- Level is saved (0.8 to start) but not set anywhere yet: that's on the dub area, step 5.
- Code: `Halloumi.BassEngine/Loops/LoopSlot.cs` (`LoopSlot`, `LoopSlots`), `ShufflerApplication` (`GetLoopSlots`, `SaveLoopSlot`, `RenderLoopSlot`, `GetLoopSlotRenderProblem`), `Forms/FrmFindLoops.Slots.cs`. Tested headless: a slot saves and reads back exactly, including a path with `:`, `,`, `;` and `=` in it; the map fingerprint is stable and changes when the map does.
- Each slot has a manual **± semitones** on top of the automatic transpose. Changing it re-renders.
- When the tempo map changes after a render, the slot shows **out of date** and **Re-render**.
- **They come back automatically:** whenever the track loads, its rendered loops are found and appear on the dub area.

## Playing them live (step 5)

### Separate from stems

Loop channels are kept **separate from the stems**. They have their own type and their own DSP, and `StemType`, `StemLibrary`, `StemSet` and `DubChannel` don't change. A track's separated stems and its loop stems are opened, played and checked independently, so either can be missing without affecting the other.

- **`LoopSlot`**: `Perc1`, `Perc2`, `Extra1`, `Extra2`. Perc slots **push** to the dub delay (play on, like Drums); Extra slots **throw** (drop out, the echoes ring on, like Other). All four have a reverb send.
- **`LoopSet`**: a DSP on the track's file decode stream, alongside `StemSet`'s. It **adds** each loop stem × its level to the block, whatever `StemSet` has made of it. Because both DSPs sit under the reverse and tempo streams, Shuffler's tempo change, fades and the rest apply to the loops too. Same rules as `StemSet`: no locks, controls in single fields, ramps for on/off and sends, re-seek when the position jumps. When every loop channel is dropped out and nothing is sent, it leaves the block alone and doesn't read the files.
- **Its own sends.** A `StemSend` has one ring, written by one DSP, so `LoopSet` can't share `StemSet`'s. It gets its own pair of `StemSend`s, feeding the **same** dub delay and dub reverb mixers. There are still only two plug-ins, and the loops' echoes mix with the stems' in the same delay.
- `LoopSet` opens when the track's audio loads (`TrackLoader`, after `StemSet.Attach`), from its saved slots: each slot whose render is there and exactly the track's length and sample rate, the same check as stems. A bad one is left out and the status says why ("Perc 2 isn't rendered", "doesn't match the track (render it again)"); one rendered against an older tempo map plays but says "is out of date". The others still play.
- **`LoopPlayer`** (`BassPlayer/LoopPlayer.cs`) drives it, as `StemPlayer` does the stems: the current track only, until its fade-out starts (taking a loop out always works); when the current track changes, every other track's loops are taken out and their sends cut. The loops' own sends are `MixingDesk.LoopDelaySend` / `LoopReverbSend`, into the same `DubDelayMixer` and `DubReverbMixer`.
- **Level:** each loop plays at its slot's saved level (0.8 to start), sends included. There's no control for it yet.
- **Rendering while loaded:** a loaded copy of the track (a deck, or Shuffler Details' copy) holds its renders open, so the Find Loops window releases them before rendering a slot (`ShufflerApplication.ReleaseLoopRenders`) and they're opened again on every loaded copy when the slot is saved (`BassPlayer.ReloadLoops`). So a loop put on a track that's loaded in a deck is there straight away.

### The dub area and MIDI

- The loop channels appear on the dub area (the Stems panel) after the track's own channels, only when the track has loop stems. A track with loop stems but no separated stems shows only the loop channels.
- **They start dropped out (muted) on every track, every time.** Loops are added to a track, not part of it, so you bring them in.
- The rows look and work like the stem rows: the slot's button (lit = in; click to bring it in or take it out, a 50 ms fade), **Push** (Perc) or **Throw** (Extra), lit while held, and a **Reverb** slider. The reverb levels belong to the desk like the stems' and are saved (`DubReverbLoops`, "Perc1=20;Extra1=35"). The panel grows a row for each loop, and the status line adds the loops' ("Loops: Perc 1, Extra 1.").
- MIDI (`BassPlayerMidiMapper`, mapped in `MidiMapping.json` like the other commands):

| Command | Press | Release |
|---|---|---|
| `Perc1Push`, `Perc2Push` | the loop to the dub delay | the send closes; the loop carries on (or stays out) |
| `Extra1Throw`, `Extra2Throw` | the loop in and to the dub delay | the send closes, the loop drops out |
| `TogglePerc1`, `TogglePerc2`, `ToggleExtra1`, `ToggleExtra2` | the loop in ⇄ out (50 ms) | nothing |

Code: `Halloumi.BassEngine/Loops/LoopSet.cs`, `LoopPlaybackState.cs`, `BassPlayer/LoopPlayer.cs`, `Controls/StemsControl.cs` (the loop rows). Not yet tried in the app: the DSP follows `StemSet`'s pattern line for line, but needs a real deck to test.

## Not part of this

- Sharing CastingCouch's stretching code (Signalsmith Stretch, C++). It only renders at one tempo, and Shuffler renders bar by bar itself with BASS_FX. Revisit only if BASS_FX sounds too rough on drums.
- Loops that start and stop at set points (an arrangement). Where they play is decided live.
- Choosing loops at the decks.
- Linking to a running CastingCouch (following Shuffler's tempo and key, sending loops across). Considered 2026-12-01 and dropped: the browser is in Shuffler instead, reading CastingCouch's library.
- Time signatures other than 4/4.
- Recording the drop-ins and throws (same as [stems.md, Saving switch points](stems.md#saving-switch-points-later)).

## Decisions

Settled 2026-11-30:

| Question | Decision |
|---|---|
| Loop channels in `StemType`, or separate? | Separate: `LoopSlot` and `LoopSet`, with their own sends ([Playback](#separate-from-stems)) |
| Track BPM with a tempo map | The map's average, for the library and playlist generation; beat-matching keeps the fade BPMs |
| Time-stretch or resample between bars | Time-stretch |
| Key filter on Perc slots | No: percussion and drums are atonal |
| Loop files not downloaded from OneDrive | Not a problem: opening the file downloads it |

Settled 2026-12-01:

| Question | Decision |
|---|---|
| Editing the tempo map | Bar markers from the right-click menu (Set Bar Marker, at the cursor); the bars between are counted. No dragging the grid, no double-clicks |
| Finding loops | A browser window in Shuffler reading CastingCouch's library read-only, not a link to a running CastingCouch |
| Genre to start on | The track's genre if it matches a sample genre, otherwise the last one used |
| Tempo filter | CastingCouch's: ±30% (10–50%), half / double time as an option |
| Key filter and transpose | CastingCouch's scopes, tolerance (±2 default) and shortest-way auto-transpose; Perc slots open on Atonal only |
| Auditioning | 16 bars at a time rendered onto the tempo map ahead of the play position, mixed into the current track in the mixer (moved from Shuffler Details 2026-12-02), over whichever stems are in |
| Tracks without a beat map | A steady tempo from the fades (bar 1 at the fade-in, pinned at the fade-out), at Shuffler's normalised tempo, as the loops are. Bar markers only for drifting tracks |
| Where Find Loops lives | The dub area, for the current track: loops are found while dubbing, not while adding a track. Bar markers stay in Shuffler Details |
| A render made against an older beat map | Noticed by the map fingerprint (not a date); the slot says out of date, Re-render Out of Date fixes them all |
| Putting a loop on a slot | Use for Perc 1 / ... buttons and right-click menu in the browser, not dragging |
| Saving slots | Straight away, with the track's extended attributes |
| Loops on a track next time | Load automatically, dropped out (muted) |
