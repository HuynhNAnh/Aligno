const apiBase = "/api/v1";
const accessTokenKey = "aligno-access-token";
const refreshTokenKey = "aligno-refresh-token";
const viewTitles = { overview: "Tổng quan", "my-tasks": "Việc của tôi", board: "Bảng công việc", backlog: "Công việc tồn", reports: "Báo cáo" };
let columns = [
  { id: "todo", title: "Cần làm", dot: "todo-dot" },
  { id: "progress", title: "Đang thực hiện", dot: "progress-dot", limit: "ĐANG LÀM 3" },
  { id: "review", title: "Chờ duyệt", dot: "review-dot" },
  { id: "done", title: "Hoàn tất", dot: "done-dot" }
];
const priorityLabels = { Low: "Thấp", Medium: "Trung bình", High: "Cao", Urgent: "Khẩn cấp" };
const typeLabels = { Story: "Câu chuyện", Task: "Công việc" };
let tasks = [];
let currentUser;
let activeProject;
let projectMembers = [];
let activeView = "overview";
let searchTerm = "";
let draggedTaskId = null;
let toast;
let taskModal;
let loginModal;

async function apiRequest(path, options = {}) {
  const headers = new Headers(options.headers || {});
  headers.set("Content-Type", "application/json");

  const accessToken = sessionStorage.getItem(accessTokenKey);
  if (accessToken) headers.set("Authorization", `Bearer ${accessToken}`);

  const response = await fetch(`${apiBase}${path}`, { ...options, headers });
  const body = await response.json().catch(() => null);

  if (!response.ok) {
    const message = body?.message || body?.title || `API request failed (${response.status}).`;
    throw new Error(message);
  }

  return body?.data;
}

function taskDisplayId(task) {
  return task.taskCode || task.code || task.id;
}

function columnCategoryToUiStatus(category) {
  switch (String(category).toLowerCase()) {
    case "inprogress": return "progress";
    case "inreview": return "review";
    case "done": return "done";
    default: return "todo";
  }
}

function columnDot(category) {
  switch (String(category).toLowerCase()) {
    case "inprogress": return "progress-dot";
    case "inreview": return "review-dot";
    case "done": return "done-dot";
    default: return "todo-dot";
  }
}

function mapTask(task, column) {
  const assigneeName = task.assignee?.fullName || "Chưa phân công";
  const initials = assigneeName.split(/\s+/).map(part => part[0]).join("").slice(-2).toUpperCase() || "?";
  return {
    ...task,
    code: task.taskCode,
    type: task.taskType,
    status: columnCategoryToUiStatus(column?.columnCategory),
    assignee: assigneeName,
    assigneeId: task.assignee?.id || null,
    initials,
    avatar: "avatar-user",
    due: task.dueDate ? new Date(task.dueDate).toLocaleDateString("vi-VN") : "Chưa đặt",
    tags: (task.labels || []).map(label => label.name),
    rowVersion: task.rowVersion
  };
}

async function loadProjectBoard() {
  const board = await apiRequest(`/projects/${activeProject.id}/board`);
  columns = board.columns.map(item => ({
    id: item.column.id,
    title: item.column.name,
    dot: columnDot(item.column.columnCategory),
    category: item.column.columnCategory,
    limit: item.column.wipLimit ? `ĐANG LÀM ${item.column.wipLimit}` : ""
  }));
  tasks = board.columns.flatMap(item => item.tasks.map(task => mapTask(task, item.column)));
}

async function loadProjectContext() {
  currentUser = await apiRequest("/users/me");
  const workspaces = await apiRequest("/workspaces");
  const workspace = workspaces?.[0];
  if (!workspace) throw new Error("Tài khoản chưa có workspace.");

  const projects = await apiRequest(`/workspaces/${workspace.id}/projects`);
  activeProject = projects?.[0];
  if (!activeProject) throw new Error("Workspace chưa có project.");

  projectMembers = await apiRequest(`/projects/${activeProject.id}/members`) || [];
  await loadProjectBoard();
  populateAssignees();
  updateUserDetails();
}

function populateAssignees() {
  const select = document.getElementById("task-assignee");
  if (!select) return;
  select.innerHTML = `<option value="">Chưa phân công</option>${projectMembers.map(member =>
    `<option value="${member.userId}">${escapeHtml(member.fullName)}</option>`).join("")}`;
}

function updateUserDetails() {
  if (!currentUser) return;
  const name = currentUser.fullName || "Người dùng";
  const initials = name.split(/\s+/).map(part => part[0]).join("").slice(-2).toUpperCase();
  document.querySelectorAll(".profile-copy strong").forEach(element => { element.textContent = name; });
  document.querySelectorAll(".top-avatar, .profile-button .avatar").forEach(element => { element.textContent = initials; });
  document.querySelectorAll(".breadcrumbs span").forEach(element => { element.textContent = activeProject?.name || "Aligno"; });
}

function showLogin(message = "") {
  const error = document.getElementById("login-error");
  if (error) {
    error.textContent = message;
    error.classList.toggle("d-none", !message);
  }
  loginModal.show();
}

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, character => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  })[character]);
}

function filteredTasks() {
  const query = searchTerm.trim().toLowerCase();
  return tasks.filter(task => !query || `${taskDisplayId(task)} ${task.title} ${task.assignee} ${task.tags.join(" ")}`.toLowerCase().includes(query));
}

function getTaskCounts() {
  return tasks.reduce((count, task) => {
    count[task.status] = (count[task.status] || 0) + 1;
    return count;
  }, {});
}

function getColumnTaskCount(column) {
  return tasks.filter(task => task.status === columnCategoryToUiStatus(column.category)).length;
}

function taskMarkup(task) {
  const tagClass = tag => {
    const name = tag.toLowerCase();
    if (name.includes("thiết kế") || name.includes("làm quen")) return "";
    if (name.includes("website") || name.includes("giao diện")) return "tag-blue";
    if (name.includes("nghiên cứu") || name.includes("hệ thống")) return "tag-green";
    return "tag-orange";
  };
  return `<article class="task-card" data-task-id="${escapeHtml(task.id)}" draggable="true">
    <div class="task-card-top"><span class="task-type"><i class="bi bi-${task.type === "Story" ? "bookmark-star" : "check2-square"}"></i>${escapeHtml(typeLabels[task.type] || task.type)}</span><span class="task-id">${escapeHtml(taskDisplayId(task))}</span></div>
    <h3 class="task-title">${escapeHtml(task.title)}</h3>
    <div class="task-tags">${task.tags.map(tag => `<span class="task-tag ${tagClass(tag)}">${escapeHtml(tag)}</span>`).join("")}</div>
    <div class="task-card-footer"><span class="task-due ${task.overdue ? "overdue" : ""}"><i class="bi bi-calendar3"></i>${escapeHtml(task.due)}</span><span class="task-assignee"><span class="avatar ${escapeHtml(task.avatar)}">${escapeHtml(task.initials)}</span>${escapeHtml(task.assignee.split(" ")[0])}</span></div>
  </article>`;
}

function pageHeading(eyebrow, title, description, actions = "") {
  return `<div class="page-heading"><div><div class="eyebrow">${eyebrow}</div><h1>${title}</h1><p>${description}</p></div><div class="heading-actions">${actions}</div></div>`;
}

function createTaskButton() {
  return `<button class="btn btn-primary" data-create-task><i class="bi bi-plus-lg me-1"></i>Tạo công việc</button>`;
}

function renderOverview() {
  const counts = getTaskCounts();
  const completed = counts.done || 0;
  const total = tasks.length;
  const progress = total ? Math.round(completed / total * 100) : 0;
  const today = new Intl.DateTimeFormat("vi-VN", { weekday: "long", day: "numeric", month: "long", year: "numeric" }).format(new Date()).toUpperCase();
  const userName = escapeHtml(currentUser?.fullName || "bạn");
  return `${pageHeading(today, `Chào buổi sáng, ${userName} <span class='wave'>✦</span>`, "Cùng xem hôm nay các dự án của bạn đang tiến triển thế nào.", `<span class="date-pill"><i class="bi bi-calendar3"></i> 16 – 27 tháng 3 <i class="bi bi-chevron-down"></i></span>${createTaskButton()}`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Công việc đang mở</span><span class="stat-icon violet"><i class="bi bi-check2-square"></i></span></div><div class="stat-value">${(counts.todo || 0) + (counts.progress || 0) + (counts.review || 0)}<span class="stat-change"><i class="bi bi-arrow-up-right"></i> 12%</span></div><div class="stat-foot">So với sprint trước</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đang thực hiện</span><span class="stat-icon blue"><i class="bi bi-arrow-repeat"></i></span></div><div class="stat-value">${counts.progress || 0}<span class="stat-change">Đúng tiến độ</span></div><div class="stat-foot">Trên tất cả dự án</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đã hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${completed}<span class="stat-change"><i class="bi bi-arrow-up-right"></i> 8%</span></div><div class="stat-foot">Công việc hoàn thành trong sprint</div></article>
      <article class="stat-card"><div class="stat-top"><span>Cần duyệt</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">${counts.review || 0}<span class="stat-change" style="color:#e99a57">Chờ quản lý</span></div><div class="stat-foot">Sẵn sàng nhận phản hồi</div></article>
    </div>
    <div class="dashboard-grid">
      <section class="panel sprint-panel">
        <div class="panel-header"><div><h2 class="panel-title">Tiến độ sprint</h2><p class="panel-subtitle">Sprint 04 · Ra mắt sản phẩm</p></div><div class="sprint-meta"><span class="meta-dot"></span> Còn 8 ngày <button class="text-link" data-view="reports">Chi tiết <i class="bi bi-arrow-up-right"></i></button></div></div>
        <div class="sprint-body"><div class="chart-area"><div class="chart-legend"><span><i class="legend-line"></i>Đã hoàn thành</span><span><i class="legend-dashed"></i>Tiến độ lý tưởng</span></div>
          <svg class="sprint-chart" viewBox="0 0 500 145" preserveAspectRatio="none" role="img" aria-label="Biểu đồ tiến độ sprint"><defs><linearGradient id="chartFill" x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stop-color="#635bff" stop-opacity=".16"/><stop offset="100%" stop-color="#635bff" stop-opacity="0"/></linearGradient></defs>
            <path d="M5 22 L495 124" fill="none" stroke="#d7d8e2" stroke-width="2" stroke-dasharray="5 6"/><path d="M5 20 C48 28 62 39 100 44 S163 62 198 67 S265 80 300 82 S363 97 398 101 S460 114 495 119 L495 145 L5 145Z" fill="url(#chartFill)"/><path d="M5 20 C48 28 62 39 100 44 S163 62 198 67 S265 80 300 82 S363 97 398 101 S460 114 495 119" fill="none" stroke="#635bff" stroke-width="3" stroke-linecap="round"/><circle cx="300" cy="82" r="4" fill="#fff" stroke="#635bff" stroke-width="2"/>
            <path d="M0 40H500M0 80H500M0 120H500" stroke="#f0f1f5" stroke-width="1"/></svg><div class="chart-labels"><span>10/03</span><span>13/03</span><span>16/03</span><span>19/03</span><span>22/03</span></div></div>
          <div class="sprint-summary"><div class="summary-item"><small>Điểm công việc</small><strong>34 <span class="summary-note">/ 48 điểm</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:71%"></div></div></div><div class="summary-item"><small>Công việc hoàn tất</small><strong>${completed} <span class="summary-note">/ ${total}</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:${progress}%"></div></div></div></div>
        </div>
      </section>
      <section class="panel activity-panel"><div class="panel-header"><div><h2 class="panel-title">Hoạt động gần đây</h2><p class="panel-subtitle">Cập nhật mới nhất từ nhóm</p></div><button class="text-link" aria-label="Thêm hoạt động"><i class="bi bi-three-dots"></i></button></div>
        <div class="activity-list">
          <div class="activity-item"><span class="activity-avatar initial">AM</span><div class="activity-copy"><strong>Alex Morgan</strong> chuyển <strong>ALG-17</strong> sang Chờ duyệt<time>12 phút trước</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial" style="background:#fff0e4;color:#df8750">SR</span><div class="activity-copy"><strong>Sam Rivera</strong> bình luận về <strong>ALG-22</strong><time>48 phút trước</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial" style="background:#e5f4ef;color:#329b7c">TK</span><div class="activity-copy"><strong>Taylor Kim</strong> hoàn thành <strong>ALG-14</strong><time>2 giờ trước</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial">JD</span><div class="activity-copy"><strong>Bạn</strong> tạo Sprint 04<time>Hôm qua lúc 16:32</time></div></div>
        </div>
      </section>
    </div>
    <section class="projects-section"><div class="panel-header px-0 pt-3 pb-3"><div><h2 class="panel-title">Dự án của bạn</h2><p class="panel-subtitle">Theo dõi nhanh tiến độ của cả nhóm</p></div><button class="text-link" data-view="board">Tất cả dự án <i class="bi bi-arrow-right"></i></button></div>
      <div class="project-grid">
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon violet-bg"><i class="bi bi-rocket-takeoff"></i></span>Ra mắt sản phẩm</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Tiến độ dự án</span><strong>68%</strong></div><div class="progress"><div class="progress-bar" style="width:68%"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-user">JD</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-b">SR</span><span class="avatar avatar-more">+3</span></div><span><i class="bi bi-check2-square"></i> ${total} việc</span><span><i class="bi bi-calendar3"></i> 28/03</span></div></article>
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon blue-bg"><i class="bi bi-window"></i></span>Làm mới website</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Tiến độ dự án</span><strong>42%</strong></div><div class="progress"><div class="progress-bar" style="width:42%;background:#56a5ed"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-c">TK</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-more">+2</span></div><span><i class="bi bi-check2-square"></i> 18 việc</span><span><i class="bi bi-calendar3"></i> 04/04</span></div></article>
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon orange-bg"><i class="bi bi-phone"></i></span>Ứng dụng di động</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Tiến độ dự án</span><strong>31%</strong></div><div class="progress"><div class="progress-bar" style="width:31%;background:#ef9c6a"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-b">SR</span><span class="avatar avatar-user">JD</span><span class="avatar avatar-more">+4</span></div><span><i class="bi bi-check2-square"></i> 24 việc</span><span><i class="bi bi-calendar3"></i> 12/04</span></div></article>
      </div>
    </section>`;
}

function renderBoard() {
  return `${pageHeading("RA MẮT SẢN PHẨM / SPRINT 04", "Bảng sprint", "Lên kế hoạch, theo dõi và cùng nhau hoàn thành công việc.", `<button class="btn btn-light" data-view="backlog"><i class="bi bi-list-task me-1"></i> Công việc tồn</button>${createTaskButton()}`)}
    <div class="review-note"><i class="bi bi-shield-check"></i><span><strong>Đang bật quy trình duyệt.</strong> Thành viên chuyển việc sang Chờ duyệt; chỉ quản lý dự án mới có thể xác nhận Hoàn tất.</span></div>
    <div class="board-toolbar"><div class="board-info"><span><i class="bi bi-calendar3 me-1"></i> 10/03 – 24/03</span><span>·</span><span> Mục tiêu sprint: Ra mắt trải nghiệm mới</span></div><div class="d-flex align-items-center gap-2"><div class="board-members"><span class="avatar avatar-user">JD</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-b">SR</span><span class="avatar avatar-c">TK</span></div><button class="icon-button" aria-label="Tùy chọn bảng"><i class="bi bi-sliders2"></i></button></div></div>
    <div class="board-grid">${columns.map(column => `<section class="board-column" data-status="${column.id}"><header class="column-heading"><span class="column-dot ${column.dot}"></span>${column.title}<span class="column-count" data-count="${column.id}">0</span>${column.limit ? `<span class="column-limit">${column.limit}</span>` : ""}</header><div class="task-list" data-task-list="${column.id}"></div></section>`).join("")}</div>`;
}

function renderBacklog() {
  const visible = filteredTasks();
  const rows = visible.map(task => `<tr><td><span class="backlog-task-name"><i class="bi bi-${task.type === "Story" ? "bookmark-star" : "check2-square"}"></i>${escapeHtml(task.title)}</span></td><td>${escapeHtml(taskDisplayId(task))}</td><td><span class="priority-label ${escapeHtml(task.priority)}">${escapeHtml(priorityLabels[task.priority] || task.priority)}</span></td><td><span class="task-assignee"><span class="avatar ${escapeHtml(task.avatar)}">${escapeHtml(task.initials)}</span>${escapeHtml(task.assignee)}</span></td><td><span class="task-tag ${task.status === "done" ? "tag-green" : task.status === "review" ? "tag-orange" : ""}">${escapeHtml(columns.find(column => columnCategoryToUiStatus(column.category) === task.status)?.title || "Cần làm")}</span></td><td>${escapeHtml(task.due)}</td></tr>`).join("");
  return `${pageHeading("RA MẮT SẢN PHẨM", "Danh sách công việc", "Sắp xếp ý tưởng và chọn việc cần ưu tiên tiếp theo.", `<button class="date-pill"><i class="bi bi-filter"></i> Bộ lọc</button>${createTaskButton()}`)}
    <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Công việc <span class="column-count ms-1">${visible.length}</span></h2><p class="panel-subtitle">Các việc đã được ưu tiên cho những sprint sắp tới</p></div><button class="icon-button" aria-label="Thêm tùy chọn"><i class="bi bi-three-dots"></i></button></div>
      <div class="backlog-table-wrap"><table class="backlog-table"><thead><tr><th>Công việc</th><th>Mã</th><th>Ưu tiên</th><th>Người phụ trách</th><th>Trạng thái</th><th>Hạn hoàn thành</th></tr></thead><tbody>${rows || `<tr><td colspan="6"><div class="empty-search">Không tìm thấy công việc phù hợp.</div></td></tr>`}</tbody></table></div></section>`;
}

function renderMyTasks() {
  const currentUserName = currentUser?.fullName || "";
  const visible = filteredTasks().filter(task => task.assignee === currentUserName && task.status !== "done");
  return `${pageHeading("KHÔNG GIAN CỦA BẠN", "Việc của tôi", "Tập trung vào những việc đang cần bạn xử lý.", `<button class="filter-select btn btn-light"><i class="bi bi-filter me-1"></i> Việc chưa hoàn tất</button>${createTaskButton()}`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Được giao cho bạn</span><span class="stat-icon violet"><i class="bi bi-person-check"></i></span></div><div class="stat-value">${visible.length}</div><div class="stat-foot">Việc đang mở trong các dự án</div></article>
      <article class="stat-card"><div class="stat-top"><span>Đến hạn hôm nay</span><span class="stat-icon orange"><i class="bi bi-alarm"></i></span></div><div class="stat-value">${visible.filter(task => task.due === "Hôm nay").length}</div><div class="stat-foot">Tiếp tục giữ nhịp làm việc</div></article>
      <article class="stat-card"><div class="stat-top"><span>Chờ duyệt</span><span class="stat-icon blue"><i class="bi bi-eye"></i></span></div><div class="stat-value">${visible.filter(task => task.status === "review").length}</div><div class="stat-foot">Đã gửi để quản lý phê duyệt</div></article>
      <article class="stat-card"><div class="stat-top"><span>Hoàn tất sprint này</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${tasks.filter(task => task.assignee === currentUserName && task.status === "done").length}</div><div class="stat-foot">Bạn đang làm rất tốt</div></article>
    </div>
    <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Công việc đang mở</h2><p class="panel-subtitle">Các việc được giao cho ${escapeHtml(currentUserName)}</p></div><button class="icon-button" aria-label="Thêm tùy chọn"><i class="bi bi-three-dots"></i></button></div><div class="backlog-table-wrap"><table class="backlog-table"><thead><tr><th>Công việc</th><th>Mã</th><th>Ưu tiên</th><th>Dự án</th><th>Trạng thái</th><th>Hạn hoàn thành</th></tr></thead><tbody>${visible.map(task => `<tr><td><span class="backlog-task-name"><i class="bi bi-check2-square"></i>${escapeHtml(task.title)}</span></td><td>${escapeHtml(taskDisplayId(task))}</td><td><span class="priority-label ${escapeHtml(task.priority)}">${escapeHtml(priorityLabels[task.priority] || task.priority)}</span></td><td>${escapeHtml(activeProject?.name || "Aligno")}</td><td><span class="task-tag ${task.status === "review" ? "tag-orange" : task.status === "progress" ? "tag-blue" : ""}">${escapeHtml(columns.find(column => columnCategoryToUiStatus(column.category) === task.status)?.title || "Cần làm")}</span></td><td>${escapeHtml(task.due)}</td></tr>`).join("") || `<tr><td colspan="6"><div class="empty-search">Bạn đã xử lý hết việc rồi. Hãy tận hưởng chút thời gian nghỉ nhé!</div></td></tr>`}</tbody></table></div></section>`;
}

function renderReports() {
  const completed = tasks.filter(task => task.status === "done").length;
  const values = [42, 58, 48, 73, 62, 88, 70, 96, 78, 100, 84, 94];
  const counts = getTaskCounts();
  return `${pageHeading("RA MẮT SẢN PHẨM", "Báo cáo sprint", "Theo dõi nhịp độ và kết quả làm việc của cả nhóm.", `<button class="date-pill"><i class="bi bi-calendar3"></i> Sprint 04 <i class="bi bi-chevron-down"></i></button><button class="btn btn-light"><i class="bi bi-download me-1"></i> Xuất báo cáo</button>`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Tốc độ hoàn thành</span><span class="stat-icon violet"><i class="bi bi-lightning-charge"></i></span></div><div class="stat-value">34 <span class="stat-change">+ 12%</span></div><div class="stat-foot">Điểm công việc đã hoàn thành</div></article>
      <article class="stat-card"><div class="stat-top"><span>Tỷ lệ hoàn tất</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${tasks.length ? Math.round(completed / tasks.length * 100) : 0}%</div><div class="stat-foot">Công việc đã hoàn tất trong sprint</div></article>
      <article class="stat-card"><div class="stat-top"><span>Thời gian thực hiện</span><span class="stat-icon blue"><i class="bi bi-stopwatch"></i></span></div><div class="stat-value">2,4 <span class="stat-change">ngày TB</span></div><div class="stat-foot">Từ lúc bắt đầu đến khi hoàn tất</div></article>
      <article class="stat-card"><div class="stat-top"><span>Thời gian duyệt</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">4,2 <span class="stat-change" style="color:#9296a7">giờ TB</span></div><div class="stat-foot">Thời gian chờ phê duyệt</div></article>
    </div>
    <div class="report-grid">
      <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Biểu đồ burndown sprint</h2><p class="panel-subtitle">Điểm công việc còn lại · Sprint 04</p></div><button class="icon-button" aria-label="Tùy chọn biểu đồ"><i class="bi bi-three-dots"></i></button></div><div class="report-chart"><div class="report-bars">${values.map((height, index) => `<div class="report-bar-group"><span class="report-bar primary" style="height:${height}%"></span><span class="report-bar" style="height:${Math.max(10, 100 - index * 6)}%"></span></div>`).join("")}</div><div class="report-labels"><span>10/03</span><span>13/03</span><span>16/03</span><span>19/03</span><span>22/03</span></div></div></section>
      <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Khối lượng công việc</h2><p class="panel-subtitle">Số việc theo trạng thái hiện tại</p></div></div>
        ${columns.map(column => `<div class="report-stat"><span><i class="column-dot ${column.dot} d-inline-block me-2"></i>${column.title}</span><strong>${getColumnTaskCount(column)} việc</strong></div>`).join("")}
        <div class="report-stat"><span>Năng lực nhóm đã sử dụng</span><strong>78%</strong></div>
      </section>
    </div>`;
}

function renderBoardTasks() {
  const visible = filteredTasks();
  columns.forEach(column => {
    const columnTasks = visible.filter(task => task.status === columnCategoryToUiStatus(column.category));
    const list = document.querySelector(`[data-task-list="${column.id}"]`);
    const count = document.querySelector(`[data-count="${column.id}"]`);
    if (list) list.innerHTML = columnTasks.map(taskMarkup).join("") || `<div class="task-empty">Chưa có công việc</div>`;
    if (count) count.textContent = columnTasks.length;
  });
}

function render() {
  const renderers = { overview: renderOverview, board: renderBoard, backlog: renderBacklog, "my-tasks": renderMyTasks, reports: renderReports };
  document.getElementById("view-content").innerHTML = renderers[activeView]();
  document.getElementById("breadcrumb-current").textContent = viewTitles[activeView];
  document.querySelectorAll(".side-nav .nav-link").forEach(link => link.classList.toggle("active", link.dataset.view === activeView));
  document.getElementById("my-task-count").textContent = tasks.filter(task => task.assignee === currentUser?.fullName && task.status !== "done").length;
  if (activeView === "board") renderBoardTasks();
}

function showToast(message) {
  document.getElementById("toast-message").textContent = message;
  toast.show();
}

function setView(view) {
  if (!viewTitles[view]) return;
  activeView = view;
  render();
  document.getElementById("sidebar").classList.remove("open");
  document.getElementById("sidebar-backdrop").classList.remove("visible");
  window.scrollTo({ top: 0, behavior: "smooth" });
}

document.addEventListener("click", event => {
  const viewButton = event.target.closest("[data-view]");
  if (viewButton) {
    setView(viewButton.dataset.view);
    return;
  }
  if (event.target.closest("[data-create-task]")) {
    document.getElementById("task-form").reset();
    taskModal.show();
  }
});

document.getElementById("global-search").addEventListener("input", event => {
  searchTerm = event.target.value;
  if (["board", "backlog", "my-tasks"].includes(activeView)) render();
});

document.getElementById("task-form").addEventListener("submit", async event => {
  event.preventDefault();
  const title = document.getElementById("task-title").value.trim();
  if (!title) return;
  const submitButton = event.submitter;
  submitButton.disabled = true;
  try {
    const firstColumn = columns[0];
    const task = await apiRequest(`/projects/${activeProject.id}/tasks`, {
      method: "POST",
      body: JSON.stringify({
        title,
        taskType: "Task",
        priority: document.getElementById("task-priority").value,
        sprintId: activeProject.activeSprint?.id || null,
        columnId: firstColumn?.id || null,
        assigneeId: document.getElementById("task-assignee").value || null
      })
    });
    await loadProjectBoard();
    taskModal.hide();
    render();
    showToast(`Đã tạo ${taskDisplayId(task)} và thêm vào ${firstColumn?.title || "Cần làm"}.`);
  } catch (error) {
    showToast(error.message);
  } finally {
    submitButton.disabled = false;
  }
});

document.addEventListener("dragstart", event => {
  const card = event.target.closest(".task-card");
  if (!card || activeView !== "board") return;
  draggedTaskId = card.dataset.taskId;
  card.classList.add("dragging");
  event.dataTransfer.effectAllowed = "move";
  event.dataTransfer.setData("text/plain", draggedTaskId);
});
document.addEventListener("dragend", event => {
  event.target.closest(".task-card")?.classList.remove("dragging");
  document.querySelectorAll(".board-column").forEach(column => column.classList.remove("drag-over"));
});
document.addEventListener("dragover", event => {
  const column = event.target.closest(".board-column");
  if (!column || activeView !== "board") return;
  event.preventDefault();
  column.classList.add("drag-over");
});
document.addEventListener("dragleave", event => {
  const column = event.target.closest(".board-column");
  if (column && !column.contains(event.relatedTarget)) column.classList.remove("drag-over");
});
document.addEventListener("drop", async event => {
  const column = event.target.closest(".board-column");
  if (!column || !draggedTaskId) return;
  event.preventDefault();
  const targetColumn = columns.find(item => item.id === column.dataset.status);
  const task = tasks.find(item => item.id === draggedTaskId);
  if (!task || !targetColumn) return;
  const targetStatus = columnCategoryToUiStatus(targetColumn.category);
  if (targetStatus === "done" && task.status !== "review") {
    showToast("Hãy chuyển công việc sang Chờ duyệt trước khi xác nhận Hoàn tất.");
  } else {
    try {
      await apiRequest(`/tasks/${task.id}/move`, {
        method: "PATCH",
        body: JSON.stringify({
          targetColumnId: targetColumn.id,
          rowVersion: task.rowVersion
        })
      });
      await loadProjectBoard();
      render();
      showToast(`Đã chuyển ${taskDisplayId(task)} sang ${targetColumn.title}.`);
    } catch (error) {
      showToast(error.message);
    }
  }
  draggedTaskId = null;
});

document.getElementById("mobile-menu").addEventListener("click", () => {
  document.getElementById("sidebar").classList.add("open");
  document.getElementById("sidebar-backdrop").classList.add("visible");
});
document.getElementById("sidebar-backdrop").addEventListener("click", () => {
  document.getElementById("sidebar").classList.remove("open");
  document.getElementById("sidebar-backdrop").classList.remove("visible");
});
document.addEventListener("keydown", event => {
  if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
    event.preventDefault();
    document.getElementById("global-search").focus();
  }
});

document.getElementById("current-year").textContent = new Date().getFullYear();
toast = bootstrap.Toast.getOrCreateInstance(document.getElementById("app-toast"), { delay: 3200 });
taskModal = bootstrap.Modal.getOrCreateInstance(document.getElementById("task-modal"));
loginModal = bootstrap.Modal.getOrCreateInstance(document.getElementById("login-modal"), { backdrop: "static", keyboard: false });

document.getElementById("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  const submitButton = event.submitter;
  submitButton.disabled = true;
  try {
    const response = await apiRequest("/auth/login", {
      method: "POST",
      body: JSON.stringify({
        email: document.getElementById("login-email").value.trim(),
        password: document.getElementById("login-password").value
      })
    });
    sessionStorage.setItem(accessTokenKey, response.accessToken);
    sessionStorage.setItem(refreshTokenKey, response.refreshToken);
    await loadProjectContext();
    loginModal.hide();
    render();
    showToast(`Xin chào ${currentUser.fullName}.`);
  } catch (error) {
    showLogin(error.message);
  } finally {
    submitButton.disabled = false;
  }
});

async function initializeApp() {
  render();
  if (!sessionStorage.getItem(accessTokenKey)) {
    showLogin();
    return;
  }

  try {
    await loadProjectContext();
    render();
  } catch (error) {
    sessionStorage.removeItem(accessTokenKey);
    sessionStorage.removeItem(refreshTokenKey);
    showLogin(error.message);
  }
}

initializeApp();
