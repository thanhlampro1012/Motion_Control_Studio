# 03 — Architecture Motion Control Studio

## Platform choice
Windows x64 native WPF .NET 10 LTS host. On-demand Python 3.12 x64 worker (pin verified stable version) using official MediaPipe Tasks Hand Landmarker CPU and OpenCV camera adapter. A single .NET UI; no Python GUI, no JS runtime, no server, no paid AI. Python worker is pragmatic for supported wheels and rapid CV iteration, but makes download bigger; M1 package spike measures real size. Native ONNX/C++ backend only after evidence and ADR (model parity, camera compatibility, license). Browser can access webcam, but cannot safely inject OS inputs outside tab without native companion; web not MVP. Don't choose Electron for hotkey/tray just to reuse web skills.

```
WPF UI/tray -> MasterController (serial desired state, generation)
  RegisterHotKey -> Toggle -> launch/stop Worker process (absolute path)
  Worker: webcam -> latest frame -> MediaPipe Hand Landmarker CPU
         -> JSONL landmarks/handedness/time only (no raw frames)
  Host: bounded latest result -> validate freshness & generation -> smoothing
       -> Gesture FSM (clutch, hold, hysteresis, rearm)
       -> ForegroundContextService -> ProfileResolver -> ActionArbiter
       -> InputDispatcher (allowlist, safety gate, rate limit, Win32/CoreAudio)
  UI polls state + skeleton only during explicit calibration; SettingsStore JSON
```
- One global `RegisterHotKey` (MOD_CONTROL|MOD_ALT|MOD_NOREPEAT, M). Register after tray init, handle WM_HOTKEY on UI message loop. Conflict show error, let user change, preserve old valid registration until new registration succeeds; unregister old and exit. No low-level keyboard hook. Master toggle updates desired state and blocks dispatch immediately when OFF, regardless of camera stop duration. Serialization using controller async lock/command channel; generation increment on every Stop/restart, stale outputs ignored. On toggle during Starting cancel, close worker; rapid toggles last intent wins. One instance per user, one worker max. Camera never ON just because app starts.
- Worker lifecycle: launch from verified app-owned path, no shell, redirected stdio (stdout JSONL only; logs stderr sanitized), process ownership Job Object kill-on-close if feasible; fallback tracked child/process tree kill + parent watchdog. `start` handshake ready only after camera and model succeed; heartbeat/timeouts, stop command, release `VideoCapture` + close landmarker in finally, exit. Host disables input before stop, timeout (2s graceful then kill; wait exit/verify camera), status Stopping until result. No orphan if host crashes; if cleanup unverified show error/no input. Lock/suspend/exit use same stop; resume OFF, never automatically re-open. No local TCP port. IPC capped, versioned, max line 16 KiB; malformed messages discarded/fail closed.
- Capture: choose webcam ID via Windows enumeration if feasible; OpenCV device index mapping validated at start (index can change, don't rely on index forever). Device name + stable ID if supported; user reselect if ambiguous. `VideoCapture` use MSMF or tested DSHOW fallback, request 640×480 @15–20 FPS (verify actual format), no retry loop; capture thread holds camera, latest-frame slot length 1; inference consumes newest, drop old frames. Video mode monotonic timestamp or live-stream with explicit frame dropping, never backlog; one hand primary, CPU only. BGR→RGB conversion once; no full resolution unnecessary copies. No raw frames leave worker, no recordings/screenshots. Skeleton for calibration from normalized landmarks. Worker sends quality, handedness, 21 x/y/z coords when confident; no face/pose model in P0. If confidence unavailable for a field, specify what score actually means, don't fabricate. No hand events periodically.
- Gesture FSM: pure host logic over normalized landmarks + time; derive pinch distance normalized by palm scale, finger extension by joint geometry, swipe by displacement/time, no raw absolute pixels. Smoothing EMA or One Euro, normalized deadzone, thresholds hysteresis; calibration sets hand/ROI. `Disarmed` -> neutral open palm stable -> `Armed` -> one candidate -> hold/confident -> `Fired/Cooldown` -> neutral rearm. Pointer mode is continuous only while point pose and armed, pinch edge triggers atomic click after stable pointer. Fist/no hand/disallowed context disarm; no automatic rearm on stale frames. One active candidate; priority safety > click > scroll > swipe > media > pointer; per-profile disjoint rules. If ambiguous two gestures, no action. No hold mouse buttons (drag P1). Model threshold + geometric/temporal quality filtering, rate limit; do not infer emotion/identity. Lost hand >150 ms clears candidate; if no results >500 ms stop input, >2 s worker heartbeat failure stop camera/worker. Tune with real tests. Natural hand movement should not trigger action without clutch; neutral is gesture, not extra shortcut.
- Profile: foreground HWND and process identity by GetWindowThreadProcessId + limited query path or verified basename; not read window titles/content, no history. Match explicit app rules; own settings/calibration, unknown/elevated/blocked, secure desktop, fullscreen unknown/game -> no input. Recheck target just before injection and after changes, reset state and cooldown, require neutral. Media system keys may affect global session; only user-enabled media profile with clear behavior; do not claim target app-specific control if OS routes media key elsewhere. Browser/PDF generic scroll; no tab/site detection. For unsupported focus/privileged/anti-cheat, fail closed; do not run as admin. Known app path can be verified, user can explicitly add safe process profile. Default unknown no action.
- Input: `SendInput` for mouse/click/wheel/key pairs; use no persistent modifier/button held P0, pair down/up atomically and track successful injection; if partial send best-effort release only injected keys; no global key-up of physical user's keys. Use physical mouse recent movement via cursor position vs expected or safe input mechanism; do not log keyboard; if input conflict pause pointer ≥500 ms. Coordinates selected monitor work area, DPI-aware physical pixel mapping and clamp; virtual screen negative offsets if using absolute coordinate system. Core Audio default volume adjustment explicit target output; cap step 2–5%, never exceed 100%, no sudden mute/unmute except allowed action. Rate limit and verify foreground right before dispatch; race remains, minimize and test. No input while dry-run. No shell, macros, text injection, file operations, admin or destructive automation.

## Target source tree
```
MotionControlStudio.sln
src/MotionControl.App/         WPF/tray/HUD/settings/calibration
src/MotionControl.Core/        master/gesture FSM, profile, action policy
src/MotionControl.Windows/     global hotkey, foreground, input, volume, power
src/MotionControl.WorkerHost/  stdio protocol/lifecycle/supervision
src/MotionControl.Storage/     settings/profile atomic JSON
worker/                       Python package, camera, landmarker, protocol
worker/tests/                 synthetic fixtures, fake camera
worker/models/                verified .task + hash/license manifest
worker/requirements.lock      pinned wheels
worker/packaging/              PyInstaller .spec, model/native data
tests/MotionControl.Core.Tests/
tests/MotionControl.Integration.Tests/
scripts/                       build/package/bench
.github/workflows/
```
Core no hardware/WPF; inject IClock, IGestureSource, IForegroundContext, IActionDispatcher, IWorkerProcess, ISettingsStore. Python tests fake capture/model, host tests fake worker and input recorder. Integration uses safe test window, actual OS input only explicit/manual, not CI on arbitrary desktop. Need tests for race toggle and context switches. Development worker Python venv only for dev; release `onedir` included in app, manifest all artifacts.

## Failure & privacy
Camera permission denied/busy/unplug -> no actions, stop/release; UI instructions. Model missing/corrupt -> validate hash, show repair/reinstall, no silent download. Frame low-confidence/hand lost -> no action; camera remains ON (user toggle; optional idle-off opt-in). Worker hang/crash -> fail closed, kill own process, status error, explicit retry. Hotkey conflict -> no hidden failure, tray works. Lock/sleep -> stop, resume OFF. Profile changes clear gestures, no stored titles. Raw camera/landmark data never written, telemetry none; logs status/error and counters only, max 5 MiB. No cloud, no face recognition. Settings import strict, no arbitrary executable or key macro. Master OFF overrides all states.

## Architecture v2
Gesture Coach dry-run từng cử chỉ, feedback Ready/Armed/Blocked và overlay nhỏ có ngữ cảnh. Profile browser có media bằng cử chỉ không trùng scroll khi người dùng bật tùy chọn một lần; media global session được ghi rõ, không đoán tab/video. Một hotkey tổng vẫn đủ. Dùng lại Core/adapters/store hiện có; thêm domain reducer/service thuần và fake-adapter tests trước UI. Chi tiết invariant và fallback trong docs/12; không thêm dependency nặng. Các thay đổi interface phải có ADR và test compatibility.
