# ADR-001 — Lộ trình 6 pha nâng cấp trải nghiệm dễ dùng & năng lực cạnh tranh cho bản Miễn phí (100% Local)

- **Title:** Hoàn thiện trải nghiệm dễ dùng ("30 giây biết dùng"), độ mượt con trỏ `1€ Filter`, tia Laser trình chiếu, thư viện Preset 1-chạm, chẩn đoán ánh sáng/chống mỏi tay và cá nhân hóa tư thế Few-Shot trên nền kiến trúc miễn phí 100% local.
- **Status:** PROPOSED / OWNER-DIRECTED (`/goal` competitive free product evolution)
- **Date:** 2026-12-18
- **Author:** Antigravity (Primary Developer; chờ Codex / Claude Code review độc lập trên Candidate SHA)

## 1. Vấn đề & Ràng buộc Chiến lược
Để **Motion Control Studio** trở thành một sản phẩm **miễn phí 100%** nhưng đủ sức cạnh tranh trực tiếp với các phần mềm thương mại hoặc thiết bị bút trình chiếu đắt tiền (`$50–$100+`), sản phẩm không thể chỉ dừng ở mức "nhận diện được tay", mà phải giải quyết 5 rào cản thực tế khiến người dùng phổ thông bỏ cuộc:
1. **Rung mũi trỏ khi bấm nút nhỏ & giật lệch tâm lúc chụm ngón (Pinch Drift).**
2. **Phải tự biết tên file `.exe` (`powerpnt.exe`, `PotPlayerMini64.exe`...) khi cấu hình ứng dụng.**
3. **Mỏi vai/tay ("Gorilla Arm") khi đặt vùng thao tác quá cao và không biết vì sao camera nhận diện kém khi ngược sáng.**
4. **Thiếu tính năng tạo ấn tượng tức thì khi thuyết trình (như tia Laser trình chiếu không cần cướp chuột) hoặc kéo thanh tua video an toàn.**
5. **Chi phí vận hành phải bằng `0 USD` vĩnh viễn** để duy trì miễn phí trọn đời mà không cần quảng cáo, tài khoản, thu thập dữ liệu hay cloud server.

### Ràng buộc bất biến không đổi (`AGENTS.md`)
- Duy nhất **1 phím tắt tổng** (`Ctrl+Alt+M`), OFF luôn thắng (`<100 ms`), startup/resume luôn OFF.
- **0 cloud, 0 telemetry, 0 lưu ảnh/raw landmarks, non-admin, 0 NuGet bên thứ ba ở production host.**
- Tương thích ngược hoàn toàn với **schema JSON v1** (`contracts/default-settings.json`, `contracts/default-profiles.json`) qua các trường tùy chọn (`optional backward-compatible fields` theo `docs/08_CONTRACTS.md`).

## 2. Phương án so sánh & Quyết định theo 6 Pha (`E1` → `E6`)

| Hạng mục | Phương án bị loại | Quyết định chọn (0 chi phí, 0 thêm dependency nặng) |
|---|---|---|
| **Làm mượt con trỏ (`E1`)** | Tăng hằng số EMA cố định (gây trễ nặng khi vẩy tay nhanh). | **Bộ lọc thích ứng `1€ (One Euro Filter)`** + **Precision Pinch Slow-Zone** (tự hãm 75% tốc độ trỏ khi ngón cái tiến sát ngón trỏ chuẩn bị click) + **Safe Timed Drag** opt-in (tự nhả tối đa 8s hoặc `<50 ms` khi mất tay). |
| **Cấu hình ứng dụng (`E2`)** | Bắt người dùng tự tra Task Manager gõ tên `.exe`. | **Thư viện 8 Preset ứng dụng phổ biến 1-chạm** + **Bộ quét tiến trình cửa sổ đang mở an toàn** (chỉ đọc basename `.exe`, tuyệt đối không đọc tiêu đề cửa sổ) + xuất/nhập gói `.mcsprofile` (`≤64 KiB`, khóa chặt `Typed Allowlist`). |
| **Hỗ trợ môi trường & tư thế (`E3`)** | Hiển thị video webcam liên tục (vi phạm UX tối giản & tốn CPU/GPU). | Worker gửi thêm chỉ số độ sáng vô hướng `luma` (`0..255`, 0 truyền ảnh) để báo **Đèn tốt / Hơi tối / Quá sáng**; cố vấn vùng tay thấp chống mỏi vai (**Ergonomic Advisor**) + **Few-Shot Personal Pose** (vector tỷ lệ hình học trong RAM, kiểm tra biên độ tách biệt tự động chống false-click). |
| **Trình chiếu & Onboarding (`E4`)** | Ép dùng con trỏ chuột hệ thống trên slide (làm hiện thanh công cụ che slide). | **Virtual Laser Pointer Overlay** click-through (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`) tùy chọn trên profile Trình chiếu + Thanh **Chế độ nhanh 1-chạm** (Thuyết trình / Sofa Media / Đọc Web) trên cùng 1 công tắc tổng. |
| **Kiểm thử & Phân phối (`E5–E6`)** | Chỉ kiểm thử tay thủ công. | Mở rộng bộ test tự động kiểm định độ rung `1€ Filter`, Pinch Drift, tự nhả Timed Drag, biên độ tách biệt Few-Shot Pose và đóng gói kèm `QUICKSTART_VI.md` 1 trang cho người dùng cuối. |

## 3. Tác động hiệu năng, Tương thích & Rollback
- **Dung lượng & CPU:** Toàn bộ thuật toán `E1–E4` là toán học vô hướng và Win32/WPF thuần nên tăng `< 60 KiB` mã máy host, `+0.0%` CPU khi OFF và `< 0.2%` CPU khi ON; giữ nguyên ngân sách `Lite ≤ 140 MiB` và `Standalone ≤ 220 MiB`.
- **Tương thích Schema v1:** Mọi trường mới (`pointerFilter`, `precisionPinchAssist`, `allowSafeTimedDrag`, `enablePresentationLaser`, `customPoses`) đều là optional với giá trị mặc định an toàn (`false` cho drag/laser). Các tệp `contracts/default-*.json` giữ nguyên 100%.
- **Rollback:** Có thể tắt riêng từng tính năng trong Settings/Profile hoặc revert theo từng module mà không ảnh hưởng `MasterController` và `SettingsStore` v1.
