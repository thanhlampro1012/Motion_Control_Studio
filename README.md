# Motion Control Studio

Vẫy tay trước webcam để lật slide, tua nhạc, cuộn trang, di chuột. Chạy trên Windows 11, không cần mạng, không cần tài khoản.

![Camera đang bật, bóng bàn tay hiện trên bức tường màu cà chua](docs/assets/dang-bat.png)

Bàn tay của bạn hiện thành cái bóng trên tường, như trò chiếu bóng hồi nhỏ. Giơ chữ V thì ra con thỏ, chụm tay thì ra con ngỗng. Nhìn bóng là biết máy đã hiểu mình muốn gì.

## Bắt đầu

1. Tải bản mới nhất ở trang [Releases](https://github.com/thanhlampro1012/Motion_Control_Studio/releases) rồi mở lên. Camera chưa bật.
2. Trang **Tập** mở ra trước. Bạn dùng chuột làm bàn tay, học chín động tác mà chưa cần camera.
3. Sang trang **Dùng ở đâu**, bật những ứng dụng bạn muốn điều khiển.
4. Nhấn `Ctrl + Alt + M` để bật camera. Nhấn lần nữa để tắt. Phím này đổi được.

Hướng dẫn một trang: [QUICKSTART_VI.md](QUICKSTART_VI.md). Những chỗ còn hạn chế: [KNOWN_ISSUES_VI.md](KNOWN_ISSUES_VI.md).

| Động tác | Việc |
|---|---|
| Xòe tay, để yên một nhịp | Bắt đầu. Động tác nào cũng đi từ đây |
| Trỏ một ngón | Di chuột, hoặc chấm đỏ khi trình chiếu |
| Chụm ngón cái và ngón trỏ | Bấm chuột |
| Hai ngón, đưa lên xuống | Cuộn |
| Vẫy ngang | Đổi trang, đổi bài |
| Giữ chữ V | Phát hoặc dừng |
| Ngón cái lên, xuống | To, nhỏ tiếng |
| Nắm tay | Nghỉ, muốn khua tay thế nào cũng được |

| Tập bằng chuột | Bắt đom đóm trong 30 giây |
|---|---|
| ![Trang tập, bóng tay chụm lại như con ngỗng](docs/assets/tap.png) | ![Trò bắt đom đóm trên bức tường tối](docs/assets/dom-dom.png) |

## Camera của bạn

- Camera chỉ bật khi bạn bấm, và khi đó luôn có bóng tay nhỏ ở góc màn hình để bạn biết.
- Hình đi qua bộ nhớ của máy rồi mất. Không lưu, không gửi đi đâu. Ứng dụng không mở kết nối mạng nào.
- Khóa máy, gập máy hay thoát ứng dụng thì camera tắt, và không tự bật lại.
- Tay chỉ dùng được trong những ứng dụng bạn đã bật. Cửa sổ quản trị, màn hình khóa và trò chơi có chống gian lận thì không đụng tới.
- Bạn gõ phím hay động chuột thật thì tay nhường ngay.

Chi tiết ở [PRIVACY.md](PRIVACY.md).

## Chọn bản tải

| Tệp | Khi nào chọn |
|---|---|
| `MotionControlStudio-v2.0-Native-Setup-win-x64.exe` | Hầu hết mọi người. Nhẹ nhất, cài không cần quyền quản trị |
| `MotionControlStudio-v2.0-native-win-x64-lite.zip` | Không muốn cài, máy đã có .NET 10 Desktop Runtime |
| `MotionControlStudio-Setup-win-x64.exe` | Bản trên không chạy được với camera của bạn |
| `MotionControlStudio-win-x64-standalone.zip` | Không muốn cài, và máy chưa có gì |
| `MotionControlStudio-browser-extension-*.zip` | Muốn dừng, phát đúng thẻ trình duyệt đang có tiếng |

Ứng dụng chưa có chữ ký số nên Windows có thể hỏi lại khi mở lần đầu. Chỉ tải từ trang Releases và so mã trong `SHA256SUMS.txt`.

Muốn để cài đặt trong USB hay thư mục riêng: `MotionControlStudio.exe --data-dir D:\ThuMucCuaBan`.

## Dành cho người viết mã

Cần Windows 11 x64, .NET 10 SDK và Python 3.12.

```powershell
py -3.12 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r worker\requirements.lock
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1 -Configuration Release -Locked
powershell -ExecutionPolicy Bypass -File .\scripts\test.ps1 -Configuration Release
powershell -ExecutionPolicy Bypass -File .\scripts\package.ps1
```

- `src/MotionControl.App`: cửa sổ, bóng tay, trang tập (WPF).
- `src/MotionControl.Core`: đọc động tác, chọn ứng dụng, luật an toàn.
- `native-worker`: nhận diện bàn tay bằng C++ và ONNX Runtime. `worker`: bản dự phòng bằng Python và MediaPipe.

Cách các phần nối với nhau: [docs/03_ARCHITECTURE.md](docs/03_ARCHITECTURE.md). Góp mã: [CONTRIBUTING.md](CONTRIBUTING.md). Báo lỗi bảo mật: [SECURITY.md](SECURITY.md).

## Giấy phép

Mã nguồn theo giấy phép [MIT](LICENSE). Mô hình bàn tay của Google và các thư viện khác ghi ở [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

*In English: control Windows 11 with your hand and a webcam. Offline, free, MIT. The app itself is available in English under Settings.*
