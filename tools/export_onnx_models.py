"""
Deterministic build-time converter: extracts official Google Apache-2.0 TFLite graphs
(hand_detector.tflite + hand_landmarks_detector.tflite) from SHA-256-verified
worker/models/hand_landmarker.task and exports ONNX models + manifest.json for
native-worker (Motion Control Studio v2.0 C++20 + ONNX Runtime).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def verify_source_task(task_path: Path, task_manifest_path: Path) -> str:
    actual = sha256_file(task_path)
    if task_manifest_path.exists():
        manifest = json.loads(task_manifest_path.read_text(encoding="utf-8"))
        expected = manifest.get("sha256", "").strip().lower()
        if expected and actual.lower() != expected:
            raise RuntimeError(
                f"Source hand_landmarker.task SHA-256 mismatch! expected={expected}, actual={actual}"
            )
    return actual


def convert_tflite_to_onnx(tflite_path: Path, onnx_path: Path, opset: int = 15) -> None:
    cmd = [
        sys.executable,
        "-m",
        "tf2onnx.convert",
        "--tflite",
        str(tflite_path),
        "--output",
        str(onnx_path),
        "--opset",
        str(opset),
    ]
    print(f"==> Converting {tflite_path.name} -> {onnx_path.name} (opset {opset})...")
    proc = subprocess.run(cmd, capture_output=True, text=True)
    if proc.returncode != 0:
        raise RuntimeError(
            f"tf2onnx conversion failed for {tflite_path.name} (rc={proc.returncode}):\n"
            f"STDOUT:\n{proc.stdout[-1500:]}\nSTDERR:\n{proc.stderr[-1500:]}"
        )


def inspect_onnx_with_ort(onnx_path: Path) -> dict:
    try:
        import onnxruntime as ort  # type: ignore
    except ImportError:
        return {}
    sess = ort.InferenceSession(str(onnx_path), providers=["CPUExecutionProvider"])
    return {
        "inputs": [{"name": i.name, "shape": list(i.shape), "type": i.type} for i in sess.get_inputs()],
        "outputs": [{"name": o.name, "shape": list(o.shape), "type": o.type} for o in sess.get_outputs()],
    }


def main() -> int:
    parser = argparse.ArgumentParser(description="Export verified ONNX hand models from hand_landmarker.task")
    parser.add_argument("--task", default="worker/models/hand_landmarker.task", help="Path to hand_landmarker.task")
    parser.add_argument("--task-manifest", default="worker/models/manifest.json", help="Path to task manifest.json")
    parser.add_argument("--out-dir", default="native-worker/models", help="Output directory for .onnx + manifest.json")
    parser.add_argument("--opset", type=int, default=15, help="ONNX opset version (default 15)")
    args = parser.parse_args()

    task_path = Path(args.task).resolve()
    task_manifest = Path(args.task_manifest).resolve()
    out_dir = Path(args.out_dir).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)

    source_sha = verify_source_task(task_path, task_manifest)
    print(f"Verified source task SHA-256: {source_sha}")

    models_meta: dict[str, dict] = {}
    required_entries = [
        ("hand_detector.tflite", "hand_detector.onnx"),
        ("hand_landmarks_detector.tflite", "hand_landmarks_detector.onnx"),
    ]

    with tempfile.TemporaryDirectory(prefix="mcs_tflite_extract_") as tmp:
        tmp_dir = Path(tmp)
        with zipfile.ZipFile(task_path, "r") as zf:
            for tflite_name, onnx_name in required_entries:
                extracted = tmp_dir / tflite_name
                extracted.write_bytes(zf.read(tflite_name))
                onnx_out = out_dir / onnx_name
                convert_tflite_to_onnx(extracted, onnx_out, opset=args.opset)
                info = inspect_onnx_with_ort(onnx_out)
                models_meta[onnx_name] = {
                    "sha256": sha256_file(onnx_out),
                    "sizeBytes": onnx_out.stat().st_size,
                    "sourceEntry": tflite_name,
                    "io": info,
                }
                print(f"  OK {onnx_name}: {onnx_out.stat().st_size:,} bytes | sha256={models_meta[onnx_name]['sha256']}")

    manifest_out = {
        "schemaVersion": 1,
        "license": "Apache-2.0 (converted directly from official Google MediaPipe hand_landmarker.task)",
        "sourceTaskSha256": source_sha,
        "opset": args.opset,
        "models": models_meta,
    }
    manifest_path = out_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest_out, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote verified manifest: {manifest_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
