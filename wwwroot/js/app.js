// Aligno Full-Stack Connected Workspace Application
(() => {
  const api = window.AlignoApi;
  const rt = window.AlignoRealtime;

  const state = {
    user: null,
    workspaces: [],
    activeWorkspaceId: null,
    projects: [],
    activeProjectId: null,
    projectMembers: [],
    projectLabels: [],
    projectColumns: [],
    projectTasks: [],
    workspaceMembers: [],
    sprints: [],
    boardData: null,
    backlogData: null,
    myTasks: [],
    overviewData: null,
    burndownData: null,
    velocityData: null,
    workloadData: null,
    timesheetData: null,
    activities: [],
    overviewReviewTasks: [],
    notifications: { unreadCount: 0, items: [] },
    myPendingInvitations: [],
    activeTimer: null,
    onlineUsers: [],
    activeView: "overview",
    searchTerm: "",
    boardAssigneeFilter: "all",
    boardReviewOnly: false,
    myTasksStatusFilter: "all",
    myTasksProjectFilter: "all",
    highlightTaskId: null,
    openTaskId: null,
    openTaskDetail: null,
    editingTask: false,
    projectRiskData: null,
    projectRiskMap: {},
    taskModalMlSuggestion: null,
    pendingInviteToken: null,
    pendingInviteInfo: null,
    adminData: null,
    adminMlPlaygroundResult: null,
    adminUi: {
      activeTab: "overview",
      users: { search: "", status: "", role: "", page: 1 },
      workspaces: { search: "", status: "all", page: 1 },
      projects: { search: "", workspaceId: "", status: "all", page: 1 },
      announcements: { page: 1 },
      ml: { historyPage: 1 },
      audits: { action: "", from: "", to: "", page: 1 }
    }
  };

  const viewTitles = {
    overview: "Tổng quan",
    "my-tasks": "Việc của tôi",
    board: "Bảng công việc",
    backlog: "Công việc tồn",
    reports: "Báo cáo",
    settings: "Cài đặt dự án",
    admin: "Quản trị hệ thống"
  };

  const statusLabels = {
    Backlog: "Tồn đọng",
    ToDo: "Cần làm",
    InProgress: "Đang thực hiện",
    Blocked: "Bị chặn",
    InReview: "Chờ duyệt",
    Done: "Hoàn tất",
    Cancelled: "Đã hủy"
  };

  const priorityLabels = { Low: "Thấp", Medium: "Trung bình", High: "Cao", Urgent: "Khẩn cấp" };
  const typeLabels = { Story: "Story", Task: "Task", Bug: "Bug" };
  const roleLabels = { ProjectManager: "Project Manager", TeamMember: "Team Member", Viewer: "Viewer" };
  const timeZoneOptions = [
    ["Asia/Ho_Chi_Minh", "Việt Nam (UTC+07:00)"],
    ["Asia/Bangkok", "Bangkok (UTC+07:00)"],
    ["Asia/Singapore", "Singapore (UTC+08:00)"],
    ["Asia/Tokyo", "Tokyo (UTC+09:00)"],
    ["Asia/Seoul", "Seoul (UTC+09:00)"],
    ["Asia/Shanghai", "Thượng Hải (UTC+08:00)"],
    ["Asia/Kolkata", "Ấn Độ (UTC+05:30)"],
    ["Asia/Dubai", "Dubai (UTC+04:00)"],
    ["Australia/Sydney", "Sydney (UTC+10:00/+11:00)"],
    ["Europe/London", "London (UTC/+01:00)"],
    ["Europe/Paris", "Paris (UTC+01:00/+02:00)"],
    ["Europe/Berlin", "Berlin (UTC+01:00/+02:00)"],
    ["America/New_York", "New York (UTC-05:00/-04:00)"],
    ["America/Chicago", "Chicago (UTC-06:00/-05:00)"],
    ["America/Denver", "Denver (UTC-07:00/-06:00)"],
    ["America/Los_Angeles", "Los Angeles (UTC-08:00/-07:00)"],
    ["Pacific/Auckland", "Auckland (UTC+12:00/+13:00)"],
    ["UTC", "UTC (UTC+00:00)"]
  ];

  let toastInstance;
  let modals = {};
  let draggedTask = null;
  let timerTickHandle = null;
  let typingTimeout = null;
  let realtimeRefreshTimer = null;

  // --- Utilities ---
  function esc(val) {
    return String(val ?? "").replace(/[&<>"']/g, ch => ({
      "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
    })[ch]);
  }

  function initials(name) {
    if (!name) return "AL";
    const parts = name.trim().split(/\s+/);
    if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
    return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
  }

  function avatarClass(seed) {
    const classes = ["avatar-user", "avatar-a", "avatar-b", "avatar-c"];
    const str = String(seed || "");
    let hash = 0;
    for (let i = 0; i < str.length; i++) hash = (hash * 31 + str.charCodeAt(i)) | 0;
    return classes[Math.abs(hash) % classes.length];
  }

  function displayTimeZone() {
    const candidate = state.user?.timeZone || "Asia/Ho_Chi_Minh";
    try {
      new Intl.DateTimeFormat("en-US", { timeZone: candidate }).format();
      return candidate;
    } catch {
      return "Asia/Ho_Chi_Minh";
    }
  }

  function dateTimeOptions(options = {}) {
    return { ...options, timeZone: displayTimeZone() };
  }

  function formatDateShort(iso) {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return String(iso);
    return new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ day: "2-digit", month: "2-digit" })).format(d);
  }

  function formatDateTime(iso) {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return String(iso);
    return new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" })).format(d);
  }

  function formatClock(totalSeconds) {
    const s = Math.max(0, Math.floor(totalSeconds));
    const hrs = String(Math.floor(s / 3600)).padStart(2, "0");
    const mins = String(Math.floor((s % 3600) / 60)).padStart(2, "0");
    const secs = String(s % 60).padStart(2, "0");
    return `${hrs}:${mins}:${secs}`;
  }

  function formatMinutes(mins) {
    const m = Number(mins || 0);
    if (m <= 0) return "0p";
    const h = Math.floor(m / 60);
    const r = m % 60;
    return h > 0 ? (r > 0 ? `${h}g ${r}p` : `${h}g`) : `${r}p`;
  }

  function currentProject() {
    return state.projects.find(p => p.id === state.activeProjectId) || null;
  }

  function currentWorkspace() {
    return state.workspaces.find(w => w.id === state.activeWorkspaceId) || null;
  }

  function currentProjectRole() {
    return state.boardData?.currentUserRole || currentProject()?.currentUserRole || "Viewer";
  }

  function isPmOrAbove() {
    return currentProjectRole() === "ProjectManager";
  }

  function isMemberOrAbove() {
    const r = currentProjectRole();
    return r === "ProjectManager" || r === "TeamMember";
  }

  function isProjectArchived() {
    return currentProject()?.status === "Archived";
  }

  function showToast(message, isError = false) {
    const toastEl = document.getElementById("app-toast");
    const iconEl = document.getElementById("toast-icon");
    toastEl.classList.toggle("toast-error", !!isError);
    iconEl.className = isError ? "bi bi-exclamation-triangle-fill me-2" : "bi bi-check-circle-fill me-2";
    document.getElementById("toast-message").textContent = message;
    toastInstance.show();
  }

  function handleError(err) {
    console.error(err);
    showToast(err?.message || "Thao tác thất bại.", true);
  }

  // --- Auth Screen & Session ---
  function setAuthView(view = "login", opts = {}) {
    const isRecovery = view === "forgot" || view === "reset";
    const authHeader = document.querySelector(".auth-header");
    const subtitle = document.getElementById("auth-subtitle");
    const tabs = document.getElementById("auth-tabs");
    const loginForm = document.getElementById("login-form");
    const registerForm = document.getElementById("register-form");
    const forgotSection = document.getElementById("forgot-section");
    const forgotForm = document.getElementById("forgot-form");
    const resetForm = document.getElementById("reset-form");
    const verifyBanner = document.getElementById("auth-verify-banner");
    const loginError = document.getElementById("login-error");

    authHeader?.classList.toggle("is-recovery", isRecovery);
    subtitle?.classList.toggle("d-none", isRecovery);
    tabs?.classList.toggle("d-none", isRecovery);

    if (!isRecovery) {
      document.querySelectorAll("[data-auth-tab]").forEach(b => {
        b.classList.toggle("active", b.dataset.authTab === view);
      });
    }

    loginForm.classList.toggle("d-none", view !== "login");
    registerForm.classList.toggle("d-none", view !== "register");
    forgotSection.classList.toggle("d-none", !isRecovery);
    forgotForm.classList.toggle("d-none", view !== "forgot");
    resetForm.classList.toggle("d-none", view !== "reset");

    if (isRecovery) {
      verifyBanner?.classList.add("d-none");
      loginError?.classList.add("d-none");

      const iconEl = document.getElementById("forgot-step-icon");
      const titleEl = document.getElementById("forgot-step-title");
      const descEl = document.getElementById("forgot-step-desc");

      if (view === "forgot") {
        if (iconEl) iconEl.className = "bi bi-key";
        if (titleEl) titleEl.textContent = "Quên mật khẩu?";
        if (descEl) descEl.textContent = "Nhập email đã đăng ký, chúng tôi sẽ gửi mã đặt lại mật khẩu cho bạn.";

        const forgotEmailEl = document.getElementById("forgot-email");
        const fallbackEmail = opts.email || document.getElementById("login-email")?.value.trim() || "";
        if (forgotEmailEl && (!forgotEmailEl.value.trim() || opts.email)) {
          forgotEmailEl.value = fallbackEmail;
        }
        if (!opts.keepFeedback) {
          document.getElementById("forgot-feedback")?.classList.add("d-none");
        }
        if (!document.getElementById("auth-screen").classList.contains("d-none")) {
          forgotEmailEl?.focus();
        }
      } else {
        if (iconEl) iconEl.className = "bi bi-shield-lock";
        if (titleEl) titleEl.textContent = "Đặt lại mật khẩu mới";
        if (descEl) descEl.textContent = "Nhập mã đặt lại đã nhận từ email và thiết lập mật khẩu mới cho tài khoản của bạn.";

        const tokenEl = document.getElementById("reset-token");
        const newPwdEl = document.getElementById("reset-new-password");
        const confirmPwdEl = document.getElementById("reset-confirm-password");
        const resetFb = document.getElementById("reset-feedback");

        if (opts.token !== undefined && tokenEl) {
          tokenEl.value = opts.token;
        }
        if (newPwdEl) newPwdEl.value = "";
        if (confirmPwdEl) confirmPwdEl.value = "";

        if (resetFb) {
          if (opts.infoHtml) {
            resetFb.className = "alert alert-info py-2 px-3 small";
            resetFb.innerHTML = opts.infoHtml;
            resetFb.classList.remove("d-none");
          } else {
            resetFb.classList.add("d-none");
          }
        }

        if (!document.getElementById("auth-screen").classList.contains("d-none")) {
          (tokenEl?.value.trim() ? newPwdEl : tokenEl)?.focus();
        }
      }
      return;
    }

    if (view === "login") {
      if (opts.email) {
        document.getElementById("login-email").value = opts.email;
      }
      if (opts.clearPassword) {
        document.getElementById("login-password").value = "";
      }
      if (verifyBanner) {
        if (opts.successMessage) {
          verifyBanner.textContent = opts.successMessage;
          verifyBanner.classList.remove("d-none");
        } else if (opts.clearSuccessBanner) {
          verifyBanner.classList.add("d-none");
        }
      }
      if (opts.focusPassword && !document.getElementById("auth-screen").classList.contains("d-none")) {
        document.getElementById("login-password")?.focus();
      }
    }
  }

  function showAuthScreen(message = null, initialView = "login", viewOpts = {}) {
    rt.stop();
    stopTimerTick();
    document.getElementById("app-shell").classList.add("d-none");
    document.getElementById("auth-screen").classList.remove("d-none");
    setAuthView(initialView, { clearSuccessBanner: !viewOpts.successMessage, ...viewOpts });
    const errEl = document.getElementById("login-error");
    if (message && initialView === "login") {
      errEl.textContent = message;
      errEl.classList.remove("d-none");
    } else {
      errEl.classList.add("d-none");
    }
  }

  function showAppShell() {
    document.getElementById("auth-screen").classList.add("d-none");
    document.getElementById("app-shell").classList.remove("d-none");
  }

  async function loginWithCredentials(email, password) {
    const res = await api.post("/auth/login", { email, password, deviceInfo: navigator.userAgent.slice(0, 120) }, { auth: false });
    api.setTokens({
      accessToken: res.data.accessToken,
      accessTokenExpiresAt: res.data.accessTokenExpiresAt,
      refreshToken: res.data.refreshToken,
      refreshTokenExpiresAt: res.data.refreshTokenExpiresAt,
      user: res.data.user
    });
    await bootstrapSession();
  }

  async function logout() {
    try {
      const tokens = api.getTokens();
      if (tokens?.accessToken) {
        await api.post("/auth/logout", { refreshToken: tokens.refreshToken || null });
      }
    } catch {
      // ignore logout error
    }
    api.clearSession();
    state.user = null;
    state.workspaces = [];
    state.projects = [];
    state.activeWorkspaceId = null;
    state.activeProjectId = null;
    state.activeView = "overview";
    state.overviewData = null;
    state.boardData = null;
    state.backlogData = null;
    state.activities = [];
    state.burndownData = null;
    state.velocityData = null;
    state.workloadData = null;
    state.timesheetData = null;
    state.projectMembers = [];
    state.sprints = [];
    state.projectLabels = [];
    state.projectColumns = [];
    state.workspaceMembers = [];
    state.projectTasks = [];
    state.onlineUsers = [];
    state.openTaskId = null;
    state.openTaskDetail = null;
    state.notifications = { unreadCount: 0, items: [] };
    state.myPendingInvitations = [];
    state.myTasks = [];
    state.overviewReviewTasks = [];
    state.boardAssigneeFilter = "all";
    state.boardReviewOnly = false;
    state.myTasksStatusFilter = "all";
    state.myTasksProjectFilter = "all";
    state.highlightTaskId = null;
    state.projectRiskData = null;
    state.projectRiskMap = {};
    state.taskModalMlSuggestion = null;
    state.adminData = null;
    state.adminMlPlaygroundResult = null;
    state.adminUi = {
      activeTab: "overview",
      users: { search: "", status: "", role: "", page: 1 },
      workspaces: { search: "", status: "all", page: 1 },
      projects: { search: "", workspaceId: "", status: "all", page: 1 },
      announcements: { page: 1 },
      ml: { historyPage: 1 },
      audits: { action: "", from: "", to: "", page: 1 }
    };
    document.getElementById("app-shell").classList.remove("admin-portal-mode");
    document.getElementById("view-content").innerHTML = "";
    document.getElementById("workspace-select").innerHTML = `<option value="">Đang tải...</option>`;
    document.getElementById("sidebar-projects").innerHTML = "";
    document.getElementById("breadcrumb-workspace").textContent = "Aligno";
    document.getElementById("breadcrumb-project").textContent = "—";
    document.getElementById("my-task-count").textContent = "0";
    document.getElementById("notif-dot").classList.add("d-none");
    document.getElementById("notif-unread-badge").textContent = "0";
    document.getElementById("notif-list").innerHTML = "";
    showAuthScreen();
  }

  // --- Data Bootstrap ---
  async function bootstrapSession() {
    try {
      const meRes = await api.get("/users/me");
      state.user = meRes.data;
      const isSysAdmin = state.user.systemRole === "SystemAdmin";
      document.getElementById("view-content").innerHTML = `<div class="p-5 text-center text-muted small">${isSysAdmin ? "Đang tải Cổng Quản trị Hệ thống..." : "Đang tải không gian làm việc..."}</div>`;
      showAppShell();
      updateUserChrome();

      rt.start().then(() => updateRealtimeBadge(true)).catch(() => updateRealtimeBadge(false));

      if (isSysAdmin) {
        state.activeView = "admin";
        state.adminUi.activeTab = "overview";
        document.getElementById("current-role-badge").textContent = "System Admin";
        await loadAdminData();
        render();
        return;
      }

      await loadWorkspaces();
      await Promise.all([loadActiveTimer(), loadNotifications(), loadMyTasksCount()]);
      await loadCurrentViewData();
      render();
    } catch (err) {
      if (err?.status === 401 || err?.status === 403) {
        api.clearSession();
        showAuthScreen(err.message);
      } else {
        showAuthScreen("Không thể kết nối tới máy chủ Backend Aligno.");
      }
    }
  }

  function updateUserChrome() {
    const u = state.user;
    if (!u) return;
    const isSysAdmin = u.systemRole === "SystemAdmin";
    const ini = initials(u.fullName);
    document.getElementById("app-shell").classList.toggle("admin-portal-mode", isSysAdmin);
    document.getElementById("sidebar-avatar").textContent = ini;
    document.getElementById("topbar-avatar-btn").textContent = ini;
    document.getElementById("sidebar-user-name").textContent = u.fullName;
    document.getElementById("sidebar-user-title").textContent = isSysAdmin ? "System Administrator" : (u.jobTitle || u.email);
  }

  function updateRealtimeBadge(online) {
    const el = document.getElementById("realtime-status");
    if (!el) return;
    el.classList.toggle("offline", !online);
    el.innerHTML = online ? `<i class="bi bi-broadcast"></i> Live` : `<i class="bi bi-wifi-off"></i> Offline`;
  }

  async function loadWorkspaces() {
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

  async function loadProjects(workspaceId) {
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

  async function selectProject(projectId, shouldRender = true) {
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

  function updateRoleCard() {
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

  function renderSidebarProjects() {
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

  async function loadMyTasksCount() {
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
  async function loadNotifications() {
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

  function renderNotificationsChrome() {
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

  function openInviteDecisionModal(inv, rawToken = null) {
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
  async function loadActiveTimer() {
    try {
      const res = await api.get("/timers/active");
      setActiveTimerState(res.data || null);
    } catch {
      setActiveTimerState(null);
    }
  }

  function setActiveTimerState(timer) {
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
      timerTickHandle = setInterval(renderTick, 1000);
    }
  }

  function stopTimerTick() {
    if (timerTickHandle) {
      clearInterval(timerTickHandle);
      timerTickHandle = null;
    }
  }

  async function startWorkTimer(taskId) {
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
  async function loadCurrentViewData() {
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

  function scheduleRealtimeRefresh() {
    if (realtimeRefreshTimer) clearTimeout(realtimeRefreshTimer);
    realtimeRefreshTimer = setTimeout(async () => {
      await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
      render();
      if (state.openTaskId) {
        await refreshOpenTaskDetail();
      }
    }, 250);
  }

  // --- SVG Burn-down Renderer ---
  function renderBurndownSvg(bd) {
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
  function pageHeading(eyebrow, title, description, actions = "") {
    return `<div class="page-heading"><div><div class="eyebrow">${eyebrow}</div><h1>${title}</h1><p>${description}</p></div><div class="heading-actions">${actions}</div></div>`;
  }

  function createTaskButton() {
    if (!state.activeProjectId || !isMemberOrAbove() || isProjectArchived()) return "";
    return `<button class="btn btn-primary" data-create-task><i class="bi bi-plus-lg me-1"></i>Tạo công việc</button>`;
  }

  function renderEmptyProjectPrompt() {
    const ws = currentWorkspace();
    if (!ws) {
      const inv = state.pendingInviteInfo;
      return `
        <div class="report-grid">
          <section class="panel p-4">
            <div class="d-flex align-items-center gap-2 mb-2">
              <span class="stat-icon violet"><i class="bi bi-people-fill"></i></span>
              <div>
                <h3 class="panel-title mb-0">Tạo Team / Workspace mới</h3>
                <p class="panel-subtitle mb-0">Bạn sẽ là Chủ sở hữu (Workspace Owner) và có thể mời thành viên, tạo dự án.</p>
              </div>
            </div>
            <form id="onboarding-create-ws-form" class="mt-3 d-grid gap-3">
              <div>
                <label class="form-label" for="onb-ws-name">Tên Team / Không gian làm việc</label>
                <input class="form-control" id="onb-ws-name" maxlength="150" placeholder="VD: Nhóm Đồ Án Web, Studio A..." required>
              </div>
              <div>
                <label class="form-label" for="onb-ws-desc">Mô tả ngắn (tùy chọn)</label>
                <textarea class="form-control" id="onb-ws-desc" rows="2" placeholder="Mục tiêu hoặc lĩnh vực hoạt động của nhóm..."></textarea>
              </div>
              <button type="submit" class="btn btn-primary">Tạo Team &amp; Bắt đầu <i class="bi bi-arrow-right ms-1"></i></button>
            </form>
          </section>

          <section class="panel p-4">
            <div class="d-flex align-items-center gap-2 mb-2">
              <span class="stat-icon blue"><i class="bi bi-envelope-open-fill"></i></span>
              <div>
                <h3 class="panel-title mb-0">Tham gia Team qua lời mời</h3>
                <p class="panel-subtitle mb-0">Nhập mã lời mời (Token) được đồng đội gửi cho bạn.</p>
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
              </div>` : (!inv ? `<div class="small text-muted">Hoặc mở trực tiếp đường dẫn lời mời <code>/app/?invite=...</code> do chủ nhóm gửi.</div>` : "")}
            </div>
          </section>
        </div>`;
    }

    const canCreatePrj = ws.currentUserRole === "Owner" || ws.currentUserRole === "Admin";
    return `<div class="panel p-5 text-center">
      <h3 class="mb-2">Team "${esc(ws.name)}" chưa có dự án nào</h3>
      <p class="text-muted mb-3">${canCreatePrj
        ? "Hãy tạo dự án đầu tiên để thiết lập Product Backlog, Sprint và bảng Kanban, hoặc mời thêm thành viên vào Team."
        : "Hãy chờ Workspace Owner / Admin tạo dự án và phân quyền cho bạn."}</p>
      <div class="d-flex justify-content-center gap-2 flex-wrap">
        ${canCreatePrj ? `<button class="btn btn-primary" id="empty-create-project"><i class="bi bi-plus-lg me-1"></i>Tạo dự án đầu tiên</button>` : ""}
        <button class="btn btn-light" id="empty-manage-team"><i class="bi bi-people me-1"></i>Thành viên &amp; Lời mời</button>
        <button class="btn btn-light" id="empty-create-team"><i class="bi bi-plus-circle me-1"></i>Tạo Team mới</button>
      </div>
    </div>`;
  }

  function renderInvitePreviewCard(inv, token) {
    const expired = inv.status !== "Pending";
    const acceptAttr = token ? `data-accept-invite="${esc(token)}"` : `data-accept-invite-id="${esc(inv.id)}"`;
    const declineAttr = token ? `data-decline-invite="${esc(token)}"` : `data-decline-invite-id="${esc(inv.id)}"`;
    return `<div class="p-3 rounded border bg-light small">
      <div class="d-flex justify-content-between align-items-center mb-2">
        <strong>Lời mời gia nhập: ${esc(inv.workspaceName)}</strong>
        <span class="status-pill ${esc(inv.status)}">${esc(inv.status)}</span>
      </div>
      <div class="text-muted mb-1">Người mời: <strong>${esc(inv.invitedByName)}</strong> · Email được mời: <code>${esc(inv.email)}</code></div>
      <div class="text-muted mb-2">Vai trò Team: <strong>${esc(inv.workspaceRole)}</strong>${inv.projectName ? ` · Dự án: <strong>${esc(inv.projectName)}</strong> (${esc(roleLabels[inv.projectRole] || inv.projectRole)})` : ""}</div>
      ${!expired ? `<div class="d-flex gap-2">
        <button type="button" class="btn btn-sm btn-success" ${acceptAttr}><i class="bi bi-check2 me-1"></i>Chấp nhận tham gia</button>
        <button type="button" class="btn btn-sm btn-outline-danger" ${declineAttr}>Từ chối</button>
      </div>` : `<div class="text-danger">Lời mời này không còn hiệu lực (${esc(inv.status)}).</div>`}
    </div>`;
  }

  function setProjectRiskState(data) {
    state.projectRiskData = data || null;
    const map = {};
    (data?.tasks || []).forEach(item => { map[item.taskId] = item; });
    state.projectRiskMap = map;
  }

  function renderMlRiskPanel() {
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

  function renderOverview() {
    const prj = currentProject();
    const today = new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ weekday: "long", day: "numeric", month: "long", year: "numeric" })).format(new Date()).toUpperCase();
    const firstName = (state.user?.fullName || "bạn").split(" ").slice(-1)[0];

    if (!prj) {
      return `${pageHeading(today, `Xin chào, ${esc(firstName)} <span class='wave'>✦</span>`, "Bắt đầu bằng việc tạo không gian làm việc và dự án đầu tiên.")}${renderEmptyProjectPrompt()}`;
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

    return `${pageHeading(today, `Xin chào, ${esc(firstName)} <span class='wave'>✦</span>`, `Dự án đang chọn: <strong>${esc(prj.name)} (${esc(prj.projectKey)})</strong> · Vai trò của bạn: <span class="badge-role">${esc(roleLabels[currentProjectRole()] || currentProjectRole())}</span>`, `<button class="btn btn-light" data-view="board"><i class="bi bi-kanban me-1"></i>Bảng công việc</button>${createTaskButton()}`)}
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
      <section class="projects-section">
        <div class="panel-header px-0 pt-3 pb-3">
          <div><h2 class="panel-title">Dự án trong ${esc(currentWorkspace()?.name || "Workspace")}</h2><p class="panel-subtitle">Nhấn vào dự án để mở nhanh Bảng công việc</p></div>
          <button class="text-link" id="overview-new-project">+ Tạo dự án mới</button>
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
  }

  function formatActivityLabel(action) {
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

  function renderBoard() {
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
      sprint ? `${esc(sprint.name)} · ${allTasks.length} công việc trên bảng.` : `${allTasks.length} công việc đang theo dõi · Kéo thả hoặc bấm nút để cập nhật trạng thái.`,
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
      <div class="d-flex align-items-center gap-2">
        <div class="board-members" title="Thành viên đang trực tuyến">${presenceMarkup}</div>
        ${isPm && sprint && !archived ? `<button class="btn btn-sm btn-light" data-open-complete-sprint="${esc(sprint.id)}"><i class="bi bi-flag-fill me-1"></i>Đóng Sprint</button>` : ""}
      </div>
    </div>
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
    </div>`;
  }

  function renderBoardCard(t, colCat, archived, isPm, isMember, inProgressColId) {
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

  function renderBacklog() {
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

  function renderMyTasks() {
    const ws = currentWorkspace();
    if (!ws) return renderEmptyProjectPrompt();
    const list = (state.myTasks || []).filter(t => t.workspaceId === ws.id);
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

    return `${pageHeading(esc(ws.name.toUpperCase()), "Việc của tôi", `Các công việc được giao cho bạn trong Workspace <strong>${esc(ws.name)}</strong> · Liên kết đồng bộ với Bảng công việc.`, `<button class="btn btn-light" data-view="board"><i class="bi bi-kanban me-1"></i>Bảng công việc</button>${createTaskButton()}`)}
      <div class="stats-grid">
        <article class="stat-card"><div class="stat-top"><span>Cần xử lý</span><span class="stat-icon violet"><i class="bi bi-person-check"></i></span></div><div class="stat-value">${open.length - review.length}</div><div class="stat-foot">Cần làm / Đang thực hiện</div></article>
        <article class="stat-card"><div class="stat-top"><span>Quá hạn</span><span class="stat-icon orange"><i class="bi bi-alarm"></i></span></div><div class="stat-value">${overdue.length}</div><div class="stat-foot">Cần ưu tiên gấp</div></article>
        <article class="stat-card"><div class="stat-top"><span>Chờ PM duyệt</span><span class="stat-icon blue"><i class="bi bi-eye"></i></span></div><div class="stat-value">${review.length}</div><div class="stat-foot">Đã đánh dấu hoàn thành</div></article>
        <article class="stat-card"><div class="stat-top"><span>Đã hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${done.length}</div><div class="stat-foot">Đã được PM duyệt Done</div></article>
      </div>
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

  function renderReports() {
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

  function renderSettings() {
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

  async function loadAdminData() {
    if (state.user?.systemRole !== "SystemAdmin") return;
    const ui = state.adminUi;
    const prev = state.adminData || {};

    if (ui.activeTab === "overview") {
      const [dash, recentAudits] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get("/admin/audit-logs?page=1&pageSize=8")
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        recentAudits: recentAudits.data || []
      };
    } else if (ui.activeTab === "users") {
      const p = new URLSearchParams({ page: String(ui.users.page || 1), pageSize: "15" });
      if (ui.users.search.trim()) p.set("search", ui.users.search.trim());
      if (ui.users.status) p.set("status", ui.users.status);
      if (ui.users.role) p.set("role", ui.users.role);
      const [dash, usersRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get(`/admin/users?${p.toString()}`)
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        users: usersRes.data || [],
        usersMeta: usersRes.meta || null
      };
    } else if (ui.activeTab === "workspaces") {
      const p = new URLSearchParams({ page: String(ui.workspaces.page || 1), pageSize: "15", status: ui.workspaces.status || "all" });
      if (ui.workspaces.search.trim()) p.set("search", ui.workspaces.search.trim());
      const [dash, wsRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get(`/admin/workspaces?${p.toString()}`)
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        workspaces: wsRes.data || [],
        workspacesMeta: wsRes.meta || null
      };
    } else if (ui.activeTab === "projects") {
      const p = new URLSearchParams({ page: String(ui.projects.page || 1), pageSize: "15", status: ui.projects.status || "all" });
      if (ui.projects.search.trim()) p.set("search", ui.projects.search.trim());
      if (ui.projects.workspaceId) p.set("workspaceId", ui.projects.workspaceId);
      const [dash, prjRes, wsOptsRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get(`/admin/projects?${p.toString()}`),
        api.get("/admin/workspaces?status=all&page=1&pageSize=100")
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        projects: prjRes.data || [],
        projectsMeta: prjRes.meta || null,
        allWorkspaceOptions: wsOptsRes.data || []
      };
    } else if (ui.activeTab === "announcements") {
      const [dash, annRes, wsOptsRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get(`/admin/announcements?page=${ui.announcements.page || 1}&pageSize=15`),
        api.get("/admin/workspaces?status=active&page=1&pageSize=100")
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        announcements: annRes.data || [],
        announcementsMeta: annRes.meta || null,
        activeWorkspaceOptions: wsOptsRes.data || []
      };
    } else if (ui.activeTab === "ml") {
      const [dash, mlStatusRes, mlHistRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get("/admin/ml/status"),
        api.get(`/admin/ml/history?page=${ui.ml.historyPage || 1}&pageSize=10`)
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        mlStatus: mlStatusRes.data || null,
        mlHistory: mlHistRes.data || [],
        mlHistoryMeta: mlHistRes.meta || null
      };
    } else if (ui.activeTab === "audits") {
      const p = new URLSearchParams({ page: String(ui.audits.page || 1), pageSize: "20" });
      if (ui.audits.action.trim()) p.set("action", ui.audits.action.trim());
      if (ui.audits.from) p.set("from", new Date(`${ui.audits.from}T00:00:00Z`).toISOString());
      if (ui.audits.to) p.set("to", new Date(`${ui.audits.to}T23:59:59Z`).toISOString());
      const [dash, audRes] = await Promise.all([
        api.get("/admin/dashboard"),
        api.get(`/admin/audit-logs?${p.toString()}`)
      ]);
      state.adminData = {
        ...prev,
        dashboard: dash.data,
        audits: audRes.data || [],
        auditsMeta: audRes.meta || null
      };
    }
  }

  function renderAdminPager(meta, dataAttr) {
    if (!meta || meta.totalPages <= 1) {
      return meta ? `<div class="admin-pager"><span>Hiển thị ${meta.totalItems} bản ghi</span><span>Trang 1 / 1</span></div>` : "";
    }
    return `<div class="admin-pager">
      <span>Tổng <strong>${meta.totalItems}</strong> bản ghi · Trang ${meta.page} / ${meta.totalPages}</span>
      <div class="d-flex gap-1">
        <button type="button" class="btn btn-sm btn-light" ${dataAttr}="${meta.page - 1}" ${meta.page <= 1 ? "disabled" : ""}><i class="bi bi-chevron-left"></i> Trước</button>
        <button type="button" class="btn btn-sm btn-light" ${dataAttr}="${meta.page + 1}" ${meta.page >= meta.totalPages ? "disabled" : ""}>Sau <i class="bi bi-chevron-right"></i></button>
      </div>
    </div>`;
  }

  function renderAdminOverviewTab(d) {
    const recent = state.adminData?.recentAudits || [];
    const totalU = Math.max(1, d?.totalUsers || 0);
    const activeUPct = ((d?.activeUsers || 0) / totalU) * 100;
    const pendingUPct = ((d?.pendingUsers || 0) / totalU) * 100;
    const suspUPct = ((d?.suspendedUsers || 0) / totalU) * 100;

    const totalP = Math.max(1, (d?.totalProjects || 0) + (d?.deletedProjects || 0));
    const actPPct = ((d?.activeProjects || 0) / totalP) * 100;
    const arcPPct = ((d?.archivedProjects || 0) / totalP) * 100;
    const delPPct = ((d?.deletedProjects || 0) / totalP) * 100;

    return `<div class="report-grid">
      <section class="panel">
        <div class="panel-header">
          <div><h2 class="panel-title">Sức khỏe Hệ thống &amp; Phân bố</h2><p class="panel-subtitle">Tỷ lệ trạng thái tài khoản và dự án trên toàn nền tảng</p></div>
        </div>
        <div class="px-3 pb-3">
          <div class="small fw-bold mb-1">Tài khoản người dùng (${d?.totalUsers || 0})</div>
          <div class="overview-status-bar">
            <div class="overview-status-seg done" style="width:${activeUPct}%" title="Active: ${d?.activeUsers || 0}"></div>
            <div class="overview-status-seg review" style="width:${pendingUPct}%" title="Chờ xác thực: ${d?.pendingUsers || 0}"></div>
            <div class="overview-status-seg" style="width:${suspUPct}%;background:#dc2626" title="Bị khóa: ${d?.suspendedUsers || 0}"></div>
          </div>
          <div class="d-flex flex-wrap gap-3 small text-muted mb-3">
            <span><i class="bi bi-circle-fill me-1" style="color:#30b891;font-size:8px"></i>Active: <strong>${d?.activeUsers || 0}</strong></span>
            <span><i class="bi bi-circle-fill me-1" style="color:#f1a355;font-size:8px"></i>Chờ xác thực: <strong>${d?.pendingUsers || 0}</strong></span>
            <span><i class="bi bi-circle-fill me-1" style="color:#dc2626;font-size:8px"></i>Bị khóa: <strong>${d?.suspendedUsers || 0}</strong></span>
            <span><i class="bi bi-shield-lock-fill me-1 text-primary" style="font-size:10px"></i>System Admin: <strong>${d?.totalSystemAdmins || 0}</strong></span>
          </div>

          <div class="small fw-bold mb-1">Dự án trên toàn hệ thống (${(d?.totalProjects || 0) + (d?.deletedProjects || 0)})</div>
          <div class="overview-status-bar">
            <div class="overview-status-seg progress" style="width:${actPPct}%" title="Đang hoạt động: ${d?.activeProjects || 0}"></div>
            <div class="overview-status-seg todo" style="width:${arcPPct}%" title="Archived: ${d?.archivedProjects || 0}"></div>
            <div class="overview-status-seg" style="width:${delPPct}%;background:#dc2626" title="Đã xóa mềm: ${d?.deletedProjects || 0}"></div>
          </div>
          <div class="d-flex flex-wrap gap-3 small text-muted">
            <span><i class="bi bi-circle-fill me-1" style="color:#5599ec;font-size:8px"></i>Đang hoạt động: <strong>${d?.activeProjects || 0}</strong></span>
            <span><i class="bi bi-circle-fill me-1" style="color:#a5a8b8;font-size:8px"></i>Lưu trữ (Archived): <strong>${d?.archivedProjects || 0}</strong></span>
            <span><i class="bi bi-circle-fill me-1" style="color:#dc2626;font-size:8px"></i>Đã xóa mềm: <strong>${d?.deletedProjects || 0}</strong></span>
          </div>
        </div>
      </section>

      <section class="panel">
        <div class="panel-header">
          <div><h2 class="panel-title">Sự kiện Quản trị &amp; Bảo mật mới nhất</h2><p class="panel-subtitle">8 bản ghi gần nhất từ SystemAuditLogs</p></div>
          <button type="button" class="text-link" data-admin-tab="audits">Xem tất cả <i class="bi bi-arrow-right"></i></button>
        </div>
        <div class="backlog-table-wrap">
          <table class="backlog-table">
            <thead><tr><th>Hành động</th><th>Người thực hiện</th><th>Thời gian</th></tr></thead>
            <tbody>
              ${recent.length ? recent.map(a => `<tr class="clickable-row" data-admin-audit-detail="${a.id}" data-audit-source="recent">
                <td><strong>${esc(a.action)}</strong><div class="small text-muted">${esc(a.targetEntity || "")}</div></td>
                <td>${esc(a.actorEmail || "Hệ thống")}</td>
                <td>${formatDateTime(a.createdAt)}</td>
              </tr>`).join("") : `<tr><td colspan="3" class="text-center text-muted py-4">Chưa có sự kiện nào.</td></tr>`}
            </tbody>
          </table>
        </div>
      </section>
    </div>`;
  }

  function renderAdminUsersTab() {
    const users = state.adminData?.users || [];
    const meta = state.adminData?.usersMeta;
    const f = state.adminUi.users;
    const userStatusLabels = { Active: "Hoạt động", PendingVerification: "Chờ xác thực", Suspended: "Đã khóa" };

    return `<section class="panel">
      <div class="panel-header flex-wrap gap-2">
        <div><h2 class="panel-title">Danh sách Tài khoản (UC-40 · UC-45)</h2><p class="panel-subtitle">Tạo user trực tiếp, cấp/hạ quyền Admin (BR-ADMIN-01), đặt lại mật khẩu, Force Logout hoặc khóa tức thì</p></div>
        <div class="d-flex flex-wrap gap-2">
          <button type="button" class="btn btn-sm btn-primary" id="btn-admin-open-create-user"><i class="bi bi-person-plus-fill me-1"></i>Tạo tài khoản</button>
          <button type="button" class="btn btn-sm btn-light" data-admin-export-users="xlsx"><i class="bi bi-file-earmark-excel me-1"></i>Excel</button>
          <button type="button" class="btn btn-sm btn-light" data-admin-export-users="csv"><i class="bi bi-filetype-csv me-1"></i>CSV</button>
        </div>
      </div>
      <form class="admin-filter-row" id="admin-user-search-form">
        <input type="search" class="form-control form-control-sm" id="admin-user-search-input" style="max-width:260px" value="${esc(f.search)}" placeholder="Tìm theo họ tên hoặc email...">
        <select class="form-select form-select-sm" id="admin-user-status-filter" style="width:165px">
          <option value="" ${f.status === "" ? "selected" : ""}>Mọi trạng thái</option>
          <option value="Active" ${f.status === "Active" ? "selected" : ""}>Hoạt động (Active)</option>
          <option value="PendingVerification" ${f.status === "PendingVerification" ? "selected" : ""}>Chờ xác thực</option>
          <option value="Suspended" ${f.status === "Suspended" ? "selected" : ""}>Đã khóa (Suspended)</option>
        </select>
        <select class="form-select form-select-sm" id="admin-user-role-filter" style="width:155px">
          <option value="" ${f.role === "" ? "selected" : ""}>Mọi vai trò</option>
          <option value="SystemAdmin" ${f.role === "SystemAdmin" ? "selected" : ""}>System Admin</option>
          <option value="User" ${f.role === "User" ? "selected" : ""}>Người dùng (User)</option>
        </select>
        <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-search me-1"></i>Tìm</button>
      </form>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Người dùng</th><th>Vai trò hệ thống</th><th>Trạng thái</th><th>Teams</th><th>Đăng nhập cuối</th><th>Thao tác</th></tr></thead>
          <tbody>
            ${users.length ? users.map(u => {
              const isSelf = u.id === state.user.id;
              const isSysAdmin = u.systemRole === "SystemAdmin";
              const statusBtn = u.status === "Suspended"
                ? `<button type="button" class="btn btn-sm btn-outline-success py-0 px-2" data-admin-user-status="${esc(u.id)}" data-next-status="Active">Mở khóa</button>`
                : (u.status === "PendingVerification"
                  ? `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" data-admin-user-status="${esc(u.id)}" data-next-status="Active">Kích hoạt</button>
                     <button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-admin-user-status="${esc(u.id)}" data-next-status="Suspended" data-user-email="${esc(u.email)}">Khóa</button>`
                  : `<button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-admin-user-status="${esc(u.id)}" data-next-status="Suspended" data-user-email="${esc(u.email)}">Khóa</button>`);
              const roleBtn = isSysAdmin
                ? `<button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2" data-admin-user-role="${esc(u.id)}" data-next-role="User" data-user-email="${esc(u.email)}" title="Hạ xuống User thường">Hạ User</button>`
                : (u.status !== "Suspended"
                  ? `<button type="button" class="btn btn-sm btn-outline-warning py-0 px-2" data-admin-user-role="${esc(u.id)}" data-next-role="SystemAdmin" data-user-email="${esc(u.email)}" title="Cấp quyền System Admin">Cấp Admin</button>`
                  : "");
              return `<tr>
                <td>
                  <strong>${esc(u.fullName)}</strong>${isSelf ? ` <span class="badge bg-secondary-subtle text-secondary ms-1">Bạn</span>` : ""}
                  <div class="small text-muted">${esc(u.email)}</div>
                </td>
                <td>${isSysAdmin ? `<span class="badge-sysadmin"><i class="bi bi-shield-lock-fill"></i>SystemAdmin</span>` : `<span class="text-muted">User</span>`}</td>
                <td><span class="status-pill ${esc(u.status)}">${esc(userStatusLabels[u.status] || u.status)}</span></td>
                <td><strong>${u.workspaceCount}</strong></td>
                <td>${u.lastLoginAt ? formatDateTime(u.lastLoginAt) : `<span class="text-muted">Chưa đăng nhập</span>`}</td>
                <td>
                  <div class="d-flex flex-wrap gap-1">
                    <button type="button" class="btn btn-sm btn-light py-0 px-2" data-admin-user-detail="${esc(u.id)}" title="Xem chi tiết tài khoản">Chi tiết</button>
                    ${!isSelf ? `${roleBtn}<button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2" data-admin-open-reset-pwd="${esc(u.id)}" data-user-email="${esc(u.email)}" title="Đặt lại mật khẩu khẩn cấp">Đặt lại MK</button><button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2" data-admin-force-logout="${esc(u.id)}" data-user-email="${esc(u.email)}" title="Đăng xuất mọi phiên đang mở mà không khóa tài khoản">Force Logout</button>${statusBtn}` : ""}
                  </div>
                </td>
              </tr>`;
            }).join("") : `<tr><td colspan="6" class="text-center text-muted py-4">Không tìm thấy tài khoản phù hợp.</td></tr>`}
          </tbody>
        </table>
      </div>
      ${renderAdminPager(meta, "data-admin-page-users")}
    </section>`;
  }

  function renderAdminWorkspacesTab() {
    const list = state.adminData?.workspaces || [];
    const meta = state.adminData?.workspacesMeta;
    const f = state.adminUi.workspaces;

    return `<section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Quản lý Toàn bộ Teams / Workspaces (UC-43)</h2><p class="panel-subtitle">Giám sát mọi Team trên nền tảng, xem thành viên &amp; dự án, chuyển Owner khẩn cấp, xóa mềm và khôi phục</p></div>
      </div>
      <form class="admin-filter-row" id="admin-ws-search-form">
        <input type="search" class="form-control form-control-sm" id="admin-ws-search-input" style="max-width:280px" value="${esc(f.search)}" placeholder="Tìm theo tên Team, slug hoặc Owner...">
        <select class="form-select form-select-sm" id="admin-ws-status-filter" style="width:175px">
          <option value="all" ${f.status === "all" ? "selected" : ""}>Tất cả Teams</option>
          <option value="active" ${f.status === "active" ? "selected" : ""}>Đang hoạt động</option>
          <option value="deleted" ${f.status === "deleted" ? "selected" : ""}>Đã xóa mềm</option>
        </select>
        <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-search me-1"></i>Tìm</button>
      </form>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Team / Workspace</th><th>Chủ sở hữu (Owner)</th><th>Thành viên / Dự án</th><th>Trạng thái</th><th>Ngày tạo</th><th>Thao tác</th></tr></thead>
          <tbody>
            ${list.length ? list.map(w => `<tr>
              <td><strong>${esc(w.name)}</strong><div class="small text-muted">/${esc(w.slug)}</div></td>
              <td><strong>${esc(w.ownerName)}</strong><div class="small text-muted">${esc(w.ownerEmail)}</div></td>
              <td><strong>${w.memberCount}</strong> thành viên · <strong>${w.projectCount}</strong> dự án</td>
              <td>${w.isDeleted ? `<span class="status-pill Deleted">Đã xóa mềm</span>` : `<span class="status-pill Active">Đang hoạt động</span>`}</td>
              <td>${formatDateTime(w.createdAt)}</td>
              <td>
                <div class="d-flex flex-wrap gap-1">
                  <button type="button" class="btn btn-sm btn-light py-0 px-2" data-admin-ws-detail="${esc(w.id)}">Chi tiết &amp; Owner</button>
                  ${w.isDeleted
                    ? `<button type="button" class="btn btn-sm btn-outline-success py-0 px-2" data-admin-ws-restore="${esc(w.id)}" data-ws-name="${esc(w.name)}">Khôi phục</button>`
                    : `<button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-admin-ws-delete="${esc(w.id)}" data-ws-name="${esc(w.name)}">Xóa mềm</button>`}
                </div>
              </td>
            </tr>`).join("") : `<tr><td colspan="6" class="text-center text-muted py-4">Không có Workspace nào khớp bộ lọc.</td></tr>`}
          </tbody>
        </table>
      </div>
      ${renderAdminPager(meta, "data-admin-page-ws")}
    </section>`;
  }

  function renderAdminProjectsTab() {
    const list = state.adminData?.projects || [];
    const meta = state.adminData?.projectsMeta;
    const wsOpts = state.adminData?.allWorkspaceOptions || [];
    const f = state.adminUi.projects;

    return `<section class="panel">
      <div class="panel-header">
        <div><h2 class="panel-title">Quản lý Toàn bộ Dự án (UC-44)</h2><p class="panel-subtitle">Giám sát mọi dự án xuyên suốt hệ thống, Lưu trữ chỉ đọc (BR-14), Xóa mềm (BR-13) và Khôi phục</p></div>
      </div>
      <form class="admin-filter-row" id="admin-prj-search-form">
        <input type="search" class="form-control form-control-sm" id="admin-prj-search-input" style="max-width:240px" value="${esc(f.search)}" placeholder="Tìm tên dự án, mã KEY hoặc Team...">
        <select class="form-select form-select-sm" id="admin-prj-ws-filter" style="width:190px">
          <option value="" ${f.workspaceId === "" ? "selected" : ""}>Mọi Workspace</option>
          ${wsOpts.map(w => `<option value="${esc(w.id)}" ${f.workspaceId === w.id ? "selected" : ""}>${esc(w.name)}${w.isDeleted ? " (Đã xóa)" : ""}</option>`).join("")}
        </select>
        <select class="form-select form-select-sm" id="admin-prj-status-filter" style="width:165px">
          <option value="all" ${f.status === "all" ? "selected" : ""}>Mọi trạng thái</option>
          <option value="active" ${f.status === "active" ? "selected" : ""}>Đang hoạt động</option>
          <option value="archived" ${f.status === "archived" ? "selected" : ""}>Lưu trữ (Archived)</option>
          <option value="onhold" ${f.status === "onhold" ? "selected" : ""}>Tạm dừng (OnHold)</option>
          <option value="deleted" ${f.status === "deleted" ? "selected" : ""}>Đã xóa mềm</option>
        </select>
        <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-search me-1"></i>Tìm</button>
      </form>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Dự án</th><th>Workspace</th><th>Người tạo</th><th>Tiến độ</th><th>Trạng thái</th><th>Thao tác</th></tr></thead>
          <tbody>
            ${list.length ? list.map(p => {
              const pct = p.taskCount ? Math.round((p.doneTaskCount / p.taskCount) * 100) : 0;
              let actions = `<button type="button" class="btn btn-sm btn-light py-0 px-2" data-admin-prj-detail="${esc(p.id)}">Chi tiết</button>`;
              if (p.isDeleted) {
                actions += `<button type="button" class="btn btn-sm btn-outline-success py-0 px-2" data-admin-prj-undelete="${esc(p.id)}" data-prj-name="${esc(p.name)}">Khôi phục xóa</button>`;
              } else {
                actions += p.status === "Archived"
                  ? `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" data-admin-prj-restore="${esc(p.id)}" data-prj-name="${esc(p.name)}">Mở lại Active</button>`
                  : `<button type="button" class="btn btn-sm btn-outline-secondary py-0 px-2" data-admin-prj-archive="${esc(p.id)}" data-prj-name="${esc(p.name)}">Lưu trữ</button>`;
                actions += `<button type="button" class="btn btn-sm btn-outline-danger py-0 px-2" data-admin-prj-delete="${esc(p.id)}" data-prj-name="${esc(p.name)}">Xóa mềm</button>`;
              }
              return `<tr>
                <td><strong>${esc(p.name)}</strong> <code class="ms-1">${esc(p.projectKey)}</code><div class="small text-muted">${esc(p.visibility)} · ${p.memberCount} thành viên</div></td>
                <td><strong>${esc(p.workspaceName)}</strong>${p.isWorkspaceDeleted ? ` <span class="status-pill Deleted ms-1">Team đã xóa</span>` : ""}</td>
                <td>${esc(p.createdByName)}</td>
                <td><strong>${p.doneTaskCount}/${p.taskCount}</strong> việc (${pct}%)</td>
                <td>${p.isDeleted ? `<span class="status-pill Deleted">Đã xóa mềm</span>` : `<span class="status-pill ${esc(p.status)}">${esc(p.status)}</span>`}</td>
                <td><div class="d-flex flex-wrap gap-1">${actions}</div></td>
              </tr>`;
            }).join("") : `<tr><td colspan="6" class="text-center text-muted py-4">Không có dự án nào phù hợp bộ lọc.</td></tr>`}
          </tbody>
        </table>
      </div>
      ${renderAdminPager(meta, "data-admin-page-projects")}
    </section>`;
  }

  function renderAdminAnnouncementsTab() {
    const history = state.adminData?.announcements || [];
    const meta = state.adminData?.announcementsMeta;
    const wsOpts = state.adminData?.activeWorkspaceOptions || [];
    const sevLabels = { Info: "Thông tin", Warning: "Cảnh báo", Maintenance: "Bảo trì" };
    const audLabels = { AllActiveUsers: "Toàn bộ User Active", WorkspaceOwnersOnly: "Chỉ Workspace Owners", SpecificWorkspace: "Workspace cụ thể" };

    return `<div class="report-grid">
      <section class="panel">
        <div class="panel-header">
          <div><h2 class="panel-title">Phát Thông báo Toàn hệ thống (UC-46)</h2><p class="panel-subtitle">Đẩy thông báo Realtime qua SignalR và lưu vào hộp chuông của người nhận</p></div>
        </div>
        <form id="admin-announcement-form" class="p-3 pt-0 d-grid gap-3">
          <div>
            <label class="form-label" for="adm-ann-title">Tiêu đề thông báo</label>
            <input class="form-control" id="adm-ann-title" maxlength="150" placeholder="VD: Lịch bảo trì máy chủ 23:00 tối nay" required>
          </div>
          <div>
            <label class="form-label" for="adm-ann-message">Nội dung chi tiết</label>
            <textarea class="form-control" id="adm-ann-message" rows="4" maxlength="2000" placeholder="Nhập nội dung thông báo gửi tới người dùng..." required></textarea>
          </div>
          <div class="row g-2">
            <div class="col-6">
              <label class="form-label" for="adm-ann-severity">Mức độ</label>
              <select class="form-select" id="adm-ann-severity">
                <option value="Info">Thông tin (Info)</option>
                <option value="Warning">Cảnh báo (Warning)</option>
                <option value="Maintenance">Bảo trì (Maintenance)</option>
              </select>
            </div>
            <div class="col-6">
              <label class="form-label" for="adm-ann-audience">Phạm vi người nhận</label>
              <select class="form-select" id="adm-ann-audience">
                <option value="AllActiveUsers">Toàn bộ người dùng Active</option>
                <option value="WorkspaceOwnersOnly">Chỉ Chủ sở hữu Team (Owners)</option>
                <option value="SpecificWorkspace">1 Workspace cụ thể</option>
              </select>
            </div>
          </div>
          <div id="adm-ann-ws-wrap" class="d-none">
            <label class="form-label" for="adm-ann-ws-select">Chọn Workspace nhận thông báo</label>
            <select class="form-select" id="adm-ann-ws-select">
              <option value="">-- Chọn Workspace --</option>
              ${wsOpts.map(w => `<option value="${esc(w.id)}">${esc(w.name)} (${w.memberCount} thành viên)</option>`).join("")}
            </select>
          </div>
          <button type="submit" class="btn btn-primary"><i class="bi bi-send-fill me-1"></i>Phát thông báo ngay</button>
        </form>
      </section>

      <section class="panel">
        <div class="panel-header">
          <div><h2 class="panel-title">Lịch sử Thông báo đã gửi</h2><p class="panel-subtitle">Ghi nhận tự động trong SystemAuditLogs</p></div>
        </div>
        <div class="backlog-table-wrap">
          <table class="backlog-table">
            <thead><tr><th>Thông báo</th><th>Mức độ</th><th>Phạm vi</th><th>Người nhận</th><th>Thời gian</th></tr></thead>
            <tbody>
              ${history.length ? history.map(h => `<tr>
                <td><strong>${esc(h.title)}</strong><div class="small text-muted" style="max-width:260px;white-space:pre-wrap">${esc(h.message)}</div></td>
                <td><span class="severity-pill ${esc(h.severity)}">${esc(sevLabels[h.severity] || h.severity)}</span></td>
                <td class="small">${esc(audLabels[h.audience] || h.audience)}${h.targetWorkspaceName ? `<div class="text-muted">${esc(h.targetWorkspaceName)}</div>` : ""}</td>
                <td><strong>${h.recipientCount}</strong></td>
                <td class="text-nowrap">${formatDateTime(h.sentAt)}</td>
              </tr>`).join("") : `<tr><td colspan="5" class="text-center text-muted py-4">Chưa có thông báo toàn hệ thống nào được phát.</td></tr>`}
            </tbody>
          </table>
        </div>
        ${renderAdminPager(meta, "data-admin-page-ann")}
      </section>
    </div>`;
  }

  function renderAdminAuditsTab() {
    const audits = state.adminData?.audits || [];
    const meta = state.adminData?.auditsMeta;
    const f = state.adminUi.audits;

    return `<section class="panel">
      <div class="panel-header flex-wrap gap-2">
        <div><h2 class="panel-title">Nhật ký Bảo mật &amp; Quản trị Hệ thống (UC-42 · UC-47)</h2><p class="panel-subtitle">Tra cứu toàn bộ thao tác nhạy cảm, đổi vai trò, khóa tài khoản và quản trị Workspace/Dự án</p></div>
        <div class="d-flex gap-2">
          <button type="button" class="btn btn-sm btn-light" data-admin-export-audits="xlsx"><i class="bi bi-file-earmark-excel me-1"></i>Xuất Excel</button>
          <button type="button" class="btn btn-sm btn-light" data-admin-export-audits="csv"><i class="bi bi-filetype-csv me-1"></i>Xuất CSV</button>
        </div>
      </div>
      <form class="admin-filter-row" id="admin-audit-filter-form">
        <input type="search" class="form-control form-control-sm" id="admin-audit-action-input" style="max-width:250px" value="${esc(f.action)}" placeholder="Lọc theo hành động hoặc email...">
        <input type="date" class="form-control form-control-sm" id="admin-audit-from" style="width:150px" value="${esc(f.from)}" title="Từ ngày">
        <input type="date" class="form-control form-control-sm" id="admin-audit-to" style="width:150px" value="${esc(f.to)}" title="Đến ngày">
        <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-funnel me-1"></i>Lọc</button>
        ${(f.action || f.from || f.to) ? `<button type="button" class="btn btn-sm btn-light" id="btn-admin-audit-reset">Đặt lại</button>` : ""}
      </form>
      <div class="backlog-table-wrap">
        <table class="backlog-table">
          <thead><tr><th>Thời gian</th><th>Hành động</th><th>Người thực hiện</th><th>Đối tượng</th><th>IP</th><th>Chi tiết</th></tr></thead>
          <tbody>
            ${audits.length ? audits.map(a => `<tr>
              <td class="text-nowrap">${formatDateTime(a.createdAt)}</td>
              <td><strong>${esc(a.action)}</strong></td>
              <td>${esc(a.actorEmail || "Hệ thống")}</td>
              <td>${esc(a.targetEntity || "—")}${a.targetEntityId ? `<div class="small text-muted text-truncate" style="max-width:140px">${esc(a.targetEntityId)}</div>` : ""}</td>
              <td class="small text-muted">${esc(a.ipAddress || "—")}</td>
              <td><button type="button" class="btn btn-sm btn-light py-0 px-2" data-admin-audit-detail="${a.id}" data-audit-source="list">Xem</button></td>
            </tr>`).join("") : `<tr><td colspan="6" class="text-center text-muted py-4">Không có bản ghi nhật ký nào phù hợp.</td></tr>`}
          </tbody>
        </table>
      </div>
      ${renderAdminPager(meta, "data-admin-page-audits")}
    </section>`;
  }

  function renderAdminMlTab() {
    const ml = state.adminData?.mlStatus;
    const hist = state.adminData?.mlHistory || [];
    const histMeta = state.adminData?.mlHistoryMeta;
    const pg = state.adminMlPlaygroundResult;

    const metricLabel = key => ({
      auc: "AUC",
      f1Score: "F1",
      accuracy: "Accuracy",
      precision: "Precision",
      recall: "Recall",
      macroAccuracy: "MacroAcc",
      microAccuracy: "MicroAcc",
      logLoss: "LogLoss",
      maeHours: "MAE (giờ)",
      rmseHours: "RMSE (giờ)",
      rSquared: "R²"
    }[key] || key);

    const formatMetricVal = (k, v) => {
      if (v === null || v === undefined || Number.isNaN(Number(v))) return "—";
      const n = Number(v);
      if (k === "maeHours" || k === "rmseHours") return `${n.toFixed(2)}g`;
      if (k === "logLoss" || k === "rSquared") return n.toFixed(3);
      return `${(n * 100).toFixed(1)}%`;
    };

    const modeLabels = {
      ColdStartSynthetic: "Cold-Start (Bộ chuẩn nền)",
      HybridBlended: "Hybrid (Thật 3x + Nền)",
      RealDataOnly: "100% Dữ liệu thật",
      Pending: "Đang khởi tạo..."
    };

    const models = ml?.models || [];
    const realTasks = ml?.totalRealCompletedTasks || 0;
    const hybridTarget = ml?.minRealSamplesForHybrid || 15;
    const pureTarget = ml?.minRealSamplesForPureReal || 100;

    return `
      <section class="panel mb-3">
        <div class="panel-header flex-wrap gap-2">
          <div>
            <h2 class="panel-title"><i class="bi bi-cpu-fill text-primary me-1"></i>Điều khiển &amp; Giám sát MLOps (ML.NET)</h2>
            <p class="panel-subtitle">
              Trạng thái: <strong class="${ml?.enabled ? "text-success" : "text-danger"}">${ml?.enabled ? "Đang bật toàn hệ thống" : "Đang tạm tắt"}</strong>
              · Chế độ dữ liệu: <span class="ml-mode-badge ${esc(ml?.currentDataMode || "Pending")}">${esc(modeLabels[ml?.currentDataMode] || ml?.currentDataMode || "—")}</span>
              · Task hoàn thành thật: <strong>${realTasks}</strong> (ngưỡng Hybrid: ${hybridTarget} · Pure Real: ${pureTarget})
            </p>
          </div>
          <div class="d-flex flex-wrap align-items-center gap-2">
            <button type="button" class="btn btn-sm ${ml?.enabled ? "btn-outline-danger" : "btn-success"}" data-admin-ml-toggle="${ml?.enabled ? "false" : "true"}">
              <i class="bi bi-${ml?.enabled ? "pause-circle" : "play-circle"} me-1"></i>${ml?.enabled ? "Tắt ML" : "Bật ML"}
            </button>
            <button type="button" class="btn btn-sm btn-primary" id="btn-admin-ml-retrain" ${ml?.isTrainingInProgress ? "disabled" : ""}>
              <i class="bi bi-arrow-repeat me-1"></i>${ml?.isTrainingInProgress ? "Đang huấn luyện..." : "Huấn luyện lại ngay"}
            </button>
          </div>
        </div>
        <div class="px-3 pb-3">
          <form id="admin-ml-config-form" class="d-flex flex-wrap align-items-center gap-2 small mb-3 p-2 rounded bg-light border">
            <span class="text-muted">Chu kỳ tự động học lại (giờ):</span>
            <input type="number" class="form-control form-control-sm" id="adm-ml-interval" style="width:90px" min="1" max="168" value="${ml?.autoRetrainIntervalHours || 24}" required>
            <button type="submit" class="btn btn-sm btn-light">Lưu chu kỳ</button>
            <span class="text-muted ms-auto">Huấn luyện gần nhất: <strong>${ml?.lastFullTrainAtUtc ? formatDateTime(ml.lastFullTrainAtUtc) : "Chưa có"}</strong></span>
          </form>

          <div class="ml-model-grid">
            ${models.map(m => `
              <article class="ml-model-card">
                <div class="d-flex align-items-start justify-content-between gap-2">
                  <div>
                    <strong class="d-block">${esc(m.displayName)}</strong>
                    <small class="text-muted">${esc(m.algorithm)}</small>
                  </div>
                  <span class="status-pill ${m.isReady ? "Done" : "PendingVerification"}">${m.isReady ? "Sẵn sàng" : "Chưa train"}</span>
                </div>
                <div class="ml-metric-grid">
                  ${Object.entries(m.metrics || {}).map(([k, v]) => `
                    <span class="ml-metric-pill">${esc(metricLabel(k))}: <strong>${esc(formatMetricVal(k, v))}</strong></span>
                  `).join("") || `<span class="small text-muted">Chưa có chỉ số đánh giá.</span>`}
                </div>
                <div class="d-flex justify-content-between small text-muted border-top pt-2 mt-auto">
                  <span>Mẫu: <strong>${m.realSampleCount}</strong> thật / ${m.syntheticSampleCount} nền</span>
                  <span>${m.trainingDurationMs || 0} ms</span>
                </div>
              </article>`).join("")}
          </div>
        </div>
      </section>

      <section class="panel mb-3">
        <div class="panel-header">
          <div>
            <h2 class="panel-title"><i class="bi bi-stars text-primary me-1"></i>Kiểm thử Suy luận Nhanh (ML Playground)</h2>
            <p class="panel-subtitle">Nhập thử tiêu đề &amp; mô tả công việc (Việt/Anh) để kiểm tra trực tiếp 3 mô hình NLP + Regression ML.NET.</p>
          </div>
        </div>
        <div class="px-3 pb-3">
          <form id="admin-ml-playground-form" class="row g-2">
            <div class="col-md-5">
              <input class="form-control form-control-sm" id="adm-ml-pg-title" minlength="3" maxlength="250" placeholder="VD: Khẩn cấp sửa lỗi crash 500 khi thanh toán online" required>
            </div>
            <div class="col-md-5">
              <input class="form-control form-control-sm" id="adm-ml-pg-desc" maxlength="1000" placeholder="Mô tả thêm (tùy chọn)...">
            </div>
            <div class="col-md-2 d-grid">
              <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-play-fill me-1"></i>Dự đoán</button>
            </div>
          </form>
          ${pg ? `
            <div class="ml-suggest-box mt-3 d-flex flex-wrap align-items-center justify-content-between gap-2">
              <div class="d-flex flex-wrap align-items-center gap-3">
                <span>Loại: <strong>${esc(pg.suggestedTaskType)}</strong> (${pg.taskTypeConfidence}%)</span>
                <span>Ưu tiên: <strong class="priority-label ${esc(pg.suggestedPriority)}">${esc(priorityLabels[pg.suggestedPriority] || pg.suggestedPriority)}</strong> (${pg.priorityConfidence}%)</span>
                <span>Ước lượng: <strong>${pg.predictedEstimateHours} giờ</strong> (khoảng ${pg.estimateRangeMinHours}–${pg.estimateRangeMaxHours}g · ~${pg.suggestedStoryPoints} pts)</span>
              </div>
              <span class="ml-mode-badge ${esc(pg.dataMode)}">${esc(pg.modelVersion)}</span>
            </div>` : ""}
        </div>
      </section>

      <section class="panel">
        <div class="panel-header">
          <div>
            <h2 class="panel-title">Lịch sử Huấn luyện Mô hình</h2>
            <p class="panel-subtitle">Lưu bền vững trong SystemAuditLogs qua mọi lần khởi động &amp; Retrain thủ công.</p>
          </div>
        </div>
        <div class="backlog-table-wrap">
          <table class="backlog-table">
            <thead><tr><th>Thời gian</th><th>Nguồn kích hoạt</th><th>Chế độ dữ liệu</th><th>Task thật</th><th>Delay AUC</th><th>Reject AUC</th><th>Effort MAE</th><th>Type Acc</th><th>Thời lượng</th></tr></thead>
            <tbody>
              ${hist.length ? hist.map(h => `<tr>
                <td class="text-nowrap">${formatDateTime(h.trainedAtUtc)}</td>
                <td><strong>${esc(h.trigger)}</strong>${h.actorEmail ? `<div class="small text-muted">${esc(h.actorEmail)}</div>` : ""}</td>
                <td><span class="ml-mode-badge ${esc(h.dataMode)}">${esc(h.dataMode)}</span></td>
                <td>${h.realSamples}</td>
                <td><strong>${(h.delayAuc * 100).toFixed(1)}%</strong></td>
                <td><strong>${(h.rejectionAuc * 100).toFixed(1)}%</strong></td>
                <td>${h.effortMae.toFixed(2)}g</td>
                <td>${(h.taskTypeAcc * 100).toFixed(1)}%</td>
                <td>${h.totalDurationMs} ms</td>
              </tr>`).join("") : `<tr><td colspan="9" class="text-center text-muted py-4">Chưa có lịch sử huấn luyện nào.</td></tr>`}
            </tbody>
          </table>
        </div>
        ${renderAdminPager(histMeta, "data-admin-page-ml-history")}
      </section>`;
  }

  function renderAdmin() {
    if (state.user?.systemRole !== "SystemAdmin") {
      return `<div class="panel p-5 text-center text-muted">Trang này chỉ dành cho System Admin.</div>`;
    }
    const d = state.adminData?.dashboard;
    const tab = state.adminUi.activeTab || "overview";

    const headingByTab = {
      overview: ["QUẢN TRỊ HỆ THỐNG · UC-41", "Tổng quan Hệ thống", "Giám sát tăng trưởng người dùng, Teams/Workspaces, dự án, kết nối Realtime và dung lượng lưu trữ."],
      users: ["QUẢN TRỊ TÀI KHOẢN · UC-40 · UC-45", "Quản lý Tài khoản", "Tạo user, kích hoạt, đặt lại mật khẩu khẩn cấp, Force Logout, khóa/mở khóa và cấp/hạ quyền SystemAdmin."],
      workspaces: ["QUẢN TRỊ WORKSPACES · UC-43", "Quản lý Workspaces", "Giám sát toàn bộ Teams trên hệ thống, xem thành viên/dự án, chuyển Owner khẩn cấp, xóa mềm và khôi phục."],
      projects: ["QUẢN TRỊ DỰ ÁN · UC-44", "Quản lý Dự án", "Giám sát mọi dự án trên nền tảng, Lưu trữ chỉ đọc (BR-14), Xóa mềm (BR-13) và Khôi phục."],
      announcements: ["THÔNG BÁO TOÀN HỆ THỐNG · UC-46", "Thông báo Hệ thống", "Soạn và phát thông báo bảo trì / thông báo chung Realtime tới toàn bộ người dùng hoặc nhóm mục tiêu."],
      ml: ["MACHINE LEARNING & MLOPS · UC-51", "Quản trị Mô hình ML (ML.NET)", "Giám sát độ chính xác 5 mô hình dự báo (AUC, F1, MAE, R²), huấn luyện lại tự động/thủ công và kiểm thử suy luận trực tiếp."],
      audits: ["BẢO MẬT & KIỂM TOÁN · UC-42 · UC-47", "Nhật ký Hệ thống", "Tra cứu và xuất Excel/CSV toàn bộ sự kiện bảo mật và hành động quản trị cấp hệ thống."]
    };
    const [eyebrow, title, subtitle] = headingByTab[tab] || headingByTab.overview;

    const kpiGrid = tab === "overview" ? `
      <div class="stats-grid">
        <article class="stat-card"><div class="stat-top"><span>Người dùng</span><span class="stat-icon violet"><i class="bi bi-people"></i></span></div><div class="stat-value">${d?.totalUsers || 0}<span class="stat-change">+${d?.newUsersLast7Days || 0} / 7 ngày</span></div><div class="stat-foot">${d?.activeUsers || 0} Active · ${d?.suspendedUsers || 0} khóa · ${d?.totalSystemAdmins || 0} Admin</div></article>
        <article class="stat-card"><div class="stat-top"><span>Workspaces / Dự án</span><span class="stat-icon blue"><i class="bi bi-building"></i></span></div><div class="stat-value">${d?.totalWorkspaces || 0} / ${d?.totalProjects || 0}</div><div class="stat-foot">${d?.deletedWorkspaces || 0} Team xóa mềm · ${d?.archivedProjects || 0} Dự án Archived</div></article>
        <article class="stat-card"><div class="stat-top"><span>Công việc / TimeLogs</span><span class="stat-icon green"><i class="bi bi-check2-all"></i></span></div><div class="stat-value">${d?.totalTasks || 0}<span class="stat-change">+${d?.tasksCompletedLast7Days || 0} Done</span></div><div class="stat-foot">${d?.totalTimeLogs || 0} nhật ký giờ làm (7 ngày qua)</div></article>
        <article class="stat-card"><div class="stat-top"><span>Realtime / Lưu trữ</span><span class="stat-icon orange"><i class="bi bi-hdd"></i></span></div><div class="stat-value">${d?.activeRealtimeConnections || 0}</div><div class="stat-foot">${((d?.totalStorageBytes || 0) / 1024).toFixed(1)} KB tệp đính kèm</div></article>
      </div>` : "";

    let tabBody = "";
    if (tab === "users") tabBody = renderAdminUsersTab();
    else if (tab === "workspaces") tabBody = renderAdminWorkspacesTab();
    else if (tab === "projects") tabBody = renderAdminProjectsTab();
    else if (tab === "announcements") tabBody = renderAdminAnnouncementsTab();
    else if (tab === "ml") tabBody = renderAdminMlTab();
    else if (tab === "audits") tabBody = renderAdminAuditsTab();
    else tabBody = renderAdminOverviewTab(d);

    return `${pageHeading(
        eyebrow,
        title,
        subtitle,
        `<button type="button" class="btn btn-light" id="btn-admin-refresh"><i class="bi bi-arrow-clockwise me-1"></i>Làm mới</button>`
      )}
      ${kpiGrid}
      ${tabBody}`;
  }

  async function openAdminUserDetail(userId) {
    try {
      const res = await api.get(`/admin/users/${userId}`);
      const u = res.data;
      document.getElementById("admin-detail-content").innerHTML = `
        <div class="modal-header border-bottom">
          <div>
            <span class="eyebrow">CHI TIẾT TÀI KHOẢN · UC-40</span>
            <h2 class="modal-title">${esc(u.fullName)}</h2>
          </div>
          <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
        </div>
        <div class="modal-body small">
          <div class="detail-section">
            <h6>Thông tin tài khoản</h6>
            <div class="d-grid gap-2">
              <div class="d-flex justify-content-between"><span class="text-muted">Email:</span><strong>${esc(u.email)}</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Chức danh / Múi giờ:</span><span>${esc(u.jobTitle || "—")} · ${esc(u.timeZone)}</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Vai trò hệ thống:</span><span>${u.systemRole === "SystemAdmin" ? `<span class="badge-sysadmin"><i class="bi bi-shield-lock-fill"></i>SystemAdmin</span>` : "User"}</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Trạng thái:</span><span class="status-pill ${esc(u.status)}">${esc(u.status)}</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Phiên đăng nhập đang mở / Công việc được giao:</span><strong>${u.activeSessionCount} phiên · ${u.assignedTaskCount} việc</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Ngày tạo / Đăng nhập cuối:</span><span>${formatDateTime(u.createdAt)} · ${u.lastLoginAt ? formatDateTime(u.lastLoginAt) : "Chưa đăng nhập"}</span></div>
            </div>
          </div>
          <div class="detail-section mb-0">
            <h6>Teams / Workspaces đang tham gia (${u.workspaces.length})</h6>
            ${u.workspaces.length ? u.workspaces.map(w => `
              <div class="d-flex align-items-center justify-content-between py-2 border-bottom">
                <div><strong>${esc(w.workspaceName)}</strong> ${w.isWorkspaceDeleted ? `<span class="status-pill Deleted ms-1">Đã xóa mềm</span>` : ""}</div>
                <div class="d-flex align-items-center gap-2">
                  <span class="badge-role">${esc(w.role)}</span>
                  <span class="text-muted">${formatDateTime(w.joinedAt)}</span>
                </div>
              </div>`).join("") : `<div class="text-muted">Chưa tham gia Team nào.</div>`}
          </div>
        </div>`;
      modals.adminDetail.show();
    } catch (err) { handleError(err); }
  }

  async function openAdminWorkspaceDetail(workspaceId) {
    try {
      const res = await api.get(`/admin/workspaces/${workspaceId}`);
      const w = res.data;
      const eligibleNewOwners = (w.members || []).filter(m => m.userId !== w.ownerId && m.userStatus === "Active");
      document.getElementById("admin-detail-content").innerHTML = `
        <div class="modal-header border-bottom">
          <div>
            <span class="eyebrow">QUẢN TRỊ TEAM / WORKSPACE · UC-43</span>
            <h2 class="modal-title">${esc(w.name)} ${w.isDeleted ? `<span class="status-pill Deleted ms-2">Đã xóa mềm</span>` : `<span class="status-pill Active ms-2">Đang hoạt động</span>`}</h2>
          </div>
          <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
        </div>
        <div class="modal-body small">
          <div class="detail-section">
            <h6>Thông tin chung</h6>
            <div class="d-grid gap-1">
              <div class="d-flex justify-content-between"><span class="text-muted">Slug:</span><code>/${esc(w.slug)}</code></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Chủ sở hữu (Owner):</span><strong>${esc(w.ownerName)} (${esc(w.ownerEmail)})</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Ngày tạo:</span><span>${formatDateTime(w.createdAt)}</span></div>
              ${w.deletedAt ? `<div class="d-flex justify-content-between"><span class="text-muted">Thời điểm xóa mềm:</span><span class="text-danger">${formatDateTime(w.deletedAt)}</span></div>` : ""}
              ${w.description ? `<div class="mt-2 pt-2 border-top text-muted">${esc(w.description)}</div>` : ""}
            </div>
          </div>

          ${!w.isDeleted ? `<div class="detail-section border-warning">
            <h6><i class="bi bi-arrow-left-right me-1"></i>Chuyển quyền Chủ sở hữu (Owner) khẩn cấp</h6>
            ${eligibleNewOwners.length ? `<form id="admin-transfer-owner-form" data-ws-id="${esc(w.id)}" class="d-grid gap-2">
              <select class="form-select form-select-sm" id="admin-new-owner-select" required>
                <option value="">-- Chọn thành viên Active nhận quyền Owner --</option>
                ${eligibleNewOwners.map(m => `<option value="${esc(m.userId)}">${esc(m.fullName)} (${esc(m.email)}) · hiện là ${esc(m.role)}</option>`).join("")}
              </select>
              <div class="d-flex gap-2">
                <input class="form-control form-control-sm" id="admin-transfer-reason" maxlength="500" placeholder="Lý do chuyển quyền (tùy chọn)...">
                <button type="submit" class="btn btn-sm btn-warning text-nowrap">Chuyển Owner</button>
              </div>
            </form>` : `<div class="text-muted">Cần ít nhất 1 thành viên Active khác trong Team để thực hiện chuyển quyền Owner.</div>`}
          </div>` : ""}

          <div class="detail-section">
            <h6>Thành viên Team (${w.members.length})</h6>
            ${w.members.length ? w.members.map(m => `
              <div class="d-flex align-items-center justify-content-between py-1 border-bottom">
                <div><strong>${esc(m.fullName)}</strong> <span class="text-muted">(${esc(m.email)})</span></div>
                <div class="d-flex align-items-center gap-2">
                  <span class="badge-role">${esc(m.role)}</span>
                  <span class="status-pill ${esc(m.userStatus)}">${esc(m.userStatus)}</span>
                </div>
              </div>`).join("") : `<div class="text-muted">Chưa có thành viên hoạt động.</div>`}
          </div>

          <div class="detail-section mb-0">
            <h6>Dự án thuộc Team (${w.projects.length})</h6>
            ${w.projects.length ? w.projects.map(p => `
              <div class="d-flex align-items-center justify-content-between py-1 border-bottom">
                <div><strong>${esc(p.name)}</strong> <code>${esc(p.projectKey)}</code> <span class="text-muted">(${p.memberCount} TV · ${p.taskCount} việc)</span></div>
                <div class="d-flex align-items-center gap-1">
                  <span class="status-pill ${p.isDeleted ? "Deleted" : esc(p.status)}">${p.isDeleted ? "Đã xóa" : esc(p.status)}</span>
                </div>
              </div>`).join("") : `<div class="text-muted">Team chưa có dự án nào.</div>`}
          </div>
        </div>`;
      modals.adminDetail.show();
    } catch (err) { handleError(err); }
  }

  async function openAdminProjectDetail(projectId) {
    try {
      const res = await api.get(`/admin/projects/${projectId}`);
      const p = res.data;
      document.getElementById("admin-detail-content").innerHTML = `
        <div class="modal-header border-bottom">
          <div>
            <span class="eyebrow">CHI TIẾT DỰ ÁN · UC-44</span>
            <h2 class="modal-title">${esc(p.name)} <code class="ms-1">${esc(p.projectKey)}</code></h2>
          </div>
          <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
        </div>
        <div class="modal-body small">
          <div class="detail-section">
            <h6>Thông tin chung</h6>
            <div class="d-grid gap-1">
              <div class="d-flex justify-content-between"><span class="text-muted">Workspace:</span><strong>${esc(p.workspaceName)}</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Người tạo:</span><span>${esc(p.createdByName)} (${esc(p.createdByEmail)})</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Trạng thái / Quyền xem:</span><span>${p.isDeleted ? `<span class="status-pill Deleted">Đã xóa mềm</span>` : `<span class="status-pill ${esc(p.status)}">${esc(p.status)}</span>`} · ${esc(p.visibility)}</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Phân bố công việc (${p.totalTasks}):</span><strong>ToDo ${p.todoTasks} · Doing ${p.inProgressTasks} · Review ${p.inReviewTasks} · Done ${p.doneTasks}</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Tệp đính kèm:</span><span>${p.attachmentCount} tệp (${(p.attachmentBytes / 1024).toFixed(1)} KB)</span></div>
              ${p.description ? `<div class="mt-2 pt-2 border-top text-muted">${esc(p.description)}</div>` : ""}
            </div>
          </div>
          <div class="detail-section mb-0">
            <h6>Thành viên Dự án (${p.members.length})</h6>
            ${p.members.length ? p.members.map(m => `
              <div class="d-flex align-items-center justify-content-between py-1 border-bottom">
                <div><strong>${esc(m.fullName)}</strong> <span class="text-muted">(${esc(m.email)})</span></div>
                <span class="badge-role">${esc(roleLabels[m.role] || m.role)}</span>
              </div>`).join("") : `<div class="text-muted">Chưa có thành viên nào.</div>`}
          </div>
        </div>`;
      modals.adminDetail.show();
    } catch (err) { handleError(err); }
  }

  function openAdminAuditDetail(auditId, source) {
    const pool = source === "recent" ? (state.adminData?.recentAudits || []) : (state.adminData?.audits || []);
    const a = pool.find(x => String(x.id) === String(auditId));
    if (!a) return;
    let formattedMeta = "Không có dữ liệu chi tiết.";
    if (a.metadataJson) {
      try { formattedMeta = JSON.stringify(JSON.parse(a.metadataJson), null, 2); }
      catch { formattedMeta = a.metadataJson; }
    }
    document.getElementById("admin-detail-content").innerHTML = `
      <div class="modal-header border-bottom">
        <div>
          <span class="eyebrow">NHẬT KÝ HỆ THỐNG #${esc(a.id)} · UC-42</span>
          <h2 class="modal-title">${esc(a.action)}</h2>
        </div>
        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
      </div>
      <div class="modal-body small">
        <div class="detail-section">
          <h6>Thông tin sự kiện</h6>
          <div class="d-grid gap-1">
            <div class="d-flex justify-content-between"><span class="text-muted">Thời gian:</span><strong>${formatDateTime(a.createdAt)}</strong></div>
            <div class="d-flex justify-content-between"><span class="text-muted">Người thực hiện:</span><strong>${esc(a.actorEmail || "Hệ thống")}</strong></div>
            <div class="d-flex justify-content-between"><span class="text-muted">Đối tượng:</span><span>${esc(a.targetEntity || "—")} ${a.targetEntityId ? `(${esc(a.targetEntityId)})` : ""}</span></div>
            <div class="d-flex justify-content-between"><span class="text-muted">Địa chỉ IP:</span><code>${esc(a.ipAddress || "—")}</code></div>
            <div class="d-flex justify-content-between"><span class="text-muted">User-Agent:</span><span class="text-muted text-end" style="max-width:420px;word-break:break-word">${esc(a.userAgent || "—")}</span></div>
          </div>
        </div>
        <div class="detail-section mb-0">
          <h6>Metadata JSON</h6>
          <pre class="admin-meta-pre">${esc(formattedMeta)}</pre>
        </div>
      </div>`;
    modals.adminDetail.show();
  }

  function render() {
    const isSysAdmin = state.user?.systemRole === "SystemAdmin";
    if (isSysAdmin) {
      state.activeView = "admin";
      document.getElementById("view-content").innerHTML = renderAdmin();
      const adminTabTitles = {
        overview: "Tổng quan hệ thống",
        users: "Quản lý tài khoản",
        workspaces: "Quản lý Workspaces",
        projects: "Quản lý Dự án",
        announcements: "Thông báo hệ thống",
        ml: "Mô hình ML",
        audits: "Nhật ký hệ thống"
      };
      const d = state.adminData?.dashboard;
      document.getElementById("breadcrumb-workspace").textContent = "Aligno Admin";
      document.getElementById("breadcrumb-current").textContent = adminTabTitles[state.adminUi.activeTab] || "Quản trị hệ thống";
      const uCountEl = document.getElementById("admin-nav-users-count");
      const wCountEl = document.getElementById("admin-nav-ws-count");
      const pCountEl = document.getElementById("admin-nav-prj-count");
      if (uCountEl && d) uCountEl.textContent = d.totalUsers || 0;
      if (wCountEl && d) wCountEl.textContent = (d.totalWorkspaces || 0) + (d.deletedWorkspaces || 0);
      if (pCountEl && d) pCountEl.textContent = (d.totalProjects || 0) + (d.deletedProjects || 0);
      document.querySelectorAll("#admin-side-nav .nav-link").forEach(link => {
        link.classList.toggle("active", link.dataset.adminTab === state.adminUi.activeTab);
      });
      return;
    }

    const renderers = {
      overview: renderOverview,
      board: renderBoard,
      backlog: renderBacklog,
      "my-tasks": renderMyTasks,
      reports: renderReports,
      settings: renderSettings,
      admin: renderAdmin
    };
    document.getElementById("view-content").innerHTML = (renderers[state.activeView] || renderOverview)();
    document.getElementById("breadcrumb-current").textContent = viewTitles[state.activeView] || "Tổng quan";
    document.querySelectorAll("#user-side-nav .nav-link").forEach(link => {
      link.classList.toggle("active", link.dataset.view === state.activeView);
    });
    if (state.activeView === "board" && state.highlightTaskId) {
      const targetId = state.highlightTaskId;
      requestAnimationFrame(() => {
        const card = document.querySelector(`.task-card[data-task-id="${targetId}"]`);
        if (card) card.scrollIntoView({ behavior: "smooth", block: "center" });
      });
      setTimeout(() => {
        if (state.highlightTaskId === targetId) state.highlightTaskId = null;
      }, 2800);
    }
  }

  async function setView(view) {
    if (!viewTitles[view]) return;
    state.activeView = view;
    document.getElementById("sidebar").classList.remove("open");
    document.getElementById("sidebar-backdrop").classList.remove("visible");
    await loadCurrentViewData();
    render();
    window.scrollTo({ top: 0, behavior: "smooth" });
  }

  // --- Full Task Detail Modal ---
  async function openTaskDetail(taskId) {
    try {
      state.openTaskId = taskId;
      state.editingTask = false;
      rt.joinTask(taskId).catch(() => {});
      await refreshOpenTaskDetail();
      modals.taskDetail.show();
    } catch (err) {
      handleError(err);
    }
  }

  async function refreshOpenTaskDetail() {
    if (!state.openTaskId) return;
    const taskId = state.openTaskId;
    const [detailRes, commentsRes, attachRes] = await Promise.all([
      api.get(`/tasks/${taskId}`),
      api.get(`/tasks/${taskId}/comments?page=1&pageSize=50`),
      api.get(`/tasks/${taskId}/attachments`)
    ]);
    const [logsRes, actRes, riskRes] = await Promise.all([
      api.get(`/tasks/${taskId}/time-logs`),
      api.get(`/tasks/${taskId}/activities?page=1&pageSize=20`),
      detailRes.data.status !== "Done" && detailRes.data.status !== "Cancelled"
        ? api.get(`/tasks/${taskId}/ml/risk`).catch(() => ({ data: null }))
        : Promise.resolve({ data: null })
    ]);
    const pid = detailRes.data.projectId;
    const needsProjectMeta = pid && (pid !== state.activeProjectId || !state.projectMembers.length || !state.projectTasks.length);
    if (needsProjectMeta) {
      const [tasksRes, labelsRes, membersRes] = await Promise.all([
        api.get(`/projects/${pid}/tasks?page=1&pageSize=100`).catch(() => ({ data: [] })),
        api.get(`/projects/${pid}/labels`).catch(() => ({ data: [] })),
        api.get(`/projects/${pid}/members`).catch(() => ({ data: state.projectMembers }))
      ]);
      state.projectTasks = tasksRes.data || [];
      state.projectLabels = labelsRes.data || [];
      state.projectMembers = membersRes.data || state.projectMembers;
    }
    state.openTaskDetail = {
      task: detailRes.data,
      comments: commentsRes.data || [],
      attachments: attachRes.data || [],
      timeLogs: logsRes.data || [],
      activities: actRes.data || [],
      mlRisk: riskRes.data || null
    };
    renderTaskDetailModal();
  }

  function renderTaskDetailModal() {
    const d = state.openTaskDetail;
    if (!d) return;
    const t = d.task;
    const taskProject = state.projects.find(p => p.id === t.projectId);
    const archived = taskProject ? taskProject.status === "Archived" : isProjectArchived();
    const taskRole = t.currentUserRole || currentProjectRole();
    const isTaskPm = taskRole === "ProjectManager";
    const isTaskMemberOrAbove = taskRole === "ProjectManager" || taskRole === "TeamMember";
    const canEdit = isTaskMemberOrAbove && !archived && !t.isLocked;
    const canReview = isTaskPm && !archived && !t.isLocked;

    let reviewBar = "";
    if (t.isLocked) {
      reviewBar = `<div class="alert alert-secondary py-2 px-3 small mb-3"><i class="bi bi-lock-fill me-1"></i>Công việc đã hoàn tất trong Sprint đã đóng và bị khóa chỉnh sửa.</div>`;
    } else if (t.status === "InReview") {
      reviewBar = canReview
        ? `<div class="alert alert-warning d-flex flex-wrap align-items-center justify-content-between gap-2 py-2 px-3 mb-3">
            <span class="small"><strong>Thành viên đã đánh dấu hoàn thành — Chờ PM kiểm duyệt nội dung</strong></span>
            <div class="d-flex gap-2">
              <button type="button" class="btn btn-sm btn-success" data-approve-task="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-circle me-1"></i>Duyệt hoàn thành (Done)</button>
              <button type="button" class="btn btn-sm btn-danger" data-open-reject="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-x-circle me-1"></i>Từ chối (Yêu cầu sửa lại)</button>
            </div>
          </div>`
        : `<div class="alert alert-warning py-2 px-3 small mb-3"><i class="bi bi-hourglass-split me-1"></i>Bạn đã đánh dấu hoàn thành — đang chờ <strong>Project Manager</strong> kiểm duyệt nội dung để chuyển sang <strong>Done</strong>.</div>`;
    } else if (t.status === "Done") {
      reviewBar = canReview
        ? `<div class="alert alert-success d-flex align-items-center justify-content-between py-2 px-3 mb-3">
            <span class="small"><i class="bi bi-check-circle-fill me-1"></i>Đã được duyệt bởi <strong>${esc(t.reviewedBy?.fullName || "PM")}</strong> (${formatDateTime(t.completedAt)}).</span>
            <button type="button" class="btn btn-sm btn-outline-secondary" data-reopen-task="${esc(t.id)}" data-rv="${esc(t.rowVersion)}">Mở lại (Reopen)</button>
          </div>`
        : `<div class="alert alert-success py-2 px-3 small mb-3"><i class="bi bi-check-circle-fill me-1"></i>Công việc đã được <strong>${esc(t.reviewedBy?.fullName || "PM")}</strong> duyệt hoàn thành (Done).</div>`;
    } else if (canEdit && t.status !== "Cancelled") {
      reviewBar = `<div class="d-flex flex-wrap gap-2 mb-3">
        <button type="button" class="btn btn-sm btn-warning" data-submit-review="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-square me-1"></i>Đánh dấu hoàn thành (Gửi PM duyệt)</button>
      </div>`;
    }

    const todayStr = new Date().toISOString().slice(0, 10);
    const eligibleAssignees = state.projectMembers.filter(m => m.role !== "Viewer");
    const taskLabelIds = new Set((t.labels || []).map(l => l.id));
    const depCandidates = (state.projectTasks || []).filter(other => other.id !== t.id && !(t.dependencies || []).some(dp => dp.dependsOnTaskId === other.id));
    const dueDateValue = t.dueDate ? new Date(t.dueDate).toISOString().slice(0, 10) : "";

    const editFormHtml = `
      <form id="task-edit-form" data-task-id="${esc(t.id)}" data-rv="${esc(t.rowVersion)}" class="detail-section border-primary">
        <div class="d-flex justify-content-between align-items-center mb-2">
          <h6 class="mb-0 text-primary"><i class="bi bi-pencil-square me-1"></i>Chỉnh sửa công việc</h6>
          <button type="button" class="btn btn-sm btn-light" id="btn-cancel-edit-task">Hủy</button>
        </div>
        <div class="mb-2">
          <label class="form-label">Tiêu đề</label>
          <input class="form-control form-control-sm" id="edit-task-title" value="${esc(t.title)}" maxlength="255" required>
        </div>
        <div class="mb-2">
          <label class="form-label">Mô tả</label>
          <textarea class="form-control form-control-sm" id="edit-task-desc" rows="3">${esc(t.description || "")}</textarea>
        </div>
        <div class="row g-2 mb-2">
          <div class="col-6">
            <label class="form-label">Loại</label>
            <select class="form-select form-select-sm" id="edit-task-type">
              <option value="Task" ${t.taskType === "Task" ? "selected" : ""}>Task</option>
              <option value="Story" ${t.taskType === "Story" ? "selected" : ""}>Story</option>
              <option value="Bug" ${t.taskType === "Bug" ? "selected" : ""}>Bug</option>
            </select>
          </div>
          <div class="col-6">
            <label class="form-label">Ưu tiên</label>
            <select class="form-select form-select-sm" id="edit-task-priority">
              <option value="Low" ${t.priority === "Low" ? "selected" : ""}>Thấp</option>
              <option value="Medium" ${t.priority === "Medium" ? "selected" : ""}>Trung bình</option>
              <option value="High" ${t.priority === "High" ? "selected" : ""}>Cao</option>
              <option value="Urgent" ${t.priority === "Urgent" ? "selected" : ""}>Khẩn cấp</option>
            </select>
          </div>
        </div>
        <div class="row g-2 mb-2">
          <div class="col-6">
            <label class="form-label">Người phụ trách</label>
            <select class="form-select form-select-sm" id="edit-task-assignee">
              <option value="">-- Chưa gán --</option>
              ${eligibleAssignees.map(m => `<option value="${esc(m.userId)}" ${t.assignee?.id === m.userId ? "selected" : ""}>${esc(m.fullName)}</option>`).join("")}
            </select>
          </div>
          <div class="col-6">
            <label class="form-label">Hạn chót</label>
            <input type="date" class="form-control form-control-sm" id="edit-task-due" value="${dueDateValue}">
          </div>
        </div>
        <div class="mb-3">
          <label class="form-label">Nhãn (Labels)</label>
          <div class="d-flex flex-wrap gap-2">
            ${(state.projectLabels || []).map(l => `
              <label class="d-inline-flex align-items-center gap-1 px-2 py-1 rounded border small" style="cursor:pointer;background:${esc(l.colorHex)}12;color:${esc(l.colorHex)}">
                <input type="checkbox" class="form-check-input mt-0 edit-task-label-cb" value="${esc(l.id)}" ${taskLabelIds.has(l.id) ? "checked" : ""}>
                ${esc(l.name)}
              </label>`).join("") || `<span class="small text-muted">Chưa có nhãn nào trong dự án.</span>`}
          </div>
        </div>
        <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-check2 me-1"></i>Lưu thay đổi</button>
      </form>`;

    const advCounts = [];
    if ((t.dependencies || []).length) advCounts.push(`${t.dependencies.length} phụ thuộc`);
    if (d.timeLogs.length) advCounts.push(`${formatMinutes(t.totalLoggedMinutes)}`);
    advCounts.push(`${d.activities.length} lịch sử`);

    document.getElementById("task-detail-content").innerHTML = `
      <div class="modal-header border-bottom">
        <div>
          <span class="eyebrow">${esc(t.taskCode)} · ${esc(typeLabels[t.taskType] || t.taskType)} · <span class="status-pill ${esc(t.status)}">${esc(statusLabels[t.status] || t.status)}</span></span>
          <h2 class="modal-title">${esc(t.title)}</h2>
        </div>
        <div class="d-flex align-items-center gap-2">
          ${canEdit ? `<button type="button" class="btn btn-sm ${state.editingTask ? "btn-primary" : "btn-outline-primary"}" id="btn-toggle-edit-task" title="Chỉnh sửa thông tin Task"><i class="bi bi-pencil me-1"></i>Sửa</button>` : ""}
          ${isTaskPm && !archived && !t.isLocked ? `<button type="button" class="btn btn-sm btn-outline-danger" data-delete-task="${esc(t.id)}" title="Xóa mềm công việc"><i class="bi bi-trash"></i></button>` : ""}
          <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
        </div>
      </div>
      <div class="modal-body">
        ${reviewBar}
        ${state.editingTask && canEdit ? editFormHtml : ""}
        <div class="task-detail-grid">
          <div>
            <div class="detail-section">
              <h6>Mô tả &amp; Nhãn</h6>
              <div class="d-flex flex-wrap gap-1 mb-2">
                ${(t.labels || []).map(l => `<span class="task-tag" style="background:${esc(l.colorHex)}18;color:${esc(l.colorHex)}">${esc(l.name)}</span>`).join("") || `<span class="small text-muted">Chưa gắn nhãn</span>`}
              </div>
              <p class="mb-0 small" style="white-space:pre-wrap">${esc(t.description || "Chưa có mô tả chi tiết.")}</p>
            </div>

            <div class="detail-section">
              <h6>Đầu việc con / Subtasks (${t.subtasks.filter(s => s.isCompleted).length}/${t.subtasks.length})</h6>
              <div class="mb-2">
                ${t.subtasks.map(s => `
                  <div class="d-flex align-items-center justify-content-between py-1 border-bottom">
                    <label class="d-flex align-items-center gap-2 small mb-0" style="cursor:pointer">
                      <input type="checkbox" class="form-check-input mt-0" data-toggle-subtask="${esc(s.id)}" data-task-id="${esc(t.id)}" ${s.isCompleted ? "checked" : ""} ${canEdit ? "" : "disabled"}>
                      <span class="${s.isCompleted ? "text-decoration-line-through text-muted" : ""}">${esc(s.title)}</span>
                    </label>
                    ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-subtask="${esc(s.id)}" data-task-id="${esc(t.id)}"><i class="bi bi-x"></i></button>` : ""}
                  </div>`).join("") || `<div class="small text-muted">Chưa có Subtask.</div>`}
              </div>
              ${canEdit ? `<form class="d-flex gap-2 mt-2" id="subtask-add-form" data-task-id="${esc(t.id)}">
                <input class="form-control form-control-sm" id="subtask-title-input" placeholder="Thêm đầu việc con..." required>
                <button class="btn btn-sm btn-primary" type="submit">Thêm</button>
              </form>` : ""}
            </div>

            <div class="detail-section">
              <h6>Tệp đính kèm minh chứng (${d.attachments.length})</h6>
              <div class="mb-2">
                ${d.attachments.map(a => `
                  <div class="d-flex align-items-center justify-content-between py-1 border-bottom small">
                    <button type="button" class="btn btn-link btn-sm p-0 text-decoration-none" data-download-att="${esc(a.id)}" data-att-name="${esc(a.fileName)}">
                      <i class="bi bi-paperclip me-1"></i>${esc(a.fileName)} <span class="text-muted">(${(a.fileSizeBytes / 1024).toFixed(1)} KB)</span>
                    </button>
                    ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-att="${esc(a.id)}"><i class="bi bi-trash"></i></button>` : ""}
                  </div>`).join("") || `<div class="small text-muted">Chưa có tệp đính kèm.</div>`}
              </div>
              ${canEdit ? `<div class="d-flex gap-2 mt-2">
                <input type="file" class="form-control form-control-sm" id="att-file-input">
                <button type="button" class="btn btn-sm btn-light" id="btn-upload-att" data-task-id="${esc(t.id)}">Tải lên</button>
              </div>` : ""}
            </div>

            <div class="detail-section mb-0">
              <h6>Thảo luận &amp; @mention (${d.comments.length})</h6>
              <div id="typing-indicator" class="small text-primary mb-1 d-none"></div>
              <div class="mb-2">
                ${d.comments.map(c => `
                  <div class="comment-item ${c.isSystemComment ? "system-comment" : ""}">
                    <div class="d-flex justify-content-between mb-1">
                      <strong>${esc(c.author.fullName)} ${c.isSystemComment ? `<span class="badge bg-danger-subtle text-danger ms-1">Hệ thống</span>` : ""}</strong>
                      <small class="text-muted">${formatDateTime(c.createdAt)}</small>
                    </div>
                    <div style="white-space:pre-wrap">${esc(c.content)}</div>
                  </div>`).join("") || `<div class="small text-muted">Chưa có bình luận nào.</div>`}
              </div>
              ${!archived ? `<form id="comment-add-form" data-task-id="${esc(t.id)}">
                <textarea class="form-control form-control-sm mb-2" id="comment-content-input" rows="2" placeholder="Viết bình luận..." required></textarea>
                <button type="submit" class="btn btn-sm btn-primary">Gửi bình luận</button>
              </form>` : ""}
            </div>
          </div>

          <div>
            <div class="detail-section">
              <h6>Thông tin chính</h6>
              <div class="small d-grid gap-2">
                <div class="d-flex justify-content-between"><span class="text-muted">Phụ trách:</span><strong>${esc(t.assignee?.fullName || "Chưa gán")}</strong></div>
                <div class="d-flex justify-content-between"><span class="text-muted">Hạn chót:</span><strong>${formatDateShort(t.dueDate)}</strong></div>
                <div class="d-flex justify-content-between"><span class="text-muted">Ưu tiên:</span><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></div>
                <div class="d-flex justify-content-between"><span class="text-muted">Người tạo:</span><span>${esc(t.reporter.fullName)}</span></div>
                ${t.reopenCount > 0 ? `<div class="d-flex justify-content-between"><span class="text-muted">Số lần sửa lại:</span><span class="text-warning fw-bold">${t.reopenCount}</span></div>` : ""}
              </div>
            </div>

            ${d.mlRisk ? `<div class="detail-section ml-risk-box">
              <div class="d-flex align-items-center justify-content-between mb-2">
                <h6 class="mb-0"><i class="bi bi-cpu text-primary me-1"></i>Phân tích rủi ro ML</h6>
                <span class="ml-risk-badge ${esc(d.mlRisk.delayRiskLevel)}">Trễ ${Math.round((d.mlRisk.delayProbability || 0) * 100)}%</span>
              </div>
              <div class="d-flex justify-content-between small mb-2">
                <span class="text-muted">Nguy cơ bị PM từ chối:</span>
                <span class="ml-risk-badge ${esc(d.mlRisk.rejectionRiskLevel)}">${Math.round((d.mlRisk.rejectionProbability || 0) * 100)}%</span>
              </div>
              <ul class="small text-muted ps-3 mb-0 d-grid gap-1">
                ${(d.mlRisk.topReasons || []).map(rf => `<li>${esc(rf.label)}</li>`).join("")}
              </ul>
            </div>` : ""}

            ${t.reviews.length ? `<div class="detail-section">
              <h6>Lịch sử kiểm duyệt (${t.reviews.length})</h6>
              ${t.reviews.map(r => `
                <div class="small py-1 border-bottom">
                  <div><span class="status-pill ${r.decision === "Approved" ? "Done" : (r.decision === "Rejected" ? "Blocked" : "InReview")}">${esc(r.decision)}</span> <strong>${esc(r.reviewer?.fullName || "Chờ PM")}</strong></div>
                  ${r.reviewNote ? `<div class="text-muted mt-1">${esc(r.reviewNote)}</div>` : ""}
                  <div class="text-muted" style="font-size:11px">Nộp bởi ${esc(r.submittedBy.fullName)} · ${formatDateTime(r.submittedAt)}</div>
                </div>`).join("")}
            </div>` : ""}

            <details class="advanced-details">
              <summary>Mở rộng <span class="text-muted fw-normal">(${esc(advCounts.join(" · "))})</span></summary>
              <div class="advanced-details-body">
                <div class="detail-section mb-2">
                  <h6>Phụ thuộc công việc (${(t.dependencies || []).length})</h6>
                  <div class="mb-2">
                    ${(t.dependencies || []).map(dp => `
                      <div class="d-flex align-items-center justify-content-between py-1 border-bottom small">
                        <span class="clickable-row" data-open-task="${esc(dp.dependsOnTaskId)}">
                          <span class="badge bg-secondary-subtle text-secondary me-1">${esc(dp.dependencyType)}</span>
                          <strong>${esc(dp.dependsOnTaskCode)}</strong> — ${esc(dp.dependsOnTaskTitle)}
                        </span>
                        ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-dep="${esc(dp.id)}" data-task-id="${esc(t.id)}"><i class="bi bi-x"></i></button>` : ""}
                      </div>`).join("") || `<div class="small text-muted">Chưa có liên kết phụ thuộc.</div>`}
                  </div>
                  ${canEdit && depCandidates.length ? `<form id="dep-add-form" data-task-id="${esc(t.id)}" class="d-flex gap-1 mt-2">
                    <select class="form-select form-select-sm" style="width:115px" id="dep-type-select">
                      <option value="BlockedBy">Bị chặn bởi</option>
                      <option value="RelatesTo">Liên quan</option>
                    </select>
                    <select class="form-select form-select-sm flex-fill" id="dep-target-select">
                      ${depCandidates.map(other => `<option value="${esc(other.id)}">${esc(other.taskCode)} — ${esc(other.title)}</option>`).join("")}
                    </select>
                    <button type="submit" class="btn btn-sm btn-outline-primary text-nowrap">Gắn</button>
                  </form>` : ""}
                </div>

                <div class="detail-section mb-2">
                  <div class="d-flex justify-content-between align-items-center mb-2">
                    <h6 class="mb-0">Giờ làm (${formatMinutes(t.totalLoggedMinutes)})</h6>
                    ${canEdit && t.status !== "Done" && t.status !== "Cancelled" ? `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" data-start-timer="${esc(t.id)}"><i class="bi bi-stopwatch me-1"></i>Bấm giờ</button>` : ""}
                  </div>
                  <div class="mb-2 small">
                    ${d.timeLogs.map(tl => `
                      <div class="d-flex justify-content-between py-1 border-bottom">
                        <div><strong>${esc(tl.user.fullName)}</strong> · ${formatMinutes(tl.durationMinutes)}<div class="text-muted" style="font-size:11px">${esc(tl.workDate)} · ${esc(tl.source)} ${tl.description ? `· ${esc(tl.description)}` : ""}</div></div>
                        ${!tl.isLocked && tl.user.id === state.user?.id ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-timelog="${esc(tl.id)}"><i class="bi bi-x"></i></button>` : ""}
                      </div>`).join("") || `<div class="text-muted">Chưa có nhật ký giờ làm.</div>`}
                  </div>
                  ${canEdit ? `<form id="timelog-add-form" data-task-id="${esc(t.id)}" class="mt-2 d-grid gap-2">
                    <div class="row g-1">
                      <div class="col-6"><input type="date" class="form-control form-control-sm" id="tl-date" value="${todayStr}" required></div>
                      <div class="col-6"><input type="number" class="form-control form-control-sm" id="tl-mins" min="1" placeholder="Số phút (VD: 45)" required></div>
                    </div>
                    <input class="form-control form-control-sm" id="tl-desc" placeholder="Ghi chú nội dung đã làm...">
                    <button type="submit" class="btn btn-sm btn-outline-primary">Lưu giờ làm</button>
                  </form>` : ""}
                </div>

                <div class="detail-section mb-0">
                  <h6>Lịch sử hoạt động (${d.activities.length})</h6>
                  <div style="max-height:170px;overflow-y:auto">
                    ${d.activities.map(a => `<div class="small py-1 border-bottom"><strong>${esc(a.actor?.fullName || "Hệ thống")}</strong> ${esc(formatActivityLabel(a.actionType))}<div class="text-muted" style="font-size:11px">${formatDateTime(a.createdAt)}</div></div>`).join("")}
                  </div>
                </div>
              </div>
            </details>
          </div>
        </div>
      </div>`;
  }

  // --- Modals Setup ---
  async function prepareCreateTaskModal() {
    const prj = currentProject();
    if (!prj) return;
    document.getElementById("task-form").reset();
    document.getElementById("task-ml-estimate-hours").value = "";
    document.getElementById("task-ml-story-points").value = "";
    state.taskModalMlSuggestion = null;
    const mlBox = document.getElementById("task-ml-suggest-box");
    if (mlBox) { mlBox.classList.add("d-none"); mlBox.innerHTML = ""; }
    document.getElementById("task-modal-eyebrow").textContent = `${prj.name.toUpperCase()} (${prj.projectKey})`;

    // Always refresh project members & sprints so newly added/accepted teammates appear immediately
    try {
      const [membersRes, sprintsRes] = await Promise.all([
        api.get(`/projects/${prj.id}/members`),
        api.get(`/projects/${prj.id}/sprints`)
      ]);
      state.projectMembers = membersRes.data || [];
      state.sprints = sprintsRes.data || [];
    } catch {}

    // Only PM & TeamMember are eligible Assignees (BR-02)
    const eligible = state.projectMembers.filter(m => m.role !== "Viewer");
    document.getElementById("task-assignee").innerHTML = `<option value="">-- Chưa phân công --</option>` +
      eligible.map(m => `<option value="${esc(m.userId)}" ${m.userId === state.user?.id ? "selected" : ""}>${esc(m.fullName)} (${esc(roleLabels[m.role] || m.role)})</option>`).join("");

    modals.createTask.show();
  }

  async function openCompleteSprintModal(sprintId) {
    try {
      const res = await api.get(`/sprints/${sprintId}/completion-preview`);
      const p = res.data;
      document.getElementById("complete-sprint-title").textContent = `Hoàn tất: ${p.sprintName}`;
      const body = document.getElementById("complete-sprint-body");
      body.dataset.sprintId = sprintId;

      if (p.incompleteTaskCount === 0) {
        body.innerHTML = `<div class="alert alert-success small">Tuyệt vời! Toàn bộ <strong>${p.doneTaskCount} công việc (${p.doneStoryPoints} điểm)</strong> đều đã đạt chuẩn Done. Nhấn xác nhận để chốt Sprint &amp; khóa dữ liệu báo cáo.</div>`;
      } else {
        const plannedOpts = (p.availablePlannedSprints || []).map(s => `<option value="${esc(s.id)}">${esc(s.name)} (${esc(s.startDate)} → ${esc(s.endDate)})</option>`).join("");
        body.innerHTML = `
          <div class="alert alert-info small">Đã hoàn thành: <strong>${p.doneTaskCount} việc (${p.doneStoryPoints} điểm)</strong> · Chưa hoàn thành: <strong>${p.incompleteTaskCount} việc (${p.incompleteStoryPoints} điểm)</strong>.</div>
          <label class="form-label">Chọn đích chuyển tiếp cho ${p.incompleteTaskCount} việc chưa Done (bắt buộc theo BR-06)</label>
          <select class="form-select mb-3" id="carryover-action">
            <option value="MoveToBacklog">Chuyển trả về Product Backlog</option>
            ${plannedOpts ? `<option value="MoveToSprint">Chuyển sang Sprint Planned kế tiếp</option>` : ""}
          </select>
          ${plannedOpts ? `<div id="carryover-target-wrap" class="d-none">
            <label class="form-label">Chọn Sprint đích</label>
            <select class="form-select" id="carryover-target-sprint">${plannedOpts}</select>
          </div>` : ""}`;

        const actSelect = document.getElementById("carryover-action");
        actSelect?.addEventListener("change", () => {
          document.getElementById("carryover-target-wrap")?.classList.toggle("d-none", actSelect.value !== "MoveToSprint");
        });
      }
      modals.completeSprint.show();
    } catch (err) {
      handleError(err);
    }
  }

  function openAccountModal() {
    const u = state.user;
    if (!u) return;
    const selectedTimeZone = u.timeZone || "Asia/Ho_Chi_Minh";
    const hasSelectedTimeZone = timeZoneOptions.some(([value]) => value === selectedTimeZone);
    const timeZoneChoices = [
      ...(!hasSelectedTimeZone ? [[selectedTimeZone, `${selectedTimeZone} (đang dùng)`]] : []),
      ...timeZoneOptions
    ];
    document.getElementById("account-modal-body").innerHTML = `
      <div class="d-flex align-items-center gap-3 mb-3 p-3 rounded border bg-light">
        <span class="avatar avatar-user" style="width:44px;height:44px;font-size:15px">${esc(initials(u.fullName))}</span>
        <div>
          <strong class="d-block">${esc(u.fullName)}</strong>
          <small class="text-muted">${esc(u.email)} · ${esc(u.systemRole)}</small>
        </div>
      </div>

      <form id="profile-update-form" class="detail-section">
        <h6>Cập nhật hồ sơ cá nhân</h6>
        <div class="mb-2">
          <label class="form-label">Họ và tên</label>
          <input class="form-control form-control-sm" id="prof-fullname" value="${esc(u.fullName)}" maxlength="150" required>
        </div>
        <div class="row g-2 mb-2">
          <div class="col-6">
            <label class="form-label">Chức danh</label>
            <input class="form-control form-control-sm" id="prof-jobtitle" value="${esc(u.jobTitle || "")}" maxlength="100" placeholder="Developer / PM / QA">
          </div>
          <div class="col-6">
            <label class="form-label">Múi giờ</label>
            <select class="form-select form-select-sm" id="prof-tz" required>
              ${timeZoneChoices.map(([value, label]) => `<option value="${esc(value)}" ${value === selectedTimeZone ? "selected" : ""}>${esc(label)}</option>`).join("")}
            </select>
          </div>
        </div>
        <button type="submit" class="btn btn-sm btn-primary">Lưu hồ sơ</button>
      </form>

      <form id="password-change-form" class="detail-section">
        <h6>Đổi mật khẩu</h6>
        <div class="mb-2">
          <label class="form-label">Mật khẩu hiện tại</label>
          <input type="password" class="form-control form-control-sm" id="pwd-current" required>
        </div>
        <div class="mb-2">
          <label class="form-label">Mật khẩu mới (tối thiểu 6 ký tự)</label>
          <input type="password" class="form-control form-control-sm" id="pwd-new" minlength="6" required>
        </div>
        <button type="submit" class="btn btn-sm btn-outline-primary">Cập nhật mật khẩu</button>
      </form>

      <button type="button" class="btn btn-outline-danger w-100" id="modal-logout-btn"><i class="bi bi-box-arrow-right me-1"></i>Đăng xuất</button>`;
    modals.account.show();
  }

  function renderWorkspaceInvitationsList(invitations) {
    if (!invitations || !invitations.length) {
      return `<div class="mt-3 pt-2 border-top small text-muted">Chưa có lời mời nào đang chờ xử lý.</div>`;
    }
    return `<div class="mt-3 pt-2 border-top">
      <div class="small fw-bold text-muted mb-1">Lời mời đã gửi (${invitations.length})</div>
      ${invitations.slice(0, 8).map(inv => `<div class="d-flex justify-content-between align-items-center py-1 border-bottom small">
        <div><strong>${esc(inv.email)}</strong> · ${esc(inv.workspaceRole)}${inv.projectName ? ` / ${esc(inv.projectName)} (${esc(inv.projectRole)})` : ""}</div>
        <div class="d-flex align-items-center gap-2">
          <span class="status-pill ${esc(inv.status)}">${esc(inv.status)}</span>
          ${inv.status === "Pending" ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-revoke-invite="${esc(inv.id)}" title="Thu hồi"><i class="bi bi-x-circle"></i></button>` : ""}
        </div>
      </div>`).join("")}
    </div>`;
  }

  function openCreateWorkspaceModal() {
    document.getElementById("create-workspace-form")?.reset();
    modals.createWorkspace.show();
    setTimeout(() => document.getElementById("create-ws-name")?.focus(), 200);
  }

  async function openWorkspaceModal() {
    const ws = currentWorkspace();
    let members = [];
    let invitations = [];
    const isAdmin = ws && (ws.currentUserRole === "Owner" || ws.currentUserRole === "Admin");
    if (ws) {
      try {
        members = (await api.get(`/workspaces/${ws.id}/members`)).data || [];
      } catch {}
      if (isAdmin) {
        try {
          invitations = (await api.get(`/workspaces/${ws.id}/invitations`)).data || [];
        } catch {}
      }
    }

    const projectOptions = `<option value="">Chỉ vào Team (không gán dự án)</option>` +
      state.projects.map(p => `<option value="${esc(p.id)}" ${p.id === state.activeProjectId ? "selected" : ""}>${esc(p.name)} (${esc(p.projectKey)})</option>`).join("");

    document.getElementById("workspace-modal-content").innerHTML = `
      <div class="modal-header border-bottom">
        <div><span class="eyebrow">THÀNH VIÊN &amp; LỜI MỜI</span><h2 class="modal-title">${esc(ws?.name || "Chưa tham gia Team nào")}</h2></div>
        <div class="d-flex align-items-center gap-2">
          <button type="button" class="btn btn-sm btn-outline-primary text-nowrap" id="btn-modal-open-new-ws"><i class="bi bi-plus-lg me-1"></i>Tạo Team mới</button>
          <button type="button" class="btn-close" data-bs-dismiss="modal"></button>
        </div>
      </div>
      <div class="modal-body">
        ${ws ? `<div class="detail-section">
          <h6>Thành viên Team (${members.length})</h6>
          ${members.map(m => `<div class="d-flex flex-wrap align-items-center justify-content-between gap-2 py-1 border-bottom small">
            <div><strong>${esc(m.fullName)}</strong> <span class="text-muted">(${esc(m.email)})</span></div>
            <div class="d-flex align-items-center gap-1">
              ${isAdmin && m.role !== "Owner"
                ? `<select class="form-select form-select-sm" style="width:110px" data-change-ws-role="${esc(m.userId)}">
                    <option value="Member" ${m.role === "Member" ? "selected" : ""}>Member</option>
                    <option value="Admin" ${m.role === "Admin" ? "selected" : ""}>Admin</option>
                  </select>
                  <button type="button" class="btn btn-sm btn-outline-danger" data-remove-ws-member="${esc(m.userId)}" title="Gỡ khỏi Team"><i class="bi bi-person-dash"></i></button>`
                : `<span class="badge-role">${esc(m.role)}</span>`}
            </div>
          </div>`).join("")}
        </div>` : ""}

        ${isAdmin ? `<div class="detail-section">
          <h6>Mời thành viên mới qua Email</h6>
          <form id="ws-invite-form" class="d-grid gap-2">
            <div class="row g-2">
              <div class="col-7"><input class="form-control form-control-sm" id="invite-email" type="email" placeholder="email-dong-doi@congty.vn" required></div>
              <div class="col-5"><select class="form-select form-select-sm" id="invite-role"><option value="Member">Team Member</option><option value="Admin">Team Admin</option></select></div>
            </div>
            <div class="row g-2">
              <div class="col-6"><select class="form-select form-select-sm" id="invite-project">${projectOptions}</select></div>
              <div class="col-3"><select class="form-select form-select-sm" id="invite-prj-role"><option value="TeamMember">Member</option><option value="ProjectManager">PM</option><option value="Viewer">Viewer</option></select></div>
              <div class="col-3"><button class="btn btn-sm btn-primary w-100" type="submit">Gửi mời</button></div>
            </div>
          </form>
          <div id="invite-result" class="alert alert-success py-2 px-3 small mt-2 d-none"></div>
          <div id="ws-invitations-container">${renderWorkspaceInvitationsList(invitations)}</div>
        </div>` : ""}

        <div class="detail-section mb-0">
          <h6>Tham gia Team khác bằng mã lời mời</h6>
          <form id="modal-invite-check-form" class="d-flex gap-2">
            <input class="form-control form-control-sm" id="modal-invite-token" placeholder="Dán mã lời mời (Token)..." required>
            <button type="submit" class="btn btn-sm btn-outline-primary text-nowrap">Kiểm tra</button>
          </form>
          <div id="modal-invite-preview" class="mt-2"></div>
        </div>
      </div>`;
    modals.workspace.show();
  }

  // --- Wire SignalR Realtime Events ---
  function wireRealtimeListeners() {
    rt.on("Connected", () => updateRealtimeBadge(true));

    rt.on("UserPresenceChanged", payload => {
      if (payload?.projectId === state.activeProjectId) {
        state.onlineUsers = payload.onlineUsers || [];
        if (state.activeView === "board") render();
      }
    });

    const boardRefreshEvents = [
      "TaskCreated", "TaskUpdated", "TaskMoved", "TaskDeleted",
      "TaskSubmittedForReview", "TaskApproved", "TaskRejected", "TaskReopened",
      "SprintStarted", "SprintCompleted", "BacklogReordered", "ColumnUpdated",
      "CommentAdded", "CommentUpdated", "CommentDeleted", "AttachmentAdded"
    ];
    boardRefreshEvents.forEach(ev => rt.on(ev, () => scheduleRealtimeRefresh()));

    rt.on("UserTyping", payload => {
      if (payload?.taskId === state.openTaskId) {
        const el = document.getElementById("typing-indicator");
        if (!el) return;
        if (payload.isTyping) {
          el.textContent = `${payload.fullName} đang nhập bình luận...`;
          el.classList.remove("d-none");
        } else {
          el.classList.add("d-none");
        }
      }
    });

    rt.on("NotificationReceived", payload => {
      if (payload?.notification) {
        state.notifications.items = [payload.notification, ...(state.notifications.items || [])].slice(0, 20);
        state.notifications.unreadCount = payload.unreadCount ?? (state.notifications.unreadCount + 1);
        renderNotificationsChrome();
        showToast(payload.notification.title);
        loadNotifications().then(() => {
          if (state.workspaces.length === 0) render();
        });
        loadMyTasksCount();
      }
    });

    rt.on("UnreadCountUpdated", payload => {
      state.notifications.unreadCount = payload?.unreadCount ?? 0;
      renderNotificationsChrome();
    });

    rt.on("TimerStateSynced", payload => {
      setActiveTimerState(payload?.activeTimer || null);
    });

    rt.on("ForceLogout", payload => {
      api.clearSession();
      showAuthScreen(payload?.detail || "Tài khoản của bạn đã bị quản trị viên khóa.");
    });
  }

  // --- Global DOM Event Listeners ---
  function wireDomEvents() {
    window.addEventListener("aligno:auth-expired", () => showAuthScreen("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."));
    window.addEventListener("aligno:force-logout", e => showAuthScreen(e.detail?.reason || "Tài khoản đã bị khóa."));

    // Auth tabs (Login / Register) & Forgot Password flow
    document.querySelectorAll("[data-auth-tab]").forEach(btn => {
      btn.addEventListener("click", () => setAuthView(btn.dataset.authTab));
    });
    document.getElementById("btn-open-forgot")?.addEventListener("click", () => setAuthView("forgot"));
    document.getElementById("btn-have-reset-code")?.addEventListener("click", () => setAuthView("reset"));
    document.getElementById("btn-resend-reset-code")?.addEventListener("click", () => setAuthView("forgot"));
    document.getElementById("btn-back-to-login")?.addEventListener("click", () => {
      const forgotEmail = document.getElementById("forgot-email")?.value.trim() || "";
      setAuthView("login", { email: forgotEmail || undefined });
    });

    // Login form
    document.getElementById("login-form").addEventListener("submit", async e => {
      e.preventDefault();
      const errEl = document.getElementById("login-error");
      const submitBtn = e.target.querySelector('button[type="submit"]');
      const email = document.getElementById("login-email").value.trim();
      errEl.classList.add("d-none");
      if (submitBtn) submitBtn.disabled = true;
      try {
        await loginWithCredentials(email, document.getElementById("login-password").value);
      } catch (err) {
        if (err.errorCode === "ERR_EMAIL_NOT_VERIFIED" && email) {
          errEl.innerHTML = `${esc(err.message)}<div class="mt-2"><button type="button" class="btn btn-sm btn-success" id="btn-resend-verify-inline" data-email="${esc(email)}"><i class="bi bi-check2-circle me-1"></i>Kích hoạt Email ngay</button></div>`;
        } else {
          errEl.textContent = err.message;
        }
        errEl.classList.remove("d-none");
      } finally {
        if (submitBtn) submitBtn.disabled = false;
      }
    });

    // Register form (supports inline email verification button when SMTP is not configured)
    document.getElementById("register-form").addEventListener("submit", async e => {
      e.preventDefault();
      const fb = document.getElementById("register-feedback");
      const submitBtn = e.target.querySelector('button[type="submit"]');
      fb.classList.add("d-none");
      if (submitBtn) submitBtn.disabled = true;
      try {
        const regEmail = document.getElementById("reg-email").value.trim();
        const res = await api.post("/auth/register", {
          fullName: document.getElementById("reg-fullname").value.trim(),
          email: regEmail,
          password: document.getElementById("reg-password").value,
          jobTitle: document.getElementById("reg-jobtitle").value.trim() || null
        }, { auth: false });

        fb.className = "alert alert-success py-2 px-3 small";
        if (res.data.debugVerificationToken) {
          fb.innerHTML = `Đăng ký thành công! Chưa cấu hình SMTP nên bạn có thể kích hoạt trực tiếp: <div class="mt-2"><button type="button" class="btn btn-sm btn-success" id="btn-dev-verify" data-token="${esc(res.data.debugVerificationToken)}" data-email="${esc(regEmail)}"><i class="bi bi-check2-circle me-1"></i>Xác thực Email ngay</button></div>`;
        } else {
          fb.textContent = res.data.message;
        }
        fb.classList.remove("d-none");
      } catch (err) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = err.message;
        fb.classList.remove("d-none");
      } finally {
        if (submitBtn) submitBtn.disabled = false;
      }
    });

    // Forgot & Reset Password (UC-03 — Step 1: Request Code, Step 2: Set New Password)
    document.getElementById("forgot-form").addEventListener("submit", async e => {
      e.preventDefault();
      const fb = document.getElementById("forgot-feedback");
      const submitBtn = document.getElementById("btn-send-reset");
      fb.classList.add("d-none");
      if (submitBtn) submitBtn.disabled = true;
      try {
        const email = document.getElementById("forgot-email").value.trim();
        const res = await api.post("/auth/forgot-password", { email }, { auth: false });
        const devNote = res.data.debugResetToken
          ? `<div class="mt-1">Chế độ Dev (chưa cấu hình SMTP) — mã đã được điền sẵn: <code>${esc(res.data.debugResetToken)}</code></div>`
          : "";
        setAuthView("reset", {
          token: res.data.debugResetToken || "",
          infoHtml: esc(res.data.message) + devNote
        });
      } catch (err) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = err.message;
        fb.classList.remove("d-none");
      } finally {
        if (submitBtn) submitBtn.disabled = false;
      }
    });

    document.getElementById("reset-form").addEventListener("submit", async e => {
      e.preventDefault();
      const fb = document.getElementById("reset-feedback");
      const submitBtn = document.getElementById("btn-do-reset-password");
      const token = document.getElementById("reset-token").value.trim();
      const newPassword = document.getElementById("reset-new-password").value;
      const confirmPassword = document.getElementById("reset-confirm-password").value;

      if (!token) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = "Vui lòng nhập mã đặt lại mật khẩu.";
        fb.classList.remove("d-none");
        return;
      }
      if (newPassword.length < 6) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = "Mật khẩu mới phải có ít nhất 6 ký tự.";
        fb.classList.remove("d-none");
        return;
      }
      if (newPassword !== confirmPassword) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = "Mật khẩu xác nhận không khớp.";
        fb.classList.remove("d-none");
        return;
      }

      fb.classList.add("d-none");
      if (submitBtn) submitBtn.disabled = true;
      try {
        await api.post("/auth/reset-password", { token, newPassword }, { auth: false });
        const email = document.getElementById("forgot-email").value.trim();
        document.getElementById("reset-form").reset();
        setAuthView("login", {
          email: email || undefined,
          clearPassword: true,
          successMessage: "Đặt lại mật khẩu thành công! Hãy đăng nhập bằng mật khẩu mới.",
          focusPassword: true
        });
      } catch (err) {
        fb.className = "alert alert-danger py-2 px-3 small";
        fb.textContent = err.message;
        fb.classList.remove("d-none");
      } finally {
        if (submitBtn) submitBtn.disabled = false;
      }
    });

    // Workspace Switcher (+ Create New Team directly from switcher or buttons)
    document.getElementById("workspace-select").addEventListener("change", async e => {
      if (e.target.value === "__create_new__") {
        e.target.value = state.activeWorkspaceId || "";
        openCreateWorkspaceModal();
        return;
      }
      state.activeWorkspaceId = e.target.value || null;
      state.activeProjectId = null;
      state.myTasks = [];
      state.myTasksProjectFilter = "all";
      state.myTasksStatusFilter = "all";
      state.boardAssigneeFilter = "all";
      state.boardReviewOnly = false;
      state.overviewData = null;
      state.boardData = null;
      state.overviewReviewTasks = [];
      state.activities = [];
      document.getElementById("breadcrumb-workspace").textContent = currentWorkspace()?.name || "Aligno";
      await loadProjects(state.activeWorkspaceId);
      await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
      render();
    });

    document.getElementById("btn-new-workspace")?.addEventListener("click", openCreateWorkspaceModal);
    document.getElementById("btn-topbar-new-team")?.addEventListener("click", openCreateWorkspaceModal);
    document.getElementById("btn-sidebar-new-team")?.addEventListener("click", openCreateWorkspaceModal);
    document.getElementById("btn-workspace-manage")?.addEventListener("click", openWorkspaceModal);
    document.getElementById("btn-sidebar-team")?.addEventListener("click", openWorkspaceModal);
    document.getElementById("btn-new-project").addEventListener("click", () => {
      if (!state.activeWorkspaceId) {
        showToast("Hãy tạo một Team trước khi tạo dự án.", true);
        openCreateWorkspaceModal();
        return;
      }
      document.getElementById("project-form").reset();
      modals.createProject.show();
    });
    document.getElementById("btn-open-account").addEventListener("click", openAccountModal);
    document.getElementById("topbar-avatar-btn").addEventListener("click", openAccountModal);
    document.getElementById("btn-logout").addEventListener("click", logout);

    // Topbar Timer controls
    document.getElementById("btn-timer-toggle").addEventListener("click", async () => {
      if (!state.activeTimer) return;
      try {
        const res = state.activeTimer.isPaused ? await api.post("/timers/resume") : await api.post("/timers/pause");
        setActiveTimerState(res.data);
      } catch (err) { handleError(err); }
    });
    document.getElementById("btn-timer-stop").addEventListener("click", async () => {
      if (!state.activeTimer) return;
      try {
        const res = await api.post("/timers/stop", {});
        setActiveTimerState(null);
        showToast(`Đã lưu ${formatMinutes(res.data.durationMinutes)} vào ${res.data.taskCode}.`);
        await loadCurrentViewData();
        render();
      } catch (err) { handleError(err); }
    });

    // Notification Bell Popover
    document.getElementById("btn-notifications").addEventListener("click", e => {
      e.stopPropagation();
      document.getElementById("notif-popover").classList.toggle("d-none");
    });
    document.getElementById("btn-notif-read-all").addEventListener("click", async () => {
      try {
        await api.patch("/notifications/read-all");
        state.notifications.items.forEach(n => n.isRead = true);
        state.notifications.unreadCount = 0;
        renderNotificationsChrome();
      } catch (err) { handleError(err); }
    });

    // Search
    document.getElementById("global-search").addEventListener("input", async e => {
      state.searchTerm = e.target.value;
      if (["board", "backlog", "my-tasks"].includes(state.activeView)) {
        await loadCurrentViewData();
        render();
      }
    });

    // Create Task Submit
    document.getElementById("task-form").addEventListener("submit", async e => {
      e.preventDefault();
      if (!state.activeProjectId) return;
      try {
        const due = document.getElementById("task-due").value;
        const mlEstVal = document.getElementById("task-ml-estimate-hours")?.value;
        const mlPtsVal = document.getElementById("task-ml-story-points")?.value;
        const activeSp = state.sprints.find(s => s.status === "Active") || null;
        const res = await api.post(`/projects/${state.activeProjectId}/tasks`, {
          title: document.getElementById("task-title").value.trim(),
          description: document.getElementById("task-description").value.trim() || null,
          taskType: document.getElementById("task-type").value,
          priority: document.getElementById("task-priority").value,
          assigneeId: document.getElementById("task-assignee").value || null,
          sprintId: activeSp ? activeSp.id : null,
          storyPoints: mlPtsVal ? Number(mlPtsVal) : null,
          estimateHours: mlEstVal ? Number(mlEstVal) : null,
          dueDate: due ? new Date(`${due}T12:00:00Z`).toISOString() : null
        });
        modals.createTask.hide();
        showToast(`Đã tạo công việc ${res.data.taskCode}.`);
        await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
        render();
      } catch (err) { handleError(err); }
    });

    // Reject Review Submit (BR-04)
    document.getElementById("reject-form").addEventListener("submit", async e => {
      e.preventDefault();
      const taskId = document.getElementById("reject-task-id").value;
      const rv = document.getElementById("reject-task-rv").value;
      const reason = document.getElementById("reject-reason").value.trim();
      try {
        await api.post(`/tasks/${taskId}/review/reject`, { reviewNote: reason, rowVersion: rv || null });
        modals.reject.hide();
        showToast("Đã từ chối và trả công việc về In Progress.");
        await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
        render();
        if (state.openTaskId === taskId) await refreshOpenTaskDetail();
      } catch (err) { handleError(err); }
    });

    // Create Project Submit
    document.getElementById("project-form").addEventListener("submit", async e => {
      e.preventDefault();
      if (!state.activeWorkspaceId) return;
      try {
        const res = await api.post(`/workspaces/${state.activeWorkspaceId}/projects`, {
          name: document.getElementById("prj-name").value.trim(),
          projectKey: document.getElementById("prj-key").value.trim().toUpperCase(),
          visibility: document.getElementById("prj-visibility").value,
          description: document.getElementById("prj-desc").value.trim() || null
        });
        modals.createProject.hide();
        showToast(`Đã tạo dự án ${res.data.name} (${res.data.projectKey}).`);
        await loadProjects(state.activeWorkspaceId);
        await selectProject(res.data.id, true);
      } catch (err) { handleError(err); }
    });

    // Create Sprint Submit
    document.getElementById("sprint-form").addEventListener("submit", async e => {
      e.preventDefault();
      if (!state.activeProjectId) return;
      try {
        await api.post(`/projects/${state.activeProjectId}/sprints`, {
          name: document.getElementById("sprint-name").value.trim(),
          goal: document.getElementById("sprint-goal").value.trim() || null,
          startDate: document.getElementById("sprint-start").value,
          endDate: document.getElementById("sprint-end").value
        });
        modals.createSprint.hide();
        showToast("Đã tạo Sprint mới.");
        state.sprints = (await api.get(`/projects/${state.activeProjectId}/sprints`)).data || [];
        await loadCurrentViewData();
        render();
      } catch (err) { handleError(err); }
    });

    // Complete Sprint Submit
    document.getElementById("complete-sprint-form").addEventListener("submit", async e => {
      e.preventDefault();
      const body = document.getElementById("complete-sprint-body");
      const sprintId = body.dataset.sprintId;
      const action = document.getElementById("carryover-action")?.value || null;
      const targetSprintId = action === "MoveToSprint" ? (document.getElementById("carryover-target-sprint")?.value || null) : null;
      try {
        const res = await api.post(`/sprints/${sprintId}/complete`, { carryOverAction: action, targetSprintId });
        modals.completeSprint.hide();
        showToast(`Đã chốt Sprint (${res.data.lockedDoneTaskCount} việc Done khóa, ${res.data.carriedOverTaskCount} việc chuyển tiếp).`);
        await loadProjects(state.activeWorkspaceId);
        await loadCurrentViewData();
        render();
      } catch (err) { handleError(err); }
    });

    // Leave SignalR task group when detail modal closes
    document.getElementById("task-detail-modal").addEventListener("hidden.bs.modal", () => {
      if (state.openTaskId) {
        rt.leaveTask(state.openTaskId);
        state.openTaskId = null;
        state.openTaskDetail = null;
      }
    });

    // Delegated Click Events
    document.addEventListener("click", async e => {
      if (!e.target.closest(".notif-wrap")) {
        document.getElementById("notif-popover").classList.add("d-none");
      }

      const devVerifyBtn = e.target.closest("#btn-dev-verify");
      if (devVerifyBtn) {
        try {
          await api.post("/auth/verify-email", { token: devVerifyBtn.dataset.token }, { auth: false });
          const verifiedEmail = devVerifyBtn.dataset.email || "";
          setAuthView("login", {
            email: verifiedEmail || undefined,
            successMessage: "Đã xác thực Email thành công! Hãy đăng nhập để bắt đầu.",
            focusPassword: true
          });
        } catch (err) { handleError(err); }
        return;
      }

      const resendInlineBtn = e.target.closest("#btn-resend-verify-inline");
      if (resendInlineBtn) {
        resendInlineBtn.disabled = true;
        try {
          const email = resendInlineBtn.dataset.email || "";
          const res = await api.post("/auth/resend-verification", { email }, { auth: false });
          if (res.data?.debugVerificationToken) {
            await api.post("/auth/verify-email", { token: res.data.debugVerificationToken }, { auth: false });
            setAuthView("login", {
              email,
              successMessage: "Đã xác thực Email thành công! Nhấn Đăng nhập lại ngay.",
              focusPassword: true
            });
          } else {
            showToast(res.data?.message || "Đã gửi lại email kích hoạt.");
          }
        } catch (err) {
          handleError(err);
          resendInlineBtn.disabled = false;
        }
        return;
      }

      if (e.target.closest("#btn-modal-open-new-ws")) {
        modals.workspace.hide();
        openCreateWorkspaceModal();
        return;
      }

      if (e.target.closest("#empty-create-team")) {
        openCreateWorkspaceModal();
        return;
      }

      if (e.target.closest("#empty-manage-team")) {
        openWorkspaceModal();
        return;
      }

      // Accept / Decline Invitation by ID (Interactive Notifications & Pending Invites)
      const acceptInvIdBtn = e.target.closest("[data-accept-invite-id]");
      if (acceptInvIdBtn) {
        e.stopPropagation();
        acceptInvIdBtn.disabled = true;
        try {
          const res = await api.post(`/invitations/by-id/${encodeURIComponent(acceptInvIdBtn.dataset.acceptInviteId)}/accept`);
          modals.inviteDecision.hide();
          modals.workspace.hide();
          document.getElementById("notif-popover").classList.add("d-none");
          showToast(`Đã gia nhập "${res.data.workspaceName}"${res.data.projectName ? ` (${res.data.projectName})` : ""} thành công!`);
          state.activeWorkspaceId = res.data.workspaceId;
          state.activeProjectId = res.data.projectId || null;
          state.activeView = "overview";
          await loadWorkspaces();
          if (res.data.projectId && state.activeProjectId !== res.data.projectId) {
            await selectProject(res.data.projectId, false);
          }
          render();
          await loadCurrentViewData();
          render();
          await Promise.all([loadNotifications(), loadMyTasksCount()]);
        } catch (err) {
          acceptInvIdBtn.disabled = false;
          handleError(err);
        }
        return;
      }

      const declineInvIdBtn = e.target.closest("[data-decline-invite-id]");
      if (declineInvIdBtn) {
        e.stopPropagation();
        declineInvIdBtn.disabled = true;
        try {
          await api.post(`/invitations/by-id/${encodeURIComponent(declineInvIdBtn.dataset.declineInviteId)}/decline`);
          modals.inviteDecision.hide();
          showToast("Đã từ chối lời mời.");
          await loadNotifications();
          render();
        } catch (err) {
          declineInvIdBtn.disabled = false;
          handleError(err);
        }
        return;
      }

      // Accept / Decline Invitation by Token (UC-10)
      const acceptInvBtn = e.target.closest("[data-accept-invite]");
      if (acceptInvBtn) {
        try {
          const res = await api.post(`/invitations/${encodeURIComponent(acceptInvBtn.dataset.acceptInvite)}/accept`);
          state.pendingInviteToken = null;
          state.pendingInviteInfo = null;
          sessionStorage.removeItem("aligno_pending_invite");
          modals.inviteDecision.hide();
          modals.workspace.hide();
          showToast(`Đã gia nhập Team "${res.data.workspaceName}" thành công!`);
          state.activeWorkspaceId = res.data.workspaceId;
          state.activeProjectId = res.data.projectId || null;
          state.activeView = "overview";
          await loadWorkspaces();
          if (res.data.projectId && state.activeProjectId !== res.data.projectId) {
            await selectProject(res.data.projectId, false);
          }
          render();
          await loadCurrentViewData();
          render();
          await Promise.all([loadNotifications(), loadMyTasksCount()]);
        } catch (err) { handleError(err); }
        return;
      }

      const declineInvBtn = e.target.closest("[data-decline-invite]");
      if (declineInvBtn) {
        try {
          await api.post(`/invitations/${encodeURIComponent(declineInvBtn.dataset.declineInvite)}/decline`);
          state.pendingInviteToken = null;
          state.pendingInviteInfo = null;
          sessionStorage.removeItem("aligno_pending_invite");
          modals.inviteDecision.hide();
          showToast("Đã từ chối lời mời.");
          await loadNotifications();
          render();
          if (document.getElementById("modal-invite-preview")) {
            document.getElementById("modal-invite-preview").innerHTML = "";
          }
        } catch (err) { handleError(err); }
        return;
      }

      // Copy Invite Link
      const copyInvBtn = e.target.closest("[data-copy-text]");
      if (copyInvBtn) {
        try {
          await navigator.clipboard.writeText(copyInvBtn.dataset.copyText);
          showToast("Đã sao chép liên kết lời mời!");
        } catch {
          showToast("Hãy bôi đen và copy thủ công.", true);
        }
        return;
      }

      // Revoke Pending Invitation
      const revokeInvBtn = e.target.closest("[data-revoke-invite]");
      if (revokeInvBtn && state.activeWorkspaceId) {
        try {
          await api.delete(`/workspaces/${state.activeWorkspaceId}/invitations/${revokeInvBtn.dataset.revokeInvite}`);
          showToast("Đã thu hồi lời mời.");
          await openWorkspaceModal();
        } catch (err) { handleError(err); }
        return;
      }

      // Remove Workspace Member (BR-01, BR-10)
      const rmWsMemBtn = e.target.closest("[data-remove-ws-member]");
      if (rmWsMemBtn && state.activeWorkspaceId) {
        if (!window.confirm("Gỡ thành viên này khỏi Team? Các công việc chưa Done của họ sẽ chuyển về Unassigned (BR-10).")) return;
        try {
          await api.delete(`/workspaces/${state.activeWorkspaceId}/members/${rmWsMemBtn.dataset.removeWsMember}`);
          showToast("Đã gỡ thành viên khỏi Team.");
          await openWorkspaceModal();
        } catch (err) { handleError(err); }
        return;
      }

      if (e.target.closest("#modal-logout-btn")) {
        modals.account.hide();
        await logout();
        return;
      }

      const viewBtn = e.target.closest("[data-view]");
      if (viewBtn) {
        await setView(viewBtn.dataset.view);
        return;
      }

      const selectPrjBtn = e.target.closest("[data-select-project]");
      if (selectPrjBtn) {
        await selectProject(selectPrjBtn.dataset.selectProject, true);
        return;
      }

      if (e.target.closest("[data-create-task]")) {
        await prepareCreateTaskModal();
        return;
      }

      if (e.target.closest("#empty-create-project") || e.target.closest("#overview-new-project")) {
        document.getElementById("project-form").reset();
        modals.createProject.show();
        return;
      }

      if (e.target.closest("#btn-open-new-sprint")) {
        document.getElementById("sprint-form").reset();
        const today = new Date();
        const end = new Date(today.getTime() + 14 * 86400000);
        document.getElementById("sprint-start").value = today.toISOString().slice(0, 10);
        document.getElementById("sprint-end").value = end.toISOString().slice(0, 10);
        modals.createSprint.show();
        return;
      }

      // Board & My Tasks Quick Filter Pills
      if (e.target.closest("#btn-board-filter-review")) {
        state.boardReviewOnly = !state.boardReviewOnly;
        render();
        return;
      }

      const myTasksStatusBtn = e.target.closest("[data-mytasks-status]");
      if (myTasksStatusBtn) {
        state.myTasksStatusFilter = myTasksStatusBtn.dataset.mytasksStatus;
        render();
        return;
      }

      // Quick Start Task (To Do -> In Progress from Board or My Tasks)
      const startTaskBtn = e.target.closest("[data-start-task-col]");
      if (startTaskBtn) {
        e.stopPropagation();
        try {
          await api.patch(`/tasks/${startTaskBtn.dataset.taskId}/move`, {
            targetColumnId: startTaskBtn.dataset.startTaskCol,
            rowVersion: startTaskBtn.dataset.rv || null
          });
          showToast("Đã chuyển công việc sang Đang thực hiện.");
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
        } catch (err) { handleError(err); }
        return;
      }

      // Jump directly from My Tasks -> Kanban Board highlighting the task card
      const jumpBoardBtn = e.target.closest("[data-jump-board-task]");
      if (jumpBoardBtn) {
        e.stopPropagation();
        const targetTaskId = jumpBoardBtn.dataset.jumpBoardTask;
        const targetWsId = jumpBoardBtn.dataset.jumpWs;
        const targetPrjId = jumpBoardBtn.dataset.jumpPrj;
        state.highlightTaskId = targetTaskId;
        state.boardAssigneeFilter = "all";
        state.boardReviewOnly = false;
        try {
          if (targetWsId && targetWsId !== state.activeWorkspaceId) {
            state.activeWorkspaceId = targetWsId;
            const wsSelect = document.getElementById("workspace-select");
            if (wsSelect) wsSelect.value = targetWsId;
            document.getElementById("breadcrumb-workspace").textContent = currentWorkspace()?.name || "Aligno";
            await loadProjects(targetWsId);
          }
          if (targetPrjId && targetPrjId !== state.activeProjectId) {
            await selectProject(targetPrjId, false);
          }
          await setView("board");
        } catch (err) { handleError(err); }
        return;
      }

      // Quick Review & Timer buttons (stop card click propagation)
      const approveBtn = e.target.closest("[data-approve-task]");
      if (approveBtn) {
        e.stopPropagation();
        try {
          await api.post(`/tasks/${approveBtn.dataset.approveTask}/review/approve`, { rowVersion: approveBtn.dataset.rv || null });
          showToast("Đã duyệt hoàn thành công việc (Done)!");
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
          if (state.openTaskId === approveBtn.dataset.approveTask) await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const openRejectBtn = e.target.closest("[data-open-reject]");
      if (openRejectBtn) {
        e.stopPropagation();
        document.getElementById("reject-form").reset();
        document.getElementById("reject-task-id").value = openRejectBtn.dataset.openReject;
        document.getElementById("reject-task-rv").value = openRejectBtn.dataset.rv || "";
        modals.reject.show();
        return;
      }

      const submitRevBtn = e.target.closest("[data-submit-review]");
      if (submitRevBtn) {
        e.stopPropagation();
        try {
          await api.post(`/tasks/${submitRevBtn.dataset.submitReview}/submit-review`, { rowVersion: submitRevBtn.dataset.rv || null });
          showToast("Đã đánh dấu hoàn thành — đang chờ PM kiểm duyệt!");
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
          if (state.openTaskId === submitRevBtn.dataset.submitReview) await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const reopenBtn = e.target.closest("[data-reopen-task]");
      if (reopenBtn) {
        e.stopPropagation();
        try {
          await api.post(`/tasks/${reopenBtn.dataset.reopenTask}/reopen`, { rowVersion: reopenBtn.dataset.rv || null });
          showToast("Đã mở lại công việc về In Progress.");
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
          if (state.openTaskId === reopenBtn.dataset.reopenTask) await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const timerBtn = e.target.closest("[data-start-timer]");
      if (timerBtn) {
        e.stopPropagation();
        await startWorkTimer(timerBtn.dataset.startTimer);
        return;
      }

      const delTaskBtn = e.target.closest("[data-delete-task]");
      if (delTaskBtn) {
        if (!window.confirm("Bạn chắc chắn muốn xóa mềm công việc này?")) return;
        try {
          await api.delete(`/tasks/${delTaskBtn.dataset.deleteTask}`);
          modals.taskDetail.hide();
          showToast("Đã xóa mềm công việc.");
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const startSprintBtn = e.target.closest("[data-start-sprint]");
      if (startSprintBtn) {
        try {
          await api.post(`/sprints/${startSprintBtn.dataset.startSprint}/start`);
          showToast("Đã kích hoạt Sprint lên bảng Kanban!");
          await loadProjects(state.activeWorkspaceId);
          await setView("board");
        } catch (err) { handleError(err); }
        return;
      }

      const completeSprintBtn = e.target.closest("[data-open-complete-sprint]");
      if (completeSprintBtn) {
        await openCompleteSprintModal(completeSprintBtn.dataset.openCompleteSprint);
        return;
      }

      const addToSprintBtn = e.target.closest("[data-add-to-sprint]");
      if (addToSprintBtn) {
        const taskId = addToSprintBtn.dataset.addToSprint;
        const sprintId = document.querySelector(`[data-target-sprint-for="${taskId}"]`)?.value;
        if (!sprintId) return;
        try {
          await api.post(`/sprints/${sprintId}/tasks`, { taskIds: [taskId] });
          showToast("Đã đưa công việc vào Sprint.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const removeFromSprintBtn = e.target.closest("[data-remove-from-sprint]");
      if (removeFromSprintBtn) {
        e.stopPropagation();
        try {
          await api.delete(`/sprints/${removeFromSprintBtn.dataset.removeFromSprint}/tasks/${removeFromSprintBtn.dataset.taskId}`);
          showToast("Đã rút công việc về Product Backlog.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const exportBtn = e.target.closest("[data-export-report]");
      if (exportBtn && state.activeProjectId) {
        try {
          const fmt = exportBtn.dataset.exportReport;
          await api.downloadFile(`/projects/${state.activeProjectId}/reports/export?format=${fmt}`, `aligno-report.${fmt}`);
          showToast(`Đã tải xuống báo cáo .${fmt}`);
        } catch (err) { handleError(err); }
        return;
      }

      // System Admin Console Actions (UC-40..UC-43)
      const adminTabBtn = e.target.closest("[data-admin-tab]");
      if (adminTabBtn) {
        state.adminUi.activeTab = adminTabBtn.dataset.adminTab;
        document.getElementById("sidebar").classList.remove("open");
        document.getElementById("sidebar-backdrop").classList.remove("visible");
        await loadAdminData();
        render();
        window.scrollTo({ top: 0, behavior: "smooth" });
        return;
      }

      if (e.target.closest("#btn-admin-refresh")) {
        await loadAdminData();
        render();
        showToast("Đã làm mới dữ liệu quản trị hệ thống.");
        return;
      }

      const adminUserDetailBtn = e.target.closest("[data-admin-user-detail]");
      if (adminUserDetailBtn) {
        await openAdminUserDetail(adminUserDetailBtn.dataset.adminUserDetail);
        return;
      }

      const adminStatusBtn = e.target.closest("[data-admin-user-status]");
      if (adminStatusBtn) {
        const nextStatus = adminStatusBtn.dataset.nextStatus;
        let reason = null;
        if (nextStatus === "Suspended") {
          const email = adminStatusBtn.dataset.userEmail || "";
          const input = window.prompt(`Nhập lý do khóa tài khoản ${email} (để trống nếu mặc định, bấm Hủy để thôi):`, "Vi phạm quy định hệ thống");
          if (input === null) return;
          reason = input.trim() || null;
        }
        try {
          await api.patch(`/admin/users/${adminStatusBtn.dataset.adminUserStatus}/status`, { status: nextStatus, reason });
          showToast(nextStatus === "Suspended" ? "Đã khóa tài khoản & ngắt phiên đăng nhập tức thì." : "Đã kích hoạt / mở khóa tài khoản.");
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminRoleBtn = e.target.closest("[data-admin-user-role]");
      if (adminRoleBtn) {
        const nextRole = adminRoleBtn.dataset.nextRole;
        const email = adminRoleBtn.dataset.userEmail || "";
        const msg = nextRole === "SystemAdmin"
          ? `Cấp quyền Quản trị viên Hệ thống (SystemAdmin) cho ${email}?`
          : `Hạ quyền SystemAdmin của ${email} xuống tài khoản User thường?`;
        if (!window.confirm(msg)) return;
        try {
          await api.patch(`/admin/users/${adminRoleBtn.dataset.adminUserRole}/role`, { systemRole: nextRole });
          showToast(nextRole === "SystemAdmin" ? `Đã cấp quyền SystemAdmin cho ${email}.` : `Đã hạ quyền ${email} xuống User.`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminWsDetailBtn = e.target.closest("[data-admin-ws-detail]");
      if (adminWsDetailBtn) {
        await openAdminWorkspaceDetail(adminWsDetailBtn.dataset.adminWsDetail);
        return;
      }

      const adminWsDeleteBtn = e.target.closest("[data-admin-ws-delete]");
      if (adminWsDeleteBtn) {
        const wsName = adminWsDeleteBtn.dataset.wsName || "";
        const input = window.prompt(`Xóa mềm Team "${wsName}"? Nhập lý do (tùy chọn, bấm Hủy để thôi):`, "");
        if (input === null) return;
        try {
          await api.delete(`/admin/workspaces/${adminWsDeleteBtn.dataset.adminWsDelete}`, { reason: input.trim() || null });
          showToast(`Đã xóa mềm Team "${wsName}".`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminWsRestoreBtn = e.target.closest("[data-admin-ws-restore]");
      if (adminWsRestoreBtn) {
        const wsName = adminWsRestoreBtn.dataset.wsName || "";
        try {
          await api.post(`/admin/workspaces/${adminWsRestoreBtn.dataset.adminWsRestore}/restore`);
          showToast(`Đã khôi phục Team "${wsName}" thành công!`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminAuditDetailBtn = e.target.closest("[data-admin-audit-detail]");
      if (adminAuditDetailBtn) {
        openAdminAuditDetail(adminAuditDetailBtn.dataset.adminAuditDetail, adminAuditDetailBtn.dataset.auditSource);
        return;
      }

      const adminPageUsersBtn = e.target.closest("[data-admin-page-users]");
      if (adminPageUsersBtn) {
        state.adminUi.users.page = Number(adminPageUsersBtn.dataset.adminPageUsers) || 1;
        await loadAdminData();
        render();
        return;
      }

      const adminPageWsBtn = e.target.closest("[data-admin-page-ws]");
      if (adminPageWsBtn) {
        state.adminUi.workspaces.page = Number(adminPageWsBtn.dataset.adminPageWs) || 1;
        await loadAdminData();
        render();
        return;
      }

      const adminPageAuditsBtn = e.target.closest("[data-admin-page-audits]");
      if (adminPageAuditsBtn) {
        state.adminUi.audits.page = Number(adminPageAuditsBtn.dataset.adminPageAudits) || 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.closest("#btn-admin-audit-reset")) {
        state.adminUi.audits = { action: "", from: "", to: "", page: 1 };
        await loadAdminData();
        render();
        return;
      }

      // UC-45: Create User, Emergency Reset Password, Force Logout
      if (e.target.closest("#btn-admin-open-create-user")) {
        document.getElementById("admin-create-user-form")?.reset();
        modals.adminCreateUser.show();
        return;
      }

      const openResetPwdBtn = e.target.closest("[data-admin-open-reset-pwd]");
      if (openResetPwdBtn) {
        document.getElementById("admin-reset-pwd-form")?.reset();
        document.getElementById("adm-rp-user-id").value = openResetPwdBtn.dataset.adminOpenResetPwd;
        document.getElementById("adm-rp-user-label").innerHTML = `Đặt lại mật khẩu khẩn cấp cho <strong>${esc(openResetPwdBtn.dataset.userEmail || "")}</strong>. Toàn bộ phiên đăng nhập hiện tại sẽ bị thu hồi.`;
        modals.adminResetPwd.show();
        return;
      }

      const forceLogoutBtn = e.target.closest("[data-admin-force-logout]");
      if (forceLogoutBtn) {
        const email = forceLogoutBtn.dataset.userEmail || "";
        const input = window.prompt(`Buộc đăng xuất toàn bộ phiên của ${email} (tài khoản vẫn Active)? Nhập lý do (tùy chọn):`, "");
        if (input === null) return;
        try {
          const res = await api.post(`/admin/users/${forceLogoutBtn.dataset.adminForceLogout}/force-logout`, { reason: input.trim() || null });
          showToast(`Đã đăng xuất ${res.data?.revokedSessions ?? 0} phiên hoạt động của ${email}.`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      // UC-44: Global Projects Oversight Actions
      const adminPrjDetailBtn = e.target.closest("[data-admin-prj-detail]");
      if (adminPrjDetailBtn) {
        await openAdminProjectDetail(adminPrjDetailBtn.dataset.adminPrjDetail);
        return;
      }

      const adminPrjArchiveBtn = e.target.closest("[data-admin-prj-archive]");
      if (adminPrjArchiveBtn) {
        const name = adminPrjArchiveBtn.dataset.prjName || "";
        const input = window.prompt(`Lưu trữ dự án "${name}" sang chế độ Chỉ đọc (BR-14)? Lý do (tùy chọn):`, "");
        if (input === null) return;
        try {
          await api.post(`/admin/projects/${adminPrjArchiveBtn.dataset.adminPrjArchive}/archive`, { reason: input.trim() || null });
          showToast(`Đã lưu trữ dự án "${name}".`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminPrjRestoreBtn = e.target.closest("[data-admin-prj-restore]");
      if (adminPrjRestoreBtn) {
        const name = adminPrjRestoreBtn.dataset.prjName || "";
        try {
          await api.post(`/admin/projects/${adminPrjRestoreBtn.dataset.adminPrjRestore}/restore`);
          showToast(`Đã mở lại dự án "${name}" sang Active.`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminPrjDelBtn = e.target.closest("[data-admin-prj-delete]");
      if (adminPrjDelBtn) {
        const name = adminPrjDelBtn.dataset.prjName || "";
        const input = window.prompt(`Xóa mềm dự án "${name}" (BR-13)? Nhập lý do (tùy chọn):`, "");
        if (input === null) return;
        try {
          await api.delete(`/admin/projects/${adminPrjDelBtn.dataset.adminPrjDelete}`, { reason: input.trim() || null });
          showToast(`Đã xóa mềm dự án "${name}".`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminPrjUndeleteBtn = e.target.closest("[data-admin-prj-undelete]");
      if (adminPrjUndeleteBtn) {
        const name = adminPrjUndeleteBtn.dataset.prjName || "";
        try {
          await api.post(`/admin/projects/${adminPrjUndeleteBtn.dataset.adminPrjUndelete}/undelete`);
          showToast(`Đã khôi phục dự án "${name}".`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const adminPagePrjBtn = e.target.closest("[data-admin-page-projects]");
      if (adminPagePrjBtn) {
        state.adminUi.projects.page = Number(adminPagePrjBtn.dataset.adminPageProjects) || 1;
        await loadAdminData();
        render();
        return;
      }

      const adminPageAnnBtn = e.target.closest("[data-admin-page-ann]");
      if (adminPageAnnBtn) {
        state.adminUi.announcements.page = Number(adminPageAnnBtn.dataset.adminPageAnn) || 1;
        await loadAdminData();
        render();
        return;
      }

      // UC-47: Export Admin Users & Audit Logs (.xlsx / .csv)
      const exportUsersBtn = e.target.closest("[data-admin-export-users]");
      if (exportUsersBtn) {
        const fmt = exportUsersBtn.dataset.adminExportUsers || "xlsx";
        const f = state.adminUi.users;
        const p = new URLSearchParams({ format: fmt });
        if (f.search.trim()) p.set("search", f.search.trim());
        if (f.status) p.set("status", f.status);
        if (f.role) p.set("role", f.role);
        try {
          await api.downloadFile(`/admin/users/export?${p.toString()}`, `aligno-users.${fmt}`);
          showToast(`Đã tải xuống danh sách người dùng (.${fmt}).`);
        } catch (err) { handleError(err); }
        return;
      }

      const exportAuditsBtn = e.target.closest("[data-admin-export-audits]");
      if (exportAuditsBtn) {
        const fmt = exportAuditsBtn.dataset.adminExportAudits || "xlsx";
        const f = state.adminUi.audits;
        const p = new URLSearchParams({ format: fmt });
        if (f.action.trim()) p.set("action", f.action.trim());
        if (f.from) p.set("from", new Date(`${f.from}T00:00:00Z`).toISOString());
        if (f.to) p.set("to", new Date(`${f.to}T23:59:59Z`).toISOString());
        try {
          await api.downloadFile(`/admin/audit-logs/export?${p.toString()}`, `aligno-audit-logs.${fmt}`);
          showToast(`Đã tải xuống Nhật ký Hệ thống (.${fmt}).`);
        } catch (err) { handleError(err); }
        return;
      }

      // UC-49 & UC-50: ML.NET Suggest Attributes + Recommend Assignees in Create Task Modal
      const mlSuggestBtn = e.target.closest("#btn-ml-suggest-task");
      if (mlSuggestBtn) {
        if (!state.activeProjectId) return;
        const title = document.getElementById("task-title")?.value.trim() || "";
        const description = document.getElementById("task-description")?.value.trim() || null;
        if (title.length < 3) {
          showToast("Nhập tên công việc tối thiểu 3 ký tự để ML phân tích.", true);
          return;
        }
        const box = document.getElementById("task-ml-suggest-box");
        mlSuggestBtn.disabled = true;
        if (box) {
          box.classList.remove("d-none");
          box.innerHTML = `<div class="small text-muted"><i class="bi bi-cpu me-1"></i>Đang phân tích bằng ML.NET...</div>`;
        }
        try {
          const due = document.getElementById("task-due")?.value;
          const [sugRes, recRes] = await Promise.all([
            api.post(`/projects/${state.activeProjectId}/ml/suggest-task`, { title, description, subtaskCount: 0 }),
            api.post(`/projects/${state.activeProjectId}/ml/recommend-assignees`, {
              title,
              description,
              dueDate: due ? new Date(`${due}T12:00:00Z`).toISOString() : null,
              topN: 3
            }).catch(() => ({ data: { candidates: [] } }))
          ]);
          const s = sugRes.data;
          const cands = recRes.data?.candidates || [];
          state.taskModalMlSuggestion = s;
          if (box) {
            box.innerHTML = `
              <div class="d-flex flex-wrap align-items-center justify-content-between gap-2 mb-2">
                <div>
                  <strong class="text-primary"><i class="bi bi-stars me-1"></i>Đề xuất ML.NET</strong>
                  <span class="ms-2">Loại: <strong>${esc(s.suggestedTaskType)}</strong> (${s.taskTypeConfidence}%)</span>
                  <span class="ms-2">Ưu tiên: <strong class="priority-label ${esc(s.suggestedPriority)}">${esc(priorityLabels[s.suggestedPriority] || s.suggestedPriority)}</strong> (${s.priorityConfidence}%)</span>
                  <span class="ms-2">Ước lượng: <strong>~${s.predictedEstimateHours}g</strong> (${s.estimateRangeMinHours}–${s.estimateRangeMaxHours}g)</span>
                </div>
                <button type="button" class="btn btn-sm btn-primary py-0 px-2" id="btn-ml-apply-suggestion">Áp dụng</button>
              </div>
              ${cands.length ? `
                <div class="d-flex flex-wrap align-items-center gap-1">
                  <span class="small text-muted me-1">Gợi ý phụ trách:</span>
                  ${cands.map(c => `
                    <button type="button" class="ml-assignee-chip" data-ml-pick-assignee="${esc(c.userId)}"
                      title="Kỹ năng ${c.skillSimilarityScore}% · Đúng hạn ${c.predictedOnTimeRate}% · Duyệt lần 1 ${c.predictedApprovalRate}% · WIP ${c.activeTaskCount} việc&#10;${esc((c.matchReasons || []).join(' • '))}">
                      <i class="bi bi-person-check"></i>${esc(c.fullName)} · ${c.matchScore}%
                    </button>`).join("")}
                </div>` : ""}`;
          }
        } catch (err) {
          if (box) box.classList.add("d-none");
          handleError(err);
        } finally {
          mlSuggestBtn.disabled = false;
        }
        return;
      }

      if (e.target.closest("#btn-ml-apply-suggestion")) {
        const s = state.taskModalMlSuggestion;
        if (!s) return;
        const typeEl = document.getElementById("task-type");
        const prioEl = document.getElementById("task-priority");
        if (typeEl) typeEl.value = s.suggestedTaskType;
        if (prioEl) prioEl.value = s.suggestedPriority;
        const estEl = document.getElementById("task-ml-estimate-hours");
        const ptsEl = document.getElementById("task-ml-story-points");
        if (estEl) estEl.value = String(s.predictedEstimateHours);
        if (ptsEl) ptsEl.value = String(s.suggestedStoryPoints);
        showToast(`Đã áp dụng gợi ý ML (${s.suggestedTaskType} · ${priorityLabels[s.suggestedPriority] || s.suggestedPriority} · ${s.predictedEstimateHours}g).`);
        return;
      }

      const pickAssigneeBtn = e.target.closest("[data-ml-pick-assignee]");
      if (pickAssigneeBtn) {
        const uid = pickAssigneeBtn.dataset.mlPickAssignee;
        const sel = document.getElementById("task-assignee");
        if (sel && uid) {
          sel.value = uid;
          document.querySelectorAll(".ml-assignee-chip").forEach(el => el.classList.toggle("selected", el === pickAssigneeBtn));
          showToast("Đã chọn người phụ trách theo gợi ý ML.");
        }
        return;
      }

      // UC-51: System Admin MLOps Lite actions
      const mlRetrainBtn = e.target.closest("#btn-admin-ml-retrain");
      if (mlRetrainBtn) {
        mlRetrainBtn.disabled = true;
        mlRetrainBtn.innerHTML = `<i class="bi bi-arrow-repeat me-1"></i>Đang huấn luyện...`;
        try {
          await api.post("/admin/ml/retrain", {});
          showToast("Đã huấn luyện lại toàn bộ 5 mô hình ML.NET thành công!");
          await loadAdminData();
          render();
        } catch (err) {
          handleError(err);
          mlRetrainBtn.disabled = false;
          mlRetrainBtn.innerHTML = `<i class="bi bi-arrow-repeat me-1"></i>Huấn luyện lại ngay`;
        }
        return;
      }

      const mlToggleBtn = e.target.closest("[data-admin-ml-toggle]");
      if (mlToggleBtn) {
        const nextEnabled = mlToggleBtn.dataset.adminMlToggle === "true";
        try {
          await api.patch("/admin/ml/config", { enabled: nextEnabled });
          showToast(nextEnabled ? "Đã bật tính năng Machine Learning toàn hệ thống." : "Đã tạm tắt tính năng Machine Learning toàn hệ thống.");
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const mlHistPageBtn = e.target.closest("[data-admin-page-ml-history]");
      if (mlHistPageBtn) {
        state.adminUi.ml.historyPage = Number(mlHistPageBtn.dataset.adminPageMlHistory) || 1;
        await loadAdminData();
        render();
        return;
      }

      const delSubtaskBtn = e.target.closest("[data-delete-subtask]");
      if (delSubtaskBtn) {
        try {
          await api.delete(`/tasks/${delSubtaskBtn.dataset.taskId}/subtasks/${delSubtaskBtn.dataset.deleteSubtask}`);
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const dlAttBtn = e.target.closest("[data-download-att]");
      if (dlAttBtn) {
        try {
          await api.downloadFile(`/attachments/${dlAttBtn.dataset.downloadAtt}/download`, dlAttBtn.dataset.attName);
        } catch (err) { handleError(err); }
        return;
      }

      const delAttBtn = e.target.closest("[data-delete-att]");
      if (delAttBtn) {
        try {
          await api.delete(`/attachments/${delAttBtn.dataset.deleteAtt}`);
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const uploadAttBtn = e.target.closest("#btn-upload-att");
      if (uploadAttBtn) {
        const input = document.getElementById("att-file-input");
        if (!input?.files?.length) { showToast("Hãy chọn tệp cần tải lên.", true); return; }
        const fd = new FormData();
        fd.append("file", input.files[0]);
        try {
          await api.upload(`/tasks/${uploadAttBtn.dataset.taskId}/attachments`, fd);
          showToast("Đã tải tệp đính kèm thành công.");
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const delTimeLogBtn = e.target.closest("[data-delete-timelog]");
      if (delTimeLogBtn) {
        try {
          await api.delete(`/time-logs/${delTimeLogBtn.dataset.deleteTimelog}`);
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      // Toggle Inline Task Edit Form
      if (e.target.closest("#btn-toggle-edit-task")) {
        state.editingTask = !state.editingTask;
        renderTaskDetailModal();
        return;
      }
      if (e.target.closest("#btn-cancel-edit-task")) {
        state.editingTask = false;
        renderTaskDetailModal();
        return;
      }

      // Delete Task Dependency
      const delDepBtn = e.target.closest("[data-delete-dep]");
      if (delDepBtn) {
        try {
          await api.delete(`/tasks/${delDepBtn.dataset.taskId}/dependencies/${delDepBtn.dataset.deleteDep}`);
          showToast("Đã gỡ liên kết phụ thuộc.");
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      // Project Settings: Archive / Restore / Delete Project
      if (e.target.closest("#btn-archive-project") && state.activeProjectId) {
        if (!window.confirm("Lưu trữ dự án sẽ khóa toàn bộ quyền ghi sang chế độ Chỉ đọc (BR-14). Tiếp tục?")) return;
        try {
          await api.post(`/projects/${state.activeProjectId}/archive`);
          showToast("Đã lưu trữ dự án (chế độ Chỉ đọc — BR-14).");
          await loadProjects(state.activeWorkspaceId);
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }
      if ((e.target.closest("#btn-restore-project") || e.target.closest("#btn-restore-project-banner")) && state.activeProjectId) {
        try {
          await api.post(`/projects/${state.activeProjectId}/restore`);
          showToast("Đã khôi phục dự án sang trạng thái Active.");
          await loadProjects(state.activeWorkspaceId);
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }
      if (e.target.closest("#btn-delete-project") && state.activeProjectId) {
        if (!window.confirm("Bạn chắc chắn muốn xóa mềm dự án này (BR-13)?")) return;
        try {
          await api.delete(`/projects/${state.activeProjectId}`);
          showToast("Đã xóa mềm dự án.");
          state.activeProjectId = null;
          await loadProjects(state.activeWorkspaceId);
          await setView("overview");
        } catch (err) { handleError(err); }
        return;
      }

      // Project Settings: Remove Project Member (BR-10)
      const rmPrjMemBtn = e.target.closest("[data-remove-prj-member]");
      if (rmPrjMemBtn && state.activeProjectId) {
        if (!window.confirm("Gỡ thành viên khỏi dự án? Các công việc chưa Done đang giao cho họ sẽ tự chuyển về Unassigned (BR-10).")) return;
        try {
          await api.delete(`/projects/${state.activeProjectId}/members/${rmPrjMemBtn.dataset.removePrjMember}`);
          showToast("Đã gỡ thành viên khỏi dự án.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      // Project Settings: Reorder / Edit / Delete Kanban Columns (UC-21, BR-09)
      const moveColBtn = e.target.closest("[data-move-col]");
      if (moveColBtn && state.activeProjectId) {
        const colId = moveColBtn.dataset.moveCol;
        const dir = Number(moveColBtn.dataset.dir);
        const ids = (state.projectColumns || []).map(c => c.id);
        const i = ids.indexOf(colId);
        const targetIdx = i + dir;
        if (i >= 0 && targetIdx >= 0 && targetIdx < ids.length) {
          [ids[i], ids[targetIdx]] = [ids[targetIdx], ids[i]];
          try {
            await api.patch(`/projects/${state.activeProjectId}/columns/reorder`, { orderedColumnIds: ids });
            showToast("Đã cập nhật thứ tự cột Kanban.");
            await loadCurrentViewData();
            render();
          } catch (err) { handleError(err); }
        }
        return;
      }

      const editColBtn = e.target.closest("[data-edit-col]");
      if (editColBtn && state.activeProjectId) {
        const newName = window.prompt("Nhập tên cột Kanban:", editColBtn.dataset.colName || "");
        if (!newName || !newName.trim()) return;
        const wipRaw = window.prompt("Giới hạn WIP (để trống nếu không giới hạn):", editColBtn.dataset.colWip || "");
        const wipLimit = wipRaw && wipRaw.trim() ? Number(wipRaw) : null;
        try {
          await api.put(`/projects/${state.activeProjectId}/columns/${editColBtn.dataset.editCol}`, {
            name: newName.trim(),
            wipLimit,
            colorHex: editColBtn.dataset.colColor || "#3B82F6"
          });
          showToast("Đã cập nhật cột Kanban.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const delColBtn = e.target.closest("[data-delete-col]");
      if (delColBtn && state.activeProjectId) {
        const colId = delColBtn.dataset.deleteCol;
        const fallbackCol = (state.projectColumns || []).find(c => c.id !== colId && !c.isSystemColumn)
          || (state.projectColumns || []).find(c => c.id !== colId);
        const query = fallbackCol ? `?targetColumnId=${encodeURIComponent(fallbackCol.id)}` : "";
        try {
          await api.delete(`/projects/${state.activeProjectId}/columns/${colId}${query}`);
          showToast("Đã xóa cột Kanban tùy chỉnh.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      // Project Settings: Delete Label
      const delLabelBtn = e.target.closest("[data-delete-label]");
      if (delLabelBtn && state.activeProjectId) {
        try {
          await api.delete(`/projects/${state.activeProjectId}/labels/${delLabelBtn.dataset.deleteLabel}`);
          showToast("Đã xóa nhãn.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
        return;
      }

      const notifItem = e.target.closest("[data-notif-id]");
      if (notifItem) {
        try {
          await api.patch(`/notifications/${notifItem.dataset.notifId}/read`);
          await loadNotifications();
          document.getElementById("notif-popover").classList.add("d-none");

          const evType = notifItem.dataset.notifEvent || "";
          const actionUrl = notifItem.dataset.notifAction || "";
          if (evType === "Invitation" || actionUrl.startsWith("/invite-id/") || actionUrl.startsWith("/invite/")) {
            if (actionUrl.startsWith("/invite-id/")) {
              const invId = actionUrl.replace("/invite-id/", "").trim();
              const match = (state.myPendingInvitations || []).find(x => x.id === invId);
              if (match) {
                openInviteDecisionModal(match, null);
              } else {
                showToast("Lời mời này đã được xử lý hoặc hết hạn.");
              }
            } else if (actionUrl.startsWith("/invite/")) {
              const token = actionUrl.replace("/invite/", "").trim();
              const invRes = await api.get(`/invitations/${encodeURIComponent(token)}`);
              openInviteDecisionModal(invRes.data, token);
            } else if ((state.myPendingInvitations || []).length > 0) {
              openInviteDecisionModal(state.myPendingInvitations[0], null);
            } else {
              showToast("Lời mời này đã được xử lý hoặc hết hạn.");
            }
          } else if (notifItem.dataset.notifTask) {
            await openTaskDetail(notifItem.dataset.notifTask);
          } else if (notifItem.dataset.notifProject) {
            const targetWs = notifItem.dataset.notifWorkspace;
            if (targetWs && targetWs !== state.activeWorkspaceId) {
              state.activeWorkspaceId = targetWs;
              await loadProjects(targetWs);
            }
            await selectProject(notifItem.dataset.notifProject, false);
            await setView("board");
          }
        } catch (err) { handleError(err); }
        return;
      }

      const openTaskRow = e.target.closest("[data-open-task]");
      if (openTaskRow && !e.target.closest("button, a, select, input")) {
        await openTaskDetail(openTaskRow.dataset.openTask);
        return;
      }

      const card = e.target.closest(".task-card");
      if (card && !e.target.closest(".task-card-actions")) {
        await openTaskDetail(card.dataset.taskId);
      }
    });

    // Delegated Change & Submit events inside dynamic modals / settings
    document.addEventListener("change", async e => {
      if (e.target.id === "board-filter-assignee") {
        state.boardAssigneeFilter = e.target.value;
        render();
        return;
      }

      if (e.target.id === "mytasks-filter-project") {
        state.myTasksProjectFilter = e.target.value;
        render();
        return;
      }

      if (e.target.id === "admin-user-status-filter") {
        state.adminUi.users.status = e.target.value;
        state.adminUi.users.page = 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.id === "admin-user-role-filter") {
        state.adminUi.users.role = e.target.value;
        state.adminUi.users.page = 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.id === "admin-ws-status-filter") {
        state.adminUi.workspaces.status = e.target.value;
        state.adminUi.workspaces.page = 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.id === "admin-prj-ws-filter") {
        state.adminUi.projects.workspaceId = e.target.value;
        state.adminUi.projects.page = 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.id === "admin-prj-status-filter") {
        state.adminUi.projects.status = e.target.value;
        state.adminUi.projects.page = 1;
        await loadAdminData();
        render();
        return;
      }

      if (e.target.id === "adm-ann-audience") {
        document.getElementById("adm-ann-ws-wrap")?.classList.toggle("d-none", e.target.value !== "SpecificWorkspace");
        return;
      }

      const subCb = e.target.closest("[data-toggle-subtask]");
      if (subCb) {
        try {
          await api.patch(`/tasks/${subCb.dataset.taskId}/subtasks/${subCb.dataset.toggleSubtask}`, { isCompleted: subCb.checked });
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
        return;
      }

      const wsRoleSel = e.target.closest("[data-change-ws-role]");
      if (wsRoleSel && state.activeWorkspaceId) {
        try {
          await api.patch(`/workspaces/${state.activeWorkspaceId}/members/${wsRoleSel.dataset.changeWsRole}/role`, { role: wsRoleSel.value });
          showToast("Đã cập nhật vai trò thành viên Team.");
          await openWorkspaceModal();
        } catch (err) {
          handleError(err);
          await openWorkspaceModal();
        }
        return;
      }

      const roleSel = e.target.closest("[data-change-prj-role]");
      if (roleSel && state.activeProjectId) {
        try {
          await api.patch(`/projects/${state.activeProjectId}/members/${roleSel.dataset.changePrjRole}`, { role: roleSel.value });
          showToast("Đã cập nhật vai trò thành viên dự án.");
          await loadCurrentViewData();
          render();
        } catch (err) {
          handleError(err);
          await loadCurrentViewData();
          render();
        }
      }
    });

    document.addEventListener("submit", async e => {
      if (e.target.id === "task-edit-form") {
        e.preventDefault();
        const taskId = e.target.dataset.taskId;
        const rv = e.target.dataset.rv || null;
        const due = document.getElementById("edit-task-due").value;
        const labelIds = Array.from(document.querySelectorAll(".edit-task-label-cb:checked")).map(cb => cb.value);
        try {
          await api.put(`/tasks/${taskId}`, {
            title: document.getElementById("edit-task-title").value.trim(),
            description: document.getElementById("edit-task-desc").value.trim() || null,
            taskType: document.getElementById("edit-task-type").value,
            priority: document.getElementById("edit-task-priority").value,
            assigneeId: document.getElementById("edit-task-assignee").value || null,
            storyPoints: state.openTaskDetail?.task?.storyPoints ?? null,
            estimateHours: state.openTaskDetail?.task?.estimateHours ?? null,
            startDate: state.openTaskDetail?.task?.startDate || null,
            dueDate: due ? new Date(`${due}T12:00:00Z`).toISOString() : null,
            labelIds,
            rowVersion: rv
          });
          state.editingTask = false;
          showToast("Đã cập nhật thông tin công việc.");
          await Promise.all([refreshOpenTaskDetail(), loadCurrentViewData(), loadMyTasksCount()]);
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "dep-add-form") {
        e.preventDefault();
        try {
          await api.post(`/tasks/${e.target.dataset.taskId}/dependencies`, {
            dependsOnTaskId: document.getElementById("dep-target-select").value,
            dependencyType: document.getElementById("dep-type-select").value
          });
          showToast("Đã liên kết phụ thuộc công việc.");
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "project-settings-form" && state.activeProjectId) {
        e.preventDefault();
        const prj = currentProject();
        try {
          await api.put(`/projects/${state.activeProjectId}`, {
            name: document.getElementById("set-prj-name").value.trim(),
            description: document.getElementById("set-prj-desc").value.trim() || null,
            visibility: document.getElementById("set-prj-vis").value,
            status: prj?.status || "Active",
            defaultSprintDays: Number(document.getElementById("set-prj-days").value) || 14,
            startDate: document.getElementById("set-prj-start").value || null,
            endDate: document.getElementById("set-prj-end").value || null
          });
          showToast("Đã lưu cấu hình dự án.");
          await loadProjects(state.activeWorkspaceId);
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "prj-add-member-form" && state.activeProjectId) {
        e.preventDefault();
        try {
          await api.post(`/projects/${state.activeProjectId}/members`, {
            userId: document.getElementById("add-prj-member-user").value,
            role: document.getElementById("add-prj-member-role").value
          });
          showToast("Đã thêm thành viên vào dự án.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "col-add-form" && state.activeProjectId) {
        e.preventDefault();
        const wip = document.getElementById("new-col-wip").value;
        try {
          await api.post(`/projects/${state.activeProjectId}/columns`, {
            name: document.getElementById("new-col-name").value.trim(),
            columnCategory: document.getElementById("new-col-cat").value,
            wipLimit: wip ? Number(wip) : null,
            colorHex: "#635bff"
          });
          showToast("Đã thêm cột Kanban mới.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "label-add-form" && state.activeProjectId) {
        e.preventDefault();
        try {
          await api.post(`/projects/${state.activeProjectId}/labels`, {
            name: document.getElementById("new-label-name").value.trim(),
            colorHex: document.getElementById("new-label-color").value
          });
          showToast("Đã tạo nhãn mới.");
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "subtask-add-form") {
        e.preventDefault();
        const title = document.getElementById("subtask-title-input").value.trim();
        if (!title) return;
        try {
          await api.post(`/tasks/${e.target.dataset.taskId}/subtasks`, { title });
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "comment-add-form") {
        e.preventDefault();
        const content = document.getElementById("comment-content-input").value.trim();
        if (!content) return;
        try {
          rt.sendTyping(e.target.dataset.taskId, false);
          await api.post(`/tasks/${e.target.dataset.taskId}/comments`, { content });
          await refreshOpenTaskDetail();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "timelog-add-form") {
        e.preventDefault();
        try {
          await api.post(`/tasks/${e.target.dataset.taskId}/time-logs`, {
            workDate: document.getElementById("tl-date").value,
            durationMinutes: Number(document.getElementById("tl-mins").value),
            description: document.getElementById("tl-desc").value.trim() || null
          });
          showToast("Đã ghi nhận giờ làm thủ công.");
          await refreshOpenTaskDetail();
          await loadCurrentViewData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "onboarding-create-ws-form") {
        e.preventDefault();
        try {
          const res = await api.post("/workspaces", {
            name: document.getElementById("onb-ws-name").value.trim(),
            description: document.getElementById("onb-ws-desc").value.trim() || null
          });
          showToast(`Đã tạo Team "${res.data.name}" — bạn là Workspace Owner!`);
          state.activeWorkspaceId = res.data.id;
          state.activeProjectId = null;
          state.myTasks = [];
          state.myTasksProjectFilter = "all";
          await loadWorkspaces();
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "onboarding-invite-check-form") {
        e.preventDefault();
        const token = document.getElementById("onb-invite-token").value.trim();
        if (!token) return;
        try {
          const res = await api.get(`/invitations/${encodeURIComponent(token)}`);
          state.pendingInviteToken = token;
          state.pendingInviteInfo = res.data;
          document.getElementById("onb-invite-preview").innerHTML = renderInvitePreviewCard(res.data, token);
        } catch (err) { handleError(err); }
      } else if (e.target.id === "modal-invite-check-form") {
        e.preventDefault();
        const token = document.getElementById("modal-invite-token").value.trim();
        if (!token) return;
        try {
          const res = await api.get(`/invitations/${encodeURIComponent(token)}`);
          document.getElementById("modal-invite-preview").innerHTML = renderInvitePreviewCard(res.data, token);
        } catch (err) { handleError(err); }
      } else if (e.target.id === "profile-update-form") {
        e.preventDefault();
        try {
          const res = await api.put("/users/me", {
            fullName: document.getElementById("prof-fullname").value.trim(),
            jobTitle: document.getElementById("prof-jobtitle").value.trim() || null,
            timeZone: document.getElementById("prof-tz").value.trim() || "Asia/Ho_Chi_Minh"
          });
          state.user = res.data;
          updateUserChrome();
          showToast("Đã cập nhật hồ sơ cá nhân.");
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "password-change-form") {
        e.preventDefault();
        try {
          await api.put("/users/me/password", {
            currentPassword: document.getElementById("pwd-current").value,
            newPassword: document.getElementById("pwd-new").value
          });
          e.target.reset();
          showToast("Đã đổi mật khẩu thành công.");
        } catch (err) { handleError(err); }
      } else if (e.target.id === "ws-invite-form") {
        e.preventDefault();
        const ws = currentWorkspace();
        if (!ws) return;
        const selectedPrjId = document.getElementById("invite-project")?.value || null;
        try {
          const res = await api.post(`/workspaces/${ws.id}/invitations`, {
            email: document.getElementById("invite-email").value.trim(),
            workspaceRole: document.getElementById("invite-role").value,
            projectId: selectedPrjId || null,
            projectRole: selectedPrjId ? (document.getElementById("invite-prj-role")?.value || "TeamMember") : null
          });
          const out = document.getElementById("invite-result");
          if (res.data.status === "Accepted") {
            out.innerHTML = `Đã thêm trực tiếp <strong>${esc(res.data.email)}</strong> vào dự án <strong>${esc(res.data.projectName || "")}</strong>!`;
            if (state.activeProjectId) {
              try {
                state.projectMembers = (await api.get(`/projects/${state.activeProjectId}/members`)).data || [];
                if (state.activeView === "settings") render();
              } catch {}
            }
          } else {
            const inviteUrl = res.data.debugInviteToken ? `${window.location.origin}/app/?invite=${encodeURIComponent(res.data.debugInviteToken)}` : null;
            out.innerHTML = `Đã tạo lời mời cho <strong>${esc(res.data.email)}</strong>!` +
              (res.data.debugInviteToken
                ? `<div class="mt-2">Mã mời: <code>${esc(res.data.debugInviteToken)}</code></div>
                   <div class="mt-1 d-flex align-items-center gap-2"><code class="text-truncate" style="max-width:340px">${esc(inviteUrl)}</code><button type="button" class="btn btn-sm btn-outline-success py-0" data-copy-text="${esc(inviteUrl)}">Copy link</button></div>
                   <div class="text-muted mt-1" style="font-size:11px">Thành viên sẽ xuất hiện trong dự án ngay sau khi mở link mời và bấm Chấp nhận tham gia.</div>`
                : "");
          }
          out.classList.remove("d-none");
          e.target.reset();
          try {
            const listRes = await api.get(`/workspaces/${ws.id}/invitations`);
            const box = document.getElementById("ws-invitations-container");
            if (box) box.innerHTML = renderWorkspaceInvitationsList(listRes.data || []);
          } catch {}
        } catch (err) { handleError(err); }
      } else if (e.target.id === "create-workspace-form") {
        e.preventDefault();
        const submitBtn = e.target.querySelector('button[type="submit"]');
        if (submitBtn) submitBtn.disabled = true;
        try {
          const res = await api.post("/workspaces", {
            name: document.getElementById("create-ws-name").value.trim(),
            description: document.getElementById("create-ws-desc").value.trim() || null
          });
          modals.createWorkspace.hide();
          showToast(`Đã tạo Team "${res.data.name}" thành công!`);
          state.activeWorkspaceId = res.data.id;
          state.activeProjectId = null;
          state.activeView = "overview";
          state.myTasks = [];
          state.myTasksProjectFilter = "all";
          state.myTasksStatusFilter = "all";
          state.overviewData = null;
          state.boardData = null;
          await loadWorkspaces();
          await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
          render();
        } catch (err) {
          handleError(err);
        } finally {
          if (submitBtn) submitBtn.disabled = false;
        }
      } else if (e.target.id === "admin-user-search-form") {
        e.preventDefault();
        state.adminUi.users.search = document.getElementById("admin-user-search-input")?.value || "";
        state.adminUi.users.page = 1;
        await loadAdminData();
        render();
      } else if (e.target.id === "admin-ws-search-form") {
        e.preventDefault();
        state.adminUi.workspaces.search = document.getElementById("admin-ws-search-input")?.value || "";
        state.adminUi.workspaces.page = 1;
        await loadAdminData();
        render();
      } else if (e.target.id === "admin-audit-filter-form") {
        e.preventDefault();
        state.adminUi.audits.action = document.getElementById("admin-audit-action-input")?.value || "";
        state.adminUi.audits.from = document.getElementById("admin-audit-from")?.value || "";
        state.adminUi.audits.to = document.getElementById("admin-audit-to")?.value || "";
        state.adminUi.audits.page = 1;
        await loadAdminData();
        render();
      } else if (e.target.id === "admin-transfer-owner-form") {
        e.preventDefault();
        const wsId = e.target.dataset.wsId;
        const newOwnerUserId = document.getElementById("admin-new-owner-select")?.value;
        const reason = document.getElementById("admin-transfer-reason")?.value.trim() || null;
        if (!newOwnerUserId) return;
        if (!window.confirm("Xác nhận chuyển quyền Chủ sở hữu (Workspace Owner) cho thành viên đã chọn?")) return;
        try {
          await api.post(`/admin/workspaces/${wsId}/transfer-ownership`, { newOwnerUserId, reason });
          showToast("Đã chuyển quyền Chủ sở hữu Workspace thành công!");
          await openAdminWorkspaceDetail(wsId);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "admin-prj-search-form") {
        e.preventDefault();
        state.adminUi.projects.search = document.getElementById("admin-prj-search-input")?.value || "";
        state.adminUi.projects.page = 1;
        await loadAdminData();
        render();
      } else if (e.target.id === "admin-create-user-form") {
        e.preventDefault();
        const btn = e.target.querySelector('button[type="submit"]');
        if (btn) btn.disabled = true;
        try {
          const res = await api.post("/admin/users", {
            fullName: document.getElementById("adm-cu-name").value.trim(),
            email: document.getElementById("adm-cu-email").value.trim(),
            password: document.getElementById("adm-cu-password").value,
            jobTitle: document.getElementById("adm-cu-job").value.trim() || null,
            systemRole: document.getElementById("adm-cu-role").value
          });
          modals.adminCreateUser.hide();
          showToast(`Đã tạo & kích hoạt tài khoản ${res.data.email} thành công!`);
          await loadAdminData();
          render();
        } catch (err) {
          handleError(err);
        } finally {
          if (btn) btn.disabled = false;
        }
      } else if (e.target.id === "admin-reset-pwd-form") {
        e.preventDefault();
        const btn = e.target.querySelector('button[type="submit"]');
        if (btn) btn.disabled = true;
        try {
          const uid = document.getElementById("adm-rp-user-id").value;
          await api.post(`/admin/users/${uid}/reset-password`, {
            newPassword: document.getElementById("adm-rp-password").value,
            reason: document.getElementById("adm-rp-reason").value.trim() || null
          });
          modals.adminResetPwd.hide();
          showToast("Đã đặt lại mật khẩu và đăng xuất toàn bộ phiên cũ.");
          await loadAdminData();
          render();
        } catch (err) {
          handleError(err);
        } finally {
          if (btn) btn.disabled = false;
        }
      } else if (e.target.id === "admin-announcement-form") {
        e.preventDefault();
        const btn = e.target.querySelector('button[type="submit"]');
        const audience = document.getElementById("adm-ann-audience").value;
        const targetWorkspaceId = audience === "SpecificWorkspace" ? (document.getElementById("adm-ann-ws-select").value || null) : null;
        if (audience === "SpecificWorkspace" && !targetWorkspaceId) {
          showToast("Vui lòng chọn Workspace nhận thông báo.", true);
          return;
        }
        if (btn) btn.disabled = true;
        try {
          const res = await api.post("/admin/announcements", {
            title: document.getElementById("adm-ann-title").value.trim(),
            message: document.getElementById("adm-ann-message").value.trim(),
            severity: document.getElementById("adm-ann-severity").value,
            audience,
            targetWorkspaceId
          });
          e.target.reset();
          document.getElementById("adm-ann-ws-wrap")?.classList.add("d-none");
          showToast(`Đã phát thông báo tới ${res.data.recipientCount} người dùng!`);
          await loadAdminData();
          render();
        } catch (err) {
          handleError(err);
        } finally {
          if (btn) btn.disabled = false;
        }
      } else if (e.target.id === "admin-ml-config-form") {
        e.preventDefault();
        const interval = Number(document.getElementById("adm-ml-interval")?.value) || 24;
        const enabled = state.adminData?.mlStatus?.enabled ?? true;
        try {
          await api.patch("/admin/ml/config", { enabled, autoRetrainIntervalHours: interval });
          showToast(`Đã cập nhật chu kỳ tự động huấn luyện lại: ${interval} giờ.`);
          await loadAdminData();
          render();
        } catch (err) { handleError(err); }
      } else if (e.target.id === "admin-ml-playground-form") {
        e.preventDefault();
        const btn = e.target.querySelector('button[type="submit"]');
        const title = document.getElementById("adm-ml-pg-title")?.value.trim() || "";
        const description = document.getElementById("adm-ml-pg-desc")?.value.trim() || null;
        if (btn) btn.disabled = true;
        try {
          const res = await api.post("/admin/ml/playground", { title, description, subtaskCount: 0 });
          state.adminMlPlaygroundResult = res.data;
          render();
        } catch (err) {
          handleError(err);
        } finally {
          if (btn) btn.disabled = false;
        }
      }
    });

    // Live Typing Indicator inside Task Detail Comment box
    document.addEventListener("input", e => {
      if (e.target.id === "comment-content-input" && state.openTaskId) {
        rt.sendTyping(state.openTaskId, true);
        if (typingTimeout) clearTimeout(typingTimeout);
        typingTimeout = setTimeout(() => rt.sendTyping(state.openTaskId, false), 2000);
      }
    });

    // Kanban Drag & Drop -> Real PATCH /api/v1/tasks/{taskId}/move with RowVersion
    document.addEventListener("dragstart", e => {
      const card = e.target.closest(".task-card");
      if (!card || state.activeView !== "board" || card.getAttribute("draggable") !== "true") return;
      draggedTask = { id: card.dataset.taskId, rv: card.dataset.rv };
      card.classList.add("dragging");
      e.dataTransfer.effectAllowed = "move";
      e.dataTransfer.setData("text/plain", draggedTask.id);
    });
    document.addEventListener("dragend", e => {
      e.target.closest(".task-card")?.classList.remove("dragging");
      document.querySelectorAll(".board-column").forEach(col => col.classList.remove("drag-over"));
    });
    document.addEventListener("dragover", e => {
      const col = e.target.closest(".board-column");
      if (!col || state.activeView !== "board") return;
      e.preventDefault();
      col.classList.add("drag-over");
    });
    document.addEventListener("dragleave", e => {
      const col = e.target.closest(".board-column");
      if (col && !col.contains(e.relatedTarget)) col.classList.remove("drag-over");
    });
    document.addEventListener("drop", async e => {
      const col = e.target.closest(".board-column");
      if (!col || !draggedTask) return;
      e.preventDefault();
      col.classList.remove("drag-over");
      const targetColumnId = col.dataset.columnId;
      const moving = draggedTask;
      draggedTask = null;

      try {
        await api.patch(`/tasks/${moving.id}/move`, {
          targetColumnId,
          rowVersion: moving.rv || null
        });
        showToast("Đã cập nhật vị trí công việc trên Kanban.");
        await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
        render();
      } catch (err) {
        handleError(err);
        await Promise.all([loadCurrentViewData(), loadMyTasksCount()]);
        render();
      }
    });

    // Mobile drawer & Ctrl+K shortcut
    document.getElementById("mobile-menu").addEventListener("click", () => {
      document.getElementById("sidebar").classList.add("open");
      document.getElementById("sidebar-backdrop").classList.add("visible");
    });
    document.getElementById("sidebar-backdrop").addEventListener("click", () => {
      document.getElementById("sidebar").classList.remove("open");
      document.getElementById("sidebar-backdrop").classList.remove("visible");
    });
    document.addEventListener("keydown", e => {
      if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        document.getElementById("global-search")?.focus();
      }
    });
  }

  // --- Init ---
  document.getElementById("current-year").textContent = new Date().getFullYear();
  toastInstance = bootstrap.Toast.getOrCreateInstance(document.getElementById("app-toast"), { delay: 3500 });
  modals = {
    createTask: bootstrap.Modal.getOrCreateInstance(document.getElementById("task-modal")),
    taskDetail: bootstrap.Modal.getOrCreateInstance(document.getElementById("task-detail-modal")),
    reject: bootstrap.Modal.getOrCreateInstance(document.getElementById("reject-modal")),
    createProject: bootstrap.Modal.getOrCreateInstance(document.getElementById("project-modal")),
    createSprint: bootstrap.Modal.getOrCreateInstance(document.getElementById("sprint-modal")),
    completeSprint: bootstrap.Modal.getOrCreateInstance(document.getElementById("complete-sprint-modal")),
    account: bootstrap.Modal.getOrCreateInstance(document.getElementById("account-modal")),
    createWorkspace: bootstrap.Modal.getOrCreateInstance(document.getElementById("create-workspace-modal")),
    workspace: bootstrap.Modal.getOrCreateInstance(document.getElementById("workspace-modal")),
    inviteDecision: bootstrap.Modal.getOrCreateInstance(document.getElementById("invite-decision-modal")),
    adminDetail: bootstrap.Modal.getOrCreateInstance(document.getElementById("admin-detail-modal")),
    adminCreateUser: bootstrap.Modal.getOrCreateInstance(document.getElementById("admin-create-user-modal")),
    adminResetPwd: bootstrap.Modal.getOrCreateInstance(document.getElementById("admin-reset-pwd-modal"))
  };

  wireRealtimeListeners();
  wireDomEvents();

  async function initApp() {
    const params = new URLSearchParams(window.location.search);
    const verifyToken = params.get("verify");
    const resetToken = params.get("reset") || params.get("resetToken");
    const inviteToken = params.get("invite") || sessionStorage.getItem("aligno_pending_invite");

    if (resetToken) {
      window.history.replaceState({}, "", "/app/");
      showAuthScreen(null, "reset", {
        token: resetToken,
        infoHtml: "Đã nhận mã đặt lại mật khẩu từ liên kết email. Hãy nhập mật khẩu mới của bạn."
      });
      return;
    }

    let initVerifyMessage = null;
    let initLoginError = null;
    if (verifyToken) {
      try {
        await api.post("/auth/verify-email", { token: verifyToken }, { auth: false });
        initVerifyMessage = "Đã xác thực Email thành công! Hãy đăng nhập để tiếp tục.";
      } catch (err) {
        initLoginError = err.message;
      }
      window.history.replaceState({}, "", "/app/");
    }

    if (inviteToken) {
      state.pendingInviteToken = inviteToken;
      sessionStorage.setItem("aligno_pending_invite", inviteToken);
      try {
        const invRes = await api.get(`/invitations/${encodeURIComponent(inviteToken)}`);
        state.pendingInviteInfo = invRes.data;
        if (!api.getAccessToken()) {
          const invBanner = document.getElementById("auth-invite-banner");
          invBanner.innerHTML = `<strong>${esc(invRes.data.invitedByName)}</strong> đã mời <code>${esc(invRes.data.email)}</code> tham gia Team <strong>${esc(invRes.data.workspaceName)}</strong>. Hãy đăng nhập hoặc đăng ký bằng email này để chấp nhận lời mời.`;
          invBanner.classList.remove("d-none");
          document.getElementById("login-email").value = invRes.data.email;
          document.getElementById("reg-email").value = invRes.data.email;
        }
      } catch {
        sessionStorage.removeItem("aligno_pending_invite");
        state.pendingInviteToken = null;
      }
      if (params.has("invite")) window.history.replaceState({}, "", "/app/");
    }

    if (api.getAccessToken()) {
      await bootstrapSession();
      if (state.pendingInviteToken && state.workspaces.length > 0) {
        await openWorkspaceModal();
        const modalInput = document.getElementById("modal-invite-token");
        if (modalInput && state.pendingInviteInfo) {
          modalInput.value = state.pendingInviteToken;
          document.getElementById("modal-invite-preview").innerHTML = renderInvitePreviewCard(state.pendingInviteInfo, state.pendingInviteToken);
        }
      }
    } else {
      showAuthScreen(initLoginError, "login", initVerifyMessage ? { successMessage: initVerifyMessage } : {});
    }
  }

  initApp();
})();
