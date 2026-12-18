# Motion Control Studio `v1.0.0-rc.2` (Keyboard Auto-Pause & Power-User Gesture Tuning)

Điều khiển Windows 11 x64 bằng cử chỉ tay qua webcam có sẵn — **100% miễn phí, 100% Offline, xử lý trong RAM, 1 phím tắt tổng duy nhất (`Ctrl + Alt + M`), 0 keylogger và không cần quyền Administrator.**

> *Windows 11 x64 local-first hand-gesture & pointer utility — one master global hotkey (`Ctrl + Alt + M`), zero-hook Keyboard Auto-Pause, optional gesture tuning sliders, 100% offline CPU inference, zero cloud, zero frame storage, zero network sockets.*

---

## 1. Điểm mới trong `v1.0.0-rc.2` (so với `v1.0.0-rc.1`)

- **`Keyboard Auto-Pause` 0-hook (bật mặc định):** Sử dụng `Win32 GetLastInputInfo()` kết hợp bộ lọc dội ngược `±90 ms` từ chính `Win32ActionDispatcher` (**tuyệt đối không dùng `SetWindowsHookEx` / không đọc nội dung phím**). Ngay khi bạn gõ bàn phím hoặc chạm chuột thật, cử chỉ tự động tạm nghỉ `1.5s` và nhả sạch thao tác đang giữ để không bao giờ gây nhảy chuột/lật trang ngoài ý muốn.
- **4 thanh trượt tinh chỉnh nâng cao ngưỡng cử chỉ (Tab *Thiết bị & Chất lượng* → hộp thu gọn *Tinh chỉnh nâng cao*):**
  1. **Ngưỡng chụm ngón Click (`PinchThreshold`)**: `0.14..0.28` (mặc định `0.20`).
  2. **Quãng đường Vuốt chuyển Slide/Nhạc (`SwipeDistanceThreshold`)**: `0.16..0.34` (mặc định `0.22`).
  3. **Tốc độ cuộn trang 2 ngón (`ScrollSpeedMultiplier`)**: `0.50..2.00×` (mặc định `1.00×`).
  4. **Bán kính đèn rọi Spotlight thuyết trình (`SpotlightRadiusDip`)**: `80..200 px` (mặc định `118 px`, nối trực tiếp vào overlay `Per-Monitor DPI V2`).
  - Kèm nút **Khôi phục 4 ngưỡng chuẩn** và tương thích ngược hoàn toàn với `settings.json` (`schemaVersion: 1`).
- **Hoàn thiện UI & CI sạch không cảnh báo:** Rút gọn nhãn danh sách 8 Preset + `ToolTip` chi tiết và nới rộng hộp chọn chế độ Con trỏ thuyết trình chống cắt chữ trên màn hình `1366×768`; nâng toàn bộ GitHub Actions lên Node.js 24 native (`actions/upload-artifact@v6`, 0 cảnh báo deprecation); bổ sung [OWNER_NEXT_STEPS_VI.md](../OWNER_NEXT_STEPS_VI.md) và đặc tả `v2.0` Native C++20/ONNX worker ([ADR-005](adr/005_V1_1_TUNING_AUTOPAUSE_AND_V2_NATIVE_ROADMAP.md)).

---

## 2. Chọn gói tải về & Kiểm định mã băm SHA-256 (Biên dịch sạch trên GitHub Actions)

| Tệp phát hành | Dung lượng | Mã băm `SHA-256` |
|---|---|---|
| **`MotionControlStudio-Setup-win-x64.exe`** *(Khuyên dùng — Bộ cài 1-chạm Non-Admin)* | `136.83 MiB` | `2a8b6cc3fbded4e262d50bf68b750135b95ca7c34b981ed2c25225021c2e8c24` |
| **`MotionControlStudio-win-x64-standalone.zip`** *(Bản Portable — giải nén chạy ngay)* | `162.62 MiB` | `6a8b81984a7e25ab0bc579ee214f6cc5d564d9acc1ac9e06fa81c0c5bc80e182` |
| **`MotionControlStudio-win-x64-lite.zip`** *(Cho máy đã cài sẵn `.NET 10 Desktop Runtime x64`)* | `100.53 MiB` | `c0dd162f8a332bae3400febb3e5c1f50cb639715a22f7cb7353d333453d7ec7f` |
| **`MotionControlStudio-browser-extension-v1.0.0.zip`** *(Tiện ích cầu nối Tab Edge/Chrome)* | `20.2 KiB` | `69ad79f01f6eef628fff2a537e08a56689ffed21c0c3d60ddd80aec64fe6c558` |
| **`SHA256SUMS.txt` & `SBOM.json`** | — | Danh sách checksum & bảng thành phần CycloneDX 1.5 |

---

## 3. Lưu ý kiểm chứng & An toàn

- Toàn bộ **`55/55` bài kiểm thử tự động** (`33/33` Core & Safety, `4/4` Real Subprocess/Unicode Integration, `18/18` Python Worker CPU) và cổng kiểm định sạch `verify-release.ps1` (`0` PDB, `0` FFmpeg, `0` socket TCP) đều đạt **`PASS`**.
- Bản `v1.0.0-rc.2` là **Pre-Release Candidate** chờ chủ dự án kiểm thử webcam vật lý + Beta 5–10 người dùng ([OWNER_NEXT_STEPS_VI.md](../OWNER_NEXT_STEPS_VI.md)) trước khi gắn nhãn chính thức `v1.0.0`.
- **Windows SmartScreen:** Do bản miễn phí chưa gắn chứng chỉ ký số thương mại EV, Windows có thể hiển thị cảnh báo SmartScreen lần đầu mở. Hãy đối chiếu `SHA-256` trong `SHA256SUMS.txt` và **không** tắt Windows Defender hay chạy quyền Admin.
