import { currentProject, currentWorkspace, esc, isPmOrAbove, roleLabels, state } from "../core/state.js";
import { pageHeading, renderBurndownSvg, renderEmptyProjectPrompt, renderMlRiskPanel } from "./overview.js";

export function renderReports() {
  const prj = currentProject();
  if (!prj) return renderEmptyProjectPrompt();
  const ov = state.overviewData;
  const bd = state.burndownData;
  const vel = state.velocityData;
  const wl = state.workloadData;
  const ts = state.timesheetData;
  const pct = ov?.totalTasks ? Math.round((ov.doneTasks / ov.totalTasks) * 100) : 0;

  const velSprints = vel?.sprints || [];
  const maxPts = Math.max(1, ...velSprints.map(s => Math.max(s.committedPoints || 0, s.completedPoints || 0)));
  const hasSprintReports = !!(bd || velSprints.length);

  return `${pageHeading(
    esc(prj.name.toUpperCase()),
    "Báo cáo dự án",
    "Tổng hợp tiến độ hoàn thành, phân bổ công việc theo thành viên và chất lượng kiểm duyệt.",
    isPmOrAbove()
      ? `<button class="btn btn-light" data-export-report="csv"><i class="bi bi-filetype-csv me-1"></i>Xuất CSV</button><button class="btn btn-primary" data-export-report="xlsx"><i class="bi bi-file-earmark-excel me-1"></i>Xuất Excel (.xlsx)</button>`
      : ""
  )}
  <div class="stats-grid">
    <article class="stat-card"><div class="stat-top"><span>Tỷ lệ hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${pct}%</div><div class="stat-foot">${ov?.doneTasks || 0}/${ov?.totalTasks || 0} công việc Done</div></article>
    <article class="stat-card"><div class="stat-top"><span>Đang chờ PM duyệt</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">${ov?.inReviewTasks || 0}</div><div class="stat-foot">Trên cột Chờ duyệt</div></article>
    <article class="stat-card"><div class="stat-top"><span>Công việc quá hạn</span><span class="stat-icon violet"><i class="bi bi-alarm"></i></span></div><div class="stat-value">${ov?.overdueTasks || 0}</div><div class="stat-foot">Cần ưu tiên xử lý</div></article>
    <article class="stat-card"><div class="stat-top"><span>Tỷ lệ từ chối duyệt</span><span class="stat-icon blue"><i class="bi bi-arrow-counterclockwise"></i></span></div><div class="stat-value">${ov?.rejectionRatePercent || 0}%</div><div class="stat-foot">${ov?.rejectedReviews || 0} từ chối / ${ov?.totalReviews || 0} lượt duyệt</div></article>
  </div>

  ${hasSprintReports ? `<div class="report-grid mb-3">
    <section class="panel">
      <div class="panel-header"><div><h2 class="panel-title">Sprint Burn-down Chart</h2><p class="panel-subtitle">${bd ? esc(bd.sprintName) : "Chưa có dữ liệu"}</p></div></div>
      <div class="p-3">${renderBurndownSvg(bd)}</div>
    </section>
    <section class="panel">
      <div class="panel-header"><div><h2 class="panel-title">Team Velocity (Cam kết vs Hoàn thành)</h2><p class="panel-subtitle">Story Points qua các Sprint</p></div></div>
      <div class="report-chart">
        ${velSprints.length ? `
          <div class="report-bars">
            ${velSprints.map(s => `
              <div class="report-bar-group" title="${esc(s.sprintName)}: Cam kết ${s.committedPoints}, Hoàn thành ${s.completedPoints}">
                <span class="report-bar" style="height:${Math.max(8, Math.round((s.committedPoints / maxPts) * 100))}%"></span>
                <span class="report-bar primary" style="height:${Math.max(8, Math.round((s.completedPoints / maxPts) * 100))}%"></span>
              </div>`).join("")}
          </div>
          <div class="report-labels">${velSprints.map(s => `<span>${esc(s.sprintName.split("-")[0].trim())}</span>`).join("")}</div>`
          : `<div class="p-4 text-center text-muted small">Chưa có Sprint nào.</div>`}
      </div>
    </section>
  </div>` : ""}

  ${renderMlRiskPanel()}

  <section class="panel mb-3">
    <div class="panel-header"><div><h2 class="panel-title">Phân bổ công việc theo thành viên</h2><p class="panel-subtitle">Chưa phân công: ${wl?.unassignedTasks || 0} việc</p></div></div>
    <div class="backlog-table-wrap">
      <table class="backlog-table">
        <thead><tr><th>Thành viên</th><th>Vai trò</th><th>Được giao</th><th>Chờ duyệt</th><th>Hoàn tất (Done)</th><th>Quá hạn</th></tr></thead>
        <tbody>
          ${(wl?.members || []).map(m => `<tr>
            <td><strong>${esc(m.user.fullName)}</strong></td>
            <td>${esc(roleLabels[m.role] || m.role)}</td>
            <td>${m.assignedTasks}</td>
            <td><span class="${m.inReviewTasks > 0 ? "text-warning fw-bold" : ""}">${m.inReviewTasks}</span></td>
            <td><strong class="text-success">${m.doneTasks}</strong></td>
            <td><span class="${m.overdueTasks > 0 ? "text-danger fw-bold" : ""}">${m.overdueTasks}</span></td>
          </tr>`).join("")}
        </tbody>
      </table>
    </div>
  </section>

  ${(ts?.totalLoggedHours || 0) > 0 ? `<details class="advanced-details">
    <summary>Mở rộng: Timesheet &amp; Giờ làm thực tế (${ts.totalLoggedHours}g)</summary>
    <div class="advanced-details-body backlog-table-wrap">
      <table class="backlog-table">
        <thead><tr><th>Mã</th><th>Công việc</th><th>Ước lượng</th><th>Thực tế</th></tr></thead>
        <tbody>
          ${(ts?.estimateVsActual || []).slice(0, 10).map(item => `<tr class="clickable-row" data-open-task="${esc(item.taskId)}">
            <td>${esc(item.taskCode)}</td>
            <td class="text-truncate" style="max-width:240px">${esc(item.title)}</td>
            <td>${item.estimateHours}g</td>
            <td><strong>${item.loggedHours}g</strong></td>
          </tr>`).join("")}
        </tbody>
      </table>
    </div>
  </details>` : ""}`;
}

export function renderSettings() {
  const prj = currentProject();
  if (!prj) return renderEmptyProjectPrompt();

  const pm = isPmOrAbove();
  const archived = prj.status === "Archived";
  const canWrite = pm && !archived;
  const ws = currentWorkspace();
  const canDeletePrj = ws && (ws.currentUserRole === "Owner" || ws.currentUserRole === "Admin");

  const memberIds = new Set(state.projectMembers.map(m => m.userId));
  const addableWsMembers = (state.workspaceMembers || []).filter(m => !memberIds.has(m.userId));
  const cols = state.projectColumns || [];
  const labels = state.projectLabels || [];

  return `${pageHeading(
    esc(prj.name.toUpperCase()),
    "Cài đặt dự án",
    "Quản lý cấu hình chung, lưu trữ (BR-14), phân quyền thành viên (UC-15), cột Kanban/WIP (UC-21) và bộ nhãn (UC-27).",
    pm ? (archived
      ? `<button class="btn btn-success" id="btn-restore-project"><i class="bi bi-arrow-counterclockwise me-1"></i>Khôi phục dự án</button>`
      : `<button class="btn btn-outline-warning" id="btn-archive-project"><i class="bi bi-archive me-1"></i>Lưu trữ (Archive)</button>`) : ""
  )}
  ${archived ? `<div class="alert alert-warning d-flex align-items-center justify-content-between py-2 px-3 mb-3 small">
    <span><i class="bi bi-lock-fill me-1"></i><strong>Dự án đang ở trạng thái Archived (BR-14).</strong> Toàn bộ thao tác ghi đang bị khóa ở chế độ Chỉ đọc.</span>
    ${pm ? `<button class="btn btn-sm btn-success" id="btn-restore-project-banner">Khôi phục ngay</button>` : ""}
  </div>` : ""}

  <div class="report-grid mb-3">
    <!-- 1. General Settings & Archive -->
    <section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Thông tin &amp; Cấu hình dự án</h2><p class="panel-subtitle">Mã dự án: <strong>${esc(prj.projectKey)}</strong> · Trạng thái: <span class="status-pill ${esc(prj.status)}">${esc(prj.status)}</span></p></div>
      </div>
      <form id="project-settings-form" class="p-3 pt-0 d-grid gap-2">
        <div>
          <label class="form-label">Tên dự án</label>
          <input class="form-control form-control-sm" id="set-prj-name" value="${esc(prj.name)}" maxlength="150" ${canWrite ? "required" : "disabled"}>
        </div>
        <div>
          <label class="form-label">Mô tả</label>
          <textarea class="form-control form-control-sm" id="set-prj-desc" rows="2" ${canWrite ? "" : "disabled"}>${esc(prj.description || "")}</textarea>
        </div>
        <div class="row g-2">
          <div class="col-6">
            <label class="form-label">Quyền xem</label>
            <select class="form-select form-select-sm" id="set-prj-vis" ${canWrite ? "" : "disabled"}>
              <option value="Workspace" ${prj.visibility === "Workspace" ? "selected" : ""}>Mọi thành viên Workspace</option>
              <option value="Private" ${prj.visibility === "Private" ? "selected" : ""}>Riêng tư (Private)</option>
            </select>
          </div>
          <div class="col-6">
            <label class="form-label">Độ dài Sprint (ngày)</label>
            <input type="number" min="1" max="90" class="form-control form-control-sm" id="set-prj-days" value="${prj.defaultSprintDays || 14}" ${canWrite ? "" : "disabled"}>
          </div>
        </div>
        <div class="row g-2">
          <div class="col-6">
            <label class="form-label">Ngày bắt đầu</label>
            <input type="date" class="form-control form-control-sm" id="set-prj-start" value="${esc(prj.startDate || "")}" ${canWrite ? "" : "disabled"}>
          </div>
          <div class="col-6">
            <label class="form-label">Ngày kết thúc</label>
            <input type="date" class="form-control form-control-sm" id="set-prj-end" value="${esc(prj.endDate || "")}" ${canWrite ? "" : "disabled"}>
          </div>
        </div>
        <div class="d-flex justify-content-between align-items-center pt-2">
          ${canWrite ? `<button type="submit" class="btn btn-sm btn-primary">Lưu cấu hình</button>` : `<span class="small text-muted">Chỉ PM mới có quyền chỉnh sửa khi dự án đang hoạt động.</span>`}
          ${canDeletePrj ? `<button type="button" class="btn btn-sm btn-outline-danger" id="btn-delete-project"><i class="bi bi-trash me-1"></i>Xóa mềm dự án</button>` : ""}
        </div>
      </form>
    </section>

    <!-- 2. Project Members RBAC (UC-15, BR-02, BR-10) -->
    <section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Thành viên dự án (${state.projectMembers.length})</h2><p class="panel-subtitle">Chỉ thêm thành viên đã thuộc Workspace (BR-02); gỡ thành viên chuyển Task chưa Done về Unassigned (BR-10)</p></div>
      </div>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Thành viên</th><th>Vai trò dự án</th>${canWrite ? "<th></th>" : ""}</tr></thead>
          <tbody>
            ${state.projectMembers.map(m => `<tr>
              <td><strong>${esc(m.fullName)}</strong><div class="small text-muted">${esc(m.email)}</div></td>
              <td>${canWrite
                ? `<select class="form-select form-select-sm" style="max-width:155px" data-change-prj-role="${esc(m.userId)}">
                    <option value="ProjectManager" ${m.role === "ProjectManager" ? "selected" : ""}>Project Manager</option>
                    <option value="TeamMember" ${m.role === "TeamMember" ? "selected" : ""}>Team Member</option>
                    <option value="Viewer" ${m.role === "Viewer" ? "selected" : ""}>Viewer</option>
                  </select>`
                : `<span class="badge-role">${esc(roleLabels[m.role] || m.role)}</span>`}</td>
              ${canWrite ? `<td>${m.userId !== state.user?.id ? `<button type="button" class="btn btn-sm btn-outline-danger" data-remove-prj-member="${esc(m.userId)}" title="Gỡ khỏi dự án"><i class="bi bi-person-dash"></i></button>` : ""}</td>` : ""}
            </tr>`).join("")}
          </tbody>
        </table>
      </div>
      ${canWrite ? `<form id="prj-add-member-form" class="p-3 border-top d-flex flex-wrap gap-2">
        ${addableWsMembers.length
          ? `<select class="form-select form-select-sm flex-fill" id="add-prj-member-user" required>
              ${addableWsMembers.map(m => `<option value="${esc(m.userId)}">${esc(m.fullName)} (${esc(m.email)})</option>`).join("")}
            </select>
            <select class="form-select form-select-sm" style="width:140px" id="add-prj-member-role">
              <option value="TeamMember">Team Member</option>
              <option value="ProjectManager">Project Manager</option>
              <option value="Viewer">Viewer</option>
            </select>
            <button type="submit" class="btn btn-sm btn-primary">Thêm</button>`
          : `<span class="small text-muted">Tất cả thành viên Workspace đã có trong dự án. Hãy mời thêm tại quản lý Workspace.</span>`}
      </form>` : ""}
    </section>
  </div>

  <div class="report-grid">
    <!-- 3. Kanban Columns & WIP Limits (UC-21, BR-09) -->
    <section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Cột Kanban &amp; Giới hạn WIP (${cols.length})</h2><p class="panel-subtitle">2 cột lõi In Review &amp; Done được bảo vệ không thể xóa (BR-09)</p></div>
      </div>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Thứ tự</th><th>Tên cột</th><th>Nhóm</th><th>WIP</th>${canWrite ? "<th>Hành động</th>" : ""}</tr></thead>
          <tbody>
            ${cols.map((c, idx) => `<tr>
              <td>
                ${canWrite ? `<div class="btn-group btn-group-sm">
                  <button type="button" class="btn btn-light py-0 px-1" data-move-col="${esc(c.id)}" data-dir="-1" ${idx === 0 ? "disabled" : ""} title="Lên"><i class="bi bi-chevron-up"></i></button>
                  <button type="button" class="btn btn-light py-0 px-1" data-move-col="${esc(c.id)}" data-dir="1" ${idx === cols.length - 1 ? "disabled" : ""} title="Xuống"><i class="bi bi-chevron-down"></i></button>
                </div>` : (idx + 1)}
              </td>
              <td>
                <span class="d-inline-block rounded-circle me-1" style="width:8px;height:8px;background:${esc(c.colorHex || "#635bff")}"></span>
                <strong>${esc(c.name)}</strong>
                ${c.isSystemColumn ? `<span class="badge bg-warning-subtle text-warning ms-1">Hệ thống · BR-09</span>` : ""}
              </td>
              <td>${esc(c.columnCategory)}</td>
              <td>${c.wipLimit ?? "Không giới hạn"}</td>
              ${canWrite ? `<td>
                <button type="button" class="btn btn-sm btn-light" data-edit-col="${esc(c.id)}" data-col-name="${esc(c.name)}" data-col-wip="${c.wipLimit ?? ""}" data-col-color="${esc(c.colorHex || "#3B82F6")}" title="Sửa tên/WIP"><i class="bi bi-pencil"></i></button>
                <button type="button" class="btn btn-sm btn-outline-danger ms-1" data-delete-col="${esc(c.id)}" data-col-sys="${c.isSystemColumn}" title="${c.isSystemColumn ? "Cột hệ thống được bảo vệ (BR-09)" : "Xóa cột tùy chỉnh"}"><i class="bi bi-trash"></i></button>
              </td>` : ""}
            </tr>`).join("")}
          </tbody>
        </table>
      </div>
      ${canWrite ? `<form id="col-add-form" class="p-3 border-top row g-2 align-items-center">
        <div class="col-4"><input class="form-control form-control-sm" id="new-col-name" placeholder="Tên cột (VD: QA Test)" required></div>
        <div class="col-3"><select class="form-select form-select-sm" id="new-col-cat"><option value="InProgress">InProgress</option><option value="Blocked">Blocked</option><option value="ToDo">ToDo</option></select></div>
        <div class="col-2"><input type="number" min="1" class="form-control form-control-sm" id="new-col-wip" placeholder="WIP"></div>
        <div class="col-3"><button type="submit" class="btn btn-sm btn-primary w-100">+ Thêm cột</button></div>
      </form>` : ""}
    </section>

    <!-- 4. Project Labels (UC-27) -->
    <section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Nhãn phân loại công việc (${labels.length})</h2><p class="panel-subtitle">Dùng để gắn thẻ và phân nhóm trực quan trên Kanban Board</p></div>
      </div>
      <div class="p-3 pt-0">
        <div class="d-flex flex-wrap gap-2 mb-3">
          ${labels.length ? labels.map(l => `
            <span class="d-inline-flex align-items-center gap-1 px-2 py-1 rounded" style="background:${esc(l.colorHex)}18;color:${esc(l.colorHex)};font-size:12px;font-weight:700">
              <span class="rounded-circle" style="width:7px;height:7px;background:${esc(l.colorHex)}"></span>
              ${esc(l.name)}
              ${canWrite ? `<button type="button" class="btn btn-sm p-0 border-0 ms-1" style="color:${esc(l.colorHex)}" data-delete-label="${esc(l.id)}" title="Xóa nhãn"><i class="bi bi-x"></i></button>` : ""}
            </span>`).join("") : `<span class="small text-muted">Chưa có nhãn nào.</span>`}
        </div>
        ${canWrite ? `<form id="label-add-form" class="d-flex gap-2 border-top pt-3">
          <input type="color" class="form-control form-control-color form-control-sm" id="new-label-color" value="#635bff" title="Chọn màu nhãn">
          <input class="form-control form-control-sm" id="new-label-name" maxlength="50" placeholder="Tên nhãn mới (VD: Mobile, API)..." required>
          <button type="submit" class="btn btn-sm btn-primary text-nowrap">Thêm nhãn</button>
        </form>` : ""}
      </div>
    </section>
  </div>`;
}

