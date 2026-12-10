import type { SortOrder, TaskListQuery, TaskPriority, TaskSortBy, TaskStatus } from "@/lib/contracts";

export const statuses: readonly TaskStatus[] = ["Pending", "InProgress", "Completed"];
export const priorities: readonly TaskPriority[] = ["Low", "Medium", "High"];
export const sortFields: readonly TaskSortBy[] = ["dueDate", "priority", "createdAt"];
export const sortDirections: readonly SortOrder[] = ["asc", "desc"];

export const statusLabels: Record<TaskStatus, string> = {
  Pending: "Pending",
  InProgress: "In Progress",
  Completed: "Completed",
};

export const sortLabels: Record<TaskSortBy, string> = {
  dueDate: "Due date",
  priority: "Priority",
  createdAt: "Creation date",
};

const defaultPageSize = 10;

type ListQuery = TaskListQuery & {
  sortBy: TaskSortBy;
  sortOrder: SortOrder;
  page: number;
  pageSize: number;
};

export type ListFilters = Partial<Omit<ListQuery, "page" | "pageSize">>;

export function choice<T extends string>(value: string | null, options: readonly T[]): T | undefined {
  return options.find((option) => option === value);
}

function positiveInt(value: string | null, fallback: number, upperBound: number): number {
  const number = value && /^\d+$/.test(value) ? Number(value) : NaN;
  return Number.isSafeInteger(number) && number > 0 && number <= upperBound ? number : fallback;
}

export function searchValue(value: string | null): string | undefined {
  return value?.trim() ? value.slice(0, 200) : undefined;
}

export function readListQuery(search: string): ListQuery {
  const params = new URLSearchParams(search);
  return {
    search: searchValue(params.get("search")),
    status: choice(params.get("status"), statuses),
    priority: choice(params.get("priority"), priorities),
    sortBy: choice(params.get("sortBy"), sortFields) ?? "dueDate",
    sortOrder: choice(params.get("sortOrder"), sortDirections) ?? "asc",
    page: positiveInt(params.get("page"), 1, 2147483647),
    pageSize: positiveInt(params.get("pageSize"), defaultPageSize, 100),
  };
}

export function changeListFilters(query: ListQuery, filters: ListFilters): ListQuery {
  return { ...query, ...filters, page: 1 };
}

export function listHref(query: ListQuery): string {
  const params = new URLSearchParams();
  if (query.search) params.set("search", query.search);
  if (query.status) params.set("status", query.status);
  if (query.priority) params.set("priority", query.priority);
  if (query.sortBy !== "dueDate") params.set("sortBy", query.sortBy);
  if (query.sortOrder !== "asc") params.set("sortOrder", query.sortOrder);
  if (query.page !== 1) params.set("page", String(query.page));
  if (query.pageSize !== defaultPageSize) params.set("pageSize", String(query.pageSize));
  return params.size ? `/tasks?${params}` : "/tasks";
}
