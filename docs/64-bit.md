# 64-bit build

Shuffler builds as 32-bit (x86) and 64-bit (x64) from the same code. The 64-bit build is there to use 64-bit VST plug-ins, and later VST3 (which BASS_VST can't host: see "VST3" below).

## Building

```
deploy.bat        64-bit (the default), deployed to %LOCALAPPDATA%\Halloumi\Shuffler64
deploy.bat x86    32-bit, deployed to %LOCALAPPDATA%\Halloumi\Shuffler
```

Or `MSBuild.exe Halloumi.Shuffler.sln /p:Platform=x64 /p:Configuration=Release /m`. Output goes to `bin\x64\Release\net48`. Every project lists `win-x86;win-x64` as runtime identifiers, so one NuGet restore covers both (SQLite ships both `SQLite.Interop.dll`s).

## Native DLLs

| Folder | What |
|---|---|
| `Components\Bass.Net\` | `Bass.Net.dll` (managed, either platform) and the 32-bit native BASS DLLs |
| `Components\Bass.Net\x64\` | The 64-bit native BASS DLLs, from the un4seen packages' `x64` folders |

Each project's post-build step copies `Bass.Net\*.dll` for x86, and `Bass.Net.dll` plus `Bass.Net\x64\*.dll` for x64.

The 64-bit DLLs were downloaded from un4seen 2026-12-04 and have the same version numbers as the 32-bit ones: bass 2.4.18, bassmix 2.4.13, bass_fx 2.4, bassasio 1.4.3, bassenc 2.4.17, bassenc_flac 2.4.5, bassflac 2.4.6, bass_vst 2.4.1 (2019, its last release). There is no 64-bit `bass_wadsp` or `bass_winamp`.

## Differences in the 64-bit build

- **No WinAmp DSP.** WinAmp plug-ins and `bass_wadsp.dll` are 32-bit only. `PluginHelper.WinampSupported` is false, so no WinAmp plug-ins are listed or loaded, and the WinAmp plug-in folder in Settings is greyed out ("32-bit only").
- **A VST in the DSP row instead.** The Effects window's **Main Mixer DSP Effect** row lists VST plug-ins in the 64-bit build, for the main DSP slot (`VstPluginSlot.MainDsp`, Main index 2). It was added for Halloumi SoundSystem, the VST rebuild of the iZotope Ozone Free WinAmp DSP (its own repo, `E:\Github\Halloumi.SoundSystem`; see its docs/shuffler-integration.md). It runs last of the main output's plug-ins (priority 0, after Main Mixer VST Effect #1 and #2 at 1 and 2), where the WinAmp DSP was. It is saved as `MainMixerDspVstPlugin` and its parameters, and loaded only in the 64-bit build; the 32-bit build keeps its WinAmp row and never loads the slot.
- **Its own settings file**, `Halloumi.Shuffler.Settings.x64.xml` beside `Halloumi.Shuffler.Settings.xml`, so the two builds don't overwrite each other's plug-in choices (a 32-bit VST can't load in the 64-bit build, nor the other way round). Everything else in `%APPDATA%\Halloumi Shuffler` and the Shuffler folder (library, playlists, mix ratings, attributes) is shared.
  - On the first 64-bit run the file is copied from the 32-bit one (`Settings.UseX64Plugins`): the VST folder and each VST slot are pointed at the 64-bit copy where one is installed (the same file under `Program Files` instead of `Program Files (x86)`, or `Name.64.dll` beside either), and the WinAmp plug-in is dropped. A slot with no 64-bit copy keeps its old path and stays empty until another plug-in is picked. Each slot keeps its saved parameter values.
  - After that the two files are separate: a change in one build (volume, folders, output) doesn't reach the other.
- **jBridge plug-ins.** Some `.64.dll` files (Classic Delay, Classic Flanger, Bionic Supa Delay) are jBridge wrappers around the 32-bit plug-in. They name themselves `[jBridge]Classic Delay`. `VstParameterPresets` ignores the `[jBridge]` prefix and the `.64` file suffix, so the delays still get their BPM-synced time and feedback controls.

## VST host tempo on 64-bit

`VstHostTempo` answers a plug-in's `audioMasterGetTime` through BASS_VST's callback (BASS_VST itself always says 120 BPM). The callback is declared with 32-bit values on both platforms (`DWORD param1, DWORD param2`, returning `DWORD`), so on 64-bit:

- The `BASS_VST_AUDIO_MASTER_PARAM` pointer arrives split: `param1` is the low 32 bits, `param2` the high 32 bits (BASS_VST source, `bass_vst_impl.cpp`).
- The struct is `void* aeffect; long opcode; long index; long long value; void* ptr; float opt; long doDefault;`: `opcode` is at offset 8 and `doDefault` at 36 (at 4 and 24 on 32-bit).
- The answer, a pointer to the `VstTimeInfo` block, goes back cut to 32 bits. So the 64-bit build allocates that block below 4 GB with `VirtualAlloc` at the first free low address.

Tested 2026-12-04 by sending a click through Classic Delay (Sync on, a quarter note) on a decode stream: echoes every 428.5 ms at 140 BPM and 666.6 ms at 90 BPM in the 64-bit build, and 428.5 ms at 140 BPM in the 32-bit build (500 ms, BASS_VST's 120, with no callback).

## VST3

BASS_VST hosts VST2 only. VST3 would need a small native (C++) host DLL built from Steinberg's VST3 SDK (MIT licence since 3.8, October 2025), run from a BASS DSP the way `StemSet` and `LoopSet` are, behind one plug-in interface shared with the BASS_VST plug-ins. Not started.
