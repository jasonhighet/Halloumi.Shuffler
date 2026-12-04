# Settings Reference

Settings are managed by `Halloumi.Shuffler/Forms/Settings.cs` and persisted to `%APPDATA%\Halloumi Shuffler\Halloumi.Shuffler.Settings.xml` via Windows Forms `Settings.Default`.

They are loaded by `ShufflerApplication.LoadSettings()` and saved by `ShufflerApplication.SaveSettings()` (called on shutdown and after any settings dialog change).

---

## Folders

| Setting | Description |
|---|---|
| `LibraryFolder` | Root folder scanned for MP3 files |
| `ShufflerFolder` | Folder where per-track extended attribute `.xml` files are stored |
| `PlaylistFolder` | Default folder for saving and loading playlists |
| `WaPluginsFolder` | Folder browsed when selecting a WinAmp DSP plugin |
| `VstPluginsFolder` | Folder browsed when selecting a VST plugin `.dll` |
| `LoopLibraryFolder` | Folder containing `.wav` loop files for the loop library |
| `StemsFolder` | The stems library: `<Artist>\<Title> [Vocals].flac` etc. Empty means no stems. See [stems.md](stems.md) |
| `OutputBufferMilliseconds` | How much audio is queued ahead of the speakers (`BASS_CONFIG_BUFFER`), 50–1000 ms, default 200. Everything (pause, stems, sends, samples, MIDI) is heard this long after it happens. Lower responds sooner but can crackle on a busy machine; check with Help > Audio Diagnostics. Set per machine on the Settings screen (**Windows Buffer (ms)**); takes effect when Shuffler restarts. Only used for the Windows output |
| `AsioDriver` | The ASIO driver the main output plays through (such as "Focusrite USB ASIO"). Empty (**Output: Windows**) plays to the default Windows device. If the driver is missing at start-up, Shuffler plays to Windows and warns. Takes effect when Shuffler restarts. The monitor output is not affected. See [audio-engine.md](audio-engine.md#output-device-windows-or-asio) |
| `AsioFirstChannel` | The ASIO output pair: the left output, 0-based (0 = outputs 1 + 2). Settings screen: **ASIO Outputs** |
| `AsioBufferSamples` | The ASIO buffer size in samples, default 512 (about 12 ms). The nearest size the driver allows is used. Smaller responds sooner; bigger leaves more room before a click. Settings screen: **ASIO Buffer**; check with Help > Audio Diagnostics |
| `VocalSendVstPlugin` / `VocalSendVstPluginParameters` | The dub delay's VST plug-in and its settings (Plugin Settings). Named for the vocal send it was before the dub channels. See [stems.md](stems.md) |
| `VocalSendDelayNotes` | The dub delay's length in notes (0.25 = 1/4; 0 = bypassed), set on the Stems strip |
| `DubReverbVstPlugin` / `DubReverbVstPluginParameters` | The dub reverb's VST plug-in and its settings (Plugin Settings) |
| `DubReverbVocals` / `DubReverbDrums` / `DubReverbOther` | The reverb send levels on the Stems strip, 0–100. They belong to the desk: they carry on from track to track |
| `DubReverbGain` | The dub reverb's boost in dB after its plug-in, 0–24 (Plugin Settings, the **Dub Reverb Gain (dB)** row under **Dub Reverb VST Effect**). A reverb at 100% wet is much quieter than the dry track |
| `DisabledVstPluginSlots` | The VST slots switched off with their **On** box in Plugin Settings, by name (`Main 1,Sampler 2`, from `VstPluginSlot.ToString`). The plug-in stays chosen and loaded with its settings, but is bypassed |
| `DubDelayFeedback` | The dub delay's feedback on the Stems strip, 0–100 across its plug-in's feedback knob; -1 (the default) leaves the plug-in's own setting |
| `SplitStems` | Create Stems last split the stems into drums, bass and other too |
| `ExportPlaylistFolder` | Default destination when exporting playlists |
| `ExportStemsFolder` | The folder stems were last exported to as WAVs (Export Stems) |
| `ExportStemsWithoutVocals` | Export Stems leaves out the vocals (instrumental versions); default false |
| `KeyFinderFolder` | Path to the external key-detection tool |
| `AnalogXScratchFolder` | Path to the AnalogX Scratch effect |
| `ImportShufflerFilesFolder` | Source folder when importing extended attributes from another library |

---

## Plugin configuration

### WinAmp DSP

| Setting | Description |
|---|---|
| `WaPlugin` | File path of the active WinAmp DSP plugin (empty = none). 32-bit build only |
| `MainMixerDspVstPlugin` | 64-bit build only: the VST in the Main Mixer DSP Effect row, in the WinAmp DSP's place, run last on the main output (docs/64-bit.md) |
| `MainMixerDspVstPluginParameters` | Serialised parameter preset for it |

### Main mixer VST (2 slots)

| Setting | Description |
|---|---|
| `MainMixerVstPlugin` | Path to VST plugin for slot 1 |
| `MainMixerVstPlugin2` | Path to VST plugin for slot 2 |
| `MainMixerVstPluginParameters` | Serialised parameter preset for slot 1 |
| `MainMixerVstPlugin2Parameters` | Serialised parameter preset for slot 2 |

### Sampler VST (2 slots)

| Setting | Description |
|---|---|
| `SamplerVstPlugin` | Path to VST plugin for slot 1 |
| `SamplerVstPlugin2` | Path to VST plugin for slot 2 |
| `SamplerVstPluginParameters` | Serialised parameter preset for slot 1 |
| `SamplerVstPlugin2Parameters` | Serialised parameter preset for slot 2 |

### Track mixer VST (1 slot)

| Setting | Description |
|---|---|
| `TrackVstPlugin` | Path to VST plugin |
| `TrackVstPluginParameters` | Serialised parameter preset |

### Track FX send VST (2 slots)

| Setting | Description |
|---|---|
| `TrackFxvstPlugin` | Path to VST plugin for slot 1 |
| `TrackFxvstPlugin2` | Path to VST plugin for slot 2 |
| `TrackFxvstPluginParameters` | Serialised parameter preset for slot 1 |
| `TrackFxvstPlugin2Parameters` | Serialised parameter preset for slot 2 |

---

## Audio / output

| Setting | Type | Description |
|---|---|---|
| `Volume` | decimal 0–100 | Master output volume |
| `LoopVolume` | decimal 0–100 | Sampler / loop channel volume |
| `MonitorVolume` | decimal 0–100 | Monitor (headphone cue) output volume |
| `SamplerOutput` | enum | Which physical output the sampler routes to |
| `TrackOutput` | enum | Which physical output the tracks route to |
| `RawLoopOutput` | enum | Which physical output the raw loop routes to |

---

## Mixer / effects

| Setting | Type | Description |
|---|---|---|
| `CutSamplerBass` | bool | Apply high-pass filter on the sampler channel (removes bass frequencies) |
| `BypassSamplerEffect1` | bool | Bypass sampler VST slot 1 |
| `BypassSamplerEffect2` | bool | Bypass sampler VST slot 2 |
| `BypassTrackFxEffect1` | bool | Bypass track FX VST slot 1 |
| `BypassTrackFxEffect2` | bool | Bypass track FX VST slot 2 |
| `SamplerDelayNotes` | decimal | Sync delay before sampler activates (e.g. 0.25 = 1/4 note) |
| `TrackFxDelayNotes` | decimal | Sync delay before track FX send activates |

---

## Behaviour

| Setting | Type | Description |
|---|---|---|
| `LimitSongLength` | bool | Truncate tracks to 5 minutes maximum |
| `UpdateLibraryOnStartup` | bool | Rescan the MP3 folder on every launch |
| `EnableTrackFxAutomation` | bool | Auto-trigger FX sends at recorded positions |
| `EnableSampleAutomation` | bool | Auto-trigger samples at recorded positions |
| `ShuffleAfterShuffling` | bool | Re-shuffle playlist after extended attributes are updated |
| `Mono` | bool | Fold the speaker and headphone outputs down to mono (Options → Play In Mono) |
| `SkipAfterMix` | bool | Skip to the fade-out after rating a mix (Options → Skip After Rating Mix) |
| `SkipToFadeOutBeats` | int | How many beats before the fade-out every skip-to-end lands; default 1 (Options → Skip To End Goes To) |
| `UnrankedBpmVariance` | decimal | How far apart (percent) an unrated pair's BPMs can be to count as Unranked instead of Forbidden; default 5 (Options → Unranked BPM Range) |
| `MinimizeToTray` | bool | Minimise to system tray instead of taskbar |
| `ShufflerMode` | enum | Playlist generation strategy |

---

## UI state

| Setting | Type | Description |
|---|---|---|
| `ShowMixableTracks` | bool | Show the compatible-tracks panel |
| `VisualsShown` | bool | Show visualisation panel |
| `MixOverviewHidden` | bool | Hide the Mixer view's waveform strip (View > Mixer Waveform) |
| `SplitterPositions` | string | Where each divider was last dragged to, in pixels: `Name=position;…`. Names: `Mixer.Waveform`, `Mixer.Samples`, `Playlist.MixableTracks`, `Library.Columns`, `Library.GenreArtist`, `Library.Browsers`, `Library.MixableTracks`. A divider not listed sits at its default proportion. See `Controls/SplitterMemory.cs` |
| `AlbumArtShown` | bool | Show album art |
| `ShowTrackDetails` | bool | Show track detail panel |
| `ShowPlayer` | bool | Show the player controls panel |
| `MixableRankFilterIndex` | int | Selected minimum mix rank filter (0–5) |
| `MixableViewIndex` | int | Selected view in the mixable tracks panel |
| `FormStateSettings` | serialised dict | Window sizes and positions, keyed by form type name |

---

## Recent files

| Setting | Type | Description |
|---|---|---|
| `RecentFiles` | `StringCollection` | Recently opened playlist files (shown in File menu) |

---

## Where to find them in code

**Reading** — `ShufflerApplication.LoadSettings()` reads from `Settings.Default` and applies values to `BassPlayer` and other subsystems.

**Writing** — `ShufflerApplication.SaveSettings()` copies current subsystem state back to `Settings.Default` and calls `Settings.Default.Save()`.

**Dialog** — `frmSettings.cs` is the user-facing settings UI. Changes are applied immediately and `SaveSettings()` is called on close.

**Plugin dialog** — `frmPluginSettings.cs` handles all plugin-related settings. Each slot has a path field, a Load button, a Clear button, and (for VST) a Settings button to open the plugin's own GUI.
