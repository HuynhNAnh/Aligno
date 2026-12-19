import { avatarClass, currentProject, currentProjectRole, currentWorkspace, esc, formatDateShort, initials, isPmOrAbove, isProjectArchived, priorityLabels, state, statusLabels } from "../core/state.js";
import { createTaskButton, pageHeading, renderEmptyProjectPrompt } from "./overview.js";

export function renderBoard() {
  const prj = currentProject();
  if (!prj) return renderEmptyProjectPrompt();
  const bd = state.boardData;
  const sprint = bd?.activeSprint;
  const cols = bd?.columns || [];
  const role = bd?.currentUserRole || currentProjectRole();
  const isPm = role === "ProjectManager";
  const archived = bd?.isArchived || isProjectArchived();

  const dotByCat = cat => ({ ToDo: "todo-dot", InProgress: "progress-dot", InReview: "review-dot", Done: "done-dot" }[cat] || "todo-dot");
  const inProgressCol = cols.find(cw => cw.column.columnCategory === "InProgress")?.column || null;
  const allTasks = cols.flatMap(cw => cw.tasks || []);
  const pendingReviewCount = cols
    .filter(cw => cw.column.columnCategory === "InReview")
    .reduce((sum, cw) => sum + (cw.tasks?.length || 0), 0);

  const filterTask = t => {
    if (state.boardReviewOnly && t.status !== "InReview") return false;
    if (state.boardAssigneeFilter === "mine") return t.assignee?.id === state.user?.id;
    if (state.boardAssigneeFilter === "unassigned") return !t.assignee;
    if (state.boardAssigneeFilter && state.boardAssigneeFilter !== "all") return t.assignee?.id === state.boardAssigneeFilter;
    return true;
  };

  const presenceMarkup = state.onlineUsers.length
    ? state.onlineUsers.map(u => `<span class="avatar ${avatarClass(u.userId)}" title="${esc(u.fullName)} đang xem bảng">${esc(initials(u.fullName))}</span>`).join("")
    : state.projectMembers.slice(0, 5).map(m => `<span class="avatar ${avatarClass(m.userId)}" title="${esc(m.fullName)}">${esc(initials(m.fullName))}</span>`).join("");

  const assigneeOpts = [
    `<option value="all" ${state.boardAssigneeFilter === "all" ? "selected" : ""}>Tất cả thành viên</option>`,
    `<option value="mine" ${state.boardAssigneeFilter === "mine" ? "selected" : ""}>Chỉ việc của tôi</option>`,
    ...state.projectMembers.map(m => `<option value="${esc(m.userId)}" ${state.boardAssigneeFilter === m.userId ? "selected" : ""}>${esc(m.fullName)}</option>`),
    `<option value="unassigned" ${state.boardAssigneeFilter === "unassigned" ? "selected" : ""}>Chưa phân công</option>`
  ].join("");

  return `${pageHeading(
    esc(prj.name.toUpperCase()),
    "Bảng công việc",
    sprint ? `${esc(sprint.name)} · ${allTasks.length} công việc` : `${allTasks.length} công việc`,
    `<button class="btn btn-light" data-view="my-tasks"><i class="bi bi-check2-square me-1"></i>Việc của tôi</button>${createTaskButton()}`
  )}
  ${archived ? `<div class="alert alert-warning py-2 px-3 small mb-3"><i class="bi bi-lock-fill me-1"></i><strong>Dự án đang Lưu trữ (Archived).</strong> Toàn bộ thao tác chỉnh sửa đã khóa sang Chỉ đọc.</div>` : ""}
  <div class="board-toolbar">
    <div class="board-filter-bar">
      <select class="form-select form-select-sm" id="board-filter-assignee" style="width:190px" aria-label="Lọc theo thành viên">${assigneeOpts}</select>
      <button type="button" class="filter-pill ${pendingReviewCount > 0 ? "review-alert" : ""} ${state.boardReviewOnly ? "active" : ""}" id="btn-board-filter-review">
        <i class="bi bi-eye"></i>Chờ PM duyệt (${pendingReviewCount})
      </button>
    </div>
    <div class="d-flex flex-wrap align-items-center gap-2">
      <div class="board-members" title="Thành viên đang trực tuyến">${presenceMarkup}</div>
      ${isPm && !archived ? `<details class="board-background-settings">
        <summary class="btn btn-sm btn-light"><i class="bi bi-image me-1"></i>Ảnh nền</summary>
        <form id="board-background-form" class="board-background-form">
          <label for="board-background-url" class="form-label">URL ảnh nền chung</label>
          <input id="board-background-url" class="form-control form-control-sm" type="url" maxlength="2048" placeholder="https://..." value="${esc(bd?.backgroundImageUrl || "")}">
          <div class="small text-muted mt-2">Dùng liên kết HTTPS trực tiếp đến hình ảnh.</div>
          <div class="d-flex gap-2 mt-3">
            <button type="submit" class="btn btn-sm btn-primary">Lưu</button>
            <button type="submit" class="btn btn-sm btn-light" name="reset" value="true" formnovalidate>Nền mặc định</button>
          </div>
        </form>
      </details>` : ""}
      ${isPm && sprint && !archived ? `<button class="btn btn-sm btn-light" data-open-complete-sprint="${esc(sprint.id)}"><i class="bi bi-flag-fill me-1"></i>Đóng Sprint</button>` : ""}
    </div>
  </div>
  <div class="board-canvas">
    ${bd?.backgroundImageUrl ? `<img class="board-background-image" src="${esc(bd.backgroundImageUrl)}" alt="" referrerpolicy="no-referrer"><p class="board-background-error" hidden>Không thể tải ảnh nền; đang dùng nền mặc định.</p>` : ""}
    <div class="board-grid" style="grid-template-columns: repeat(${Math.max(4, cols.length)}, minmax(200px, 1fr));">
    ${cols.map(colWrap => {
      const c = colWrap.column;
      const cTasks = (colWrap.tasks || []).filter(filterTask);
      const isLockedDone = c.columnCategory === "Done" && !isPm;
      return `<section class="board-column ${isLockedDone ? "locked-drop" : ""}" data-column-id="${esc(c.id)}" data-column-cat="${esc(c.columnCategory)}">
        <header class="column-heading">
          <span class="column-dot ${dotByCat(c.columnCategory)}"></span>
          ${esc(c.name)}
          ${isLockedDone ? `<i class="bi bi-lock-fill text-muted small" title="Chỉ PM mới được duyệt sang Done"></i>` : ""}
          <span class="column-count">${cTasks.length}</span>
          ${c.wipLimit ? `<span class="column-limit">WIP ${c.wipLimit}</span>` : ""}
        </header>
        <div class="task-list">
          ${cTasks.length ? cTasks.map(t => renderBoardCard(t, c.columnCategory, archived, isPm, role === "ProjectManager" || role === "TeamMember", inProgressCol?.id)).join("") : `<div class="task-empty">Chưa có công việc</div>`}
        </div>
      </section>`;
    }).join("")}
    </div>
  </div>`;
}

export function renderBoardCard(t, colCat, archived, isPm, isMember, inProgressColId) {
  const canDrag = isMember && !archived && !t.isLocked;
  const isOverdue = t.dueDate && new Date(t.dueDate) < new Date() && t.status !== "Done";
  const assigneeName = t.assignee?.fullName || "Chưa gán";
  const assigneeIni = t.assignee ? initials(t.assignee.fullName) : "?";
  const typeIcon = t.taskType === "Story" ? "bookmark-star" : (t.taskType === "Bug" ? "bug" : "check2-square");
  const isHighlighted = state.highlightTaskId && state.highlightTaskId === t.id;

  let quickBtns = "";
  if (!archived && !t.isLocked) {
    if (colCat === "InReview") {
      if (isPm) {
        quickBtns = `
          <button type="button" class="task-action-btn approve" data-approve-task="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-circle me-1"></i>Duyệt → Done</button>
          <button type="button" class="task-action-btn reject" data-open-reject="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-x-lg me-1"></i>Từ chối</button>`;
      } else {
        quickBtns = `<span class="small text-warning fw-semibold"><i class="bi bi-hourglass-split me-1"></i>Chờ PM duyệt nội dung</span>`;
      }
    } else if (colCat === "ToDo" && isMember) {
      quickBtns = `
        ${inProgressColId ? `<button type="button" class="task-action-btn start-work" data-start-task-col="${esc(inProgressColId)}" data-task-id="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-play-fill me-1"></i>Bắt đầu</button>` : ""}
        <button type="button" class="task-action-btn complete-work" data-submit-review="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-square me-1"></i>Hoàn thành</button>`;
    } else if ((colCat === "InProgress" || colCat === "Blocked") && isMember) {
      quickBtns = `
        <button type="button" class="task-action-btn complete-work" data-submit-review="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-square me-1"></i>Đánh dấu hoàn thành</button>`;
    }
  }

  const mlRisk = colCat !== "Done" && colCat !== "Cancelled" ? state.projectRiskMap[t.id] : null;
  const mlRiskTag = mlRisk && (mlRisk.delayRiskLevel === "High" || mlRisk.delayRiskLevel === "Medium")
    ? `<span class="ml-risk-badge ${esc(mlRisk.delayRiskLevel)}" title="ML dự báo trễ ${Math.round(mlRisk.delayProbability * 100)}% · Từ chối ${Math.round(mlRisk.rejectionProbability * 100)}%"><i class="bi bi-cpu"></i>Rủi ro ${Math.round(mlRisk.delayProbability * 100)}%</span>`
    : "";

  const extraTags = [
    mlRiskTag,
    ...(t.labels || []).map(l => `<span class="task-tag" style="background:${esc(l.colorHex)}18;color:${esc(l.colorHex)}">${esc(l.name)}</span>`),
    t.attachmentCount > 0 ? `<span class="task-tag tag-blue"><i class="bi bi-paperclip me-1"></i>${t.attachmentCount}</span>` : "",
    t.subtaskCount > 0 ? `<span class="task-tag"><i class="bi bi-list-check me-1"></i>${t.completedSubtaskCount}/${t.subtaskCount}</span>` : "",
    t.reopenCount > 0 ? `<span class="task-tag tag-orange">Sửa lại ${t.reopenCount}x</span>` : ""
  ].filter(Boolean).join("");

  return `<article class="task-card ${isHighlighted ? "highlight-pulse" : ""}" data-task-id="${esc(t.id)}" data-rv="${esc(t.rowVersion)}" draggable="${canDrag ? "true" : "false"}">
    <div class="task-card-top">
      <span class="task-type"><i class="bi bi-${typeIcon}"></i><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></span>
      <span class="task-id">${esc(t.taskCode)}</span>
    </div>
    <h3 class="task-title">${esc(t.title)}</h3>
    ${extraTags ? `<div class="task-tags">${extraTags}</div>` : ""}
    <div class="task-card-footer">
      <span class="task-due ${isOverdue ? "overdue" : ""}"><i class="bi bi-calendar3"></i>${formatDateShort(t.dueDate)}</span>
      <span class="task-assignee"><span class="avatar ${avatarClass(t.assignee?.id)}">${esc(assigneeIni)}</span>${esc(assigneeName)}</span>
    </div>
    ${quickBtns ? `<div class="task-card-actions">${quickBtns}</div>` : ""}
  </article>`;
}

export function renderBacklog() {
  const prj = currentProject();
  if (!prj) return renderEmptyProjectPrompt();
  const bl = state.backlogData;
  const sprints = bl?.sprints || [];
  const backlogTasks = (bl?.backlogTasks || []).filter(t => !state.searchTerm.trim() || `${t.taskCode} ${t.title}`.toLowerCase().includes(state.searchTerm.trim().toLowerCase()));
  const archived = isProjectArchived();

  const sprintOptions = sprints.map(s => `<option value="${esc(s.sprint.id)}">${esc(s.sprint.name)} (${esc(s.sprint.status)})</option>`).join("");

  return `${pageHeading(
    esc(prj.name.toUpperCase()),
    "Product Backlog & Sprint Planning",
    "Lập kế hoạch Sprint, kéo công việc vào Sprint, bắt đầu và đóng chu kỳ Sprint (Carry-over).",
    `${isPmOrAbove() && !archived ? `<button class="btn btn-light" id="btn-open-new-sprint"><i class="bi bi-plus-circle me-1"></i>Tạo Sprint</button>` : ""}${createTaskButton()}`
  )}
  ${sprints.map(sw => {
    const sp = sw.sprint;
    const sTasks = (sw.tasks || []).filter(t => !state.searchTerm.trim() || `${t.taskCode} ${t.title}`.toLowerCase().includes(state.searchTerm.trim().toLowerCase()));
    return `<section class="sprint-card-box">
      <div class="sprint-card-head">
        <div>
          <strong>${esc(sp.name)}</strong>
          <span class="status-pill ${esc(sp.status)} ms-2">${esc(sp.status)}</span>
          <div class="small text-muted mt-1">${esc(sp.startDate)} → ${esc(sp.endDate)} ${sp.goal ? `· ${esc(sp.goal)}` : ""}</div>
        </div>
        <div class="d-flex align-items-center gap-2">
          <span class="small text-muted">${sTasks.length} việc · ${sTasks.reduce((acc, x) => acc + (x.storyPoints || 0), 0)} điểm</span>
          ${isPmOrAbove() && !archived && sp.status === "Planned" ? `<button class="btn btn-sm btn-primary" data-start-sprint="${esc(sp.id)}"><i class="bi bi-play-fill me-1"></i>Bắt đầu Sprint</button>` : ""}
          ${isPmOrAbove() && !archived && sp.status === "Active" ? `<button class="btn btn-sm btn-outline-primary" data-open-complete-sprint="${esc(sp.id)}"><i class="bi bi-flag-fill me-1"></i>Hoàn tất Sprint</button>` : ""}
        </div>
      </div>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Công việc</th><th>Mã</th><th>Ưu tiên</th><th>Phụ trách</th><th>Trạng thái</th><th>Điểm</th>${isPmOrAbove() && !archived ? "<th></th>" : ""}</tr></thead>
          <tbody>
            ${sTasks.length ? sTasks.map(t => `<tr class="clickable-row" data-open-task="${esc(t.id)}">
              <td><span class="backlog-task-name"><i class="bi bi-check2-square"></i>${esc(t.title)}</span></td>
              <td>${esc(t.taskCode)}</td>
              <td><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></td>
              <td>${esc(t.assignee?.fullName || "Chưa gán")}</td>
              <td><span class="status-pill ${esc(t.status)}">${esc(statusLabels[t.status] || t.status)}</span></td>
              <td>${t.storyPoints ?? "—"}</td>
              ${isPmOrAbove() && !archived ? `<td><button type="button" class="btn btn-sm btn-light" data-remove-from-sprint="${esc(sp.id)}" data-task-id="${esc(t.id)}" title="Đẩy về Backlog"><i class="bi bi-arrow-down"></i></button></td>` : ""}
            </tr>`).join("") : `<tr><td colspan="7" class="text-center text-muted py-3">Chưa có công việc trong Sprint này.</td></tr>`}
          </tbody>
        </table>
      </div>
    </section>`;
  }).join("")}

  <section class="panel">
    <div class="panel-header">
      <div><h2 class="panel-title">Product Backlog <span class="column-count ms-1">${backlogTasks.length}</span></h2><p class="panel-subtitle">Kho công việc chờ lập kế hoạch đưa vào Sprint</p></div>
    </div>
    <div class="backlog-table-wrap">
      <table class="backlog-table">
        <thead><tr><th>Công việc</th><th>Mã</th><th>Ưu tiên</th><th>Phụ trách</th><th>Điểm</th><th>Ước lượng</th>${isPmOrAbove() && !archived && sprints.length ? "<th>Chuyển vào Sprint</th>" : ""}</tr></thead>
        <tbody>
          ${backlogTasks.length ? backlogTasks.map(t => `<tr class="clickable-row" data-open-task="${esc(t.id)}">
            <td><span class="backlog-task-name"><i class="bi bi-bookmark-star"></i>${esc(t.title)}</span></td>
            <td>${esc(t.taskCode)}</td>
            <td><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></td>
            <td>${esc(t.assignee?.fullName || "Chưa gán")}</td>
            <td>${t.storyPoints ?? "—"}</td>
            <td>${t.estimateHours != null ? `${t.estimateHours}g` : "—"}</td>
            ${isPmOrAbove() && !archived && sprints.length ? `<td>
              <div class="d-flex gap-1">
                <select class="form-select form-select-sm" style="max-width:170px" data-target-sprint-for="${esc(t.id)}">${sprintOptions}</select>
                <button type="button" class="btn btn-sm btn-primary" data-add-to-sprint="${esc(t.id)}">Thêm</button>
              </div>
            </td>` : ""}
          </tr>`).join("") : `<tr><td colspan="7"><div class="empty-search">Product Backlog đang trống.</div></td></tr>`}
        </tbody>
      </table>
    </div>
  </section>`;
}

export function renderMyTasks() {
  const ws = currentWorkspace();
  if (!ws) return renderEmptyProjectPrompt();
  const searchTerm = state.searchTerm.trim().toLowerCase();
  const list = (state.myTasks || []).filter(t => {
    if (t.workspaceId !== ws.id) return false;
    if (!searchTerm) return true;
    return `${t.taskCode} ${t.title} ${t.projectName} ${t.projectKey}`.toLowerCase().includes(searchTerm);
  });
  const open = list.filter(t => t.status !== "Done" && t.status !== "Cancelled");
  const overdue = open.filter(t => t.isOverdue);
  const review = open.filter(t => t.status === "InReview");
  const done = list.filter(t => t.status === "Done");

  const projectMap = new Map();
  list.forEach(t => projectMap.set(t.projectId, `${t.projectName} (${t.projectKey})`));

  const filtered = list.filter(t => {
    if (state.myTasksProjectFilter !== "all" && t.projectId !== state.myTasksProjectFilter) return false;
    if (state.myTasksStatusFilter === "active") return t.status === "ToDo" || t.status === "Backlog" || t.status === "InProgress" || t.status === "Blocked";
    if (state.myTasksStatusFilter === "review") return t.status === "InReview";
    if (state.myTasksStatusFilter === "done") return t.status === "Done";
    return true;
  });

  return `${pageHeading(esc(ws.name.toUpperCase()), "Việc của tôi", "Công việc được giao cho bạn.", `<button class="btn btn-light" data-view="board"><i class="bi bi-kanban me-1"></i>Bảng công việc</button>${createTaskButton()}`)}
    <details class="workspace-details" data-workspace-details="my-tasks">
      <summary>Thống kê <span>${open.length} việc đang mở · ${overdue.length} quá hạn</span></summary>
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Cần xử lý</span><span class="stat-icon violet"><i class="bi bi-person-check"></i></span></div><div class="stat-value">${open.length - review.length}</div><div class="stat-foot">Cần làm / Đang thực hiện</div></article>
      <article class="stat-card"><div class="stat-top"><span>Quá hạn</span><span class="stat-icon orange"><i class="bi bi-alarm"></i></span></div><div class="stat-value">${overdue.length}</div><div class="stat-foot">Cần ưu tiên gấp</div></article>
      <article class="stat-card"><div class="stat-top"><span>Chờ PM duyệt</span><span class="stat-icon blue"><i class="bi bi-eye"></i></span></div><div class="stat-value">${review.length}</div><div class="stat-foot">Đã đánh dấu hoàn thành</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đã hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${done.length}</div><div class="stat-foot">Đã được PM duyệt Done</div></article>
    </div>
    </details>
    <section class="panel">
      <div class="panel-header flex-wrap gap-2">
        <div class="board-filter-bar">
          <button type="button" class="filter-pill ${state.myTasksStatusFilter === "all" ? "active" : ""}" data-mytasks-status="all">Tất cả (${list.length})</button>
          <button type="button" class="filter-pill ${state.myTasksStatusFilter === "active" ? "active" : ""}" data-mytasks-status="active">Cần làm / Đang làm (${open.length - review.length})</button>
          <button type="button" class="filter-pill ${review.length > 0 ? "review-alert" : ""} ${state.myTasksStatusFilter === "review" ? "active" : ""}" data-mytasks-status="review">Chờ PM duyệt (${review.length})</button>
          <button type="button" class="filter-pill ${state.myTasksStatusFilter === "done" ? "active" : ""}" data-mytasks-status="done">Hoàn tất (${done.length})</button>
        </div>
        ${projectMap.size > 1 ? `<select class="form-select form-select-sm" id="mytasks-filter-project" style="width:200px">
          <option value="all" ${state.myTasksProjectFilter === "all" ? "selected" : ""}>Tất cả dự án</option>
          ${Array.from(projectMap.entries()).map(([pid, label]) => `<option value="${esc(pid)}" ${state.myTasksProjectFilter === pid ? "selected" : ""}>${esc(label)}</option>`).join("")}
        </select>` : ""}
      </div>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Công việc</th><th>Dự án</th><th>Ưu tiên</th><th>Trạng thái</th><th>Hạn chót</th><th>Thao tác nhanh</th></tr></thead>
          <tbody>
            ${filtered.length ? filtered.map(t => {
              let actionCell = "";
              if (t.status === "ToDo" || t.status === "Backlog") {
                actionCell = `
                  ${t.inProgressColumnId ? `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" data-start-task-col="${esc(t.inProgressColumnId)}" data-task-id="${esc(t.taskId)}" data-rv="${esc(t.rowVersion || "")}">Bắt đầu</button>` : ""}
                  <button type="button" class="btn btn-sm btn-warning py-0 px-2" data-submit-review="${esc(t.taskId)}" data-rv="${esc(t.rowVersion || "")}"><i class="bi bi-check2-square me-1"></i>Hoàn thành</button>`;
              } else if (t.status === "InProgress" || t.status === "Blocked") {
                actionCell = `<button type="button" class="btn btn-sm btn-warning py-0 px-2" data-submit-review="${esc(t.taskId)}" data-rv="${esc(t.rowVersion || "")}"><i class="bi bi-check2-square me-1"></i>Đánh dấu hoàn thành</button>`;
              } else if (t.status === "InReview") {
                actionCell = `<span class="small text-warning fw-semibold"><i class="bi bi-hourglass-split me-1"></i>Chờ PM duyệt</span>`;
              } else {
                actionCell = `<span class="small text-success fw-semibold"><i class="bi bi-check-circle-fill me-1"></i>Đã duyệt</span>`;
              }
              return `<tr class="clickable-row" data-open-task="${esc(t.taskId)}">
                <td><span class="backlog-task-name"><i class="bi bi-check2-square"></i><span><strong>${esc(t.taskCode)}</strong> · ${esc(t.title)}</span></span></td>
                <td>${esc(t.projectName)}</td>
                <td><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></td>
                <td><span class="status-pill ${esc(t.status)}">${esc(statusLabels[t.status] || t.status)}</span></td>
                <td class="${t.isOverdue ? "text-danger fw-bold" : ""}">${formatDateShort(t.dueDate)}</td>
                <td>
                  <div class="d-flex flex-wrap align-items-center gap-1">
                    ${actionCell}
                    <button type="button" class="btn btn-sm btn-light py-0 px-2" data-jump-board-task="${esc(t.taskId)}" data-jump-ws="${esc(t.workspaceId)}" data-jump-prj="${esc(t.projectId)}" title="Xem trên Bảng công việc"><i class="bi bi-kanban"></i></button>
                  </div>
                </td>
              </tr>`;
            }).join("") : `<tr><td colspan="6"><div class="empty-search">Không có công việc nào phù hợp bộ lọc.</div></td></tr>`}
          </tbody>
        </table>
      </div>
    </section>`;
}

