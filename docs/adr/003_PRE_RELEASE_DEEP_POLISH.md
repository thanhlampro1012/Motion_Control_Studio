# ADR-003 — Chuỗi 6 Pha Hoàn Thiện Sâu & Tối Ưu Độ Dễ Dùng Trước Phát Hành (Pre-Release Deep Polish)

- **Trạng thái:** Proposed / Implemented for Candidate Review (backward-compatible `schemaVersion: 1`)
- **Ngày:** 2026-12-18
- **Vai trò đề xuất:** Antigravity (Primary Developer & Integration Coordinator)
- **Liên quan:** `docs/02_UX.md`, `docs/06_QA.md`, `docs/07_RELEASE.md`, `docs/08_CONTRACTS.md`, `ADR-001`, `ADR-002`

## 1. Bối cảnh & Phát hiện rà soát sâu trước phát hành

Sau khi hoàn thành chuỗi `M0–M5` và các tính năng cạnh tranh miễn phí (`ADR-001`, `ADR-002`), quá trình rà soát mã nguồn dòng-từng-dòng đối chiếu với `docs/02_UX.md` và `docs/07_RELEASE.md` đã phát hiện 6 nhóm điểm cần mài giũa sâu để sản phẩm vận hành mượt mà, dễ hiểu ngay lần đầu và không còn góc cạnh thô ráp khi phát hành:

1. **Đổi phím tắt tổng & Đồng bộ OS trực tiếp (`Pha R1`):**
   - Khung đổi phím tắt hiện tại bắt người dùng tích từng ô `Ctrl/Alt/Shift` và cuộn danh sách 48 phím (thiếu `Win`), thay vì cho phép **nhấn trực tiếp tổ hợp phím muốn dùng** (Press-to-Capture).
   - Khi Windows đổi chế độ Sáng/Tối (`AppsUseLightTheme`) hoặc cắm/rút màn hình phụ khi ứng dụng đang mở, giao diện và vị trí HUD chưa tự cập nhật tức thì.
2. **Đa khả tiếp cận, Dark Mode đồng bộ, Cỡ chữ & Giảm chuyển động (`Pha R2`):**
   - `docs/02_UX.md` yêu cầu hỗ trợ **text scale**, **reduced motion**, **chọn kích thước/góc HUD**, và điều hướng bàn phím đầy đủ.
   - Trong `App.xaml`, mới chỉ có `Button` dùng token màu; các điều khiển `TextBox`, `ComboBox`, `ListBox`, `CheckBox`, `RadioButton`, `TabControl`/`TabItem` ở chế độ Tối (Dark Mode) cần style đồng nhất để đạt độ tương phản `≥ 4.5:1` và vòng focus rõ ràng.
3. **Thanh tiến độ giữ cử chỉ (`HoldProgress`), Gán tư thế cá nhân trên UI & Bảo vệ thay đổi chưa lưu (`Pha R3`):**
   - Các cử chỉ giữ (`Neutral 0.3s`, `Victory 0.4s`, `Thumb 0.4s`, `PalmHold 0.5s`, `TimedDrag 0.42s`, `CustomPose 0.4s`) chưa trả về tỷ lệ tiến độ `0..100%`, khiến người mới chưa thấy nhịp đếm trực quan.
   - Người dùng đã có thể huấn luyện `Few-Shot Personal Pose` trong Gesture Coach, nhưng bảng ánh xạ trong `MainWindow` chưa hiển thị dòng gán hành động cho các tư thế cá nhân này theo từng profile, cũng như chưa cảnh báo khi chuyển profile lúc có thay đổi chưa lưu hoặc khôi phục riêng 1 profile.
   - Trong `CalibrationCoachWindow`, bấm *Bật Camera Tập Thử* trước đây ghi sớm cấu hình nháp xuống đĩa trước khi bấm *Hoàn tất & Lưu*, và mở Coach khi đang `ON` chưa hỏi xác nhận dừng điều khiển (`docs/02_UX.md`).
4. **Sân Thử Nhanh có Bia Ngắm Trực Quan & Khắc phục lỗi 1-chạm (`Pha R4`):**
   - Sân Thử Nhanh (`15s Arena`) mới hiển thị tọa độ chữ `X%/Y%` thay vì có **khung tâm ngắm & con trỏ ảo chuyển động mượt** theo thời gian thực.
   - Thanh thông báo lỗi (`CAMERA_DENIED`, `CAMERA_BUSY`, `CAMERA_MISSING`, `HOTKEY_CONFLICT`) cần có **nút hành động 1-chạm** ngay cạnh thông báo (mở quyền Camera Windows, quét chọn camera khác, mở ô thu phím tắt, thử bật lại).
5. **Gia cố đa màn hình DPI hỗn hợp, Tray bất đồng bộ & Xuất chẩn đoán ẩn danh (`Pha R5`):**
   - `HudOverlayWindow` đang lấy `SystemParameters.WorkArea` (chỉ màn hình chính) thay vì định vị theo đúng màn hình được chọn trong `Calibration.MonitorId` có quy đổi Per-Monitor DPI.
   - Sự kiện click khay hệ thống dùng `Dispatcher.Invoke(async ...)` cần chuyển sang `Dispatcher.InvokeAsync` để tránh nghẽn vòng lặp thông điệp `WndProc`.
   - Bổ sung tính năng **Xuất báo cáo chẩn đoán ẩn danh cục bộ (Offline `.txt`)** phục vụ kiểm thử Beta (`M13`, `docs/07_RELEASE.md`): tự động che tên thư mục người dùng (`<USER>`), 0 kết nối mạng, 0 gửi tự động.
6. **Bộ tài liệu đóng gói phát hành, SBOM & Kiểm chứng đường dẫn tiếng Việt có dấu (`Pha R6`):**
   - Tích hợp tự động `SBOM.json`, `KNOWN_ISSUES_VI.md`, `BETA_TEST_GUIDE_VI.md`, `QUICKSTART_VI.md`, `THIRD_PARTY_NOTICES.md` vào cả hai gói `Lite` và `Standalone`.
   - Bổ sung script cổng kiểm định phát hành `scripts/verify-release.ps1` và bài kiểm thử tự động chạy trên **đường dẫn tiếng Việt có dấu + khoảng trắng** và kiểm chứng **0 cổng mạng TCP/UDP (`SYS-07`)**.

## 2. Quyết định kiến trúc & Mở rộng hợp đồng tương thích ngược

- Giữ nguyên `schemaVersion: 1` cho `settings.json` và `profiles.json`. Ba tùy chọn khả tiếp cận mới trong `PrivacySettings` / `AppSettings` đều là trường tùy chọn (`[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`), mặc định `null` tương đương chuẩn gốc:
  - `AppSettings.UiTextScale` (`double?`: `1.0`, `1.15`, `1.25`; hợp lệ trong `[0.9 .. 1.35]`).
  - `AppSettings.ReducedMotion` (`bool?`: khi `null` tự đọc theo `SystemParameters.ClientAreaAnimation == false` của Windows).
  - `PrivacySettings.HudScale` (`string?`: `"compact"` `228×44`, `"normal"` `256×52`, `"large"` `312×64`).
- Mở rộng `GestureFsmDecision` với thuộc tính `double HoldProgress = 0.0` (`[0.0 .. 1.0]`) tính toán xác định trong `MotionControl.Core`, không ảnh hưởng giao thức JSONL worker.
- Mở rộng `MasterController.StartCalibrationAsync(AppSettings? transientDraftSettings = null, ProfilesDocument? transientDraftProfiles = null)` chỉ giữ bản nháp trong RAM suốt phiên Dry-run và xóa sạch khi `StopAsync`, đảm bảo `Cancel (Esc)` không bao giờ ghi đè cấu hình trên đĩa.
- **Sửa lỗi nghiêm trọng đường dẫn tiếng Việt trong MediaPipe C++ (`worker/landmarker.py`):** Phát hiện thực nghiệm qua `scripts/verify-release.ps1` cho thấy `BaseOptions(model_asset_path=...)` của MediaPipe C++ trên Windows gọi `std::ifstream` mã ANSI hẹp nên ném `FileNotFoundError` khi người dùng giải nén ứng dụng vào thư mục có dấu tiếng Việt (ví dụ `Tải xuống\Kiểm Chứng Có Dấu`). Đã chuyển sang đọc byte bằng Python UTF-16 `Path.read_bytes()`, kiểm tra `SHA-256` trực tiếp trên bộ đệm RAM (loại bỏ hoàn toàn lỗ hổng TOCTOU) và nạp qua `BaseOptions(model_asset_buffer=model_bytes)`.

## 3. Bảo toàn tuyệt đối 5 Bất biến dự án

1. **Một phím tắt tổng duy nhất (`Ctrl+Alt+M` mặc định):** Các phím tắt thao tác nhanh trong cửa sổ (`Ctrl+S`, `F1`, `Esc`) chỉ hoạt động nội bộ khi cửa sổ Cài đặt đang focus; tuyệt đối không đăng ký thêm bất kỳ `RegisterHotKey` toàn cục nào.
2. **Camera ON chỉ khi người dùng chủ động bật hoặc tập thử:** Sân Thử và Coach luôn dry-run 100% RAM, tự nhả camera khi đóng tab/cửa sổ, không lưu khung hình.
3. **Recognition ≠ Action:** Mọi hành động (kể cả gán tư thế cá nhân) bắt buộc thuộc `ActionType` allowlist an toàn, qua khóa `Neutral ≥300 ms` và `Dual-Target Click Guard`.
4. **Zero Stuck Input & Fail-Closed:** Giữ nguyên cơ chế chỉ nhả phím/chuột do chính ứng dụng tiêm.
5. **100% Offline, Non-Admin, 0 NuGet bên thứ ba trong production:** Xuất báo cáo chẩn đoán và SBOM hoạt động thuần cục bộ, 0 socket mạng.
