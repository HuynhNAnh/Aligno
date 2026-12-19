import { api, rt, showToast, state } from "../core/state.js";
import { loadMyTasksCount, loadNotifications, renderNotificationsChrome, scheduleRealtimeRefresh, setActiveTimerState } from "./workspace.js";
import { render } from "../core/router.js";
import { showAuthScreen, updateRealtimeBadge } from "./auth.js";

// --- Wire SignalR Realtime Events ---
export function wireRealtimeListeners() {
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
    "SprintStarted", "SprintCompleted", "BacklogReordered", "ColumnUpdated", "BoardBackgroundUpdated",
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

