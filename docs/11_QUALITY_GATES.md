# 11 — Quality gates thực thi, từ spike đến MVP

Đây là kế hoạch kiểm thử, không phải kết quả. Không app hay Windows hardware được chạy khi viết blueprint. Phải kiểm tra cả functional, usability, performance và release trên đúng bản build.

## Gate A — M0 reproducible
- Chạy kiểm tra blueprint `python tools/validate_blueprint.py` (Python 3.10+ cho developer, không phải dependency sản phẩm). Tạo CI Windows và test fixture; pin SDK/toolchain/dependencies, lockfile, license inventory; package từ clean checkout. Tạo `scripts/build.ps1`, `scripts/test.ps1`, `scripts/package.ps1` trong M0/M5 với exit code khác 0 khi fail, không để command placeholder trong release README. Kiểm tra solution Release, không tự mở hardware, UI shell có đường thoát.
- M0 cũng có smoke test publish framework-dependent/self-contained, đo overhead cơ bản để phát hiện sớm size floor. Test tài nguyên thực nằm ở M1/M5. Kiểm tra CPU architecture, Windows servicing baseline; Win10/ARM chưa nằm trong claim.
- Repo CI chỉ chạy deterministic unit/contract tests + build + scan package; kiểm thử hardware/UI input thật trên Windows do owner/agent có quyền thực hiện với thiết bị, không chạy thao tác OS thật trên CI chung. Không dùng test fixture ghi âm/hình ảnh thật thiếu consent.

## Gate B — M1 feasibility trước khi làm UI
Chạy spike quan trọng nhất của dự án trên máy baseline 8 GB. Ghi command, exact versions, device, số đo. Nếu feature cốt lõi không hoạt động hoặc không đủ license, không vội thêm UI/asset. So sánh phương án nhẹ hơn có số đo và ADR; giữ P0 behavior. Nếu không có phần cứng, chỉ kết luận phần portable; gate BLOCKED tới khi đo.

## Gate C — M2–M4 vertical slice
Các module đều có deterministic tests (normal/boundary/error). Core logic chạy không WPF/device; lifecycle có fake clock/adapters; fake data chỉ trong test hoặc demo nhãn rõ. Test mức task không thay full E2E. Mỗi tính năng có đường vào/thoát, empty/loading/error và recovery; không cần internet hoặc đăng nhập để dùng. Review độc lập commit; chạy regression trước merge. Không để một agent thiết kế rồi tự claim mọi thứ đã đạt.

## Gate D — M5 Windows validation và package
- Chạy tất cả test ID P0 của docs/06, cả test bổ sung v2, và performance matrix docs/05; xác minh traceability. Tách automation/manual, không tính NOT RUN thành PASS. Dùng release candidate không debug, hai cấu hình máy; thử môi trường 4 GB nếu có nhưng chỉ ghi best-effort, không claim hỗ trợ khi chưa đo. Ghi Windows build, CPU, RAM, GPU, driver class, power mode, resolution/DPI, workload nền; thống nhất đơn vị MiB, CPU% tổng hệ thống.
- Đo mỗi mode ít nhất 3 lần (idle 60s, active 5 phút, soak 60 phút). Lấy mẫu tài nguyên 1 Hz, summary p50/p95/peak; p95 latency tính từ từng sample hợp lệ, không lấy p95 của 3 giá trị trung bình. Cold launch 10 lần, ghi p95 nearest-rank và điều kiện cold process/cache. Đo baseline app không chạy và concurrent usage với browser/Office. Kiểm tra low power giữ tất cả feature P0 với chất lượng phù hợp, không tắt ngầm. Report build size, runtime tải riêng, assets/model/driver, installed size và RAM theo tất cả process.
- Nếu vượt budget: profile hotspot, thử fallback, benchmark lại, công bố tradeoff. Budget là target đề xuất, thay bằng ADR owner-approved và đo lại, không che fail. Safety/privacy/data integrity không được waiver.
- Clean Windows non-admin: giải nén đường dẫn có dấu/khoảng trắng, offline, no SDK, no Python/Node dev env, verify hash, start/exit, update từ alpha, rollback backup, uninstall. Lite thiếu runtime phải có hướng dẫn chính xác; Standalone đầy đủ runtime phù hợp, không hidden downloads. Nếu gói unsigned, giải thích SmartScreen trung thực, không bảo user tắt bảo mật. ZIP và hash không thay code signing. Tạo inventory third-party licenses/SBOM nếu tooling hỗ trợ; quét dependency/secrets; không giả định license model/driver từ code license.

## Gate E — M6 thuyết phục người dùng thật
5–10 beta users có consent, test task lần đầu không người hướng dẫn, tiếp tục 7 ngày nếu họ muốn. Dùng `planning/BETA_TEMPLATE.csv` ghi mã tester ngẫu nhiên, loại máy, completion, time, issue, lý do quay lại (tự báo cáo); không email hoặc raw personal data. Ghi tỷ lệ completion thật và số người trả lời (không tự suy diễn retention). Ưu tiên fix top friction, P0/P1 defects, retest sau patch. Release public chỉ sau full gates, changelog/known limits, hashes và owner sign-off. Nếu còn hardware/beta NOT RUN, chỉ internal/alpha, không gọi full MVP.

## Definition of done và maintainability
- Tính năng P0 có implementation thật, test procedure và evidence; tất cả lỗi release-blocking đóng. `planning/TRACEABILITY.csv` nối feature→task→test; `planning/ACCEPTANCE_CHECKLIST.md` là trạng thái test. Test IDs cũ giữ nguyên khi thêm ID; mỗi thay đổi sửa PRD/backlog/QA/traceability đồng bộ.
- Mỗi release có privacy notice, quickstart 1 trang, troubleshooting, version, package hash, known limitations, backup/rollback. Không phải build một file EXE duy nhất nếu điều đó tăng tải hoặc gây lỗi. Không có dữ liệu/asset demo giả thành tính năng thật.
- Mọi agent ngang quyền chuyên môn; Antigravity triển khai chính, Codex/Claude Code review độc lập hoặc fix có claim. Mỗi milestone cần review khác tác giả; ưu tiên cả hai ở M1/M5/M6. Kiểm tra patch trên đúng integrated SHA, không tự approve; owner chốt gate/merge. Nếu thiếu môi trường, ghi NOT RUN/BLOCKED, không miễn gate. Owner có thể điều chỉnh thiết kế sau khi test thực tế; không phải làm lại toàn bộ vì một lỗi nhỏ.
