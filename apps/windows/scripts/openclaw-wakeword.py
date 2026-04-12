#!/usr/bin/env python3
"""
OpenClaw Windows wake-word bridge using openwakeword.

Wire protocol (stdio):
    stdin:  raw 16 kHz / 16-bit / mono PCM in fixed 1280-sample (2560-byte)
            frames. No framing; the bridge just reads 2560 bytes at a time.
    stdout: one JSON line per event.
              {"event": "ready"}
              {"event": "wake", "keyword": "<openclaw-name>", "confidence": 0.82}
              {"event": "error", "message": "..."}
    stderr: human-readable diagnostics forwarded to the OpenClaw log.

Closing stdin signals this process to exit cleanly.

Install with:  pip install openwakeword numpy
First run of the model downloads ~50 MB of ONNX weights from GitHub.
"""

import argparse
import json
import sys

FRAME_SAMPLES = 1280
FRAME_BYTES = FRAME_SAMPLES * 2  # int16

# Maps the human-facing wake-word name the user configures in OpenClaw Settings
# to the openwakeword model name bundled with the pip package.
KEYWORD_MAP = {
    "jarvis": "hey_jarvis",
    "alexa": "alexa",
    "mycroft": "hey_mycroft",
    "rhasspy": "hey_rhasspy",
}


def _emit(payload):
    sys.stdout.write(json.dumps(payload, separators=(",", ":")) + "\n")
    sys.stdout.flush()


def _log(message):
    sys.stderr.write(str(message) + "\n")
    sys.stderr.flush()


def main() -> int:
    parser = argparse.ArgumentParser(description="OpenClaw wake-word bridge")
    parser.add_argument(
        "--keywords",
        nargs="+",
        required=True,
        help="OpenClaw keyword names (jarvis, alexa, mycroft, rhasspy)",
    )
    parser.add_argument(
        "--threshold",
        type=float,
        default=0.5,
        help="Activation threshold in [0, 1]",
    )
    args = parser.parse_args()

    # Validate + resolve model names.
    model_names = []
    openclaw_by_model = {}
    for raw in args.keywords:
        key = raw.strip().lower()
        if key not in KEYWORD_MAP:
            _emit({"event": "error", "message": f"unknown keyword: {raw}"})
            return 2
        model = KEYWORD_MAP[key]
        model_names.append(model)
        openclaw_by_model[model] = key

    try:
        import numpy as np
        from openwakeword.model import Model
    except ImportError as exc:
        _emit({
            "event": "error",
            "message": (
                f"openwakeword not installed: {exc}. "
                "Install with: pip install openwakeword"
            ),
        })
        return 3

    try:
        model = Model(wakeword_models=model_names)
    except Exception as exc:  # noqa: BLE001 — surface anything to the OpenClaw side
        _emit({"event": "error", "message": f"failed to load models: {exc}"})
        return 4

    _emit({"event": "ready"})
    _log(f"OpenWakeWord ready with {len(model_names)} model(s): {', '.join(model_names)}")

    threshold = max(0.0, min(1.0, float(args.threshold)))
    stdin = sys.stdin.buffer

    try:
        while True:
            chunk = stdin.read(FRAME_BYTES)
            if not chunk or len(chunk) < FRAME_BYTES:
                break

            audio = np.frombuffer(chunk, dtype=np.int16)
            try:
                prediction = model.predict(audio)
            except Exception as exc:  # noqa: BLE001
                _emit({"event": "error", "message": f"predict failed: {exc}"})
                continue

            best_model = None
            best_score = 0.0
            for name, score in prediction.items():
                if score > threshold and score > best_score:
                    best_model = name
                    best_score = float(score)

            if best_model is not None:
                openclaw_name = openclaw_by_model.get(best_model, best_model)
                _emit({
                    "event": "wake",
                    "keyword": openclaw_name,
                    "confidence": best_score,
                })
    except KeyboardInterrupt:
        return 0
    except Exception as exc:  # noqa: BLE001
        _emit({"event": "error", "message": f"bridge loop crashed: {exc}"})
        return 5

    return 0


if __name__ == "__main__":
    sys.exit(main())
