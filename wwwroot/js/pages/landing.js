(function () {
  const authLink = document.getElementById("landing-auth-link");
  const userLabel = authLink?.querySelector("span");
  const tokens = window.AlignoApi?.getTokens();
  const user = tokens?.accessToken && tokens.user;

  if (!authLink || !userLabel || !user) return;

  const name = user.fullName?.trim();
  userLabel.textContent = name ? `Hello, ${name}` : "Logged in";
  authLink.querySelector("i")?.classList.replace("bi-box-arrow-in-right", "bi-person-check");
  authLink.setAttribute("aria-label", name ? `Account of ${name}` : "Logged-in account");
})();
