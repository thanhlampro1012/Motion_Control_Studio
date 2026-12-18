"""MediaPipe Tasks Hand Landmarker CPU wrapper + manifest SHA-256 verification."""

from __future__ import annotations

import hashlib
import json
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Protocol


class ModelValidationError(RuntimeError):
    """Raised when hand_landmarker.task is missing, corrupt, or fails SHA-256 verification."""

    def __init__(self, message: str) -> None:
        super().__init__(message)
        self.code = "MODEL_INVALID"


@dataclass(frozen=True)
class HandInferenceOutput:
    hand: str | None  # 'left' | 'right' | 'unknown' | None
    points: list[list[float]]  # 21 [x, y, z] or []
    handedness_score: float | None  # Real MediaPipe handedness score only; never fabricated
    second_points: list[list[float]] | None = None


class HandTrackerEngine(Protocol):
    def open(self, num_hands: int = 1) -> None: ...
    def detect_video(self, rgb_image: Any, timestamp_ms: int) -> HandInferenceOutput: ...
    def close(self) -> None: ...


def resolve_default_manifest_path() -> Path:
    meipass = getattr(sys, "_MEIPASS", None)
    if meipass:
        bundled = Path(meipass) / "worker" / "models" / "manifest.json"
        if bundled.is_file():
            return bundled
    return Path(__file__).resolve().parent / "models" / "manifest.json"


def load_verified_model_bytes(manifest_path: Path | None = None) -> tuple[Path, bytes]:
    """Read hand_landmarker.task via UTF-16 Path API and verify SHA-256 on exact loaded bytes (TOCTOU-free & Unicode-path safe)."""
    mpath = manifest_path or resolve_default_manifest_path()
    if not mpath.is_file():
        raise ModelValidationError(f"Model manifest missing at {mpath.name}")

    try:
        manifest = json.loads(mpath.read_text(encoding="utf-8"))
    except Exception as exc:
        raise ModelValidationError("Model manifest JSON is invalid") from exc

    rel_file = manifest.get("modelFile")
    expected_sha = (manifest.get("sha256") or "").strip().lower()
    if not isinstance(rel_file, str) or not rel_file or len(expected_sha) != 64:
        raise ModelValidationError("Model manifest missing modelFile or 64-char sha256")

    model_path = (mpath.parent / rel_file).resolve()
    if not model_path.is_file():
        raise ModelValidationError(f"Bundled model file missing: {rel_file}")

    model_bytes = model_path.read_bytes()
    actual_sha = hashlib.sha256(model_bytes).hexdigest().lower()
    if actual_sha != expected_sha:
        raise ModelValidationError("Bundled model SHA-256 mismatch; repair or reinstall package")

    return model_path, model_bytes


def verify_model_against_manifest(manifest_path: Path | None = None) -> Path:
    """Verify bundled hand_landmarker.task exists and matches pinned SHA-256."""
    model_path, _ = load_verified_model_bytes(manifest_path)
    return model_path


class MediaPipeHandLandmarkerEngine:
    """Official MediaPipe Tasks CPU 1-hand landmarker in synchronous VIDEO mode."""

    def __init__(self, manifest_path: Path | None = None) -> None:
        self._manifest_path = manifest_path
        self._landmarker: Any = None
        self._last_ts_ms = 0

    def open(self, num_hands: int = 1) -> None:
        _, model_bytes = load_verified_model_bytes(self._manifest_path)

        import mediapipe as mp
        from mediapipe.tasks.python import BaseOptions
        from mediapipe.tasks.python.vision import HandLandmarker, HandLandmarkerOptions, RunningMode

        clamped_hands = 2 if num_hands >= 2 else 1
        # Use model_asset_buffer instead of model_asset_path so Windows folders with Vietnamese
        # diacritics/Unicode never fail inside MediaPipe C++ narrow ANSI std::ifstream!
        options = HandLandmarkerOptions(
            base_options=BaseOptions(
                model_asset_buffer=model_bytes,
                delegate=BaseOptions.Delegate.CPU,
            ),
            running_mode=RunningMode.VIDEO,
            num_hands=clamped_hands,
            min_hand_detection_confidence=0.55,
            min_hand_presence_confidence=0.55,
            min_tracking_confidence=0.55,
        )
        self._landmarker = HandLandmarker.create_from_options(options)
        self._last_ts_ms = 0

    def detect_video(self, rgb_image: Any, timestamp_ms: int) -> HandInferenceOutput:
        import mediapipe as mp

        if self._landmarker is None:
            return HandInferenceOutput(hand=None, points=[], handedness_score=None)

        # MediaPipe VIDEO mode requires strictly increasing integer timestamps
        ts = max(int(timestamp_ms), self._last_ts_ms + 1)
        self._last_ts_ms = ts

        mp_image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb_image)
        result = self._landmarker.detect_for_video(mp_image, ts)

        if not result.hand_landmarks or len(result.hand_landmarks[0]) != 21:
            return HandInferenceOutput(hand=None, points=[], handedness_score=None)

        landmarks = result.hand_landmarks[0]
        points = [[float(lm.x), float(lm.y), float(lm.z)] for lm in landmarks]

        hand_label = "unknown"
        handedness_score: float | None = None
        if result.handedness and result.handedness[0]:
            cat = result.handedness[0][0]
            raw_name = (cat.category_name or "").strip().lower()
            if raw_name in ("left", "right"):
                hand_label = raw_name
            if cat.score is not None:
                handedness_score = round(float(cat.score), 4)

        second_points: list[list[float]] | None = None
        if len(result.hand_landmarks) >= 2 and len(result.hand_landmarks[1]) == 21:
            second_points = [[float(lm.x), float(lm.y), float(lm.z)] for lm in result.hand_landmarks[1]]

        return HandInferenceOutput(
            hand=hand_label,
            points=points,
            handedness_score=handedness_score,
            second_points=second_points,
        )

    def close(self) -> None:
        lm, self._landmarker = self._landmarker, None
        if lm is not None:
            try:
                lm.close()
            except Exception:
                pass
