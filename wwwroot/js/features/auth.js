import { api, initials, rt, state } from "../core/state.js";
import { loadActiveTimer, loadCurrentViewData, loadMyTasksCount, loadNotifications, loadWorkspaces, stopTimerTick } from "./workspace.js";
import { loadAdminData } from "../admin/admin-portal.js";
import { refreshAssistantWelcome, resetAssistantChat } from "./assistant.js";
import { render } from "../core/router.js";

// --- Auth Screen & Session ---
export function setAuthView(view = "login", opts = {}) {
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

export function showAuthScreen(message = null, initialView = "login", viewOpts = {}) {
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

export function showAppShell() {
  document.getElementById("auth-screen").classList.add("d-none");
  document.getElementById("app-shell").classList.remove("d-none");
}

export async function loginWithCredentials(email, password) {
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

export async function logout() {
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
  resetAssistantChat();
  showAuthScreen();
}

// --- Data Bootstrap ---
export async function bootstrapSession() {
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
      refreshAssistantWelcome();
      return;
    }

    await loadWorkspaces();
    await Promise.all([loadActiveTimer(), loadNotifications(), loadMyTasksCount()]);
    await loadCurrentViewData();
    render();
    refreshAssistantWelcome();
  } catch (err) {
    if (err?.status === 401 || err?.status === 403) {
      api.clearSession();
      showAuthScreen(err.message);
    } else {
      showAuthScreen("Không thể kết nối tới máy chủ Backend Aligno.");
    }
  }
}

export function updateUserChrome() {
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

export function updateRealtimeBadge(online) {
  const el = document.getElementById("realtime-status");
  if (!el) return;
  el.classList.toggle("offline", !online);
  el.innerHTML = online ? `<i class="bi bi-broadcast"></i> Live` : `<i class="bi bi-wifi-off"></i> Offline`;
}

