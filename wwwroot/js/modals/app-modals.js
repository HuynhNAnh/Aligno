import { api, currentProject, currentWorkspace, esc, handleError, initials, modals, roleLabels, state, timeZoneOptions } from "../core/state.js";

// --- Modals Setup ---
export async function prepareCreateTaskModal(prefill = null) {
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
  const defaultAssignee = prefill?.assigneeId || state.user?.id || "";
  document.getElementById("task-assignee").innerHTML = `<option value="">-- Chưa phân công --</option>` +
    eligible.map(m => `<option value="${esc(m.userId)}" ${m.userId === defaultAssignee ? "selected" : ""}>${esc(m.fullName)} (${esc(roleLabels[m.role] || m.role)})</option>`).join("");

  if (prefill) {
    if (prefill.title) document.getElementById("task-title").value = prefill.title;
    if (prefill.taskType) document.getElementById("task-type").value = prefill.taskType;
    if (prefill.priority) document.getElementById("task-priority").value = prefill.priority;
    if (prefill.estimateHours) document.getElementById("task-ml-estimate-hours").value = String(prefill.estimateHours);
    if (prefill.storyPoints) document.getElementById("task-ml-story-points").value = String(prefill.storyPoints);
    if (mlBox && (prefill.estimateHours || prefill.taskType)) {
      mlBox.classList.remove("d-none");
      mlBox.innerHTML = `<div class="small"><strong class="text-primary"><i class="bi bi-stars me-1"></i>Đã điền sẵn từ Trợ lý AI:</strong> ${esc(prefill.taskType || "Task")} · ${esc(prefill.priority || "Medium")}${prefill.estimateHours ? ` · ~${esc(prefill.estimateHours)} giờ` : ""}</div>`;
    }
  }

  modals.createTask.show();
}

export async function openCompleteSprintModal(sprintId) {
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
        <label class="form-label">Chọn nơi chuyển ${p.incompleteTaskCount} việc chưa hoàn tất</label>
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

export function openAccountModal() {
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

export function renderWorkspaceInvitationsList(invitations) {
  if (!invitations || !invitations.length) {
    return `<div class="mt-3 pt-2 border-top small text-muted">Chưa có lời mời nào đang chờ xử lý.</div>`;
  }
  return `<div class="mt-3 pt-2 border-top">
    <div class="small fw-bold text-muted mb-1">Lời mời đã gửi (${invitations.length})</div>
    ${invitations.slice(0, 8).map(inv => `<div class="d-flex justify-content-between align-items-center py-1 border-bottom small">
      <div><strong>${esc(inv.email)}</strong> · ${esc(inv.workspaceRole)}${inv.projectName ? ` / ${esc(inv.projectName)} (${esc(inv.projectRole)})` : ""}</div>
      <div class="d-flex align-items-center gap-2">
        <span class="status-pill ${esc(inv.status)}">${esc(inv.status)}</span>
        ${inv.status === "Pending" ? `<button type="button" class="btn btn-sm btn-outline-danger py-0" data-revoke-invite="${esc(inv.id)}" data-invite-workspace="${esc(inv.workspaceId)}">Thu hồi</button>` : ""}
      </div>
    </div>`).join("")}
  </div>`;
}

export function openCreateWorkspaceModal() {
  document.getElementById("create-workspace-form")?.reset();
  modals.createWorkspace.show();
  setTimeout(() => document.getElementById("create-ws-name")?.focus(), 200);
}

export async function openWorkspaceModal() {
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
        <p class="small text-muted mb-2">Email được mời phải có tài khoản Aligno.</p>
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

