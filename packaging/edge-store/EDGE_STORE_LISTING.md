# Microsoft Edge Add-ons Store — Hồ Sơ Nộp Sẵn Copy-Paste (0đ Miễn Phí)

Truy cập **Microsoft Partner Center (Edge Add-ons)**: https://partner.microsoft.com/dashboard/microsoftedge/overview  
Đăng nhập tài khoản Microsoft cá nhân → **Create new extension** → tải lên gói ZIP **`MotionControlStudio-browser-extension-v1.0.2.zip`** (hoặc nén thư mục `browser-extension/`).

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
Wave to pause or play the tab that has sound, and to turn Google Slides. Needs the free Motion Control Studio app.
```

### English (`en-US`) — Full Description
```text
Motion Control Studio lets you control Windows with your hand and a webcam. This extension tells it which browser tab you mean.

With the extension you can:
- pause and play the tab that has sound, even while you are working in another window
- jump 10 seconds forward or back in a video
- turn slides in Google Slides and other web presentations
- scroll a long page

To connect, click the extension, copy the code, and paste it in the app under Settings.

The extension talks only to the app on your PC. It makes no network requests and keeps no record of the pages you visit. The source code is open under the MIT licence: https://github.com/thanhlampro1012/Motion_Control_Studio
```

### Tiếng Việt (`vi-VN`) — Mô tả ngắn
```text
Vẫy tay để dừng, phát đúng thẻ đang có tiếng và lật Google Slides. Cần ứng dụng miễn phí Motion Control Studio.
```

### Tiếng Việt (`vi-VN`) — Mô tả đầy đủ
```text
Motion Control Studio cho bạn điều khiển Windows bằng tay trước webcam. Tiện ích này giúp ứng dụng biết bạn đang nói tới thẻ nào trong trình duyệt.

Có tiện ích, bạn có thể:
- dừng và phát đúng thẻ đang có tiếng, kể cả khi đang làm ở cửa sổ khác
- tua tới, tua lại 10 giây
- lật Google Slides và các trang trình chiếu trên web
- cuộn trang dài

Để nối, bấm vào tiện ích, chép mã, rồi dán vào phần Cài đặt của ứng dụng.

Tiện ích chỉ nói chuyện với ứng dụng trên máy bạn. Nó không gửi gì lên mạng và không ghi lại trang bạn xem. Mã nguồn mở theo giấy phép MIT: https://github.com/thanhlampro1012/Motion_Control_Studio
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
3. In Motion Control Studio, open Settings, turn on the browser connection and paste the code.
4. Even without the desktop companion installed, the popup opens cleanly and displays the Extension ID with zero errors.
```
