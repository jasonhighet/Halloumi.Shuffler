"""Halloumi Shuffler stem separation (docs/stems.md, step 5).

Two stages, either or both, through the audio-separator package (the models TalentScout uses):

  1. vocals / instrumental: BS-Roformer (--preset general), RiffForge (--preset rock) or, for metal (--preset metal),
     RiffForge and unwa's Inst V1e blended (Max Spec: at each frequency and moment, the louder of the two
     instrumentals; the vocals are the input minus that). RiffForge alone lets the guitars dip under shouted vocals;
     Inst V1e keeps more of them, and the blend keeps RiffForge's clean vocal removal. See docs/stems.md;
  2. drums / bass / other: htdemucs_ft on the instrumental: the one stage 1 has just made or, without stage 1, the
     input itself (an instrumental stem already in the library: "split existing stems").

Shuffler runs it with the Python of TalentScout's separator environment (%LOCALAPPDATA%\\TalentScout\\separator,
made by TalentScout's tools\\setup-separator.ps1):

  python -I -u separate_stems.py --input track.wav --models <dir> [--bin <dir>] [--preset general|rock|metal]
      [--vocals v.wav --instrumental i.wav] [--drums d.wav --bass b.wav --other o.wav]

The input is decoded by BASS (32-bit float WAV), so the stems line up with it from the first sample. Every output is a
32-bit float WAV at the input's sample rate and length:
  - vocals + instrumental are scaled to match the input's level (audio-separator scales loud tracks down);
  - drums and bass are scaled to match the instrumental, and other is the instrumental minus drums and bass, so
    drums + bass + other is exactly the instrumental. Shuffler switches between the instrumental and the three stems
    while playing, so they must add up. (The vocals Demucs finds in an instrumental are bleed; they end up in other.)
Progress and errors go to stderr; the exit code is 0 on success.
"""
import argparse
import logging
import os
import shutil
import sys
import tempfile
import time
import traceback

# model -> how to load it. Models with a "yaml" aren't in audio-separator's list: they're loaded from their YAML.
MODELS = {
    "bs_roformer": dict(file="model_bs_roformer_ep_317_sdr_12.9755.ckpt"),
    "rifforge": dict(file="mbr_inst_rifforge_meskvlla33.ckpt", yaml="mbr_inst_rifforge_meskvlla33_config.yaml",
                     name="RiffForge"),
    # in audio-separator's list (downloaded on first use); its instrumental stem is called "other"
    "unwa_inst_v1e": dict(file="melband_roformer_inst_v1e.ckpt"),
}
# preset -> the vocal models; more than one are blended (Max Spec)
PRESETS = {
    "general": ("bs_roformer",),
    "rock": ("rifforge",),
    "metal": ("rifforge", "unwa_inst_v1e"),
}
DEMUCS_MODEL = "htdemucs_ft.yaml"
MODEL_RATE = 44100

# as TalentScout: half precision (identical to -130 dB, faster); overlap 4, the model's own (2 was about twice as
# fast and differed by only -70 dB, but quality is preferred: stems are made at home, unhurried)
ROFORMER_PARAMS = dict(
    use_autocast=True,
    mdxc_params={"segment_size": 256, "override_model_segment_size": False, "batch_size": 1, "overlap": 4,
                 "pitch_shift": 0},
)

log = logging.getLogger("separate_stems")


def register_custom(separator, model_dir, spec):
    """audio-separator only loads models in its built-in list; a custom MDXC/Roformer model is described by its
    own YAML (copied from UVR's mdx_c_configs), so tell it where both files are instead of looking it up."""
    for name in (spec["file"], spec["yaml"]):
        if not os.path.exists(os.path.join(model_dir, name)):
            raise FileNotFoundError("%s is missing from %s - run tools\\setup-separator.ps1" % (name, model_dir))

    lookup = separator.download_model_files

    def download_model_files(model_filename):
        if model_filename == spec["file"]:
            return model_filename, "MDXC", spec["name"], os.path.join(model_dir, model_filename), spec["yaml"]
        return lookup(model_filename)

    separator.download_model_files = download_model_files


def resample(data, from_rate, to_rate):
    if from_rate == to_rate:
        return data
    import librosa

    return librosa.resample(data.T, orig_sr=from_rate, target_sr=to_rate, res_type="soxr_hq").T.astype("float32")


def fit_length(data, frames):
    import numpy as np

    if len(data) >= frames:
        return data[:frames]
    return np.pad(data, ((0, frames - len(data)), (0, 0)))


def make_separator(work_dir, model_dir, options):
    from audio_separator.separator import Separator

    return Separator(output_dir=work_dir, model_file_dir=model_dir, use_soundfile=True, normalization_threshold=1.0,
                     sample_rate=MODEL_RATE, log_level=logging.WARNING, **options)


def run_model(separator, work_dir, input_file, rate, frames, channels):
    """Separates one file; returns {stem name (lower case): float32 frames x channels} at the input's rate and
    length."""
    import numpy as np
    import soundfile as sf

    files = separator.separate(input_file)
    stems = {}
    for name in files:
        path = name if os.path.isabs(name) else os.path.join(work_dir, name)
        data, stem_rate = sf.read(path, dtype="float32", always_2d=True)
        os.remove(path)
        stem = os.path.basename(path).split("_(")[1].split(")")[0].lower()
        data = fit_length(resample(data, stem_rate, rate), frames)
        if data.shape[1] != channels:
            data = np.repeat(data[:, :1], channels, axis=1) if data.shape[1] == 1 else data[:, :channels]
        stems[stem] = data
    return stems


def max_spec(a, b, rate):
    """Max Spec ensemble (as UVR's): at each STFT bin, whichever of the two signals is louder."""
    import numpy as np
    from scipy import signal

    nfft, hop = 2048, 512
    _, _, sa = signal.stft(a.T, rate, nperseg=nfft, noverlap=nfft - hop)
    _, _, sb = signal.stft(b.T, rate, nperseg=nfft, noverlap=nfft - hop)
    _, out = signal.istft(np.where(np.abs(sa) >= np.abs(sb), sa, sb), rate, nperseg=nfft, noverlap=nfft - hop)
    return fit_length(out.T, len(a)).astype("float32")


def separate_vocals(work_dir, model_dir, kind, input_file, mix, rate):
    """Runs one vocal model; returns (vocals, instrumental) at the input's rate, length and level."""
    started = time.perf_counter()
    spec = MODELS[kind]
    separator = make_separator(work_dir, model_dir, ROFORMER_PARAMS)
    if "yaml" in spec:
        register_custom(separator, model_dir, spec)
    separator.load_model(spec["file"])
    log.info("model %s (%s) loaded in %.1fs", kind, spec["file"], time.perf_counter() - started)

    stems = run_model(separator, work_dir, input_file, rate, len(mix), mix.shape[1])
    del separator
    log.info("separated in %.1fs: %s", time.perf_counter() - started, ", ".join(sorted(stems)))
    if "instrumental" not in stems and "other" in stems:
        stems["instrumental"] = stems.pop("other")
    if "vocals" not in stems or "instrumental" not in stems:
        raise RuntimeError("%s gave %s, not vocals and instrumental" % (kind, ", ".join(sorted(stems))))

    # back to the input's level: the scale that makes vocals + instrumental closest to the input
    scale = best_scale([stems["vocals"], stems["instrumental"]], mix)
    log.info("level correction: x%.4f", scale)
    return stems["vocals"] * scale, stems["instrumental"] * scale


def best_scale(parts, target):
    """The scale that makes the sum of the parts closest to the target (least squares)."""
    import numpy as np

    total = sum(p.astype("float64") for p in parts)
    power = float(np.sum(total ** 2))
    return float(np.sum(total * target.astype("float64")) / power) if power > 0 else 1.0


def write(data, rate, target):
    import soundfile as sf

    tmp = target + ".tmp.wav"
    sf.write(tmp, data, rate, subtype="FLOAT", format="WAV")
    os.replace(tmp, target)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", required=True)
    parser.add_argument("--vocals")
    parser.add_argument("--instrumental")
    parser.add_argument("--drums")
    parser.add_argument("--bass")
    parser.add_argument("--other")
    parser.add_argument("--models", required=True, help="folder holding the model files")
    parser.add_argument("--bin", help="folder to add to PATH (holds ffmpeg.exe)")
    parser.add_argument("--preset", choices=sorted(PRESETS), default="general", help="vocal separation model preset")
    args = parser.parse_args()

    vocal_stage = bool(args.vocals or args.instrumental)
    demucs_stage = bool(args.drums or args.bass or args.other)
    if vocal_stage and not (args.vocals and args.instrumental):
        parser.error("--vocals and --instrumental go together")
    if demucs_stage and not (args.drums and args.bass and args.other):
        parser.error("--drums, --bass and --other go together")
    if not vocal_stage and not demucs_stage:
        parser.error("nothing to make")

    logging.basicConfig(stream=sys.stderr, level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if args.bin:
        os.environ["PATH"] = args.bin + os.pathsep + os.environ.get("PATH", "")

    work_dir = tempfile.mkdtemp(prefix="halloumi-stems-")
    try:
        import soundfile as sf

        started = time.perf_counter()
        mix, rate = sf.read(args.input, dtype="float32", always_2d=True)
        frames, channels = len(mix), mix.shape[1]
        log.info("input: %d frames at %d Hz, %d channels", frames, rate, channels)

        instrumental = mix  # without the vocal stage, the input is the instrumental
        if vocal_stage:
            kinds = PRESETS[args.preset]
            vocals, instrumental = separate_vocals(work_dir, args.models, kinds[0], args.input, mix, rate)
            for kind in kinds[1:]:
                _, other = separate_vocals(work_dir, args.models, kind, args.input, mix, rate)
                instrumental = max_spec(instrumental, other, rate)
                log.info("blended with %s (max spec)", kind)
            if len(kinds) > 1:
                vocals = mix - instrumental  # so the two add up to the input exactly
            write(vocals, rate, args.vocals)
            write(instrumental, rate, args.instrumental)

        if demucs_stage:
            demucs_input = args.input
            if vocal_stage:
                demucs_input = os.path.join(work_dir, "instrumental.wav")
                sf.write(demucs_input, instrumental, rate, subtype="FLOAT", format="WAV")

            separator = make_separator(work_dir, args.models, {})
            separator.load_model(DEMUCS_MODEL)
            log.info("model %s loaded", DEMUCS_MODEL)
            stems = run_model(separator, work_dir, demucs_input, rate, frames, channels)
            log.info("split in %.1fs: %s", time.perf_counter() - started, ", ".join(sorted(stems)))
            if "drums" not in stems or "bass" not in stems:
                raise RuntimeError("the model gave %s, not drums and bass" % ", ".join(sorted(stems)))

            # drums and bass at the instrumental's level; other is the rest, so the three add up to it exactly
            scale = best_scale(list(stems.values()), instrumental)
            log.info("level correction: x%.4f", scale)
            drums = stems["drums"] * scale
            bass = stems["bass"] * scale
            write(drums, rate, args.drums)
            write(bass, rate, args.bass)
            write(instrumental - drums - bass, rate, args.other)

        log.info("done in %.1fs", time.perf_counter() - started)
        return 0
    except Exception as ex:
        log.error("failed\n%s", traceback.format_exc())
        print("ERROR: %s: %s" % (type(ex).__name__, ex), file=sys.stderr)
        return 1
    finally:
        shutil.rmtree(work_dir, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
