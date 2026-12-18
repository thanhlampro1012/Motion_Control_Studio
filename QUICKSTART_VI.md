# Hướng Dẫn Sử Dụng Nhanh — Motion Control Studio (Miễn Phí · 100% Offline)

Điều khiển Windows từ xa bằng webcam có sẵn — **không đăng nhập, không kết nối mạng, không lưu bất kỳ khung hình hay video nào ra ổ đĩa**.

---

## 1. Ba bước bắt đầu trong 30 giây

1. Mở **`MotionControlStudio.exe`** (camera luôn **TẮT** khi mới mở).
2. Trong cửa sổ **Thiết lập 1 lần & Phòng tập Gesture Coach** (hoặc thanh **Bật nhanh theo nhu cầu** ở tab `Profiles`):
   - Chọn kịch bản bạn cần chỉ bằng **1 cú nhấp**:
     - **Thuyết trình & Tia Laser** (PowerPoint / WPS / PDF — lật slide + chấm Laser đỏ không lộ thanh công cụ chuột).
     - **Xem phim & Nhạc từ xa (Sofa)** (VLC / PotPlayer / Spotify / Trình duyệt — Phát/Dừng, Qua bài, Âm lượng từ xa 2m).
     - **Đọc Web, PDF, Ebook & Chuột 1-Euro** (Chrome / Edge / Firefox / Acrobat / Kindle — cuộn 2 ngón, di chuột êm không rung).
   - Bấm **Vùng tay thấp chống mỏi** để có thể đặt tay thoải mái ngang tầm ngực/bàn phím mà không mỏi vai.
3. Khi đang mở PowerPoint, trình duyệt hoặc trình phát nhạc:
   - Nhấn **`Ctrl + Alt + M`** để **BẬT** (thanh HUD nhỏ hiện góc màn hình báo `Camera ON`).
   - Nhấn lại **`Ctrl + Alt + M`** bất kỳ lúc nào để **TẮT NGAY LẬP TỨC** (dừng toàn bộ cử chỉ, tắt đèn webcam thật sự).

---

## 2. Bảng cử chỉ tự nhiên (Không cần nhớ thêm phím tắt)

| Tư thế tay | Tác dụng | Mẹo dùng chuẩn & nhẹ nhàng |
|---|---|---|
| **Xòe bàn tay 0.3 giây (`Neutral`)** | **Mở khóa cò an toàn** | Làm trước mỗi cử chỉ rời rạc để ứng dụng không bao giờ bấm nhầm khi bạn gõ phím hay nói chuyện. |
| **Nắm bàn tay (`Fist`)** | **Khóa cử chỉ tạm thời** | Nắm tay 0.2 giây khi muốn nghỉ hoặc giải thích bằng tay trước webcam. |
| **Trỏ 1 ngón (`Point`)** | **Di chuyển chuột `1€` / Tia Laser** | Di chuột thật bất kỳ lúc nào sẽ tự động nhường quyền ngay cho chuột vật lý của bạn. |
| **Chụm ngón cái & trỏ (`Pinch`)** | **Click chuột trái** *(hoặc Kéo-thả 8s nếu bật)* | Giữ yên mũi trỏ 0.2 giây rồi chụm nhẹ; bộ hãm thông minh sẽ giữ tâm chuột không bị trượt. |
| **Hai ngón di chuyển lên / xuống** | **Cuộn trang Web / PDF** | Đưa nhẹ hai ngón trỏ + giữa lên hoặc xuống. |
| **Vuốt bàn tay sang Trái / Phải** | **Chuyển Slide / Chuyển bài / Lật trang** | Xòe tay mở khóa rồi lướt ngang nhẹ trong vùng thoải mái. |
| **Giữ chữ V (`0.4s`) / Bàn tay 4 ngón (`0.5s`)** | **Phát / Tạm dừng nhạc & phim** | Chữ V dùng cho trình nghe nhạc/xem phim; 4 ngón gập cái dùng khi bật tùy chọn Media trên trình duyệt. |
| **Ngón cái hướng Lên / Xuống (`0.4s`)** | **Tăng / Giảm âm lượng hệ thống `±3%`** | Điều chỉnh mượt qua Windows Core Audio; đưa về xòe tay giữa mỗi bước. |

---

## 3. Xử lý nhanh các tình huống thường gặp

- **Windows SmartScreen hiện thông báo khi mở lần đầu:** Bản miễn phí phân phối dạng ZIP độc lập chưa gắn chứng chỉ ký số thương mại có thể hiện bảng bảo vệ của Windows. Chỉ tải từ trang phát hành chính thức, kiểm tra mã băm `SHA-256` trong `SHA256SUMS.txt` (tuyệt đối không cần tắt Windows Defender hay chạy quyền Admin).
- **Báo lỗi `CAMERA_BUSY` hoặc `CAMERA_DENIED`:** Đóng ứng dụng khác đang giữ webcam (Zoom/Teams/Camera) hoặc kiểm tra `Windows Settings > Privacy & security > Camera`.
- **Phòng tối hoặc ngược sáng:** Mở **Hiệu chỉnh & Tập cử chỉ (Dry-run)** để xem dòng **Chẩn đoán ánh sáng**; bật thêm đèn phía trước mặt hoặc tránh hướng thẳng webcam vào cửa sổ chói nắng.
- **Giới hạn thiết kế minh bạch:** Ứng dụng không can thiệp vào cửa sổ quyền Admin (UAC), màn hình khóa hoặc trò chơi toàn màn hình chưa cấp phép / có anti-cheat để bảo vệ an toàn hệ thống cho bạn.

---

## 4. Các tiện ích mới giúp dùng cực dễ ngay lần đầu

- **Sân Thử Nhanh 15 Giây (Tab 2):** Thử ngay bia ngắm chuột hồng tâm, lật slide ảo, cuộn đọc trang và chỉnh nhạc/âm lượng kèm **thanh tiến độ giữ cử chỉ `0–100%`** mà không cần mở phần mềm khác và không gửi lệnh ra Windows.
- **Đổi phím tắt tổng bằng cách nhấn trực tiếp:** Bấm `Đổi phím tắt` → `Nhấn trực tiếp tổ hợp phím mới...` → bấm tổ hợp bạn thích (ví dụ `Ctrl + Shift + G`) → `Áp dụng`.
- **Chế độ chữ lớn & HUD lớn cho Sofa / Máy chiếu:** Vào tab `Cài đặt & Dữ liệu` để chọn cỡ chữ `115%` / `125%`, kích thước HUD `Lớn rõ từ xa (316×64)` và `Giảm hiệu ứng chuyển động`.
- **Nút khắc phục lỗi 1-chạm & Báo cáo ẩn danh Offline:** Khi thiếu quyền camera hoặc trùng phím tắt, thanh thông báo sẽ hiện nút sửa ngay lập tức; nút `Xuất chẩn đoán ẩn danh (.txt Offline)` giúp lưu báo cáo kỹ thuật đã che tên thư mục người dùng mà không bao giờ gửi dữ liệu lên mạng.
- **Gỡ bỏ sạch sẽ (Non-Admin):** Trong tab `Cài đặt & Dữ liệu`, bấm `Gỡ sạch lối tắt & đăng ký` (hoặc chạy `MotionControlStudio.exe --uninstall-cleanup`), sau đó xóa thư mục giải nén. Cấu hình cá nhân nằm gọn tại `%LOCALAPPDATA%\MotionControlStudio`.
