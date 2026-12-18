"""Latest-frame webcam capture slot (length 1, drop old frames, zero frame storage)."""

from __future__ import annotations

import threading
import time
from dataclasses import dataclass
from typing import Any, Protocol

from .protocol import CameraRequest, MonotonicClock


class CameraOpenError(RuntimeError):
    """Typed camera initialization or read failure."""

    def __init__(self, code: str, message: str) -> None:
        super().__init__(message)
        self.code = code


@dataclass(frozen=True)
class CapturedFrame:
    rgb_image: Any  # numpy.ndarray HxWx3 RGB uint8 (never leaves worker RAM)
    capture_ms: float
    frame_id: int
    width: int
    height: int


class CameraBackend(Protocol):
    def open(self, request: CameraRequest) -> tuple[int, int, float]: ...
    def read_rgb(self, target_width: int, target_height: int) -> Any | None: ...
    def close(self) -> None: ...


class OpenCvCameraBackend:
    """Windows OpenCV VideoCapture wrapper (MSMF primary, DSHOW fallback, single BGR->RGB copy)."""

    def __init__(self) -> None:
        self._cap: Any = None

    def open(self, request: CameraRequest) -> tuple[int, int, float]:
        import os

        os.environ.setdefault("OPENCV_VIDEOIO_MSMF_ENABLE_HW_TRANSFORMS", "0")
        import cv2

        # Prefer DirectShow first for sub-second UVC open on Windows, then MSMF (with HW transforms disabled), then ANY
        backends = [getattr(cv2, "CAP_DSHOW", 700), getattr(cv2, "CAP_MSMF", 1400), getattr(cv2, "CAP_ANY", 0)]
        last_err = "Unable to open camera device"

        for api in backends:
            cap = None
            try:
                cap = cv2.VideoCapture(request.index, api)
                if cap is None or not cap.isOpened():
                    if cap is not None:
                        cap.release()
                    continue

                cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)
                if hasattr(cv2, "VideoWriter_fourcc"):
                    cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))
                cap.set(cv2.CAP_PROP_FRAME_WIDTH, float(request.width))
                cap.set(cv2.CAP_PROP_FRAME_HEIGHT, float(request.height))
                cap.set(cv2.CAP_PROP_FPS, float(request.fps))

                # Some UVC drivers return an empty warmup frame on read #1; allow up to 3 quick reads
                ok, frame = False, None
                for _ in range(3):
                    ok, frame = cap.read()
                    if ok and frame is not None and frame.size > 0:
                        break
                    time.sleep(0.02)

                if not ok or frame is None or frame.size == 0:
                    cap.release()
                    last_err = "Camera opened but returned no frames (busy or permission denied)"
                    continue

                self._cap = cap
                actual_h, actual_w = int(frame.shape[0]), int(frame.shape[1])
                raw_fps = float(cap.get(cv2.CAP_PROP_FPS) or 0.0)
                actual_fps = raw_fps if 5.0 <= raw_fps <= 120.0 else float(request.fps)
                return actual_w, actual_h, round(actual_fps, 1)
            except Exception as exc:  # pragma: no cover - driver-dependent
                if cap is not None:
                    try:
                        cap.release()
                    except Exception:
                        pass
                last_err = str(exc)

        code = "CAMERA_BUSY" if "busy" in last_err.lower() or "returned no frames" in last_err.lower() else "CAMERA_MISSING"
        raise CameraOpenError(code, last_err)

    def read_rgb(self, target_width: int, target_height: int) -> Any | None:
        import cv2

        if self._cap is None:
            return None
        ok, bgr = self._cap.read()
        if not ok or bgr is None or bgr.size == 0:
            return None

        h, w = int(bgr.shape[0]), int(bgr.shape[1])
        if w > target_width or h > target_height:
            bgr = cv2.resize(bgr, (target_width, target_height), interpolation=cv2.INTER_AREA)

        return cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)

    def close(self) -> None:
        cap, self._cap = self._cap, None
        if cap is not None:
            try:
                cap.release()
            except Exception:
                pass


class LatestFramePump:
    """Single-slot latest-frame capture pump. Older unconsumed frames are dropped immediately."""

    def __init__(self, backend: CameraBackend, clock: MonotonicClock) -> None:
        self._backend = backend
        self._clock = clock
        self._cond = threading.Condition()
        self._latest: CapturedFrame | None = None
        self._last_consumed_id = 0
        self._frame_seq = 0
        self._stop_event = threading.Event()
        self._thread: threading.Thread | None = None
        self._consecutive_failures = 0
        self._fatal_error: CameraOpenError | None = None
        self._request = CameraRequest()

    @property
    def fatal_error(self) -> CameraOpenError | None:
        return self._fatal_error

    def start(self, request: CameraRequest) -> tuple[int, int, float]:
        self._request = request
        self._stop_event.clear()
        self._fatal_error = None
        self._consecutive_failures = 0
        actual_w, actual_h, actual_fps = self._backend.open(request)
        self._thread = threading.Thread(target=self._capture_loop, name="mcs-capture", daemon=True)
        self._thread.start()
        return actual_w, actual_h, actual_fps

    def wait_latest(self, timeout_s: float = 0.25) -> CapturedFrame | None:
        with self._cond:
            if self._latest is None or self._latest.frame_id == self._last_consumed_id:
                self._cond.wait(timeout=timeout_s)
            if self._latest is None or self._latest.frame_id == self._last_consumed_id:
                return None
            frame = self._latest
            self._last_consumed_id = frame.frame_id
            return frame

    def stop(self) -> None:
        self._stop_event.set()
        with self._cond:
            self._cond.notify_all()
        thread, self._thread = self._thread, None
        if thread is not None and thread.is_alive():
            thread.join(timeout=1.5)
        with self._cond:
            self._latest = None
        self._backend.close()

    def _capture_loop(self) -> None:
        min_interval_s = 1.0 / max(5, min(60, self._request.fps))
        while not self._stop_event.is_set():
            loop_start = time.perf_counter()
            rgb = self._backend.read_rgb(self._request.width, self._request.height)
            if self._stop_event.is_set():
                break

            if rgb is None:
                self._consecutive_failures += 1
                if self._consecutive_failures >= 15:
                    self._fatal_error = CameraOpenError("CAMERA_BUSY", "Camera stream disconnected or stalled")
                    with self._cond:
                        self._cond.notify_all()
                    break
                time.sleep(0.03)
                continue

            self._consecutive_failures = 0
            capture_ms = self._clock.now_ms()
            h, w = int(rgb.shape[0]), int(rgb.shape[1])
            with self._cond:
                self._frame_seq += 1
                self._latest = CapturedFrame(
                    rgb_image=rgb,
                    capture_ms=capture_ms,
                    frame_id=self._frame_seq,
                    width=w,
                    height=h,
                )
                self._cond.notify()

            elapsed = time.perf_counter() - loop_start
            sleep_s = min_interval_s - elapsed
            if sleep_s > 0.002:
                self._stop_event.wait(timeout=sleep_s)
