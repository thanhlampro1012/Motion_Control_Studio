# 01 — PRD Motion Control Studio

## Tầm nhìn
Biến webcam có sẵn thành cách điều khiển máy tính bằng cử chỉ, nhanh và an toàn. Hướng tới người xem video, nghe nhạc, trình chiếu, đọc PDF/web, và demo công nghệ. Không phải theo dõi người dùng, không yêu cầu camera bật suốt ngày. Tính năng gây ấn tượng: bấm một phím tắt tổng khi đang dùng phần mềm khác, vẫy tay để điều khiển; bấm lại là camera tắt thực sự.

## P0 — phạm vi MVP
| ID | Tính năng | Tiêu chí |
|---|---|---|
| F-M01 | Một phím tắt tổng | Ctrl+Alt+M mặc định, configurable, global hotkey; ON kích hoạt bộ nhận diện + các profile P0 đã bật; OFF dừng mọi tính năng, nhả camera; tray fallback nếu conflict |
| F-M02 | Local hand tracking | Webcam 1 tay chính, MediaPipe 21 landmarks CPU, 640×480 ~15–20 FPS; không mở app Camera; chỉ tải worker/model khi ON; no frames stored |
| F-M03 | Chuột/scroll | Point cursor, pinch click có clutch, scroll hai ngón khi phù hợp; mapping màn hình được calibration, smoothing, lost hand reset; physical mouse ưu tiên |
| F-M04 | Media | Play/pause, next/prev, system volume +/- theo profile app cho phép; cooldown/one-shot, không áp dụng mọi cử chỉ vào mọi app |
| F-M05 | Presentation/browser | Profile PowerPoint (next/prev slide) và browser/PDF scroll, media generic khi explicit enabled; auto switch theo foreground process, no tab detection claim |
| F-M06 | Custom mapping | User chọn gesture sẵn có → action trong allowlist; profile per-app, enable/disable, conflict prevention, sensitivity/calibration; không cần nhớ nhiều hotkeys |
| F-M07 | Privacy/safety | ON indicator + tray, OFF immediately block input, neutral rearm/clutch, rate limit, no privileged targets, exclude games/fullscreen unknown; lock/sleep/exit stop; no raw video/history |
| F-M08 | Calibration + onboarding | Chọn camera, left/right, mirror, vùng làm việc, dry-run (no input); guide cử chỉ tương tác, test sandbox, fail lighting/no hand có help |
| F-M09 | Error/lifecycle | Camera busy/denied/missing, worker crash/hang, device unplug, global hotkey conflict; retry explicit, no orphan worker, no stuck buttons, config recovery |
| F-M10 | Low spec | CPU model, no GPU/LLM, bounded processing, adaptive FPS; Lite/Standalone same P0; offline, no API keys/login |
| F-M11 | Gesture Coach + context-aware media | Gesture Coach dry-run từng cử chỉ, feedback Ready/Armed/Blocked và overlay nhỏ có ngữ cảnh. Profile browser có media bằng cử chỉ không trùng scroll khi người dùng bật tùy chọn một lần; media global session được ghi rõ, không đoán tab/video. Một hotkey tổng vẫn đủ. |

### P1 — không hứa ở MVP
Face landmarks/expressions, pose/body tracking (module opt-in, cân nhắc size/CPU/privacy); two-hand gesture, custom training/gesture model, virtual gamepad driver, individual game integrations nếu nhà phát triển game cho phép, browser extension per-tab YouTube/Netflix, Discord mic toggle integration, companion Desktop Pet. Các gesture/face đã từng thảo luận là hướng mở rộng, **MVP chốt hand-only** để nhẹ và đáng tin. Không điều khiển mọi game/anti-cheat; không xác định người, không thu khuôn mặt, không mở camera khi OFF. Không auto-click checkout, password, elevated tools, shell scripts.

## Luồng chính
1. Launch: tray trạng thái OFF, không worker/camera. First-run có 3 bước: chọn camera (enumeration không stream nếu có thể), chọn phím tổng, đọc hướng dẫn privacy; calibration explicit Start camera → dry-run skeleton → test gestures → stop camera, OFF. Skip vẫn có defaults, thông báo calibration nên dùng.
2. Đang mở PowerPoint/Spotify: nhấn Ctrl+Alt+M → Starting → ON indicator. Webcam chỉ lúc ON. User làm gesture neutral/clutch rồi swipe/gesture phù hợp profile; action duy nhất, hiển thị feedback nhỏ. Không cần phím tắt thứ hai hoặc mode toggle. Khi đổi foreground profile tự cập nhật; user đưa tay về neutral, không re-trigger gesture cũ.
3. Dùng chuột: chọn profile desktop/browser cho phép pointer, open palm neutral → point để di chuyển; pinch edge click chỉ sau pointer stable, không click nếu confidence thấp. Physical mouse move override; lost hand -> reset. Không drag/button hold ở P0 (click atomic) để tránh stuck.
4. Nhấn lại hotkey bất kỳ lúc nào: ngay lập tức chặn dispatch, Stop worker, release camera, indicator OFF only after verified cleanup. Nếu camera đang busy, show error và OFF/no action. Tray Stop/Exit có cùng master toggle logic, không yêu cầu hotkey riêng.

## Thành công/retention
4/5 beta hiểu one-toggle, chạy calibration và điều khiển demo trong 3 phút. 7 ngày beta: hỏi tình huống dùng thật (slide/nhạc/đọc), false positives, mệt tay, CPU/camera privacy. Không telemetry mặc định. Ưu tiên reliability > nhiều gesture; người dùng có thể dùng chuột phím bất kỳ lúc nào. Gate quantitative ở docs/05/06; không hứa thay thế chuột hoặc app camera mọi tình huống.

**Preset onboarding:** Các profile mặc định trong JSON mẫu được để disabled cho tới khi user duyệt danh sách ứng dụng ở bước setup/calibration. Wizard đề nghị bật các profile Desktop, Browser/PDF, Media và Presentation cùng lúc (chỉ một lần, cho phép bỏ chọn). Sau setup, phím tắt tổng duy nhất kích hoạt tất cả profile đã duyệt; không cần bật từng chức năng hằng ngày. Nếu Skip, chỉ Safe profile, giải thích rằng cần duyệt ứng dụng trước khi gửi OS input.

## Phạm vi v2
Chi tiết tại `docs/12_MVP_REFINEMENT.md`; feature mới bắt buộc cho full MVP, không phải P1. Không bổ sung runtime/server/API trả phí; các tính năng nâng cao vẫn P1.
