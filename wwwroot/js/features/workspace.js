import { api, currentProject, currentProjectRole, currentWorkspace, esc, formatClock, formatDateTime, handleError, modals, roleLabels, rt, setProjectRiskState, showToast, state, timers } from "../core/state.js";
import { loadAdminData } from "../admin/admin-portal.js";
import { refreshOpenTaskDetail } from "../modals/task-detail.js";
import { render } from "../core/router.js";

export async function loadWorkspaces() {
  const res = await api.get("/workspaces");
  state.workspaces = res.data || [];

  const select = document.getElementById("workspace-select");
  if (state.workspaces.length === 0) {
    select.innerHTML = `<option value="">Chưa có Team</option><option value="__create_new__">+ Tạo Team mới...</option>`;
    state.activeWorkspaceId = null;
    state.projects = [];
    state.activeProjectId = null;
    document.getElementById("breadcrumb-workspace").textContent = "Aligno";
    document.getElementById("breadcrumb-project").textContent = "Chưa có dự án";
    renderSidebarProjects();
    updateRoleCard();
    return;
  }

  if (!state.activeWorkspaceId || !state.workspaces.some(w => w.id === state.activeWorkspaceId)) {
    state.activeWorkspaceId = state.workspaces[0].id;
  }

  select.innerHTML = state.workspaces
    .map(w => `<option value="${esc(w.id)}" ${w.id === state.activeWorkspaceId ? "selected" : ""}>${esc(w.name)}</option>`)
    .join("") + `<option value="__create_new__">+ Tạo Team mới...</option>`;

  document.getElementById("breadcrumb-workspace").textContent = currentWorkspace()?.name || "Aligno";
  await loadProjects(state.activeWorkspaceId);
}

export async function loadProjects(workspaceId) {
  if (!workspaceId) {
    state.projects = [];
    state.activeProjectId = null;
    renderSidebarProjects();
    return;
  }

  const res = await api.get(`/workspaces/${workspaceId}/projects`);
  state.projects = res.data || [];

  if (!state.activeProjectId || !state.projects.some(p => p.id === state.activeProjectId)) {
    state.activeProjectId = state.projects[0]?.id || null;
  }

  renderSidebarProjects();
  if (state.activeProjectId) {
    await selectProject(state.activeProjectId, false);
  } else {
    document.getElementById("breadcrumb-project").textContent = "Chưa có dự án";
    updateRoleCard();
  }
}

export async function selectProject(projectId, shouldRender = true) {
  state.activeProjectId = projectId;
  renderSidebarProjects();
  const prj = currentProject();
  document.getElementById("breadcrumb-project").textContent = prj ? `${prj.name} (${prj.projectKey})` : "—";
  updateRoleCard();

  if (projectId) {
    rt.joinProject(projectId);
    const [membersRes, sprintsRes, labelsRes, colsRes] = await Promise.all([
      api.get(`/projects/${projectId}/members`),
      api.get(`/projects/${projectId}/sprints`),
      api.get(`/projects/${projectId}/labels`),
      api.get(`/projects/${projectId}/columns`)
    ]);
    state.projectMembers = membersRes.data || [];
    state.sprints = sprintsRes.data || [];
    state.projectLabels = labelsRes.data || [];
    state.projectColumns = colsRes.data || [];
  }

  if (shouldRender) {
    await loadCurrentViewData();
    render();
  }
}

export function updateRoleCard() {
  const ws = currentWorkspace();
  const prj = currentProject();
  const badge = document.getElementById("current-role-badge");
  const hint = document.getElementById("role-hint-text");
  if (state.user?.systemRole === "SystemAdmin" && !prj) {
    badge.textContent = "System Admin";
    if (hint) hint.textContent = "Quản trị toàn hệ thống, khóa/mở tài khoản và xem Audit Log.";
    return;
  }
  if (!ws) {
    badge.textContent = "Tài khoản mới";
    if (hint) hint.textContent = "Tạo Team mới hoặc nhập mã lời mời để bắt đầu làm việc nhóm.";
    return;
  }
  if (!prj) {
    badge.textContent = `Team ${ws.currentUserRole}`;
    if (hint) hint.textContent = "Tạo dự án đầu tiên trong Team hoặc mời thêm đồng đội tham gia.";
    return;
  }
  const role = currentProjectRole();
  badge.textContent = roleLabels[role] || role;
  if (!hint) return;
  if (prj.status === "Archived") {
    hint.textContent = "Dự án đang lưu trữ (Archived) — chế độ Chỉ đọc (BR-14).";
  } else if (role === "ProjectManager") {
    hint.textContent = "Quyền PM: Quản lý Kanban và Duyệt/Từ chối công việc Chờ duyệt.";
  } else if (role === "TeamMember") {
    hint.textContent = "Quyền Member: Thực thi & đánh dấu hoàn thành chờ PM duyệt.";
  } else {
    hint.textContent = "Quyền Viewer: Xem tiến độ, báo cáo và bình luận góp ý.";
  }
}

export function renderSidebarProjects() {
  const container = document.getElementById("sidebar-projects");
  const dots = ["dot-violet", "dot-blue", "dot-orange"];
  if (!state.projects.length) {
    container.innerHTML = `<div class="px-2 py-2 small text-muted">Chưa có dự án</div>`;
    return;
  }
  container.innerHTML = state.projects.map((p, idx) => `
    <button class="project-link ${p.id === state.activeProjectId ? "active" : ""}" data-select-project="${esc(p.id)}">
      <span class="project-dot ${dots[idx % dots.length]}"></span>
      <span class="text-truncate">${esc(p.name)}</span>
      <span class="project-menu">${esc(p.projectKey)}</span>
    </button>`).join("");
}

export async function loadMyTasksCount() {
  if (!state.activeWorkspaceId) {
    state.myTasks = [];
    document.getElementById("my-task-count").textContent = "0";
    return;
  }
  try {
    const wsParam = `workspaceId=${encodeURIComponent(state.activeWorkspaceId)}`;
    const res = await api.get(`/me/tasks?${wsParam}&page=1&pageSize=100`);
    state.myTasks = res.data || [];
    const openCount = state.myTasks.filter(t => t.status !== "Done" && t.status !== "Cancelled").length;
    document.getElementById("my-task-count").textContent = openCount;
  } catch {
    // ignore
  }
}

// --- Notifications & Interactive Pending Invitations ---
export async function loadNotifications() {
  try {
    const [notifRes, invRes] = await Promise.all([
      api.get("/notifications?page=1&pageSize=20"),
      api.get("/invitations/me").catch(() => ({ data: [] }))
    ]);
    state.notifications = notifRes.data || { unreadCount: 0, items: [] };
    state.myPendingInvitations = invRes.data || [];
    renderNotificationsChrome();
  } catch {
    // ignore
  }
}

export function renderNotificationsChrome() {
  const pendingInvs = state.myPendingInvitations || [];
  const unreadNotifs = state.notifications.unreadCount || 0;
  const badgeTotal = Math.max(unreadNotifs, pendingInvs.length);
  document.getElementById("notif-dot").classList.toggle("d-none", badgeTotal <= 0);
  document.getElementById("notif-unread-badge").textContent = badgeTotal;
  const list = document.getElementById("notif-list");
  const items = state.notifications.items || [];

  const inviteSectionHtml = pendingInvs.length ? `
    <div class="notif-invite-section">
      <div class="notif-invite-heading"><i class="bi bi-envelope-paper-heart me-1"></i>Lời mời đang chờ (${pendingInvs.length})</div>
      ${pendingInvs.map(inv => `
        <div class="notif-invite-card">
          <div><strong>${esc(inv.workspaceName)}</strong>${inv.projectName ? ` · ${esc(inv.projectName)}` : ""}</div>
          <div class="text-muted" style="font-size:11px">Từ ${esc(inv.invitedByName)} · Vai trò: ${esc(inv.projectRole ? (roleLabels[inv.projectRole] || inv.projectRole) : inv.workspaceRole)}</div>
          <div class="notif-invite-actions">
            <button type="button" class="btn btn-sm btn-success py-0 px-2 flex-fill" data-accept-invite-id="${esc(inv.id)}"><i class="bi bi-check2 me-1"></i>Chấp nhận</button>
            <button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-decline-invite-id="${esc(inv.id)}">Từ chối</button>
          </div>
        </div>`).join("")}
    </div>` : "";

  if (!items.length && !pendingInvs.length) {
    list.innerHTML = `<div class="p-3 text-center text-muted small">Chưa có thông báo mới.</div>`;
    return;
  }

  const notifHtml = items.map(n => `
    <div class="notif-item ${n.isRead ? "" : "unread"} ${n.eventType === "SystemAnnouncement" ? "system-announcement" : ""}" data-notif-id="${esc(n.id)}" data-notif-task="${esc(n.taskId || "")}" data-notif-project="${esc(n.projectId || "")}" data-notif-workspace="${esc(n.workspaceId || "")}" data-notif-event="${esc(n.eventType || "")}" data-notif-action="${esc(n.actionUrl || "")}">
      <strong>${n.eventType === "SystemAnnouncement" ? `<i class="bi bi-megaphone-fill text-primary me-1"></i>` : ""}${esc(n.title)}</strong>
      <p>${esc(n.message)}</p>
      <small>${formatDateTime(n.createdAt)}</small>
    </div>`).join("");

  list.innerHTML = inviteSectionHtml + notifHtml;
}

export function openInviteDecisionModal(inv, rawToken = null) {
  const expired = inv.status !== "Pending";
  const acceptAttr = rawToken ? `data-accept-invite="${esc(rawToken)}"` : `data-accept-invite-id="${esc(inv.id)}"`;
  const declineAttr = rawToken ? `data-decline-invite="${esc(rawToken)}"` : `data-decline-invite-id="${esc(inv.id)}"`;
  document.getElementById("invite-decision-content").innerHTML = `
    <div class="modal-header border-bottom">
      <div>
        <span class="eyebrow">LỜI MỜI GIA NHẬP</span>
        <h2 class="modal-title">${esc(inv.workspaceName)}</h2>
      </div>
      <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
    </div>
    <div class="modal-body small">
      <div class="d-grid gap-2 mb-3 p-3 rounded border bg-light">
        <div class="d-flex justify-content-between"><span class="text-muted">Người mời:</span><strong>${esc(inv.invitedByName)}</strong></div>
        <div class="d-flex justify-content-between"><span class="text-muted">Team / Workspace:</span><strong>${esc(inv.workspaceName)}</strong></div>
        <div class="d-flex justify-content-between"><span class="text-muted">Vai trò Team:</span><span>${esc(inv.workspaceRole)}</span></div>
        ${inv.projectName ? `<div class="d-flex justify-content-between"><span class="text-muted">Dự án:</span><strong>${esc(inv.projectName)} (${esc(roleLabels[inv.projectRole] || inv.projectRole)})</strong></div>` : ""}
        <div class="d-flex justify-content-between"><span class="text-muted">Trạng thái:</span><span class="status-pill ${esc(inv.status)}">${esc(inv.status)}</span></div>
      </div>
      ${!expired
        ? `<div class="d-flex gap-2">
             <button type="button" class="btn btn-success flex-fill" ${acceptAttr}><i class="bi bi-check2-circle me-1"></i>Chấp nhận tham gia</button>
             <button type="button" class="btn btn-outline-danger" ${declineAttr}>Từ chối</button>
           </div>`
        : `<div class="alert alert-secondary py-2 px-3 mb-0">Lời mời này đã được xử lý hoặc hết hạn (${esc(inv.status)}).</div>`}
    </div>`;
  modals.inviteDecision.show();
}

// --- Live Work Timer ---
export async function loadActiveTimer() {
  try {
    const res = await api.get("/timers/active");
    setActiveTimerState(res.data || null);
  } catch {
    setActiveTimerState(null);
  }
}

export function setActiveTimerState(timer) {
  state.activeTimer = timer;
  const pill = document.getElementById("topbar-timer");
  stopTimerTick();
  if (!timer) {
    pill.classList.add("d-none");
    return;
  }
  pill.classList.remove("d-none");
  pill.classList.toggle("paused", !!timer.isPaused);
  document.getElementById("timer-task-code").textContent = timer.taskCode;
  document.getElementById("btn-timer-toggle").innerHTML = timer.isPaused
    ? `<i class="bi bi-play-fill"></i>`
    : `<i class="bi bi-pause-fill"></i>`;

  const startedMs = new Date(timer.startedAt).getTime();
  const renderTick = () => {
    const liveExtra = timer.isPaused ? 0 : Math.max(0, Math.floor((Date.now() - startedMs) / 1000));
    document.getElementById("timer-clock").textContent = formatClock((timer.accumulatedSeconds || 0) + liveExtra);
  };
  renderTick();
  if (!timer.isPaused) {
    timers.tickHandle = setInterval(renderTick, 1000);
  }
}

export function stopTimerTick() {
  if (timers.tickHandle) {
    clearInterval(timers.tickHandle);
    timers.tickHandle = null;
  }
}

export async function startWorkTimer(taskId) {
  try {
    const res = await api.post("/timers/start", { taskId, forceSwitch: false });
    setActiveTimerState(res.data);
    showToast(`Đã bắt đầu bấm giờ cho ${res.data.taskCode}.`);
  } catch (err) {
    if (err?.errorCode === "ERR_TIMER_ALREADY_RUNNING") {
      const runningCode = err.details?.taskCode || "công việc khác";
      if (window.confirm(`Bạn đang bấm giờ cho ${runningCode}. Dừng & lưu phiên cũ để chuyển sang công việc này?`)) {
        const res = await api.post("/timers/start", { taskId, forceSwitch: true });
        setActiveTimerState(res.data);
        showToast(`Đã chốt phiên cũ và chuyển đồng hồ sang ${res.data.taskCode}.`);
      }
    } else {
      handleError(err);
    }
  }
}

// --- Load View Data ---
export async function loadCurrentViewData() {
  const pid = state.activeProjectId;
  try {
    if (state.activeView === "overview") {
      if (!pid) return;
      const hasBurndownSprint = state.sprints.some(s => s.status === "Active" || s.status === "Completed");
      const [ov, act, bd, revTasks, riskRes] = await Promise.all([
        api.get(`/projects/${pid}/reports/overview`),
        api.get(`/projects/${pid}/activities?page=1&pageSize=8`),
        hasBurndownSprint ? api.get(`/projects/${pid}/reports/burndown`).catch(() => ({ data: null })) : Promise.resolve({ data: null }),
        api.get(`/projects/${pid}/tasks?status=InReview&page=1&pageSize=8`).catch(() => ({ data: [] })),
        api.get(`/projects/${pid}/ml/risks`).catch(() => ({ data: null }))
      ]);
      state.overviewData = ov.data;
      state.activities = act.data || [];
      state.burndownData = bd.data;
      state.overviewReviewTasks = revTasks.data || [];
      setProjectRiskState(riskRes.data);
    } else if (state.activeView === "board") {
      if (!pid) return;
      const q = state.searchTerm.trim() ? `?search=${encodeURIComponent(state.searchTerm.trim())}` : "";
      const [res, membersRes, riskRes] = await Promise.all([
        api.get(`/projects/${pid}/board${q}`),
        api.get(`/projects/${pid}/members`).catch(() => ({ data: state.projectMembers })),
        api.get(`/projects/${pid}/ml/risks`).catch(() => ({ data: null }))
      ]);
      state.boardData = res.data;
      state.projectMembers = membersRes.data || state.projectMembers;
      setProjectRiskState(riskRes.data);
      updateRoleCard();
    } else if (state.activeView === "backlog") {
      if (!pid) return;
      const res = await api.get(`/projects/${pid}/backlog`);
      state.backlogData = res.data;
    } else if (state.activeView === "my-tasks") {
      if (!state.activeWorkspaceId) {
        state.myTasks = [];
        document.getElementById("my-task-count").textContent = "0";
        return;
      }
      const wsParam = `workspaceId=${encodeURIComponent(state.activeWorkspaceId)}`;
      const q = state.searchTerm.trim() ? `&search=${encodeURIComponent(state.searchTerm.trim())}` : "";
      const res = await api.get(`/me/tasks?${wsParam}&page=1&pageSize=100${q}`);
      state.myTasks = res.data || [];
      document.getElementById("my-task-count").textContent = state.myTasks.filter(t => t.status !== "Done" && t.status !== "Cancelled").length;
    } else if (state.activeView === "reports") {
      if (!pid) return;
      const hasBurndownSprint = state.sprints.some(s => s.status === "Active" || s.status === "Completed");
      const [ov, bd, vel, wl, ts, riskRes] = await Promise.all([
        api.get(`/projects/${pid}/reports/overview`),
        hasBurndownSprint ? api.get(`/projects/${pid}/reports/burndown`).catch(() => ({ data: null })) : Promise.resolve({ data: null }),
        api.get(`/projects/${pid}/reports/velocity`),
        api.get(`/projects/${pid}/reports/workload`),
        api.get(`/projects/${pid}/timesheet`),
        api.get(`/projects/${pid}/ml/risks`).catch(() => ({ data: null }))
      ]);
      state.overviewData = ov.data;
      state.burndownData = bd.data;
      state.velocityData = vel.data;
      state.workloadData = wl.data;
      state.timesheetData = ts.data;
      setProjectRiskState(riskRes.data);
    } else if (state.activeView === "settings") {
      if (!pid) return;
      const [prjRes, membersRes, colsRes, labelsRes, wsMemRes] = await Promise.all([
        api.get(`/projects/${pid}`),
        api.get(`/projects/${pid}/members`),
        api.get(`/projects/${pid}/columns`),
        api.get(`/projects/${pid}/labels`),
        state.activeWorkspaceId ? api.get(`/workspaces/${state.activeWorkspaceId}/members`).catch(() => ({ data: [] })) : Promise.resolve({ data: [] })
      ]);
      const idx = state.projects.findIndex(p => p.id === pid);
      if (idx >= 0 && prjRes.data) state.projects[idx] = prjRes.data;
      state.projectMembers = membersRes.data || [];
      state.projectColumns = colsRes.data || [];
      state.projectLabels = labelsRes.data || [];
      state.workspaceMembers = wsMemRes.data || [];
      updateRoleCard();
    } else if (state.activeView === "admin") {
      await loadAdminData();
    }
  } catch (err) {
    handleError(err);
  }
}

export function scheduleRealtimeRefresh() {
  if (timers.realtimeRefresh) clearTimeout(timers.realtimeRefresh);
  timers.realtimeRefresh = setTimeout(async () => {
    await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
    render();
    if (state.openTaskId) {
      await refreshOpenTaskDetail();
    }
  }, 250);
}

