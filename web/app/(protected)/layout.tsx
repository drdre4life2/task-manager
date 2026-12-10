import { Suspense, type ReactNode } from "react";
import { SessionMessage } from "../_components/session";
import { Workspace } from "./workspace";

export default function ProtectedLayout({ children }: { children: ReactNode }) {
  return (
    <Suspense fallback={<SessionMessage>Checking your session…</SessionMessage>}>
      <Workspace>{children}</Workspace>
    </Suspense>
  );
}
