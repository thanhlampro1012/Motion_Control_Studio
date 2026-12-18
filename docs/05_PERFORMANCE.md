# 05 — Performance budgets Motion Control Studio (target, chưa đo)

Baseline Win11 x64, 4 logical CPU threads, 8 GB RAM, iGPU, SSD, integrated 720p webcam, indoor lighting. No GPU requirement, use CPU model. Also test 16 GB newer laptop, USB webcam. OFF should be near zero work. Larger than Desktop Pet due to Python/native ML runtime; transparent about download.

| Metric | Target | Gate |
|---|---|---|
| Host-only Lite ZIP | ≤20 MiB | Report only; not usable full app without worker |
| Full Lite ZIP including worker/model | ≤140 MiB | P0 target; assumes .NET Runtime already installed; size actual dependency breakdown |
| Full Standalone ZIP | ≤220 MiB | P0 target; includes .NET runtime, worker, model; user no Python install |
| Installed full standalone | ≤450 MiB | Target, report actual; no hidden downloads |
| OFF cold launch tray | p95 ≤3 s | No model load/worker/camera |
| OFF RAM / CPU | ≤80 MiB working set / ≤1% avg | P0; no worker process, no camera frames |
| ON total RAM / CPU | ≤300 MiB / ≤25% average total CPU | P0 target; host+worker; Safe CPU ≤18% target |
| ON warm toggle to tracking ready | p95 ≤3 s, first cold ≤5 s | P0 target; camera backend/model actual; timeout with error ≤8s |
| Toggle OFF dispatch stop | <100 ms p95 from hotkey handler; no new action after OFF gate | P0 safety; camera release p95 ≤2 s, forced cleanup ≤5 s or error/no actions |
| Recognition throughput | Balanced 15–20 effective FPS, Safe ≥10 FPS | P0: latest-frame drop, not processing backlog; requested webcam FPS not assumed actual |
| Frame received → dispatch | p95 ≤150 ms excluding deliberate hold/cooldown | P0 target; cursor continuous; report external gesture-to-effect too |
| Intentional action accuracy | ≥90% correct attempts each supported gesture/profile in normal light (3 users×30 attempts) | P0, report per gesture/user/condition; poor light may reject |
| False triggers | 0 accidental clicks and ≤1 other unintended action per 10min neutral per user; 0 new dispatch after OFF gate/blocked | P0; no hidden filtering of trials; fail tune safety |
| Soak 60 min + 50 toggles | no orphan, no stuck input, no camera held; post-warmup ON RAM growth ≤25 MiB; OFF baseline returns within 20 MiB | P0 |

## Optimization strategy
- Camera capture request 640×480 @15–20 FPS, if backend actual 720p downscale inference once, don't queue all frames. Safe 320×240 or 480×360 @10–15 FPS if calibration/accuracy still pass; choose adaptive quality based on measured inference p95 and no-hand state, not remove gestures. One hand model; use model tracking between detections; don't run face/body or multiple models. CPU delegate; thread count if API supports (benchmark), no GPU-only ops. No torch/TensorFlow full package if MediaPipe wheel works; inspect actual dependencies; avoid installing duplicate cv2 packages. No FFmpeg/LLM/web runtime. Pin model version/hash and package assets locally, no download on each launch.
- Worker lifecycle on demand: OFF process gone, Python RAM released; no polling camera; host tray event loop only. ON latest frame slot 1, result slot 1; action gate freshness ≤250 ms and heartbeat, no stale results from old session. JSONL max 16 KiB, 10–20 messages/s, no frame image; host skeleton UI only calibration ~10 FPS; HUD event-driven. Serialize bounded commands. Smoothing and geometric calculations small; no ML model in host. Stop captures immediately through cancel; if backend hangs, kill own worker after timeout. Avoid busy-loop retry and logging each frame.
- FPS reduction under load with hysteresis (e.g. if inference p95 >70% frame interval for 5s, reduce target; recover after 15s), keep all P0 actions and re-calibrate thresholds using timestamps not frame count. Low power mode lower FPS may increase response delay; show quality mode, allow adjust. Reject poor light/no hand; don't raise confidence claims. No camera warm keepalive OFF. Auto idle-off only opt-in, default off; do not surprise user.
- Packaging: PyInstaller one-folder avoids repeated extraction, Google official recipe collect-all mediapipe then inspect actual included modules; remove only after clean-PC regression. Build release x64, no venv/source/test assets. Lite FDD host still bundles worker/models; Standalone SCD host. Compare compressed bytes and installed bytes. Don't use unsafe compression or custom DLL stripping, no silent downloads. Optional P1 models separate, signed/hash/license, no GPU requirement for P0.

## Measurement
3 repeats of OFF 60s, ON 5min idle/no hand, tracking, full cursor/media actions, Safe; CPU/RAM include host and worker; timestamp stage durations capture→inference→dispatch, frame age and drops; at least 30 actions/gesture; external measurement when possible. Test actual webcam indicator and other app capture after OFF, 50 toggles and stop during initialization. Record results with `planning/BENCHMARK_TEMPLATE.csv`. If CPU or size fail, profile and choose reduced resolution/threads, package pruning validated, or native backend ADR. Keep P0 functionality; don't claim 4 GB support without test. Benchmarks target not guarantee, camera driver and lighting impact quality.

## Budget bổ sung v2
Coach/HUD dùng data landmarks hiện có, no second model, no retained frames; render ≤10Hz trong coach, hidden no UI updates. Handshake ping/pong ≤1/5s ngoài heartbeat, bounded. Test added pose in Safe and Balanced; giữ CPU/RAM targets, no added hotkey or model.
Đo thêm khi chạy cùng trình duyệt/Office trên máy baseline 8 GB; 4 GB chỉ exploratory. Tất cả số là target chưa đo. Xem docs/11 cách lấy p95 và tổng download thực.
