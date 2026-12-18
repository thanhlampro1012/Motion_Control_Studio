# ADR-006: v1.1 Polish (Opt-in Sound Feedback, Battery Saver, Full Bilingual ResourceDictionary) & v2.0 Native C++20 + ONNX Runtime Worker

- **Status:** Accepted (Owner explicitly approved full implementation on 2026-12-18)
- **Date:** 2026-12-18
- **Owner / Author:** Motion Control Studio Project

## 1. Context & Motivation
After shipping `v1.0.0-rc.2`, the Owner requested implementing all four remaining product-grade enhancements:
1. **Subtle Opt-In Sound Feedback (`v1.1`, default OFF):** Gentle non-blocking audio cues when toggling Master ON/OFF or triggering discrete presentation/media actions without needing to stare at the HUD corner.
2. **Automatic Laptop Battery Saver (`v1.1`, default ON):** Automatically downgrade webcam capture to `480×360 @ 12 FPS` (`safe`) when running on laptop battery power (`ACLineStatus == 0`) while preserving full `640×480 @ 15 FPS` (`balanced`) on AC power.
3. **100% Runtime Bilingual UI (`v1.1` — `Strings.vi.xaml` & `Strings.en.xaml`):** Move UI labels, buttons, tabs, tooltips, and dialogs to WPF `ResourceDictionary` files so toggling Vietnamese ↔ English updates the entire interface immediately without restart.
4. **Native C++20 + ONNX Runtime Vision Worker (`v2.0` — `native-worker/`):** Replace the `~100–137 MiB` Python + PyInstaller runtime with a lightweight native Windows x64 C++20 worker (`Windows Media Foundation` + official Microsoft `ONNX Runtime` MIT + official Google Apache-2.0 BlazePalm/HandLandmark models converted from `worker/models/hand_landmarker.task`), preserving 100% `stdio JSONL v1` contract compatibility and reducing distribution size dramatically (`~15–20 MiB` Lite ZIP / `~40 MiB` Standalone Installer).

## 2. Decisions & Strict Safety Invariants
All core project invariants (`AGENTS.md`, `docs/01_PRODUCT.md`, `docs/08_CONTRACTS.md`, `SYS-07`) remain strictly enforced:
- **Zero new network calls, zero telemetry, zero admin rights, zero global hooks.**
- **Sound Feedback (`ISoundFeedbackPort` / `Win32SoundFeedback`):**
  - Default `SoundFeedbackEnabled = false` (strict opt-in).
  - Pure C# in-memory 16-bit 44.1 kHz PCM WAV synthesis (short harmonic ON/OFF chimes + 28 ms soft action tick) played via `winmm.dll` `PlaySoundW(SND_MEMORY | SND_ASYNC | SND_NODEFAULT)` — zero disk writes, zero third-party audio libraries, non-blocking.
- **Battery Saver (`IPowerStatusProvider` / `Win32PowerStatusProvider`):**
  - Default `AutoBatterySaverEnabled = true`.
  - Uses standard non-admin Win32 `GetSystemPowerStatus()`. When `ACLineStatus == 0` (Battery) and `AutoBatterySaverEnabled` is active, `MasterController` launches the worker with `480×360 @ 12 FPS` and exposes `IsBatterySaverActive = true` in `MasterStatusSnapshot`.
- **Full Bilingual `ResourceDictionary`:**
  - `src/MotionControl.App/Resources/Strings.vi.xaml` and `Strings.en.xaml`, dynamically swapped inside `ThemeManager.ApplyLanguage(AppSettings)`.
- **Native C++20 + ONNX Runtime Worker (`native-worker/`) & Dual-Backend Host:**
  - Optional `AppSettings.WorkerEngine` (`"auto"` default | `"native"` | `"python"`), validated by `SettingsValidator` (`schemaVersion: 1` backward-compatible, `WhenWritingNull`).
  - When `"auto"`, `WorkerLocator` prefers `native-worker\motion_worker_native.exe` if installed with verified `.onnx` models, and transparently falls back to `worker\motion_worker.exe` (Python MediaPipe CPU).
  - **Model provenance:** `tools/export_onnx_models.py` extracts `hand_detector.tflite` (`palmdetector_full_192x192`) and `hand_landmarks_detector.tflite` (`handskeleton_handflag_handedness_full`) directly from SHA-256-verified `worker/models/hand_landmarker.task` (Google Apache-2.0) and exports `.onnx` graphs + `native-worker/models/manifest.json` SHA-256 checksums.
  - **Dependencies & licenses:** Microsoft `onnxruntime-win-x64` (`v1.32.0`, MIT License, SHA-256 verified during build) + Windows OS built-in `mfplat.lib`, `mfreadwrite.lib`, `mfuuid.lib`, `bcrypt.lib`. Zero OpenCV, zero FFmpeg, zero Python runtime in native packages.
  - **Unicode & security parity:** Native worker verifies model SHA-256 via Windows CNG (`bcrypt.dll`) in memory and instantiates `Ort::Session(env, buffer.data(), buffer.size(), opts)` — 100% immune to accented Vietnamese paths and TOCTOU tampering; monitors parent PID via `OpenProcess` + `WaitForSingleObject`; enforces `latest-frame slot = 1` and exact `stdio JSONL v1` protocol (`ready`, `result`, `heartbeat`, `ping`/`pong`, `stop`, `stopped`, `error`).

## 3. Build & Verification Strategy
- Local workstation has `.NET 10 SDK` + `Python 3.12` (no local MSVC `cl.exe` / `cmake`): all `.NET` `v1.1` features, `WorkerEngine` dual-backend routing, `ResourceDictionary` switching, and `59+` automated unit/integration/Python tests are built and verified locally.
- GitHub Actions `windows-latest` (`ci.yml` + `release-package.yml`) has Visual Studio 2022 MSVC `cl.exe` + `cmake`: compiles `native-worker/motion_worker_native.exe` in Release x64, exports `.onnx` models from `hand_landmarker.task`, executes `--self-check`, `--synthetic-smoke`, and real ONNX inference validation, then builds clean-room Native Ultra-Lite ZIP + Native Standalone Installer `.exe` alongside standard Python-fallback bundles.
