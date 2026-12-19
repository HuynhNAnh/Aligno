import { api, esc, handleError, showToast, state } from "../core/state.js";
import { render, setView } from "../core/router.js";
import { loadCurrentViewData, loadMyTasksCount } from "./workspace.js";
import { openTaskDetail } from "../modals/task-detail.js";
import { prepareCreateTaskModal } from "../modals/app-modals.js";
import { loadAdminData } from "../admin/admin-portal.js";

const chatHistory = [];
let quickPrompts = [];
let panelOpen = false;
let sending = false;
let initialized = false;

export function resetAssistantChat() {
  chatHistory.length = 0;
  quickPrompts = [];
  panelOpen = false;
  sending = false;
  const panel = document.getElementById("ai-assistant-panel");
  const fab = document.getElementById("ai-assistant-fab");
  if (panel) panel.classList.add("d-none");
  if (fab) fab.setAttribute("aria-expanded", "false");
  renderAssistantMessages();
  renderAssistantChips();
}

export async function refreshAssistantWelcome() {
  if (!state.user) return;
  try {
    const pid = state.user.systemRole === "SystemAdmin" ? null : state.activeProjectId;
    const q = pid ? `?projectId=${encodeURIComponent(pid)}` : "";
    const res = await api.get(`/ml/assistant/suggestions${q}`);
    const d = res.data;
    quickPrompts = d?.quickPrompts || [];
    const roleBadge = document.getElementById("ai-assistant-role-tag");
    if (roleBadge) {
      roleBadge.textContent = d?.roleMode === "SystemAdmin" ? "Admin MLOps" : "ML.NET Copilot";
    }
    if (chatHistory.length === 0 && d?.welcomeMessage) {
      chatHistory.push({
        role: "bot",
        reply: d.welcomeMessage,
        meta: d.modelsReady ? "6 mô hình ML.NET sẵn sàng" : "Đang khởi tạo ML.NET...",
        cards: [],
        actions: []
      });
    }
  } catch {
    quickPrompts = state.user.systemRole === "SystemAdmin"
      ? ["Thống kê toàn hệ thống & trạng thái 6 mô hình ML?", "Bạn hỗ trợ những chức năng nào?"]
      : ["Công việc nào đang có nguy cơ trễ hạn cao nhất?", "Hôm nay tôi còn mấy việc chưa xong?"];
  }
  renderAssistantMessages();
  renderAssistantChips();
}

function togglePanel(forceOpen = null) {
  const panel = document.getElementById("ai-assistant-panel");
  const fab = document.getElementById("ai-assistant-fab");
  if (!panel || !fab) return;

  panelOpen = forceOpen !== null ? forceOpen : !panelOpen;
  panel.classList.toggle("d-none", !panelOpen);
  fab.setAttribute("aria-expanded", panelOpen ? "true" : "false");

  if (panelOpen) {
    if (chatHistory.length === 0) {
      refreshAssistantWelcome();
    }
    requestAnimationFrame(() => {
      scrollMessagesToBottom();
      document.getElementById("ai-assistant-input")?.focus();
    });
  }
}

function scrollMessagesToBottom() {
  const box = document.getElementById("ai-assistant-messages");
  if (box) box.scrollTop = box.scrollHeight;
}

function renderAssistantChips() {
  const wrap = document.getElementById("ai-assistant-chips");
  if (!wrap) return;
  if (!quickPrompts.length) {
    wrap.innerHTML = "";
    return;
  }
  wrap.innerHTML = quickPrompts
    .slice(0, 4)
    .map(q => `<button type="button" class="ai-chip" data-ai-prompt="${esc(q)}">${esc(q)}</button>`)
    .join("");
}

function renderAssistantMessages() {
  const box = document.getElementById("ai-assistant-messages");
  if (!box) return;

  if (!chatHistory.length) {
    box.innerHTML = `<div class="small text-muted text-center py-4">Bấm câu hỏi gợi ý bên dưới hoặc nhập câu hỏi bất kỳ về dự án...</div>`;
    return;
  }

  box.innerHTML = chatHistory.map(m => {
    if (m.role === "user") {
      return `<div class="ai-msg user"><div class="ai-bubble">${esc(m.text)}</div></div>`;
    }

    const cardsHtml = (m.cards || []).length
      ? `<div class="ai-cards-list">${m.cards.map(c => {
          const hasAction = c.actionType && c.actionPayload;
          const payloadAttr = hasAction ? `data-ai-action="${esc(c.actionType)}" data-ai-payload="${esc(JSON.stringify(c.actionPayload))}"` : "";
          const toneClass = c.badgeTone ? `tone-${esc(c.badgeTone)}` : "tone-info";
          return `<div class="ai-card ${hasAction ? "clickable" : ""}" ${payloadAttr}>
            <div class="d-flex align-items-start justify-content-between gap-2">
              <strong class="ai-card-title">${esc(c.title)}</strong>
              ${c.badgeText ? `<span class="ai-card-badge ${toneClass}">${esc(c.badgeText)}</span>` : ""}
            </div>
            ${c.subtitle ? `<div class="ai-card-sub">${esc(c.subtitle)}</div>` : ""}
          </div>`;
        }).join("")}</div>`
      : "";

    const actionsHtml = (m.actions || []).length
      ? `<div class="ai-actions-row">${m.actions.map(a => `
          <button type="button" class="btn btn-sm btn-outline-primary ai-action-btn"
            data-ai-action="${esc(a.actionType)}"
            data-ai-payload="${esc(JSON.stringify(a.payload || {}))}">
            <i class="bi bi-lightning-charge-fill me-1"></i>${esc(a.label)}
          </button>`).join("")}</div>`
      : "";

    return `<div class="ai-msg bot">
      <div class="ai-bubble">
        <div class="ai-reply-text">${esc(m.reply)}</div>
        ${cardsHtml}
        ${actionsHtml}
        ${m.meta ? `<div class="ai-meta-tag"><i class="bi bi-cpu me-1"></i>${esc(m.meta)}</div>` : ""}
      </div>
    </div>`;
  }).join("");

  scrollMessagesToBottom();
}

async function sendAssistantMessage(rawText) {
  const text = (rawText || "").trim();
  if (!text || sending) return;

  sending = true;
  chatHistory.push({ role: "user", text });
  chatHistory.push({ role: "bot", reply: "Đang phân tích dữ liệu bằng ML.NET...", meta: null, cards: [], actions: [], _loading: true });
  renderAssistantMessages();

  const sendBtn = document.getElementById("ai-assistant-send");
  if (sendBtn) sendBtn.disabled = true;

  try {
    const isSysAdmin = state.user?.systemRole === "SystemAdmin";
    const res = await api.post("/ml/assistant/chat", {
      message: text,
      workspaceId: isSysAdmin ? null : state.activeWorkspaceId,
      projectId: isSysAdmin ? null : state.activeProjectId
    });
    const d = res.data;
    // Remove loading placeholder
    if (chatHistory.length && chatHistory[chatHistory.length - 1]._loading) {
      chatHistory.pop();
    }
    chatHistory.push({
      role: "bot",
      reply: d.reply,
      meta: `${d.detectedIntent} · ${d.confidence}% · ${d.latencyMs}ms · ${d.modelVersion}`,
      cards: d.cards || [],
      actions: d.actions || []
    });
    if (d.followUpSuggestions?.length) {
      quickPrompts = d.followUpSuggestions;
      renderAssistantChips();
    }
    if (d.refreshData) {
      showToast("Trợ lý AI đã tự động tạo công việc và cập nhật lên Bảng công việc!");
      Promise.all([loadCurrentViewData(), loadMyTasksCount()]).then(() => render()).catch(() => {});
    }
  } catch (err) {
    if (chatHistory.length && chatHistory[chatHistory.length - 1]._loading) {
      chatHistory.pop();
    }
    chatHistory.push({
      role: "bot",
      reply: err?.message || "Không thể kết nối tới Trợ lý AI lúc này.",
      meta: "Lỗi phản hồi",
      cards: [],
      actions: []
    });
  } finally {
    sending = false;
    if (sendBtn) sendBtn.disabled = false;
    renderAssistantMessages();
  }
}

async function handleAssistantAction(actionType, payload) {
  try {
    if (actionType === "open-task" && payload.taskId) {
      togglePanel(false);
      await openTaskDetail(payload.taskId);
    } else if (actionType === "create-task") {
      togglePanel(false);
      await prepareCreateTaskModal({
        title: payload.title || "",
        taskType: payload.taskType || null,
        priority: payload.priority || null,
        estimateHours: payload.estimateHours || null,
        storyPoints: payload.storyPoints || null,
        assigneeId: payload.assigneeId || null
      });
    } else if (actionType === "navigate" && payload.view) {
      togglePanel(false);
      await setView(payload.view);
    } else if (actionType === "admin-tab" && payload.tab && state.user?.systemRole === "SystemAdmin") {
      togglePanel(false);
      state.adminUi.activeTab = payload.tab;
      await loadAdminData();
      render();
    }
  } catch (err) {
    handleError(err);
  }
}

export function initAssistant() {
  if (initialized) return;
  initialized = true;

  document.getElementById("ai-assistant-fab")?.addEventListener("click", () => togglePanel());
  document.getElementById("ai-assistant-close")?.addEventListener("click", () => togglePanel(false));
  document.getElementById("ai-assistant-clear")?.addEventListener("click", () => {
    chatHistory.length = 0;
    refreshAssistantWelcome();
  });

  document.getElementById("ai-assistant-form")?.addEventListener("submit", e => {
    e.preventDefault();
    const input = document.getElementById("ai-assistant-input");
    const val = input?.value.trim() || "";
    if (!val) return;
    input.value = "";
    sendAssistantMessage(val);
  });

  document.getElementById("ai-assistant-panel")?.addEventListener("click", async e => {
    const chip = e.target.closest("[data-ai-prompt]");
    if (chip) {
      const prompt = chip.dataset.aiPrompt;
      if (prompt) await sendAssistantMessage(prompt);
      return;
    }

    const actEl = e.target.closest("[data-ai-action]");
    if (actEl) {
      const actionType = actEl.dataset.aiAction;
      let payload = {};
      try { payload = JSON.parse(actEl.dataset.aiPayload || "{}"); } catch {}
      await handleAssistantAction(actionType, payload);
    }
  });
}
