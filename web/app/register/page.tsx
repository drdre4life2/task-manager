import type { Metadata } from "next";
import { Suspense } from "react";
import { AuthForm } from "../_components/auth-form";
import { SessionMessage } from "../_components/session";

export const metadata: Metadata = { title: "Create an account" };

export default function RegisterPage() {
  return (
    <Suspense fallback={<SessionMessage>Checking your session…</SessionMessage>}>
      <AuthForm mode="register" />
    </Suspense>
  );
}
