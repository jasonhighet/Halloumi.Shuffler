# iZotope Ozone Free for Winamp — what it does

Research for building our own version of the old Winamp plug-in, so its sound works without a 32-bit Winamp DSP. Nothing is built yet.

## The plug-in

- `C:\Program Files (x86)\Winamp\Plugins\dsp_iZOzoneFree.dll`, dated 2001, "Ozone Free 1.0" (registry `HKCU\Software\iZotope\Ozone\Winamp2`).
- Its install folder `Plugins\OzoneFree\` holds the help file `iZOzone.chm` (it decompiles with `hh.exe -decompile`) and the presets in `iZOzone.cfg`. Everything below comes from those two files unless marked **inferred**.
- iZotope describes it as "models of vintage analog equipment": warmth, fullness, fidelity and depth. Ozone Free plays only its nine presets. The full version had the same engine, with about 30 adjustable controls and about 200 more presets.

## The three modules

### 1. Valve Equalizer (Ctrl+1)

A four-band parametric EQ. Each band has a frequency, a gain (±30 dB) and a width. The help says the width works like Q: 0.2–0.3 is wide, 1.5–2.5 is narrow, and 12 notches out hum. Any band can go anywhere from 20 Hz to 20 kHz. Nothing says that bands 1 and 4 are shelves. The hum presets put all four bands in a row as peaking notches.

Its selling point was a smooth EQ "reminiscent of classic valve equalizers" that avoids phase problems. The help doesn't say how it is built (minimum-phase biquads or something else).

### 2. Room Simulator (Ctrl+2)

| Control | Range in the help | Notes |
|---|---|---|
| Room Size | 0.1–0.8+ | Bigger room |
| Damping | 0.1 (tile, glass) – 1.0 (carpet) | Takes the highs out of the reflections |
| Dry/Wet Mix | 0–70 % | Stored as separate wet and dry levels |
| Room Width | 0–3.0 (1–3 sounds natural) | Moves the side walls apart |
| Speaker Widening | −1.0 … +1.0 | Negative brings headphone sound in front of you |
| Widening Cutoff | Hz, default 200 | Only frequencies above this are widened. Below 150 Hz spreads the bass |

iZotope says it is "not a 3D sound process". It adds a room's reflections and widens the stereo image without upsetting the phase.

**Inferred:** room size, damping, wet, dry and width are exactly Freeverb's controls. Freeverb is Jezar's public-domain reverb from 2000, and Ozone came out in 2001. The room is probably Freeverb or something very close to it, with the width range stretched to 0–3. Speaker widening is probably mid/side gain applied above a crossover at the cutoff.

### 3. Tube Amplifier (Ctrl+3)

Three effects, each can be switched off on its own:

- **Bass Compression:** a compressor on the low band only. The controls are Cutoff (Hz), Threshold (dB), Ratio (the help suggests 2–5) and Gain (dB). The Simple view has one Boost knob (0–22) that lowers the threshold and raises the gain together. The help calls it "turning up the bass when it's soft and down when it's loud". With a cutoff of 300–500 Hz it sounds warmer rather than just bassier.
- **Tube Limiting:** smooth limiting across the whole range. The controls are Threshold (default about −3 dB), Margin (how much the limited signal is turned back up; 0 dB means all the way) and Release ("lower is smoother, higher is punchier"). It's makeup-gain loudness: soft parts come up, loud parts are held back.
- **Tube Saturation:** distortion on the high frequencies only, for "sparkle", "air" and "presence". The controls are Cutoff (Hz; only frequencies above it are saturated), Amount (about 4.5 is subtle, sparkle shows by 7) and Mix (normally 100 %). Turned down to about 1 kHz it gets harsh. The help suggests it to "cut through club noise".

There are also input and output gain, and Invert L / Invert R / Mono / Swap. The help also mentions a phase meter.

## How the presets are stored

Each preset in `iZOzone.cfg` is a block of 32-bit floats, then a two-byte marker, then a length (the name's length plus one), then the name. The settings for each name come after it. The first block in the file has no name and is **probably Default**.

The order of the fields, worked out by comparing presets ("less bass" changes only bass gain and threshold, "less sparkle" only saturation amount, "without room sim" sets wet to 0):

| # | Field | Default |
|---|---|---|
| 1 | Input gain dB | 0 |
| 2 | Output gain dB | 0 |
| 3–6 | EQ frequencies, Hz | 20, 250, 1500, 20000 |
| 7–10 | EQ gains, dB | −30, 0, 0, −13.8 |
| 11–14 | EQ widths (Q) | 12, 0.3, 0.3, 0.8 |
| 15 | Bass compression cutoff, Hz | 126 |
| 16 | Bass compression gain, dB | 11.4 |
| 17 | Bass compression threshold, dB | −15.9 |
| 18 | Bass compression ratio | 4.5 |
| 19 | Limiter threshold, dB | −1.8 |
| 20 | *unknown; 20 in every preset* (maybe limiter attack) | 20 |
| 21 | Limiter margin, dB | −2.8 |
| 22 | Limiter release (probably ms) | 500 |
| 23 | Saturation cutoff, Hz | 2932 |
| 24 | Saturation amount | 7.1 |
| 25 | Saturation mix, % | 100 |
| 26 | Room size | 0.47 |
| 27 | Room damping | 0.73 |
| 28 | Room wet | 0.07 |
| 29 | Room dry | 0.93 |
| 30 | Room width | 2.19 |
| 31 | Speaker widening | 0.75 |
| 32 | Widening cutoff, Hz | 200 |

Read in plain terms, the default sound is:

- A narrow notch at 20 Hz (a subsonic cut).
- A broad −13.8 dB cut centred on 20 kHz, which tames the very top. The saturation then puts back "sparkle" with harmonics from about 3 kHz up.
- Strong bass compression below 126 Hz: about 16 dB of threshold made up with 11 dB of gain.
- Gentle limiting just below full scale.
- 7 % of a medium, fairly damped room.
- Strong widening above 200 Hz.

### The Ozone Free presets

| Preset | EQ (f / gain / Q) | Bass comp (cut / gain / thr / ratio) | Limiter (thr / margin / rel) | Saturation (cut / amt / mix) | Room (size / damp / wet / dry / width) | Widening (amt / cut) |
|---|---|---|---|---|---|---|
| Default (probably) | 20/−30/12, 250/0, 1500/0, 20k/−13.8/0.8 | 126 / 11.4 / −15.9 / 4.5 | −1.8 / −2.8 / 500 | 2932 / 7.1 / 100 | .47 / .73 / .07 / .93 / 2.19 | .75 / 200 |
| Default, less sparkle | same | 126 / 11.4 / −15.9 / 3.85 | −1.78 / −2.29 / 500 | 3415 / **2.8** / 100 | .47 / .74 / .07 / .93 / 2.19 | .75 / 200 |
| Default, less bass | same | 126 / **8.58 / −12.66** / 3.85 | −1.78 / −2.29 / 500 | 3415 / 7.12 / 100 | same | same |
| Subtle analog modeling | 60/0/.2, 626/−.07/.3, 1714/−3.35/1.52, 8081/−.95/.3 | 238 / 2.98 / −5.73 / 4.46 | −1.53 / −2.16 / 500 | 4381 / 3.94 / 100 | .45 / .81 / .05 / .65 / 1.96 | .58 / 702 |
| Extra wide sound | 20/−30/12, 269/−1.6, 2952/−1.38/.42, 20k/−18.6/.8 | 152 / 11.4 / −15.9 / 3.85 | −1.78 / −2.29 / 500 | 3415 / 7.5 / 100 | .57 / .62 / .08 / .62 / 3.0 | 1.0 / 28 |
| Warm and airy | 20/−30/12, 349/−1.82/.91, 2463/−1.6/.63, 20k/−.29/.8 | 205 / 8.39 / −15.9 / 3.24 | −1.78 / −2.29 / 500 | 9856 / 8.01 / 100 | .62 / .64 / .05 / .65 / 2.19 | .47 / 200 |
| For headphone listening | 21/−29.6/6.1, 89/+2.1/.47, 502/−2.0/.59, 15.4k/+2.8/.21 | 205 / 10.25 / −14.6 / 3.85 | −1.78 / −2.25 / 500 | 5831 / 8.26 / 100 | .47 / .5 / .07 / .63 / 2.42 | **−0.68** / 220 |

(The three "Free FX" presets, phone, next door and department store, are novelty effects and are left out.) All 219 presets, including the full version's genre and artist presets, decode the same way. The table extracted from them is a scratch file, not kept in the repo.

## What we still don't know

These are worth measuring, by playing test signals through the real plug-in in the current x86 build (BASS_WADSP loads it):

1. **Order of the modules.** Probably EQ → tube amp → room, but the help never says.
2. **EQ band shape:** peaking or shelf at the extreme frequencies, and what "Q" means exactly. Sweep a sine and compare the curve.
3. **Saturation curve:** play a sine above the cutoff at several amounts and read off which harmonics appear (even or odd) and how loud.
4. **Compressor and limiter timing:** attack and release, peak or RMS detection, soft or hard knee. Use tone bursts.
5. **Room:** check the impulse response against Freeverb with the same settings.
6. **Field 20** (always 20) and the cfg header (`01 6C 0F 00 5B 7A 73 00 …`).
7. **Whether the unnamed first block really is Default:** compare a recording of the plug-in's Default against that block rebuilt from these numbers.

## Which presets matter

The user mostly listens with **Default**, and sometimes **Default with less bass**. Match those two first. Everything else can wait.
