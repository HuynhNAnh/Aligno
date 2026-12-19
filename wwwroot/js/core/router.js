import { scrollBehavior, setMobileSidebarOpen, state, viewTitles } from "./state.js";
import { loadCurrentViewData } from "../features/workspace.js";
import { renderAdmin } from "../admin/admin-portal.js";
import { renderBacklog, renderBoard, renderMyTasks } from "../views/board.js";
import { renderOverview } from "../views/overview.js";
import { renderReports, renderSettings } from "../views/reports-settings.js";

const workspaceDetailsState = new Map();

function updateBoardBackground(isBoard) {
  const content = document.getElementById("content-wrap");
  const image = document.getElementById("board-background-image");
  const board = state.boardData;
  const url = isBoard && board?.projectId === state.activeProjectId ? board.backgroundImageUrl : null;
  content.classList.toggle("board-background", isBoard);
  if (!url) {
    image.hidden = true;
    image.removeAttribute("src");
    return;
  }
  if (image.getAttribute("src") !== url) {
    image.hidden = false;
    image.setAttribute("src", url);
  }
  const warning = content.querySelector(".board-background-error");
  if (warning) warning.hidden = !image.hidden;
}

export function render() {
  document.querySelectorAll("[data-workspace-details]").forEach(details => {
    workspaceDetailsState.set(details.dataset.workspaceDetails, details.open);
  });
  const isSysAdmin = state.user?.systemRole === "SystemAdmin";
  const workspaceBreadcrumb = document.getElementById("breadcrumb-workspace");
  document.getElementById("breadcrumb-project").disabled = isSysAdmin || !state.activeProjectId;
  if (isSysAdmin) {
    updateBoardBackground(false);
    delete workspaceBreadcrumb.dataset.view;
    workspaceBreadcrumb.dataset.adminTab = "overview";
    workspaceBreadcrumb.setAttribute("aria-label", "Về tổng quan quản trị");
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
    workspaceBreadcrumb.textContent = "Aligno Admin";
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

  delete workspaceBreadcrumb.dataset.adminTab;
  workspaceBreadcrumb.dataset.view = "overview";
  workspaceBreadcrumb.setAttribute("aria-label", "Về tổng quan team");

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
  updateBoardBackground(state.activeView === "board" && !!state.activeProjectId);
  document.querySelectorAll("[data-workspace-details]").forEach(details => {
    details.open = workspaceDetailsState.get(details.dataset.workspaceDetails) || false;
  });
  document.getElementById("breadcrumb-current").textContent = viewTitles[state.activeView] || "Tổng quan";
  document.querySelectorAll("#user-side-nav .nav-link").forEach(link => {
    link.classList.toggle("active", link.dataset.view === state.activeView);
  });
  if (state.activeView === "board" && state.highlightTaskId) {
    const targetId = state.highlightTaskId;
    requestAnimationFrame(() => {
      const card = document.querySelector(`.task-card[data-task-id="${targetId}"]`);
      if (card) card.scrollIntoView({ behavior: scrollBehavior(), block: "center" });
    });
    setTimeout(() => {
      if (state.highlightTaskId === targetId) state.highlightTaskId = null;
    }, 2800);
  }
}

export async function setView(view) {
  if (!viewTitles[view]) return;
  state.activeView = view;
  setMobileSidebarOpen(false);
  await loadCurrentViewData();
  render();
  window.scrollTo({ top: 0, behavior: scrollBehavior() });
}
