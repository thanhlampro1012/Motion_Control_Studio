# Việc Còn Lại Của Chủ Dự Án (Owner Action Checklist)

Toàn bộ phần mã nguồn, kiểm thử tự động (`55/55 PASS`), giao diện WPF Sáng/Tối, bộ cài Non-Admin `.exe` (Inno Setup 6 trên GitHub Actions), tài liệu hướng dẫn, `Keyboard Auto-Pause` (0 keylogger) và 4 thanh tinh chỉnh ngưỡng cử chỉ nâng cao (`ADR-005`) đã được hoàn thiện, đẩy lên GitHub và phát hành bản **`v1.0.0-rc.2`**.

Dưới đây là **4 việc duy nhất cần bàn tay con người / tài khoản của bạn** (những việc AI không thể hoặc không được phép làm thay):

---

## 1. Ưu tiên nhất (10 phút): Test trực tiếp trên Webcam thật của bạn

- [ ] Tải **`MotionControlStudio-Setup-win-x64.exe`** (hoặc bản portable `MotionControlStudio-win-x64-standalone.zip`) từ trang [GitHub Releases (`v1.0.0-rc.2`)](https://github.com/thanhlampro1012/Motion_Control_Studio/releases) và đối chiếu mã `SHA-256` với `SHA256SUMS.txt`.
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

## 3. Phân phối rộng rãi & Ký số miễn phí 0đ (Tùy chọn sau khi có `v1.0.0`)

Mọi biểu mẫu/manifest cấu hình đã được chuẩn bị sẵn trong kho — chi tiết từng bước nằm tại [docs/DISTRIBUTION_GUIDE.md](docs/DISTRIBUTION_GUIDE.md):

- [ ] **Ký số miễn phí qua SignPath Foundation (xóa cảnh báo Windows SmartScreen):**
  - Đăng ký dự án mã nguồn mở MIT miễn phí tại `https://signpath.org/`.
  - Sau khi được duyệt, chỉ cần gắn GitHub Action của SignPath vào `.github/workflows/release-package.yml` để bộ cài `.exe` có chữ ký số hợp lệ.
- [ ] **Đưa lên kho cài đặt chính thức `winget` của Microsoft:**
  - Chạy kiểm tra manifest sẵn có:
    ```powershell
    winget validate --manifest packaging\winget\MotionControlStudio.portable.yaml
    ```
  - Mở Pull Request nộp tệp manifest vào `microsoft/winget-pkgs` để mọi người có thể cài bằng `winget install MotionControlStudio`.
- [ ] **Đưa tiện ích trình duyệt lên Microsoft Edge Add-ons (miễn phí 0đ):**
  - Nộp tệp `MotionControlStudio-browser-extension-v1.0.0.zip` (đã đóng gói kèm icon `16/48/128 px` và Manifest V3 sạch) lên [Microsoft Partner Center](https://partner.microsoft.com/dashboard/microsoftedge/overview). *(Lưu ý: Chrome Web Store thu phí đăng ký nhà phát triển 1 lần \$5; Edge Add-ons hoàn toàn miễn phí.)*

---

## 4. Lộ trình `v2.0` tương lai (Tùy chọn — giảm gói từ `~137 MiB` xuống `~30 MiB`)

- Hiện tại máy phát triển chưa cài trình biên dịch C++ (`cl.exe` / `cmake`), nên bản `v1.0.0-rc.2` giữ kiến trúc Python CPU worker đã ổn định và vượt `55/55` bài test.
- Khi nào bạn muốn phát triển **`v2.0` Native C++20 + ONNX Runtime Worker** (loại bỏ hoàn toàn Python runtime khỏi bộ cài để gói nén chỉ còn `~25–35 MiB` và khởi động camera `<150 ms`):
  - [ ] Cài **Visual Studio 2022 Build Tools** (chọn workload *Desktop development with C++*) và **CMake**.
  - [ ] Mở một phiên làm việc mới và giao việc theo đặc tả thiết kế đã lập sẵn tại [docs/adr/005_V1_1_TUNING_AUTOPAUSE_AND_V2_NATIVE_ROADMAP.md](docs/adr/005_V1_1_TUNING_AUTOPAUSE_AND_V2_NATIVE_ROADMAP.md) (giữ nguyên giao thức `stdio JSONL v1` nên 100% C# Core/UI không phải viết lại).
