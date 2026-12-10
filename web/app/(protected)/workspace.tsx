"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { type ReactNode, useEffect, useRef } from "react";
import { api } from "@/lib/api-client";
import { authPageUrl, protectedReturnPath } from "../_components/auth-navigation";
import { SessionMessage, useAuthState } from "../_components/session";

export function Workspace({ children }: { children: ReactNode }) {
  const auth = useAuthState();
  const router = useRouter();
  const pathname = usePathname();
  const signingOut = useRef(false);

  useEffect(() => {
    if (auth.status !== "anonymous" || signingOut.current) return;
    const { pathname, search, hash } = window.location;
    router.replace(authPageUrl("login", protectedReturnPath(pathname + search + hash)));
  }, [auth.status, pathname, router]);

  async function logout() {
    if (signingOut.current) return;
    signingOut.current = true;
    try {
      await api.logout();
      router.replace("/login");
    } catch {
      router.replace("/login?logout=failed");
    } finally {
      signingOut.current = false;
    }
  }

  if (auth.status !== "authenticated") {
    return <SessionMessage>{auth.status === "loading" ? "Checking your session…" : "Opening login…"}</SessionMessage>;
  }

  const tasksActive = pathname === "/tasks" || pathname.startsWith("/tasks/");
  return (
    <>
      <header className="workspace-header">
        <div className="workspace-header-inner">
          <Link className="workspace-brand" href="/dashboard">Task Management</Link>
          <nav className="workspace-nav" aria-label="Workspace">
            <Link href="/dashboard" aria-current={pathname === "/dashboard" ? "page" : undefined}>Dashboard</Link>
            <Link href="/tasks" aria-current={tasksActive ? "page" : undefined}>Tasks</Link>
            <button type="button" className="button button-secondary" onClick={() => void logout()}>Logout</button>
          </nav>
        </div>
      </header>
      <main className="workspace-content">{children}</main>
    </>
  );
}
