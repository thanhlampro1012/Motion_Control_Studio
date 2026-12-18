# Motion Control Studio `v1.1.0-rc.1` (+ `v2.0` Native C++20 ONNX Runtime Engine)

Điều khiển Windows 11 x64 bằng cử chỉ tay qua webcam có sẵn — **100% miễn phí, 100% Offline, xử lý trong RAM, 1 phím tắt tổng duy nhất (`Ctrl + Alt + M`), 0 keylogger và không cần quyền Administrator.**

> *Now shipping both the Ultra-Light **v2.0 Native C++20 + ONNX Runtime** engine (Zero Python, Zero OpenCV, Zero FFmpeg) and the standard **Python MediaPipe CPU** bundle, alongside Opt-in Sound Feedback, Automatic Laptop Battery Saver, and 100% runtime Bilingual VI/EN WPF ResourceDictionaries.*

---

## 1. Điểm mới đột phá trong `v1.1.0-rc.1` (`ADR-006`)

1. **Bộ máy siêu nhẹ `v2.0` Native C++20 + ONNX Runtime (`native-worker/`, 0 Python):**
   - Thu hình trực tiếp qua **Windows Media Foundation (`IMFSourceReader`, `latest-frame slot = 1`)**, chạy suy luận 2 tầng **BlazePalm 192×192 + HandLandmarker 224×224** bằng **Microsoft ONNX Runtime `v1.32.0` (`MIT`)** trên 2 mô hình Google Apache-2.0 (`hand_detector.onnx`, `hand_landmarks_detector.onnx`) xuất trực tiếp từ `hand_landmarker.task`.
   - Kiểm định `SHA-256` bằng Windows CNG (`bcrypt.dll`) và nạp mô hình hoàn toàn từ RAM (hỗ trợ 100% thư mục tiếng Việt có dấu), giữ nguyên giao thức `stdio JSONL v1`.
   - Chọn linh hoạt trong Tab *Thiết bị & Chất lượng*: **Tự động** *(ưu tiên Native C++20 nếu có, dự phòng Python)* / **Native C++20 ONNX** / **Python MediaPipe**.
2. **Âm thanh phản hồi cực nhẹ (Opt-in, mặc định TẮT):**
   - Tổng hợp sóng WAV PCM 16-bit/44.1 kHz ngay trong RAM và phát bất đồng bộ qua `winmm.dll` (`PlaySound(SND_MEMORY | SND_ASYNC)`) khi Bật/Tắt hoặc kích hoạt cử chỉ rời rạc — hữu ích khi đứng thuyết trình xa màn hình, **0 ghi đĩa, 0 thư viện ngoài**.
3. **Tự động tiết kiệm pin khi laptop rút sạc (mặc định BẬT):**
   - Đọc trạng thái nguồn qua `Win32 GetSystemPowerStatus()`; tự hạ luồng nhận diện về `480×360 @ 12 FPS` khi dùng pin và khôi phục `640×480 @ 15 FPS` khi cắm sạc, hiển thị ngay trên thanh tín hiệu RAM.
4. **Song ngữ 100% Tiếng Việt / English (`ResourceDictionary`):**
   - Toàn bộ nhãn, nút bấm, tab và cửa sổ Hiệu chỉnh chuyển sang `Strings.vi.xaml` & `Strings.en.xaml` (khớp 100% key được kiểm định tự động trong unit test), đổi ngôn ngữ tức thì không cần khởi động lại.

---

## 2. Chọn gói tải về & Kiểm định mã băm SHA-256 (Biên dịch sạch trên GitHub Actions)

| Tệp phát hành | Động cơ nhận diện | Dung lượng | Mã băm `SHA-256` |
|---|---|---|---|
| **`MotionControlStudio-v2.0-Native-Setup-win-x64.exe`** *(Siêu nhẹ — Cài 1-chạm Non-Admin)* | Native C++20 + ONNX Runtime (0 Python) | `53.68 MiB` | `2dc7bc1dc879cc3f833c112b710dc80ad904935da9642267980d7883ad0de69a` |
| **`MotionControlStudio-v2.0-native-win-x64-standalone.zip`** *(Siêu nhẹ Portable)* | Native C++20 + ONNX Runtime (0 Python) | `76.69 MiB` | `8b3d96b45a8ae2651e5ebeb2abf1ebcaf0c8e1b11b3a46d4f47786b9581d06b9` |
| **`MotionControlStudio-v2.0-native-win-x64-lite.zip`** *(Siêu nhẹ cho máy đã có .NET 10)* | Native C++20 + ONNX Runtime (0 Python) | `14.60 MiB` | `9255ac4d0268bd9d41fd18b28b387c8634f25f08cc77c1693907456cfbc08c28` |
| **`MotionControlStudio-Setup-win-x64.exe`** *(Bản chuẩn — Cài 1-chạm Non-Admin)* | Python 3.12 + MediaPipe CPU | `136.84 MiB` | `099247fe6efecaad13e4dfc287a587b265aedc4a97f0e23d7bfbec03bb47db00` |
| **`MotionControlStudio-win-x64-standalone.zip`** *(Bản chuẩn Portable)* | Python 3.12 + MediaPipe CPU | `162.63 MiB` | `f884e402928569fdabdc90783d885769cdd93d2c3a96fabfbb9bd696c9fa399f` |
| **`MotionControlStudio-win-x64-lite.zip`** *(Bản chuẩn Lite)* | Python 3.12 + MediaPipe CPU | `100.54 MiB` | `8b8f8273e2ae454aae71efee9df80b038fbc01f91e7f715acc372139eaa62b4e` |
| **`MotionControlStudio-browser-extension-v1.0.0.zip`** *(Cầu nối Tab Edge/Chrome)* | Native Messaging Named Pipe | `20.2 KiB` | `5288bc891214534e4e5a2bb8161dced7d7b6de3fb43831e4` |
| **`SHA256SUMS.txt` & `SBOM.json`** | — | — | Danh sách checksum & CycloneDX 1.5 |

---

## 3. Lưu ý kiểm chứng & An toàn

- **`58/58` bài kiểm thử tự động .NET/Python PASS** + cổng `verify-release.ps1` (`0` PDB, `0` FFmpeg, `0` socket TCP) + **CI MSVC C++20 Native ONNX Runtime** (`--self-check`, `--benchmark-dummy`, đường dẫn tiếng Việt có dấu, `--synthetic-smoke`) đều đạt **`PASS`**.
- Bản `v1.1.0-rc.1` là **Pre-Release Candidate** chờ chủ dự án kiểm thử webcam vật lý (cả bản Native C++20 ONNX lẫn bản Python chuẩn) theo [OWNER_NEXT_STEPS_VI.md](../OWNER_NEXT_STEPS_VI.md).
- **Windows SmartScreen:** Do bản miễn phí chưa gắn chứng chỉ ký số thương mại EV, Windows có thể hiển thị cảnh báo SmartScreen lần đầu mở. Hãy đối chiếu `SHA-256` trong `SHA256SUMS.txt` và **không** tắt Windows Defender hay chạy quyền Admin.
