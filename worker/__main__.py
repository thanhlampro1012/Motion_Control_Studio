"""Entry point for `python -m worker` and PyInstaller packaged `motion_worker.exe`."""

from __future__ import annotations

import os
import sys
import types

# Suppress noisy C++/MediaPipe info logs on stderr before importing mediapipe
os.environ.setdefault("GLOG_minloglevel", "2")
os.environ.setdefault("TF_CPP_MIN_LOG_LEVEL", "3")
# Prevent 10-20s Windows Media Foundation D3D11 hardware transform init stalls on UVC webcams
os.environ.setdefault("OPENCV_VIDEOIO_MSMF_ENABLE_HW_TRANSFORMS", "0")

# MediaPipe's drawing_utils.py has an unused top-level `import matplotlib.pyplot as plt`;
# provide a zero-cost stub in frozen worker builds so 30+ MiB of matplotlib/pillow/fonttools isn't loaded at toggle time.
if getattr(sys, "frozen", False) and "matplotlib" not in sys.modules:
    _mpl = types.ModuleType("matplotlib")
    _plt = types.ModuleType("matplotlib.pyplot")
    _mpl.pyplot = _plt  # type: ignore[attr-defined]
    sys.modules["matplotlib"] = _mpl
    sys.modules["matplotlib.pyplot"] = _plt

from worker.runtime import WorkerRuntime


def main() -> int:
    if "--self-check" in sys.argv:
        import cv2
        import numpy as np
        from worker.landmarker import MediaPipeHandLandmarkerEngine, verify_model_against_manifest

        model_path = verify_model_against_manifest()
        blank = np.zeros((240, 320, 3), dtype=np.uint8)
        _ = cv2.cvtColor(blank, cv2.COLOR_BGR2RGB)
        eng = MediaPipeHandLandmarkerEngine()
        eng.open(num_hands=1)
        try:
            _ = eng.detect_video(blank, 33)
        finally:
            eng.close()
        sys.stdout.write(f"SELF_CHECK_OK:{model_path.name}:CPU_ENGINE_VERIFIED\n")
        sys.stdout.flush()
        return 0

    runtime = WorkerRuntime(
        stdin=sys.stdin.buffer,
        stdout=sys.stdout.buffer,
        stderr=sys.stderr.buffer,
    )
    return runtime.run()


if __name__ == "__main__":
    raise SystemExit(main())
