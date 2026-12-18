# 09 — Nguồn kỹ thuật và kiểm tra bản quyền

- MediaPipe Tasks Python setup/Windows wheels and PyInstaller: https://developers.google.com/edge/mediapipe/solutions/setup_python — verify Python 3.12 and selected stable versions; model files require explicit bundling.
- Hand Landmarker: https://developers.google.com/edge/mediapipe/solutions/vision/hand_landmarker — 21 landmarks, live/video mode, tracking, confidence; model license separately verify; CPU benchmark from docs not representative of Windows laptop.
- RegisterHotKey: https://learn.microsoft.com/en-us/windows/desktop/api/winuser/nf-winuser-registerhotkey — MOD_NOREPEAT, conflicts, unregister.
- GetForegroundWindow: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getforegroundwindow — foreground HWND may be null; profile based on verified process, not tab guess.
- SendInput: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput — input injection subject to UIPI, cannot target higher integrity; no bypass.
- OpenCV VideoCapture reference (confirm APIs against pinned release): https://docs.opencv.org/4.x/d8/dfe/classcv_1_1VideoCapture.html — read/release/backends; device-specific driver issues.
- PyInstaller operating modes (review when packaging): https://pyinstaller.org/en/stable/operating-mode.html — one-folder vs one-file; build Windows x64 on Windows.


## Nguồn chung (đã tra cứu 09/12/2026)
- Microsoft .NET lifecycle: https://learn.microsoft.com/en-us/dotnet/core/releases-and-support — chọn .NET 10 LTS; pin servicing release stable thực tế ở M0.
- .NET publish: https://learn.microsoft.com/en-us/dotnet/core/deploying/ — so sánh framework-dependent và self-contained.
- Single-file: https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview — single file không đồng nghĩa nhỏ hoặc nhanh; runtime/native extraction cần benchmark.
- Windows distribution: https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path — lựa chọn portable/installer và signing.
- WPF DPI: https://learn.microsoft.com/en-us/windows/desktop/hidpi/declaring-managed-apps-dpi-aware — kiểm thử per-monitor DPI.

Tài liệu là đề xuất kỹ thuật, không phải kết quả benchmark. Trước khi pin package, mở upstream release/license chính thức, ghi phiên bản/hash/giấy phép, điều kiện phân phối model/driver/assets và phụ thuộc gián tiếp. Không copy nguyên tài liệu nguồn; API có thể thay đổi theo version.

## Quy tắc agent và packaging (kiểm tra lại 09/12/2026)
- Codex, custom instructions AGENTS.md: https://developers.openai.com/codex/guides/agents-md — file codex.md không được giả định tự load.
- Claude Code: https://code.claude.com/docs/en/how-claude-code-works — CLAUDE.md, project context.
- Antigravity Rules: https://antigravity.google/docs/rules/ — AGENTS.md/GEMINI.md tại workspace root, không cần cấu hình quyền rộng.
- Microsoft WPF trimming incompatibility: https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities — PublishTrimmed=false, không NativeAOT WPF cho MVP; giảm asset/dependency trước.

MediaPipe Hand Landmarker API: https://developers.google.com/edge/api/mediapipe/python/mp/tasks/vision/HandLandmarker — async may drop frames; timestamps monotonic; use real result fields, no fabricated confidence.
