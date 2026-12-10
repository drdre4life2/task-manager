"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useEffect, useMemo, useRef, useState } from "react";
import { api, parseApiError } from "@/lib/api-client";
import type { PaginatedTasks, TaskListItem } from "@/lib/contracts";
import { formatTaskInstant } from "@/lib/task-dates";
import {
  changeListFilters, choice, listHref, priorities, readListQuery, searchValue,
  sortDirections, sortFields, sortLabels, statusLabels, statuses, type ListFilters,
} from "./list-query";
import styles from "./task-list.module.css";

type ListResult = { key: string } & (
  { kind: "loaded"; data: PaginatedTasks } | { kind: "error"; message: string }
);

const searchDelay = 300;

function updateTaskUrl(path: string, replace = true) {
  if (`${window.location.pathname}${window.location.search}` !== path) {
    if (replace) window.history.replaceState(null, "", path);
    else window.history.pushState(null, "", path);
  }
}

function withReturnTo(path: string, returnTo: string) {
  return `${path}?${new URLSearchParams({ returnTo })}`;
}

export function TaskList() {
  const urlSearch = useSearchParams().toString();
  const query = useMemo(() => readListQuery(urlSearch), [urlSearch]);
  const currentHref = listHref(query);
  const committedSearch = query.search ?? "";
  const [draft, setDraft] = useState({ base: committedSearch, input: committedSearch });
  if (draft.base !== committedSearch) {
    setDraft({ base: committedSearch, input: committedSearch });
  }
  const input = draft.base === committedSearch ? draft.input : committedSearch;
  const typedSearch = searchValue(input);
  const searchPending = typedSearch !== query.search;
  const [revision, setRevision] = useState(0);
  const requestKey = `${currentHref}|${revision}`;
  const [result, setResult] = useState<ListResult>();
  const [selected, setSelected] = useState<TaskListItem>();
  const [deleteError, setDeleteError] = useState("");
  const [notice, setNotice] = useState("");
  const [deleting, setDeleting] = useState(false);
  const deleteInFlight = useRef(false);
  const heading = useRef<HTMLHeadingElement>(null);
  const dialog = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    if (!searchPending) return;
    const timer = window.setTimeout(() => {
      const latestQuery = readListQuery(window.location.search);
      if (latestQuery.search === query.search) {
        updateTaskUrl(listHref(changeListFilters(latestQuery, { search: typedSearch })));
      }
    }, searchDelay);
    return () => window.clearTimeout(timer);
  }, [query.search, searchPending, typedSearch]);

  useEffect(() => {
    const reload = () => setRevision((value) => value + 1);
    window.addEventListener("task-data-changed", reload);
    return () => window.removeEventListener("task-data-changed", reload);
  }, []);

  useEffect(() => {
    if (searchPending) return;
    const controller = new AbortController();
    const isCurrent = () => !controller.signal.aborted &&
      window.location.pathname === "/tasks" &&
      listHref(readListQuery(window.location.search)) === currentHref;

    api.listTasks(query, controller.signal).then(
      (data) => {
        if (!isCurrent()) return;
        const lastValidPage = Math.max(data.totalPages, 1);
        if (data.page > lastValidPage) {
          updateTaskUrl(listHref({ ...query, page: lastValidPage }));
          return;
        }
        setResult({ key: requestKey, kind: "loaded", data });
      },
      (error: unknown) => {
        if (isCurrent()) {
          setResult({ key: requestKey, kind: "error", message: parseApiError(error).message });
        }
      },
    );
    return () => controller.abort();
  }, [currentHref, query, requestKey, searchPending]);

  useEffect(() => {
    if (selected && !dialog.current?.open) dialog.current?.showModal();
  }, [selected]);

  function applyFilters(filters: ListFilters) {
    const latestQuery = readListQuery(window.location.search);
    const changes = searchPending ? { search: typedSearch, ...filters } : filters;
    updateTaskUrl(listHref(changeListFilters(latestQuery, changes)));
  }

  function navigatePage(page: number) {
    updateTaskUrl(listHref({ ...readListQuery(window.location.search), page }), false);
  }

  function confirmDelete(task: TaskListItem) {
    setNotice("");
    setDeleteError("");
    setSelected(task);
  }

  async function deleteSelected() {
    if (!selected || deleteInFlight.current) return;
    deleteInFlight.current = true;
    setDeleting(true);
    setDeleteError("");
    try {
      await api.deleteTask(selected.id);
      dialog.current?.close();
      setNotice(`Deleted “${selected.title}”.`);
      window.dispatchEvent(new Event("task-data-changed"));
      heading.current?.focus();
    } catch (error) {
      setDeleteError(parseApiError(error).message);
    } finally {
      deleteInFlight.current = false;
      setDeleting(false);
    }
  }

  const visibleResult = !searchPending && result?.key === requestKey ? result : undefined;
  const page = visibleResult?.kind === "loaded" ? visibleResult.data : undefined;
  const hasFilters = Boolean(query.search || query.status || query.priority);

  return (
    <section className={styles.listPage} aria-labelledby="tasks-heading">
      <div className={styles.header}>
        <h1 className="page-heading" id="tasks-heading" ref={heading} tabIndex={-1}>Tasks</h1>
        <Link className="button" href={withReturnTo("/tasks/new", currentHref)}>Create Task</Link>
      </div>

      <div className={styles.filters} role="group" aria-label="Task filters">
        <label className={styles.search}>
          Search tasks by title
          <input type="search" maxLength={200} value={input}
            onChange={(event) => setDraft({ base: committedSearch, input: event.target.value })} />
        </label>
        <label>
          Status
          <select value={query.status ?? ""} onChange={(event) => applyFilters({ status: choice(event.target.value, statuses) })}>
            <option value="">All</option>
            {statuses.map((status) => <option key={status} value={status}>{statusLabels[status]}</option>)}
          </select>
        </label>
        <label>
          Priority
          <select value={query.priority ?? ""} onChange={(event) => applyFilters({ priority: choice(event.target.value, priorities) })}>
            <option value="">All</option>
            {priorities.map((priority) => <option key={priority}>{priority}</option>)}
          </select>
        </label>
        <label>
          Sort by
          <select value={query.sortBy} onChange={(event) => applyFilters({ sortBy: choice(event.target.value, sortFields) ?? "dueDate" })}>
            {sortFields.map((field) => <option key={field} value={field}>{sortLabels[field]}</option>)}
          </select>
        </label>
        <label>
          Sort direction
          <select value={query.sortOrder} onChange={(event) => applyFilters({ sortOrder: choice(event.target.value, sortDirections) ?? "asc" })}>
            <option value="asc">Ascending</option>
            <option value="desc">Descending</option>
          </select>
        </label>
      </div>

      {notice && <p role="status" className={styles.notice}>{notice}</p>}
      {!visibleResult && <p role="status" className="workspace-panel">Loading tasks…</p>}
      {visibleResult?.kind === "error" && (
        <div className="workspace-panel">
          <p role="alert" className="feedback-error">{visibleResult.message}</p>
          <button className="button button-secondary" type="button" onClick={() => setRevision((value) => value + 1)}>Retry</button>
        </div>
      )}
      {page && (
        <>
          {page.items.length > 0 ? (
            <ul className={styles.results} aria-label="Tasks">
              {page.items.map((task) => {
                const path = `/tasks/${encodeURIComponent(task.id)}`;
                return (
                  <li className={styles.task} key={task.id}>
                    <div>
                      <h2><Link href={withReturnTo(path, currentHref)}>{task.title}</Link></h2>
                      <dl className={styles.attributes}>
                        <div><dt>Priority</dt><dd>{task.priority}</dd></div>
                        <div><dt>Status</dt><dd>{statusLabels[task.status]}</dd></div>
                        <div><dt>Due</dt><dd><time dateTime={task.dueDateUtc}>{formatTaskInstant(task.dueDateUtc)}</time></dd></div>
                      </dl>
                    </div>
                    <div className={styles.actions}>
                      <Link className="button button-secondary" href={withReturnTo(path, currentHref)} aria-label={`View ${task.title}`}>View</Link>
                      <Link className="button button-secondary" href={withReturnTo(`${path}/edit`, currentHref)} aria-label={`Edit ${task.title}`}>Edit</Link>
                      <button className={`button button-secondary ${styles.danger}`} type="button"
                        aria-label={`Delete ${task.title}`} onClick={() => confirmDelete(task)}>Delete</button>
                    </div>
                  </li>
                );
              })}
            </ul>
          ) : (
            <p className="workspace-panel" role="status">{hasFilters ? "No matching tasks." : "You haven’t created a task yet."}</p>
          )}
          <nav className={styles.pagination} aria-label="Task pagination">
            <p aria-live="polite">
              {page.totalPages ? `Page ${page.page} of ${page.totalPages}` : "0 pages"}
              <span aria-hidden="true"> · </span>
              {page.totalCount} {page.totalCount === 1 ? "matching task" : "matching tasks"}
            </p>
            <div className={styles.actions}>
              <button className="button button-secondary" type="button" disabled={page.page <= 1}
                onClick={() => navigatePage(page.page - 1)}>Previous</button>
              <button className="button button-secondary" type="button" disabled={page.page >= page.totalPages}
                onClick={() => navigatePage(page.page + 1)}>Next</button>
            </div>
          </nav>
        </>
      )}

      <dialog className={styles.dialog} ref={dialog} aria-labelledby="delete-task-title"
        onClose={() => setSelected(undefined)} onCancel={(event) => { if (deleting) event.preventDefault(); }}>
        <h2 id="delete-task-title">Delete task?</h2>
        {selected && <p>“{selected.title}” will be permanently deleted.</p>}
        {deleteError && <p role="alert" className="feedback-error">{deleteError}</p>}
        <div className={styles.actions}>
          <button className="button button-secondary" autoFocus type="button" disabled={deleting}
            onClick={() => dialog.current?.close()}>Cancel</button>
          <button className={`button ${styles.deleteConfirm}`} type="button" disabled={deleting}
            onClick={deleteSelected}>{deleting ? "Deleting…" : "Delete task"}</button>
        </div>
      </dialog>
    </section>
  );
}
