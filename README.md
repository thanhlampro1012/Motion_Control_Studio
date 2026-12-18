# Motion Control Studio — Điều Khiển Windows Bằng Cử Chỉ Tay Qua Webcam (100% Offline)

**Phiên bản:** `v1.0.0-rc.1` (Blueprint v3.0 + Full Native Implementation `M0–M5` & `ADR 001–004`) · **Nền tảng:** Windows 11 x64 · **Ngôn ngữ giao diện:** Tiếng Việt (Mặc định) / English.

## Sản phẩm
Điều khiển Windows bằng tay qua webcam. **Chỉ một phím tắt toàn hệ thống (mặc định `Ctrl+Alt+M`, đổi được bằng cách nhấn trực tiếp)**: bật là toàn bộ cử chỉ đã cấu hình sẵn sàng; tắt là dừng tất cả nhận diện, nhả webcam, dừng worker. Không cần mở Windows Camera, không yêu cầu phím tắt riêng theo chức năng. Khi `OFF`, app chỉ ở khay hệ thống (`~45 MiB` RAM, `0%` CPU, `0` worker). Khi `ON`, ứng dụng tự chọn profile theo cửa sổ foreground, không thực thi một cử chỉ nhiều hành động cùng lúc. Tất cả xử lý local 100% trong RAM, không lưu hình/video, không mở cổng mạng (`SYS-07`), không API AI trả phí. Người dùng giữ chuột/bàn phím bình thường.

## Kiến trúc & Tính năng nổi bật đã triển khai
- **Native Host (`.NET 10 LTS` WPF, 0 NuGet bên thứ ba ở production):** `MotionControl.Core`, `MotionControl.Storage`, `MotionControl.WorkerHost`, `MotionControl.Windows`, `MotionControl.App` (`PerMonitorV2` DPI, `asInvoker` Non-Admin, biểu tượng đa độ phân giải `MotionControlStudio.ico`).
- **On-Demand Vision Worker (`Python 3.12 x64` + MediaPipe Tasks CPU float16):** Giao thức stdio JSONL v1 (`≤16 KiB/dòng`), đồng bộ độ tươi `ping`/`pong` monotonic (`RTT ≤100 ms`, `upperAge ≤250 ms`), `latest-frame slot = 1`, tự cân sáng phòng tối `CLAHE` trong RAM (`luma < 52`), nạp mô hình qua `model_asset_buffer` UTF-16 kèm kiểm định `SHA-256` chống TOCTOU (chạy tốt trên thư mục tiếng Việt có dấu).
- **Độ chính xác & An toàn (`Recognition ≠ Action`):** Bộ lọc con trỏ thích ứng `1-Euro`, hãm chống trượt tâm `Precision Pinch Assist`, khóa mở tự nhiên `Neutral ≥0.3s` / khóa nhanh `Fist ≥0.2s`, bảo vệ kép `Dual-Target Click Guard` (kiểm tra đồng thời `ForegroundWindow` và `WindowFromPoint`, tương thích vỏ Desktop `Progman`/`WorkerW` Windows 11), `Click chuột trái`, `Click chuột phải`, `Nhấp đúp`, `Kéo-thả an toàn 8 giây`, `Cuộn 2 ngón`, `Zoom 2 bàn tay` opt-in, `Tia Laser đỏ` & `Đèn rọi Spotlight` thuyết trình xuyên chuột, vòng sóng phản hồi Click (`Click Ripple`) và chỉnh âm lượng Core Audio `±3%`.
- **Dễ dùng trong 15–30 giây:** 3 nút *Bật nhanh theo nhu cầu* (Thuyết trình, Sofa Xem phim/Nhạc, Đọc Web/PDF/Ebook), 8 Preset có sẵn, quét nhanh `.exe` đang chạy, **Sân Thử Nhanh 15 Giây** có bia ngắm hồng tâm & thanh tiến độ giữ `0–100%`, phòng tập `Gesture Coach` Dry-run, học tư thế riêng `Few-Shot`, cầu nối trình duyệt `browser-extension/` (Manifest V3 qua Named Pipe cục bộ, 0 cổng mạng), song ngữ Việt/Anh, phóng chữ `100–125%`, HUD đa màn hình 3 kích thước và xuất báo cáo chẩn đoán ẩn danh offline (`.txt`).

## Lệnh Build, Kiểm thử & Đóng gói nhanh (Dành cho nhà phát triển)
```powershell
# 1. Build Release với lockfile cố định (0 warnings, 0 errors)
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -Locked

# 2. Chạy toàn bộ 53/53 bài kiểm thử tự động (Blueprint + .NET Unit/Integration + Python MediaPipe CPU)
powershell -ExecutionPolicy Bypass -File .\scripts\test.ps1 -Configuration Release

# 3. Đóng gói bản Lite (~96.5 MiB) & Standalone (~156.6 MiB) kèm SBOM.json + SHA256SUMS.txt
powershell -ExecutionPolicy Bypass -File .\scripts\package.ps1

# 4. Chạy cổng kiểm chứng sạch trên thư mục tiếng Việt có dấu & PATH tối giản
powershell -ExecutionPolicy Bypass -File .\scripts\verify-release.ps1
```
Xem thêm hướng dẫn dùng ngay cho người dùng cuối tại [QUICKSTART_VI.md](QUICKSTART_VI.md), giới hạn thiết kế tại [KNOWN_ISSUES_VI.md](KNOWN_ISSUES_VI.md) và kịch bản thử nghiệm 10 phút tại [BETA_TEST_GUIDE_VI.md](BETA_TEST_GUIDE_VI.md).

## Bắt đầu — Antigravity trước, reviewer sau
1. Giải nén folder riêng cho mỗi dự án. Mở Antigravity ở root, đọc `GEMINI.md` + `AGENTS.md`; chạy `python tools/validate_blueprint.py` (chỉ dùng cho phát triển). Chọn prompt A trong `prompts/START_HERE.md`; Antigravity khởi tạo M0 nếu chưa có repo, không khởi tạo lại nếu đang triển khai.
2. Khi có candidate commit, Antigravity bàn giao SHA, test/evidence, scope và report. Mở Codex/Claude Code ở worktree riêng cùng SHA; dùng prompt B/C. Không cùng chỉnh một working tree.
3. Review độc lập, báo cáo lỗi và ý tưởng theo `planning/REVIEW_REPORT_TEMPLATE.md`. Nếu cần sửa, claim fix rõ ràng, branch riêng, regression test và handoff; Antigravity điều phối tích hợp, agent khác xác minh patch.
4. Owner kiểm thử Windows thật theo docs/06, duyệt gate/merge. Dùng prompt D/E cho vòng sửa và retest. Chỉ tiếp tục milestone sau khi đạt gate. Không công bố app nếu mới kiểm tra tài liệu.

## Tài liệu
`docs/01_PRODUCT.md` yêu cầu P0/P1; `02_UX.md` giao diện + one hotkey; `03_ARCHITECTURE.md` host/worker/gesture FSM; `04_ROADMAP.md` milestone; `05_PERFORMANCE.md` budgets; `06_QA.md` tests; `07_RELEASE.md` packaging; `08_CONTRACTS.md` JSONL + gesture/action tables; `09_REFERENCES.md` nguồn; `contracts/` sample settings/profiles; `planning/` backlog, QA checklist, benchmark template, report, ADR; `prompts/` hướng dẫn agent. Không coi JSON mẫu là schema code đã validate.

## MVP done
Hand recognition, 1 hotkey global, mouse/click/scroll, media/volume, presentation/browser profiles, tùy chỉnh mapping trong allowlist, calibration, privacy ON/OFF, error handling, disconnect/release camera, non-admin install, đo latency/false triggers/CPU. Face/body tracking, game mapping nâng cao và custom model là P1; không mô tả là P0 hoàn thành. Không cam kết hỗ trợ mọi game/browser/tab hay mọi webcam. Không coi nhận diện camera là thay thế bàn phím hoàn toàn.

## Bản 3.0 — đọc trước khi giao task
- Antigravity viết code chính và điều phối tích hợp; Codex và Claude Code kiểm thử độc lập, đề xuất và sửa lỗi có claim. Cả ba ngang quyền chuyên môn, owner duyệt scope/merge/phát hành. Đọc `AGENTS.md`, `GEMINI.md`, `codex.md`, `CLAUDE.md`, `docs/10_AGENT_COLLABORATION.md`, `planning/AGENT_ROLES.json`. Phạm vi tính năng, công nghệ và ngân sách hiệu năng từ v2 được giữ nguyên.
- Bổ sung MVP: **Gesture Coach + context-aware media**. Gesture Coach dry-run từng cử chỉ, feedback Ready/Armed/Blocked và overlay nhỏ có ngữ cảnh. Profile browser có media bằng cử chỉ không trùng scroll khi người dùng bật tùy chọn một lần; media global session được ghi rõ, không đoán tab/video. Một hotkey tổng vẫn đủ.
- `docs/11_QUALITY_GATES.md`: gate reproducible, hardware, package, beta; `docs/12_MVP_REFINEMENT.md`: chi tiết kỹ thuật mới. `planning/TRACEABILITY.csv` nối yêu cầu/task/test; `planning/BLUEPRINT_AUDIT.md` là kết quả rà soát tài liệu, không phải app test.
- Kiểm tra consistency: `python tools/validate_blueprint.py` (developer Python 3.10+, không phải runtime app); sau đó bắt đầu M0. Không có source code ứng dụng, benchmark hoặc EXE đã build. Các số hiệu năng là target; test Windows thật mới xác nhận. Nếu có lỗi trong lúc triển khai, tạo task fix/ADR và cập nhật đồng bộ tài liệu thay vì cố giữ thiết kế không phù hợp.
