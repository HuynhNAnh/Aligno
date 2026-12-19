import { api, esc, initToast, modals, state } from "./core/state.js";
import { bootstrapSession, showAuthScreen } from "./features/auth.js";
import { openWorkspaceModal } from "./modals/app-modals.js";
import { renderInvitePreviewCard } from "./views/overview.js";
import { wireDomEvents } from "./events/dom-events.js";
import { wireRealtimeListeners } from "./features/realtime-handlers.js";
import { initAssistant } from "./features/assistant.js";

// --- Init ---
document.getElementById("current-year").textContent = new Date().getFullYear();
initToast(document.getElementById("app-toast"), { delay: 3500 });
Object.assign(modals, {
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
});

wireRealtimeListeners();
wireDomEvents();
initAssistant();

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
