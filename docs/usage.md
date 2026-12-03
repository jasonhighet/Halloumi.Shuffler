# How the Application is Used

This document describes the real-world usage patterns and goals behind the Halloumi Shuffler, to provide context for feature development and prioritisation.

## Three ways it's used, and where

| Mode | What | Machine |
|---|---|---|
| **Getting tracks ready** | Phases 1–3 below: library, fade points, mix ratings. Also creating stems, and recording mixes at home (Phase 5, home session). | Home PC, with a GPU |
| **Live DJing** | Phase 5, live performance: manual mixing, samples, FX sends, stems (dub channels: drop vocals, drums, bass, other in and out; throws, pushes, reverb sends). Often played from a **MIDI controller**, so live controls should be mappable to MIDI. | A separate laptop, **no GPU** |
| **BBQ mode** | Phase 4: unattended playback, plays saved mixes automatically. | Either |

What this means for features:

- **Anything GPU-heavy is done at home, never live.** Creating stems runs a separation model on the GPU, and heavy GPU work makes audio played at the same time glitch. Shuffler blocks while it creates stems, and that's fine because it's preparation, not performance.
- **The live laptop gets copies.** The library and the stems folder are copied over from the home PC. Everything the live features need must work from those files alone. For example, stem playback only reads the FLACs in the stems folder.
- **Missing files are ignored, not errors.** If a machine doesn't have a track's stems (or has no Stems Folder set), the Stems controls are just greyed out, and nothing about the track is changed. That's because the same library is used on machines with different files.

---

## Phase 1 — Library management

Importing songs, verifying and correcting metadata: artist, title, album, genre, BPM, tags. Mostly routine maintenance to keep the library clean.

---

## Phase 2 — Preparing songs for shuffling (audio section editing)

The most technically demanding phase. Each song must have its fade-in and fade-out sections defined before it can be mixed automatically.

- Open each track in the Shuffler details editor (`frmShufflerDetails`)
- Define **FadeInStart / FadeInEnd** — the section that fades up at the start of the track when mixed in
- Define **FadeOutStart / FadeOutEnd** — the section that fades down at the end when mixing out
- Optionally define a **SkipStart / SkipEnd** section to trim a middle portion of the song
- Goal is to make mixed tracks run **2–3 minutes** (some genres 3–4+ minutes)
- For chosen tracks, **Create Stems** (right-click in the library or the playlist) splits them into vocals and instrumental for dub mode. It takes about two minutes a track on the home PC's GPU, and is never done while DJing. See [stems.md](stems.md)

**Critical constraint:** fade points must land exactly on the beat. The BPM is derived from these points — if they are off-beat, the BPM will be wrong and the track will mix incorrectly with everything else.

### Reducing the time spent (built)

- **Beat detection and snapping:** the beats are detected in the background when a track opens in Shuffler Details (`BeatAnalysis`), and fade edges snap to them (Snap, on the waveform).
- **Suggested fade points:** five numbered suggestions for each fade, from the audio; **Auto Fades** applies the first of each, and a track with no saved attributes gets them automatically. They're starting points to audition and adjust. See [fade-suggestions.md](fade-suggestions.md).
- **Beat maps** for drifting tracks (bar markers in Shuffler Details), used by loop stems and the delays. See [loop-stems.md](loop-stems.md).

---

## Phase 3 — Ranking mixes (mix rating)

Once tracks have audio sections defined, every possible pairing needs a mix rank so the auto-generator can make good playlists.

### Workflow mode: "working mode" playlist generation

1. Select a single seed track
2. Generate a playlist in **working mode** — this produces a playlist that alternates between the seed track and every other track it can potentially mix with (within ~10% BPM, not yet rated, prioritising matching key)
3. Listen to each crossfade transition
4. Assign a rank: **Excellent / Very Good / Good / Bearable / Forbidden** (or leave it Unranked)

### Goal per track

Build up **10–20 songs** that can mix into (or out of) each track, rated Excellent, Very Good, or Good.

### Speeding it up (built)

- **One-click ranking:** the rank buttons in the play area (**EX**, **VG**, **GD**, **OK**, **NO**) rate the mix into the current track, and the one set is lit. The tray menu has the same ranks.
- **Skip after rating:** with **Options → Skip After Rating Mix** on, rating a mix jumps straight to the current track's fade-out (`SkipToFadeOutBeats` beats before it), so the next mix is heard at once.

---

## Phase 4 — Passive DJing (the Shuffler)

The intended primary use case. For relaxed listening (e.g. a BBQ), the application:

- Builds a playlist automatically from tracks with good mix ratings
- Or the user picks a seed track and the app suggests what mixes well into it
- Plays continuously with automatic crossfades between tracks
- Recorded manual mixes (from Phase 5) are replayed automatically during passive mode, making it sound better than a plain auto-crossfade

---

## Phase 5 — Active DJing (performance / recording mode)

Used for live performance or personal recording sessions.

- **Manual crossfade control** — the DJ drives the crossfade slider by hand
- **Sample launch** — buttons trigger pre-loaded samples mid-mix
- **FX sends** — delay effects can be triggered manually
- **Stems (dub mode)** — for tracks with stems: four dub channels (vocals, drums, bass, other; or vocals and music for tracks with only two stems), each dropped in and out, with vocal and other throws and a drum push to the dub delay, and reverb sends. Works from the start of the current track's fade-in until its fade-out. Stems are created at home (Create Stems) and copied to the live laptop. See [stems.md](stems.md)
- **Record mode** — after performing a mix, the DJ presses a button to save the recorded crossfade curve, sample triggers, and FX timings to the track's XML file
- On subsequent passive playbacks, the saved performance is replayed automatically

There are two contexts for active mode:
- **Live performance** (audience present) — mixing in real time, no recording
- **Home session** (office/room) — mixing and recording for later passive playback

---

## Summary of development priorities

| Area | Goal | Status |
|---|---|---|
| Audio section editing | Auto-detect BPM; auto-suggest fade-in/fade-out positions from audio analysis | Built: beat snapping, suggested fades, Auto Fades |
| Mix rating workflow | One-click rank assignment; instant skip to end-of-track for next mix | Built: rank buttons, Skip After Rating Mix |
| Dub mode | Stems and loop stems played live | Built: see [stems.md](stems.md) and [loop-stems.md](loop-stems.md) for what's left |
