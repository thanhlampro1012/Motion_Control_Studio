# Chính Sách Bảo Mật & Quyền Riêng Tư (Security & Privacy Policy)

## 1. Cam kết thiết kế an toàn của Motion Control Studio
- **100% Cục bộ (Zero Network / `SYS-07`):** Ứng dụng không chứa bất kỳ thư viện gửi mạng ra ngoài nào trong mã nguồn production (`src/`, `worker/`), không đăng nhập, không telemetry, không tự động cập nhật âm thầm.
- **Xử lý 100% trong RAM:** Khung hình từ webcam chỉ tồn tại trong bộ nhớ RAM của tiến trình `motion_worker.exe` và bị hủy ngay lập tức sau mỗi khung; tuyệt đối không lưu hình ảnh, video, tọa độ tay hay tiêu đề cửa sổ xuống ổ đĩa.
- **Tôn trọng ranh giới quyền hạn Windows (Non-Admin / UIPI):** Ứng dụng chạy bằng quyền người dùng chuẩn (`asInvoker`), tự động khóa thao tác khi cửa sổ đang chọn có quyền Administrator (UAC), màn hình khóa (Secure Desktop) hoặc trò chơi toàn màn hình chưa cấp phép.
- **Kiểm định toàn vẹn mô hình (SHA-256 Anti-TOCTOU):** Trọng số `hand_landmarker.task` được đọc vào bộ đệm RAM và kiểm tra khớp mã băm `SHA-256` trong `worker/models/manifest.json` trước khi nạp vào MediaPipe CPU.
- **Gói phân phối chưa ký số EV:** Bản miễn phí đi kèm tệp `SHA256SUMS.txt` và `SBOM.json`. Không bao giờ tắt Windows Defender/SmartScreen hay chạy ứng dụng với quyền Administrator.

## 2. Báo cáo lỗ hổng bảo mật
Nếu bạn phát hiện lỗ hổng liên quan đến:
- Rò rỉ trạng thái camera hoặc tiến trình worker mồ côi sau khi bấm tắt `OFF`
- Vượt qua ranh giới `Dual-Target Click Guard`, `Typed Allowlist` hoặc kiểm tra `UIPI / Secure Desktop`
- Lỗ hổng phân tích tệp nhập `.json` / `.mcsprofile` hoặc giao thức `stdio JSONL` / `Named Pipe`

Vui lòng **không** mở Issue công khai chứa mã khai thác. Hãy gửi báo cáo trực tiếp qua **GitHub Security Advisories** (`Security` → `Report a vulnerability`) tại repository này kèm các bước tái hiện tối thiểu. Chúng tôi sẽ phản hồi và ưu tiên phát hành bản vá khẩn cấp (`P0`).
