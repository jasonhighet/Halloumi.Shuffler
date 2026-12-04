# Stems (dub mode)

Remixing the current track live from pre-rendered stems, the way dub was mixed off a multitrack: four **dub channels** (vocals, drums, bass, other), each dropped out and in, with **throws** and **pushes** into a shared dub delay and **reverb sends** into a shared dub reverb. Tracks with only vocal and instrumental stems get two channels (vocals and music).

| Step | What it adds | Status |
|---|---|---|
| 0 | Alignment test: do stems made in Ultimate Vocal Remover (UVR) line up with what BASS plays? | Done: not always, see below |
| 1 | Stems folder setting, stem lookup, FLAC plug-in, importing (aligning) UVR stems | Built |
| 2 | Stem playback on the current track: Full ⇄ Instrumental | Built |
| 3 | Vocal send: vocal throws through one VST into the speakers | Built, then widened into the dub sends |
| 4 | Stems panel on the Mixer view | Built |
| 5 | Creating stems from Shuffler (Create Stems) | Built |
| 6 | Four dub channels from drums, bass and other stems; dub delay and dub reverb sends; splitting existing stems | Built |
| 7 | Delay feedback slider; BPM sync for more delays (host tempo) | Built |
| — | Saving switch points, MIDI for the reverb and feedback sliders, stems in transitions | Later, separate |

## What it does

A track has stems if its stem files are in the stems library (see [Files](#files)). While such a track is the current track, from the start of its fade-in until its fade-out starts, the Stems panel offers its **dub channels**:

| Channel | On/off | Delay send (button) | Reverb send (slider) |
|---|---|---|---|
| **Vocals** | yes | **Throw** | yes |
| **Drums** | yes | **Push** | yes |
| **Bass** | yes | none | none |
| **Other** | yes | **Throw** | yes |

A track with only vocal and instrumental stems has two channels: **Vocals** (throw and reverb, as above) and **Music** (the instrumental: on/off only).

- **On/off** drops the channel out or brings it back, with a quick fade (50 ms), not a hard cut.
- **Throw**, while held: the channel plays (it comes back if it was dropped out) and goes to the dub delay. When it's let go, the send closes and the channel drops out, so only the echoes are left: the classic dub move. Both switches take 20 ms, so a throw is tight.
- **Push**, while held: the drums go to the dub delay; they play on either way. Push on a snare hit and let go when it ends, for a snare delay under a steady beat.
- **Reverb** slider: how much of the channel goes to the dub reverb, faded up and down. The levels belong to the desk, not the track: they carry on to the next track (and are saved).
- **Delay**: the dub delay's length (1/2, 1/4, 1/4•, 1/8, 1/8•, 1/16, None), separate from Track FX's.
- **Feedback** slider: how long the echoes hang around. It moves the delay plug-in's own feedback knob across its whole range, so the top end runs away on Classic Delay and Echomania. It is greyed out for a plug-in whose feedback Shuffler doesn't know (see [audio-engine.md, Delay plug-ins](audio-engine.md#delay-plug-ins)). Saved, and kept when the plug-in is changed. Until it's first moved, the plug-in keeps its own setting.

This is the traditional dub setup: mutes on each channel, and two shared effects (a delay and a reverb) fed from per-channel sends, so there are only two plug-ins however many channels send to them. Both dub buses have the bass cut, like the sampler and Track FX.

Nothing is recorded. It's a live performance tool for now (see [Saving switch points](#saving-switch-points-later)).

## Files

### Naming

Stems are found by **artist and title**, the same way Shuffler identifies tracks everywhere else (tracks with the same artist and title are kept as the same audio):

```
<StemsFolder>\<Artist>\<Title> [Vocals].flac
<StemsFolder>\<Artist>\<Title> [Instrumental].flac
<StemsFolder>\<Artist>\<Title> [Drums].flac          (split tracks)
<StemsFolder>\<Artist>\<Title> [Bass].flac
<StemsFolder>\<Artist>\<Title> [Other].flac
```

For example `C:\Users\jason\OneDrive\Music\Stems\Roslyn Sweat & The Paragons\Blackbird [Vocals].flac`.

- Characters that aren't allowed in file names are replaced in the artist and title the same way everywhere (one helper, used both for looking up and for writing).
- Stems are made for a few chosen tracks, not the whole library. A track has stems if its **vocals and instrumental** are there, and is **split** if its **drums, bass and other** are there too. A track with only some of the three plays as vocals and music, and says which is missing.
- Drums, bass and other are made from the instrumental, and other is the instrumental minus the drums and bass, so the three add up to the instrumental exactly (to 16-bit rounding: 74–81 dB in the tests). That's what lets playback switch between the instrumental stem and the three without a change in sound.

### Checking a stem

When stems are loaded, each stem used (all five for a split track, otherwise vocals and instrumental) must be the original's length in samples (as BASS decodes them), and at its sample rate. If either differs, the track is treated as having no stems and the Stems panel says why. That's the only check. A stem made from a different master would pass it but sound wrong, and that is up to the user.

### FLAC needs the bassflac plug-in

Stems are stored as 16-bit FLAC (about 30 MB per minute for vocals and instrumental, about twice that split). BASS has no FLAC decoder of its own. Without the `bassflac` plug-in it falls back to Windows Media Foundation, which in testing reported the Blackbird stems as **18,816 frames (0.43 s) shorter** than they are (ffprobe gives the same length as the WAVs). So the x86 `bassflac.dll` is in `Components\Bass.Net` (copied to the build output like the other BASS DLLs), and step 1 loads it with `BASS_PluginLoad` when the engine starts. The length check above catches it if the plug-in is missing.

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
                      + Σ stem × gain                     high-pass)        mixing; track FX send)
                      (sends: Σ stem × send level ──► dub delay / dub reverb, see Dub sends)
```

- **One DSP per track, `StemSet`** (`Halloumi.BassEngine/Stems/StemSet.cs`). It's set on the track's file decode stream (`AudioStream.SourceChannelId`) when the track's audio is loaded (`TrackLoader.LoadTrackAudioData`), if its stems are in the library and are exactly its length. It's removed before the audio is freed. A track whose stems are missing or wrong plays as normal, and `Track.StemStatus` says why.
- **Following the original.** For each block the DSP works out the block's position from the decode stream. If that isn't where the stems left off (a seek, a fade-in or fade-out loop, the skip section, a jump to an odd byte), it seeks the stems there first. No caller of `SetPosition` needs to know about stems, and play, pause and stop need nothing either.
- **Everything after the DSP applies to the stems too:** tempo (the time-stretch runs on the mix), replay gain, the fade-out high-pass, fades and manual mixing (the track's volume), power down, and the track FX send. So none of those need dub mode to drop back to Full.
- **Idle with everything on.** When every channel is on, nothing is sent and the ramps have finished, the DSP returns straight away and doesn't read the stems. It re-seeks them the next time they're needed. A stem is only read while it's heard, sent or ramping.
- **Ramps.** Which channels are on, and which delay sends are open, are bit masks written by the UI and read by the DSP; the reverb levels are single floats (no locks on the mixer thread). Gains move linearly over 50 ms of audio (`StemSet.RampSeconds`), applied per sample. The stems add up to the original (closely) and the split stems to the instrumental (exactly), so a linear crossfade (not equal-power) keeps the level steady.
- **Latency.** The decode stream is read in 46 ms blocks, so a switch is heard within about 46 ms plus the output buffer (200 ms by default; the **Output Buffer** setting), much like the track FX send. With the 200 ms buffer and the old 200 ms fade, the switch felt slow; the fade is now 50 ms, and a smaller buffer cuts the rest (and pause's delay).

Why not separate mixer channels, as first planned: two streams started on a mixer by separate calls can land a mixer block apart, and keeping them in step through every seek, loop, pause and tempo change would need code in all of those places. Mixing inside the track's own audio makes all of that automatic.

### Which stream plays

| Channels on | Plays |
|---|---|
| All | the original |
| Split track, all but the vocals | the instrumental stem |
| Anything else | each channel that's on, from its own stem |

So the original plays until a channel is dropped out, and dropping just the vocals of a split track still plays the instrumental (as before the split). Sends don't change what plays: a throw or push with everything on leaves the dry sound the original, because the send reads its stem separately. (Demucs stems summed back together are close to the original but not identical, so playing them only when a mute needs them keeps the sound unchanged otherwise.)

### Only the current track, never in its fade-out

`StemPlayer` (`Halloumi.BassEngine/BassPlayer/StemPlayer.cs`, behind `BassPlayer`):

- A channel can only be dropped out, thrown or pushed on the current track, from when it becomes current (its pre-fade-in, fade-in and fade-in loops included) until its fade-out starts (`CanSwitch`). Bringing a channel back always works. The stems are mixed into the track's own audio, so the fade-in's volume, loops and pre-fade-in apply to them.
- When the current track changes (a transition starts, or a track is queued with nothing playing), every other track gets all its channels back and its sends cut: the outgoing track's fade-out always plays the original. The new current track keeps its channels, so a button pressed as its fade-in starts isn't undone by the reset, which arrives a moment after the transition starts. It gets the dub sends and the desk's reverb levels. Stems in the outgoing track's fade-out are a separate, later piece of work.
- Every loaded track with stems has its `StemSet` (the next track's is ready before its fade-in), but only the current track's is ever switched, and only one track at a time writes to the dub sends.
- `ReloadStems` re-opens a loaded track's stems after they're created or split, so new stems work without reloading the track.

API: `BassPlayer.CurrentTrackHasStems`, `CurrentTrackStemStatus`, `CanSwitchStems`, `GetStemChannels`, `SetStemChannelOn`, `StartStemSend` / `EndStemSend`, `GetStemReverbLevel` / `SetStemReverbLevel`, `DubDelayNotes`, `ReloadStems`, `OnStemsChanged`. Through `ShufflerApplication`: `GetStemPlayback()` (a `StemPlaybackState` with a `StemChannelState` per channel), `SetStemChannelOn`, `StartStemSend` / `EndStemSend`, `SetStemReverbLevel` (saved), `GetDubDelayNotes` / `SetDubDelayNotes`. What each channel can do is in `DubChannel` (`Halloumi.BassEngine/Stems/DubChannel.cs`).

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

## Dub sends (steps 3 and 6, built)

Step 3 built a vocal send: one VST, fed by the vocals while Vocal FX was held. Step 6 widened it into two shared buses, the **dub delay** (the old vocal send's VST slot and delay length) and the **dub reverb**, each fed by any channel's send. What's below about lining the send up with the dry track holds for both.

### What a throw did (step 3; the Throw buttons now do the same per channel)

| | While Vocal FX is held | When it's let go |
|---|---|---|
| Pressed in **Full** | Full + the vocals into the vocal VST | **Instrumental**; the send closes and the echoes ring out |
| Pressed in **Instrumental** | switches to **Full** + the vocals into the vocal VST | back to **Instrumental**; the send closes and the echoes ring out |

- The Full / Instrumental switch takes 20 ms during a throw (`StemSet.ThrowRampSeconds`), against 50 ms for the buttons, and the send opens and closes in 15 ms (`SendRampSeconds`). Quick, but no clicks.
- Like Instrumental: the current track only, its fade-in included, until its fade-out starts. If the fade-out starts while Vocal FX is held, the send closes, the track plays Full (the fade-out plays the original), and letting go does nothing.
- The send is taken before the track's volume. During the fade-in the echoes come in at full level while the dry track fades in.
- Only for tracks at 44.1 kHz, the track mixer's rate (see below). Otherwise the throw is refused.
- No triggers are recorded.

### How the stems reach the sends

```
track's file stream ── StemSet DSP ──► (reverse, tempo) ──► TrackMixer ──► splitter ──► speakers   (dry)
                          │ Σ stem × delay send, by track frame          │ DSP: each block made
                          ▼                                              ▼
                       DelaySend: ring by track frame ──────────► queue (in mixer order) ──► send stream
                                                                                    ──► DubDelayMixer (delay VST, bass cut) ──► speakers
                          │ Σ stem × reverb send (the same, again)
                          ▼
                       ReverbSend ──► ... ──► DubReverbMixer (reverb VST, bass cut) ──► speakers
```

The track is decoded ahead of what is heard, so what's sent can't go straight from the `StemSet` DSP to the send: it would arrive early, by a varying amount. Each `StemSend` (`Halloumi.BassEngine/Stems/StemSend.cs`, the vocal send's `VocalSend` renamed) lines it up in two steps (the text below says "vocals"; it's the same for every stem sent):

1. The `StemSet` DSP writes the vocals (× the send level, ramping) into a ring indexed by track frame.
2. A DSP on `TrackMixer` runs each time the track mixer makes a block. The track has just been read for that block, so its position says which track frames are in it. The vocals for exactly those frames (or silence) are queued for the send stream.

So the queue fills when the dry track's output buffer (the splitter) fills, by the same amount, and both are emptied by the speaker output at the same rate. The send lines up with the dry track by construction:

- **Pauses.** When nothing is playing the track mixer makes no blocks, the dry buffer stands still, and so does the queue: the send stream stalls, like the dry track. While the track plays, a closed send queues silence, so the effect's tail rings out.
- **Never busy when idle.** The send stream must stall rather than play silence when the queue is empty. A source that is always busy keeps the speaker output processing with nothing playing, which runs the WinAmp DSP plug-in (e.g. iZotope Ozone) all the time. That plug-in waits on the UI thread, so loading a VST on the speaker output at start-up deadlocked: Shuffler hung on load with the first deploy of step 3.
- **Jumps** (seeks, fade loops) are followed, because each block's frames come from the track's position. Frames that have been queued are never queued again, so a jump back (a fade loop) after a send has closed hears silence, not the old send. (Before step 6 the ring kept them, and a loop back into a throw could replay it.)
- **Sample rate.** A block holds exactly that many track frames only when the track mixer doesn't resample the track, hence 44.1 kHz only.

A first version read the ring at "where the dry track is now", worked out from the track's stream position. That landed 23–46 ms early, by a different amount on each throw, because the stream position jumps ahead in chunks as the mixer reads it. The queue replaced it.

### The send itself

- `MixingDesk.DubDelayMixer` and `DubReverbMixer`: their own mixers at 100%, into the speakers like `TrackSendFxMixer`, each with the bass cut (`CutBass`, as the sampler and the track FX send have). The vocal send had no bass cut.
- One VST slot each (`PluginChannel.DubDelay`, `PluginChannel.DubReverb`), chosen in **Plugin Settings** as **Dub Delay VST Effect** and **Dub Reverb VST Effect** and saved like the others (`VocalSendVstPlugin` / `VocalSendVstPluginParameters`, keeping the vocal send's setting names, and `DubReverbVstPlugin` / `DubReverbVstPluginParameters`; Export and Import include both). The reverb has its own **Dub Reverb Gain (dB)** row under it (0–24, `DubReverbGain`): a boost on `DubReverbMixer`'s output after the plug-in (`MixerChannel.Gain`, a BASS volume FX), since a reverb at 100% wet comes out far below the dry track and the mixer's own volume can't go over 100%.
- Set both VSTs to output only the effect (100% wet), or a channel is doubled while it's sent.
- The delay length is synced to the BPM like Track FX's (`SetPluginBpm`, re-synced at each throw or push), using the dub delay's own length (`VocalSendDelayNotes`, saved). The reverb isn't synced.
- Reverb send levels: `DubReverbVocals`, `DubReverbDrums`, `DubReverbOther` (0–100, saved when a slider is let go). As with Track FX, that only works for the delays Shuffler has presets for (Classic Delay, Bionic Supa Delay, Outerspace; Tape Delay doesn't listen to the host, see [audio-engine.md, Delay plug-ins](audio-engine.md#delay-plug-ins)). Other plug-ins keep their own timing. None bypasses the plug-in.
- The 32-bit build loads only 32-bit VSTs, and the 64-bit build only 64-bit ones (or jBridge `.64.dll` wrappers). See [64-bit.md](64-bit.md).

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

## Controls (steps 4 and 6, built)

`Controls/StemsControl.cs`: a **Stems** strip at the top of the Samples side of the **Mixer** view, above the sampler. Mouse only, no keyboard shortcuts. One row per dub channel:

- the **channel button** (Vocals, Drums, Bass, Other; or Vocals, Music), lit while the channel plays: click to drop it out or bring it back;
- **Throw** (vocals, other) or **Push** (drums), lit while held;
- **Reverb**, a small slider for the channel's reverb send (vocals, drums, other).

Under the rows: **Delay** (1/2, 1/4, 1/4•, 1/8, 1/8•, 1/16, None), **Feedback** (a slider) and a status line: which stems the track has, *Not during the fade-out.*, *Sending vocals to the delay.*, or why the track has no stems (e.g. the length check). A track with two stems shows two rows. With no stems the four rows are shown greyed out.

Dropping out, throws and pushes work from the start of the current track's fade-in. They're greyed out only if the current track has played past its fade-out start (nothing queued to mix into); bringing a channel back always works. While a send is held, the other sends are greyed out (one at a time with the mouse), and so is that channel's button. The strip polls `ShufflerApplication.GetStemPlayback()` four times a second.

**Settings.** **Stems Folder** (`StemsFolder`) on the settings screen. Empty means no stems.

**Edit Shuffler Details** shows whether the track's stems were found. Stems are created from the library's and the playlist's track right-click menus.

**Stems column.** The library and the playlist have a **Stems** column: blank for no stems, **Instrumental** for vocals and instrumental, **Split** when drums, bass and other are there too (`ShufflerApplication.GetStemsDescription` → `StemLibrary.GetKind`). It only checks which stem files are there, so it's quick enough for a list; a stem of the wrong length still shows (Edit Shuffler Details says why it can't be used). Each row is looked up the first time it's shown, and again after Create Stems makes or splits stems (`ShufflerApplication.OnStemsChanged`).

**MIDI** (`BassPlayerMidiMapper`, mapped in `MidiMapping.json` like the other commands):

| Command | Press | Release |
|---|---|---|
| `VocalThrow` | the vocals to the dub delay (on, if dropped out) | the send closes, the vocals drop out |
| `OtherThrow` | the same for other | the same |
| `DrumPush` | the drums to the dub delay | the send closes; the drums play on |
| `ToggleVocals` (or `ToggleInstrumental`, its old name), `ToggleDrums`, `ToggleBass`, `ToggleOther` | the channel out ⇄ in (50 ms) | nothing |

`DubDelayVstPlugin` (or `VocalSendVstPlugin`, its old name) and `DubReverbVstPlugin` can be used under `VstCommands`, so knobs drive the effects' parameters (the delay's feedback, for runaway echo). MIDI for the reverb send sliders is for later. A command whose control isn't in `Controls` is ignored. The nanoKONTROL's scene 1 buttons are all in use, so mapping these means choosing controls to give up, or a scene of their own.

## Creating stems (step 5, built)

**Create Stems...** splits tracks into vocals and instrumental, or into vocals, drums, bass and other, from the library's and the playlist's track right-click menus (all the selected tracks). It opens `Forms/FrmCreateStems.cs`, a window showing the track it's on ("Track 2 of 5"), how long it has taken, and **Stop**. It isn't modal, so you can keep DJing while it works (the separator runs at below-normal priority, but it works the GPU hard, so audio can still glitch). Only one runs at a time, so two separations never share the GPU. While it's open, the library and playlist menus show **Add to Create Stems** instead, which adds the selected tracks to the open window (`FrmCreateStems.CanCreateStems`). If it's still on the setup step, they're added to the list. If it's working, they go on the end of the queue and use the settings chosen at Start. If it has finished and is showing failures, it starts again on the new tracks. Tracks already waiting aren't added twice. It's greyed out while the window is stopping and while an export is open. **Export Stems...** stays greyed out while any window is open (`FrmCreateStems.IsRunning` / `RunningChanged`), and Edit Shuffler Details refreshes its stems line when one closes. Stems are made at home, not live (the live machine has no GPU; the stems folder is copied over with the library).

- **The setup step** offers the model (General, Rock or Metal), the stems (*Vocals and instrumental*, or *Vocals, drums, bass and other*), and, for tracks that already have stems, *Skip existing* or *Replace existing*. With drums, bass and other chosen, keeping becomes *Skip existing, only adding drums, bass and other where missing*: a track with vocals and instrumental keeps them and only has its instrumental split. The model and the split choice are remembered (`StemPreset`, `SplitStems`).
- Making a track's stems again without splitting deletes any drums, bass and other it had: they were made from the old instrumental and wouldn't add up to the new one.
- **Stop** (or closing the window) kills the separator and saves nothing for that track. Tracks already finished keep their stems.
- **Failures** are listed together at the end, with the separator's log path (`%TEMP%\Halloumi.Shuffler.StemSeparator.log`).
- Stems are never switched off per track and nothing is stored in the track's details. A machine without the stem files (or with no Stems Folder set) just shows "No stems." on the Stems strip.

How a track is done (`Halloumi.BassEngine/Stems/StemSeparator.cs`, through `ShufflerApplication.CreateStemsAsync`):

1. BASS decodes the track with the playback flags to a 32-bit float WAV in the temp folder, so the stems line up from sample 0.
2. `Separator/separate_stems.py` (copied next to the exe) runs, at below-normal priority, in **TalentScout's separator environment**: `%LOCALAPPDATA%\TalentScout\separator`, with Python, audio-separator, CUDA torch, the models and ffmpeg, made by TalentScout's `tools\setup-separator.ps1`. There's no Shuffler setting for it. If it's missing, Create Stems says so (`WhyStemsCantBeCreated`).
   - Model: BS-Roformer (`model_bs_roformer_ep_317_sdr_12.9755.ckpt`), with half precision (identical to −130 dB, faster) and the model's own overlap of 4. Overlap 2, TalentScout's original setting, was about twice as fast and differed by only −70 dB, but quality is preferred (2026-11-29; TalentScout now uses 4 too).
   - Presets (`StemPreset`, the same models as TalentScout's strategies):
     - **General**: BS-Roformer.
     - **Rock**: RiffForge (`mbr_inst_rifforge_meskvlla33`, a Mel-Band Roformer trained on metal; a custom UVR model registered from its YAML). It removes vocals cleanly, but the guitars dip where a shouted vocal was taken out: the model can't tell a shout from distorted guitar in the same frequencies (about 600–2500 Hz), so it gives the vocal some of the guitar.
     - **Metal**: RiffForge and unwa's Inst V1e (`melband_roformer_inst_v1e.ckpt`, a "fullness" instrumental model in audio-separator's list; it names its instrumental "other") both run on the track, and their instrumentals are blended by **Max Spec**: at each STFT bin (2048 / hop 512) the louder of the two. The vocals are the track minus the blend, so the two add up to the track exactly. It takes about twice as long as Rock.
   - Why Metal is a blend (tests, 2026-12-02): the dip at loud vocal entries, 600–1200 Hz, average / worst tenth: Slayer – Snuff −1.3 / −5.1 dB with RiffForge, −1.1 / −4.7 dB blended; Napalm Death – Back From The Dead −4.1 / −7.8 dB with RiffForge, −3.0 / −6.3 dB blended. By ear the blend was preferred to Inst V1e on its own. What didn't work: re-separating RiffForge's vocal stem (BS-Roformer, and htdemucs_6s's guitar stem, found nothing: −60 / −80 dB, as every model hears the lost guitar as voice); moving vocal-stem audio back into the instrumental's dips (fills them, but brings the words with it, even at half strength); turning the instrumental up in its own dips (barely helps: there's nothing left there to turn up).
   - The stems come back at the track's rate and length as float WAVs, scaled so vocals + instrumental match the track's level. audio-separator scales loud tracks down, and its normalisation can't be switched off.
   - Split: htdemucs_ft (Demucs v4, fine-tuned; in TalentScout's models folder) then runs on that instrumental, as TalentScout's *detailed* strategy does. Drums and bass are scaled to the instrumental's level, and other is the instrumental minus drums and bass, so the three add up to it exactly. The vocals Demucs finds in an instrumental are bleed; they end up in other.
   - Splitting existing stems (`StemSeparator.SplitStems`): the library's instrumental FLAC is decoded to a float WAV and only the Demucs stage runs. The vocals and instrumental are kept.
3. `StemImporter.Analyse` checks they line up: the same offset at both places, offset 0, and at least 20 dB match. BS-Roformer predicts each stem on its own, so vocals + instrumental can cancel the track by only about 40 dB (UVR's instrumental is the track minus the vocals: 70+ dB). A wrong or broken result is far below 20. Split: drums + bass + other must cancel the instrumental by at least 60 dB (they add up to it, so only rounding is left).
4. `StemImporter.Import` writes the FLACs (offset 0), and `ReloadStems` hooks them in if the track is loaded.

**Test (2026-11-29, RTX 3070):** Whole Lotta Love (4:24) took 120 s at overlap 4, 103 s of it the separation (60 s and 46 s at overlap 2). Offset 0, match 40.2 dB, level correction ×1.02. Against the UVR-made stems: instrumental 40 dB apart, vocals 29 dB. Stopped after 8 s: cancelled, no files.

**Tests (2026-11-30, RTX 3070, on copies in a temporary stems folder):**

| Run | Time | Drums + bass + other vs instrumental | Vocals + instrumental vs track |
|---|---|---|---|
| Split existing: Whole Lotta Love (4:24), its UVR-made vocals and instrumental | 116 s (Demucs 105 s) | offset 0, 81.1 dB | offset 0, 75.5 dB (unchanged) |
| Create, split: Blackbird (2:35) | 117 s (Roformer 66 s, Demucs 41 s) | offset 0, 74.3 dB | offset 0, 77.7 dB |

Split stems for Whole Lotta Love: drums 19.7 MB, bass 10.0 MB, other 17.4 MB, against 11.6 MB vocals and 21.0 MB instrumental.

## Exporting stems (built)

**Export Stems...** (library and playlist track menus, next to Create Stems) copies the selected tracks' stems out as WAVs, for use outside Shuffler (Ableton etc.):

- A folder dialog asks where (remembered as `ExportStemsFolder`). The files are `<Artist> - <Title> [Vocals].wav` and `[Instrumental].wav`, and `[Drums]`, `[Bass]`, `[Other]` for a split track, replacing files of the same name.
- It's the Create Stems window with an export folder, so it isn't modal and only one runs at a time. Tracks without stems are created first: the setup step asks for the model, and for tracks that have stems, *Use existing* (default) or *Make them again*. The setup step is shown even when every track has stems, so they can be made again with another model (e.g. Metal) before exporting. *Export:* *All stems* or *Without the vocals* (for instrumental versions: the vocals are still made, just not exported), remembered as `ExportStemsWithoutVocals`. Each track is exported once its stems are made. When it's done, the folder opens in Explorer.
- If stems can't be created on this machine, tracks without them are left out (it asks first), or it says why if none have any.
- `StemExporter` (`Halloumi.BassEngine/Stems/`, through `ShufflerApplication.ExportStemsAsync`) decodes each library FLAC as 16-bit and writes it with `WavWriter` (the same writer the separator uses for its input). The library's stems are 16-bit and lined up with the track, so the WAVs are an exact copy: 16-bit, the track's rate and length, lined up with the original from sample 0. Each file is written to a temporary name and swapped in.

**Test (2026-11-29):** Can I Kick It: both WAVs identical, sample for sample, to the FLACs, and exactly the track's length (11,172,719 frames at 44.1 kHz). 0.4 s for the pair.

## Saving switch points (later)

Not in this version. When it comes, it fits the existing automation (`AutomationPlayer`, `TriggerRecorder`, `Halloumi.Shuffler.AutomationAttributes.xml`), which already records track FX sends and sample triggers: channel mutes, sends and reverb levels would be more trigger types. To keep that easy, all dub state goes through `StemPlayer` (`SetChannelOn`, `StartSend` / `EndSend`, `SetReverbLevel`), so recording means logging those calls.

## Dub channels (step 6, built)

The drums, bass and other stems come from Demucs run on the instrumental, so drums + bass + other = instrumental (see [Creating stems](#creating-stems-step-5-built)). Each is a channel with its own on/off, and the sends are per channel into two shared effects; the rules are in [What it does](#what-it-does) and [Which stream plays](#which-stream-plays).

Design choices:

- **Two shared effects, not one per channel.** That's how dub desks worked (one echo unit and one spring reverb on aux sends), it keeps the CPU and the plug-in settings down, and there's less to map to a small MIDI controller.
- **Throw vs push.** Vocals and other are thrown (the channel drops out on release, leaving the echoes); drums are pushed (they play on: a snare delay under a steady beat). Bass has no send: echoing bass muddies the mix, and the buses cut it anyway.
- **Reverb levels belong to the desk.** Mutes reset when the current track changes (the new track starts with every channel on), but reverb levels carry on, like a desk left as it was.
- **The original plays whenever it can** (see [Which stream plays](#which-stream-plays)).
- **Two-stem tracks keep working.** Some tracks will only ever have vocals and instrumental; they get two channels.

### Tests (2026-11-30)

**Mixing**, headless: Whole Lotta Love loaded as the engine loads it, with fake drums, bass and other made from its instrumental (×0.25, ×0.25, ×0.5, so every combination's expected output is known). A block 2:30 in, read through the `StemSet` DSP after each change:

| Channels | Expected | Difference |
|---|---|---|
| Two stems: all on / vocals off / music off / both off / all on again | original / instrumental / vocals / silence / original | 0 (bit-identical) each |
| Split: all on | original | 0 |
| Vocals off | the instrumental stem | 0 |
| Vocals and drums off | bass + other | 0 |
| Only drums | drums | 0 |
| Drums off | vocals + bass + other | 0 |
| Everything off, then all on again | silence, then original | 0 |
| Bass stem deleted | plays as vocals and music, "Missing the Bass stem, so it isn't split." | — |

**Live**, a muted `BassPlayer`, from 2:30, listening to the two dub mixers:

- Nothing reaches either bus while nothing is sent.
- A vocal throw with the vocals dropped out brings them back and reaches the delay only; on release the vocals drop out.
- A drum push reaches the delay, and the drums are still playing after it. Bass can't be sent.
- A 50% drum reverb send reaches the reverb only, and setting it back to 0 closes it.
- A throw on other survives a pause and play, and other drops out when it's let go.
