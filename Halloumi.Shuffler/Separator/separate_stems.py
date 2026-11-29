"""Halloumi Shuffler stem separation (docs/stems.md, step 5).

Splits one track into vocals and instrumental with BS-Roformer, the vocal model TalentScout uses, through the
audio-separator package. Shuffler runs it with the Python of TalentScout's separator environment
(%LOCALAPPDATA%\\TalentScout\\separator, made by TalentScout's tools\\setup-separator.ps1):

  python -I -u separate_stems.py --input track.wav --vocals v.wav --instrumental i.wav --models <dir> [--bin <dir>] [--preset general|rock]

The input is the track as Shuffler plays it (decoded by BASS, 32-bit float WAV), so the stems line up with it from
the first sample. Both outputs are written as 32-bit float WAVs at the input's sample rate and length, and scaled so
vocals + instrumental match the input's level (audio-separator scales loud tracks down). Progress and errors go to
stderr; the exit code is 0 on success.
"""
import argparse
import logging
import os
import shutil
import sys
import tempfile
import time
import traceback

PRESETS = {
    "general": dict(file="model_bs_roformer_ep_317_sdr_12.9755.ckpt"),
    "rock": dict(file="mbr_inst_rifforge_meskvlla33.ckpt", yaml="mbr_inst_rifforge_meskvlla33_config.yaml",
                 name="RiffForge"),
}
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


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--input", required=True)
    parser.add_argument("--vocals", required=True)
    parser.add_argument("--instrumental", required=True)
    parser.add_argument("--models", required=True, help="folder holding the model files")
    parser.add_argument("--bin", help="folder to add to PATH (holds ffmpeg.exe)")
    parser.add_argument("--preset", choices=sorted(PRESETS), default="general", help="separation model preset")
    args = parser.parse_args()

    logging.basicConfig(stream=sys.stderr, level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    if args.bin:
        os.environ["PATH"] = args.bin + os.pathsep + os.environ.get("PATH", "")

    work_dir = tempfile.mkdtemp(prefix="halloumi-stems-")
    try:
        import numpy as np
        import soundfile as sf
        from audio_separator.separator import Separator

        started = time.perf_counter()
        mix, rate = sf.read(args.input, dtype="float32", always_2d=True)
        frames = len(mix)
        log.info("input: %d frames at %d Hz, %d channels", frames, rate, mix.shape[1])

        spec = PRESETS[args.preset]
        separator = Separator(output_dir=work_dir, model_file_dir=args.models, use_soundfile=True,
                              normalization_threshold=1.0, sample_rate=MODEL_RATE, log_level=logging.WARNING,
                              **ROFORMER_PARAMS)
        if "yaml" in spec:
            register_custom(separator, args.models, spec)
        separator.load_model(spec["file"])
        log.info("model %s (%s) loaded in %.1fs", args.preset, spec["file"], time.perf_counter() - started)

        files = separator.separate(args.input)
        stems = {}
        for name in files:
            path = name if os.path.isabs(name) else os.path.join(work_dir, name)
            data, stem_rate = sf.read(path, dtype="float32", always_2d=True)
            stem = os.path.basename(path).split("_(")[1].split(")")[0].lower()
            data = fit_length(resample(data, stem_rate, rate), frames)
            if data.shape[1] != mix.shape[1]:
                data = np.repeat(data[:, :1], mix.shape[1], axis=1) if data.shape[1] == 1 else data[:, :mix.shape[1]]
            stems[stem] = data
        log.info("separated in %.1fs: %s", time.perf_counter() - started, ", ".join(sorted(stems)))

        if "vocals" not in stems or "instrumental" not in stems:
            raise RuntimeError("the model gave %s, not vocals and instrumental" % ", ".join(sorted(stems)))

        # back to the input's level: the scale that makes vocals + instrumental closest to the input
        total = stems["vocals"] + stems["instrumental"]
        power = float(np.sum(total.astype("float64") ** 2))
        scale = float(np.sum(total.astype("float64") * mix.astype("float64")) / power) if power > 0 else 1.0
        log.info("level correction: x%.4f", scale)

        for stem, target in (("vocals", args.vocals), ("instrumental", args.instrumental)):
            tmp = target + ".tmp.wav"
            sf.write(tmp, stems[stem] * scale, rate, subtype="FLOAT", format="WAV")
            os.replace(tmp, target)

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
