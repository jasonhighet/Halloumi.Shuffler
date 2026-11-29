# Stems (dub mode)

Remixing the current track live from pre-rendered stems: switch between the full track and its instrumental, and send the vocals to their own effect. This is the first cut. Its design leaves room for more stems (drums, bass, other) later.

| Step | What it adds | Status |
|---|---|---|
| 0 | Alignment test: do stems made in Ultimate Vocal Remover (UVR) line up with what BASS plays? | Done: not always, see below |
| 1 | Stems folder setting, stem lookup, FLAC plug-in, importing (aligning) UVR stems | Built |
| 2 | Stem playback on the current track: Full ⇄ Instrumental | Built |
| 3 | Vocal send: vocal throws through one VST into the speakers | Built |
| 4 | Stems panel on the Mixer view | Built |
| 5 | Creating stems from Shuffler (Create Stems) | Built |
| — | Saving switch points, MIDI control, more stem types, stems in transitions | Later, separate |

## What it does

A track has stems if its stem files are in the stems library (see [Files](#files)). While such a track is the current track, from the start of its fade-in until its fade-out starts, the Stems panel offers:

- **Full / Instrumental.** Full plays the original track. Instrumental plays the instrumental stem. Switching is a quick fade (50 ms; it was 200 ms, which felt slow), not a hard cut.
- **Vocal FX**, a vocal throw. While it's held, the track plays Full and its vocals stem goes to the vocal send's effect (one VST, usually a delay). When it's let go, the send closes and the track goes to Instrumental, so the backing carries on with only the echoes of the vocal: the classic dub move. It does the same whichever mode it was pressed in. Both switches take 20 ms, so a throw is tight.
- **Vocal Delay**: the delay length for the vocal send (1/2, 1/4, 1/4•, 1/8, 1/8•, 1/16, None), separate from Track FX's.

Nothing is saved. It's a live performance tool for now (see [Saving switch points](#saving-switch-points-later)).

## Files

### Naming

Stems are found by **artist and title**, the same way Shuffler identifies tracks everywhere else (tracks with the same artist and title are kept as the same audio):

```
<StemsFolder>\<Artist>\<Title> [Vocals].flac
<StemsFolder>\<Artist>\<Title> [Instrumental].flac
```

For example `C:\Users\jason\OneDrive\Music\Stems\Roslyn Sweat & The Paragons\Blackbird [Vocals].flac`.

- Characters that aren't allowed in file names are replaced in the artist and title the same way everywhere (one helper, used both for looking up and for writing).
- Stems are made for a few chosen tracks, not the whole library. A track has stems if **both** files are there.
- Later stem types follow the same pattern: `[Drums]`, `[Bass]`, `[Other]`.

### Checking a stem

When stems are loaded, each stem's length in samples must equal the original's (as BASS decodes them), and so must its sample rate. If either differs, the track is treated as having no stems and the Stems panel says why. That's the only check. A stem made from a different master would pass it but sound wrong, and that is up to the user.

### FLAC needs the bassflac plug-in

Stems are stored as 16-bit FLAC (about 30 MB per minute for both stems). BASS has no FLAC decoder of its own. Without the `bassflac` plug-in it falls back to Windows Media Foundation, which in testing reported the Blackbird stems as **18,816 frames (0.43 s) shorter** than they are (ffprobe gives the same length as the WAVs). So the x86 `bassflac.dll` is in `Components\Bass.Net` (copied to the build output like the other BASS DLLs), and step 1 loads it with `BASS_PluginLoad` when the engine starts. The length check above catches it if the plug-in is missing.

`bassflac` 2.4.6 is newer than Shuffler's `bass.dll` (2.4.17, from 2022), but it loads and works with it. With the plug-in, both test tracks' stems decode at their full length. BASS doesn't need upgrading for this feature.

**Writing FLAC** (importing) uses `bassenc_flac.dll` 2.4.5 (x86, also in `Components\Bass.Net`) through Shuffler's existing `bassenc` 2.4.16 and Bass.Net's `BassEnc_Flac` wrapper, so no external tool (ffmpeg) is needed. Tested 2026-11-29:

- decode UVR's 16-bit WAV with BASS (not as float, so the samples pass through untouched);
- set the position past the offset;
- `BASS_Encode_FLAC_StartFile(handle, "--compression-level-8", BASS_ENCODE_AUTOFREE, file)`;
- pull the decode channel to the end.

The result was identical, sample for sample, to the same stem trimmed and encoded by ffmpeg, and lined up with the original at offset 0. Each stem of a 4½-minute track took about 1.2 s.

### Alignment test (step 0)

Stems need to line up with what BASS plays, to the sample, or switching between them would be audible. The worry was MP3 decoder delay: different decoders can trim the start of an MP3 differently.

Test, 2026-11-29: BS-Roformer vocals / instrumental from UVR (16-bit WAV, converted to FLAC). The MP3 and both stems were decoded with BASS, and the original was compared with vocals + instrumental at offsets of ±5,000 frames, 30 s in and 15 s from the end:

| Track | Stems vs BASS's decode | Original − (vocals + instrumental), aligned |
|---|---|---|
| Roslyn Sweat & The Paragons – Blackbird | same length, offset 0 | cancels by 72 dB |
| The  Dynamics – Whole Lotta Love | **529 frames longer, all of it at the start** (stems 12 ms late), no drift | cancels by 77 dB |

529 samples is the standard MP3 decoder delay. For Whole Lotta Love, BASS trims it and the decoder UVR uses doesn't. For Blackbird both trim it, presumably because of the gapless-playback header in the MP3. Either way the stem audio itself is right. Only its start differs.

**So stems are aligned when they go into the stems library, never at playback.** Importing a stem:

1. decode the original with BASS;
2. find the offset (cross-correlate original against vocals + instrumental, as in the test);
3. trim (or pad) the start of each stem by that offset and cut its length to the original's;
4. write the FLAC.

Playback can then rely on stems being exactly the original's length and in step from sample 0, and the length check rejects anything that wasn't imported this way. Whole Lotta Love's stems were imported with 529 frames trimmed off the start, and after that the offset is 0 at the start and the end.

Generated stems (step 5) are aligned by construction: the worker is given a WAV decoded by BASS.

### Importing (step 1, built; the Import Stems button was later replaced by Create Stems)

`StemImporter` still writes every stem into the library, and `Analyse` still checks them. Its button is gone: stems are made with **Create Stems** (step 5). How importing UVR stems worked:

1. Choose the stem files (WAV or FLAC), one per stem type, with the type in the file name. UVR's `..._(Vocals).wav` / `..._(Instrumental).wav` match as they are. Stems already in the library can be chosen too, to re-align them.
2. `StemImporter.Analyse` (in the background, under a second) lines the sum of the stems up against the track at a third and two thirds of the way in. It searches ±5,000 samples (±113 ms) over 2 s windows, and skips silent places.
3. A confirmation shows the offset and the match at each place, and where the stems will be saved:
   - both places agree and match by at least 40 dB: a normal Yes / No, default Yes;
   - a poor match: a warning, default No (they may be from another version of the track);
   - the places disagree (drift, or the wrong track): refused.
4. `StemImporter.Import` writes each stem to a temporary file, checks that it came out the track's length, and only then swaps all of them in.

Code: `Halloumi.BassEngine/Stems/` (`StemType`, `StemLibrary`, `StemImporter`), called through `ShufflerApplication` (`GetStemStatus`, `GetStemFile`, `AnalyseStemsAsync`, `ImportStemsAsync`, `ApplyStemsFolder`). `AudioEngineHelper.StartAudioEngine` loads `bassflac.dll` (`FlacSupported`).

Tested headless 2026-11-29 against the real files: Whole Lotta Love's UVR WAVs analysed as offset 529 at both places (75–78 dB) in 0.8 s, and imported in 2.6 s to files identical to the hand-made ones. The library FLACs re-analyse as offset 0. Stems from another track are refused (inconsistent offsets, −7.5 dB).

The test harness was a throwaway: a small x86 exe against the deployed `Halloumi.Shuffler.AudioEngine.dll` plus `bassflac.dll`. The import (step 1) does the same work.

### Stems in the library so far

| Track | Folder (artist as Shuffler has it) |
|---|---|
| Roslyn Sweat & The Paragons – Blackbird | `Roslyn Sweat & The Paragons\` |
| The  Dynamics – Whole Lotta Love | `The  Dynamics\` (two spaces, as in the tags) |

The folder name follows the artist exactly as Shuffler has it, including oddities like the double space.

## Playback (step 2, built)

### The stems are mixed into the track's own audio

The original track plays exactly as it did before, through every existing feature. Its stems are mixed into its audio near the bottom of its chain of streams, so everything above that applies to the mix as a whole:

```
file decode stream ── StemSet DSP ──► reverse stream ──► tempo stream ──► TrackMixer ──► ...
  (the original)      original × gain                    (replay gain,     (volume: fades, manual
                      + instrumental × gain               high-pass)        mixing; track FX send)
                      (+ vocals × gain, 0 for now)
```

- **One DSP per track, `StemSet`** (`Halloumi.BassEngine/Stems/StemSet.cs`). It's set on the track's file decode stream (`AudioStream.SourceChannelId`) when the track's audio is loaded (`TrackLoader.LoadTrackAudioData`), if its stems are in the library and are exactly its length. It's removed before the audio is freed. A track whose stems are missing or wrong plays as normal, and `Track.StemStatus` says why.
- **Following the original.** For each block the DSP works out the block's position from the decode stream. If that isn't where the stems left off (a seek, a fade-in or fade-out loop, the skip section, a jump to an odd byte), it seeks the stems there first. No caller of `SetPosition` needs to know about stems, and play, pause and stop need nothing either.
- **Everything after the DSP applies to the stems too:** tempo (the time-stretch runs on the mix), replay gain, the fade-out high-pass, fades and manual mixing (the track's volume), power down, and the track FX send. So none of those need dub mode to drop back to Full.
- **Idle in Full.** When the mode is Full and the ramp has finished, the DSP returns straight away and doesn't read the stems. It re-seeks them the next time they're needed.
- **Ramps.** The mode is one field written by the UI and read by the DSP (no locks on the mixer thread). Gains move linearly over 50 ms of audio (`StemSet.RampSeconds`), applied per sample. Original and instrumental are near-identical apart from the vocals, so a linear crossfade (not equal-power) keeps the level steady.
- **Latency.** The decode stream is read in 46 ms blocks, so a switch is heard within about 46 ms plus the output buffer (200 ms by default; the **Output Buffer** setting), much like the track FX send. With the 200 ms buffer and the old 200 ms fade, the switch felt slow; the fade is now 50 ms, and a smaller buffer cuts the rest (and pause's delay).

Why not separate mixer channels, as first planned: two streams started on a mixer by separate calls can land a mixer block apart, and keeping them in step through every seek, loop, pause and tempo change would need code in all of those places. Mixing inside the track's own audio makes all of that automatic.

### Which stream plays

| Mode | Original | Instrumental | Vocals |
|---|---|---|---|
| Full | 1 | 0 | 0 |
| Instrumental | 0 | 1 | 0 |

The vocals stem has no dry level. It's only read when it's being sent (step 3).

### Only the current track, never in its fade-out

`StemPlayer` (`Halloumi.BassEngine/BassPlayer/StemPlayer.cs`, behind `BassPlayer`):

- Instrumental can only be chosen for the current track, from when it becomes current (its pre-fade-in, fade-in and fade-in loops included) until its fade-out starts (`CanSwitch`). Going back to Full always works. The stems are mixed into the track's own audio, so the fade-in's volume, loops and pre-fade-in apply to them.
- When the current track changes (a transition starts, or a track is queued with nothing playing), every other track goes back to Full and its send closes: the outgoing track's fade-out always plays the original. The new current track keeps its mode, so a button pressed as its fade-in starts isn't undone by the reset, which arrives a moment after the transition starts. Stems in the outgoing track's fade-out are a separate, later piece of work.
- Every loaded track with stems has its `StemSet` (the next track's is ready before its fade-in), but only the current track's is ever switched.
- `ReloadStems` re-opens a loaded track's stems after an import, so new stems work without reloading the track.

API: `BassPlayer.CurrentTrackHasStems`, `CurrentTrackStemStatus`, `CanSwitchStems`, `StemMode`, `SetStemMode`, `ReloadStems`, `OnStemsChanged`. Through `ShufflerApplication`: `GetStemPlayback()` (a `StemPlaybackState`) and `SetStemMode`.

### Tests (2026-11-29)

**Audio level.** Whole Lotta Love was loaded as the engine loads it, with its stems attached, and read through its tempo stream:

| Check | Result |
|---|---|
| Full vs the original | bit-identical |
| Instrumental vs the instrumental stem through its own tempo stream | bit-identical |
| Instrumental after jumps to 2:30, 0:20 (odd byte), 3:20, 2:30 | bit-identical each time |
| Back to Full, after the ramp | bit-identical |
| Largest sample-to-sample step during the switch | 0.139, the same as the original's largest (no click) |
| Cost of mixing the stems in | 47 ms of decoding per minute of audio |

**Live.** A muted `BassPlayer`, Whole Lotta Love then Blackbird:

- Instrumental is refused during the fade-in and accepted at 2:00 (the step 2 rule; stems now work in the fade-in, see Vocal send → Tests).
- It's still Instrumental 8 beats before the fade-out.
- When the transition starts, the outgoing track goes back to Full, and the incoming one refuses Instrumental in its fade-in and accepts it at 1:00.
- Pause and play keep working in Instrumental, and the player stops and disposes cleanly.

## Vocal send (step 3, built)

### What a throw does

| | While Vocal FX is held | When it's let go |
|---|---|---|
| Pressed in **Full** | Full + the vocals into the vocal VST | **Instrumental**; the send closes and the echoes ring out |
| Pressed in **Instrumental** | switches to **Full** + the vocals into the vocal VST | back to **Instrumental**; the send closes and the echoes ring out |

- The Full / Instrumental switch takes 20 ms during a throw (`StemSet.ThrowRampSeconds`), against 50 ms for the buttons, and the send opens and closes in 15 ms (`SendRampSeconds`). Quick, but no clicks.
- Like Instrumental: the current track only, its fade-in included, until its fade-out starts. If the fade-out starts while Vocal FX is held, the send closes, the track plays Full (the fade-out plays the original), and letting go does nothing.
- The send is taken before the track's volume. During the fade-in the echoes come in at full level while the dry track fades in.
- Only for tracks at 44.1 kHz, the track mixer's rate (see below). Otherwise the throw is refused.
- No triggers are recorded.

### How the vocals reach the send

```
track's file stream ── StemSet DSP ──► (reverse, tempo) ──► TrackMixer ──► splitter ──► speakers   (dry)
                          │ vocals × send level, by track frame          │ DSP: each block made
                          ▼                                              ▼
                       VocalSend: ring by track frame ──────────► queue (in mixer order) ──► send stream
                                                                                    ──► VocalSendMixer (vocal VST) ──► speakers
```

The track is decoded ahead of what is heard, so the vocals can't go straight from the `StemSet` DSP to the send: they would arrive early, by a varying amount. `VocalSend` (`Halloumi.BassEngine/Stems/VocalSend.cs`) lines them up in two steps:

1. The `StemSet` DSP writes the vocals (× the send level, ramping) into a ring indexed by track frame.
2. A DSP on `TrackMixer` runs each time the track mixer makes a block. The track has just been read for that block, so its position says which track frames are in it. The vocals for exactly those frames (or silence) are queued for the send stream.

So the queue fills when the dry track's output buffer (the splitter) fills, by the same amount, and both are emptied by the speaker output at the same rate. The send lines up with the dry track by construction:

- **Pauses.** When nothing is playing the track mixer makes no blocks, the dry buffer stands still, and so does the queue: the send stream stalls, like the dry track. While the track plays, a closed send queues silence, so the effect's tail rings out.
- **Never busy when idle.** The send stream must stall rather than play silence when the queue is empty. A source that is always busy keeps the speaker output processing with nothing playing, which runs the WinAmp DSP plug-in (e.g. iZotope Ozone) all the time. That plug-in waits on the UI thread, so loading a VST on the speaker output at start-up deadlocked: Shuffler hung on load with the first deploy of step 3.
- **Jumps** (seeks, fade loops) are followed, because each block's frames come from the track's position.
- **Sample rate.** A block holds exactly that many track frames only when the track mixer doesn't resample the track, hence 44.1 kHz only.

A first version read the ring at "where the dry track is now", worked out from the track's stream position. That landed 23–46 ms early, by a different amount on each throw, because the stream position jumps ahead in chunks as the mixer reads it. The queue replaced it.

### The send itself

- `MixingDesk.VocalSendMixer`: its own mixer at 100%, into the speakers like `TrackSendFxMixer`, with no bass cut.
- One VST slot (`PluginChannel.VocalSend`), chosen in **Plugin Settings** as **Vocal Send VST Effect** and saved like the others (`VocalSendVstPlugin`, `VocalSendVstPluginParameters`; Export and Import include it).
- Set the VST to output only the effect (100% wet), or the vocals are doubled while Vocal FX is held.
- The delay length is synced to the BPM like Track FX's (`SetPluginBpm`, re-synced at each throw), using the vocal send's own length (`VocalSendDelayNotes`, saved). As with Track FX, that only works for the delays Shuffler has presets for (Tape Delay, Classic Delay, Echomania, Outerspace). Other plug-ins keep their own timing. None bypasses the plug-in.
- Shuffler is x86, so only 32-bit VSTs load.

### Tests (2026-11-29)

Muted `BassPlayer`, Whole Lotta Love from 2:30, a throw held with no plug-in on the send, so the speaker output is the dry track plus the sent vocals. The speaker output was recorded with a DSP, and the dry track and then the vocals were lined up against it:

| Run | Send vs dry | Sent vocals vs the vocals stem |
|---|---|---|
| Throw, three times | 0 samples each time, at four places | 41–67 dB (clean, no gaps or repeats) |
| Jump to 2:50 during the throw | 0 samples after the jump | 40–60 dB |
| Pause and play during the throw | 0 samples after the resume | 42–65 dB |

Rules, live: a throw from Full and from Instrumental is Full while held and Instrumental after. A throw held into a transition is cancelled, and the incoming track stays Full.

**Stems in the fade-in (2026-11-29).** Live, muted `BassPlayer`, Whole Lotta Love then Blackbird:

- In Whole Lotta Love's fade-in (0:00–0:11), Instrumental is accepted, and so is a throw (Full while held, Instrumental after).
- Whole Lotta Love is left in Instrumental and the transition starts. It goes back to Full for its fade-out. Blackbird, now current and in its fade-in, is put into Instrumental straight away and stays there (not undone by the reset). A throw in its fade-in works too.

(Whole Lotta Love has no vocals from about 1:50 to 2:05: a send test there hears nothing.)

## Controls (step 4, built)

`Controls/StemsControl.cs`: a **Stems** strip at the top of the track mixer's side of the **Mixer** view, above Track FX, so Stems, Track FX and manual mixing are close together. Mouse only, no keyboard shortcuts:

- **Full** / **Instrumental** toggle buttons.
- **Vocal FX**: lit while held. Pressed and let go as described above.
- **Vocal Delay**: 1/2, 1/4, 1/4•, 1/8, 1/8•, 1/16, None.
- A status line: which stems the track has, *Not during the fade-out.*, *Sending the vocals to the vocal effect.*, or why the track has no stems (e.g. the length check).

**Instrumental** and **Vocal FX** work from the start of the current track's fade-in. They're greyed out only if the current track has played past its fade-out start (nothing queued to mix into), and everything is greyed out when the current track has no stems. Full and Instrumental are greyed out while Vocal FX is held. The strip polls `ShufflerApplication.GetStemPlayback()` four times a second.

**Settings.** **Stems Folder** (`StemsFolder`) on the settings screen. Empty means no stems.

**Edit Shuffler Details** shows whether the track's stems were found, and has **Create Stems...** (also on the library's and the playlist's track right-click menus).

**MIDI** (`BassPlayerMidiMapper`, mapped in `MidiMapping.json` like the other commands):

| Command | Press | Release |
|---|---|---|
| `VocalThrow` | Vocal FX down: Full + the vocals to the vocal send | Vocal FX up: Instrumental, the echoes ring out |
| `ToggleInstrumental` | Full ⇄ Instrumental (50 ms) | nothing |

`VocalSendVstPlugin` can also be used under `VstCommands`, so knobs drive the vocal delay's parameters. A command whose control isn't in `Controls` is now ignored. Before, it got control id 0 and fired on anything sending 0. Tested by feeding the mapper control messages: both commands behave like the Stems strip buttons. The nanoKONTROL's scene 1 buttons are all in use, so mapping these means choosing controls to give up.

## Creating stems (step 5, built)

**Create Stems...** splits tracks into vocals and instrumental, from:
- the button on **Edit Shuffler Details** (that track);
- the library's and the playlist's track right-click menus (all the selected tracks).

Both open `Forms/FrmCreateStems.cs`, a window showing the track it's on ("Track 2 of 5"), how long it has taken, and **Stop**. From the library and playlist menus it isn't modal, so you can keep DJing while it works (the separator runs at below-normal priority, but it works the GPU hard, so audio can still glitch). While it's open, **Create Stems...** is greyed out on both menus and in Edit Shuffler Details (`FrmCreateStems.IsRunning` / `RunningChanged`), so two separations never share the GPU. From Edit Shuffler Details it's modal over that window. Stems are made at home, not live (the live machine has no GPU; the stems folder is copied over with the library).

- **Already has stems:** from Edit Shuffler Details, *Replace them?* (OK / Cancel). From the menus, the window's setup step offers *Skip existing* or *Replace existing*, next to the choice of model.
- **Stop** (or closing the window) kills the separator and saves nothing for that track. Tracks already finished keep their stems.
- **Failures** are listed together at the end, with the separator's log path (`%TEMP%\Halloumi.Shuffler.StemSeparator.log`).
- Stems are never switched off per track and nothing is stored in the track's details. A machine without the stem files (or with no Stems Folder set) just shows "No stems." on the Stems strip.

How a track is done (`Halloumi.BassEngine/Stems/StemSeparator.cs`, through `ShufflerApplication.CreateStemsAsync`):

1. BASS decodes the track with the playback flags to a 32-bit float WAV in the temp folder, so the stems line up from sample 0.
2. `Separator/separate_stems.py` (copied next to the exe) runs, at below-normal priority, in **TalentScout's separator environment**: `%LOCALAPPDATA%\TalentScout\separator`, with Python, audio-separator, CUDA torch, the models and ffmpeg, made by TalentScout's `tools\setup-separator.ps1`. There's no Shuffler setting for it. If it's missing, Create Stems says so (`WhyStemsCantBeCreated`).
   - Model: BS-Roformer (`model_bs_roformer_ep_317_sdr_12.9755.ckpt`), with half precision (identical to −130 dB, faster) and the model's own overlap of 4. Overlap 2, TalentScout's original setting, was about twice as fast and differed by only −70 dB, but quality is preferred (2026-11-29; TalentScout now uses 4 too).
   - The stems come back at the track's rate and length as float WAVs, scaled so vocals + instrumental match the track's level. audio-separator scales loud tracks down, and its normalisation can't be switched off.
3. `StemImporter.Analyse` checks they line up: the same offset at both places, offset 0, and at least 20 dB match. BS-Roformer predicts each stem on its own, so vocals + instrumental cancel the track by about 40 dB (UVR's instrumental is the track minus the vocals: 70+ dB). A wrong or broken result is far below 20.
4. `StemImporter.Import` writes the FLACs (offset 0), and `ReloadStems` hooks them in if the track is loaded.

**Test (2026-11-29, RTX 3070):** Whole Lotta Love (4:24) took 120 s at overlap 4, 103 s of it the separation (60 s and 46 s at overlap 2). Offset 0, match 40.2 dB, level correction ×1.02. Against the UVR-made stems: instrumental 40 dB apart, vocals 29 dB. Stopped after 8 s: cancelled, no files.

## Exporting stems (built)

**Export Stems...** (library and playlist track menus, next to Create Stems) copies the selected tracks' stems out as WAVs, for use outside Shuffler (Ableton etc.):

- A folder dialog asks where (remembered as `ExportStemsFolder`). The files are `<Artist> - <Title> [Vocals].wav` and `[Instrumental].wav`, replacing files of the same name.
- It's the Create Stems window with an export folder, so it isn't modal and only one runs at a time. Tracks without stems are created first: the setup step asks for the model, and for tracks that have stems, *Use existing* (default) or *Replace existing*. When every track has stems it starts straight away. Each track is exported once its stems are made. When it's done, the folder opens in Explorer.
- If stems can't be created on this machine, tracks without them are left out (it asks first), or it says why if none have any.
- `StemExporter` (`Halloumi.BassEngine/Stems/`, through `ShufflerApplication.ExportStemsAsync`) decodes each library FLAC as 16-bit and writes it with `WavWriter` (the same writer the separator uses for its input). The library's stems are 16-bit and lined up with the track, so the WAVs are an exact copy: 16-bit, the track's rate and length, lined up with the original from sample 0. Each file is written to a temporary name and swapped in.

**Test (2026-11-29):** Can I Kick It: both WAVs identical, sample for sample, to the FLACs, and exactly the track's length (11,172,719 frames at 44.1 kHz). 0.4 s for the pair.

## Saving switch points (later)

Not in this version. When it comes, it fits the existing automation (`AutomationPlayer`, `TriggerRecorder`, `Halloumi.Shuffler.AutomationAttributes.xml`), which already records track FX sends and sample triggers: stem switches and vocal sends would be two more trigger types. To keep that easy, all dub state (mode, send open, later stem levels) lives in one place in `StemPlayer`, so recording means logging its changes.

## Later stem types

Drums, bass and other would come from Demucs run on the instrumental, so drums + bass + other ≈ instrumental. Then:

- the mode table gets a "separate stems" state (vocals + drums + bass + other) that's used once any of those is touched;
- each stem gets a gain and a send with one VST, like the vocals.

Nothing in steps 1–4 assumes there are only two stems.
