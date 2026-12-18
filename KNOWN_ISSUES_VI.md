# Giới Hạn Đã Biết & Hướng Dẫn Khắc Phục — Motion Control Studio (v1.0 Pre-Release)

Tài liệu này liệt kê trung thực các giới hạn thiết kế an toàn và cách xử lý tình huống thực tế trên Windows 11 x64 trước khi sử dụng.

---

## 1. Giới hạn an toàn có chủ đích (By Design)

1. **Một phím tắt tổng duy nhất (`Ctrl + Alt + M` mặc định):**
   - Ứng dụng không tạo nhiều phím tắt toàn cục cho từng chế độ nhằm tránh xung đột với phần mềm khác trên Windows. Khi bật (`ON`), ứng dụng tự động chọn đúng Profile theo cửa sổ bạn đang làm việc.
2. **Không điều khiển cửa sổ quyền Admin (UAC), Màn hình khóa hoặc Game có Anti-Cheat:**
   - Motion Control Studio luôn chạy ở quyền người dùng chuẩn (`asInvoker`, Non-Admin). Theo kiến trúc bảo mật UIPI của Windows, ứng dụng không tiêm phím/chuột vào Task Manager, Registry Editor, hộp thoại UAC hoặc game chống gian lận. Thanh HUD sẽ báo rõ: *"Tạm ngừng thao tác — cửa sổ quyền quản trị"* hoặc *"ứng dụng chưa cấp phép"*.
3. **Không tự bật lại Camera sau khi Sleep / Lock màn hình / Khởi động máy:**
   - Vì quyền riêng tư tuyệt đối, mỗi khi khóa máy (`Win + L`), gập màn hình laptop hoặc khởi động lại Windows, ứng dụng luôn tự động về trạng thái **`OFF` (nhả hoàn toàn webcam)**. Bạn nhấn phím tắt tổng khi muốn bắt đầu dùng lại.
4. **Media trên Trình duyệt mặc định dùng Phiên Toàn Cục OS (trừ khi bật tiện ích mở rộng cục bộ):**
   - Khi chưa cài tiện ích mở rộng cục bộ `browser-extension/`, lệnh Phát/Dừng media điều khiển phiên media đang hoạt động của Windows (Global Media Session). Nếu muốn điều khiển chính xác từng tab YouTube / Google Slides / Canva mà không phụ thuộc phiên toàn cục, hãy nạp thư mục `browser-extension/` vào Edge/Chrome và bấm **Đăng ký Edge/Chrome 1-chạm** trong tab `Cài đặt & Dữ liệu` (giao tiếp qua Named Pipe nội bộ, 0 mở cổng mạng).

---

## 2. Lưu ý môi trường & phần cứng

- **Thông báo Windows SmartScreen khi mở lần đầu:**
  - Gói ZIP miễn phí chưa gắn chứng chỉ ký số EV thương mại có thể hiển thị hộp thoại SmartScreen. Hãy kiểm tra mã băm `SHA-256` khớp với tệp `SHA256SUMS.txt` từ trang phát hành chính thức trước khi chạy. **Tuyệt đối không tắt Windows Defender / SmartScreen hay chạy bằng quyền Administrator.**
- **Bản `Lite` báo thiếu `.NET Desktop Runtime 10 x64`:**
  - Nếu máy bạn chưa cài sẵn `.NET 10 Desktop Runtime x64`, hãy chạy `KIEM_TRA_RUNTIME_LITE.cmd` để xem hướng dẫn tải trực tiếp từ Microsoft, hoặc dùng gói **`Standalone`** (đã tích hợp trọn bộ, giải nén chạy ngay).
- **Ánh sáng phòng quá tối hoặc ngược sáng mạnh từ cửa sổ phía sau lưng:**
  - Dù ứng dụng đã có bộ cân bằng sáng tự động `CLAHE` trong RAM khi thiếu sáng (`luma < 52`), việc ngồi quay lưng thẳng vào cửa sổ nắng gắt vẫn có thể làm bóng bàn tay bị đen đặc. Hãy mở **Hiệu chỉnh & Tập cử chỉ (Dry-run)** để xem chỉ số **Chẩn đoán ánh sáng** và xoay nhẹ góc webcam.
- **Webcam đang bị chiếm bởi Zoom / Teams / Google Meet:**
  - Trên Windows, phần lớn webcam UVC chỉ cho phép 1 tiến trình giữ luồng phần cứng tại một thời điểm. Nếu webcam đang dùng họp trực tuyến, ứng dụng sẽ báo `CAMERA_BUSY` và khóa thao tác an toàn thay vì tranh chấp driver.

---

## 3. Khôi phục cấu hình & Gỡ cài đặt sạch

- **Tự phục hồi khi tệp cấu hình lỗi:** Nếu `settings.json` hoặc `profiles.json` bị sửa tay sai cú pháp, ứng dụng tự động cách ly tệp lỗi sang `*.corrupt.<timestamp>.json` và khôi phục bản `.bak` an toàn gần nhất kèm thông báo rõ ràng.
- **Gỡ bỏ hoàn toàn:**
  1. Mở tab `Cài đặt & Dữ liệu` → bấm **Gỡ sạch lối tắt & đăng ký** (hoặc chạy `MotionControlStudio.exe --uninstall-cleanup`).
  2. Thoát hẳn ứng dụng từ khay hệ thống.
  3. Xóa thư mục ứng dụng đã giải nén (và xóa `%LOCALAPPDATA%\MotionControlStudio` nếu muốn xóa cả cấu hình cá nhân).
