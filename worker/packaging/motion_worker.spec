# -*- mode: python ; coding: utf-8 -*-
"""PyInstaller --onedir spec for Motion Control Studio CPU worker (Windows x64)."""

from pathlib import Path
from PyInstaller.utils.hooks import collect_data_files, collect_dynamic_libs, collect_submodules

project_root = Path(SPECPATH).resolve().parents[1]
worker_root = project_root / "worker"

mp_datas = collect_data_files("mediapipe")
mp_binaries = collect_dynamic_libs("mediapipe")
mp_hidden = [
    m
    for m in collect_submodules("mediapipe.tasks.python")
    if "audio" not in m
    and "text" not in m
    and "genai" not in m
    and "benchmark" not in m
    and "metadata" not in m
    and ".test" not in m
]

datas = mp_datas + [
    (str(worker_root / "models" / "hand_landmarker.task"), "worker/models"),
    (str(worker_root / "models" / "manifest.json"), "worker/models"),
]

excludes = [
    "tkinter",
    "unittest",
    "pytest",
    "pygments",
    "matplotlib",
    "PIL",
    "fonttools",
    "sounddevice",
    "scipy",
    "pandas",
    "IPython",
    "mediapipe.tasks.python.benchmark",
    "mediapipe.tasks.python.metadata",
    "mediapipe.tasks.python.test",
]

a = Analysis(
    [str(worker_root / "__main__.py")],
    pathex=[str(project_root)],
    binaries=mp_binaries,
    datas=datas,
    hiddenimports=mp_hidden + ["cv2", "numpy", "flatbuffers", "absl"],
    hookspath=[],
    hooksconfig={},
    runtime_hooks=[],
    excludes=excludes,
    noarchive=False,
    optimize=0,
)

# Remove 39+ MiB OpenCV FFmpeg video-file codec DLL (docs/05: "No FFmpeg"; live UVC webcam uses DSHOW/MSMF)
a.binaries = [
    b for b in a.binaries
    if "opencv_videoio_ffmpeg" not in b[0].lower()
]

pyz = PYZ(a.pure)

exe = EXE(
    pyz,
    a.scripts,
    [],
    exclude_binaries=True,
    name="motion_worker",
    debug=False,
    bootloader_ignore_signals=False,
    strip=False,
    upx=False,
    console=True,
    disable_windowed_traceback=False,
)

coll = COLLECT(
    exe,
    a.binaries,
    a.datas,
    strip=False,
    upx=False,
    upx_exclude=[],
    name="motion_worker",
)
