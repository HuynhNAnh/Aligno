import { api, currentProject, currentWorkspace, esc, formatMinutes, handleError, modals, priorityLabels, rt, scrollBehavior, setMobileSidebarOpen, showToast, state } from "../core/state.js";
import { loadAdminData, openAdminAuditDetail, openAdminProjectDetail, openAdminUserDetail, openAdminWorkspaceDetail } from "../admin/admin-portal.js";
import { loadCurrentViewData, loadMyTasksCount, loadNotifications, loadProjects, loadWorkspaces, openInviteDecisionModal, renderNotificationsChrome, selectProject, setActiveTimerState, startWorkTimer } from "../features/workspace.js";
import { loginWithCredentials, logout, setAuthView, showAuthScreen, updateUserChrome } from "../features/auth.js";
import { openAccountModal, openCompleteSprintModal, openCreateWorkspaceModal, openWorkspaceModal, prepareCreateTaskModal, renderWorkspaceInvitationsList } from "../modals/app-modals.js";
import { openTaskDetail, refreshOpenTaskDetail, renderTaskDetailModal } from "../modals/task-detail.js";
import { render, setView } from "../core/router.js";
import { renderInvitePreviewCard } from "../views/overview.js";

let draggedTask = null;
let typingTimeout = null;

function clearPendingInvite(invitationId) {
  if (state.pendingInviteInfo?.id !== invitationId) return;
  state.pendingInviteToken = null;
  state.pendingInviteInfo = null;
  sessionStorage.removeItem("aligno_pending_invite");
}

function checkBoardImage(url) {
  return new Promise((resolve, reject) => {
    const image = new Image();
    image.referrerPolicy = "no-referrer";
    const timeout = setTimeout(() => {
      image.onload = image.onerror = null;
      image.src = "";
      reject(new Error("Không thể tải ảnh nền. Hãy kiểm tra đường dẫn và thử lại."));
    }, 12000);
    image.onload = () => { clearTimeout(timeout); resolve(); };
    image.onerror = () => {
      clearTimeout(timeout);
      reject(new Error("Không thể tải ảnh nền. Hãy dùng liên kết trực tiếp đến hình ảnh."));
    };
    image.src = url;
  });
}

async function openNotificationTarget(notifItem) {
  const actionUrl = notifItem.dataset.notifAction || "";
  const taskId = notifItem.dataset.notifTask || actionUrl.match(/\/tasks\/([0-9a-f-]{36})/i)?.[1] || "";
  const projectId = notifItem.dataset.notifProject || actionUrl.match(/\/projects\/([0-9a-f-]{36})/i)?.[1] || "";

  if (taskId) {
    await openTaskDetail(taskId);
    return true;
  }

  if (projectId) {
    const targetWs = notifItem.dataset.notifWorkspace;
    if (targetWs && targetWs !== state.activeWorkspaceId) {
      state.activeWorkspaceId = targetWs;
      await loadProjects(targetWs);
    }
    await selectProject(projectId, false);
    await setView("board");
    return true;
  }

  const workspaceId = actionUrl.match(/\/workspaces\/([0-9a-f-]{36})/i)?.[1] || "";
  if (workspaceId) {
    state.activeWorkspaceId = workspaceId;
    await loadProjects(workspaceId);
    await setView("overview");
    return true;
  }

  return false;
}

// --- Global DOM Event Listeners ---
export function wireDomEvents() {
  window.addEventListener("aligno:auth-expired", () => showAuthScreen("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."));
  window.addEventListener("aligno:force-logout", e => showAuthScreen(e.detail?.reason || "Tài khoản đã bị khóa."));
  document.addEventListener("error", e => {
    if (!e.target.classList?.contains("board-background-image")) return;
    e.target.hidden = true;
    const warning = e.target.parentElement?.querySelector(".board-background-error");
    if (warning) warning.hidden = false;
  }, true);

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

    const dismissInviteBtn = e.target.closest("[data-dismiss-invite-preview]");
    if (dismissInviteBtn) {
      clearPendingInvite(dismissInviteBtn.dataset.dismissInvitePreview);
      if (dismissInviteBtn.closest("#invite-decision-content")) modals.inviteDecision.hide();
      const card = dismissInviteBtn.closest("[data-invite-preview]");
      if (card?.closest("#modal-invite-preview")) {
        const input = document.getElementById("modal-invite-token");
        if (input) input.value = "";
      }
      card?.remove();
      render();
      return;
    }

    // Accept / Decline Invitation by ID (Interactive Notifications & Pending Invites)
    const acceptInvIdBtn = e.target.closest("[data-accept-invite-id]");
    if (acceptInvIdBtn) {
      e.stopPropagation();
      acceptInvIdBtn.disabled = true;
      try {
        const res = await api.post(`/invitations/by-id/${encodeURIComponent(acceptInvIdBtn.dataset.acceptInviteId)}/accept`);
        clearPendingInvite(acceptInvIdBtn.dataset.acceptInviteId);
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
        clearPendingInvite(declineInvIdBtn.dataset.declineInviteId);
        state.myPendingInvitations = state.myPendingInvitations.filter(inv => inv.id !== declineInvIdBtn.dataset.declineInviteId);
        declineInvIdBtn.closest("[data-invite-preview]")?.remove();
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
      declineInvBtn.disabled = true;
      try {
        await api.post(`/invitations/${encodeURIComponent(declineInvBtn.dataset.declineInvite)}/decline`);
        const inviteId = declineInvBtn.closest("[data-invite-preview]")?.dataset.invitePreview;
        if (inviteId) {
          clearPendingInvite(inviteId);
          state.myPendingInvitations = state.myPendingInvitations.filter(inv => inv.id !== inviteId);
        }
        declineInvBtn.closest("[data-invite-preview]")?.remove();
        modals.inviteDecision.hide();
        showToast("Đã từ chối lời mời.");
        await loadNotifications();
        render();
        if (document.getElementById("modal-invite-preview")) {
          document.getElementById("modal-invite-preview").innerHTML = "";
        }
      } catch (err) {
        declineInvBtn.disabled = false;
        handleError(err);
      }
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
    if (revokeInvBtn) {
      const workspaceId = revokeInvBtn.dataset.inviteWorkspace || state.activeWorkspaceId;
      if (!workspaceId) return;
      revokeInvBtn.disabled = true;
      try {
        const invitationId = revokeInvBtn.dataset.revokeInvite;
        const inDecisionModal = !!revokeInvBtn.closest("#invite-decision-content");
        await api.delete(`/workspaces/${encodeURIComponent(workspaceId)}/invitations/${encodeURIComponent(invitationId)}`);
        clearPendingInvite(invitationId);
        document.querySelectorAll("[data-invite-preview]").forEach(card => {
          if (card.dataset.invitePreview === invitationId) card.remove();
        });
        if (inDecisionModal) modals.inviteDecision.hide();
        showToast("Đã thu hồi lời mời.");
        render();
        const box = document.getElementById("ws-invitations-container");
        if (box && state.activeWorkspaceId === workspaceId) {
          const res = await api.get(`/workspaces/${encodeURIComponent(workspaceId)}/invitations`);
          box.innerHTML = renderWorkspaceInvitationsList(res.data || []);
        }
      } catch (err) {
        revokeInvBtn.disabled = false;
        handleError(err);
      }
      return;
    }

    // Remove Workspace Member (BR-01, BR-10)
    const rmWsMemBtn = e.target.closest("[data-remove-ws-member]");
    if (rmWsMemBtn && state.activeWorkspaceId) {
      if (!window.confirm("Gỡ thành viên này khỏi team? Các công việc chưa hoàn tất của họ sẽ không còn người phụ trách.")) return;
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
      setMobileSidebarOpen(false);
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
      setMobileSidebarOpen(false);
      await loadAdminData();
      render();
      window.scrollTo({ top: 0, behavior: scrollBehavior() });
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
      const input = window.prompt(`Lưu trữ dự án "${name}" sang chế độ chỉ đọc? Lý do (tùy chọn):`, "");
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
      const input = window.prompt(`Xóa dự án "${name}"? Nhập lý do (tùy chọn):`, "");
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
      if (!window.confirm("Lưu trữ dự án sẽ chuyển dự án sang chế độ chỉ đọc. Tiếp tục?")) return;
      try {
        await api.post(`/projects/${state.activeProjectId}/archive`);
        showToast("Đã lưu trữ dự án ở chế độ chỉ đọc.");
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
      if (!window.confirm("Bạn chắc chắn muốn xóa dự án này?")) return;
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
      if (!window.confirm("Gỡ thành viên khỏi dự án? Các công việc chưa hoàn tất của họ sẽ không còn người phụ trách.")) return;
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
          await openNotificationTarget(notifItem);
        } else if (notifItem.dataset.notifProject || actionUrl) {
          const opened = await openNotificationTarget(notifItem);
          if (!opened) showToast("Thông báo này không có nội dung để mở.");
        } else {
          showToast("Thông báo này không có nội dung để mở.");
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
    if (card) {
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
    if (e.target.id === "board-background-form" && state.activeProjectId) {
      e.preventDefault();
      const form = e.target;
      const projectId = state.activeProjectId;
      const imageUrl = e.submitter?.name === "reset" ? null : form.querySelector("#board-background-url").value.trim() || null;
      const buttons = form.querySelectorAll("button");
      buttons.forEach(button => { button.disabled = true; });
      try {
        if (imageUrl) {
          let parsed;
          try { parsed = new URL(imageUrl); } catch { throw new Error("Vui lòng nhập URL hình ảnh HTTPS hợp lệ."); }
          if (parsed.protocol !== "https:" || !parsed.hostname || parsed.username || parsed.password || imageUrl.length > 2048) {
            throw new Error("Vui lòng nhập URL hình ảnh HTTPS hợp lệ (tối đa 2048 ký tự).");
          }
          await checkBoardImage(imageUrl);
        }
        if (state.activeProjectId !== projectId || state.activeView !== "board") return;
        const response = await api.put(`/projects/${projectId}/board/background`, { backgroundImageUrl: imageUrl });
        if (state.activeProjectId === projectId && state.activeView === "board" && state.boardData) {
          state.boardData.backgroundImageUrl = response.data.backgroundImageUrl;
          render();
        }
        showToast(imageUrl ? "Đã cập nhật ảnh nền chung." : "Đã khôi phục nền mặc định.");
      } catch (err) {
        handleError(err);
      } finally {
        buttons.forEach(button => { button.disabled = false; });
      }
    } else if (e.target.id === "task-edit-form") {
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
      const out = document.getElementById("invite-result");
      out.classList.add("d-none");
      try {
        const res = await api.post(`/workspaces/${ws.id}/invitations`, {
          email: document.getElementById("invite-email").value.trim(),
          workspaceRole: document.getElementById("invite-role").value,
          projectId: selectedPrjId || null,
          projectRole: selectedPrjId ? (document.getElementById("invite-prj-role")?.value || "TeamMember") : null
        });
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

  // Sidebar controls
  const SIDEBAR_COLLAPSE_KEY = "aligno_sidebar_collapsed_v1";
  const sidebarToggle = document.getElementById("sidebar-toggle");
  const setSidebarCollapsed = (collapsed, persist = true) => {
    const shell = document.getElementById("app-shell");
    shell.classList.toggle("sidebar-collapsed", collapsed);
    if (sidebarToggle) {
      const label = collapsed ? "Mở rộng thanh bên" : "Thu gọn thanh bên";
      sidebarToggle.setAttribute("aria-expanded", String(!collapsed));
      sidebarToggle.setAttribute("aria-label", label);
      sidebarToggle.title = label;
    }
    if (persist) {
      try { localStorage.setItem(SIDEBAR_COLLAPSE_KEY, collapsed ? "1" : "0"); } catch {}
    }
  };
  if (sidebarToggle) {
    try {
      if (localStorage.getItem(SIDEBAR_COLLAPSE_KEY) === "1") {
        setSidebarCollapsed(true, false);
      }
    } catch {}
    sidebarToggle.addEventListener("click", () => {
      setSidebarCollapsed(!document.getElementById("app-shell").classList.contains("sidebar-collapsed"));
    });
  }
  const wsShortcut = document.getElementById("sidebar-workspace-shortcut");
  if (wsShortcut) {
    wsShortcut.addEventListener("click", () => {
      setSidebarCollapsed(false);
      document.getElementById("workspace-select")?.focus();
    });
  }
  document.getElementById("sidebar-projects-toggle").addEventListener("click", e => {
    const projects = document.getElementById("sidebar-projects");
    projects.hidden = !projects.hidden;
    e.currentTarget.setAttribute("aria-expanded", String(!projects.hidden));
  });
  const closeMobileSidebar = () => {
    setMobileSidebarOpen(false);
    document.getElementById("mobile-menu").focus();
  };
  document.getElementById("mobile-menu").addEventListener("click", () => {
    setMobileSidebarOpen(true);
    document.getElementById("sidebar-close-mobile").focus();
  });
  document.getElementById("sidebar-close-mobile").addEventListener("click", closeMobileSidebar);
  document.getElementById("sidebar-backdrop").addEventListener("click", closeMobileSidebar);
  document.addEventListener("keydown", e => {
    if (e.key === "Escape" && document.getElementById("sidebar").classList.contains("open")) closeMobileSidebar();
  });
  window.matchMedia("(max-width: 650px)").addEventListener("change", () => setMobileSidebarOpen(false));
  setMobileSidebarOpen(false);
}

