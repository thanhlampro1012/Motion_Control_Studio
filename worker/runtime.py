"""Worker session coordinator: stdio loop, ping/pong freshness, adaptive FPS, parent watchdog."""

from __future__ import annotations

import ctypes
import os
import sys
import threading
import time
from collections import deque
from typing import BinaryIO, Callable

from .capture import CameraBackend, CameraOpenError, LatestFramePump, OpenCvCameraBackend
from .landmarker import HandTrackerEngine, MediaPipeHandLandmarkerEngine, ModelValidationError
from .protocol import (
    MonotonicClock,
    PingCommand,
    ProtocolError,
    StartCommand,
    StopCommand,
    encode_message,
    parse_command,
    read_bounded_line,
    validate_points,
)


_CLAHE_CACHE = None


def enhance_low_light_rgb(rgb_image, mean_luma: float):
    """Apply lightweight CLAHE luminance normalization in RAM only when room lighting is dim (<52/255)."""
    global _CLAHE_CACHE
    if mean_luma >= 52.0 or mean_luma < 3.0:
        return rgb_image
    try:
        import cv2

        if _CLAHE_CACHE is None:
            _CLAHE_CACHE = cv2.createCLAHE(clipLimit=2.2, tileGridSize=(8, 8))
        ycrcb = cv2.cvtColor(rgb_image, cv2.COLOR_RGB2YCrCb)
        ycrcb[:, :, 0] = _CLAHE_CACHE.apply(ycrcb[:, :, 0])
        return cv2.cvtColor(ycrcb, cv2.COLOR_YCrCb2RGB)
    except Exception:
        return rgb_image


def _is_windows_pid_alive(pid: int) -> bool:
    if os.name != "nt" or pid <= 0:
        return True
    SYNCHRONIZE = 0x00100000
    WAIT_OBJECT_0 = 0x00000000
    kernel32 = ctypes.windll.kernel32
    handle = kernel32.OpenProcess(SYNCHRONIZE, False, pid)
    if not handle:
        return False
    try:
        res = kernel32.WaitForSingleObject(handle, 0)
        return res != WAIT_OBJECT_0
    finally:
        kernel32.CloseHandle(handle)


class WorkerRuntime:
    """Single-session stdio JSONL worker runtime with strict resource cleanup."""

    def __init__(
        self,
        stdin: BinaryIO,
        stdout: BinaryIO,
        stderr: BinaryIO | None = None,
        camera_factory: Callable[[], CameraBackend] = OpenCvCameraBackend,
        engine_factory: Callable[[], HandTrackerEngine] = MediaPipeHandLandmarkerEngine,
        clock: MonotonicClock | None = None,
    ) -> None:
        self._stdin = stdin
        self._stdout = stdout
        self._stderr = stderr
        self._camera_factory = camera_factory
        self._engine_factory = engine_factory
        self._clock = clock or MonotonicClock()
        self._write_lock = threading.Lock()
        self._shutdown_event = threading.Event()
        self._session_stop_event = threading.Event()
        self._session: str | None = None
        self._seq = 0
        self._seq_lock = threading.Lock()
        self._worker_thread: threading.Thread | None = None
        self._watchdog_thread: threading.Thread | None = None
        self._pump: LatestFramePump | None = None
        self._engine: HandTrackerEngine | None = None
        self._parent_pid: int | None = None

    def run(self) -> int:
        """Main blocking command loop reading JSONL commands from stdin until stop or EOF."""
        try:
            while not self._shutdown_event.is_set():
                try:
                    raw = read_bounded_line(self._stdin)
                except ProtocolError as exc:
                    self._emit_error(self._session or "unknown", exc.code, str(exc))
                    self._stop_active_session(emit_stopped=False)
                    return 1

                if raw is None:
                    # Host closed stdin (or died) -> immediate fail-closed cleanup
                    self._stop_active_session(emit_stopped=False)
                    break

                recv_ms = self._clock.now_ms()
                try:
                    cmd = parse_command(raw, recv_ms)
                except ProtocolError as exc:
                    self._emit_error(self._session or "unknown", exc.code, str(exc))
                    self._stop_active_session(emit_stopped=False)
                    return 1

                if isinstance(cmd, StartCommand):
                    self._handle_start(cmd)
                elif isinstance(cmd, PingCommand):
                    self._handle_ping(cmd)
                elif isinstance(cmd, StopCommand):
                    if self._session is None or cmd.session == self._session:
                        session_id = cmd.session
                        self._stop_active_session(emit_stopped=False)
                        self._write_json({"v": 1, "type": "stopped", "session": session_id})
                        self._shutdown_event.set()
                        break
                    else:
                        self._emit_error(cmd.session, "PROTOCOL_INVALID", "Session mismatch on stop")
            return 0
        finally:
            self._shutdown_event.set()
            self._stop_active_session(emit_stopped=False)

    def _handle_ping(self, cmd: PingCommand) -> None:
        if self._session is not None and cmd.session != self._session:
            self._emit_error(cmd.session, "PROTOCOL_INVALID", "Session mismatch on ping")
            return
        send_ms = self._clock.now_ms()
        self._write_json(
            {
                "v": 1,
                "type": "pong",
                "session": cmd.session,
                "pingId": cmd.ping_id,
                "workerRecvMs": cmd.recv_ms,
                "workerSendMs": send_ms,
            }
        )

    def _handle_start(self, cmd: StartCommand) -> None:
        if self._session is not None:
            self._stop_active_session(emit_stopped=False)

        self._session = cmd.session
        self._parent_pid = cmd.parent_pid
        with self._seq_lock:
            self._seq = 0
        self._session_stop_event.clear()

        engine = self._engine_factory()
        pump = LatestFramePump(self._camera_factory(), self._clock)

        try:
            try:
                engine.open(num_hands=2 if cmd.two_hands else 1)
            except TypeError:
                engine.open()
            actual_w, actual_h, actual_fps = pump.start(cmd.camera)
        except ModelValidationError as exc:
            pump.stop()
            engine.close()
            self._emit_error(cmd.session, exc.code, str(exc))
            self._session = None
            return
        except CameraOpenError as exc:
            pump.stop()
            engine.close()
            self._emit_error(cmd.session, exc.code, str(exc))
            self._session = None
            return
        except Exception as exc:
            pump.stop()
            engine.close()
            self._emit_error(cmd.session, "WORKER_EXITED", f"Initialization failed: {type(exc).__name__}")
            self._session = None
            return

        self._engine = engine
        self._pump = pump

        if cmd.parent_pid is not None:
            self._watchdog_thread = threading.Thread(
                target=self._parent_watchdog_loop,
                args=(cmd.parent_pid,),
                name="mcs-parent-watchdog",
                daemon=True,
            )
            self._watchdog_thread.start()

        self._write_json(
            {
                "v": 1,
                "type": "ready",
                "session": cmd.session,
                "width": actual_w,
                "height": actual_h,
                "fps": actual_fps,
            }
        )

        self._worker_thread = threading.Thread(
            target=self._inference_loop,
            args=(cmd.session, cmd.camera.fps, cmd.low_light_boost),
            name="mcs-inference",
            daemon=True,
        )
        self._worker_thread.start()

    def _parent_watchdog_loop(self, parent_pid: int) -> None:
        while not self._shutdown_event.is_set() and not self._session_stop_event.is_set():
            if not _is_windows_pid_alive(parent_pid):
                self._log_stderr("Parent process exited; releasing camera and terminating worker.")
                self._shutdown_event.set()
                self._stop_active_session(emit_stopped=False)
                break
            self._session_stop_event.wait(timeout=0.25)

    def _inference_loop(self, session: str, target_fps: int, low_light_boost: bool = True) -> None:
        pump = self._pump
        engine = self._engine
        if pump is None or engine is None:
            return

        base_interval_ms = 1000.0 / max(5, min(60, target_fps))
        reduced_fps_active = False
        overload_since_ms: float | None = None
        recover_since_ms: float | None = None
        recent_infer_ms: deque[float] = deque(maxlen=30)
        last_heartbeat_ms = self._clock.now_ms()
        last_emit_ms = 0.0

        while not self._session_stop_event.is_set() and not self._shutdown_event.is_set():
            if pump.fatal_error is not None:
                err = pump.fatal_error
                self._emit_error(session, err.code, str(err))
                self._session_stop_event.set()
                break

            frame = pump.wait_latest(timeout_s=0.25)
            now_ms = self._clock.now_ms()

            if frame is None:
                if now_ms - last_heartbeat_ms >= 500.0:
                    seq = self._next_seq()
                    hb_ms = self._clock.now_ms()
                    self._write_json({"v": 1, "type": "heartbeat", "session": session, "seq": seq, "tMs": hb_ms})
                    last_heartbeat_ms = hb_ms
                continue

            # Adaptive FPS throttling under sustained CPU load (docs/05 hysteresis: 5s degrade, 15s recover)
            effective_interval_ms = max(base_interval_ms, 100.0) if reduced_fps_active else base_interval_ms
            if last_emit_ms > 0.0 and (now_ms - last_emit_ms) < (effective_interval_ms * 0.85):
                continue

            infer_start = time.perf_counter()
            try:
                mean_luma = round(float(frame.rgb_image[::8, ::8].mean()), 1)
                infer_rgb = enhance_low_light_rgb(frame.rgb_image, mean_luma) if low_light_boost else frame.rgb_image
                out = engine.detect_video(infer_rgb, int(max(1.0, frame.capture_ms)))
                points = validate_points(out.points)
                second_points = validate_points(out.second_points) if out.second_points else []
            except Exception as exc:
                self._log_stderr(f"Inference error: {type(exc).__name__}")
                continue
            infer_dur_ms = (time.perf_counter() - infer_start) * 1000.0
            recent_infer_ms.append(infer_dur_ms)

            if len(recent_infer_ms) >= 10:
                sorted_samples = sorted(recent_infer_ms)
                p95_idx = min(len(sorted_samples) - 1, int(len(sorted_samples) * 0.95))
                p95_ms = sorted_samples[p95_idx]
                if not reduced_fps_active:
                    if p95_ms > 0.70 * base_interval_ms:
                        overload_since_ms = overload_since_ms or now_ms
                        if now_ms - overload_since_ms >= 5000.0:
                            reduced_fps_active = True
                            recover_since_ms = None
                    else:
                        overload_since_ms = None
                else:
                    if p95_ms < 0.55 * base_interval_ms:
                        recover_since_ms = recover_since_ms or now_ms
                        if now_ms - recover_since_ms >= 15000.0:
                            reduced_fps_active = False
                            overload_since_ms = None
                    else:
                        recover_since_ms = None

            if self._session_stop_event.is_set() or self._shutdown_event.is_set():
                break

            seq = self._next_seq()
            send_ms = self._clock.now_ms()
            capture_age_ms = round(max(0.0, send_ms - frame.capture_ms), 3)
            payload = {
                "v": 1,
                "type": "result",
                "session": session,
                "seq": seq,
                "tMs": send_ms,
                "captureAgeMs": capture_age_ms,
                "hand": out.hand if points else None,
                "points": points,
                "handednessScore": out.handedness_score if points else None,
                "luma": mean_luma,
            }
            if second_points:
                payload["secondPoints"] = second_points
            self._write_json(payload)
            last_emit_ms = send_ms
            last_heartbeat_ms = send_ms

    def _stop_active_session(self, emit_stopped: bool) -> None:
        self._session_stop_event.set()
        session, self._session = self._session, None
        thread, self._worker_thread = self._worker_thread, None
        if thread is not None and thread.is_alive() and thread is not threading.current_thread():
            thread.join(timeout=1.5)

        pump, self._pump = self._pump, None
        if pump is not None:
            pump.stop()

        engine, self._engine = self._engine, None
        if engine is not None:
            engine.close()

        if emit_stopped and session is not None:
            self._write_json({"v": 1, "type": "stopped", "session": session})

    def _next_seq(self) -> int:
        with self._seq_lock:
            self._seq += 1
            return self._seq

    def _emit_error(self, session: str, code: str, message: str) -> None:
        safe_msg = message.replace("\r", " ").replace("\n", " ")[:240]
        self._write_json({"v": 1, "type": "error", "session": session, "code": code, "message": safe_msg})

    def _write_json(self, payload: dict) -> None:
        try:
            encoded = encode_message(payload)
            with self._write_lock:
                self._stdout.write(encoded)
                self._stdout.flush()
        except Exception:
            pass

    def _log_stderr(self, text: str) -> None:
        if self._stderr is None:
            return
        try:
            safe = (text.replace("\r", " ").replace("\n", " ")[:240] + "\n").encode("utf-8")
            self._stderr.write(safe)
            self._stderr.flush()
        except Exception:
            pass
