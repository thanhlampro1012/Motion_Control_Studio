# Những chỗ còn hạn chế

Bản này là bản thử (pre-release). Các bài kiểm thử tự động đã qua, nhưng nó mới được thử với ít webcam thật.

## Cố ý như vậy

- **Chỉ có một phím tắt.** Ứng dụng tự biết bạn đang ở PowerPoint hay trình duyệt, nên không cần phím cho từng nơi.
- **Không điều khiển cửa sổ quản trị, màn hình khóa và trò chơi có chống gian lận.** Windows không cho, và ứng dụng cũng không tìm cách lách.
- **Camera không tự bật lại** sau khi khóa máy, gập máy hoặc khởi động lại.
- **Tay chưa dùng được ở ứng dụng lạ** cho tới khi bạn bật ứng dụng đó ở trang **Dùng ở đâu**.

## Có thể gặp

- **Windows hỏi lại khi mở lần đầu**, vì ứng dụng chưa có chữ ký số. Tải từ trang Releases và so mã trong `SHA256SUMS.txt`. Đừng tắt Windows Defender, đừng chạy bằng quyền quản trị.
- **Bản lite báo thiếu .NET.** Chạy `KIEM_TRA_RUNTIME_LITE.cmd` để xem cách cài, hoặc dùng bản standalone.
- **Zoom, Teams đang giữ camera.** Phần lớn webcam chỉ cho một ứng dụng dùng một lúc.
- **Ngồi quay lưng ra cửa sổ nắng.** Tay tối đen thì máy không đọc được, dù đã bật **Nhìn rõ hơn khi phòng tối**.
- **Phát, dừng nhạc trong trình duyệt nhầm sang Spotify.** Windows chỉ biết một chỗ đang phát nhạc. Cài tiện ích trình duyệt trong thư mục `browser-extension` để chọn đúng thẻ.
- **Đổi camera, tay hay dùng, khoảng tay hoặc danh sách ứng dụng lúc đang bật** thì camera tắt để nhận thay đổi, rồi có nút **Bật lại**. Các chỉnh sửa khác áp dụng ngay.

## Khi tệp cài đặt hỏng

Ứng dụng tự cất tệp hỏng sang `*.corrupt.<thời gian>.json`, lấy lại bản sao gần nhất và báo cho bạn biết.
