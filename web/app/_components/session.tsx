"use client";

import { useEffect, useSyncExternalStore } from "react";
import { bootstrapSession, getAuthState, getServerAuthState, subscribeAuth } from "@/lib/api-client";

export function useAuthState() {
  return useSyncExternalStore(subscribeAuth, getAuthState, getServerAuthState);
}

export function SessionBootstrap() {
  useEffect(() => {
    void bootstrapSession().catch(() => {
      // The auth store publishes the anonymous state when session restoration fails.
    });
  }, []);
  return null;
}

export function SessionMessage({ children }: { children: string }) {
  return <main className="session-message" aria-live="polite" aria-busy="true">{children}</main>;
}
