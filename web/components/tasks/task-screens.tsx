"use client";

import Link from "next/link";
import { useParams, useRouter, useSearchParams } from "next/navigation";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { api, parseApiError } from "@/lib/api-client";
import type { TaskDetail, TaskPriority, TaskStatus } from "@/lib/contracts";
import { formatTaskInstant } from "@/lib/task-dates";
import { blankDraft, buildTaskRequest, draftFromTask, taskFieldErrors, type DraftErrors, type TaskDraft } from "@/lib/task-form";
import styles from "./task-screen.module.css";

const taskLabels: Record<TaskStatus, string> = { Pending: "Pending", InProgress: "In Progress", Completed: "Completed" };
const taskPriorities: TaskPriority[] = ["Low", "Medium", "High"];
const statuses: TaskStatus[] = ["Pending", "InProgress", "Completed"];

export function TaskLoading() {
  return <p role="status">Loading task…</p>;
}

function useReturnTo() {
  const requested = useSearchParams().get("returnTo");
  return requested === "/tasks" || requested?.startsWith("/tasks?") ? requested : "/tasks";
}

function taskUrl(id: string, list: string, edit = false) {
  const route = `/tasks/${encodeURIComponent(id)}${edit ? "/edit" : ""}`;
  return list === "/tasks" ? route : `${route}?returnTo=${encodeURIComponent(list)}`;
}

function notifyTasksChanged() {
  window.dispatchEvent(new Event("task-data-changed"));
}

type TaskLoad =
  | { key: string; task: TaskDetail }
  | { key: string; error: ReturnType<typeof parseApiError> };

function useTask(id: string) {
  const [attempt, setAttempt] = useState(0);
  const [loaded, setLoaded] = useState<TaskLoad>();
  const key = `${id}:${attempt}`;

  useEffect(() => {
    const controller = new AbortController();
    api.getTask(id, controller.signal).then(
      task => { if (!controller.signal.aborted) setLoaded({ key, task }); },
      error => { if (!controller.signal.aborted) setLoaded({ key, error: parseApiError(error) }); },
    );
    return () => controller.abort();
  }, [id, key]);

  return { item: loaded?.key === key ? loaded : undefined, retry: () => setAttempt(value => value + 1) };
}

function LoadFailure({ error, retry }: { error: ReturnType<typeof parseApiError>; retry: () => void }) {
  if (error.status === 404) {
    return <div className={styles.panel} role="alert"><h1>Task not found</h1><p>This task is unavailable.</p></div>;
  }

  return <div className={styles.panel} role="alert">
    <p className={styles.error}>{error.message}</p>
    <div><button className="button-secondary" onClick={retry}>Try again</button></div>
  </div>;
}

export function TaskDetailScreen() {
  const { id } = useParams<{ id: string }>();
  const returnTo = useReturnTo();
  const { item, retry } = useTask(id);

  return <section className={styles.screen}>
    <Link className={styles.back} href={returnTo}>Back to tasks</Link>
    {!item ? <TaskLoading /> : "error" in item ? <LoadFailure error={item.error} retry={retry} /> :
      <TaskDetailContent key={id} task={item.task} returnTo={returnTo} />}
  </section>;
}

function TaskDetailContent({ task, returnTo }: { task: TaskDetail; returnTo: string }) {
  const router = useRouter();
  const deleting = useRef(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");

  async function remove() {
    if (deleting.current || !window.confirm(`Delete “${task.title}”? This cannot be undone.`)) return;
    deleting.current = true;
    setPending(true);
    setError("");
    try {
      await api.deleteTask(task.id);
      notifyTasksChanged();
      router.replace(returnTo);
    } catch (failure) {
      setError(parseApiError(failure).message);
      deleting.current = false;
      setPending(false);
    }
  }

  return <>
    <h1>{task.title}</h1>
    <div className={styles.panel}>
      <dl className={styles.metrics}>
        <div><dt>Status</dt><dd>{taskLabels[task.status]}</dd></div>
        <div><dt>Priority</dt><dd>{task.priority}</dd></div>
        <div><dt>Due date</dt><dd><TaskTime value={task.dueDateUtc} /></dd></div>
        <div><dt>Created</dt><dd><TaskTime value={task.createdAtUtc} /></dd></div>
        <div><dt>Last updated</dt><dd><TaskTime value={task.updatedAtUtc} /></dd></div>
      </dl>
      <div><h2>Description</h2><p className={styles.text}>{task.description || "No description provided."}</p></div>
      {error && <p className={styles.error} role="alert">{error}</p>}
      <div className={styles.actions}>
        <Link className="button" href={taskUrl(task.id, returnTo, true)}>Edit task</Link>
        <button className={`button-secondary ${styles.danger}`} disabled={pending} onClick={remove}>
          {pending ? "Deleting…" : "Delete task"}
        </button>
      </div>
    </div>
  </>;
}

function TaskTime({ value }: { value: string }) {
  return <time dateTime={value}>{formatTaskInstant(value)}</time>;
}

export function CreateTaskScreen() {
  const returnTo = useReturnTo();
  return <section className={styles.screen}>
    <Link className={styles.back} href={returnTo}>Back to tasks</Link>
    <h1>Create task</h1>
    <TaskForm returnTo={returnTo} />
  </section>;
}

export function EditTaskScreen() {
  const { id } = useParams<{ id: string }>();
  const returnTo = useReturnTo();
  const { item, retry } = useTask(id);
  return <section className={styles.screen}>
    <Link className={styles.back} href={taskUrl(id, returnTo)}>Back to task</Link>
    {!item ? <TaskLoading /> : "error" in item ? <LoadFailure error={item.error} retry={retry} /> :
      <><h1>Edit task</h1><TaskForm key={id} initialTask={item.task} returnTo={returnTo} /></>}
  </section>;
}

function TaskForm({ initialTask, returnTo }: { initialTask?: TaskDetail; returnTo: string }) {
  const router = useRouter();
  const busy = useRef(false);
  const mounted = useRef(false);
  const [source, setSource] = useState(initialTask);
  const [draft, setDraft] = useState(() => initialTask ? draftFromTask(initialTask) : blankDraft);
  const [errors, setErrors] = useState<DraftErrors>({});
  const [message, setMessage] = useState("");
  const [notice, setNotice] = useState("");
  const [pending, setPending] = useState<string>();
  const [conflict, setConflict] = useState<{ latest?: TaskDetail } | null>(null);

  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);

  function change<Field extends keyof TaskDraft>(field: Field, value: TaskDraft[Field]) {
    setDraft(current => ({ ...current, [field]: value }));
    setErrors(current => ({ ...current, [field]: undefined }));
    setNotice("");
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy.current || conflict) return;
    setMessage("");
    setNotice("");
    const validated = buildTaskRequest(draft, Date.now(), source);
    if (!validated.request) {
      setErrors(validated.errors);
      return;
    }

    setErrors({});
    busy.current = true;
    setPending("Saving…");
    let navigating = false;
    try {
      const request = validated.request;
      if (source && "rowVersion" in request) {
        const saved = await api.updateTask(source.id, request);
        notifyTasksChanged();
        if (!mounted.current) return;
        setSource(saved);
        setDraft(draftFromTask(saved));
        setNotice("Task saved.");
      } else {
        const created = await api.createTask(request);
        notifyTasksChanged();
        if (mounted.current) {
          router.push(taskUrl(created.id, returnTo));
          navigating = true;
        }
      }
    } catch (error) {
      if (!mounted.current) return;
      const problem = parseApiError(error);
      if (source && problem.status === 409) {
        setConflict({});
      } else {
        setErrors(taskFieldErrors(problem.errors));
        setMessage(problem.message);
      }
    } finally {
      if (!navigating) {
        busy.current = false;
        if (mounted.current) setPending(undefined);
      }
    }
  }

  async function loadLatest() {
    if (!source || busy.current) return;
    busy.current = true;
    setPending("Loading latest…");
    setMessage("");
    try {
      const latest = await api.getTask(source.id);
      if (mounted.current) setConflict({ latest });
    } catch (error) {
      if (mounted.current) setMessage(parseApiError(error).message);
    } finally {
      busy.current = false;
      if (mounted.current) setPending(undefined);
    }
  }

  function adoptVersion(latest: TaskDetail, keepDraft: boolean) {
    setSource(latest);
    if (!keepDraft) setDraft(draftFromTask(latest));
    setConflict(null);
    setErrors({});
    setMessage("");
    setNotice(keepDraft ? "Draft kept. Review it before saving." : "Latest values loaded.");
  }

  const disabled = Boolean(pending);
  const inputProps = (field: keyof TaskDraft) => ({
    id: field,
    name: field,
    "aria-invalid": Boolean(errors[field]),
    "aria-describedby": errors[field] ? `${field}-errors` : undefined,
  });
  const fieldErrors = (field: keyof TaskDraft) =>
    errors[field]?.length ? <p className={styles.error} id={`${field}-errors`} role="alert">{errors[field]?.join(" ")}</p> : null;

  return <form className={styles.panel} noValidate onSubmit={submit} aria-busy={disabled}>
    <div className={styles.field}>
      <label htmlFor="title">Title</label>
      <input {...inputProps("title")} value={draft.title} required disabled={disabled} onChange={event => change("title", event.target.value)} />
      {fieldErrors("title")}
    </div>
    <div className={styles.field}>
      <label htmlFor="description">Description</label>
      <textarea {...inputProps("description")} rows={5} value={draft.description} disabled={disabled}
        onChange={event => change("description", event.target.value)} />
      {fieldErrors("description")}
    </div>
    <div className={styles.grid}>
      <div className={styles.field}>
        <label htmlFor="priority">Priority</label>
        <select {...inputProps("priority")} value={draft.priority} disabled={disabled}
          onChange={event => change("priority", event.target.value as TaskPriority)}>
          {taskPriorities.map(value => <option key={value}>{value}</option>)}
        </select>
        {fieldErrors("priority")}
      </div>
      {source && <div className={styles.field}>
        <label htmlFor="status">Status</label>
        <select {...inputProps("status")} value={draft.status} disabled={disabled}
          onChange={event => change("status", event.target.value as TaskStatus)}>
          {statuses.map(value => <option key={value} value={value}>{taskLabels[value]}</option>)}
        </select>
        {fieldErrors("status")}
      </div>}
      <div className={styles.field}>
        <label htmlFor="dueDateLocal">Due date and time</label>
        <input {...inputProps("dueDateLocal")} type="datetime-local" step="any" required value={draft.dueDateLocal}
          disabled={disabled} onChange={event => change("dueDateLocal", event.target.value)} />
        {fieldErrors("dueDateLocal")}
      </div>
    </div>

    {conflict && <section className={styles.notice} aria-labelledby="task-conflict">
      <h2 id="task-conflict">A newer version was saved</h2>
      <p>Your draft is still visible. Load the latest task to review it before saving again.</p>
      {conflict.latest ? <>
        <dl className={styles.metrics}>
          <div><dt>Latest title</dt><dd className={styles.text}>{conflict.latest.title}</dd></div>
          <div><dt>Status</dt><dd>{taskLabels[conflict.latest.status]}</dd></div>
          <div><dt>Priority</dt><dd>{conflict.latest.priority}</dd></div>
          <div><dt>Due</dt><dd><TaskTime value={conflict.latest.dueDateUtc} /></dd></div>
        </dl>
        <div><h2>Latest description</h2><p className={styles.text}>{conflict.latest.description || "No description."}</p></div>
        <div className={styles.actions}>
          <button className="button" type="button" onClick={() => adoptVersion(conflict.latest!, true)}>Keep my draft</button>
          <button className="button-secondary" type="button" onClick={() => adoptVersion(conflict.latest!, false)}>Use latest values</button>
        </div>
      </> : <div><button className="button-secondary" type="button" disabled={disabled} onClick={loadLatest}>
        {pending ?? "Load latest task"}
      </button></div>}
    </section>}
    {message && <p className={styles.error} role="alert">{message}</p>}
    {notice && <p role="status">{notice}</p>}
    <div className={styles.actions}>
      <button type="submit" className="button" disabled={disabled || !!conflict}>
        {pending === "Saving…" ? pending : source ? "Save changes" : "Create task"}
      </button>
      <Link className={styles.back} href={source ? taskUrl(source.id, returnTo) : returnTo}>{source ? "View task" : "Cancel"}</Link>
    </div>
  </form>;
}
