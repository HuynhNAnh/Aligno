const initialTasks = [
  { id: "ALG-24", title: "Finalize onboarding flow wireframes", type: "Story", status: "todo", priority: "High", assignee: "Alex Morgan", initials: "AM", avatar: "avatar-a", due: "Today", tags: ["Design", "Onboarding"] },
  { id: "ALG-25", title: "Set up analytics events for sign up", type: "Task", status: "todo", priority: "Medium", assignee: "Jordan Davis", initials: "JD", avatar: "avatar-user", due: "Mar 18", tags: ["Analytics"] },
  { id: "ALG-26", title: "Review competitor pricing pages", type: "Task", status: "todo", priority: "Low", assignee: "Sam Rivera", initials: "SR", avatar: "avatar-b", due: "Mar 20", tags: ["Research"] },
  { id: "ALG-19", title: "Build responsive navigation menu", type: "Story", status: "progress", priority: "Urgent", assignee: "Jordan Davis", initials: "JD", avatar: "avatar-user", due: "Today", tags: ["Frontend", "Web"] },
  { id: "ALG-21", title: "Create shared button components", type: "Task", status: "progress", priority: "High", assignee: "Taylor Kim", initials: "TK", avatar: "avatar-c", due: "Mar 17", tags: ["UI kit"] },
  { id: "ALG-22", title: "Connect email verification service", type: "Task", status: "progress", priority: "Medium", assignee: "Alex Morgan", initials: "AM", avatar: "avatar-a", due: "Mar 19", tags: ["Backend"] },
  { id: "ALG-17", title: "Design empty states for dashboard", type: "Story", status: "review", priority: "High", assignee: "Sam Rivera", initials: "SR", avatar: "avatar-b", due: "Today", tags: ["Design", "Dashboard"] },
  { id: "ALG-18", title: "Add keyboard shortcuts for search", type: "Task", status: "review", priority: "Medium", assignee: "Taylor Kim", initials: "TK", avatar: "avatar-c", due: "Mar 18", tags: ["Product"] },
  { id: "ALG-12", title: "Set up project repository", type: "Task", status: "done", priority: "Medium", assignee: "Jordan Davis", initials: "JD", avatar: "avatar-user", due: "Mar 12", tags: ["DevOps"] },
  { id: "ALG-14", title: "Define visual design direction", type: "Story", status: "done", priority: "High", assignee: "Alex Morgan", initials: "AM", avatar: "avatar-a", due: "Mar 14", tags: ["Design"] }
];

const storageKey = "aligno-demo-tasks";
const viewTitles = { overview: "Overview", "my-tasks": "My tasks", board: "Board", backlog: "Backlog", reports: "Reports" };
const columns = [
  { id: "todo", title: "To do", dot: "todo-dot" },
  { id: "progress", title: "In progress", dot: "progress-dot", limit: "WIP 3" },
  { id: "review", title: "In review", dot: "review-dot" },
  { id: "done", title: "Done", dot: "done-dot" }
];
let tasks = loadTasks();
let activeView = "overview";
let searchTerm = "";
let draggedTaskId = null;
let toast;
let taskModal;

function loadTasks() {
  try {
    const stored = JSON.parse(localStorage.getItem(storageKey));
    return Array.isArray(stored) ? stored : [...initialTasks];
  } catch {
    return [...initialTasks];
  }
}

function saveTasks() {
  localStorage.setItem(storageKey, JSON.stringify(tasks));
}

function escapeHtml(value) {
  return String(value).replace(/[&<>"']/g, character => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  })[character]);
}

function filteredTasks() {
  const query = searchTerm.trim().toLowerCase();
  return tasks.filter(task => !query || `${task.id} ${task.title} ${task.assignee} ${task.tags.join(" ")}`.toLowerCase().includes(query));
}

function getTaskCounts() {
  return tasks.reduce((count, task) => {
    count[task.status] = (count[task.status] || 0) + 1;
    return count;
  }, {});
}

function taskMarkup(task) {
  const tagClass = tag => {
    const name = tag.toLowerCase();
    if (name.includes("design") || name.includes("onboarding")) return "";
    if (name.includes("web") || name.includes("front")) return "tag-blue";
    if (name.includes("research") || name.includes("backend")) return "tag-green";
    return "tag-orange";
  };
  return `<article class="task-card" data-task-id="${escapeHtml(task.id)}" draggable="true">
    <div class="task-card-top"><span class="task-type"><i class="bi bi-${task.type === "Story" ? "bookmark-star" : "check2-square"}"></i>${escapeHtml(task.type)}</span><span class="task-id">${escapeHtml(task.id)}</span></div>
    <h3 class="task-title">${escapeHtml(task.title)}</h3>
    <div class="task-tags">${task.tags.map(tag => `<span class="task-tag ${tagClass(tag)}">${escapeHtml(tag)}</span>`).join("")}</div>
    <div class="task-card-footer"><span class="task-due ${task.overdue ? "overdue" : ""}"><i class="bi bi-calendar3"></i>${escapeHtml(task.due)}</span><span class="task-assignee"><span class="avatar ${escapeHtml(task.avatar)}">${escapeHtml(task.initials)}</span>${escapeHtml(task.assignee.split(" ")[0])}</span></div>
  </article>`;
}

function pageHeading(eyebrow, title, description, actions = "") {
  return `<div class="page-heading"><div><div class="eyebrow">${eyebrow}</div><h1>${title}</h1><p>${description}</p></div><div class="heading-actions">${actions}</div></div>`;
}

function createTaskButton() {
  return `<button class="btn btn-primary" data-create-task><i class="bi bi-plus-lg me-1"></i>New task</button>`;
}

function renderOverview() {
  const counts = getTaskCounts();
  const completed = counts.done || 0;
  const total = tasks.length;
  const progress = total ? Math.round(completed / total * 100) : 0;
  const today = new Intl.DateTimeFormat("en-US", { weekday: "long", month: "long", day: "numeric", year: "numeric" }).format(new Date()).toUpperCase();
  return `${pageHeading(today, "Good morning, Jordan <span class='wave'>✦</span>", "Here’s what’s happening with your projects today.", `<span class="date-pill"><i class="bi bi-calendar3"></i> Mar 16 – Mar 27 <i class="bi bi-chevron-down"></i></span>${createTaskButton()}`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Open tasks</span><span class="stat-icon violet"><i class="bi bi-check2-square"></i></span></div><div class="stat-value">${(counts.todo || 0) + (counts.progress || 0) + (counts.review || 0)}<span class="stat-change"><i class="bi bi-arrow-up-right"></i> 12%</span></div><div class="stat-foot">Compared to last sprint</div></article>
      <article class="stat-card"><div class="stat-top"><span>In progress</span><span class="stat-icon blue"><i class="bi bi-arrow-repeat"></i></span></div><div class="stat-value">${counts.progress || 0}<span class="stat-change">On track</span></div><div class="stat-foot">Across all your projects</div></article>
      <article class="stat-card"><div class="stat-top"><span>Completed</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${completed}<span class="stat-change"><i class="bi bi-arrow-up-right"></i> 8%</span></div><div class="stat-foot">Tasks finished this sprint</div></article>
      <article class="stat-card"><div class="stat-top"><span>Needs review</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">${counts.review || 0}<span class="stat-change" style="color:#e99a57">Awaiting PM</span></div><div class="stat-foot">Ready for your feedback</div></article>
    </div>
    <div class="dashboard-grid">
      <section class="panel sprint-panel">
        <div class="panel-header"><div><h2 class="panel-title">Sprint progress</h2><p class="panel-subtitle">Sprint 04 · Product launch</p></div><div class="sprint-meta"><span class="meta-dot"></span> 8 days left <button class="text-link" data-view="reports">Details <i class="bi bi-arrow-up-right"></i></button></div></div>
        <div class="sprint-body"><div class="chart-area"><div class="chart-legend"><span><i class="legend-line"></i>Completed</span><span><i class="legend-dashed"></i>Ideal progress</span></div>
          <svg class="sprint-chart" viewBox="0 0 500 145" preserveAspectRatio="none" role="img" aria-label="Sprint burndown chart"><defs><linearGradient id="chartFill" x1="0" x2="0" y1="0" y2="1"><stop offset="0%" stop-color="#635bff" stop-opacity=".16"/><stop offset="100%" stop-color="#635bff" stop-opacity="0"/></linearGradient></defs>
            <path d="M5 22 L495 124" fill="none" stroke="#d7d8e2" stroke-width="2" stroke-dasharray="5 6"/><path d="M5 20 C48 28 62 39 100 44 S163 62 198 67 S265 80 300 82 S363 97 398 101 S460 114 495 119 L495 145 L5 145Z" fill="url(#chartFill)"/><path d="M5 20 C48 28 62 39 100 44 S163 62 198 67 S265 80 300 82 S363 97 398 101 S460 114 495 119" fill="none" stroke="#635bff" stroke-width="3" stroke-linecap="round"/><circle cx="300" cy="82" r="4" fill="#fff" stroke="#635bff" stroke-width="2"/>
            <path d="M0 40H500M0 80H500M0 120H500" stroke="#f0f1f5" stroke-width="1"/></svg><div class="chart-labels"><span>Mar 10</span><span>Mar 13</span><span>Mar 16</span><span>Mar 19</span><span>Mar 22</span></div></div>
          <div class="sprint-summary"><div class="summary-item"><small>Story points</small><strong>34 <span class="summary-note">/ 48 pts</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:71%"></div></div></div><div class="summary-item"><small>Tasks completed</small><strong>${completed} <span class="summary-note">/ ${total}</span></strong><div class="progress mt-2"><div class="progress-bar" style="width:${progress}%"></div></div></div></div>
        </div>
      </section>
      <section class="panel activity-panel"><div class="panel-header"><div><h2 class="panel-title">Recent activity</h2><p class="panel-subtitle">The latest from your team</p></div><button class="text-link" aria-label="More activity"><i class="bi bi-three-dots"></i></button></div>
        <div class="activity-list">
          <div class="activity-item"><span class="activity-avatar initial">AM</span><div class="activity-copy"><strong>Alex Morgan</strong> moved <strong>ALG-17</strong> to In review<time>12 min ago</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial" style="background:#fff0e4;color:#df8750">SR</span><div class="activity-copy"><strong>Sam Rivera</strong> left a comment on <strong>ALG-22</strong><time>48 min ago</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial" style="background:#e5f4ef;color:#329b7c">TK</span><div class="activity-copy"><strong>Taylor Kim</strong> completed <strong>ALG-14</strong><time>2 hours ago</time></div></div>
          <div class="activity-item"><span class="activity-avatar initial">JD</span><div class="activity-copy"><strong>You</strong> created Sprint 04<time>Yesterday at 4:32 PM</time></div></div>
        </div>
      </section>
    </div>
    <section class="projects-section"><div class="panel-header px-0 pt-3 pb-3"><div><h2 class="panel-title">Your projects</h2><p class="panel-subtitle">A quick look at what your team is building</p></div><button class="text-link" data-view="board">All projects <i class="bi bi-arrow-right"></i></button></div>
      <div class="project-grid">
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon violet-bg"><i class="bi bi-rocket-takeoff"></i></span>Product launch</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Project progress</span><strong>68%</strong></div><div class="progress"><div class="progress-bar" style="width:68%"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-user">JD</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-b">SR</span><span class="avatar avatar-more">+3</span></div><span><i class="bi bi-check2-square"></i> ${total} tasks</span><span><i class="bi bi-calendar3"></i> Mar 28</span></div></article>
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon blue-bg"><i class="bi bi-window"></i></span>Website refresh</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Project progress</span><strong>42%</strong></div><div class="progress"><div class="progress-bar" style="width:42%;background:#56a5ed"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-c">TK</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-more">+2</span></div><span><i class="bi bi-check2-square"></i> 18 tasks</span><span><i class="bi bi-calendar3"></i> Apr 04</span></div></article>
        <article class="project-card"><div class="project-card-top"><div class="project-card-name"><span class="project-card-icon orange-bg"><i class="bi bi-phone"></i></span>Mobile app</div><i class="bi bi-three-dots"></i></div><div class="project-progress-label"><span>Project progress</span><strong>31%</strong></div><div class="progress"><div class="progress-bar" style="width:31%;background:#ef9c6a"></div></div><div class="project-card-footer"><div class="avatar-stack"><span class="avatar avatar-b">SR</span><span class="avatar avatar-user">JD</span><span class="avatar avatar-more">+4</span></div><span><i class="bi bi-check2-square"></i> 24 tasks</span><span><i class="bi bi-calendar3"></i> Apr 12</span></div></article>
      </div>
    </section>`;
}

function renderBoard() {
  return `${pageHeading("PRODUCT LAUNCH / SPRINT 04", "Sprint board", "Plan, track, and ship great work together.", `<button class="btn btn-light" data-view="backlog"><i class="bi bi-list-task me-1"></i> Backlog</button>${createTaskButton()}`)}
    <div class="review-note"><i class="bi bi-shield-check"></i><span><strong>Review gate is on.</strong> Team members move work to In review; only a project manager can approve it to Done.</span></div>
    <div class="board-toolbar"><div class="board-info"><span><i class="bi bi-calendar3 me-1"></i> Mar 10 – Mar 24</span><span>·</span><span> Sprint goal: Launch the new experience</span></div><div class="d-flex align-items-center gap-2"><div class="board-members"><span class="avatar avatar-user">JD</span><span class="avatar avatar-a">AM</span><span class="avatar avatar-b">SR</span><span class="avatar avatar-c">TK</span></div><button class="icon-button" aria-label="Board options"><i class="bi bi-sliders2"></i></button></div></div>
    <div class="board-grid">${columns.map(column => `<section class="board-column" data-status="${column.id}"><header class="column-heading"><span class="column-dot ${column.dot}"></span>${column.title}<span class="column-count" data-count="${column.id}">0</span>${column.limit ? `<span class="column-limit">${column.limit}</span>` : ""}</header><div class="task-list" data-task-list="${column.id}"></div></section>`).join("")}</div>`;
}

function renderBacklog() {
  const visible = filteredTasks();
  const rows = visible.map(task => `<tr><td><span class="backlog-task-name"><i class="bi bi-${task.type === "Story" ? "bookmark-star" : "check2-square"}"></i>${escapeHtml(task.title)}</span></td><td>${escapeHtml(task.id)}</td><td><span class="priority-label ${escapeHtml(task.priority)}">${escapeHtml(task.priority)}</span></td><td><span class="task-assignee"><span class="avatar ${escapeHtml(task.avatar)}">${escapeHtml(task.initials)}</span>${escapeHtml(task.assignee)}</span></td><td><span class="task-tag ${task.status === "done" ? "tag-green" : task.status === "review" ? "tag-orange" : ""}">${escapeHtml(columns.find(column => column.id === task.status)?.title || "To do")}</span></td><td>${escapeHtml(task.due)}</td></tr>`).join("");
  return `${pageHeading("PRODUCT LAUNCH", "Product backlog", "Keep ideas organized and prioritize what comes next.", `<button class="date-pill"><i class="bi bi-filter"></i> Filter</button>${createTaskButton()}`)}
    <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Backlog items <span class="column-count ms-1">${visible.length}</span></h2><p class="panel-subtitle">Prioritized work for your upcoming sprints</p></div><button class="icon-button" aria-label="More options"><i class="bi bi-three-dots"></i></button></div>
      <div class="backlog-table-wrap"><table class="backlog-table"><thead><tr><th>Task</th><th>Key</th><th>Priority</th><th>Assignee</th><th>Status</th><th>Due date</th></tr></thead><tbody>${rows || `<tr><td colspan="6"><div class="empty-search">No tasks match your search.</div></td></tr>`}</tbody></table></div></section>`;
}

function renderMyTasks() {
  const visible = filteredTasks().filter(task => task.assignee === "Jordan Davis" && task.status !== "done");
  return `${pageHeading("YOUR WORKSPACE", "My tasks", "Stay focused on the work that needs you.", `<button class="filter-select btn btn-light"><i class="bi bi-filter me-1"></i> My open tasks</button>${createTaskButton()}`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Assigned to you</span><span class="stat-icon violet"><i class="bi bi-person-check"></i></span></div><div class="stat-value">${visible.length}</div><div class="stat-foot">Open tasks across projects</div></article>
      <article class="stat-card"><div class="stat-top"><span>Due today</span><span class="stat-icon orange"><i class="bi bi-alarm"></i></span></div><div class="stat-value">${visible.filter(task => task.due === "Today").length}</div><div class="stat-foot">Keep your momentum going</div></article>
      <article class="stat-card"><div class="stat-top"><span>In review</span><span class="stat-icon blue"><i class="bi bi-eye"></i></span></div><div class="stat-value">${visible.filter(task => task.status === "review").length}</div><div class="stat-foot">Submitted for approval</div></article>
      <article class="stat-card"><div class="stat-top"><span>Done this sprint</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${tasks.filter(task => task.assignee === "Jordan Davis" && task.status === "done").length}</div><div class="stat-foot">Nice work, keep it up</div></article>
    </div>
    <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Your open work</h2><p class="panel-subtitle">Tasks assigned to Jordan Davis</p></div><button class="icon-button" aria-label="More options"><i class="bi bi-three-dots"></i></button></div><div class="backlog-table-wrap"><table class="backlog-table"><thead><tr><th>Task</th><th>Key</th><th>Priority</th><th>Project</th><th>Status</th><th>Due date</th></tr></thead><tbody>${visible.map(task => `<tr><td><span class="backlog-task-name"><i class="bi bi-check2-square"></i>${escapeHtml(task.title)}</span></td><td>${escapeHtml(task.id)}</td><td><span class="priority-label ${escapeHtml(task.priority)}">${escapeHtml(task.priority)}</span></td><td>Product launch</td><td><span class="task-tag ${task.status === "review" ? "tag-orange" : task.status === "progress" ? "tag-blue" : ""}">${escapeHtml(columns.find(column => column.id === task.status)?.title || "To do")}</span></td><td>${escapeHtml(task.due)}</td></tr>`).join("") || `<tr><td colspan="6"><div class="empty-search">You’re all caught up. Enjoy the breathing room.</div></td></tr>`}</tbody></table></div></section>`;
}

function renderReports() {
  const completed = tasks.filter(task => task.status === "done").length;
  const values = [42, 58, 48, 73, 62, 88, 70, 96, 78, 100, 84, 94];
  const counts = getTaskCounts();
  return `${pageHeading("PRODUCT LAUNCH", "Sprint reports", "A clear picture of your team’s momentum.", `<button class="date-pill"><i class="bi bi-calendar3"></i> Sprint 04 <i class="bi bi-chevron-down"></i></button><button class="btn btn-light"><i class="bi bi-download me-1"></i> Export</button>`)}
    <div class="stats-grid">
      <article class="stat-card"><div class="stat-top"><span>Velocity</span><span class="stat-icon violet"><i class="bi bi-lightning-charge"></i></span></div><div class="stat-value">34 <span class="stat-change">+ 12%</span></div><div class="stat-foot">Story points completed</div></article>
      <article class="stat-card"><div class="stat-top"><span>Completion rate</span><span class="stat-icon green"><i class="bi bi-check2-circle"></i></span></div><div class="stat-value">${tasks.length ? Math.round(completed / tasks.length * 100) : 0}%</div><div class="stat-foot">Tasks completed this sprint</div></article>
      <article class="stat-card"><div class="stat-top"><span>Cycle time</span><span class="stat-icon blue"><i class="bi bi-stopwatch"></i></span></div><div class="stat-value">2.4 <span class="stat-change">days avg.</span></div><div class="stat-foot">From start to completion</div></article>
      <article class="stat-card"><div class="stat-top"><span>Review time</span><span class="stat-icon orange"><i class="bi bi-eye"></i></span></div><div class="stat-value">4.2 <span class="stat-change" style="color:#9296a7">hrs avg.</span></div><div class="stat-foot">Waiting for approval</div></article>
    </div>
    <div class="report-grid">
      <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Sprint burndown</h2><p class="panel-subtitle">Remaining story points · Sprint 04</p></div><button class="icon-button" aria-label="Chart options"><i class="bi bi-three-dots"></i></button></div><div class="report-chart"><div class="report-bars">${values.map((height, index) => `<div class="report-bar-group"><span class="report-bar primary" style="height:${height}%"></span><span class="report-bar" style="height:${Math.max(10, 100 - index * 6)}%"></span></div>`).join("")}</div><div class="report-labels"><span>Mar 10</span><span>Mar 13</span><span>Mar 16</span><span>Mar 19</span><span>Mar 22</span></div></div></section>
      <section class="panel"><div class="panel-header"><div><h2 class="panel-title">Team workload</h2><p class="panel-subtitle">Tasks by current status</p></div></div>
        ${columns.map(column => `<div class="report-stat"><span><i class="column-dot ${column.dot} d-inline-block me-2"></i>${column.title}</span><strong>${counts[column.id] || 0} tasks</strong></div>`).join("")}
        <div class="report-stat"><span>Team capacity used</span><strong>78%</strong></div>
      </section>
    </div>`;
}

function renderBoardTasks() {
  const visible = filteredTasks();
  columns.forEach(column => {
    const columnTasks = visible.filter(task => task.status === column.id);
    const list = document.querySelector(`[data-task-list="${column.id}"]`);
    const count = document.querySelector(`[data-count="${column.id}"]`);
    if (list) list.innerHTML = columnTasks.map(taskMarkup).join("") || `<div class="task-empty">Nothing here yet</div>`;
    if (count) count.textContent = columnTasks.length;
  });
}

function render() {
  const renderers = { overview: renderOverview, board: renderBoard, backlog: renderBacklog, "my-tasks": renderMyTasks, reports: renderReports };
  document.getElementById("view-content").innerHTML = renderers[activeView]();
  document.getElementById("breadcrumb-current").textContent = viewTitles[activeView];
  document.querySelectorAll(".side-nav .nav-link").forEach(link => link.classList.toggle("active", link.dataset.view === activeView));
  document.getElementById("my-task-count").textContent = tasks.filter(task => task.assignee === "Jordan Davis" && task.status !== "done").length;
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

document.getElementById("task-form").addEventListener("submit", event => {
  event.preventDefault();
  const title = document.getElementById("task-title").value.trim();
  if (!title) return;
  const assignee = document.getElementById("task-assignee").value;
  const names = {
    "Jordan Davis": ["JD", "avatar-user"], "Alex Morgan": ["AM", "avatar-a"],
    "Sam Rivera": ["SR", "avatar-b"], "Taylor Kim": ["TK", "avatar-c"]
  };
  const [initials, avatar] = names[assignee];
  const nextId = `ALG-${Math.max(0, ...tasks.map(task => Number(task.id.replace("ALG-", "")) || 0)) + 1}`;
  tasks.unshift({ id: nextId, title, type: "Task", status: "todo", priority: document.getElementById("task-priority").value, assignee, initials, avatar, due: "Mar 24", tags: ["Product"] });
  saveTasks();
  taskModal.hide();
  render();
  showToast(`${nextId} created and added to To do.`);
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
document.addEventListener("drop", event => {
  const column = event.target.closest(".board-column");
  if (!column || !draggedTaskId) return;
  event.preventDefault();
  const targetStatus = column.dataset.status;
  const task = tasks.find(item => item.id === draggedTaskId);
  if (!task) return;
  if (targetStatus === "done" && task.status !== "review") {
    showToast("Move this task to In review before it can be approved as done.");
  } else {
    task.status = targetStatus;
    saveTasks();
    render();
    showToast(`${task.id} moved to ${columns.find(item => item.id === targetStatus).title}.`);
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
render();
