export const api = window.AlignoApi;
export const rt = window.AlignoRealtime;

export const state = {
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

export const viewTitles = {
  overview: "Tổng quan",
  "my-tasks": "Việc của tôi",
  board: "Bảng công việc",
  backlog: "Công việc tồn",
  reports: "Báo cáo",
  settings: "Cài đặt dự án",
  admin: "Quản trị hệ thống"
};

export const statusLabels = {
  Backlog: "Tồn đọng",
  ToDo: "Cần làm",
  InProgress: "Đang thực hiện",
  Blocked: "Bị chặn",
  InReview: "Chờ duyệt",
  Done: "Hoàn tất",
  Cancelled: "Đã hủy"
};

export const priorityLabels = { Low: "Thấp", Medium: "Trung bình", High: "Cao", Urgent: "Khẩn cấp" };
export const typeLabels = { Story: "Story", Task: "Task", Bug: "Bug" };
export const roleLabels = { ProjectManager: "Project Manager", TeamMember: "Team Member", Viewer: "Viewer" };
export const timeZoneOptions = [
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


export const modals = {};
export const timers = { tickHandle: null, realtimeRefresh: null };
let toastInstance = null;

export function scrollBehavior() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth";
}

export function setMobileSidebarOpen(open) {
  const sidebar = document.getElementById("sidebar");
  sidebar.classList.toggle("open", open);
  sidebar.inert = !open && window.matchMedia("(max-width: 650px)").matches;
  document.getElementById("sidebar-backdrop").classList.toggle("visible", open);
  document.getElementById("mobile-menu").setAttribute("aria-expanded", String(open));
}

export function initToast(el, opts) {
  toastInstance = bootstrap.Toast.getOrCreateInstance(el, opts);
}

// --- Utilities ---
export function esc(val) {
  return String(val ?? "").replace(/[&<>"']/g, ch => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  })[ch]);
}

export function initials(name) {
  if (!name) return "AL";
  const parts = name.trim().split(/\s+/);
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
}

export function avatarClass(seed) {
  const classes = ["avatar-user", "avatar-a", "avatar-b", "avatar-c"];
  const str = String(seed || "");
  let hash = 0;
  for (let i = 0; i < str.length; i++) hash = (hash * 31 + str.charCodeAt(i)) | 0;
  return classes[Math.abs(hash) % classes.length];
}

export function displayTimeZone() {
  const candidate = state.user?.timeZone || "Asia/Ho_Chi_Minh";
  try {
    new Intl.DateTimeFormat("en-US", { timeZone: candidate }).format();
    return candidate;
  } catch {
    return "Asia/Ho_Chi_Minh";
  }
}

export function dateTimeOptions(options = {}) {
  return { ...options, timeZone: displayTimeZone() };
}

export function formatDateShort(iso) {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return String(iso);
  return new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ day: "2-digit", month: "2-digit" })).format(d);
}

export function formatDateTime(iso) {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return String(iso);
  return new Intl.DateTimeFormat("vi-VN", dateTimeOptions({ day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" })).format(d);
}

export function formatClock(totalSeconds) {
  const s = Math.max(0, Math.floor(totalSeconds));
  const hrs = String(Math.floor(s / 3600)).padStart(2, "0");
  const mins = String(Math.floor((s % 3600) / 60)).padStart(2, "0");
  const secs = String(s % 60).padStart(2, "0");
  return `${hrs}:${mins}:${secs}`;
}

export function formatMinutes(mins) {
  const m = Number(mins || 0);
  if (m <= 0) return "0p";
  const h = Math.floor(m / 60);
  const r = m % 60;
  return h > 0 ? (r > 0 ? `${h}g ${r}p` : `${h}g`) : `${r}p`;
}

export function currentProject() {
  return state.projects.find(p => p.id === state.activeProjectId) || null;
}

export function currentWorkspace() {
  return state.workspaces.find(w => w.id === state.activeWorkspaceId) || null;
}

export function currentProjectRole() {
  return state.boardData?.currentUserRole || currentProject()?.currentUserRole || "Viewer";
}

export function isPmOrAbove() {
  return currentProjectRole() === "ProjectManager";
}

export function isMemberOrAbove() {
  const r = currentProjectRole();
  return r === "ProjectManager" || r === "TeamMember";
}

export function isProjectArchived() {
  return currentProject()?.status === "Archived";
}

export function showToast(message, isError = false) {
  const toastEl = document.getElementById("app-toast");
  const iconEl = document.getElementById("toast-icon");
  toastEl.classList.toggle("toast-error", !!isError);
  iconEl.className = isError ? "bi bi-exclamation-triangle-fill me-2" : "bi bi-check-circle-fill me-2";
  document.getElementById("toast-message").textContent = message;
  toastInstance.show();
}

export function handleError(err) {
  console.error(err);
  showToast(err?.message || "Thao tác thất bại.", true);
}


export function setProjectRiskState(data) {
  state.projectRiskData = data || null;
  const map = {};
  (data?.tasks || []).forEach(item => { map[item.taskId] = item; });
  state.projectRiskMap = map;
}

