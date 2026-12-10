import type { TaskDetail, TaskPriority, TaskStatus, CreateTaskRequest, UpdateTaskRequest } from "./contracts";
import { localDateTimeToUtc, utcToLocalDateTime } from "./task-dates";

export type TaskDraft = {
  title: string;
  description: string;
  dueDateLocal: string;
  priority: TaskPriority;
  status: TaskStatus;
};

export type DraftErrors = Partial<Record<keyof TaskDraft, string[]>>;

export const blankDraft: TaskDraft = {
  title: "",
  description: "",
  dueDateLocal: "",
  priority: "Medium",
  status: "Pending",
};

export function draftFromTask(task: TaskDetail): TaskDraft {
  return {
    title: task.title,
    description: task.description ?? "",
    dueDateLocal: utcToLocalDateTime(task.dueDateUtc),
    priority: task.priority,
    status: task.status,
  };
}

export function buildTaskRequest(draft: TaskDraft, now: number, previous?: TaskDetail):
    { errors: DraftErrors; request?: never } | { errors?: never; request: CreateTaskRequest | UpdateTaskRequest } {
  const errors: DraftErrors = {};
  const title = draft.title.trim();
  const unchangedDue = previous && utcToLocalDateTime(previous.dueDateUtc) === draft.dueDateLocal;
  const dueDateUtc = unchangedDue ? previous.dueDateUtc : localDateTimeToUtc(draft.dueDateLocal);

  if (!title) errors.title = ["Enter a title."];
  else if (title.length > 200) errors.title = ["Use 200 characters or fewer."];
  if (draft.description.length > 2000) errors.description = ["Use 2,000 characters or fewer."];
  if (!dueDateUtc) errors.dueDateLocal = ["Enter a valid local due date and time."];
  else if (!previous && Date.parse(dueDateUtc) < now) errors.dueDateLocal = ["Choose a due date and time in the future."];
  if (Object.keys(errors).length || !dueDateUtc) return { errors };

  const request = { title, description: draft.description || null, dueDateUtc, priority: draft.priority };
  return { request: previous ? { ...request, status: draft.status, rowVersion: previous.rowVersion } : request };
}

export function taskFieldErrors(errors: Record<string, string[]>): DraftErrors {
  const fields: Record<string, keyof TaskDraft> = {
    title: "title", description: "description", duedate: "dueDateLocal",
    duedateutc: "dueDateLocal", priority: "priority", status: "status",
  };
  const result: DraftErrors = {};
  for (const [key, messages] of Object.entries(errors)) {
    const field = fields[key.toLowerCase().replace(/^\$\./, "")];
    if (field) result[field] = messages;
  }
  return result;
}
