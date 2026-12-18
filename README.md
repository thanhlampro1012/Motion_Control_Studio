# Motion Control Studio

[![Windows Build & Contract CI](https://github.com/thanhlampro1012/Motion_Control_Studio/actions/workflows/ci.yml/badge.svg)](https://github.com/thanhlampro1012/Motion_Control_Studio/actions/workflows/ci.yml)
![Platform](https://img.shields.io/badge/Platform-Windows%2011%20x64-0078D4)
![Privacy](https://img.shields.io/badge/Privacy-100%25%20Offline%20%C2%B7%200%20Network-247A79)
![License](https://img.shields.io/badge/License-MIT%20%2B%20Apache--2.0-green)

**Điều khiển Windows bằng cử chỉ tay qua webcam có sẵn — 100% miễn phí, 100% ngoại tuyến (Offline), xử lý hoàn toàn trong RAM, không đăng nhập và không cần quyền Administrator.**

> *Control Windows 11 x64 hands-free using your built-in webcam — one master global hotkey (`Ctrl + Alt + M`), 100% offline CPU inference, zero frame storage, zero network sockets, zero telemetry.*

---

## Ảnh chụp giao diện thực tế (100% Native WPF · Sáng & Tối)

| Quản lý Profiles & Bật nhanh 1-chạm (Chế độ Sáng) | Sân Thử Nhanh 15 Giây có Bia Ngắm Hồng Tâm (Chế độ Tối) |
|---|---|
| ![Profiles & Mapping Light Mode](docs/assets/ui-profiles-light.png) | ![15s Interactive Test Arena Dark Mode](docs/assets/ui-arena-dark.png) |

<p align="center">
  <img src="docs/assets/ui-coach-dark.png" alt="Gesture Coach Dry-run Skeleton Dark Mode" width="84%" />
  <br />
  <em>Phòng tập Gesture Coach (Dry-run 100% RAM — khung xương vector cục bộ, vùng tay chống mỏi & thanh tiến độ mở khóa Neutral 0–100%, không lưu khung hình)</em>
</p>

---

## Điểm nổi bật & Cam kết an toàn cốt lõi

| Nguyên tắc | Cách Motion Control Studio thực thi |
|---|---|
| **Một phím tắt tổng duy nhất** | Mặc định **`Ctrl + Alt + M`** (đổi trực tiếp bằng nhấn phím). Nhấn để **BẬT** mọi cử chỉ theo đúng ứng dụng đang mở; nhấn lại để **TẮT NGAY LẬP TỨC** (`<100 ms`), dừng worker và nhả sạch webcam. |
| **100% Offline & Riêng tư (`SYS-07`)** | Không gọi mạng, không cloud, không tài khoản, không lưu ảnh/video hay tiêu đề cửa sổ xuống ổ đĩa. Kiểm tra tĩnh CI xác nhận `0` thư viện mạng trong mã production và `0` socket TCP khi chạy. |
| **Cực nhẹ khi nghỉ (`OFF`)** | Ở trạng thái tắt, ứng dụng nằm gọn tại khay hệ thống (`~45 MiB` Private RAM, `0%` CPU, `0` tiến trình worker chạy nền). |
| **Khóa an toàn chống bấm nhầm** | Luôn đi qua **Xòe tay mở khóa (`Neutral ≥0.3s`)** / **Nắm tay khóa nhanh (`Fist ≥0.2s`)**, bảo vệ kép **`Dual-Target Click Guard`** (kiểm tra đồng thời cửa sổ nền trước & cửa sổ dưới con trỏ), **`Keyboard Auto-Pause`** tự tạm nghỉ `1.5s` khi bạn gõ phím/chạm chuột thật (0 keylogger, dùng `Win32 GetLastInputInfo`) và tự khóa trên cửa sổ Admin (UAC), màn hình khóa hoặc game toàn màn hình chưa cấp phép. |

---

## Tính năng sẵn dùng ngay trong 30 giây

- **3 Nút Bật Nhanh Theo Nhu Cầu & 8 Preset Phổ Biến:**
  - **Thuyết trình & Giảng dạy** (PowerPoint / WPS / LibreOffice Impress / PDF): vuốt trái/phải chuyển slide, chiếu **Tia Laser đỏ** hoặc **Đèn rọi Spotlight** xuyên chuột không lộ thanh công cụ.
  - **Xem phim & Nghe nhạc từ xa trên Sofa** (VLC / PotPlayer / Windows Media Player / Spotify / Trình duyệt): Phát/Tạm dừng, Qua bài, Tăng/Giảm âm lượng Core Audio `±3%`.
  - **Đọc Web, PDF, Ebook & Chuột `1-Euro`** (Chrome / Edge / Firefox / Acrobat / Kindle): cuộn 2 ngón mượt, bộ lọc con trỏ thích ứng `1-Euro` đứng im không rung, `Precision Pinch Assist` chống trượt tâm khi Click, hỗ trợ **Click chuột phải**, **Nhấp đúp**, **Kéo-thả an toàn 8 giây** và **Phóng to/Thu nhỏ 2 bàn tay** (opt-in).
- **Sân Thử Nhanh 15 Giây & Phòng Tập `Gesture Coach` (Dry-run):** Thử ngay bia ngắm hồng tâm, lật slide mini, cuộn trang và chỉnh nhạc kèm thanh tiến độ giữ `0–100%` hoàn toàn trong hộp cát (0 gửi lệnh OS).
- **Thân thiện mọi môi trường, Tinh chỉnh nâng cao & Khả tiếp cận:** Tự cân sáng phòng tối `CLAHE` trong RAM, vùng tay thấp chống mỏi vai, học tư thế cá nhân `Few-Shot`, 4 thanh trượt tùy chọn tinh chỉnh sâu (*Ngưỡng chụm Click*, *Quãng đường Vuốt*, *Tốc độ cuộn 2 ngón*, *Bán kính Spotlight*), **âm thanh phản hồi cực nhẹ (Opt-in, mặc định TẮT)**, **tự tiết kiệm pin `12 FPS` khi laptop rút sạc**, chạy mượt cả trên thư mục tiếng Việt có dấu, **song ngữ 100% Tiếng Việt / English (`ResourceDictionary`)** đổi tức thì, Dark/Light/System, phóng chữ `100%–125%`, HUD đa màn hình 3 cỡ, và xuất báo cáo chẩn đoán ẩn danh offline (`.txt`).
- **Tiện ích mở rộng trình duyệt cục bộ tùy chọn (`browser-extension/`):** Điều khiển chính xác tab video hoặc Google Slides qua **Native Messaging Named Pipe cục bộ** (0 mở cổng mạng, có Popup sao chép nhanh Extension ID).

---

## Tải về & Sử dụng (Windows 11 x64)

Tải từ trang **Releases** chính thức của kho này:

| Gói phát hành | Phù hợp với | Dung lượng tải ước tính | Yêu cầu thêm |
|---|---|---|---|
| **`MotionControlStudio-v2.0-Native-Setup-win-x64.exe`** *(Siêu nhẹ — Native C++20 ONNX, 0 Python)* | Bộ cài Windows **không cần quyền Admin**, mở camera nhanh, nhỏ gọn nhất | `53.68 MiB` | **Không cần cài thêm gì** |
| **`MotionControlStudio-v2.0-native-win-x64-lite.zip`** *(Siêu nhẹ Portable — Native C++20 ONNX)* | Máy đã có `.NET 10 Desktop Runtime x64` | `14.60 MiB` | `.NET 10 Desktop Runtime x64` từ Microsoft |
| **`MotionControlStudio-Setup-win-x64.exe`** *(Bản Chuẩn Python MediaPipe — Cài 1-chạm)* | Bộ cài Windows **không cần quyền Admin**, dự phòng chuẩn MediaPipe | `136.84 MiB` | **Không cần cài thêm gì** |
| **`MotionControlStudio-win-x64-standalone.zip`** *(Bản Portable Chuẩn)* | Giải nén chạy ngay trên mọi máy Windows 11 x64 | `162.63 MiB` | **Không cần cài thêm gì** |
| **`MotionControlStudio-browser-extension-v1.0.0.zip`** | Tùy chọn điều khiển từng Tab YouTube / Google Slides (Edge/Chrome) | `< 30 KiB` | Bật Cầu nối Tab cục bộ (0 mở cổng mạng) |

1. Kiểm tra mã băm `SHA-256` khớp với tệp `SHA256SUMS.txt` đi kèm bản phát hành.
2. Chạy bộ cài `.exe` hoặc giải nén bản ZIP vào bất kỳ thư mục nào (hỗ trợ đầy đủ đường dẫn tiếng Việt có dấu và khoảng trắng) và mở **`MotionControlStudio.exe`**.
3. Xem hướng dẫn 1 trang tại [QUICKSTART_VI.md](QUICKSTART_VI.md), kịch bản trải nghiệm 10 phút tại [BETA_TEST_GUIDE_VI.md](BETA_TEST_GUIDE_VI.md), giới hạn thiết kế tại [KNOWN_ISSUES_VI.md](KNOWN_ISSUES_VI.md), hướng dẫn phân phối SignPath/WinGet/Store tại [docs/DISTRIBUTION_GUIDE.md](docs/DISTRIBUTION_GUIDE.md) và checklist việc tiếp theo của chủ dự án tại [OWNER_NEXT_STEPS_VI.md](OWNER_NEXT_STEPS_VI.md).

> **Lưu ý về Windows SmartScreen:** Các bản miễn phí chưa gắn chứng chỉ ký số thương mại EV có thể hiện bảng bảo vệ SmartScreen khi mở lần đầu. Chỉ tải từ trang Releases chính thức và đối chiếu `SHA256SUMS.txt` — tuyệt đối không cần tắt Windows Defender hay chạy quyền Admin.

---

## Kiến trúc kỹ thuật

- **Host & UI (`.NET 10 LTS` WPF, 0 NuGet bên thứ ba ở production):** `MotionControl.Core`, `MotionControl.Storage`, `MotionControl.WorkerHost`, `MotionControl.Windows`, `MotionControl.App`.
- **On-Demand Vision Worker kép (100% tương thích giao thức `stdio JSONL v1`):**
  - **Engine `v2.0` Native C++20 + ONNX Runtime (`native-worker/`):** Windows Media Foundation (`IMFSourceReader`, `latest-frame slot = 1`) + Microsoft ONNX Runtime `v1.32.0` (`MIT`) + Windows CNG `bcrypt.dll` SHA-256 + 2 mô hình Google Apache-2.0 (`hand_detector.onnx` & `hand_landmarks_detector.onnx`) xuất trực tiếp từ `hand_landmarker.task` — **0 Python, 0 OpenCV, 0 FFmpeg**.
  - **Engine `v1.x` Python MediaPipe CPU (`worker/`):** `Python 3.12 x64` PyInstaller `--onedir` + MediaPipe Tasks CPU (`hand_landmarker.task` float16, Apache-2.0) + OpenCV (đã loại bỏ `39.26 MiB` FFmpeg thừa), giao tiếp `stdio JSONL v1` (`≤16 KiB/dòng`) có đồng bộ `ping`/`pong` monotonic (`RTT ≤100 ms`, `upperAge ≤250 ms`) và Windows Job Object tự diệt cây tiến trình khi thoát.

---

## Build, Kiểm thử & Đóng gói từ mã nguồn (Dành cho nhà phát triển)

Yêu cầu: Windows 11 x64, `.NET 10 SDK` ([global.json](global.json)), `Python 3.12 x64`.

```powershell
# 1. Cài đặt môi trường Python khóa phiên bản cho worker
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r worker\requirements.lock

# 2. Build Release với lockfile cố định (0 warnings, 0 errors)
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -Locked

# 3. Chạy toàn bộ 58/58 bài kiểm thử tự động (Blueprint + .NET Unit/Integration + Python MediaPipe CPU)
powershell -ExecutionPolicy Bypass -File .\scripts\test.ps1 -Configuration Release

# 4. Đóng gói Lite/Standalone ZIP kèm SBOM.json, LICENSE, SECURITY.md & SHA256SUMS.txt
powershell -ExecutionPolicy Bypass -File .\scripts\package.ps1

# 5. Chạy cổng kiểm chứng sạch (thư mục tiếng Việt có dấu, PATH tối giản, 0 TCP sockets)
powershell -ExecutionPolicy Bypass -File .\scripts\verify-release.ps1
```

---

## Trạng thái phát hành & Quy trình kiểm soát chất lượng (`M0–M6`)

- **Kiểm thử tự động & Đóng gói sạch (`M0–M5` + `v2.0` Native CI):** `58/58 PASS` (Blueprint contracts + `36` Core/Safety tests + `4` Real Subprocess/Unicode Integration tests + `18` Python Worker tests + cổng `verify-release.ps1` + job CI biên dịch & kiểm chứng thật MSVC C++20 ONNX Runtime).
- **Kiểm thử phần cứng thực tế & Beta (`M6`):** Phiên bản **`v1.1.0-rc.1`** (kèm bộ cài siêu nhẹ **`v2.0` Native C++20 ONNX**) là bản **Release Candidate / Pre-Release** sẵn sàng trải nghiệm thực tế và tiếp nhận đánh giá độc lập + kiểm thử webcam vật lý (`planning/ACCEPTANCE_CHECKLIST.md`, `planning/BETA_TEMPLATE.csv`, [OWNER_NEXT_STEPS_VI.md](OWNER_NEXT_STEPS_VI.md)) trước khi đóng dấu chính thức `v1.0.0`/`v1.1.0`.
- **Quy trình cộng tác 3 agent ngang quyền & Tài liệu hợp đồng:** Xem [AGENTS.md](AGENTS.md), [GEMINI.md](GEMINI.md), [codex.md](codex.md), [CLAUDE.md](CLAUDE.md), [docs/10_AGENT_COLLABORATION.md](docs/10_AGENT_COLLABORATION.md), [docs/11_QUALITY_GATES.md](docs/11_QUALITY_GATES.md), [SECURITY.md](SECURITY.md), [CONTRIBUTING.md](CONTRIBUTING.md) và [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- Kiểm tra tính nhất quán bộ tài liệu đặc tả bằng `python tools/validate_blueprint.py`.

## Giấy phép
Mã nguồn Motion Control Studio được phát hành theo giấy phép **MIT** ([LICENSE](LICENSE)). Các thư viện mã nguồn mở và trọng số mô hình MediaPipe (`Apache-2.0`) được liệt kê đầy đủ tại [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) và `SBOM.json`.
