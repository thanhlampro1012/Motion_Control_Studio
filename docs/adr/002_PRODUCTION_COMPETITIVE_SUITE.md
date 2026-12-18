# ADR-002 — Bộ tính năng hoàn chỉnh cạnh tranh cao: Cắt 39 MiB FFmpeg, Cân sáng CLAHE, Spotlight, Zoom 2 tay, Browser Native Messaging & Sân thử trực tiếp

- **Status:** PROPOSED / OWNER-DIRECTED (`/goal` full polished implementation)
- **Date:** 2026-12-18
- **Author:** Antigravity (Primary Developer; chờ Codex / Claude Code review độc lập trên Candidate SHA)

## 1. Mục tiêu
Hoàn thiện toàn diện các mảnh ghép giúp sản phẩm **miễn phí 100%** đạt độ hoàn thiện tương đương (hoặc vượt) các giải pháp thương mại trả phí mà không vi phạm bất kỳ quy tắc an toàn/riêng tư nào trong `AGENTS.md`:

1. **Giảm mạnh dung lượng gói (`No FFmpeg` theo `docs/05_PERFORMANCE.md`):** Qua kiểm toán tệp nhị phân thực tế trong `_internal`, `cv2\opencv_videoio_ffmpeg510_64.dll` chiếm **39.26 MiB** nhưng chỉ dùng để đọc/ghi tệp `.mp4`/RTSP (ứng dụng chỉ đọc UVC webcam qua `CAP_DSHOW`/`CAP_MSMF` và không bao giờ ghi video). Loại bỏ DLL này khỏi `motion_worker.spec` giảm ngay ~39 MiB dung lượng cài đặt (~17 MiB ZIP).
2. **Ổn định nhận diện trong phòng tối (`Adaptive Low-Light CLAHE`):** Khi `mean_luma < 52.0` (phòng chiếu slide tối hoặc xem phim ban đêm), áp dụng `CLAHE` nhẹ trên kênh độ sáng `Y` trong RAM (`<0.6 ms`, 0 lưu ảnh) trước khi đưa vào MediaPipe CPU.
3. **Đèn rọi sân khấu `Presentation Spotlight`:** Bổ sung chế độ `Spotlight` (làm dịu nền xung quanh, mở vòng sáng rõ tại điểm trỏ tay xuyên chuột `WS_EX_TRANSPARENT`) bên cạnh chấm `Laser`.
4. **Phóng to / Thu nhỏ 2 bàn tay (`Two-Hand Spatial Zoom` Opt-in):** Tận dụng ngay `hand_landmarker.task` sẵn có (`+0 byte` tải thêm), chỉ bật `num_hands=2` khi người dùng tích chọn để phát cặp lệnh nguyên tử `ZoomIn` / `ZoomOut` (`Ctrl + Wheel`, giới hạn 4 bước/giây, tự nhả `Ctrl` an toàn).
5. **Điều khiển đúng tab trình duyệt không mở cổng mạng (`Browser Native Messaging` Opt-in):** Đóng gói kèm thư mục `browser-extension/` (Manifest V3 cho Edge/Chrome/Brave) nói chuyện với `MotionControlStudio.exe --browser-native-host` qua stdio của trình duyệt + Named Pipe nội bộ theo phiên người dùng (`0` cổng TCP/HTTP, tuân thủ tuyệt đối `SYS-07`).
6. **Sân Thử Nhanh (`Interactive Test Arena`) & Lối tắt Start Menu Non-Admin + `winget` Manifest:** Cho phép người mới thử trực tiếp Click, Cuộn, Thu phóng và Lật Slide ngay trong cửa sổ chính trong 15 giây đầu mà không sợ bấm nhầm ra ngoài; hỗ trợ tạo/gỡ lối tắt Start Menu/Desktop không cần quyền Admin.

## 2. Tương thích & Rollback
- Giữ nguyên `schemaVersion: 1`, `contracts/default-*.json` và `docs/01..12`. Mọi tính năng mở rộng (`enableTwoHandGestures`, `presentationPointerMode`, `browserExtensionEnabled`) mặc định TẮT hoặc an toàn.
- Có thể tắt độc lập từng mục trên giao diện hoặc quay lui từng adapter mà không ảnh hưởng luồng P0.
