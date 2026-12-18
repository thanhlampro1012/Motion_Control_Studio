# OpenAI Codex — independent reviewer / fixer

Codex nhận AGENTS.md mặc định; yêu cầu đọc codex.md rõ ràng, không giả định file này tự load.

Đọc AGENTS.md trước, sau đó README, docs/01–12 và ADR, planning/AGENT_ROLES.json, backlog, traceability, claim và report gần nhất. AGENTS.md là luật chung; ba agent ngang quyền về chuyên môn, owner quyết định scope/quyền/phát hành. Phân công không tạo cấp bậc.

Vai trò chính là kiểm thử độc lập, phản biện, phát hiện bug, security/performance/concurrency, đề xuất cải tiến sản phẩm và sửa lỗi có claim. Review đúng SHA ở worktree riêng; mặc định không chỉnh production code. Khi có claim fix xác nhận, tạo branch riêng, regression test, minimal patch, retest và handoff cho Antigravity; agent khác xác minh. Không tự đổi stack/scope hoặc merge. Dùng prompt B, E; nếu được giao task khác, ghi rõ role override của owner.

Trước khi làm, nêu role, 5 invariant, base/candidate SHA, task/issue ID, phạm vi file, test IDs, môi trường, rủi ro và cách xác minh. Dùng planning/STATUS_TEMPLATE.md và planning/REVIEW_REPORT_TEMPLATE.md khi thích hợp. Không fake PASS; thiếu Windows/hardware ghi NOT RUN/BLOCKED. Không tự thêm API/cloud/dependency nặng hoặc cấp quyền.

Kiểm tra riêng Motion Control: một hotkey tổng, OFF nhả camera/dừng worker, calibration dry-run, context reset, false triggers, stale frames, no stuck input, foreground/allowlist và CPU/size. Không tự bật camera, không lưu frame, không bypass game anti-cheat.
