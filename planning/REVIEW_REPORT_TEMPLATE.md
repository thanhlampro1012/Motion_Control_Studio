# Mẫu báo cáo review độc lập (copy cho mỗi candidate)

- Project / milestone / task IDs:
- Reviewer (Codex / Claude Code; ghi nếu được owner giao vai trò khác):
- Implementer / patch author(s):
- Candidate SHA / base SHA / worktree / branch / ngày:
- Scope review / requirements / test IDs / tài liệu đã đọc:
- Môi trường: Windows version, CPU/RAM/device class, SDK; không ghi dữ liệu cá nhân:
- Lệnh đã chạy, exit code, số test, evidence (đường dẫn đã lọc):
- Static findings khác runtime findings; PASS / FAIL / NOT RUN / BLOCKED:

## Findings (một dòng / issue; bổ sung chi tiết bên dưới)

| Issue ID | Severity P0/P1/P2 | File:line | Expected / actual, reproduce | Evidence / test ID | Đề xuất / assignee | Trạng thái / SHA |
|---|---|---|---|---|---|---|
| ___ | ___ | ___ | ___ | ___ | ___ | OPEN / ___ |

Với mỗi issue: root cause hoặc giả thuyết, tác động đến user, risk, phạm vi fix, regression dự kiến, rollback. Trạng thái OPEN, CONFIRMED, FIX CLAIMED, FIXED PENDING RETEST, VERIFIED, DEFERRED. Nếu chưa tái hiện, ghi rõ. Không đánh dấu VERIFIED khi mới đọc code hoặc trên commit cũ.

## Đề xuất phát triển (tách khỏi lỗi)

| Proposal ID | Nhu cầu / giá trị | Giải pháp và phương án khác | P0 / P1 / post-MVP | CPU/RAM/size/chi phí dự kiến | Rủi ro & cách kiểm chứng | Owner decision |
|---|---|---|---|---|---|---|
| ___ | ___ | ___ | ___ | ___ | ___ | PENDING |

Không tự đưa proposal vào MVP. Nếu cần đổi scope/contract/stack/permission/license/chi phí, ghi ADR và xin owner duyệt.

## Fix được giao (nếu có)
- Claim ID và người xác nhận / phạm vi file / dependency:
- Reproduction hoặc failing regression / minimal diff / fix SHA:
- Test sau fix / kết quả thật / rollback:
- Reviewer khác xác minh (không tự review patch) / integrated SHA:

## Verdict
- READY FOR OWNER / CHANGES REQUIRED / BLOCKED:
- Release blockers, tests NOT RUN, hạn chế:
- Next action / người nhận / review lại SHA:
- Owner decision (chưa duyệt):
