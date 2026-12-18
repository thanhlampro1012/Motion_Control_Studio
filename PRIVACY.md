# Privacy Policy — Motion Control Studio & Browser Tab Bridge

**Effective Date:** December 18, 2026  
**Project Repository:** https://github.com/thanhlampro1012/Motion_Control_Studio

---

## English (Official Store & SignPath Privacy Statement)

**Motion Control Studio** (Windows desktop application) and **Motion Control Studio — Local Tab Bridge** (optional Microsoft Edge / Chromium Manifest V3 extension) are designed from the ground up as **100% offline, local-first software**:

1. **Zero Data Collection:** Neither the desktop application nor the browser extension collects, transmits, sells, or shares any personal data, telemetry, crash dumps, analytics, browsing history, URLs, or usage metrics.
2. **Zero Network Access (`SYS-07`):** The desktop application contains zero outbound network client APIs and opens zero TCP/UDP network sockets. The optional browser extension communicates **exclusively over a local Windows Named Pipe (`Native Messaging`)** with `MotionControlStudio.exe` running on the same machine and makes zero external HTTP/WebSocket requests.
3. **In-RAM Camera Processing Only:** Webcam video frames and 21-point hand landmarks are processed transiently in volatile memory (RAM) and immediately discarded. No images, video recordings, biometric templates, or face data are ever saved to disk or transmitted anywhere.
4. **Minimal Local Storage:** Only your own explicit preferences (`settings.json`, `profiles.json`, and bounded error metadata without window titles or URLs) are stored locally under `%LOCALAPPDATA%\MotionControlStudio\`.
5. **Browser Extension Permissions Explained:**
   - `nativeMessaging`: Connects locally to `MotionControlStudio.exe` to receive gesture commands (`Play/Pause`, `Next/Previous Slide`, `Smooth Scroll`).
   - `tabs`: Identifies the active or audible media tab so playback commands target the intended tab; URLs and tab titles are never logged or stored.
6. **Contact:** For privacy questions or security reports, please open an issue at https://github.com/thanhlampro1012/Motion_Control_Studio/issues or refer to [SECURITY.md](SECURITY.md).

---

## Tiếng Việt (Tóm tắt Chính sách Quyền riêng tư)

**Motion Control Studio** và tiện ích mở rộng **Cầu nối Tab Trình duyệt Cục bộ** hoạt động **100% ngoại tuyến trên máy cá nhân**:
- **Không thu thập hay gửi bất kỳ dữ liệu nào ra ngoài:** 0 máy chủ cloud, 0 analytics, 0 đăng nhập, 0 lưu lịch sử duyệt web.
- **Xử lý camera hoàn toàn trong RAM:** Khung hình webcam và tọa độ bàn tay chỉ tồn tại tức thời trong bộ nhớ RAM và bị hủy ngay lập tức; tuyệt đối không ghi ảnh/video xuống ổ đĩa và không nhận diện khuôn mặt.
- **Cầu nối trình duyệt chỉ dùng Native Messaging cục bộ:** Không mở cổng mạng TCP/UDP; quyền `nativeMessaging` và `tabs` chỉ dùng để gửi lệnh Phát/Dừng, Chuyển slide và Cuộn trang vào đúng tab đang mở.
