const landingAccessToken = sessionStorage.getItem("aligno-access-token");
const authUserLink = document.querySelector("[data-auth-user-link]");

function escapeLandingHtml(value) {
  return String(value).replace(/[&<>"']/g, character => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  })[character]);
}

async function showAuthenticatedUser() {
  if (!landingAccessToken || !authUserLink) return;

  try {
    const response = await fetch("/api/v1/users/me", {
      headers: { Authorization: `Bearer ${landingAccessToken}` }
    });

    if (!response.ok) {
      sessionStorage.removeItem("aligno-access-token");
      sessionStorage.removeItem("aligno-refresh-token");
      return;
    }

    const body = await response.json();
    const userName = body.data?.fullName;
    if (!userName) return;

    authUserLink.innerHTML = `<i class="bi bi-person-check me-1"></i> ${escapeLandingHtml(userName)}`;
    authUserLink.setAttribute("aria-label", `Đã đăng nhập với tài khoản ${userName}`);
    authUserLink.classList.add("logged-in");
  } catch (error) {
    console.warn("Unable to verify the signed-in user on the landing page.", error);
  }
}

showAuthenticatedUser();
