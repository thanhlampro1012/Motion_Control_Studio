# 04 — Roadmap Motion Control Studio

Ước lượng 5–10 tuần part-time nếu MediaPipe/packaging tương thích; không cam kết. M1 camera+worker và M2 false-positive là gate khó, không làm giao diện bóng bẩy trước khi chúng hoạt động. Một hotkey tổng là invariant.

| Chặng | Deliverable | Gate |
|---|---|---|
| M0 | Repo/solution, WPF OFF shell/tray, Python venv/lock, protocol fixtures, CI .NET+Python, license/model review | Build/test Windows; no camera at launch; verify wheel compatibility và model rights |
| M1 | Camera/MediaPipe CPU worker spike, JSONL landmarks, lifecycle, one global hotkey, package spike | M-01,02,03,12 phần lifecycle; actual webcam release; size/CPU/RAM/FPS on 8GB; if fail ADR before gesture work |
| M2 | Calibration + dry-run gesture FSM, hand smoothing, clutch/neutral, synthetic tests | M-04,05,06,10 in sandbox; no input yet; gesture accuracy and false positive thresholds |
| M3 | Win32/CoreAudio safe action dispatcher, context resolver, profile browser/media/PowerPoint, pointer/scroll/click, exclusions | M-06,07,08,14 actual safe window+apps; M-10 no unintended click; no arbitrary input scripts |
| M4 | Native settings/HUD/tray, one-toggle polish, profile editor, config export/import, accessibility | M-09,13 and SYS-02,03,04,10; all P0 reachable through same master switch; no face/body/game extra hotkeys |
| M5 | Lifecycle race/load/low light/weak laptop, packaging offline, clean PC, privacy review | M-01..15 + M-17/M-18 + SYS-01..10; 50 toggles, soak, package budgets, no stale action; all P0 pass |
| M6 | Beta, fix, final Lite/Standalone package, release docs/hash/license | M-16 + release checklist; user approval; label known limitations |

## Detailed execution
M0: validate Python stable Windows wheel (3.12 preferred), MediaPipe Tasks + cv2 headless or compatible dependency, official model, choose pinned packages not `latest`. M1 build `onedir` worker first; test camera missing, busy, hotkey conflict, stop under load; measure size and OFF cost. M2 implement pure FSM using synthetic landmarks first, then camera with dry-run; no SendInput until false-positive gate. M3 allowlisted actions only; verify context switch resets candidate and no physical key/mouse lockout, test generic media behavior and PowerPoint; exclude unknown games. M4 integrate polished settings, onboarding, calibration, one hotkey change, profile mapping conflict; test accessibility. M5 benchmark normal/Safe, no hidden feature removals, all process CPU/RAM, verify camera release via separate app. M6 beta users on different lighting and laptop, bugfix; only after gates release.

## Definition of done
Code + tests + manual evidence + privacy + measured budget + review. Model missing, unauthorized camera activation, any false click in neutral test, action after OFF, stuck input, orphan worker, attempts to bypass UIPI/anti-cheat = release blockers. If no Windows webcam in agent environment, mark hardware NOT RUN; request owner run script, no fake results. If packaging size exceeds target, measure actual dependency breakdown; consider smaller wheel/model or native backend via ADR, not delete P0 features silently.

## Gate bổ sung v2 (bắt buộc)
M1 thêm IPC freshness handshake spike và worker package (M-04/M-11/M-15); M3 M07 guard before any real OS input, then M14 hardening regression + opt-in browser media (M-18); M4 M15 coach/HUD (M-17); M5 regression M-01..M-15 + M-17/M-18; M6 M-16 beta. Xem backlog và docs/11; M5 bắt buộc pass mọi test P0 trừ beta, M6 test beta riêng. Không lấy task spike làm PASS tổng.

## Quy trình review v3 áp dụng cho M0–M6
Antigravity triển khai chính, tạo candidate SHA và handoff ở từng milestone; Codex/Claude Code kiểm thử độc lập, phản biện và đề xuất cải tiến, sửa lỗi trên branch riêng khi có claim xác nhận. Ít nhất một reviewer khác tác giả ở mỗi milestone, ưu tiên cả hai tại M1/M5/M6. Review lại commit tích hợp sau fix; owner chốt gate, không nhảy bước hoặc nới acceptance để đạt PASS. Xem docs/10 và prompts/START_HERE.md. Không thay đổi task IDs hay phạm vi MVP v2.
