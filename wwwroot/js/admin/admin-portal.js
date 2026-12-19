import { api, esc, formatDateTime, handleError, modals, priorityLabels, roleLabels, state } from "../core/state.js";
import { pageHeading } from "../views/overview.js";

export async function loadAdminData() {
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

export function renderAdminPager(meta, dataAttr) {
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

export function renderAdminOverviewTab(d) {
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

export function renderAdminUsersTab() {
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

export function renderAdminWorkspacesTab() {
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

export function renderAdminProjectsTab() {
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

export function renderAdminAnnouncementsTab() {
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

export function renderAdminAuditsTab() {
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

export function renderAdminMlTab() {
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

export function renderAdmin() {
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
    ml: ["MACHINE LEARNING & MLOPS · UC-51 · UC-52", "Quản trị Mô hình ML (ML.NET)", "Giám sát độ chính xác 6 mô hình dự báo & NLP (AUC, F1, MAE, R²), huấn luyện lại tự động/thủ công và kiểm thử suy luận trực tiếp."],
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

export async function openAdminUserDetail(userId) {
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

export async function openAdminWorkspaceDetail(workspaceId) {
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

export async function openAdminProjectDetail(projectId) {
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

export function openAdminAuditDetail(auditId, source) {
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

