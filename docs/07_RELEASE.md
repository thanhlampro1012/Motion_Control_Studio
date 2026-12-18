# 07 — Setup, đóng gói, phát hành và vận hành

## Máy phát triển (không phải yêu cầu người dùng cuối)
- Windows 11 x64 được hỗ trợ, Git, .NET 10 SDK bản servicing stable, Visual Studio/Build Tools có workload .NET Desktop hoặc VS Code. Chỉ cài Python/C++ nếu milestone dự án cần. Dùng SDK chính thức, xác minh kiến trúc x64. `dotnet --info`, `git --version`; ghi phiên bản thật vào `artifacts/qa/environment.txt`. `global.json` pin SDK stable đã chạy test; `packages.lock.json` và `RestoreLockedMode` ở CI. Không tự chọn prerelease.
- Windows 11 x64 là nền tảng chính; Windows 10 chỉ best-effort nếu còn môi trường được hỗ trợ, không quảng cáo hỗ trợ trước khi test. ARM64, macOS, Linux không thuộc MVP. Không yêu cầu cài SDK, Git, Python, Node hoặc Visual Studio cho người dùng.
- Tạo solution và projects theo docs/03. `dotnet restore`, `dotnet build -c Release --no-restore`, `dotnet test -c Release --no-build`; nếu lần đầu chưa có test project, M0 chưa pass. Dùng Windows runner để build WPF. CI tự động unit tests, không thay hardware test. Không tạo GitHub Pages để chạy desktop app: Pages chỉ là landing page/documentation tùy chọn.

## Hai loại gói, cùng bộ tính năng
- Lite/Framework-dependent: dùng .NET Desktop Runtime 10 x64 đã cài. Gói nhỏ; phát hiện runtime thiếu và chỉ người dùng tới nguồn Microsoft. Không hứa tổng dung lượng nhỏ hơn self-contained trên máy chưa có runtime. Không tự cài runtime âm thầm.
- Standalone/Self-contained: bao gồm runtime. Đây là mặc định cho người không rành máy tính, lớn hơn nhưng dễ dùng. Dùng thư mục publish và installer/portable ZIP; one-file chỉ thử sau khi đo startup và compatibility. Đặt PublishTrimmed=false cho WPF; không dùng NativeAOT WPF trong MVP; không dùng packer như UPX để ép size.
- Sau khi scaffold, thay `<AppProject>` bằng csproj thật. Ví dụ PowerShell:

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet publish <AppProject> -c Release -r win-x64 --self-contained false -o artifacts/publish/lite
dotnet publish <AppProject> -c Release -r win-x64 --self-contained true -o artifacts/publish/standalone
```

Native DLL/worker/assets đi kèm theo manifest, test từ folder độc lập, không từ bin/Debug. Không đưa PDB, SDK, models không dùng, fixtures, source maps, cache, logs riêng tư vào release. Giữ license notices. Nếu cần VC++ Redistributable, xác minh dependency và cách cài chính thức; không chép DLL hệ thống ngẫu nhiên.

## Installer và bảo toàn dữ liệu
- MVP phát hành portable ZIP trước; sau khi chạy clean PC thì tùy chọn installer per-user (ví dụ Inno Setup; pin và kiểm tra license), không yêu cầu admin trừ driver ngoài nếu người dùng tự chọn. Có shortcut/Uninstall chuẩn; đường dẫn cài đặt khác với dữ liệu `%LOCALAPPDATA%`.
- Startup cùng Windows: opt-in, off mặc định; có nút tắt; không cần service. Khi uninstall, dừng đúng process thuộc app, gỡ startup và shortcut; giữ user data mặc định, chỉ xóa khi xác nhận rõ. Không tự xóa driver/runtime dùng chung.
- File config lưu UTF-8, có schemaVersion, atomic write temp cùng volume + replace, backup bản trước; validate/clamp khi load, quarantine file lỗi, khôi phục backup hoặc defaults có thông báo. Migration có test; nếu file phiên bản mới hơn, không ghi đè; xuất backup trước update. Không lưu bí mật hoặc nội dung riêng tư vào log.
- Không auto-update MVP. Cập nhật thủ công: trang release HTTPS, xem changelog, tắt app, backup data, thay folder/cài bản mới, thử smoke test; rollback binary không được làm mất dữ liệu mới hơn. Phát hành SHA-256 từng file, tên version/arch, README hướng dẫn, THIRD_PARTY_NOTICES, SBOM, hướng dẫn gỡ, known issues. Hash không thay chữ ký code signing; unsigned app có thể bị SmartScreen cảnh báo. Không yêu cầu tắt bảo vệ. Cân nhắc ký số khi có ngân sách; chỉ tải từ nguồn tin cậy.

## GitHub và CI (mẫu kế hoạch, chưa tạo repo)
Repo riêng, private trong phát triển; main protected, PR check build/test, không force push. Branch milestone, tag `v0.1.0-alpha.1` sau gate; `v1.0.0-mvp` sau release gate. GitHub Actions windows runner: checkout, setup-dotnet stable đã pin, restore locked, build/test Release, publish artifact nội bộ, scan secret/dependency, tạo checksum. Artifact CI chỉ giữ ngắn hạn. Khi muốn release public cần chủ dự án duyệt; không tự public repo. Không lưu signing credential vào repo; token least privilege; action pin SHA nếu có thể.

## Checklist trước khi chia sẻ
- [ ] 100% P0 test pass; không còn lỗi nghiêm trọng; P1 chưa làm không có nút hứa hẹn.
- [ ] 2 máy thật (máy yếu và máy phổ thông) + clean Windows VM cho packaging; version, specs, test setup rõ.
- [ ] Offline test, non-admin test, install/uninstall, upgrade, config hỏng, restart, sleep/resume, permission denied; kill process thử recovery (không giả lập là đã test).
- [ ] Thử trên username/đường dẫn có dấu và khoảng trắng. Không network request nền; không upload tài liệu, hình, âm thanh.
- [ ] Tất cả budget bắt buộc đạt hoặc chỉnh scope bằng ADR được duyệt, không che bằng benchmark chọn lọc.
- [ ] Version/tag, changelog, license/assets model, hashes, hướng dẫn, known issues, ký số nếu có.
- [ ] Chủ dự án xác nhận trước khi release. Phản hồi beta: opt-in gửi báo lỗi đã ẩn thông tin, không thu telemetry mặc định.

## Bổ sung riêng dự án

- M0 pin Python, MediaPipe Tasks, OpenCV wheel compatibility, check no duplicate cv2 wheels, model download official/version+hash and redistribution license. Worker PyInstaller `--onedir` build on Windows x64, add model `.task`, collect necessary native libs/mediapipe files; smoke test from clean PC; no user installs Python. Google setup guide documents hidden-import/collect-all; start with supported recipe, trim only verified unused files. Use official model and license notice; if not redistributable, block bundle, offer explicit official download with offline fallback after initial install, owner ADR. Never silently download model when starting camera.
- WPF host starts worker by absolute app-owned path (no shell=True or arbitrary executable config), redirected stdin/stdout/stderr, process-tree ownership/job object or tested kill fallback, generation nonce and parent-death detection. Shutdown with stop timeout, force kill own worker on hang, no orphan camera. Keep worker uncompressed on disk after install; not onefile extraction every toggle.
- Lite includes worker+model (not just host); Standalone adds .NET runtime. Report host/worker/model/runtime size separately. Test clean Windows with no Python, with no webcam, permission denied, busy webcam, USB unplug, sleep/lock, user cancel mid-start, 50 toggles, hash verification. No driver, no admin, no hooks into other process.

## Release v2 — reproducible và không phụ thuộc dev tools
- M0 kiểm tra baseline publish và pin SDK; lệnh publish dùng đúng project + RID restore (tạo lockfile với win-x64, restore --locked-mode theo RID nếu cần); không quảng cáo command đã chạy khi chưa tạo source. M5 package từ clean checkout, ZIP Lite và Standalone có cùng P0. Cấu hình `PublishTrimmed=false`, no NativeAOT WPF; không ép onefile. Tính runtime tải bổ sung/driver riêng và total install size; gói không chứa toolchain. 
- Antigravity chuẩn bị release mặc định; Codex/Claude Code review độc lập và có thể nhận fix hoặc task release riêng khi owner giao. Owner approve; review đúng integrated commit, `docs/11_QUALITY_GATES.md`, `planning/ACCEPTANCE_CHECKLIST.md`. Hướng dẫn sử dụng/khôi phục lỗi/known limits phải nằm trong release; rollback backup schema, không xóa dữ liệu user. Changelog v2 chỉ nói blueprint, chưa có app.
