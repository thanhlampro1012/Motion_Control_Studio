"""JSON Lines v1 stdio protocol validation and serialization (<=16 KiB per line)."""

from __future__ import annotations

import json
import math
import time
from dataclasses import dataclass
from typing import Any, BinaryIO

PROTOCOL_VERSION = 1
MAX_LINE_BYTES = 16 * 1024  # 16 KiB strict contract cap
EXPECTED_LANDMARK_COUNT = 21


class ProtocolError(ValueError):
    """Raised when an incoming IPC line violates the v1 JSONL contract."""

    def __init__(self, message: str, code: str = "PROTOCOL_INVALID") -> None:
        super().__init__(message)
        self.code = code


class MonotonicClock:
    """Strictly non-decreasing monotonic millisecond clock anchored at worker boot."""

    def __init__(self) -> None:
        self._origin_ns = time.perf_counter_ns()
        self._last_ms = 0.0

    def now_ms(self) -> float:
        elapsed_ms = (time.perf_counter_ns() - self._origin_ns) / 1_000_000.0
        if elapsed_ms <= self._last_ms:
            elapsed_ms = self._last_ms + 0.001
        self._last_ms = elapsed_ms
        return round(elapsed_ms, 3)


@dataclass(frozen=True)
class CameraRequest:
    index: int = 0
    stable_id: str | None = None
    width: int = 640
    height: int = 480
    fps: int = 15


@dataclass(frozen=True)
class StartCommand:
    session: str
    camera: CameraRequest
    hand: str
    parent_pid: int | None = None
    two_hands: bool = False
    low_light_boost: bool = True


@dataclass(frozen=True)
class PingCommand:
    session: str
    ping_id: int
    recv_ms: float


@dataclass(frozen=True)
class StopCommand:
    session: str


def read_bounded_line(stream: BinaryIO, max_bytes: int = MAX_LINE_BYTES) -> bytes | None:
    """Read a single LF-terminated line up to max_bytes.

    Returns None on clean EOF. Drains remainder of oversized line and raises ProtocolError.
    """
    buf = bytearray()
    while True:
        chunk = stream.read(1)
        if not chunk:
            if not buf:
                return None
            break
        if chunk == b"\n":
            break
        if chunk != b"\r":
            buf.extend(chunk)
        if len(buf) > max_bytes:
            # Drain until newline or EOF so stream framing recovers or fails closed cleanly
            while True:
                drain = stream.read(1)
                if not drain or drain == b"\n":
                    break
            raise ProtocolError(f"IPC line exceeded {max_bytes} bytes")
    return bytes(buf)


def parse_command(raw_line: bytes, recv_ms: float) -> StartCommand | PingCommand | StopCommand:
    """Parse and strictly validate a host->worker JSONL command."""
    if len(raw_line) > MAX_LINE_BYTES:
        raise ProtocolError("IPC message exceeds 16 KiB limit")
    if not raw_line.strip():
        raise ProtocolError("Empty IPC line")

    try:
        text = raw_line.decode("utf-8")
        payload = json.loads(text)
    except (UnicodeDecodeError, json.JSONDecodeError) as exc:
        raise ProtocolError(f"Malformed JSON line: {exc}") from exc

    if not isinstance(payload, dict):
        raise ProtocolError("IPC root must be a JSON object")
    if payload.get("v") != PROTOCOL_VERSION:
        raise ProtocolError(f"Unsupported protocol version: {payload.get('v')}")

    session = payload.get("session")
    if not isinstance(session, str) or not (1 <= len(session) <= 128):
        raise ProtocolError("Invalid or missing session identifier")

    msg_type = payload.get("type")
    if msg_type == "start":
        cam_obj = payload.get("camera") or {}
        if not isinstance(cam_obj, dict):
            raise ProtocolError("Invalid camera configuration object")
        index = cam_obj.get("index", 0)
        width = cam_obj.get("width", 640)
        height = cam_obj.get("height", 480)
        fps = cam_obj.get("fps", 15)
        stable_id = cam_obj.get("stableId")
        if (
            not isinstance(index, int) or isinstance(index, bool) or index < 0 or index > 32
            or not isinstance(width, int) or isinstance(width, bool) or not (160 <= width <= 1920)
            or not isinstance(height, int) or isinstance(height, bool) or not (120 <= height <= 1080)
            or not isinstance(fps, int) or isinstance(fps, bool) or not (5 <= fps <= 60)
        ):
            raise ProtocolError("Camera numeric bounds out of range")
        if stable_id is not None and (not isinstance(stable_id, str) or len(stable_id) > 256):
            raise ProtocolError("Invalid camera stableId")

        hand = payload.get("hand", "right")
        if hand not in ("left", "right"):
            raise ProtocolError("Preferred hand must be 'left' or 'right'")

        parent_pid = payload.get("parentPid")
        if parent_pid is not None and (not isinstance(parent_pid, int) or isinstance(parent_pid, bool) or parent_pid <= 0):
            raise ProtocolError("Invalid parentPid")

        two_hands = payload.get("twoHands", False)
        if not isinstance(two_hands, bool):
            raise ProtocolError("Invalid twoHands flag")

        low_light_boost = payload.get("lowLightBoost", True)
        if not isinstance(low_light_boost, bool):
            raise ProtocolError("Invalid lowLightBoost flag")

        return StartCommand(
            session=session,
            camera=CameraRequest(index=index, stable_id=stable_id, width=width, height=height, fps=fps),
            hand=hand,
            parent_pid=parent_pid,
            two_hands=two_hands,
            low_light_boost=low_light_boost,
        )

    if msg_type == "ping":
        ping_id = payload.get("pingId")
        if not isinstance(ping_id, int) or isinstance(ping_id, bool) or ping_id < 0:
            raise ProtocolError("Invalid pingId")
        return PingCommand(session=session, ping_id=ping_id, recv_ms=recv_ms)

    if msg_type == "stop":
        return StopCommand(session=session)

    raise ProtocolError(f"Unsupported command type: {msg_type}")


def validate_points(points: list[list[float]]) -> list[list[float]]:
    """Validate finite 21x3 landmarks and round coordinates for compact JSONL transport."""
    if not points:
        return []
    if len(points) != EXPECTED_LANDMARK_COUNT:
        raise ProtocolError(f"Expected {EXPECTED_LANDMARK_COUNT} points, got {len(points)}")
    sanitized: list[list[float]] = []
    for pt in points:
        if len(pt) != 3:
            raise ProtocolError("Each landmark must be [x, y, z]")
        x, y, z = float(pt[0]), float(pt[1]), float(pt[2])
        if not (math.isfinite(x) and math.isfinite(y) and math.isfinite(z)):
            raise ProtocolError("Non-finite landmark coordinate")
        if abs(x) > 5.0 or abs(y) > 5.0 or abs(z) > 5.0:
            raise ProtocolError("Out-of-sanity-range landmark coordinate")
        sanitized.append([round(x, 5), round(y, 5), round(z, 5)])
    return sanitized


def encode_message(payload: dict[str, Any]) -> bytes:
    """Encode an outgoing worker->host JSONL message and enforce <=16 KiB size."""
    raw = (json.dumps(payload, separators=(",", ":"), ensure_ascii=False, allow_nan=False) + "\n").encode("utf-8")
    if len(raw) > MAX_LINE_BYTES:
        raise ProtocolError("Encoded outgoing message exceeded 16 KiB cap")
    return raw
