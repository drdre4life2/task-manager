import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthForm } from "../_components/auth-form";
import { SessionMessage } from "../_components/session";

export const metadata: Metadata = { title: "Log in" };

export default function LoginPage() {
  return (
    <Suspense fallback={<SessionMessage>Checking your session…</SessionMessage>}>
      <AuthForm mode="login" />
    </Suspense>
  );
}
