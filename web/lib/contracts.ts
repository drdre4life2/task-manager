export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface AuthUser {
  id: string;
  fullName: string;
  email: string;
  createdAtUtc: string;
}

export interface AccessGrant {
  readonly accessToken: string;
  readonly expiresAtUtc: string;
}

export type TaskPriority = "Low" | "Medium" | "High";
export type TaskStatus = "Pending" | "InProgress" | "Completed";
export type TaskSortBy = "dueDate" | "priority" | "createdAt";
export type SortOrder = "asc" | "desc";
export type TaskSortOrder = SortOrder;

export interface TaskListQuery {
  search?: string;
  status?: TaskStatus;
  priority?: TaskPriority;
  sortBy?: TaskSortBy;
  sortOrder?: SortOrder;
  page?: number;
  pageSize?: number;
}

export interface TaskListItem {
  id: string;
  title: string;
  dueDateUtc: string;
  priority: TaskPriority;
  status: TaskStatus;
  createdAtUtc: string;
}

export interface TaskDetail extends TaskListItem {
  userId: string;
  description: string | null;
  updatedAtUtc: string;
  rowVersion: string;
}

export interface CreateTaskRequest {
  title: string;
  description: string | null;
  dueDateUtc: string;
  priority: TaskPriority;
}

export interface UpdateTaskRequest extends CreateTaskRequest {
  status: TaskStatus;
  rowVersion: string;
}

export interface PaginatedTasks {
  items: TaskListItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface TaskSummary {
  total: number;
  pending: number;
  inProgress: number;
  completed: number;
  overdue: number;
}

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}
