# Motion Control Studio `v1.0.0-rc.1` (Pre-Release Candidate)

Điều khiển Windows 11 x64 bằng cử chỉ tay qua webcam có sẵn — **100% miễn phí, 100% Offline, xử lý trong RAM, 1 phím tắt tổng duy nhất (`Ctrl + Alt + M`) và không cần quyền Administrator.**

> *Windows 11 x64 local-first hand-gesture & pointer utility — one master global hotkey (`Ctrl + Alt + M`), 100% offline MediaPipe CPU inference, zero cloud, zero frame storage, zero network sockets.*

---

## 1. Chọn gói tải về & Kiểm định mã băm SHA-256 (Biên dịch sạch trên GitHub Actions)

| Tệp phát hành | Dung lượng | Mã băm `SHA-256` |
|---|---|---|
| **`MotionControlStudio-Setup-win-x64.exe`** *(Khuyên dùng — Bộ cài 1-chạm Non-Admin)* | `136.82 MiB` | `7967bba66a78d27a26a70bbdeb15e4fa951d852c462ad429fbe27f27eca38ade` |
| **`MotionControlStudio-win-x64-standalone.zip`** *(Bản Portable — giải nén chạy ngay)* | `162.61 MiB` | `1a926c57c08d6641a25852601e0d8cd5ad64a4c7dc219bc5c15108f3dfff27ba` |
| **`MotionControlStudio-win-x64-lite.zip`** *(Cho máy đã cài sẵn `.NET 10 Desktop Runtime x64`)* | `100.53 MiB` | `59e9cb35d1ff938e408a07cdc8990c99887f471dd65c132b4688b0b6daacec7b` |
| **`MotionControlStudio-browser-extension-v1.0.0.zip`** *(Tiện ích cầu nối Tab Edge/Chrome)* | `20.2 KiB` | `2a772a0ed11d32c62f327d022f07ff944650426bd9b94d418f7ff84184d7f5b8` |
| **`SHA256SUMS.txt` & `SBOM.json`** | — | Danh sách checksum & bảng thành phần CycloneDX 1.5 |

---

## 2. Những tính năng cốt lõi trong `v1.0.0-rc.1`

- **Một phím tắt tổng duy nhất (`Ctrl + Alt + M`, nhấn phím trực tiếp để đổi):** Bật lên là tất cả Profile đã duyệt tự động sẵn sàng theo đúng ứng dụng đang mở; bấm lại để tắt ngay (`<100 ms`), dừng tiến trình worker và nhả sạch webcam.
- **Thuyết trình & Giảng dạy:** Vuốt trái/phải lật slide (PowerPoint / WPS / LibreOffice Impress / PDF) kèm **Tia Laser đỏ** hoặc **Đèn rọi Spotlight** xuyên chuột không làm hiện thanh công cụ chuột.
- **Điều khiển chuột & đọc tài liệu:** Bộ lọc thích ứng **`1-Euro`**, chống trượt tâm **`Precision Pinch Assist`**, **Click chuột trái / Click chuột phải / Nhấp đúp** kèm vòng sóng phản hồi `Click Ripple`, **Kéo-thả an toàn có cầu chì 8 giây**, **Cuộn 2 ngón** và **Phóng to / Thu nhỏ 2 bàn tay** (opt-in).
- **Xem phim & Nghe nhạc từ xa trên Sofa:** Phát/Tạm dừng, Qua bài, Tăng/Giảm âm lượng Windows Core Audio `±3%` (Spotify, VLC, PotPlayer, Media Player, Trình duyệt).
- **Dễ làm quen trong 15–30 giây:** 3 nút *Bật nhanh theo nhu cầu*, 8 Preset dựng sẵn, quét ứng dụng đang mở (`.exe`), **Sân Thử Nhanh 15 Giây** có bia ngắm hồng tâm & thanh tiến độ giữ `0–100%`, phòng tập `Gesture Coach` Dry-run, học tư thế cá nhân `Few-Shot`, tự cân sáng phòng tối `CLAHE` trong RAM và chạy mượt ngay cả trong thư mục tiếng Việt có dấu.
- **Khả tiếp cận & Song ngữ:** Giao diện **Tiếng Việt / English**, Dark/Light/System theo Windows, phóng chữ `100%–125%`, 3 kích thước HUD đa màn hình (`Per-Monitor DPI V2`), chế độ Giảm chuyển động và nút **Xuất báo cáo chẩn đoán ẩn danh Offline (`.txt`)**.

---

## 3. Lưu ý trung thực cho bản `v1.0.0-rc.1` (Pre-Release)

- Toàn bộ `53/53` bài kiểm thử tự động (Unit, Subprocess IPC thật, MediaPipe CPU trên đường dẫn tiếng Việt có dấu) và cổng kiểm định sạch `verify-release.ps1` (`0` PDB, `0` FFmpeg, `0` socket TCP) đều đạt **`PASS`**.
- Bản `v1.0.0-rc.1` được đánh dấu **Pre-Release** để cộng đồng và chủ dự án hoàn tất kiểm thử webcam vật lý / Beta 5–10 người dùng (`BETA_TEST_GUIDE_VI.md`) trước khi nâng lên `v1.0.0` chính thức.
- **Windows SmartScreen:** Do bản miễn phí chưa gắn chứng chỉ ký số thương mại EV, Windows có thể hiển thị cảnh báo SmartScreen lần đầu mở. Hãy đối chiếu `SHA-256` trong `SHA256SUMS.txt` và **không** tắt Windows Defender hay chạy quyền Admin.
- Xem thêm giới hạn an toàn có chủ đích tại `KNOWN_ISSUES_VI.md` đi kèm trong gói nén.
