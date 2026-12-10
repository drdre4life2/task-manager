"use client";

import { useEffect, useState } from "react";
import { api, parseApiError } from "@/lib/api-client";
import type { TaskSummary } from "@/lib/contracts";

type Result = { status: "loading" } | { status: "ready"; data: TaskSummary } | { status: "error"; message: string };

const metrics = [
  ["total", "Total"],
  ["pending", "Pending"],
  ["inProgress", "In progress"],
  ["completed", "Completed"],
  ["overdue", "Overdue"],
] as const satisfies ReadonlyArray<readonly [keyof TaskSummary, string]>;

export function Dashboard() {
  const [result, setResult] = useState<Result>({ status: "loading" });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let active = true;
    void api.getTaskSummary().then(
      (data) => { if (active) setResult({ status: "ready", data }); },
      (error) => { if (active) setResult({ status: "error", message: parseApiError(error).message }); },
    );
    return () => { active = false; };
  }, [attempt]);

  function reload() {
    setResult({ status: "loading" });
    setAttempt((current) => current + 1);
  }

  useEffect(() => {
    window.addEventListener("task-data-changed", reload);
    return () => window.removeEventListener("task-data-changed", reload);
  }, []);

  return (
    <section aria-labelledby="dashboard-title">
      <h1 id="dashboard-title" className="page-heading">Dashboard</h1>
      {result.status === "loading" && <p className="workspace-panel" role="status">Loading dashboard…</p>}
      {result.status === "error" && (
        <div className="workspace-panel dashboard-error">
          <p className="feedback-error" role="alert">{result.message}</p>
          <button type="button" className="button button-secondary" onClick={reload}>Retry</button>
        </div>
      )}
      {result.status === "ready" && (
        <dl className="dashboard-metrics">
          {metrics.map(([key, label]) => (
            <div className="workspace-panel metric" key={key}>
              <dt>{label}</dt>
              <dd>{result.data[key]}</dd>
            </div>
          ))}
        </dl>
      )}
    </section>
  );
}
