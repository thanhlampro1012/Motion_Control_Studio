# Microsoft Edge Add-ons Store — Hồ Sơ Nộp Sẵn Copy-Paste (0đ Miễn Phí)

Truy cập **Microsoft Partner Center (Edge Add-ons)**: https://partner.microsoft.com/dashboard/microsoftedge/overview  
Đăng nhập tài khoản Microsoft cá nhân → **Create new extension** → tải lên gói ZIP **`MotionControlStudio-browser-extension-v1.0.1.zip`** (hoặc nén thư mục `browser-extension/`).

---

## 1. Ảnh đồ họa chuẩn kích thước (đã tạo sẵn trong `packaging/edge-store/`)

| Ô tải ảnh trên Partner Center | Tệp sẵn có | Kích thước chuẩn |
|---|---|---|
| **Store Logo (Bắt buộc)** | `packaging/edge-store/store_logo_300x300.png` | `300 × 300 px` |
| **Small Promotional Tile (Khuyên dùng)** | `packaging/edge-store/promo_tile_440x280.png` | `440 × 280 px` |
| **Screenshots (Bắt buộc ít nhất 1 ảnh)** | `packaging/edge-store/screenshot_1280x800.png` | `1280 × 800 px` |

---

## 2. Thông tin gian hàng (Copy-Paste trực tiếp)

- **Category:** `Productivity`
- **Website URL:** `https://github.com/thanhlampro1012/Motion_Control_Studio`
- **Privacy Policy URL:** `https://github.com/thanhlampro1012/Motion_Control_Studio/blob/main/PRIVACY.md`
- **Support Contact URL:** `https://github.com/thanhlampro1012/Motion_Control_Studio/issues`

### English (`en-US`) — Short Description (≤132 chars)
```text
Control active video tabs, lectures & Google Slides hands-free via Motion Control Studio local Native Messaging (100% Offline).
```

### English (`en-US`) — Full Description
```text
Motion Control Studio — Local Tab Bridge connects your browser directly to the free, open-source Motion Control Studio desktop app on Windows 11 using Chrome/Edge Native Messaging (local Windows Named Pipe).

Key features:
• Target the exact active or audible video tab (YouTube, Vimeo, online lectures) for hands-free Play/Pause and Next/Previous.
• Advance slides smoothly in Google Slides, Canva, or web presentations using hand gestures.
• Smooth hands-free page scrolling while reading long articles or PDFs.
• Built-in 1-click Extension ID copy popup for fast local pairing with Motion Control Studio.

Strict Privacy & Security Guarantee:
• 100% Offline — makes ZERO outbound HTTP, WebSocket, or cloud network requests.
• Collects ZERO browsing history, URLs, page content, or telemetry.
• Open-source MIT License: https://github.com/thanhlampro1012/Motion_Control_Studio
```

### Tiếng Việt (`vi-VN`) — Mô tả ngắn
```text
Điều khiển tab video/bài giảng và Google Slides rảnh tay qua cầu nối Native Messaging cục bộ của Motion Control Studio (100% Offline).
```

### Tiếng Việt (`vi-VN`) — Mô tả đầy đủ
```text
Motion Control Studio — Cầu nối Tab Cục bộ kết nối trình duyệt với ứng dụng Windows miễn phí Motion Control Studio thông qua giao thức Native Messaging cục bộ (Windows Named Pipe — hoàn toàn không mở cổng mạng).

Tính năng nổi bật:
• Điều khiển chính xác tab đang phát video (YouTube, bài giảng trực tuyến) để Phát/Tạm dừng, Qua bài rảnh tay.
• Chuyển trang mượt trên Google Slides và bài thuyết trình nền web.
• Cuộn mượt tài liệu dài và bài báo bằng cử chỉ 2 ngón tay.
• Cửa sổ Popup tích hợp nút sao chép nhanh Extension ID để ghép nối 1-chạm trong ứng dụng.

Cam kết Quyền riêng tư tuyệt đối:
• 100% Ngoại tuyến — KHÔNG gửi bất kỳ yêu cầu mạng nào ra máy chủ bên ngoài.
• KHÔNG thu thập lịch sử duyệt web, URL hay bất kỳ dữ liệu cá nhân nào.
• Mã nguồn mở MIT: https://github.com/thanhlampro1012/Motion_Control_Studio
```

---

## 3. Notes for Certification (Giải trình quyền & Hướng dẫn Reviewer Microsoft)

Copy nguyên đoạn dưới đây vào ô **Notes for certification** để duyệt nhanh không bị từ chối:

```text
This extension is an optional local companion bridge for the open-source Windows 11 desktop application "Motion Control Studio" (MIT License: https://github.com/thanhlampro1012/Motion_Control_Studio).

Permission Justification:
1. "nativeMessaging": Required to receive local gesture actions (Play/Pause, Next/Previous, Scroll) strictly from the user's locally installed MotionControlStudio.exe over Windows Named Pipe. Zero remote servers or network ports are used.
2. "tabs": Used solely to locate the currently active or audible tab so playback/slide commands are sent to the right tab. No URLs, tab titles, or browsing history are stored or transmitted.
3. "content_scripts" (http/https): Minimal listener that executes Play/Pause on HTML5 <video>/<audio> elements, arrow navigation on web presentations, or smooth window scrolling only when triggered by an explicit local Native Messaging command from the companion app.

How to Test:
1. Install Motion Control Studio (Windows 11 x64) from https://github.com/thanhlampro1012/Motion_Control_Studio/releases (no admin privileges required).
2. Click the extension toolbar icon to open the popup and copy the 32-character Extension ID.
3. In Motion Control Studio -> Settings & Data -> paste the Extension ID and click "1-Click Register Edge/Chrome" + enable Browser Bridge.
4. Even without the desktop companion installed, the popup opens cleanly and displays the Extension ID with zero errors.
```
