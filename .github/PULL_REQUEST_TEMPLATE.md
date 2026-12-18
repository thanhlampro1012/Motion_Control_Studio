## Tóm tắt thay đổi
- ...

## Checklist tuân thủ bất biến (`AGENTS.md`)
- [ ] Giữ nguyên 1 phím tắt tổng duy nhất (không thêm global hotkey mới)
- [ ] Không thêm kết nối mạng nền, telemetry hay quyền Admin (`SYS-07`)
- [ ] Đã chạy `python tools/validate_blueprint.py` (`PASS`)
- [ ] Đã chạy `scripts/build.ps1 -Configuration Release -Locked` (`0 Warning, 0 Error`)
- [ ] Đã chạy `scripts/test.ps1 -Configuration Release` (`PASS` toàn bộ C# + Python)
- [ ] Đã bổ sung/cập nhật test cho logic mới hoặc lỗi đã sửa
