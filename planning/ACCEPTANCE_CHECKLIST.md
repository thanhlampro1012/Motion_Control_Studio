# Acceptance checklist — trạng thái kiểm thử tự động & chờ kiểm thử phần cứng / review độc lập

Chỉ đánh dấu `[x]` khi có đủ cả kiểm thử phần cứng thực tế và review độc lập. PASS không đồng nghĩa build success. Test procedure trong docs/06_QA.md. Task status trong BACKLOG.csv.

## Test IDs
- [ ] M-01 — NOT RUN (Automated OFF launch & 0-worker verified in `artifacts/qa/clean_package_verification.json`; physical webcam LED manual check pending Owner)
- [ ] M-02 — NOT RUN (Automated 50 rapid toggles, single-worker cap & conflict slot preservation PASS in `StorageAndMasterLifecycleTests`; manual hotkey hold pending Owner)
- [ ] M-03 — NOT RUN (Automated `CAMERA_BUSY`, `MODEL_INVALID` & timeout teardown PASS in `worker/tests` + `StorageAndMasterLifecycleTests`; physical USB unplug pending Owner)
- [ ] M-04 — NOT RUN (Automated synthetic replay, stale >250ms, non-monotonic seq & >16KiB pre-parse rejection PASS in `IpcFreshnessAndGestureFsmTests` & `RealSubprocessAndWin32IntegrationTests`; awaiting independent review)
- [ ] M-05 — NOT RUN (Automated `palmSpan` normalization across 3 scales, left/right & mirror PASS in `IpcFreshnessAndGestureFsmTests`; physical lighting manual test pending Owner)
- [ ] M-06 — NOT RUN (Automated Neutral clutch, Point dwell, atomic Pinch click, TwoFingerScroll & Fist disarm PASS; manual test window pending Owner)
- [ ] M-07 — NOT RUN (Automated media/presentation profiles & foreground context switch reset PASS in `RealSubprocessAndWin32IntegrationTests`; manual PowerPoint/Spotify check pending Owner)
- [ ] M-08 — NOT RUN (Automated elevated/UIPI, secure desktop, own-app & fullscreen-unknown block PASS in `StorageAndMasterLifecycleTests`; manual UAC/lock check pending Owner)
- [ ] M-09 — NOT RUN (Automated typed allowlist, conflict rejection, >256KiB cap & OFF-only import PASS in `ContractsAndValidatorTests` + `StorageAndMasterLifecycleTests`; awaiting independent review)
- [ ] M-10 — NOT RUN (Automated 10-min 12,000-frame neutral/typing/occlusion simulation PASS with 0 false clicks; 3 human users × 30 trials pending Owner)
- [ ] M-11 — NOT RUN (Measured MediaPipe CPU p50=11.83ms, p95=18.76ms, ON WS ~214.7MiB in `artifacts/qa/cpu_inference_benchmark.json`; 8GB baseline laptop physical webcam test pending Owner)
- [ ] M-12 — NOT RUN (Automated OFF gate <1ms cutoff, 50 toggles & Windows Job Object cleanup PASS; 60-min physical soak pending Owner)
- [ ] M-13 — NOT RUN (Automated `Calibrating` dry-run 0-dispatch gate PASS in `StorageAndMasterLifecycleTests`; manual wizard visual check pending Owner)
- [ ] M-14 — NOT RUN (Automated >22px physical mouse override >=500ms pause & rearm PASS in `StorageAndMasterLifecycleTests`; multi-monitor manual check pending Owner)
- [ ] M-15 — NOT RUN (Packaged `Standalone` 156.58 MiB & `Lite` 96.45 MiB tested without Python/SDK in PATH in `artifacts/qa/pre_release_gate_report.json`; dedicated clean Windows VM test pending Owner)
- [ ] M-16 — NOT RUN; evidence: Pending M6 5-user beta (`planning/BETA_TEMPLATE.csv`)
- [ ] SYS-01 — NOT RUN (Standalone ZIP verified with stripped PATH `C:\Windows\System32` only; clean non-dev PC verification pending Owner)
- [ ] SYS-02 — NOT RUN (Single-instance Mutex + `--smoke-off-check` & `--tray` exit verified 0 leftover processes; manual double-launch check pending Owner)
- [ ] SYS-03 — NOT RUN (Automated corrupt JSON quarantine, `.bak` auto-recovery & future `schemaVersion=99` non-overwrite PASS in `StorageAndMasterLifecycleTests`; awaiting independent review)
- [ ] SYS-04 — NOT RUN (`PerMonitorV2` manifest, min 760×520 ScrollViewer & visible focus styles implemented; manual 100–200% DPI visual check pending Owner)
- [ ] SYS-05 — NOT RUN (`WM_WTSSESSION_CHANGE` & `WM_POWERBROADCAST` hooks implemented; physical sleep/resume test pending Owner)
- [ ] SYS-06 — NOT RUN (Schema preservation & `--uninstall-cleanup` HKCU startup removal implemented; manual upgrade/rollback check pending Owner)
- [ ] SYS-07 — NOT RUN (Zero network client APIs in codebase + 0 active TCP sockets verified in `artifacts/qa/pre_release_gate_report.json`; Wireshark/Firewall long-run audit pending Owner)
- [ ] SYS-08 — NOT RUN (Verified extraction & execution of frozen worker + host in accented path `_temp\Kiểm Chứng Phát Hành Có Dấu 2026\Motion Control Studio` with 0 PDBs, 0 FFmpeg DLLs, `SBOM.json`, `KNOWN_ISSUES_VI.md`, SHA-256 sums & `THIRD_PARTY_NOTICES.md`; awaiting independent review)
- [ ] SYS-09 — NOT RUN (Write-through temp file + `File.Replace` atomic swap & quarantine recovery PASS; mid-write crash test pending Owner)
- [ ] SYS-10 — NOT RUN (All P0 tabs/controls wired to real services, 0 P1 placeholder buttons; manual UI walkthrough pending Owner)

- [ ] M-17 — NOT RUN (Gesture Coach 3-step dry-run + labeled synthetic demo implemented & 0-dispatch verified; manual onboarding walkthrough pending Owner)
- [ ] M-18 — NOT RUN (Disjoint `palmHoldMedia` browser opt-in, Dual-Target Click Guard & monotonic IPC upper-age <=250ms PASS in `MotionControl.Core.Tests`; manual multi-window click guard test pending Owner)

## Milestone gates
- [ ] M0 — IN REVIEW (Antigravity candidate ready; awaiting Codex/Claude Code review & Owner gate); reviewer/evidence: `scripts/build.ps1`, `scripts/test.ps1`
- [ ] M1 — IN REVIEW (Worker IPC + Job Object + `onedir` package measured; awaiting physical webcam & Codex/Claude Code review); reviewer/evidence: `artifacts/qa/package_sizes.json`
- [ ] M2 — IN REVIEW (Calibration + Gesture FSM + 10-min synthetic 0-false-click gate PASS; awaiting independent review); reviewer/evidence: `IpcFreshnessAndGestureFsmTests.cs`
- [ ] M3 — IN REVIEW (Win32/CoreAudio dispatcher + Dual-Target Click Guard + browser opt-in media PASS; awaiting independent review); reviewer/evidence: `StorageAndMasterLifecycleTests.cs`
- [ ] M4 — IN REVIEW (WPF Tray/HUD/Settings/Profile Editor/Gesture Coach implemented; awaiting independent UI/accessibility review); reviewer/evidence: `src/MotionControl.App/`
- [ ] M5 — IN REVIEW (53/53 automated tests PASS, `Lite` 96.45 MiB & `Standalone` 156.58 MiB verified in accented Vietnamese path via `scripts/verify-release.ps1`; awaiting 60-min hardware soak & 8GB laptop test); reviewer/evidence: `artifacts/qa/pre_release_gate_report.json`
- [ ] M6 — chưa hoàn thành; reviewer/evidence: Pending M6 beta (`M13`)

## Release
- [ ] Performance budgets trên máy yếu + máy phổ thông (CSV evidence)
- [ ] Clean Windows offline + Lite/Standalone release, checksum, license
- [ ] Privacy/security review; no P0/P1 release-blocking bugs
- [ ] User/beta review; owner approval; known limitations documented
- [ ] Changelog, version tag, install/uninstall/rollback guide
- [ ] v2 feature traceability, independent review, same release commit tested
- [ ] Antigravity primary; Codex/Claude Code independent review/fix claims; equal technical authority, no unapproved scope changes

- [ ] Review report đúng candidate SHA; fix claim và worktree riêng; patch được agent khác kiểm tra trên integrated SHA
- [ ] Mỗi milestone có ít nhất một reviewer độc lập; M1/M5/M6 ưu tiên cả hai, nếu thiếu ghi lý do; owner sign-off
