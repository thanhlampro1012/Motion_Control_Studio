# ADR-004 — Rà Soát Ngóc Ngách Toàn Diện, Chuột Phải/Nhấp Đúp An Toàn, Song Ngữ Việt-Anh & Chuẩn Hóa Kho GitHub

- **Trạng thái:** Proposed / Implemented for Candidate Review (backward-compatible `schemaVersion: 1`)
- **Ngày:** 2026-12-18
- **Vai trò đề xuất:** Antigravity (Primary Developer & Integration Coordinator)
- **Liên quan:** `docs/01_PRODUCT.md`, `docs/02_UX.md`, `docs/07_RELEASE.md`, `docs/08_CONTRACTS.md`, `ADR-001`, `ADR-002`, `ADR-003`

## 1. Các phát hiện ngóc ngách từ đợt rà soát toàn bộ codebase

1. **Lỗi mã hóa ASCII trên đường dẫn tiếng Việt ở cầu nối trình duyệt (`WindowsDeviceAndStartupHelper.cs`):**
   - Trước đây `TryRegisterBrowserNativeMessagingHost` tạo tệp trung gian `mcs-browser-host.cmd` ghi bằng `Encoding.ASCII`, làm hỏng đường dẫn `MotionControlStudio.exe` nếu tên người dùng hoặc thư mục chứa dấu tiếng Việt, đồng thời có thể nháy cửa sổ `cmd.exe`.
   - **Khắc phục:** Trỏ trực tiếp trường `"path"` trong `browser-native-host.json` (UTF-8) tới `MotionControlStudio.exe` và nhận diện đối số `chrome-extension://` của Chromium ngay trong `App.OnStartup` (0 tệp `.cmd`, 0 nháy console, 100% Unicode).
2. **Lỗi `Dual-Target Click Guard` trên màn hình nền Windows 11 (`Progman` vs `WorkerW`):**
   - Trên Windows 11, biểu tượng ngoài Desktop thường nằm trên cửa sổ gốc `WorkerW` trong khi `GetForegroundWindow()` trả về `Progman` (cùng thuộc một `explorer.exe` PID). So sánh cứng `rootHwnd == expectedForeground.WindowHandle` khiến thao tác click icon ngoài Desktop có thể bị từ chối oan.
   - **Khắc phục:** Trong `Win32ForegroundContext.IsWindowUnderCursorMatchingForeground`, cho phép khớp khi hai cửa sổ cùng thuộc một `explorer.exe` PID và cả hai đều thuộc lớp vỏ màn hình nền (`Progman` / `WorkerW`), nhưng **vẫn chặn tuyệt đối** thanh Taskbar (`Shell_TrayWnd`, `Shell_SecondaryTrayWnd`) và mọi tiến trình khác.
3. **Ưu tiên định danh phần cứng ổn định `Camera.StableId` & An toàn CI không màn hình:**
   - Khớp `Camera.StableId` trước `Camera.Index` khi nạp danh sách webcam để cắm thêm thiết bị USB không làm nhảy sang nhầm camera.
   - Cố định `.github/workflows/ci.yml` (`pip install -r worker/requirements.lock` không dùng `--require-hashes` trên tệp pin phiên bản, `global.json` `rollForward: latestFeature`) và tạo `SBOM.json` đọc trực tiếp phiên bản thật từ `worker/requirements.lock`.

## 2. Mở rộng tính năng thực chiến dễ dùng & hoàn thiện sản phẩm

1. **Hành động `RightClick` (Chuột phải) & `DoubleClick` (Nhấp đúp) trong Typed Allowlist + Hiệu ứng Vòng Sóng Click (`Click Ripple`):**
   - Mở rộng `ActionType` thêm `RightClick` và `DoubleClick` (tùy chọn opt-in trong trình sửa Profile và Tư thế riêng; mặc định P0 giữ nguyên `Pinch → LeftClick`). Thực thi bằng cặp `SendInput` nguyên tử (0 giữ phím/nút) dưới sự bảo vệ của `Dual-Target Click Guard`.
   - Bổ sung vòng sóng phản hồi trực quan (`Click Ripple`, xuyên chuột, tự tắt sau `200 ms`, tự ẩn khi bật `ReducedMotion`) giúp người dùng đứng xa 2 mét biết ngay thao tác click vừa khớp.
2. **Song ngữ Tiếng Việt (Mặc định) / English tức thì (`AppSettings.Language`) & Thanh đo tín hiệu RAM trực tiếp:**
   - Kích hoạt trường `language` (`"vi"` mặc định, `"en"` tùy chọn) sẵn có trong schema `v1`, cho phép chuyển đổi giao diện chính, khay hệ thống và HUD ngay lập tức mà không cần khởi động lại.
   - Hiển thị trực tiếp chỉ số trong RAM (`FPS worker`, `Capture Age ms`, `IPC RTT ms`, `Độ sáng Luma`) ở tab `Thiết bị & Chất lượng` để người dùng dễ căn góc đặt webcam.
3. **Biểu tượng ứng dụng `.ico` gốc đa độ phân giải, Popup trạng thái Browser Extension & Kịch bản bộ cài Non-Admin (`Inno Setup`):**
   - Nhúng `MotionControlStudio.ico` (`16/32/48/256 px`, tự sinh từ script Python gốc `tools/generate_app_icon.py`, 0 tài nguyên bên ngoài) vào `.exe` và các cửa sổ WPF.
   - Bổ sung `popup.html` / `popup.js` và cuộn mượt vùng chứa (`ScrollUp`/`ScrollDown`) cho `browser-extension/`.
   - Cung cấp kịch bản bộ cài per-user không cần quyền Admin `packaging/installer/MotionControlStudio.iss` tách biệt mã chạy và dữ liệu `%LOCALAPPDATA%`.
