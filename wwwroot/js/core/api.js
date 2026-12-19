// Aligno API Client — REST /api/v1 with JWT Auto-Refresh & ProblemDetails Handling
(function (global) {
  const TOKEN_KEY = "aligno_auth_tokens_v1";
  let refreshPromise = null;

  function getTokens() {
    try {
      return JSON.parse(localStorage.getItem(TOKEN_KEY) || "null");
    } catch {
      return null;
    }
  }

  function setTokens(tokens) {
    if (!tokens) {
      localStorage.removeItem(TOKEN_KEY);
    } else {
      localStorage.setItem(TOKEN_KEY, JSON.stringify(tokens));
    }
  }

  function getAccessToken() {
    return getTokens()?.accessToken || null;
  }

  function clearSession() {
    setTokens(null);
  }

  async function tryRefreshToken() {
    if (refreshPromise) return refreshPromise;
    const current = getTokens();
    if (!current?.refreshToken) return false;
    if (current.refreshTokenExpiresAt && Date.parse(current.refreshTokenExpiresAt) <= Date.now()) {
      clearSession();
      return false;
    }

    refreshPromise = (async () => {
      try {
        const res = await fetch("/api/v1/auth/refresh", {
          method: "POST",
          headers: { "Content-Type": "application/json", "Accept": "application/json" },
          body: JSON.stringify({ refreshToken: current.refreshToken })
        });
        if (!res.ok) {
          clearSession();
          return false;
        }
        const json = await res.json();
        if (json?.success && json?.data?.accessToken) {
          setTokens({
            accessToken: json.data.accessToken,
            accessTokenExpiresAt: json.data.accessTokenExpiresAt,
            refreshToken: json.data.refreshToken,
            refreshTokenExpiresAt: json.data.refreshTokenExpiresAt,
            user: json.data.user
          });
          return true;
        }
        clearSession();
        return false;
      } catch {
        return false;
      } finally {
        refreshPromise = null;
      }
    })();

    return refreshPromise;
  }

  class ApiError extends Error {
    constructor(status, errorCode, message, details = null) {
      super(message || "Đã xảy ra lỗi khi gọi máy chủ.");
      this.status = status;
      this.errorCode = errorCode || "ERR_UNKNOWN";
      this.details = details;
    }
  }

  async function request(path, options = {}, retried = false) {
    const {
      method = "GET",
      body = undefined,
      isFormData = false,
      auth = true,
      responseType = "json"
    } = options;

    const headers = {};
    if (responseType === "json") {
      headers["Accept"] = "application/json";
    }
    if (!isFormData && body !== undefined) {
      headers["Content-Type"] = "application/json; charset=utf-8";
    }
    if (auth) {
      const token = getAccessToken();
      if (token) headers["Authorization"] = `Bearer ${token}`;
    }

    const fetchOptions = {
      method,
      headers,
      body: body === undefined ? undefined : (isFormData ? body : JSON.stringify(body))
    };

    const res = await fetch(`/api/v1${path}`, fetchOptions);

    if (res.status === 401 && auth && !retried) {
      const refreshed = await tryRefreshToken();
      if (refreshed) {
        return request(path, options, true);
      }
      clearSession();
      global.dispatchEvent(new CustomEvent("aligno:auth-expired"));
      throw new ApiError(401, "ERR_UNAUTHORIZED", "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
    }

    if (!res.ok) {
      let problem = null;
      try {
        problem = await res.json();
      } catch {
        // non-JSON error
      }
      const errCode = problem?.errorCode || `HTTP_${res.status}`;
      const detail = problem?.detail || problem?.title || `Lỗi HTTP ${res.status}`;

      if (res.status === 403 && errCode === "ERR_ACCOUNT_SUSPENDED") {
        clearSession();
        global.dispatchEvent(new CustomEvent("aligno:force-logout", { detail: { reason: detail } }));
      }
      throw new ApiError(res.status, errCode, detail, problem?.details || null);
    }

    if (responseType === "blob") {
      const blob = await res.blob();
      const disp = res.headers.get("Content-Disposition") || "";
      const match = disp.match(/filename\*?=(?:UTF-8''|")?([^";\n]+)/i);
      const fileName = match ? decodeURIComponent(match[1].replace(/"/g, "")) : "download";
      return { blob, fileName };
    }

    const json = await res.json();
    return json;
  }

  async function downloadFile(path, fallbackFileName) {
    const { blob, fileName } = await request(path, { method: "GET", responseType: "blob" });
    const url = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName || fallbackFileName || "aligno-export";
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  global.AlignoApi = {
    ApiError,
    getTokens,
    setTokens,
    getAccessToken,
    clearSession,
    get: (path) => request(path, { method: "GET" }),
    post: (path, body, opts = {}) => request(path, { method: "POST", body, ...opts }),
    put: (path, body, opts = {}) => request(path, { method: "PUT", body, ...opts }),
    patch: (path, body, opts = {}) => request(path, { method: "PATCH", body, ...opts }),
    delete: (path, body, opts = {}) => request(path, { method: "DELETE", body, ...opts }),
    upload: (path, formData) => request(path, { method: "POST", body: formData, isFormData: true }),
    downloadFile
  };
})(window);
