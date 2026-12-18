# Hướng Dẫn Phân Phối Chính Thức (Distribution & Code Signing Guide)

Tài liệu này tổng hợp quy trình phân phối **Motion Control Studio** tới người dùng Windows phổ thông thông qua các kênh chính thức, 100% miễn phí cho dự án mã nguồn mở.

---

## 1. Ký số miễn phí với SignPath Foundation (Loại bỏ cảnh báo Windows SmartScreen)

1. Toàn bộ hồ sơ điều kiện bắt buộc của SignPath đã được chuẩn bị sẵn trong kho:
   - Giấy phép mã nguồn mở: [LICENSE](../LICENSE) (MIT)
   - Chính sách ký số công khai (SignPath bắt buộc): [docs/SIGNPATH_POLICY.md](SIGNPATH_POLICY.md)
   - Chính sách quyền riêng tư công khai: [PRIVACY.md](../PRIVACY.md)
   - Chính sách bảo mật: [SECURITY.md](../SECURITY.md)
   - Workflow ký số tự động (opt-in qua `signpath/github-action-submit-signing-request@v3`) đã tích hợp sẵn trong [.github/workflows/release-package.yml](../.github/workflows/release-package.yml).
2. Đăng ký dự án mã nguồn mở miễn phí tại: https://about.signpath.io/product/open-source (trỏ URL chính sách ký số về `docs/SIGNPATH_POLICY.md`).
3. Sau khi SignPath duyệt, làm đúng 4 dòng cấu hình Secret/Variable tại [docs/SIGNPATH_POLICY.md](SIGNPATH_POLICY.md) (`SIGNPATH_ENABLED=true`, `SIGNPATH_API_TOKEN`, `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`) — mọi lần chạy `release-package.yml` sau đó sẽ tự động xuất bộ cài đã ký số!

---

## 2. Phát hành lên Windows Package Manager (`winget`)

Bộ **Multi-File Manifest v1.6.0 (4 tệp chuẩn `microsoft/winget-pkgs` gồm cả `en-US` và `vi-VN`)** đã được tạo sẵn và vượt kiểm định thật **`winget validate`** tại `packaging/winget/manifests/m/MotionControlStudio/MotionControlStudio/1.1.0-rc.1/`:

1. Kiểm tra nhanh (chạy khô, xác minh schema + HTTP 200 URL cài đặt):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\submit-winget-pr.ps1
   ```
2. Khi chốt bản chính thức muốn mở PR tự động lên `microsoft/winget-pkgs` bằng 1 lệnh duy nhất:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\submit-winget-pr.ps1 -Version 1.1.0-rc.1 -Submit
   ```
3. Sau khi Microsoft duyệt PR, người dùng cài bằng 1 dòng:
   ```powershell
   winget install MotionControlStudio.MotionControlStudio
   ```

---

## 3. Xuất bản Tiện ích Mở rộng Trình duyệt (`browser-extension/`) lên Edge Add-ons (0đ)

Toàn bộ gói MV3 song ngữ (`_locales/vi` + `_locales/en`), 3 ảnh đồ họa đúng chuẩn kích thước Partner Center (`300×300`, `440×280`, `1280×800`) và văn bản giải trình quyền/hướng dẫn reviewer đều đã chuẩn bị sẵn tại **[packaging/edge-store/EDGE_STORE_LISTING.md](../packaging/edge-store/EDGE_STORE_LISTING.md)**:

- Đăng nhập https://partner.microsoft.com/dashboard/microsoftedge/overview → **Create new extension**.
- Tải lên `artifacts\edge-store-upload\MotionControlStudio-browser-extension-v1.0.1.zip` (hoặc tệp ZIP tương ứng từ Releases) + 3 ảnh trong `packaging\edge-store\`.
- Copy-paste mô tả VI/EN, `Privacy Policy URL` (`PRIVACY.md`) và mục `Notes for certification` từ [EDGE_STORE_LISTING.md](../packaging/edge-store/EDGE_STORE_LISTING.md) rồi bấm **Publish**.

---

## 4. Tự động tạo bản đóng gói & Bộ cài `.exe` trên GitHub Actions

Chạy workflow thủ công trên máy chủ sạch `windows-latest`:
```powershell
gh workflow run release-package.yml -R thanhlampro1012/Motion_Control_Studio
```
Workflow sẽ build Release khóa lockfile, chạy toàn bộ test, đóng gói `Standalone ZIP`, `Lite ZIP`, `browser-extension ZIP`, biên dịch bộ cài non-admin **`MotionControlStudio-Setup-win-x64.exe`** bằng Inno Setup 6, chạy cổng kiểm chứng `scripts/verify-release.ps1` trên đường dẫn tiếng Việt có dấu và lưu artifact trong 7 ngày để kiểm tra trước khi gắn vào GitHub Release.
