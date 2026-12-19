import { currentProject, currentProjectRole, currentWorkspace, dateTimeOptions, esc, formatDateTime, initials, isMemberOrAbove, isPmOrAbove, isProjectArchived, roleLabels, state } from "../core/state.js";

// --- SVG Burn-down Renderer ---
export function renderBurndownSvg(bd) {
  if (!bd || !bd.points || bd.points.length < 2) {
    return `<div class="p-4 text-center text-muted small">Chưa có Sprint đang chạy hoặc hoàn tất để vẽ biểu đồ Burn-down.</div>`;
  }
  const pts = bd.points;
  const maxY = Math.max(1, bd.committedPoints || 0, ...pts.map(p => Math.max(p.idealRemainingPoints || 0, p.actualRemainingPoints || 0)));
  const w = 500, h = 140, padX = 8, padY = 14;
  const xAt = i => padX + (i / (pts.length - 1)) * (w - padX * 2);
  const yAt = v => padY + (1 - Math.min(maxY, Math.max(0, v)) / maxY) * (h - padY * 2);

  const idealPath = pts.map((p, i) => `${i === 0 ? "M" : "L"}${xAt(i).toFixed(1)} ${yAt(p.idealRemainingPoints).toFixed(1)}`).join(" ");
  const actualPts = pts.map((p, i) => ({ x: xAt(i), y: p.actualRemainingPoints != null ? yAt(p.actualRemainingPoints) : null })).filter(p => p.y != null);
  const actualPath = actualPts.map((p, i) => `${i === 0 ? "M" : "L"}${p.x.toFixed(1)} ${p.y.toFixed(1)}`).join(" ");
  const fillPath = actualPts.length > 1
    ? `${actualPath} L${actualPts[actualPts.length - 1].x.toFixed(1)} ${h} L${actualPts[0].x.toFixed(1)} ${h} Z`
    : "";

  const step = Math.max(1, Math.floor((pts.length - 1) / 4));
  const labels = [];
  for (let i = 0; i < pts.length; i += step) labels.push(pts[i].date.slice(5).split("-").reverse().join("/"));

  return `
    <div class="chart-legend"><span><i class="legend-line"></i>Điểm còn lại thực tế</span><span><i class="legend-dashed"></i>Đường lý tưởng (${bd.committedPoints} điểm)</span></div>
    <svg class="sprint-chart" viewBox="0 0 ${w} ${h}" preserveAspectRatio="none" role="img" aria-label="Biểu đồ Burn-down">
      <defs><linearGradient id="chartFill" x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stop-color="#635bff" stop-opacity=".18"/><stop offset="100%" stop-color="#635bff" stop-opacity="0"/></linearGradient></defs>
      <path d="M0 35H${w}M0 75H${w}M0 115H${w}" stroke="#f0f1f5" stroke-width="1"/>
      <path d="${idealPath}" fill="none" stroke="#cfd1df" stroke-width="2" stroke-dasharray="5 5"/>
      ${fillPath ? `<path d="${fillPath}" fill="url(#chartFill)"/>` : ""}
      ${actualPath ? `<path d="${actualPath}" fill="none" stroke="#635bff" stroke-width="3" stroke-linecap="round"/>` : ""}
      ${actualPts.map(p => `<circle cx="${p.x.toFixed(1)}" cy="${p.y.toFixed(1)}" r="3.5" fill="#fff" stroke="#635bff" stroke-width="2"/>`).join("")}
    </svg>
    <div class="chart-labels">${labels.map(l => `<span>${esc(l)}</span>`).join("")}</div>`;
}

// --- Views ---
export function pageHeading(eyebrow, title, description, actions = "") {
  return `<div class="page-heading"><div><div class="eyebrow">${eyebrow}</div><h1>${title}</h1><p>${description}</p></div><div class="heading-actions">${actions}</div></div>`;
}

export function createTaskButton() {
  if (!state.activeProjectId || !isMemberOrAbove() || isProjectArchived()) return "";
  return `<button class="btn btn-primary" data-create-task><i class="bi bi-plus-lg me-1"></i>Tạo công việc</button>`;
}

export function renderEmptyProjectPrompt() {
  const ws = currentWorkspace();
  if (!ws) {
    const inv = state.pendingInviteInfo;
    return `
      <div class="report-grid">
        <section class="panel p-4">
          <div class="d-flex align-items-center gap-2 mb-2">
            <span class="stat-icon violet"><i class="bi bi-people-fill"></i></span>
            <div>
              <h3 class="panel-title mb-0">Tạo team</h3>
              <p class="panel-subtitle mb-0">Tạo nơi làm việc chung cho nhóm.</p>
            </div>
          </div>
          <form id="onboarding-create-ws-form" class="mt-3 d-grid gap-3">
            <div>
              <label class="form-label" for="onb-ws-name">Tên team</label>
              <input class="form-control" id="onb-ws-name" maxlength="150" placeholder="VD: Nhóm Đồ Án Web, Studio A..." required>
            </div>
            <div>
              <label class="form-label" for="onb-ws-desc">Mô tả ngắn (tùy chọn)</label>
              <textarea class="form-control" id="onb-ws-desc" rows="2" placeholder="Mục tiêu hoặc lĩnh vực hoạt động của nhóm..."></textarea>
            </div>
            <button type="submit" class="btn btn-primary">Tạo team <i class="bi bi-arrow-right ms-1"></i></button>
          </form>
        </section>

        <section class="panel p-4">
          <div class="d-flex align-items-center gap-2 mb-2">
            <span class="stat-icon blue"><i class="bi bi-envelope-open-fill"></i></span>
            <div>
              <h3 class="panel-title mb-0">Tham gia team</h3>
              <p class="panel-subtitle mb-0">Nhập mã lời mời từ đồng đội.</p>
            </div>
          </div>
          <form id="onboarding-invite-check-form" class="mt-3 d-flex gap-2">
            <input class="form-control" id="onb-invite-token" value="${esc(state.pendingInviteToken || "")}" placeholder="Dán mã lời mời tại đây..." required>
            <button type="submit" class="btn btn-outline-primary text-nowrap">Kiểm tra</button>
          </form>
          <div id="onb-invite-preview" class="mt-3">
            ${inv ? renderInvitePreviewCard(inv, state.pendingInviteToken) : ""}
            ${(state.myPendingInvitations || []).length ? `<div class="d-grid gap-2 ${inv ? "mt-2" : ""}">
              ${state.myPendingInvitations.map(pi => renderInvitePreviewCard(pi, null)).join("")}
            </div>` : ""}
          </div>
        </section>
      </div>`;
  }

  const canCreatePrj = ws.currentUserRole === "Owner" || ws.currentUserRole === "Admin";
  return `<div class="panel p-5 text-center">
    <h3 class="mb-2">Team "${esc(ws.name)}" chưa có dự án nào</h3>
    <p class="text-muted mb-3">${canCreatePrj
      ? "Tạo dự án đầu tiên hoặc mời thêm thành viên."
      : "Liên hệ quản trị viên team để được thêm vào dự án."}</p>
    <div class="d-flex justify-content-center gap-2 flex-wrap">
      ${canCreatePrj ? `<button class="btn btn-primary" id="empty-create-project"><i class="bi bi-plus-lg me-1"></i>Tạo dự án đầu tiên</button>` : ""}
      <button class="btn btn-light" id="empty-manage-team"><i class="bi bi-people me-1"></i>Thành viên &amp; Lời mời</button>
      <button class="btn btn-light" id="empty-create-team"><i class="bi bi-plus-circle me-1"></i>Tạo Team mới</button>
    </div>
  </div>`;
}

export function renderInviteActions(inv, token) {
  const pending = inv.status === "Pending";
  const matches = !!state.user?.email && state.user.email.trim().toLowerCase() === (inv.email || "").trim().toLowerCase();
  const workspace = state.workspaces.find(ws => ws.id === inv.workspaceId);
  const canRevoke = workspace && (workspace.currentUserRole === "Owner" || workspace.currentUserRole === "Admin");
  const acceptAttr = token ? `data-accept-invite="${esc(token)}"` : `data-accept-invite-id="${esc(inv.id)}"`;
  const declineAttr = token ? `data-decline-invite="${esc(token)}"` : `data-decline-invite-id="${esc(inv.id)}"`;
  return `${!pending ? `<div class="text-danger mb-2">Lời mời này không còn hiệu lực (${esc(inv.status)}).</div>`
    : !matches ? `<div class="text-warning mb-2">Lời mời dành cho email khác. Chỉ tài khoản được mời mới có thể chấp nhận hoặc từ chối.</div>` : ""}
    <div class="d-flex flex-wrap gap-2">
      ${pending && matches ? `<button type="button" class="btn btn-sm btn-success" ${acceptAttr}><i class="bi bi-check2 me-1"></i>Chấp nhận tham gia</button>
      <button type="button" class="btn btn-sm btn-outline-danger" ${declineAttr}>Từ chối</button>` : ""}
      ${pending && canRevoke && !matches ? `<button type="button" class="btn btn-sm btn-outline-danger" data-revoke-invite="${esc(inv.id)}" data-invite-workspace="${esc(inv.workspaceId)}">Thu hồi lời mời</button>` : ""}
      ${token ? `<button type="button" class="btn btn-sm btn-light" data-dismiss-invite-preview="${esc(inv.id)}">Đóng</button>` : ""}
    </div>`;
}

export function renderInvitePreviewCard(inv, token) {
  return `<div class="p-3 rounded border bg-light small" data-invite-preview="${esc(inv.id)}">
    <div class="d-flex justify-content-between align-items-center mb-2">
      <strong>Lời mời gia nhập: ${esc(inv.workspaceName)}</strong>
      <span class="status-pill ${esc(inv.status)}">${esc(inv.status)}</span>
    </div>
    <div class="text-muted mb-1">Người mời: <strong>${esc(inv.invitedByName)}</strong> · Email được mời: <code>${esc(inv.email)}</code></div>
    <div class="text-muted mb-2">Vai trò Team: <strong>${esc(inv.workspaceRole)}</strong>${inv.projectName ? ` · Dự án: <strong>${esc(inv.projectName)}</strong> (${esc(roleLabels[inv.projectRole] || inv.projectRole)})` : ""}</div>
    ${renderInviteActions(inv, token)}
  </div>`;
}


export function renderMlRiskPanel() {
  const r = state.projectRiskData;
  if (!r || !r.mlEnabled || !r.modelsReady || !r.tasks || !r.tasks.length) return "";
  const flagged = r.tasks.filter(t => t.delayRiskLevel !== "Low" || t.rejectionRiskLevel === "High");
  const displayList = (flagged.length ? flagged : r.tasks).slice(0, 5);
  return `
    <section class="panel mb-3">
      <div class="panel-header">
        <div>
          <h2 class="panel-title"><i class="bi bi-cpu text-primary me-1"></i>Cảnh báo Rủi ro ML (ML.NET)</h2>
          <p class="panel-subtitle">${r.highDelayRiskCount} nguy cơ trễ cao · ${r.mediumDelayRiskCount} trung bình · ${r.highRejectionRiskCount} nguy cơ bị từ chối duyệt · Chế độ: ${esc(r.dataMode)}</p>
        </div>
        <span class="ml-mode-badge ${esc(r.dataMode)}">${esc(r.modelVersion)}</span>
      </div>
      <div class="px-3 pb-3 d-grid gap-2">
        ${displayList.map(item => {
          const delayPct = Math.round((item.delayProbability || 0) * 100);
          const rejPct = Math.round((item.rejectionProbability || 0) * 100);
          const topReason = item.topReasons?.[0]?.label || "Đang theo dõi tiến độ";
          return `<div class="ml-risk-row clickable-row" data-open-task="${esc(item.taskId)}">
            <div class="min-w-0">
              <div class="small"><strong>${esc(item.taskCode)}</strong> · ${esc(item.title)} ${item.assigneeName ? `<span class="text-muted">(${esc(item.assigneeName)})</span>` : ""}</div>
              <div class="small text-muted text-truncate"><i class="bi bi-lightbulb me-1"></i>${esc(topReason)}</div>
            </div>
            <div class="d-flex align-items-center gap-1 flex-shrink-0">
              <span class="ml-risk-badge ${esc(item.delayRiskLevel)}" title="Xác suất trễ hạn">Trễ ${delayPct}%</span>
              <span class="ml-risk-badge ${esc(item.rejectionRiskLevel)}" title="Xác suất bị PM từ chối">Từ chối ${rejPct}%</span>
            </div>
          </div>`;
        }).join("")}
      </div>
    </section>`;
}

export function renderOverview() {
  const prj = currentProject();
  const today = new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ weekday: "long", day: "numeric", month: "long", year: "numeric" })).format(new Date()).toUpperCase();
  const firstName = (state.user?.fullName || "bạn").split(" ").slice(-1)[0];

  if (!prj) {
    return `${pageHeading(today, `Xin chào, ${esc(firstName)} <span class='wave'>✦</span>`, "Bắt đầu cùng nhóm của bạn.")}${renderEmptyProjectPrompt()}`;
  }

  const ov = state.overviewData;
  const openCount = ov ? (ov.totalTasks - ov.doneTasks) : 0;
  const todoCount = (ov?.byStatus?.find(s => s.status === "ToDo")?.count || 0) + (ov?.byStatus?.find(s => s.status === "Backlog")?.count || 0);
  const inProgress = ov?.byStatus?.find(s => s.status === "InProgress")?.count || 0;
  const done = ov?.doneTasks || 0;
  const inReview = ov?.inReviewTasks || 0;
  const total = ov?.totalTasks || 0;
  const pct = total ? Math.round((done / total) * 100) : 0;
  const bd = state.burndownData;
  const activeSprint = prj.activeSprint;
  const committedPts = bd?.committedPoints ?? activeSprint?.committedPoints ?? 0;
  const completedPts = activeSprint?.completedPoints ?? 0;
  const ptsPct = committedPts > 0 ? Math.min(100, Math.round((completedPts / committedPts) * 100)) : 0;
  const reviewTasks = state.overviewReviewTasks || [];
  const safeTotal = Math.max(1, total);

  const progressPanelHtml = bd ? `
    <section class="panel sprint-panel">
      <div class="panel-header">
        <div>
          <h2 class="panel-title">Tiến độ Sprint (Burn-down)</h2>
          <p class="panel-subtitle">${esc(bd.sprintName)} · ${esc(bd.startDate)} → ${esc(bd.endDate)}</p>
        </div>
        <div class="sprint-meta"><span class="meta-dot"></span> <button class="text-link" data-view="reports">Báo cáo đầy đủ <i class="bi bi-arrow-up-right"></i></button></div>
      </div>
      <div class="sprint-body">
        <div class="chart-area">${renderBurndownSvg(bd)}</div>
        <div class="sprint-summary">
          <div class="summary-item"><small>Hoàn tất</small><strong>${done} <span class="summary-note">/ ${total} việc (${pct}%)</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:${pct}%"></div></div></div>
          <div class="summary-item"><small>Story Points</small><strong>${completedPts} <span class="summary-note">/ ${committedPts} điểm</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:${ptsPct}%"></div></div></div>
        </div>
      </div>
    </section>` : `
    <section class="panel sprint-panel">
      <div class="panel-header">
        <div>
          <h2 class="panel-title">Tiến độ &amp; Hàng chờ PM duyệt</h2>
          <p class="panel-subtitle">${total ? `Đã hoàn thành ${done}/${total} công việc (${pct}%)` : "Tạo công việc đầu tiên để bắt đầu theo dõi trên Bảng công việc"}</p>
        </div>
        <button class="text-link" data-view="board">Mở Bảng công việc <i class="bi bi-arrow-up-right"></i></button>
      </div>
      <div class="px-3 pb-3">
        <div class="overview-status-bar">
          <div class="overview-status-seg todo" style="width:${(todoCount / safeTotal) * 100}%" title="Cần làm: ${todoCount}"></div>
          <div class="overview-status-seg progress" style="width:${(inProgress / safeTotal) * 100}%" title="Đang làm: ${inProgress}"></div>
          <div class="overview-status-seg review" style="width:${(inReview / safeTotal) * 100}%" title="Chờ PM duyệt: ${inReview}"></div>
          <div class="overview-status-seg done" style="width:${(done / safeTotal) * 100}%" title="Hoàn tất: ${done}"></div>
        </div>
        <div class="d-flex flex-wrap gap-3 small text-muted mb-3">
          <span><i class="bi bi-circle-fill me-1" style="color:#a5a8b8;font-size:8px"></i>Cần làm: <strong>${todoCount}</strong></span>
          <span><i class="bi bi-circle-fill me-1" style="color:#5599ec;font-size:8px"></i>Đang làm: <strong>${inProgress}</strong></span>
          <span><i class="bi bi-circle-fill me-1" style="color:#f1a355;font-size:8px"></i>Chờ duyệt: <strong>${inReview}</strong></span>
          <span><i class="bi bi-circle-fill me-1" style="color:#30b891;font-size:8px"></i>Hoàn tất: <strong>${done}</strong></span>
        </div>
        ${reviewTasks.length ? `
          <div class="small fw-bold text-muted mb-2"><i class="bi bi-eye me-1 text-warning"></i>Đang chờ PM duyệt (${reviewTasks.length})</div>
          <div class="d-grid gap-2">
            ${reviewTasks.slice(0, 4).map(rt => `
              <div class="d-flex align-items-center justify-content-between gap-2 p-2 rounded border bg-light small clickable-row" data-open-task="${esc(rt.id)}">
                <div class="text-truncate"><strong>${esc(rt.taskCode)}</strong> · ${esc(rt.title)} <span class="text-muted">(${esc(rt.assignee?.fullName || "Chưa gán")})</span></div>
                ${isPmOrAbove() && !isProjectArchived() ? `<div class="d-flex gap-1 flex-shrink-0">
                  <button type="button" class="btn btn-sm btn-success py-0 px-2" data-approve-task="${esc(rt.id)}" data-rv="${esc(rt.rowVersion)}"><i class="bi bi-check2 me-1"></i>Duyệt</button>
                  <button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-open-reject="${esc(rt.id)}" data-rv="${esc(rt.rowVersion)}">Từ chối</button>
                </div>` : `<span class="status-pill InReview">Chờ duyệt</span>`}
              </div>`).join("")}
          </div>` : `<div class="small text-muted py-2">Hiện không có công việc nào đang chờ duyệt.</div>`}
      </div>
    </section>`;

  const projectSection = `<section class="projects-section">
      <div class="panel-header px-0 pt-3 pb-3">
        <h2 class="panel-title">Dự án của bạn</h2>
        <button class="text-link" id="overview-new-project">+ Tạo dự án</button>
      </div>
      <div class="project-grid">
        ${state.projects.map((p, i) => {
          const bgs = ["violet-bg", "blue-bg", "orange-bg"];
          const doneT = p.id === prj.id ? done : (p.activeSprint?.doneTasks || 0);
          const totT = p.id === prj.id ? total : (p.activeSprint?.totalTasks || p.taskCount || 0);
          const pPct = totT ? Math.round((doneT / totT) * 100) : 0;
          return `<article class="project-card clickable-row" data-select-project="${esc(p.id)}">
            <div class="project-card-top">
              <div class="project-card-name"><span class="project-card-icon ${bgs[i % bgs.length]}"><i class="bi bi-kanban"></i></span>${esc(p.name)}</div>
              <span class="status-pill ${esc(p.status)}">${esc(p.projectKey)}</span>
            </div>
            <div class="project-progress-label"><span>${p.activeSprint ? esc(p.activeSprint.name) : `${p.taskCount} công việc`}</span><strong>${pPct}%</strong></div>
            <div class="progress"><div class="progress-bar" style="width:${pPct}%"></div></div>
            <div class="project-card-footer">
              <span><i class="bi bi-people"></i> ${p.memberCount} thành viên</span>
              <span><i class="bi bi-check2-square"></i> ${p.taskCount} việc</span>
              <span>${esc(roleLabels[p.currentUserRole] || p.currentUserRole)}</span>
            </div>
          </article>`;
        }).join("")}
      </div>
    </section>`;

  return `${pageHeading(today, `Xin chào, ${esc(firstName)} <span class='wave'>✦</span>`, `${esc(prj.name)} · ${esc(roleLabels[currentProjectRole()] || currentProjectRole())}`, `<button class="btn btn-light" data-view="board"><i class="bi bi-kanban me-1"></i>Bảng công việc</button>${createTaskButton()}`)}
    ${projectSection}
    <details class="workspace-details" data-workspace-details="overview">
      <summary>Tiến độ và hoạt động <span>${openCount} việc đang mở · ${inReview} chờ duyệt</span></summary>
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Công việc đang mở</span><span class="stat-icon violet"><i class="bi bi-check2-square"></i></span></div><div class="stat-value">${openCount}<span class="stat-change">/ ${total} tổng</span></div><div class="stat-foot">${ov?.overdueTasks || 0} công việc quá hạn</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đang thực hiện</span><span class="stat-icon blue"><i class="bi bi-arrow-repeat"></i></span></div><div class="stat-value">${inProgress}</div><div class="stat-foot">Trên Bảng công việc</div></article>
      <article class="stat-card"><div class="stat-top"><span>Chờ PM duyệt</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">${inReview}<span class="stat-change" style="color:#e99a57">Chờ duyệt</span></div><div class="stat-foot">Cần PM kiểm tra nội dung</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đã hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${done}<span class="stat-change">${pct}%</span></div><div class="stat-foot">Đã được PM duyệt Done</div></article>
    </div>
    <div class="dashboard-grid">
      ${progressPanelHtml}
      <section class="panel activity-panel">
        <div class="panel-header"><div><h2 class="panel-title">Hoạt động gần đây</h2><p class="panel-subtitle">Cập nhật tự động</p></div></div>
        <div class="activity-list">
          ${state.activities.length ? state.activities.map(a => `
            <div class="activity-item">
              <span class="activity-avatar initial">${esc(initials(a.actor?.fullName || "SY"))}</span>
              <div class="activity-copy">
                <strong>${esc(a.actor?.fullName || "Hệ thống")}</strong> ${esc(formatActivityLabel(a.actionType))} ${a.taskCode ? `<strong>${esc(a.taskCode)}</strong>` : ""}
                <time>${formatDateTime(a.createdAt)}</time>
              </div>
            </div>`).join("") : `<div class="p-3 text-muted small">Chưa có hoạt động nào.</div>`}
        </div>
      </section>
    </div>
    ${renderMlRiskPanel()}
    </details>`;
}

export function formatActivityLabel(action) {
  const map = {
    TASK_CREATED: "đã tạo công việc",
    TASK_UPDATED: "đã cập nhật",
    TASK_MOVED: "đã di chuyển",
    TASK_SUBMITTED_REVIEW: "đã nộp duyệt (In Review)",
    TASK_APPROVED: "đã phê duyệt hoàn thành (Done)",
    TASK_REJECTED: "đã từ chối yêu cầu sửa lại",
    TASK_REOPENED: "đã mở lại công việc",
    TASK_DELETED: "đã xóa công việc",
    TASK_ASSIGNEE_CHANGED: "đã đổi người phụ trách",
    TASK_CARRIED_OVER: "đã chuyển tiếp Sprint",
    TIMELOG_RECORDED: "đã ghi nhận giờ làm",
    COMMENT_ADDED: "đã bình luận tại",
    ATTACHMENT_UPLOADED: "đã tải tệp đính kèm lên",
    SPRINT_STARTED: "đã bắt đầu Sprint",
    SPRINT_COMPLETED: "đã hoàn tất Sprint",
    PROJECT_CREATED: "đã khởi tạo dự án",
    PROJECT_ARCHIVED: "đã lưu trữ dự án"
  };
  return map[action] || action;
}

