# Third-Party Notices — Motion Control Studio

Motion Control Studio runs 100% locally on Windows x64 without cloud APIs or telemetry.
Below are the third-party runtimes, libraries, and model weights bundled or referenced in builds.

## 1. Host Runtime & UI (.NET)
- **.NET Runtime / WPF (`Microsoft.NETCore.App`, `Microsoft.WindowsDesktop.App` 10.0.x)**
  - Copyright (c) .NET Foundation and Contributors
  - License: MIT License (`https://github.com/dotnet/runtime/blob/main/LICENSE.TXT`, `https://github.com/dotnet/wpf/blob/main/LICENSE.TXT`)

- **Bahianita** (headings) and **Alegreya Sans** (text), embedded in the app; Bahianita is also used by the browser extension
  - Copyright 2018 The Bahianita Project Authors; Copyright 2013 The Alegreya Sans Project Authors
  - License: SIL Open Font License 1.1 (full text in `src/MotionControl.App/Fonts/`, and in the `licenses` folder of every package)

## 2. Hand Landmark Model & Computer Vision Worker (Python x64 `onedir`)
- **Python 3.12 Runtime**
  - Copyright (c) Python Software Foundation
  - License: PSF License Version 2 (`https://docs.python.org/3.12/license.html`)
- **Google MediaPipe Tasks Python (`mediapipe 1.4.0`)**
  - Copyright 2019–2026 The MediaPipe Authors
  - License: Apache License 2.0 (`https://www.apache.org/licenses/LICENSE-2.0`)
- **MediaPipe Hand Landmarker Model (`hand_landmarker.task`, float16 v1)**
  - Source: `https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task`
  - Model Card: `https://developers.google.com/edge/mediapipe/solutions/vision/hand_landmarker#models`
  - License: Apache License 2.0 (bundled locally with SHA-256 verification in `worker/models/manifest.json`; never silently downloaded at runtime)
- **OpenCV (`opencv-contrib-python` bundled via MediaPipe wheel)**
  - Copyright (c) OpenCV Team
  - License: Apache License 2.0 (`https://opencv.org/license/`)
- **NumPy (`numpy`)**
  - Copyright (c) NumPy Developers
  - License: BSD 3-Clause License
- **FlatBuffers (`flatbuffers`) & Abseil Python (`absl-py`)**
  - Copyright (c) Google Inc.
  - License: Apache License 2.0

## 3. Build & Test Tooling (Not Distributed in Production Runtime, or Bootloader Exception)
- **PyInstaller (`pyinstaller 6.x`)**
  - License: GPL-2.0-or-later with special Bootloader Exception permitting bundling and distributing proprietary or differently-licensed applications without applying GPL to the bundled application (`https://github.com/pyinstaller/pyinstaller/blob/develop/COPYING.txt`).
- **xUnit.net & Microsoft.NET.Test.Sdk & pytest** (Development/CI test execution only; excluded from release packages)
  - Licenses: Apache License 2.0 / MIT License.
- **tf2onnx** (Build-time TFLite→ONNX graph exporter only; never shipped in runtime packages)
  - License: Apache License 2.0

## 4. Ultra-Light Native C++20 Vision Worker (`v2.0` Engine, Zero Python)
- **Microsoft ONNX Runtime (`onnxruntime-win-x64 1.32.0`)**
  - Copyright (c) Microsoft Corporation
  - Source: `https://github.com/microsoft/onnxruntime/releases/tag/v1.32.0`
  - License: MIT License (`https://github.com/microsoft/onnxruntime/blob/main/LICENSE`)
- **Exported ONNX Hand Models (`hand_detector.onnx`, `hand_landmarks_detector.onnx`)**
  - Deterministically converted during build from SHA-256-verified Google MediaPipe `hand_landmarker.task`
  - License: Apache License 2.0 (verified at startup via Windows CNG `bcrypt.dll` SHA-256)
