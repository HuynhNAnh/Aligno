// Aligno SignalR Realtime Manager — Dual Hubs (/hubs/project-board & /hubs/notifications)
(function (global) {
  let boardConn = null;
  let notifConn = null;
  let joinedProjectId = null;
  let joinedTaskId = null;
  const listeners = new Map();

  function emit(eventName, payload) {
    const set = listeners.get(eventName);
    if (!set) return;
    for (const cb of set) {
      try {
        cb(payload);
      } catch (err) {
        console.error("Realtime listener error:", eventName, err);
      }
    }
  }

  function on(eventName, callback) {
    if (!listeners.has(eventName)) listeners.set(eventName, new Set());
    listeners.get(eventName).add(callback);
    return () => listeners.get(eventName)?.delete(callback);
  }

  async function start() {
    if (!global.signalR) {
      console.warn("SignalR JS client not loaded.");
      return;
    }
    const token = global.AlignoApi.getAccessToken();
    if (!token) return;

    await stop();

    boardConn = new global.signalR.HubConnectionBuilder()
      .withUrl("/hubs/project-board", {
        accessTokenFactory: () => global.AlignoApi.getAccessToken() || ""
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(global.signalR.LogLevel.Warning)
      .build();

    const boardEvents = [
      "TaskCreated", "TaskUpdated", "TaskMoved", "TaskDeleted",
      "TaskSubmittedForReview", "TaskApproved", "TaskRejected", "TaskReopened",
      "SprintStarted", "SprintCompleted", "BacklogReordered", "ColumnUpdated", "BoardBackgroundUpdated",
      "CommentAdded", "CommentUpdated", "CommentDeleted", "AttachmentAdded",
      "UserPresenceChanged", "UserTyping"
    ];
    boardEvents.forEach(ev => boardConn.on(ev, payload => emit(ev, payload)));

    boardConn.onreconnected(async () => {
      if (joinedProjectId) {
        try { await boardConn.invoke("JoinProjectBoard", joinedProjectId); } catch {}
      }
      if (joinedTaskId) {
        try { await boardConn.invoke("JoinTaskDetail", joinedTaskId); } catch {}
      }
    });

    notifConn = new global.signalR.HubConnectionBuilder()
      .withUrl("/hubs/notifications", {
        accessTokenFactory: () => global.AlignoApi.getAccessToken() || ""
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(global.signalR.LogLevel.Warning)
      .build();

    ["NotificationReceived", "UnreadCountUpdated", "TimerStateSynced", "ForceLogout"]
      .forEach(ev => notifConn.on(ev, payload => emit(ev, payload)));

    try {
      await Promise.all([boardConn.start(), notifConn.start()]);
      emit("Connected", true);
    } catch (err) {
      console.warn("SignalR start failed:", err);
    }
  }

  async function stop() {
    joinedProjectId = null;
    joinedTaskId = null;
    const tasks = [];
    if (boardConn) {
      tasks.push(boardConn.stop().catch(() => {}));
      boardConn = null;
    }
    if (notifConn) {
      tasks.push(notifConn.stop().catch(() => {}));
      notifConn = null;
    }
    await Promise.all(tasks);
  }

  async function joinProject(projectId) {
    if (!projectId) return;
    if (joinedProjectId && joinedProjectId !== projectId && boardConn?.state === "Connected") {
      try { await boardConn.invoke("LeaveProjectBoard", joinedProjectId); } catch {}
    }
    joinedProjectId = projectId;
    if (boardConn?.state === "Connected") {
      try { await boardConn.invoke("JoinProjectBoard", projectId); } catch (err) { console.warn("JoinProjectBoard failed:", err); }
    }
  }

  async function joinTask(taskId) {
    if (joinedTaskId && joinedTaskId !== taskId && boardConn?.state === "Connected") {
      try { await boardConn.invoke("LeaveTaskDetail", joinedTaskId); } catch {}
    }
    joinedTaskId = taskId;
    if (taskId && boardConn?.state === "Connected") {
      try { await boardConn.invoke("JoinTaskDetail", taskId); } catch {}
    }
  }

  async function leaveTask(taskId) {
    const id = taskId || joinedTaskId;
    if (id && boardConn?.state === "Connected") {
      try { await boardConn.invoke("LeaveTaskDetail", id); } catch {}
    }
    if (joinedTaskId === id) joinedTaskId = null;
  }

  async function sendTyping(taskId, isTyping) {
    if (taskId && boardConn?.state === "Connected") {
      try { await boardConn.invoke("SendTypingIndicator", taskId, !!isTyping); } catch {}
    }
  }

  global.AlignoRealtime = {
    start,
    stop,
    on,
    joinProject,
    joinTask,
    leaveTask,
    sendTyping
  };
})(window);
