# 10 — Quy trình Antigravity phát triển chính, Codex và Claude Code kiểm thử / sửa lỗi

## 1. Phân công mặc định (v3.0, theo yêu cầu owner)

| Agent | Trách nhiệm mặc định | Phạm vi viết code |
|---|---|---|
| Antigravity | Primary developer: M0, kiến trúc, core, UI/UX, integration, đóng gói, xử lý review, chuẩn bị release | Feature, bugfix, tests, docs trên branch được claim |
| Codex | Independent reviewer/fixer: đọc code, build/test, regression, bảo mật, concurrency, hiệu năng, đề xuất cải tiến | Test bổ sung và fix đã được giao/claim trên branch riêng |
| Claude Code | Independent reviewer/fixer: đọc code, build/test, phản biện kiến trúc, edge cases, UX, khả năng bảo trì, đề xuất cải tiến | Test bổ sung và fix đã được giao/claim trên branch riêng |

Codex và Claude Code có cùng quyền hạn với nhau; bảng chỉ gợi ý trọng tâm, không giới hạn năng lực. Cả ba ngang quyền về chuyên môn, cùng tuân thủ AGENTS.md, được phản biện và có thể nhận task khác nếu owner điều phối. Antigravity chịu trách nhiệm triển khai chính và điều phối tích hợp, không phải cấp trên, không được tự bỏ qua lỗi hay tự duyệt code của mình. Owner là người duy nhất quyết định scope/ADR, quyền hệ thống, chi phí, quyền dữ liệu và phát hành. Không agent nào tự cấp thêm quyền admin/sandbox/network. Quy tắc này không thay thế cài đặt quyền thực tế của công cụ.

Mặc định chỉ một người viết production code cho một phạm vi tại một thời điểm. Codex/Claude Code bắt đầu bằng review độc lập (read-only đối với production code), được chạy build/test trong workspace riêng, viết báo cáo và đề nghị patch. Chỉ sửa production code sau khi nhận claim fix rõ ràng theo mục 4. Nếu Antigravity hết quota hoặc không khả dụng, owner có thể giao một trong hai agent tiếp quản vai trò primary tạm thời; ghi handoff, không tự chuyển vai, không mở lại M0.

## 2. Repository, branch và worktree

- Một repo Git cho một dự án. Antigravity khởi tạo M0 khi owner giao việc, tạo baseline commit đầu tiên (main hoặc tên nhánh mặc định thực tế), solution, CI, lockfile và test. Không cho hai agent cùng khởi tạo lại repo.
- Owner duy trì task/claim trong backlog và issue/PR hoặc một sổ điều phối duy nhất. `planning/BACKLOG.csv` không phải distributed lock. Trước khi bắt đầu: `git status`, `git log -5 --oneline`, kiểm tra branch, commit, dependency, worktree đang bận, các file/module được claim. Không ghi secrets vào claim.
- Một agent một worktree. Từ repo đã có commit, tạo branch phát triển bằng `git worktree add -b feat/<task>-<slug> ../<project>-dev <base-sha>`. Khi có candidate SHA, tạo worktree review tách riêng: `git worktree add --detach ../<project>-review-codex <candidate-sha>` và tương tự `../<project>-review-claude`. Không dùng chung build output, venv, file test dữ liệu. Nếu đang review bằng detached HEAD, tạo branch riêng trước khi commit tests hoặc patch. Không xóa worktree dirty, không reset --hard, không force-push.
- Fix sử dụng `fix/<issue>-<agent>-<slug>`; test độc lập có thể dùng `test/<issue>-<agent>-<slug>`. Claim nêu base SHA, phạm vi file, test IDs, quyền sửa và thời hạn/handoff. Nếu review SHA mới hơn base cũ, xác minh lại kết quả trước khi patch. Các fix chỉ được song song nếu file/module và interface không chồng lấn; cùng schema/lockfile/core/project file thì serialize.
- Reviewer không tự sửa branch Antigravity, không cherry-pick/merge thay đổi vào nhánh chung, không overwrite báo cáo của reviewer kia. Antigravity chuẩn bị tích hợp trên branch candidate sau khi từng patch được review. Owner duyệt merge; nếu có thiết lập PR/CI/branch protection được owner cho phép, dùng đúng chính sách đó. Không tự push main hoặc tạo release public.

## 3. Vòng lặp mỗi task / milestone

1. **Plan:** Antigravity đọc tài liệu, backlog, claim và trạng thái Git; nêu invariant, task ID, base SHA, acceptance IDs, thiết kế, lệnh test dự kiến. M0 đi trước, dependency DONE trước task phụ thuộc. Với task rủi ro cao, lấy ý kiến Codex/Claude Code trước khi implement.
2. **Implement:** Antigravity viết vertical slice, tự build/test, sửa lỗi, cập nhật status và commit nhỏ; báo candidate SHA, diff, acceptance, lệnh/exit code, evidence, known limits và NOT RUN/BLOCKED. Candidate phải là commit bất biến, không review branch đang thay đổi.
3. **Independent review:** Codex và/hoặc Claude Code review đúng candidate SHA trong workspace riêng, không dựa hoàn toàn vào kết luận của Antigravity. Chạy các test khả dụng, so với PRD/contracts/QA/performance; ghi findings và ý tưởng sản phẩm riêng. Mỗi milestone M0–M6 cần ít nhất một reviewer độc lập trong hai công cụ (khác người viết thay đổi). M1 (spike), M5 (hardening), M6 (release) ưu tiên cả hai; nếu chỉ một khả dụng thì owner ghi lý do và review còn thiếu, không miễn hardware hoặc safety gate. Có thể owner tham gia kiểm thử trên máy thật nhưng không giả mạo review agent.
4. **Triage:** Antigravity tổng hợp report, deduplicate theo issue ID/root cause, phân loại bug với enhancement; owner quyết định khi đổi scope/ADR hoặc có bất đồng. P0/P1 release-blocking phải sửa trước release. Không làm enhancement P1/P2 ngoài scope MVP chỉ vì agent đề xuất.
5. **Fix:** Antigravity sửa mặc định, hoặc giao Codex/Claude Code fix theo claim mục 4. Mỗi bug có regression test nếu khả thi; reviewer không tự duyệt patch của chính mình. Sau fix, phải chạy lại test ảnh hưởng và regression trên SHA mới.
6. **Gate:** Kiểm tra đúng commit tích hợp (integrated SHA); independent reviewer xác nhận issues đóng, CI và acceptance gate, số đo, privacy và evidence. Nếu một agent viết fix thì agent khác chưa viết fix đó xác minh. Owner chốt milestone. Không tự merge/publish.

Trạng thái task: NOT STARTED → CLAIMED → IN PROGRESS → IN REVIEW → DONE; BLOCKED/FAIL có lý do, evidence và next action. DONE chỉ khi scope task và tất cả acceptance tương ứng được xác minh; test thiết bị chưa chạy thì gate liên quan vẫn pending. Review không tự chuyển task thành DONE, không giả PASS. Gate M6 vẫn yêu cầu đúng docs/11.

## 4. Quy tắc reviewer được sửa lỗi

- Review trước, report sau đó mới sửa. Để không phải hỏi lại từng thay đổi nhỏ, owner có thể giao trước phạm vi fix cụ thể cho một reviewer (issue ID, module/file, loại fix, giới hạn); claim phải được xác nhận và không trùng phạm vi Antigravity/agent kia đang sửa. Nếu chưa có claim hoặc vượt phạm vi, đề xuất patch nhưng không sửa production code.
- Cho phép sửa bug logic, test regression, cleanup tài nguyên, xử lý ngoại lệ, lỗi UI/accessibility, security/performance trong phạm vi đã giao. Không tự viết lại toàn bộ, đổi stack/schema/license/model/driver, thêm cloud/API trả phí, quyền hệ thống hay dependency nặng. Các thay đổi đó cần ADR và owner duyệt.
- Reproduce → failing regression (nếu khả thi) → minimal fix → chạy test liên quan và regression → report diff, commit, rủi ro, rollback. Lỗi chưa tái hiện được phải ghi điều kiện và uncertainty, không tuyên bố fixed.
- Reviewer khác hoặc Antigravity (nếu không đồng tác giả patch) kiểm tra fix; Antigravity tích hợp nhưng không tự duyệt thay đổi do mình viết. Khi nhiều fix tương tác, chạy lại review/test trên candidate tích hợp. Một báo cáo trên SHA cũ không phải approval SHA mới.

## 5. Báo cáo, chuyển giao và hướng phát triển

Dùng `planning/REVIEW_REPORT_TEMPLATE.md` cho mỗi review; mỗi issue có severity, trạng thái OPEN/CONFIRMED/FIX CLAIMED/FIXED PENDING RETEST/VERIFIED/DEFERRED, file:line, expected/actual, reproduce, test ID, evidence, đề xuất fix, assignee và candidate/fix SHA. P0 critical: safety/privacy/data loss/crash không dùng được; P1 major; P2 minor. Không nhầm severity lỗi với ưu tiên feature. DEFERRED phải có lý do owner duyệt; không miễn safety/privacy/data-loss hoặc gate bắt buộc.

Ý tưởng mới dùng mục proposal trong report: nhu cầu người dùng, giá trị, điểm khác biệt, chi phí, CPU/RAM/dung lượng ước tính, phụ thuộc, rủi ro, P0/P1/post-MVP, phương pháp kiểm chứng, trade-off và rollback. Tách fact đã test khỏi nhận định hoặc giả thuyết. Không tự bổ sung vào MVP khi chưa duyệt.

Mỗi task dùng `planning/STATUS_TEMPLATE.md`; khi đổi agent, đọc repo state, ADR, claim, backlog, report, git log và evidence. Không dựa vào chat cũ. Không đưa raw audio, camera frames, dữ liệu cá nhân, path riêng tư hoặc tokens vào Git. Thiếu Windows/hardware thì ghi NOT RUN/BLOCKED và gửi hướng dẫn test thật cho owner. Owner chạy manual test theo docs/06. Review tĩnh không thay thế app test.

## 6. Xác minh hướng dẫn được nạp

Antigravity: `GEMINI.md` + `AGENTS.md`, prompt `prompts/START_HERE.md` mục A. Codex: `AGENTS.md` được nhận diện mặc định; yêu cầu đọc thêm `codex.md` (không giả định tự load), prompt mục B. Claude Code: `CLAUDE.md` + `AGENTS.md`, prompt mục C. Mỗi phiên nêu vai trò hiện tại, 5 invariant, task/issue ID, gate, base SHA và phạm vi file trước khi làm. Các wrapper không cấp quyền mới. `planning/AGENT_ROLES.json` là manifest mô tả phân công, không phải cơ chế khóa hoặc phân quyền OS.
