# Hướng Dẫn Phân Phối Chính Thức (Distribution & Code Signing Guide)

Tài liệu này tổng hợp quy trình phân phối **Motion Control Studio** tới người dùng Windows phổ thông thông qua các kênh chính thức, 100% miễn phí cho dự án mã nguồn mở.

---

## 1. Ký số miễn phí với SignPath Foundation (Loại bỏ cảnh báo Windows SmartScreen)

1. Đăng ký tài khoản tổ chức mã nguồn mở miễn phí tại: https://signpath.org/ (yêu cầu repo Public + `LICENSE` MIT + `SECURITY.md` + CI build tái lập từ nguồn — **tất cả đã đáp ứng đầy đủ**).
2. Trong bảng điều khiển SignPath, cấu hình **Signing Policy** chỉ chấp nhận artifact xuất từ workflow GitHub Actions chính thức `.github/workflows/release-package.yml` trên nhánh `main` / tag `v*`.
3. Ký lần lượt `MotionControlStudio.exe`, `motion_worker.exe` và bộ cài `MotionControlStudio-Setup-win-x64.exe`, sau đó xuất bản lại tệp `SHA256SUMS.txt` đã ký.

---

## 2. Phát hành lên Windows Package Manager (`winget`)

Sau khi chốt bản phát hành chính thức `v1.0.0` (đã qua kiểm thử phần cứng & Beta `M13`):

1. Cập nhật `PackageVersion`, `InstallerUrl` và `InstallerSha256` trong [packaging/winget/MotionControlStudio.portable.yaml](../packaging/winget/MotionControlStudio.portable.yaml) (mã băm lấy từ `SHA256SUMS.txt`).
2. Kiểm định cục bộ bằng công cụ chính thức của Microsoft:
   ```powershell
   winget validate --manifest packaging\winget\MotionControlStudio.portable.yaml
   ```
3. Mở Pull Request thêm tệp vào `manifests/m/MotionControlStudio/MotionControlStudio/<version>/` trên `https://github.com/microsoft/winget-pkgs` (hoặc dùng `wingetcreate submit`).
4. Sau khi duyệt, người dùng chỉ cần gõ 1 dòng lệnh:
   ```powershell
   winget install MotionControlStudio.MotionControlStudio
   ```

---

## 3. Xuất bản Tiện ích Mở rộng Trình duyệt (`browser-extension/`)

Tiện ích `MotionControlStudio-browser-extension-v1.0.0.zip` (được tạo tự động bởi `scripts/package.ps1`, đã có đủ `manifest.json` MV3, Popup sao chép Extension ID và bộ icon `16 / 48 / 128 px`) sẵn sàng nộp lên:

- **Microsoft Edge Add-ons (Miễn phí 0$ phí đăng ký):** https://partner.microsoft.com/dashboard/microsoftedge
- **Chrome Web Store:** https://chrome.google.com/webstore/devconsole

Lưu ý minh bạch khi khai báo quyền trên Store:
- `nativeMessaging`: Kết nối cục bộ với `MotionControlStudio.exe` qua Windows Named Pipe (0 mở cổng mạng, 0 gọi máy chủ ngoài).
- `tabs`: Xác định tab đang phát âm thanh hoặc tab hiện hành để chuyển lệnh Play/Pause, Next/Prev, Slide và Cuộn mượt; không đọc/lưu URL hay lịch sử duyệt web.

---

## 4. Tự động tạo bản đóng gói & Bộ cài `.exe` trên GitHub Actions

Chạy workflow thủ công trên máy chủ sạch `windows-latest`:
```powershell
gh workflow run release-package.yml -R thanhlampro1012/Motion_Control_Studio
```
Workflow sẽ build Release khóa lockfile, chạy toàn bộ test, đóng gói `Standalone ZIP`, `Lite ZIP`, `browser-extension ZIP`, biên dịch bộ cài non-admin **`MotionControlStudio-Setup-win-x64.exe`** bằng Inno Setup 6, chạy cổng kiểm chứng `scripts/verify-release.ps1` trên đường dẫn tiếng Việt có dấu và lưu artifact trong 7 ngày để kiểm tra trước khi gắn vào GitHub Release.
