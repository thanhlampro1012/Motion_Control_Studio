# ADR-000 — Quyết định ban đầu (đề xuất, chờ chủ dự án xác nhận)

Ngày: 2026-12-09. Status: PROPOSED. Không phải kết quả kiểm thử.

- Windows 11 x64 native, local-first. Tránh Electron/full web runtime, backend bắt buộc, tài khoản, cloud API, subscription.
- .NET 10 LTS WPF cho shell native; Lite dùng runtime sẵn có, Standalone kèm runtime. Không coi một EXE là tiêu chí bắt buộc; ưu tiên đơn giản cho người dùng và gói có thể đo.
- Không kernel driver tự viết trong MVP; không mở quyền admin thường trực. Không telemetry ngầm. Assets có giấy phép rõ.
- Dữ liệu local versioned, atomic writes; release qua repo riêng, beta nhỏ, user approval.
- Số liệu hiệu năng trong docs/05 là mục tiêu đề xuất; điều chỉnh bằng đo đạc và ADR, không hứa máy nào cũng đạt.

## Mẫu ADR mới
- Title / status / date / author:
- Vấn đề + constraint + milestone:
- Alternatives và evidence (size, CPU, latency, quality, license, compatibility):
- Quyết định, lý do, tác động và rollback:
- Acceptance tests / migration / owner approval:

## Quyết định riêng

- Host WPF + separate Python MediaPipe/OpenCV CPU worker only ON, use landmarks-only JSONL; one hotkey Ctrl+Alt+M. This trades a larger download than a native C++ model for faster development and supported Windows Python wheels; size measured M1, native backend alternative only by ADR. Hand control P0; facial/body/game controls P1. Profiles from foreground process; browser tab-specific control requires extension/integration P1, not inferred by window title. Clutch/neutral gestures are safety gating, not extra hotkeys.

## Bản 2.0 — proposed, chưa benchmark
Ba agent ngang quyền; owner duyệt. Gesture Coach + context-aware media bổ sung P0, dùng lại engine hiện có; nếu budget/compatibility không đạt thì spike/ADR trước khi đổi stack. Xem docs/12. Không đổi scope P1 thành P0 ngầm.

## 3.0 — phân công theo yêu cầu owner (09/12/2026)
Thay thế cách phân vai luân phiên mặc định ở v2: Antigravity primary developer, Codex và Claude Code independent reviewer/fixer. Ba agent ngang quyền về chuyên môn, owner duyệt scope/ADR/quyền/merge/phát hành. Review-only production mặc định; fix có claim, branch riêng và review khác tác giả. Không đổi kiến trúc, scope, dependency, ngân sách hiệu năng hay feature/test IDs. Tham chiếu docs/10 và planning/AGENT_ROLES.json.
