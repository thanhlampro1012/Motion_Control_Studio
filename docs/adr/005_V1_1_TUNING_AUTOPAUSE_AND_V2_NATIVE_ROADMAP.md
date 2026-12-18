# ADR-005 — Tinh Chỉnh Ngưỡng Cử Chỉ Nâng Cao, Tự Tạm Nghỉ Khi Gõ Phím (Zero-Hook) & Lộ Trình Native C++20 (`v1.0.0-rc.2` / `v1.1` → `v2.0`)

- **Trạng thái:** Proposed / Implemented for `v1.0.0-rc.2` (backward-compatible `schemaVersion: 1`)
- **Ngày:** 2026-12-18
- **Vai trò đề xuất:** Antigravity (Primary Developer & Integration Coordinator)
- **Liên quan:** `AGENTS.md`, `docs/02_UX.md`, `docs/05_PERFORMANCE.md`, `docs/07_RELEASE.md`, `ADR 001–004`

## 1. Các cải tiến thực chiến hoàn thiện trong `v1.0.0-rc.2` (`v1.1` Nhóm 2)

1. **Tự động tạm nghỉ khi gõ phím vật lý (`Keyboard Auto-Pause` — 100% Zero-Hook, 0 Keylogger):**
   - **Vấn đề:** Khi người dùng bật `Ctrl + Alt + M` để đọc tài liệu/code rồi đặt tay xuống gõ bàn phím trước webcam, bàn tay chuyển động phía trên phím có thể vô tình kích hoạt cử chỉ.
   - **Giải pháp tuân thủ tuyệt đối nguyên tắc an toàn (`docs/07_RELEASE.md` — No Hooks):** Tuyệt đối **không** dùng `SetWindowsHookEx(WH_KEYBOARD_LL)` hay đọc mã phím. Ứng dụng sử dụng duy nhất API Win32 chính thống `GetLastInputInfo()` (chỉ trả về 1 số tick `dwTime` của thao tác người dùng gần nhất, không biết phím gì được nhấn), kết hợp bộ lọc `LastSelfInjectedTickMs` từ `Win32ActionDispatcher` (cửa sổ lọc phản hồi `90 ms`) để phân biệt chính xác thao tác gõ phím/chuột vật lý thật sự với lệnh do ứng dụng tiêm. Khi phát hiện thao tác vật lý mới, `GestureFsm` tự tạm khóa cử chỉ **`1.5 giây`** (có thể tắt/bật ở tab *Thiết bị & Chất lượng*).
2. **Bộ thanh trượt tinh chỉnh ngưỡng cử chỉ nâng cao (`Advanced Gesture Tuning`, tương thích ngược `schemaVersion: 1`):**
   - Tất cả là trường tùy chọn (`WhenWritingNull`), giữ nguyên mặc định P0 khi `null`:
     - `keyboardAutoPauseEnabled` (`bool?`, mặc định `true`)
     - `pinchThreshold` (`double?`, `[0.14 .. 0.28]`, mặc định `0.20` — tỷ lệ khoảng cách trỏ-cái / `palmSpan`)
     - `swipeDistanceThreshold` (`double?`, `[0.16 .. 0.34]`, mặc định `0.22` — quãng đường vuốt chuẩn hóa ROI)
     - `scrollSpeedMultiplier` (`double?`, `[0.50 .. 2.00]`, mặc định `1.00`, biên độ bánh xe chuột kẹp cứng trong `[-240 .. 240]`)
     - `spotlightRadiusDip` (`int?`, `[80 .. 200]`, mặc định `118 DIP` — bán kính chùm Đèn rọi Spotlight thuyết trình)
   - Giao diện đặt gọn trong `Expander` thu gọn mặc định ở tab *Thiết bị & Chất lượng* kèm nút **Khôi phục ngưỡng chuẩn** để không làm rối người dùng mới.
3. **Dọn sạch 2 chi tiết UI nhỏ & Nâng cấp CI lên 100% Node 24:**
   - Rút gọn nhãn ComboBox Preset gọn gàng + bổ sung `ToolTip` mô tả đầy đủ để không bị cắt chữ trên màn hình `1366×768`.
   - Nâng cấp `actions/upload-artifact@v5` → **`actions/upload-artifact@v6`** (`node24`) trong `.github/workflows/release-package.yml` để loại bỏ hoàn toàn cảnh báo Node 20 trên GitHub Actions.

## 2. Lộ trình kiến trúc Native C++20 Worker cho `v2.0` (Ghi nhận giới hạn toolchain hiện tại)

- Qua kiểm tra thực tế trên máy phát triển hiện tại: `cl.exe`, `cmake`, `g++`, `clang++` **chưa được cài đặt**, nên nhánh biên dịch native C++20 chưa thể chạy trên máy này mà không cài thêm Visual Studio C++ Build Tools.
- Kiến trúc đã sẵn sàng tách biệt hoàn toàn qua giao thức `stdio JSONL v1` (`WorkerExecutableLocator.cs`): khi triển khai `v2.0` (sau khi cài MSVC/CMake), chỉ cần thay `motion_worker.exe` bằng tệp thực thi C++20 (`DirectShow` / `Media Foundation` + `ONNX Runtime` DirectML/XNNPACK + mô hình `palm_detection` + `hand_landmark`) phát đúng định dạng `ready / result / heartbeat / pong / stopped` mà **không cần sửa bất kỳ dòng code nào của tầng Core hay UI WPF**, giúp giảm bộ cài từ `~137 MiB` xuống dự kiến `~25–35 MiB`.
