# Việc Còn Lại Của Chủ Dự Án (Owner Action Checklist)

Toàn bộ phần mã nguồn `v1.1` + `v2.0 Native C++20 ONNX`, kiểm thử tự động (`58/58 PASS` + CI MSVC C++20 ONNX Runtime), âm thanh phản hồi Opt-in, tự tiết kiệm pin `12 FPS`, giao diện song ngữ 100% (`ResourceDictionary`), bộ cài Non-Admin siêu nhẹ `.exe` và tài liệu hướng dẫn đã được hoàn thiện và phát hành tại **`v1.1.0-rc.1`**.

Dưới đây là **3 việc duy nhất cần bàn tay con người / tài khoản của bạn** (những việc AI không thể hoặc không được phép làm thay):

---

## 1. Ưu tiên nhất (10 phút): Test trực tiếp trên Webcam thật của bạn

- [ ] Tải **`MotionControlStudio-v2.0-Native-Setup-win-x64.exe`** (bản siêu nhẹ C++20 + ONNX Runtime, 0 Python) hoặc **`MotionControlStudio-Setup-win-x64.exe`** (bản chuẩn Python MediaPipe) từ trang [GitHub Releases (`v1.1.0-rc.1`)](https://github.com/thanhlampro1012/Motion_Control_Studio/releases) và đối chiếu mã `SHA-256` với `SHA256SUMS.txt`.
- [ ] Cài đặt (không cần quyền Admin) và mở **Motion Control Studio**.
- [ ] Chạy thử **30 giây Hiệu chỉnh & Sân Thử Nhanh 15 Giây** (Dry-run) để căn vùng tay thoải mái và bật thử 1 trong 3 nút *Bật nhanh theo nhu cầu* (Thuyết trình / Sofa / Đọc Web).
- [ ] Nhấn phím tắt tổng **`Ctrl + Alt + M`** để BẬT và kiểm tra nhanh 4 điểm cốt lõi:
  1. **Nhả camera sạch:** Nhấn lại `Ctrl + Alt + M` (TẮT) → đèn webcam tắt ngay (`<100 ms`), mở Task Manager kiểm tra không còn tiến trình `motion_worker.exe`.
  2. **Keyboard Auto-Pause (mới ở `rc.2`):** Khi camera đang BẬT, gõ thử vài dòng văn bản trên bàn phím thật → cử chỉ tự tạm nghỉ `1.5s` để tránh nhảy chuột/lật trang khi gõ phím (0 keylogger).
  3. **Tinh chỉnh ngưỡng cá nhân (mới ở `rc.2`):** Vào Tab **Thiết bị & Chất lượng** → mở mục **`Tinh chỉnh nâng cao ngưỡng cử chỉ`** để thử chỉnh 4 thanh trượt nếu cần (*Ngưỡng chụm ngón Click*, *Quãng đường Vuốt*, *Tốc độ cuộn 2 ngón*, *Bán kính đèn rọi Spotlight*).
  4. **Độ ổn định trên phần mềm thật:** Thử vuốt chuyển slide PowerPoint + Tia Laser / Đèn rọi Spotlight, cuộn Chrome/PDF và chỉnh âm lượng VLC/Spotify.
- [ ] Ghi lại kết quả đo thực tế (FPS, CPU%, RAM MiB, false trigger) theo hướng dẫn tại [BETA_TEST_GUIDE_VI.md](BETA_TEST_GUIDE_VI.md) để cập nhật mục phần cứng trong [planning/ACCEPTANCE_CHECKLIST.md](planning/ACCEPTANCE_CHECKLIST.md).

---

## 2. Để chốt bản chính thức `v1.0.0` (chuyển từ Pre-Release → Stable)

Theo quy tắc cộng tác 3 agent ngang quyền ([AGENTS.md](AGENTS.md)) và cổng chất lượng ([docs/11_QUALITY_GATES.md](docs/11_QUALITY_GATES.md)):

- [ ] **Review độc lập (khuyên làm với Codex hoặc Claude Code):** Mở [prompts/START_HERE.md](prompts/START_HERE.md) và dùng **Prompt B (Codex)** hoặc **Prompt C (Claude Code)** trỏ vào commit mới nhất trên nhánh `main` để kiểm toán độc lập (vì primary developer không được tự duyệt mã của mình).
- [ ] **Beta thực tế (`M13` — 5 đến 10 người dùng):** Gửi link bản `v1.0.0-rc.2` kèm [BETA_TEST_GUIDE_VI.md](BETA_TEST_GUIDE_VI.md) cho bạn bè/đồng nghiệp dùng thử 10 phút và tổng hợp vào [planning/BETA_TEMPLATE.csv](planning/BETA_TEMPLATE.csv).
- [ ] **Phát hành tag `v1.0.0` chính thức:** Khi đã hài lòng với kết quả webcam thật + Beta, chỉ cần bỏ cờ `Pre-release` hoặc tạo Release **`v1.0.0`** (Latest) trên GitHub.

---

## 3. Phân phối rộng rãi & Ký số miễn phí 0đ (Hồ sơ kỹ thuật đã chuẩn bị sẵn 100%)

Mọi tệp chính sách, manifest chuẩn Microsoft, ảnh đồ họa gian hàng và script nộp PR đều đã sẵn sàng — bạn chỉ cần đăng nhập tài khoản của mình để bấm nộp:

- [ ] **Ký số miễn phí SignPath Foundation (xóa SmartScreen):**
  - Đã chuẩn bị sẵn [PRIVACY.md](PRIVACY.md), [docs/SIGNPATH_POLICY.md](docs/SIGNPATH_POLICY.md) và bước ký số tự động (`signpath/github-action-submit-signing-request@v3`) trong `.github/workflows/release-package.yml`.
  - Việc duy nhất của bạn: điền form đăng ký tại `https://about.signpath.io/product/open-source`, rồi nhập `SIGNPATH_API_TOKEN` + `SIGNPATH_ENABLED=true` vào GitHub Settings theo [docs/SIGNPATH_POLICY.md](docs/SIGNPATH_POLICY.md).
- [ ] **Đưa lên `winget` (`microsoft/winget-pkgs`):**
  - Đã tạo đủ bộ **4 tệp Multi-File Manifest v1.6.0 (`en-US` + `vi-VN`)** và kiểm định thật PASS bằng `winget validate`.
  - Khi sẵn sàng gửi PR chính thức, chạy đúng 1 lệnh:
    ```powershell
    powershell -ExecutionPolicy Bypass -File .\scripts\submit-winget-pr.ps1 -Version 1.1.0-rc.1 -Submit
    ```
- [ ] **Đưa tiện ích lên Microsoft Edge Add-ons Store (miễn phí 0đ):**
  - Đã nâng cấp `browser-extension/` sang MV3 song ngữ (`_locales/vi` + `_locales/en`), đóng sẵn `artifacts\edge-store-upload\MotionControlStudio-browser-extension-v1.0.1.zip`, sinh sẵn 3 ảnh chuẩn (`300×300`, `440×280`, `1280×800`) và văn bản giải trình sẵn copy-paste tại [packaging/edge-store/EDGE_STORE_LISTING.md](packaging/edge-store/EDGE_STORE_LISTING.md).
  - Việc duy nhất của bạn: đăng nhập https://partner.microsoft.com/dashboard/microsoftedge/overview, tải ZIP + 3 ảnh và copy-paste từ file trên.

---

## 4. Ghi chú biên dịch Native C++20 tại máy cá nhân (Đã tự động build sẵn trên GitHub Actions!)

- Bộ cài siêu nhẹ **`v2.0` Native C++20 + ONNX Runtime** đã được GitHub Actions `windows-latest` (MSVC 2022) tự động biên dịch, kiểm định `--self-check` / `--benchmark-dummy` / đường dẫn tiếng Việt có dấu và đính kèm sẵn trên Releases — bạn **không cần cài Visual Studio** để dùng ngay!
- Chỉ khi nào bạn muốn tự biên dịch lại file C++ cục bộ trên máy cá nhân thì mới cần cài *Visual Studio 2022 Build Tools (Desktop development with C++)* + *CMake* rồi chạy `.\scripts\build-native-worker.ps1`.
