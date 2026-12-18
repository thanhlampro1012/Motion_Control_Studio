# Hướng Dẫn Đóng Góp (Contributing Guide)

Cảm ơn bạn quan tâm đóng góp cho **Motion Control Studio**! Dự án hướng tới một tiện ích Windows 11 x64 miễn phí, nhẹ, dễ dùng và tuyệt đối tôn trọng quyền riêng tư.

## 1. Năm bất biến bắt buộc phải giữ nguyên
Mọi Pull Request **phải** tuân thủ toàn bộ các bất biến trong [AGENTS.md](AGENTS.md):
1. **Một phím tắt tổng duy nhất** (`Ctrl + Alt + M` mặc định, có thể đổi); không thêm phím tắt toàn cục riêng cho từng cử chỉ hay chế độ.
2. **Camera ON chỉ khi người dùng chủ động bật hoặc chạy Dry-run**; nhấn `OFF` phải cắt ngay lệnh OS (`<100 ms`), dừng worker, nhả sạch webcam và không lưu khung hình ngoài RAM.
3. **Recognition ≠ Action & Fail-Closed:** Worker chỉ phát landmarks + timestamp + độ sáng `luma`; Host kiểm định độ tươi `ping`/`pong`, khóa `Neutral`/`Fist`, `Dual-Target Click Guard` và `Typed Allowlist` trước khi gửi thao tác.
4. **Không kẹt phím/chuột (`Zero Stuck Input`):** Chỉ nhả các phím/nút do chính ứng dụng tiêm; chuột và bàn phím vật lý của người dùng luôn có quyền ưu tiên cao nhất.
5. **100% Local-First, Non-Admin, 0 Cloud/Telemetry/Dependency nặng:** Không thêm dịch vụ mạng, Electron, quyền Admin thường trực hay bỏ qua anti-cheat.

## 2. Thiết lập & Kiểm thử cục bộ (Windows 11 x64)
Yêu cầu: `.NET 10 SDK` (theo [global.json](global.json)) và `Python 3.12 x64`.

```powershell
# Tạo môi trường Python cho worker và kiểm thử
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r worker\requirements.lock

# Build Release khóa lockfile & chạy toàn bộ 53+ bài kiểm thử
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -Locked
powershell -ExecutionPolicy Bypass -File .\scripts\test.ps1 -Configuration Release
```

## 3. Quy trình gửi Pull Request
- Tạo nhánh rõ ràng từ `main` (`feat/<id>-<slug>` hoặc `fix/<id>-<slug>`).
- Mọi thay đổi kiến trúc, hợp đồng schema hoặc quyền hệ thống cần kèm một tệp ADR trong `docs/adr/`.
- Bổ sung unit test / regression test cho mọi thay đổi logic; đảm bảo CI GitHub Actions xanh 100% và `python tools/validate_blueprint.py` đạt `PASS`.
- Tuyệt đối không commit ảnh webcam, log cá nhân, mật khẩu hoặc thư mục `artifacts/` / `.venv/`.
