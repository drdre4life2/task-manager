const defaultPath = "/dashboard";
const localOrigin = "https://task-management.invalid";

export function protectedReturnPath(value: string | null): string {
  if (!value?.startsWith("/") || value.startsWith("//") || value.includes("\\")) return defaultPath;

  try {
    const url = new URL(value, localOrigin);
    const permitted = url.pathname === "/dashboard" || url.pathname === "/tasks" || url.pathname.startsWith("/tasks/");
    return url.origin === localOrigin && permitted ? url.pathname + url.search + url.hash : defaultPath;
  } catch {
    return defaultPath;
  }
}

export function authPageUrl(page: "login" | "register", returnPath: string, registered = false): string {
  const query = new URLSearchParams();
  if (returnPath !== defaultPath) query.set("returnTo", returnPath);
  if (registered) query.set("registered", "1");
  const suffix = query.toString();
  return suffix ? `/${page}?${suffix}` : `/${page}`;
}
