# Báo cáo rà soát Blueprint v2 — 09/12/2026

## Kết luận
Thiết kế đủ chi tiết để bắt đầu M0, chưa thể kết luận app chạy ổn định hoặc MVP đạt. Đã đọc bộ PRD, UX, architecture, roadmap, performance, QA, release, contracts, backlog và quy tắc agent cũ, rà soát quan hệ giữa chúng và cập nhật đồng bộ. Chọn Windows x64 native/WPF local-first, giữ Lite/Standalone feature parity, không bắt API trả phí hoặc server. Quyết định v2 là đề xuất thiết kế theo yêu cầu bổ sung; owner có thể điều chỉnh qua ADR.

## Các điểm sửa riêng dự án
Earlier confidence field ambiguous; now separate handedness score from detection/tracking threshold and host geometric gate. Added bounded monotonic IPC freshness, target-under-cursor check, gesture disambiguation, opt-in browser global media and Gesture Coach. One master hotkey remains invariant; added M-17/M-18.

## Đã kiểm tra thực tế
Chạy `python tools/validate_blueprint.py` trên bộ tài liệu v2 bằng Python stdlib. Kết quả:

```text
PASS static blueprint checks: 11 feature IDs, 16 ordered tasks, 28 QA IDs, 11 trace rows, 2 JSON examples; dependency order, checklist, coverage and defaults verified.
NOT RUN: Windows app build, hardware, runtime, performance, beta. This script is not an app test.
```

Script kiểm tra file bắt buộc, shared rule wrapper, ID duy nhất, thứ tự phụ thuộc (dependency xuất hiện trước task nên không có cycle trong bảng), milestone M0–M6, QA/checklist và coverage, PRD/traceability, JSON parse, mặc định startup/privacy. Đây không phải schema validator hoàn chỉnh hay chứng minh semantic correctness. Không có app/source build, không có hardware benchmark. Tất cả task NOT STARTED, test NOT RUN. ZIP sẽ được kiểm tra CRC sau đóng gói.

## Còn phải xác minh ở M0/M1/M5
MediaPipe wheel/model redistribution, worker size, CPU/latency and false triggers depend on actual camera/laptop. Browser media keys are global session, not per-tab; face/body/game are P1; OS race cannot be entirely eliminated.
M0 pin version thật, license, SDK, lockfile và Windows build; M1 spike máy thật; M5 package/QA/benchmark; M6 beta. Không cam kết không lỗi. Nếu phát hiện vấn đề, tạo fix task, regression, ADR nếu thay đổi contract; ba agent ngang quyền, không ai tự miễn gate.

## Rà soát v3.0 — 09/12/2026

Yêu cầu owner: Antigravity phát triển chính; Codex/Claude Code review, đề xuất cải tiến và sửa lỗi có claim, ngang quyền chuyên môn. Quy trình v3 thay thế phân công mặc định luân phiên ở v2. Giữ nguyên MVP, backlog, feature/test IDs, kiến trúc, contract và ngân sách hiệu năng.

Kiểm tra trực tiếp từ ZIP v2, cập nhật hướng dẫn role, roadmap, gate, release, ADR, checklist, prompt, handoff, report và validator. So sánh byte-for-byte PRD, UX, architecture, performance, QA, contracts, references, refinement, backlog và traceability với ZIP gốc; tất cả giữ nguyên. Không xóa tệp gốc.

Kết quả validator v3:

```text
PASS static blueprint checks: 11 feature IDs, 16 ordered tasks, 28 QA IDs, 11 trace rows, 2 JSON examples; dependency order, checklist, coverage and defaults verified.
PASS static v3 role manifest and instruction markers; not a test of agent behavior.
NOT RUN: Windows app build, hardware, runtime, performance, beta. This script is not an app test.
```

Negative tests trên bản sao tạm: đổi primary sang Codex, bật self-approval, tắt yêu cầu claim fix. Cả ba đều bị validator từ chối (exit code != 0, đúng thông báo lỗi). Đây chỉ là kiểm tra tĩnh manifest và nội dung, không thực thi quyền hay điều phối agent. Chưa có app source, EXE, Windows/hardware test hay beta.
