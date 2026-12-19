import { api, currentProjectRole, esc, formatDateShort, formatDateTime, formatMinutes, handleError, isProjectArchived, modals, priorityLabels, rt, state, statusLabels, typeLabels } from "../core/state.js";
import { formatActivityLabel } from "../views/overview.js";

// --- Full Task Detail Modal ---
export async function openTaskDetail(taskId) {
  try {
    state.openTaskId = taskId;
    state.editingTask = false;
    rt.joinTask(taskId).catch(() => {});
    await refreshOpenTaskDetail();
    modals.taskDetail.show();
  } catch (err) {
    handleError(err);
  }
}

export async function refreshOpenTaskDetail() {
  if (!state.openTaskId) return;
  const taskId = state.openTaskId;
  const [detailRes, commentsRes, attachRes] = await Promise.all([
    api.get(`/tasks/${taskId}`),
    api.get(`/tasks/${taskId}/comments?page=1&pageSize=50`),
    api.get(`/tasks/${taskId}/attachments`)
  ]);
  const [logsRes, actRes, riskRes] = await Promise.all([
    api.get(`/tasks/${taskId}/time-logs`),
    api.get(`/tasks/${taskId}/activities?page=1&pageSize=20`),
    detailRes.data.status !== "Done" && detailRes.data.status !== "Cancelled"
      ? api.get(`/tasks/${taskId}/ml/risk`).catch(() => ({ data: null }))
      : Promise.resolve({ data: null })
  ]);
  const pid = detailRes.data.projectId;
  const needsProjectMeta = pid && (pid !== state.activeProjectId || !state.projectMembers.length || !state.projectTasks.length);
  if (needsProjectMeta) {
    const [tasksRes, labelsRes, membersRes] = await Promise.all([
      api.get(`/projects/${pid}/tasks?page=1&pageSize=100`).catch(() => ({ data: [] })),
      api.get(`/projects/${pid}/labels`).catch(() => ({ data: [] })),
      api.get(`/projects/${pid}/members`).catch(() => ({ data: state.projectMembers }))
    ]);
    state.projectTasks = tasksRes.data || [];
    state.projectLabels = labelsRes.data || [];
    state.projectMembers = membersRes.data || state.projectMembers;
  }
  state.openTaskDetail = {
    task: detailRes.data,
    comments: commentsRes.data || [],
    attachments: attachRes.data || [],
    timeLogs: logsRes.data || [],
    activities: actRes.data || [],
    mlRisk: riskRes.data || null
  };
  renderTaskDetailModal();
}

export function renderTaskDetailModal() {
  const d = state.openTaskDetail;
  if (!d) return;
  const t = d.task;
  const taskProject = state.projects.find(p => p.id === t.projectId);
  const archived = taskProject ? taskProject.status === "Archived" : isProjectArchived();
  const taskRole = t.currentUserRole || currentProjectRole();
  const isTaskPm = taskRole === "ProjectManager";
  const isTaskMemberOrAbove = taskRole === "ProjectManager" || taskRole === "TeamMember";
  const canEdit = isTaskMemberOrAbove && !archived && !t.isLocked;
  const canReview = isTaskPm && !archived && !t.isLocked;

  let reviewBar = "";
  if (t.isLocked) {
    reviewBar = `<div class="alert alert-secondary py-2 px-3 small mb-3"><i class="bi bi-lock-fill me-1"></i>Công việc đã hoàn tất trong Sprint đã đóng và bị khóa chỉnh sửa.</div>`;
  } else if (t.status === "InReview") {
    reviewBar = canReview
      ? `<div class="alert alert-warning d-flex flex-wrap align-items-center justify-content-between gap-2 py-2 px-3 mb-3">
          <span class="small"><strong>Thành viên đã đánh dấu hoàn thành — Chờ PM kiểm duyệt nội dung</strong></span>
          <div class="d-flex gap-2">
            <button type="button" class="btn btn-sm btn-success" data-approve-task="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-circle me-1"></i>Duyệt hoàn thành (Done)</button>
            <button type="button" class="btn btn-sm btn-danger" data-open-reject="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-x-circle me-1"></i>Từ chối (Yêu cầu sửa lại)</button>
          </div>
        </div>`
      : `<div class="alert alert-warning py-2 px-3 small mb-3"><i class="bi bi-hourglass-split me-1"></i>Bạn đã đánh dấu hoàn thành — đang chờ <strong>Project Manager</strong> kiểm duyệt nội dung để chuyển sang <strong>Done</strong>.</div>`;
  } else if (t.status === "Done") {
    reviewBar = canReview
      ? `<div class="alert alert-success d-flex align-items-center justify-content-between py-2 px-3 mb-3">
          <span class="small"><i class="bi bi-check-circle-fill me-1"></i>Đã được duyệt bởi <strong>${esc(t.reviewedBy?.fullName || "PM")}</strong> (${formatDateTime(t.completedAt)}).</span>
          <button type="button" class="btn btn-sm btn-outline-secondary" data-reopen-task="${esc(t.id)}" data-rv="${esc(t.rowVersion)}">Mở lại (Reopen)</button>
        </div>`
      : `<div class="alert alert-success py-2 px-3 small mb-3"><i class="bi bi-check-circle-fill me-1"></i>Công việc đã được <strong>${esc(t.reviewedBy?.fullName || "PM")}</strong> duyệt hoàn thành (Done).</div>`;
  } else if (canEdit && t.status !== "Cancelled") {
    reviewBar = `<div class="d-flex flex-wrap gap-2 mb-3">
      <button type="button" class="btn btn-sm btn-warning" data-submit-review="${esc(t.id)}" data-rv="${esc(t.rowVersion)}"><i class="bi bi-check2-square me-1"></i>Đánh dấu hoàn thành (Gửi PM duyệt)</button>
    </div>`;
  }

  const todayStr = new Date().toISOString().slice(0, 10);
  const eligibleAssignees = state.projectMembers.filter(m => m.role !== "Viewer");
  const taskLabelIds = new Set((t.labels || []).map(l => l.id));
  const depCandidates = (state.projectTasks || []).filter(other => other.id !== t.id && !(t.dependencies || []).some(dp => dp.dependsOnTaskId === other.id));
  const dueDateValue = t.dueDate ? new Date(t.dueDate).toISOString().slice(0, 10) : "";

  const editFormHtml = `
    <form id="task-edit-form" data-task-id="${esc(t.id)}" data-rv="${esc(t.rowVersion)}" class="detail-section border-primary">
      <div class="d-flex justify-content-between align-items-center mb-2">
        <h6 class="mb-0 text-primary"><i class="bi bi-pencil-square me-1"></i>Chỉnh sửa công việc</h6>
        <button type="button" class="btn btn-sm btn-light" id="btn-cancel-edit-task">Hủy</button>
      </div>
      <div class="mb-2">
        <label class="form-label">Tiêu đề</label>
        <input class="form-control form-control-sm" id="edit-task-title" value="${esc(t.title)}" maxlength="255" required>
      </div>
      <div class="mb-2">
        <label class="form-label">Mô tả</label>
        <textarea class="form-control form-control-sm" id="edit-task-desc" rows="3">${esc(t.description || "")}</textarea>
      </div>
      <div class="row g-2 mb-2">
        <div class="col-6">
          <label class="form-label">Loại</label>
          <select class="form-select form-select-sm" id="edit-task-type">
            <option value="Task" ${t.taskType === "Task" ? "selected" : ""}>Task</option>
            <option value="Story" ${t.taskType === "Story" ? "selected" : ""}>Story</option>
            <option value="Bug" ${t.taskType === "Bug" ? "selected" : ""}>Bug</option>
          </select>
        </div>
        <div class="col-6">
          <label class="form-label">Ưu tiên</label>
          <select class="form-select form-select-sm" id="edit-task-priority">
            <option value="Low" ${t.priority === "Low" ? "selected" : ""}>Thấp</option>
            <option value="Medium" ${t.priority === "Medium" ? "selected" : ""}>Trung bình</option>
            <option value="High" ${t.priority === "High" ? "selected" : ""}>Cao</option>
            <option value="Urgent" ${t.priority === "Urgent" ? "selected" : ""}>Khẩn cấp</option>
          </select>
        </div>
      </div>
      <div class="row g-2 mb-2">
        <div class="col-6">
          <label class="form-label">Người phụ trách</label>
          <select class="form-select form-select-sm" id="edit-task-assignee">
            <option value="">-- Chưa gán --</option>
            ${eligibleAssignees.map(m => `<option value="${esc(m.userId)}" ${t.assignee?.id === m.userId ? "selected" : ""}>${esc(m.fullName)}</option>`).join("")}
          </select>
        </div>
        <div class="col-6">
          <label class="form-label">Hạn chót</label>
          <input type="date" class="form-control form-control-sm" id="edit-task-due" value="${dueDateValue}">
        </div>
      </div>
      <div class="mb-3">
        <label class="form-label">Nhãn (Labels)</label>
        <div class="d-flex flex-wrap gap-2">
          ${(state.projectLabels || []).map(l => `
            <label class="d-inline-flex align-items-center gap-1 px-2 py-1 rounded border small" style="cursor:pointer;background:${esc(l.colorHex)}12;color:${esc(l.colorHex)}">
              <input type="checkbox" class="form-check-input mt-0 edit-task-label-cb" value="${esc(l.id)}" ${taskLabelIds.has(l.id) ? "checked" : ""}>
              ${esc(l.name)}
            </label>`).join("") || `<span class="small text-muted">Chưa có nhãn nào trong dự án.</span>`}
        </div>
      </div>
      <button type="submit" class="btn btn-sm btn-primary"><i class="bi bi-check2 me-1"></i>Lưu thay đổi</button>
    </form>`;

  const advCounts = [];
  if ((t.dependencies || []).length) advCounts.push(`${t.dependencies.length} phụ thuộc`);
  if (d.timeLogs.length) advCounts.push(`${formatMinutes(t.totalLoggedMinutes)}`);
  advCounts.push(`${d.activities.length} lịch sử`);

  document.getElementById("task-detail-content").innerHTML = `
    <div class="modal-header border-bottom">
      <div>
        <span class="eyebrow">${esc(t.taskCode)} · ${esc(typeLabels[t.taskType] || t.taskType)} · <span class="status-pill ${esc(t.status)}">${esc(statusLabels[t.status] || t.status)}</span></span>
        <h2 class="modal-title">${esc(t.title)}</h2>
      </div>
      <div class="d-flex align-items-center gap-2">
        ${canEdit ? `<button type="button" class="btn btn-sm ${state.editingTask ? "btn-primary" : "btn-outline-primary"}" id="btn-toggle-edit-task" title="Chỉnh sửa thông tin Task"><i class="bi bi-pencil me-1"></i>Sửa</button>` : ""}
        ${isTaskPm && !archived && !t.isLocked ? `<button type="button" class="btn btn-sm btn-outline-danger" data-delete-task="${esc(t.id)}" title="Xóa mềm công việc"><i class="bi bi-trash"></i></button>` : ""}
        <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>
      </div>
    </div>
    <div class="modal-body">
      ${reviewBar}
      ${state.editingTask && canEdit ? editFormHtml : ""}
      <div class="task-detail-grid">
        <div>
          <div class="detail-section">
            <h6>Mô tả &amp; Nhãn</h6>
            <div class="d-flex flex-wrap gap-1 mb-2">
              ${(t.labels || []).map(l => `<span class="task-tag" style="background:${esc(l.colorHex)}18;color:${esc(l.colorHex)}">${esc(l.name)}</span>`).join("") || `<span class="small text-muted">Chưa gắn nhãn</span>`}
            </div>
            <p class="mb-0 small" style="white-space:pre-wrap">${esc(t.description || "Chưa có mô tả chi tiết.")}</p>
          </div>

          <div class="detail-section">
            <h6>Đầu việc con / Subtasks (${t.subtasks.filter(s => s.isCompleted).length}/${t.subtasks.length})</h6>
            <div class="mb-2">
              ${t.subtasks.map(s => `
                <div class="d-flex align-items-center justify-content-between py-1 border-bottom">
                  <label class="d-flex align-items-center gap-2 small mb-0" style="cursor:pointer">
                    <input type="checkbox" class="form-check-input mt-0" data-toggle-subtask="${esc(s.id)}" data-task-id="${esc(t.id)}" ${s.isCompleted ? "checked" : ""} ${canEdit ? "" : "disabled"}>
                    <span class="${s.isCompleted ? "text-decoration-line-through text-muted" : ""}">${esc(s.title)}</span>
                  </label>
                  ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-subtask="${esc(s.id)}" data-task-id="${esc(t.id)}"><i class="bi bi-x"></i></button>` : ""}
                </div>`).join("") || `<div class="small text-muted">Chưa có Subtask.</div>`}
            </div>
            ${canEdit ? `<form class="d-flex gap-2 mt-2" id="subtask-add-form" data-task-id="${esc(t.id)}">
              <input class="form-control form-control-sm" id="subtask-title-input" placeholder="Thêm đầu việc con..." required>
              <button class="btn btn-sm btn-primary" type="submit">Thêm</button>
            </form>` : ""}
          </div>

          <div class="detail-section">
            <h6>Tệp đính kèm minh chứng (${d.attachments.length})</h6>
            <div class="mb-2">
              ${d.attachments.map(a => `
                <div class="d-flex align-items-center justify-content-between py-1 border-bottom small">
                  <button type="button" class="btn btn-link btn-sm p-0 text-decoration-none" data-download-att="${esc(a.id)}" data-att-name="${esc(a.fileName)}">
                    <i class="bi bi-paperclip me-1"></i>${esc(a.fileName)} <span class="text-muted">(${(a.fileSizeBytes / 1024).toFixed(1)} KB)</span>
                  </button>
                  ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-att="${esc(a.id)}"><i class="bi bi-trash"></i></button>` : ""}
                </div>`).join("") || `<div class="small text-muted">Chưa có tệp đính kèm.</div>`}
            </div>
            ${canEdit ? `<div class="d-flex gap-2 mt-2">
              <input type="file" class="form-control form-control-sm" id="att-file-input">
              <button type="button" class="btn btn-sm btn-light" id="btn-upload-att" data-task-id="${esc(t.id)}">Tải lên</button>
            </div>` : ""}
          </div>

          <div class="detail-section mb-0">
            <h6>Thảo luận &amp; @mention (${d.comments.length})</h6>
            <div id="typing-indicator" class="small text-primary mb-1 d-none"></div>
            <div class="mb-2">
              ${d.comments.map(c => `
                <div class="comment-item ${c.isSystemComment ? "system-comment" : ""}">
                  <div class="d-flex justify-content-between mb-1">
                    <strong>${esc(c.author.fullName)} ${c.isSystemComment ? `<span class="badge bg-danger-subtle text-danger ms-1">Hệ thống</span>` : ""}</strong>
                    <small class="text-muted">${formatDateTime(c.createdAt)}</small>
                  </div>
                  <div style="white-space:pre-wrap">${esc(c.content)}</div>
                </div>`).join("") || `<div class="small text-muted">Chưa có bình luận nào.</div>`}
            </div>
            ${!archived ? `<form id="comment-add-form" data-task-id="${esc(t.id)}">
              <textarea class="form-control form-control-sm mb-2" id="comment-content-input" rows="2" placeholder="Viết bình luận..." required></textarea>
              <button type="submit" class="btn btn-sm btn-primary">Gửi bình luận</button>
            </form>` : ""}
          </div>
        </div>

        <div>
          <div class="detail-section">
            <h6>Thông tin chính</h6>
            <div class="small d-grid gap-2">
              <div class="d-flex justify-content-between"><span class="text-muted">Phụ trách:</span><strong>${esc(t.assignee?.fullName || "Chưa gán")}</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Hạn chót:</span><strong>${formatDateShort(t.dueDate)}</strong></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Ưu tiên:</span><span class="priority-label ${esc(t.priority)}">${esc(priorityLabels[t.priority] || t.priority)}</span></div>
              <div class="d-flex justify-content-between"><span class="text-muted">Người tạo:</span><span>${esc(t.reporter.fullName)}</span></div>
              ${t.reopenCount > 0 ? `<div class="d-flex justify-content-between"><span class="text-muted">Số lần sửa lại:</span><span class="text-warning fw-bold">${t.reopenCount}</span></div>` : ""}
            </div>
          </div>

          ${d.mlRisk ? `<div class="detail-section ml-risk-box">
            <div class="d-flex align-items-center justify-content-between mb-2">
              <h6 class="mb-0"><i class="bi bi-cpu text-primary me-1"></i>Phân tích rủi ro ML</h6>
              <span class="ml-risk-badge ${esc(d.mlRisk.delayRiskLevel)}">Trễ ${Math.round((d.mlRisk.delayProbability || 0) * 100)}%</span>
            </div>
            <div class="d-flex justify-content-between small mb-2">
              <span class="text-muted">Nguy cơ bị PM từ chối:</span>
              <span class="ml-risk-badge ${esc(d.mlRisk.rejectionRiskLevel)}">${Math.round((d.mlRisk.rejectionProbability || 0) * 100)}%</span>
            </div>
            <ul class="small text-muted ps-3 mb-0 d-grid gap-1">
              ${(d.mlRisk.topReasons || []).map(rf => `<li>${esc(rf.label)}</li>`).join("")}
            </ul>
          </div>` : ""}

          ${t.reviews.length ? `<div class="detail-section">
            <h6>Lịch sử kiểm duyệt (${t.reviews.length})</h6>
            ${t.reviews.map(r => `
              <div class="small py-1 border-bottom">
                <div><span class="status-pill ${r.decision === "Approved" ? "Done" : (r.decision === "Rejected" ? "Blocked" : "InReview")}">${esc(r.decision)}</span> <strong>${esc(r.reviewer?.fullName || "Chờ PM")}</strong></div>
                ${r.reviewNote ? `<div class="text-muted mt-1">${esc(r.reviewNote)}</div>` : ""}
                <div class="text-muted" style="font-size:11px">Nộp bởi ${esc(r.submittedBy.fullName)} · ${formatDateTime(r.submittedAt)}</div>
              </div>`).join("")}
          </div>` : ""}

          <details class="advanced-details">
            <summary>Mở rộng <span class="text-muted fw-normal">(${esc(advCounts.join(" · "))})</span></summary>
            <div class="advanced-details-body">
              <div class="detail-section mb-2">
                <h6>Phụ thuộc công việc (${(t.dependencies || []).length})</h6>
                <div class="mb-2">
                  ${(t.dependencies || []).map(dp => `
                    <div class="d-flex align-items-center justify-content-between py-1 border-bottom small">
                      <span class="clickable-row" data-open-task="${esc(dp.dependsOnTaskId)}">
                        <span class="badge bg-secondary-subtle text-secondary me-1">${esc(dp.dependencyType)}</span>
                        <strong>${esc(dp.dependsOnTaskCode)}</strong> — ${esc(dp.dependsOnTaskTitle)}
                      </span>
                      ${canEdit ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-dep="${esc(dp.id)}" data-task-id="${esc(t.id)}"><i class="bi bi-x"></i></button>` : ""}
                    </div>`).join("") || `<div class="small text-muted">Chưa có liên kết phụ thuộc.</div>`}
                </div>
                ${canEdit && depCandidates.length ? `<form id="dep-add-form" data-task-id="${esc(t.id)}" class="d-flex gap-1 mt-2">
                  <select class="form-select form-select-sm" style="width:115px" id="dep-type-select">
                    <option value="BlockedBy">Bị chặn bởi</option>
                    <option value="RelatesTo">Liên quan</option>
                  </select>
                  <select class="form-select form-select-sm flex-fill" id="dep-target-select">
                    ${depCandidates.map(other => `<option value="${esc(other.id)}">${esc(other.taskCode)} — ${esc(other.title)}</option>`).join("")}
                  </select>
                  <button type="submit" class="btn btn-sm btn-outline-primary text-nowrap">Gắn</button>
                </form>` : ""}
              </div>

              <div class="detail-section mb-2">
                <div class="d-flex justify-content-between align-items-center mb-2">
                  <h6 class="mb-0">Giờ làm (${formatMinutes(t.totalLoggedMinutes)})</h6>
                  ${canEdit && t.status !== "Done" && t.status !== "Cancelled" ? `<button type="button" class="btn btn-sm btn-outline-primary py-0 px-2" data-start-timer="${esc(t.id)}"><i class="bi bi-stopwatch me-1"></i>Bấm giờ</button>` : ""}
                </div>
                <div class="mb-2 small">
                  ${d.timeLogs.map(tl => `
                    <div class="d-flex justify-content-between py-1 border-bottom">
                      <div><strong>${esc(tl.user.fullName)}</strong> · ${formatMinutes(tl.durationMinutes)}<div class="text-muted" style="font-size:11px">${esc(tl.workDate)} · ${esc(tl.source)} ${tl.description ? `· ${esc(tl.description)}` : ""}</div></div>
                      ${!tl.isLocked && tl.user.id === state.user?.id ? `<button type="button" class="btn btn-sm text-danger p-0 border-0" data-delete-timelog="${esc(tl.id)}"><i class="bi bi-x"></i></button>` : ""}
                    </div>`).join("") || `<div class="text-muted">Chưa có nhật ký giờ làm.</div>`}
                </div>
                ${canEdit ? `<form id="timelog-add-form" data-task-id="${esc(t.id)}" class="mt-2 d-grid gap-2">
                  <div class="row g-1">
                    <div class="col-6"><input type="date" class="form-control form-control-sm" id="tl-date" value="${todayStr}" required></div>
                    <div class="col-6"><input type="number" class="form-control form-control-sm" id="tl-mins" min="1" placeholder="Số phút (VD: 45)" required></div>
                  </div>
                  <input class="form-control form-control-sm" id="tl-desc" placeholder="Ghi chú nội dung đã làm...">
                  <button type="submit" class="btn btn-sm btn-outline-primary">Lưu giờ làm</button>
                </form>` : ""}
              </div>

              <div class="detail-section mb-0">
                <h6>Lịch sử hoạt động (${d.activities.length})</h6>
                <div style="max-height:170px;overflow-y:auto">
                  ${d.activities.map(a => `<div class="small py-1 border-bottom"><strong>${esc(a.actor?.fullName || "Hệ thống")}</strong> ${esc(formatActivityLabel(a.actionType))}<div class="text-muted" style="font-size:11px">${formatDateTime(a.createdAt)}</div></div>`).join("")}
                </div>
              </div>
            </div>
          </details>
        </div>
      </div>
    </div>`;
}

