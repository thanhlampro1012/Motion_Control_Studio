"""Deterministic unit and runtime tests for the Python hand-landmark worker (M-03, M-04, M-15)."""

from __future__ import annotations

import hashlib
import io
import json
import threading
import time
from pathlib import Path

import numpy as np
import pytest

from worker.capture import CameraOpenError, LatestFramePump
from worker.landmarker import HandInferenceOutput, ModelValidationError, verify_model_against_manifest
from worker.protocol import (
    MAX_LINE_BYTES,
    CameraRequest,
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
from worker.runtime import WorkerRuntime


def _make_21_points(offset: float = 0.0) -> list[list[float]]:
    return [[round(0.2 + i * 0.02 + offset, 5), round(0.3 + i * 0.01, 5), -0.01] for i in range(21)]


class FakeCameraBackend:
    def __init__(self, fail_open: str | None = None, total_frames: int = 100, frame_delay_s: float = 0.01) -> None:
        self.fail_open = fail_open
        self.total_frames = total_frames
        self.frame_delay_s = frame_delay_s
        self.opened = False
        self.closed = False
        self.reads = 0

    def open(self, request: CameraRequest) -> tuple[int, int, float]:
        if self.fail_open:
            raise CameraOpenError(self.fail_open, f"Simulated {self.fail_open}")
        self.opened = True
        self.closed = False
        return request.width, request.height, float(request.fps)

    def read_rgb(self, target_width: int, target_height: int) -> np.ndarray | None:
        time.sleep(self.frame_delay_s)
        if not self.opened or self.reads >= self.total_frames:
            return None
        self.reads += 1
        arr = np.zeros((32, 32, 3), dtype=np.uint8)
        arr[0, 0, 0] = self.reads % 255
        return arr

    def close(self) -> None:
        self.closed = True
        self.opened = False


class FakeHandEngine:
    def __init__(self, fail_model: bool = False) -> None:
        self.fail_model = fail_model
        self.opened = False
        self.closed = False
        self.calls = 0

    def open(self) -> None:
        if self.fail_model:
            raise ModelValidationError("Simulated corrupt model hash")
        self.opened = True
        self.closed = False

    def detect_video(self, rgb_image: np.ndarray, timestamp_ms: int) -> HandInferenceOutput:
        self.calls += 1
        if self.calls % 2 == 1:
            return HandInferenceOutput(hand="right", points=_make_21_points(0.001), handedness_score=0.96)
        return HandInferenceOutput(hand=None, points=[], handedness_score=None)

    def close(self) -> None:
        self.closed = True
        self.opened = False


def test_parse_valid_commands() -> None:
    start = parse_command(
        b'{"v":1,"type":"start","session":"S1","camera":{"index":0,"width":640,"height":480,"fps":15},"hand":"right"}',
        recv_ms=10.5,
    )
    assert isinstance(start, StartCommand)
    assert start.session == "S1"
    assert start.camera.width == 640
    assert start.hand == "right"

    ping = parse_command(b'{"v":1,"type":"ping","session":"S1","pingId":7}', recv_ms=25.0)
    assert isinstance(ping, PingCommand)
    assert ping.ping_id == 7
    assert ping.recv_ms == 25.0

    stop = parse_command(b'{"v":1,"type":"stop","session":"S1"}', recv_ms=40.0)
    assert isinstance(stop, StopCommand)


@pytest.mark.parametrize(
    "bad_line",
    [
        b"",
        b"not-json",
        b'{"v":2,"type":"stop","session":"S1"}',
        b'{"v":1,"type":"exec","session":"S1","cmd":"calc.exe"}',
        b'{"v":1,"type":"start","session":"","camera":{"index":0}}',
        b'{"v":1,"type":"start","session":"S1","camera":{"index":-1}}',
        b'{"v":1,"type":"start","session":"S1","hand":"both"}',
        b'{"v":1,"type":"ping","session":"S1","pingId":true}',
    ],
)
def test_reject_invalid_commands(bad_line: bytes) -> None:
    with pytest.raises(ProtocolError):
        parse_command(bad_line, recv_ms=1.0)


def test_bounded_line_rejects_oversize_16kib() -> None:
    oversized = b'{"v":1,"pad":"' + (b"x" * (MAX_LINE_BYTES + 10)) + b'"}\n{"v":1,"type":"stop","session":"S1"}\n'
    stream = io.BytesIO(oversized)
    with pytest.raises(ProtocolError):
        read_bounded_line(stream)
    # Verify stream drained up to newline cleanly
    recovered = read_bounded_line(stream)
    assert recovered == b'{"v":1,"type":"stop","session":"S1"}'


def test_validate_points_rejects_nan_and_wrong_count() -> None:
    valid = validate_points(_make_21_points())
    assert len(valid) == 21
    with pytest.raises(ProtocolError):
        validate_points([[0.1, 0.2, 0.3]])
    bad = _make_21_points()
    bad[5][0] = float("nan")
    with pytest.raises(ProtocolError):
        validate_points(bad)


def test_latest_frame_pump_drops_stale_frames() -> None:
    cam = FakeCameraBackend(total_frames=50, frame_delay_s=0.003)
    pump = LatestFramePump(cam, MonotonicClock())
    pump.start(CameraRequest(fps=60))
    try:
        time.sleep(0.08)
        first = pump.wait_latest(timeout_s=0.2)
        assert first is not None
        # Multiple frames were captured while consumer slept; slot=1 ensures we jump straight to newest
        assert first.frame_id >= 2
    finally:
        pump.stop()
    assert cam.closed is True


def test_manifest_sha256_validation(tmp_path: Path) -> None:
    fake_model = tmp_path / "test.task"
    fake_model.write_bytes(b"mediapipe-model-bytes")
    sha = hashlib.sha256(b"mediapipe-model-bytes").hexdigest()
    manifest = tmp_path / "manifest.json"
    manifest.write_text(json.dumps({"modelFile": "test.task", "sha256": sha}), encoding="utf-8")

    resolved = verify_model_against_manifest(manifest)
    assert resolved == fake_model.resolve()

    # Corrupt model -> must raise MODEL_INVALID
    fake_model.write_bytes(b"tampered")
    with pytest.raises(ModelValidationError) as exc_info:
        verify_model_against_manifest(manifest)
    assert exc_info.value.code == "MODEL_INVALID"


def test_worker_runtime_full_session_and_ping_pong() -> None:
    r_in, w_in = io.BytesIO(), io.BytesIO()
    # Use OS pipe so WorkerRuntime blocks realistically between start, ping, results, and stop
    import os

    in_r_fd, in_w_fd = os.pipe()
    out_r_fd, out_w_fd = os.pipe()

    cam = FakeCameraBackend(total_frames=200, frame_delay_s=0.015)
    eng = FakeHandEngine()

    stdin_f = os.fdopen(in_r_fd, "rb", buffering=0)
    stdout_f = os.fdopen(out_w_fd, "wb", buffering=0)
    host_w = os.fdopen(in_w_fd, "wb", buffering=0)
    host_r = os.fdopen(out_r_fd, "rb", buffering=0)

    runtime = WorkerRuntime(
        stdin=stdin_f,
        stdout=stdout_f,
        camera_factory=lambda: cam,
        engine_factory=lambda: eng,
    )

    t = threading.Thread(target=runtime.run, daemon=True)
    t.start()

    try:
        host_w.write(
            encode_message(
                {
                    "v": 1,
                    "type": "start",
                    "session": "sess-01",
                    "camera": {"index": 0, "width": 640, "height": 480, "fps": 20},
                    "hand": "right",
                }
            )
        )
        host_w.flush()

        ready_raw = read_bounded_line(host_r)
        assert ready_raw is not None
        ready = json.loads(ready_raw.decode("utf-8"))
        assert ready["type"] == "ready"
        assert ready["session"] == "sess-01"

        host_w.write(encode_message({"v": 1, "type": "ping", "session": "sess-01", "pingId": 99}))
        host_w.flush()

        seen_pong = False
        results = []
        deadline = time.time() + 2.0
        while time.time() < deadline and (not seen_pong or len(results) < 2):
            line = read_bounded_line(host_r)
            assert line is not None
            msg = json.loads(line.decode("utf-8"))
            if msg["type"] == "pong":
                assert msg["pingId"] == 99
                assert msg["workerSendMs"] >= msg["workerRecvMs"] >= 0
                seen_pong = True
            elif msg["type"] == "result":
                results.append(msg)

        assert seen_pong is True
        assert len(results) >= 2
        assert results[1]["seq"] > results[0]["seq"]
        assert results[1]["tMs"] > results[0]["tMs"]
        assert "luma" in results[0] and 0.0 <= results[0]["luma"] <= 255.0

        host_w.write(encode_message({"v": 1, "type": "stop", "session": "sess-01"}))
        host_w.flush()

        stopped_seen = False
        while time.time() < deadline + 1.0:
            line = read_bounded_line(host_r)
            if line is None:
                break
            msg = json.loads(line.decode("utf-8"))
            if msg["type"] == "stopped":
                stopped_seen = True
                break

        assert stopped_seen is True
        t.join(timeout=2.0)
        assert not t.is_alive()
        assert cam.closed is True
        assert eng.closed is True
    finally:
        for handle in (host_w, host_r, stdin_f, stdout_f):
            try:
                handle.close()
            except Exception:
                pass


def test_worker_runtime_camera_busy_fails_closed() -> None:
    cam = FakeCameraBackend(fail_open="CAMERA_BUSY")
    eng = FakeHandEngine()
    in_buf = io.BytesIO(
        encode_message({"v": 1, "type": "start", "session": "s-err", "camera": {"index": 0}, "hand": "right"})
        + encode_message({"v": 1, "type": "stop", "session": "s-err"})
    )
    out_buf = io.BytesIO()
    rc = WorkerRuntime(stdin=in_buf, stdout=out_buf, camera_factory=lambda: cam, engine_factory=lambda: eng).run()
    assert rc == 0
    lines = [json.loads(x.decode("utf-8")) for x in out_buf.getvalue().splitlines()]
    assert any(m["type"] == "error" and m["code"] == "CAMERA_BUSY" for m in lines)
    assert not any(m["type"] == "ready" for m in lines)
    assert eng.closed is True


def test_real_mediapipe_cpu_model_load_and_blank_inference() -> None:
    from worker.landmarker import MediaPipeHandLandmarkerEngine

    engine = MediaPipeHandLandmarkerEngine()
    engine.open()
    try:
        blank_rgb = np.zeros((480, 640, 3), dtype=np.uint8)
        out = engine.detect_video(blank_rgb, timestamp_ms=33)
        assert out.hand is None
        assert out.points == []
        assert out.handedness_score is None
    finally:
        engine.close()


def test_low_light_clahe_boost_and_two_hands_protocol() -> None:
    from worker.runtime import enhance_low_light_rgb

    cmd = parse_command(
        b'{"v":1,"type":"start","session":"S2","camera":{"index":0},"hand":"right","twoHands":true,"lowLightBoost":true}',
        recv_ms=12.0,
    )
    assert isinstance(cmd, StartCommand)
    assert cmd.two_hands is True
    assert cmd.low_light_boost is True

    # Dim gradient image (mean luma ~25 < 52) should gain contrast without changing shape or dtype
    dark_img = np.tile(np.linspace(10, 40, 64, dtype=np.uint8), (48, 1))
    dark_rgb = np.stack([dark_img, dark_img, dark_img], axis=-1)
    boosted = enhance_low_light_rgb(dark_rgb, float(dark_rgb.mean()))
    assert boosted.shape == dark_rgb.shape
    assert boosted.dtype == np.uint8
    assert float(boosted.std()) > float(dark_rgb.std())

    # Normal bright image (mean luma ~140 >= 52) passes through untouched
    bright_rgb = np.full((32, 32, 3), 140, dtype=np.uint8)
    untouched = enhance_low_light_rgb(bright_rgb, 140.0)
    assert untouched is bright_rgb


def test_real_mediapipe_loads_from_vietnamese_unicode_folder(tmp_path: Path) -> None:
    import shutil
    from worker.landmarker import MediaPipeHandLandmarkerEngine, resolve_default_manifest_path

    src_manifest = resolve_default_manifest_path()
    src_model = src_manifest.parent / "hand_landmarker.task"

    vn_dir = tmp_path / "Thư Mục Tiếng Việt Có Dấu & Khoảng Trắng 2026" / "Mô Hình"
    vn_dir.mkdir(parents=True, exist_ok=True)
    dst_manifest = vn_dir / "manifest.json"
    shutil.copy2(src_manifest, dst_manifest)
    shutil.copy2(src_model, vn_dir / "hand_landmarker.task")

    engine = MediaPipeHandLandmarkerEngine(manifest_path=dst_manifest)
    engine.open(num_hands=1)
    try:
        blank_rgb = np.zeros((240, 320, 3), dtype=np.uint8)
        out = engine.detect_video(blank_rgb, timestamp_ms=50)
        assert out.points == []
    finally:
        engine.close()



