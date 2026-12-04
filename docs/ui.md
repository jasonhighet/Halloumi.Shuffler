# UI — Forms and Controls

The UI layer lives in `Halloumi.Shuffler/`. It is built with Windows Forms and styled with ComponentFactory.Krypton 4.3.2. All UI code references `ShufflerApplication` for any business logic or audio operations — it does not talk to `BassPlayer` or `Library` directly.

## Designing for the user

The user has dyspraxia, so the UI is designed to avoid fiddly actions:

- **Big buttons and menu items**, not small targets or gestures that need precision.
- **Right-click menu items that act at the red cursor** (like Set Fade-In Start, Set Bar Marker) rather than double-clicks or precise drags. A double-click near something draggable can move it by accident.
- **The mouse over the keyboard.** Keyboard shortcuts can exist, but they're never the main way to do something. Live DJing controls go on MIDI.
- Where something can be dragged, give it a menu alternative too.

---

## Main window — frmMain

`Halloumi.Shuffler/Forms/frmMain.cs`

The primary application window. It hosts all major child controls and provides the menu bar, system tray icon, and status bar.

### Child controls

| Control | Type | Purpose |
|---|---|---|
| `playlistControl` | `PlaylistControl` | Current playlist and track queue |
| `trackLibraryControl` | `TrackLibraryControl` | Browse and search the track library |
| `mixerControl` | `MixerControl` | Effects chain status and controls |
| `playerDetails` | `PlayerDetails` | Current track info and waveform |
| `shufflerController` | `ShufflerController` | Auto-playlist generation |

### Menu structure

**File**
- Open / Save playlists
- Play, Pause, Next, Previous
- Skip to End

**View**
- Toggle Library panel
- Toggle Mixer panel
- Toggle Playlist panel
- Toggle Visuals
- Toggle Track Details
- Toggle Player

**Plugins**
- WinAmp DSP configuration
- VST Plugin (Main) × 2
- VST Plugin (Sampler) × 2
- VST Plugin (Track)
- VST Plugin (Track FX) × 2

**Settings**
- Application preferences

**Shuffle After Shuffling**
- Toggle auto-reshuffle after metadata update

### System tray

When minimised to tray the context menu provides: Play, Pause, Next, Previous, Skip to End.

### Status bar

Three labels: `LibraryStatus`, `PlaylistStatus`, `PlayerStatus` — updated by child controls as state changes.

---

## Controls

All controls live in `Halloumi.Shuffler/Controls/`.

### ShufflerController

`Controls/ShufflerController.cs`

Manages automatic playlist generation. Watches `BassPlayer.OnEndFadeIn` and `OnSkipToEnd` events; when the remaining track count drops below `TracksRemainingThreshold` (default: 2) it triggers `FrmGeneratePlaylist`.

```
AutoGenerateEnabled          Toggle auto-generation on/off
TracksRemainingThreshold     Minimum tracks before auto-generating (default 2)
AutoGenerateNow()            Manually trigger generation
```

References `PlaylistControl` and `TrackLibraryControl` to pass context into the generation dialog.

### PlaylistControl

`Controls/PlaylistControl.cs`

Displays the current playlist and track queue. Lets the user reorder tracks, remove entries, and queue a specific track for immediate mixing. Fires `PlaylistChanged` when the list changes.

### TrackLibraryControl

`Controls/TrackLibraryControl.cs`

Browseable, filterable view of the track library. Supports filtering by genre, artist, album, BPM range, rank, and free-text search. Double-clicking or dragging a track sends it to the playlist.

When the Shuffler filter is **Yes**, the grid swaps Album and Track # for the Shuffler columns (start/end BPM, In/Out mix counts, Rank, Key) and a **Shuffled** column: the month Shuffler details were first saved (`yyyy-MM`). Click the header to sort by it.

### MixerControl / TrackMixerControl

`Controls/MixerControl.cs` / `Controls/TrackMixerControl.cs`

Shows the current state of the effects chain and mixer channels. `TrackMixerControl` handles the per-track mixing interface (volume, crossfade position).

`Controls/StemsControl.cs` is the **Stems** strip at the top of the Samples column, above the sampler: the current track's dub channels (Vocals, Drums, Bass, Other; or Vocals and Music), each with an on/off button, a **Throw** or **Push** to the dub delay, and a **Reverb** slider, plus the delay length and the delay's **Feedback** slider (`GetDubDelayFeedback()` / `SetDubDelayFeedback()`). Through `ShufflerApplication.GetStemPlayback()`, `SetStemChannelOn()`, `StartStemSend()` / `EndStemSend()` and `SetStemReverbLevel()`. See [stems.md](stems.md).

Under the feedback slider, **Find Loops...** opens the loop browser (`Forms/FrmFindLoops.cs`) for the current track, a separate window: searches CastingCouch's sample library for Perc (atonal) or Extra (in key) loops by genre, key, tempo and text, auditions one over the track as it plays (on the next bar, rendered onto its saved beat map, or a steady tempo from its fades when it has none), and puts loops into the track's four slots. **Loop Track** keeps the track going round while you look. See [loop-stems.md](loop-stems.md#the-loop-browser-step-3).

`Controls/MixOverviewControl.cs` is the waveform strip across the top of the Mixer view, above a draggable splitter. The top row is the current track. The bottom row holds the end of the previous track (under the current track's fade-in) and the next track (under its fade-out). Each is shown as heard, with the fade sections shaded. It gets its data from `ShufflerApplication.GetMixOverview()` and `GetWaveformPeaks()`. See [mixer-waveform.md](mixer-waveform.md).

### MixableTracks

`Controls/MixableTracks.cs`

Shows tracks that are compatible with the currently playing track based on `MixLibrary` ratings. Filtered by the `MixableRankFilterIndex` setting (minimum acceptable mix rank).

### PlayerDetails

`Controls/PlayerDetails.cs`

Displays current track metadata, a waveform view, and playback position. Updates in real time from `BassPlayer` events.

- **Play buttons:** Previous, Replay Mix, Play, Pause, Skip to End, Next, and **Loop** (reads **Looping** while on: the current track goes round from its fade-out to its fade-in instead of mixing; see [workflows.md](workflows.md#looping-the-current-track)).
- **Rank buttons:** **EX**, **VG**, **GD**, **OK**, **NO** rate the mix from the previous track into the current one (Excellent, Very Good, Good, Bearable, Forbidden); the one set is lit. With Options → Skip After Rating Mix on, rating skips to the fade-out.

### TrackDetails

`Controls/TrackDetails.cs`

Shows extended metadata for the selected track: BPM, key, rank, fade point offsets, loop counts, etc. Read from extended attributes.

### SamplerControl / SampleLibraryControl

`Controls/SamplerControl.cs` / `Controls/SampleLibraryControl.cs`

`SamplerControl` exposes buttons to trigger loaded samples. `SampleLibraryControl` lets the user browse the loop and sample libraries and assign samples to tracks.

### SamplePlayer

`Controls/SamplePlayer.cs`

A single sample trigger UI element — shows sample name and play/stop state.

### TrackWave

`Controls/TrackWave.cs`

Waveform editor for a track. Used by `frmShufflerDetails` (Shuffler mode: fade-in, fade-out, skip and pre-fade-in) and `frmEditTrackSamples` (Sampler mode: the current sample and its offset).

**View and sections are separate.** The view is what is on screen (`ZoomStart` → `ZoomEnd`). A section is a fade-in, fade-out, skip section or sample. One section can be the *active* section: it is drawn brighter and named after "Loop:" under the waveform.

- Play always starts from the red cursor.
- If the cursor is inside the active section (or on its end), Play loops that section whatever the view shows, and the loop follows the section while it is edited (no restart).
- Otherwise Play loops the view from the cursor, or plays on to the end of the track if the cursor is off screen. The section stays active, so S / E and the other section keys still edit it, but editing it doesn't move playback.
- The forms' "Update" buttons still copy the view into a section.

A section becomes active when you click its coloured band, drag one of its edges, use a Set/Move command on it, press I / O / K, or zoom exactly to it (the forms' Zoom buttons). Shift+click, dragging out a range, and the Zoom In / Zoom Out / Zoom Full / < / > buttons make the view the loop again.

**What is drawn**

| Element | Meaning |
|---|---|
| Ruler | Time, plus light-blue ticks for the beats detected in the audio (shown when zoomed in to 45 seconds or less and the beat is clear) |
| Coloured band and tint | A section: green fade-in, orange fade-out, grey skip, purple sample. The band shows the length in beats and the tempo that length implies |
| White lines inside a fade section or sample | Beat grid anchored on the section start at the section's own tempo, so the last line is the section end. Bar lines are brighter. If the drum hits sit on the lines, the section is on the beat |
| Faint lines outside the sections | Bar lines of the active section's grid, carried on across the track (every fourth bar brighter) |
| Red line | Cursor: the last place clicked. Set/Move commands act on it |
| White line with a flag | Playhead |

**Mouse**

| Action | Result |
|---|---|
| Click | Move the cursor |
| Drag a section edge | Move that edge only |
| Drag a section's band | Move the whole section, keeping its length |
| Click a section's band | Make it the active section |
| Drag on empty waveform | Zoom to the range dragged (same as click then Shift+click) |
| Wheel / Shift+wheel / middle-drag | Zoom around the pointer / scroll / pan |
| Click a numbered box | Move the fade-in / fade-out to that suggestion |
| Right-click | Set and Move commands at the cursor, Halve / Double / Move the section, Snap to Beat, Suggest Fade Sections |
| Half / Double / ◀ Move / Move ▶ buttons | Same as `[` / `]` / `,` / `.` below: act on the section the red cursor is in (which becomes the selected one), or the selected section if the cursor isn't in one, keeping its start (Half, Double) or its length (Move) |

**Keyboard** (handled by `HandleKey`, called from the forms' `ProcessCmdKey` when the focus is not on a text box, drop-down, list or tick box; clicking the waveform takes the focus)

| Key | Action |
|---|---|
| Space | Play / stop |
| I / O / K | Select and show the fade-in / fade-out / skip section (Shuffler mode) |
| S / E | Set the active section's start / end at the cursor (the playhead while playing) |
| [ / ] | Halve / double the length of the section the cursor is in (otherwise the active section) |
| , / . | Move the section the cursor is in (otherwise the active section) back / forward by its own length |
| Z | Show the active section with room to drag its edges |
| Down / Up | Move the fade-in (or the fade-out, if it is the active section) to its next / previous suggestion |
| 1 - 5 | Move it to that suggestion |
| N | Snap to beat on / off |
| + / - | Zoom in / out |
| Ctrl+0 | Show the whole track |

**Snap to beat** ("Snap" button, N). The beats of the whole track are analysed in the background when it loads (`BeatAnalysis`, see [audio-engine.md](audio-engine.md)). With Snap on, the cursor, dragged starts and moved sections land on the nearest beat or half-beat of the audio, and dragged ends land a whole number of beats from the section start. Holding Ctrl reverses the setting for one action. Snapping does nothing until the analysis has finished, or where the beat is too weak to trust (free-time or loosely played music).

**Suggestions** (Shuffler mode). Once the beats have been analysed, five suggested positions for the fade-in (green) and five for the fade-out (orange) are shown as numbered boxes under the section bands; 1 is the best guess. Down / Up, the number keys, or a click on a box move the section there, select it and show it. A playing loop carries straight on at the new position, so the suggestions can be auditioned one after another without stopping. The text under the waveform says which suggestion the section is on. The fade-out suggestions follow from the fade-in, and are worked out again when it changes. How they are chosen, and how well they do, is in [fade-suggestions.md](fade-suggestions.md).

**Auto Fades** ("Auto Fades" button). Moves both fade sections to their first suggestion. A track with no saved attributes gets this automatically when the analysis finishes, unless the fades have been changed by then. Nothing is saved until OK is pressed on the form: suggestions are starting points to audition and adjust.

**Beat Map** ("Beat Map" button, Shuffler mode). Shows and edits the track's tempo map: a line per beat and bar over the waveform, worked out from **bar markers**. Right-click where a bar starts, Set Bar Marker (it goes at the red cursor, like Set Fade-In Start); drag a marker to move it (follows the Snap setting). Each section shows its bar count and BPM; right-click for Remove Bar Marker, One More / One Fewer Bar Here and Clear. The grid itself can't be dragged. **Click** plays a click on every beat while looping. The fade sections can't be dragged while it's on. Code in `Controls/TrackWave.BeatMap.cs`; see [loop-stems.md](loop-stems.md#editing-it-in-shuffler-details).

Loops are found in the mixer, not here: **Find Loops...** is on the Stems panel (see below). The bar markers set here are what they're rendered against.

### VolumeLevel

`Controls/VolumeLevel.cs`

Animated level meter driven by FFT data from `VolumeAnalyzer`.

### Slider

`Controls/Slider.cs`

Custom horizontal slider used for the manual mix crossfade control and other volume/position inputs.

---

## Dialogs

All dialogs live in `Halloumi.Shuffler/Forms/`.

### frmPluginSettings

`Forms/frmPluginSettings.cs`

Configure all plugin slots: select VST `.dll` files for each of the seven slots, configure the WinAmp DSP plugin, set delay notes for the FX send. Each VST list can be typed in to search just that list (name, or vendor folder under the VST folder): it drops down with the matches; click one or press Enter for the first, and leaving the list or Escape puts back the loaded plug-in. An **On** box at the end of each VST row switches that effect off without choosing (None): the plug-in stays chosen, loaded and configured, but is bypassed (not on the 32-bit WinAmp DSP row, which has no bypass). The dub reverb's gain has its own row at the bottom. **Config** opens the plug-in's own editor in a `VstPluginConfigForm` (`Halloumi.BassEngine/Plugins/`), sized to the windows the plug-in actually draws in it (not the size it reported on loading, which many plug-ins only know once the editor is open), and re-fitted when the plug-in resizes its editor. Changes are applied live to `BassPlayer` and persisted via `ShufflerApplication.SaveSettings()`.

### frmSettings

`Forms/frmSettings.cs` / `Forms/Settings.cs`

Application preferences. All settings are documented in [settings.md](settings.md).

### frmGeneratePlaylist

`Forms/frmGeneratePlaylist.cs`

Wizard for auto-generating a playlist. Uses `MixLibrary` ratings to find compatible track sequences. Options include minimum mix rank, BPM range constraints, genre filtering, and number of tracks.

### frmSampleLibrary

`Forms/frmSampleLibrary.cs`

Browse and manage loop and sample libraries. Assign samples to tracks. Preview samples through the monitor output.

### frmUpdateTrackDetails

`Forms/frmUpdateTrackDetails.cs`

Edit track metadata: artist, title, album, genre, BPM, rank, key. Changes are written back to MP3 ID3 tags and the library cache.

### FrmChooseValue

`Forms/FrmChooseValue.cs`

Small dialog that asks for one value from a list, with an optional check box. Used to rename or update an artist, album artist, album or genre (library screen), and to pick a title or the source audio for similar tracks (Update Similar Tracks). The caller sets `Text`, `Items`, `InitialText` and an `Apply` action that runs on OK.

### frmShufflerDetails

`Forms/frmShufflerDetails.cs`

Editor for a track's Shuffler details: fade-in / fade-out / skip / pre-fade-in sections (on a `TrackWave`), loop counts, track rank, track FX triggers and track samples. The "Calculate" buttons detect the tempo of the audio around the fade section (`TrackWave.DetectBpmAround`) and set the fade length to 16 beats at that tempo.

The button strip shows whether the track has stems (`ShufflerApplication.GetStemStatus`). Stems are created from the library's and the playlist's track right-click menus (`FrmCreateStems`). See [stems.md](stems.md).

### frmEditTrackSamples

`Forms/frmEditTrackSamples.cs`

Link specific samples to a track so they load automatically into the sampler when that track is queued.

### frmMonitorSettings

`Forms/frmMonitorSettings.cs`

Configure the monitor output device and volume (the "headphone cue" output, separate from the main speaker output).

### frmImportShufflerTracks

`Forms/frmImportShufflerTracks.cs`

Import extended attribute XML files from another Shuffler folder (e.g. when migrating a library).

### frmExportPlaylist

`Forms/frmExportPlaylist.cs`

Export the current playlist to a file (M3U or similar).

---

## Theming

All forms and controls use ComponentFactory.Krypton 4.3.2 for visual theming. The palette is set globally at startup. Standard WinForms controls are replaced with Krypton equivalents (e.g. `KryptonButton`, `KryptonListBox`) wherever possible.

---

## Form state persistence

Window sizes and positions are saved to `Settings.Default.FormStateSettings` as a serialised dictionary keyed by form type name. These are restored on next launch.

Dividers (the Mixer view's waveform and Samples dividers, the playlist's and library's Mixable Tracks panels, the library's Genre / Artist / Album columns and browsers' height) are remembered by `Controls/SplitterMemory.cs` in the `SplitterPositions` setting. Only a drag saves, and the saved position is put back whenever the divider changes size, because a split container stretches its panels in proportion when resized and the views are laid out at design size before the window opens full size.

---

## Design-time gotcha: BASSTimer in constructors

`BASSTimer` (from `Un4seen.Bass.Misc`) requires the native BASS DLL to be loaded. Visual Studio instantiates UserControls to render them in the designer — if `BASSTimer` is constructed unconditionally, the designer silently fails and shows a blank control.

**`DesignMode` is unreliable in constructors.** The `Control.DesignMode` property returns `false` inside a constructor because the control hasn't been sited yet. Use `LicenseManager.UsageMode` instead, which is set before the constructor runs:

```csharp
public MyControl()
{
    InitializeComponent();
    if (DesignMode || LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;

    _timer = new BASSTimer(100);
    _timer.Tick += Timer_Tick;
}
```

The combined check handles both the designer (via `LicenseManager`) and nested host scenarios (via `DesignMode`). Use this same combined form in event handlers and methods too — `DesignMode` works there, but the combined check is consistent and safe everywhere.

Field initialisers cannot use either check, so Bass.Net fields must be declared without an initialiser and assigned in the constructor after the guard.

**Affected controls (already fixed):** `PlayerDetails`, `TrackMixerControl`, `TrackWave`, `Slider`, `PlaylistControl`.
