"use client";

import Link from "next/link";
import { useRouter, useSearchParams } from "next/navigation";
import { type FormEvent, useEffect, useRef, useState } from "react";
import { api, parseApiError } from "@/lib/api-client";
import { authPageUrl, protectedReturnPath } from "./auth-navigation";
import { SessionMessage, useAuthState } from "./session";

type FieldErrors = Record<string, string[]>;

function AuthField({ name, label, type = "text", autoComplete, errors }: {
  name: "fullName" | "email" | "password";
  label: string;
  type?: "text" | "email" | "password";
  autoComplete: string;
  errors: FieldErrors;
}) {
  const messages = Object.entries(errors).find(([field]) => field.toLowerCase() === name.toLowerCase())?.[1];
  const errorId = messages?.length ? `${name}-error` : undefined;

  return (
    <div className="form-field">
      <label htmlFor={name}>{label}</label>
      <input id={name} name={name} type={type} autoComplete={autoComplete} required
        aria-invalid={!!errorId} aria-describedby={errorId} />
      {errorId && <p id={errorId} className="field-error" role="alert">{messages?.join(" ")}</p>}
    </div>
  );
}

function readRegistrationErrors(fullName: string, email: string, password: string): FieldErrors {
  const errors: FieldErrors = {};
  if (!fullName || fullName.length > 150) {
    errors.fullName = ["Enter a full name of at most 150 characters."];
  }
  if (email.length > 254 || !/^[^\s@<>]+@[^\s@<>]+$/u.test(email)) {
    errors.email = ["Enter a valid email address."];
  }
  if (!password.trim() || password.length < 8 || password.length > 128) {
    errors.password = ["Enter a password between 8 and 128 characters."];
  }
  return errors;
}

export function AuthForm({ mode }: { mode: "login" | "register" }) {
  const router = useRouter();
  const searchParams = useSearchParams();
  const auth = useAuthState();
  const returnPath = protectedReturnPath(searchParams.get("returnTo"));
  const register = mode === "register";
  const submitting = useRef(false);
  const [pending, setPending] = useState(false);
  const [fieldErrors, setFieldErrors] = useState<FieldErrors>({});
  const [feedback, setFeedback] = useState("");

  useEffect(() => {
    if (auth.status === "authenticated") router.replace(returnPath);
  }, [auth.status, returnPath, router]);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submitting.current) return;

    const data = new FormData(event.currentTarget);
    const fullName = String(data.get("fullName") ?? "").trim();
    const email = String(data.get("email") ?? "").trim();
    const password = String(data.get("password") ?? "");
    const errors = register ? readRegistrationErrors(fullName, email, password) : {};
    if (!register && !email) errors.email = ["Enter your email."];
    if (!register && !password.trim()) errors.password = ["Enter your password."];
    setFieldErrors(errors);
    setFeedback("");
    if (Object.keys(errors).length) return;

    submitting.current = true;
    setPending(true);
    try {
      if (register) {
        await api.register({ fullName, email, password });
        router.replace(authPageUrl("login", returnPath, true));
      } else {
        await api.login({ email, password });
      }
    } catch (error) {
      const problem = parseApiError(error);
      setFieldErrors(problem.errors);
      setFeedback(!register && problem.status === 401 ? "Email or password is incorrect." : problem.message);
    } finally {
      submitting.current = false;
      setPending(false);
    }
  }

  if (auth.status !== "anonymous") {
    return <SessionMessage>{auth.status === "loading" ? "Checking your session…" : "Opening your workspace…"}</SessionMessage>;
  }

  return (
    <main className="auth-page">
      <section className="auth-panel" aria-labelledby="auth-title">
        <h1 id="auth-title">{register ? "Create an account" : "Log in"}</h1>
        {!register && searchParams.get("registered") === "1" && (
          <p className="feedback-notice" role="status">Account created. Log in to continue.</p>
        )}
        {!register && searchParams.get("logout") === "failed" && (
          <p className="feedback-error" role="alert">Server sign-out could not be confirmed.</p>
        )}
        {feedback && <p className="feedback-error" role="alert">{feedback}</p>}
        <form onSubmit={submit} noValidate className="auth-form" aria-busy={pending}>
          {register && <AuthField name="fullName" label="Full name" autoComplete="name" errors={fieldErrors} />}
          <AuthField name="email" label="Email" type="email" autoComplete="email" errors={fieldErrors} />
          <AuthField name="password" label="Password" type="password"
            autoComplete={register ? "new-password" : "current-password"} errors={fieldErrors} />
          <button className="button" type="submit" disabled={pending}>
            {register ? (pending ? "Creating account…" : "Create account") : (pending ? "Logging in…" : "Log in")}
          </button>
        </form>
        <p className="auth-alternative">
          {register ? "Already have an account? " : "New here? "}
          <Link href={authPageUrl(register ? "login" : "register", returnPath)}>{register ? "Log in" : "Create an account"}</Link>
        </p>
      </section>
    </main>
  );
}
