# AGENTS.md — Quy tắc bất biến cho mọi coding agent

Đọc README.md, `docs/01_PRODUCT.md`, `docs/03_ARCHITECTURE.md`, `docs/04_ROADMAP.md`, `docs/05_PERFORMANCE.md`, `docs/06_QA.md` và `docs/08_CONTRACTS.md` trước khi viết code. Tiếng Việt cho giao diện mặc định/tài liệu người dùng, tên biến và API tiếng Anh. Đây là bộ đặc tả, chưa phải codebase đã chạy. Tài liệu và các ID yêu cầu là hợp đồng; nếu mâu thuẫn, dừng thay đổi đó, ghi ADR và báo chủ dự án.

## Nguyên tắc
- Một task, một branch, một phạm vi nhỏ trong milestone hiện tại. Không để hai agent cùng sửa một file; dùng worktree/branch riêng. Không reset --hard, force-push, xóa dữ liệu hoặc commit secrets. Không push main hoặc tạo release public khi chưa được chủ dự án duyệt.
- Kiến trúc mặc định: Windows x64, local-first, non-admin, không đăng nhập, không server, không phí API, không Electron. Không tự thêm cloud, analytics, updater tự động, AI LLM, quyền truy cập hoặc dependency lớn. Mọi ngoại lệ cần ADR, số đo và quyết định của chủ dự án.
- Xây vertical slice chạy thật trước UI đẹp. Không nút giả, không dữ liệu demo giả làm dữ liệu thật, không thông báo thành công khi chưa thực hiện, không che lỗi bằng catch rỗng. Mock chỉ dùng trong tests hoặc chế độ demo có nhãn rõ.
- Kiểm tra stable release, compatibility, license (cả transitive dependency, assets, model weights), pin phiên bản và tạo lockfile. Không lấy code/model vô danh, không nhúng API key, không gửi dữ liệu cá nhân ra ngoài.
- Tách Domain/Core khỏi UI và OS adapters; đưa clock/filesystem/device/input vào interface để test. Sử dụng cancellation, timeout, queue hữu hạn, thread ownership rõ. Tất cả I/O/thiết bị có nhánh lỗi, cleanup idempotent, không busy-loop. Tránh premature abstraction.
- Không chạy admin thường trực, không vô hiệu hóa Windows Defender/SmartScreen/UAC, không test-sign driver trên máy người dùng, không bypass game anti-cheat. Chỉ báo quyền riêng tư luôn đúng thực tế. App tắt phải thực sự dừng phần cứng nếu đang sở hữu.
- Thiết kế UI theo docs/02: font hệ thống, nhất quán, keyboard/focus, text scale, giảm motion. Không lạm dụng gradient/card, không pseudo dashboard. Không tính năng thiếu hậu quả: disable và giải thích hoặc không hiện.
- Không công bố số hiệu năng từ máy ảo/coding agent thành số đo máy thật. Tất cả budget trong docs/05 là mục tiêu chưa đo; lưu evidence vào `artifacts/qa/` (không commit dữ liệu riêng tư). Không sửa tiêu chí để làm test pass. Không tuyên bố đã chạy hardware test khi chưa có.

## Quy trình bắt buộc mỗi task
1. Đọc task ID trong `planning/BACKLOG.csv`, ghi các acceptance ID, phạm vi file, nguy cơ, test dự kiến và trạng thái hiện tại. Nếu chưa có repo, Antigravity khởi tạo M0 khi owner giao; reviewer không tự khởi tạo.
2. Tạo branch `feat/<id>-<slug>` hoặc `fix/<id>-<slug>`; ghi ADR nếu thay đổi stack, phạm vi, quyền hoặc format dữ liệu. Chạy baseline build/test.
3. Implement tối thiểu đủ acceptance; thêm unit test/contract test và error path; kiểm tra memory, disposal, dữ liệu/migration theo yêu cầu.
4. Chạy format/lint/build/test; review diff, kiểm tra dependency + license; thực hiện hardware/manual test nếu có Windows thật. Lưu command, kết quả thật và môi trường. Ghi rõ NOT RUN nếu không đủ điều kiện.
5. Báo cáo theo mẫu `planning/STATUS_TEMPLATE.md`, cập nhật checklist ID, docs, changelog; tạo commit nhỏ và candidate SHA. Codex hoặc Claude Code review độc lập trước merge; patch do reviewer viết phải được agent khác xác minh. Ghi NOT RUN nếu chưa đủ evidence. Owner chốt gate; chỉ chuyển milestone khi các gate bắt buộc PASS hoặc thay đổi phạm vi hợp lệ được duyệt bằng ADR (không miễn safety/privacy/data-loss).

## Ba agent ngang quyền (bắt buộc)
- **Antigravity là primary developer mặc định**: khởi tạo M0, viết code chính (core/UI/OS adapters), tự test, chuẩn bị candidate commit và điều phối tích hợp review/fix. Không phải cấp trên, không tự duyệt code mình viết, không tự miễn gate.
- **Codex và Claude Code là independent reviewer/fixer mặc định**: build/test độc lập trên candidate SHA, tìm lỗi, phản biện kỹ thuật/UI/UX/hiệu năng và đề xuất phát triển. Bắt đầu review-only đối với production code; được sửa lỗi, thêm regression trên branch riêng khi claim fix được xác nhận, không sửa file agent khác đang claim. Không tự duyệt patch của mình. Cả hai có quyền và trách nhiệm tương đương, không chia cấp bậc.
- Owner quyết định scope/ADR/quyền hệ thống/phát hành và xác nhận claim hoặc phân công trước phạm vi fix; có thể giao tạm vai primary cho agent khác khi cần. Không agent nào tự cấp quyền. Antigravity điều phối tích hợp, owner duyệt merge. Tất cả cùng tuân thủ `docs/10_AGENT_COLLABORATION.md`, `docs/11_QUALITY_GATES.md`, `planning/AGENT_ROLES.json`, `planning/TRACEABILITY.csv`, `planning/TASK_CLAIM_TEMPLATE.md`, `planning/REVIEW_REPORT_TEMPLATE.md` và `docs/12_MVP_REFINEMENT.md`. Mỗi milestone có ít nhất một review độc lập; ưu tiên cả hai ở M1/M5/M6. Không tự push main hoặc public release.
- Đọc file tương ứng: Antigravity `GEMINI.md`, Codex `codex.md`, Claude Code `CLAUDE.md`. Dùng đúng prompt A/B/C/D/E trong `prompts/START_HERE.md`. Báo role, base SHA, issue/task ID, file scope và test IDs trước khi chỉnh sửa. Bất đồng dựa evidence/ADR; owner quyết định.

Nguồn sự thật: `docs/01_PRODUCT.md` (scope), `docs/08_CONTRACTS.md` (behavior), `planning/BACKLOG.csv` (thứ tự), `docs/06_QA.md` (test procedure). Không đánh dấu PASS chỉ vì build thành công.

## Quy tắc riêng dự án

- One global toggle duy nhất, mặc định Ctrl+Alt+M; không thêm hotkey riêng cho hand, mouse, presentation, game. Mỗi lần ON tất cả cử chỉ P0 đã bật theo profile đều ready, không cần đổi mode thủ công; app profile tự chọn. Master OFF always wins; startup/resume mặc định OFF.
- Camera ON chỉ sau user toggle hoặc explicit calibration (có chỉ báo và nút Stop; calibration không gửi OS input); stop worker + release camera, reset queues/latches/keys, no late events. Không lưu frame/raw landmarks ngoài RAM, không webcam preview mặc định, không face ID, không network.
- Recognition ≠ action. Worker chỉ phát landmarks/time/confidence; host validate freshness/generation, smoothing, activation clutch/neutral rearm, arbitration, context, allowlist and rate limits trước action. Không inject vào privileged/secure desktop, blocked apps/games; không bypass anti-cheat, không shell/script arbitrary, không auto-run commands, không click destructive actions tùy ý.
- Nếu worker crash/hang, lost hand, focus change, lock/sleep, stop -> release only injected keys/buttons, reject stale results. Không claim universal compatibility; keyboard/physical mouse vẫn dùng được.
