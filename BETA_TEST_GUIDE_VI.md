# Hướng Dẫn Kiểm Thử Thực Tế 10 Phút (Beta Test Kit — M13)

Cảm ơn bạn đã tham gia trải nghiệm trước phát hành của **Motion Control Studio**! Toàn bộ quá trình thử nghiệm diễn ra **100% cục bộ trên máy của bạn** (0 thu thập dữ liệu ngầm, 0 kết nối Internet, 0 lưu ảnh webcam).

---

## Kịch bản trải nghiệm chuẩn (10 phút)

### Bước 1 — Giải nén & Khởi động an toàn (1 phút)
1. Giải nén gói `MotionControlStudio-win-x64-standalone.zip` vào bất kỳ thư mục nào của bạn (kể cả thư mục có dấu tiếng Việt và khoảng trắng).
2. Mở **`MotionControlStudio.exe`**.
3. **Kiểm tra nhanh:** Đèn LED cạnh webcam của bạn **KHÔNG SÁNG** khi vừa mở ứng dụng; góc trên bên phải cửa sổ hiển thị **`OFF · ĐÃ TẮT`**.

### Bước 2 — Thiết lập 1 lần & Vùng tay chống mỏi (2 phút)
1. Trong cửa sổ **Thiết lập 1 lần & Phòng tập Gesture Coach** (tự mở ở lần đầu, hoặc bấm nút trên thanh đầu trang):
   - Chọn tay thuận (**Tay phải** / **Tay trái**) và bấm **Vùng tay thấp chống mỏi**.
   - Bấm **Bật Camera Tập Thử** → đưa bàn tay xòe nhẹ lên ngang tầm ngực/bàn phím: quan sát thanh tiến độ giữ lấp đầy `0% → 100%` sang **`ARMED · Sẵn sàng`** và dòng **Chẩn đoán ánh sáng**.
   - Bấm **Hoàn tất & Lưu (Tắt Camera)** → xác nhận đèn LED webcam **TẮT NGAY**.

### Bước 3 — Thử cảm giác trong Sân Thử Nhanh 15 Giây (2 phút)
1. Chuyển sang tab **`Sân Thử Nhanh (15s)`** → bấm **Bật Camera Thử Ngay Tại Đây**.
2. Thử 4 ô tương tác an toàn ngay trong cửa sổ:
   - **Ô 1 (Bia ngắm hồng tâm):** Xòe tay `0.3s` → Trỏ 1 ngón đưa chấm vàng vào tâm xanh → Chụm ngón cái & trỏ để Click trúng hồng tâm.
   - **Ô 2 (Slide Mini):** Xòe tay → Vuốt ngang sang phải/trái để lật Slide `1/4 → 2/4`.
   - **Ô 3 (Cuộn trang):** Đưa 2 ngón lên/xuống để cuộn dòng.
   - **Ô 4 (Âm lượng & Nhạc):** Giữ bàn tay 4 ngón (gập cái) `0.5s` để Phát/Dừng, ngón cái lên/xuống `±3%`.
3. Chuyển sang tab khác → xác nhận ứng dụng tự động dừng và nhả camera ngay lập tức.

### Bước 4 — Dùng thật với 1 phím tắt tổng `Ctrl + Alt + M` (4 phút)
1. Ở tab **`Profiles & Ánh xạ`**, bấm 1 trong 3 nút **Bật nhanh theo nhu cầu** (ví dụ *Thuyết trình & Tia Laser* hoặc *Đọc Web, PDF, Ebook & Chuột 1-Euro*).
2. Mở trình duyệt Web / tệp PDF hoặc PowerPoint của bạn.
3. Nhấn **`Ctrl + Alt + M`** để **BẬT** → thử cuộn trang, di chuột hoặc lật slide + chiếu tia Laser.
4. Thử chuyển sang một ứng dụng lạ chưa cấp phép (ví dụ Notepad hoặc Task Manager) → xác nhận thanh HUD chuyển sang *Tạm ngừng thao tác / An toàn* và không bấm nhầm.
5. Nhấn lại **`Ctrl + Alt + M`** để **TẮT** → xác nhận thanh HUD biến mất và đèn webcam tắt trong tích tắc.

### Bước 5 — Ghi nhận phản hồi & Báo cáo ẩn danh tùy chọn (1 phút)
- Nếu gặp bất kỳ thông báo lỗi hoặc điểm nào chưa thuận tay, bạn có thể vào tab **`Cài đặt & Dữ liệu`** → bấm **`Xuất chẩn đoán ẩn danh (.txt Offline)...`** để xem tệp văn bản thuần túy (bạn kiểm tra trực tiếp nội dung tệp trước khi quyết định gửi kèm góp ý cho nhóm phát triển).
- Đánh giá nhanh 4 câu hỏi:
  1. Bạn mất bao lâu để hiểu quy tắc *Xòe tay mở khóa → Thực hiện cử chỉ*?
  2. Cảm giác di chuột `1-Euro` và chụm `Pinch` click có dễ trúng nút bạn muốn không?
  3. Trong 5–10 phút dùng, có lần nào cử chỉ kích hoạt ngoài ý muốn không?
  4. Bạn thích dùng tính năng nào nhất (Lật slide + Laser/Spotlight, Cuộn Web/PDF, hay Xem phim/Nhạc từ xa)?
