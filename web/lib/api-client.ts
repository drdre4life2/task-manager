import axios, {
  AxiosError,
  CanceledError,
  type AxiosAdapter,
  type AxiosRequestConfig,
  type InternalAxiosRequestConfig,
} from "axios";
import type {
  AccessGrant,
  AuthUser,
  CreateTaskRequest,
  LoginRequest,
  PaginatedTasks,
  RegisterRequest,
  TaskDetail,
  TaskListQuery,
  TaskSummary,
  UpdateTaskRequest,
} from "./contracts";

export type AuthState =
  | { readonly status: "loading" }
  | { readonly status: "anonymous" }
  | { readonly status: "authenticated"; readonly session: AccessGrant };

export interface ParsedApiError {
  message: string;
  status?: number;
  traceId?: string;
  errors: Record<string, string[]>;
}

type Listener = () => void;
type SessionRequest<T> = T & {
  sessionContext?: { generation: number; replayed: boolean; sentToken?: string };
};

const loading: AuthState = { status: "loading" };
const anonymous: AuthState = { status: "anonymous" };

function asRecord(value: unknown): Record<string, unknown> {
  return value !== null && typeof value === "object" && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : {};
}

export function parseApiError(error: unknown): ParsedApiError {
  if (axios.isCancel(error)) {
    return { message: "The request was canceled.", errors: {} };
  }

  if (!axios.isAxiosError<unknown>(error)) {
    return { message: "Something went wrong. Try again.", errors: {} };
  }

  if (!error.response) {
    const timeout = error.code === AxiosError.ECONNABORTED || error.code === AxiosError.ETIMEDOUT;
    return {
      message: timeout ? "The request timed out. Try again." : "Unable to reach the API. Check your connection and try again.",
      errors: {},
    };
  }

  const { status, data } = error.response;
  const problem = asRecord(data);
  const errors = Object.fromEntries(
    Object.entries(asRecord(problem.errors))
      .filter((entry): entry is [string, string[]] =>
        Array.isArray(entry[1]) && entry[1].every((value) => typeof value === "string")),
  );
  const message = [problem.detail, problem.title].find(
    (value): value is string => typeof value === "string" && value.length > 0,
  ) ?? "The request failed. Try again.";

  return {
    message,
    status,
    traceId: typeof problem.traceId === "string" ? problem.traceId : undefined,
    errors,
  };
}

export function createApiClient({ baseURL, adapter }: { baseURL?: string; adapter?: AxiosAdapter } = {}) {
  const http = axios.create({ baseURL, adapter, timeout: 15_000, withCredentials: true });
  const stateListeners = new Set<Listener>();
  const expirationListeners = new Set<Listener>();
  let state: AuthState = loading;
  let generation = 0;
  let cookieWork: Promise<unknown> = Promise.resolve();
  let refreshFlight: { generation: number; promise: Promise<AccessGrant> } | undefined;

  function publish(next: AuthState) {
    if (state === next) return;
    state = next;
    stateListeners.forEach((listener) => listener());
  }

  function subscribe(listeners: Set<Listener>, listener: Listener) {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  }

  function setSession(session: AccessGrant | null) {
    generation += 1;
    publish(session ? { status: "authenticated", session } : anonymous);
  }

  function requireGeneration(expected: number) {
    if (expected !== generation) {
      throw new CanceledError("The authentication session changed.");
    }
  }

  function enqueueCookieWork<T>(work: () => Promise<T>) {
    // Serialize requests that mutate the browser's cookie, even after local logout.
    const next = cookieWork.then(work);
    cookieWork = next.then(() => undefined, () => undefined);
    return next;
  }

  function refreshSession(expected: number): Promise<AccessGrant> {
    requireGeneration(expected);
    if (refreshFlight?.generation === expected) {
      return refreshFlight.promise;
    }

    const wasAuthenticated = state.status === "authenticated";
    const promise = enqueueCookieWork(async () => {
      requireGeneration(expected);
      const { data } = await http.post<AccessGrant>("/api/auth/refresh");
      requireGeneration(expected);
      publish({ status: "authenticated", session: data });
      return data;
    }).catch((error: unknown) => {
      if (expected === generation) {
        setSession(null);
        if (wasAuthenticated) expirationListeners.forEach((listener) => listener());
      }
      throw error;
    }).finally(() => {
      if (refreshFlight?.promise === promise) refreshFlight = undefined;
    });

    refreshFlight = { generation: expected, promise };
    return promise;
  }

  http.interceptors.request.use((config: SessionRequest<InternalAxiosRequestConfig>) => {
    const context = config.sessionContext;
    if (context) {
      requireGeneration(context.generation);
      if (state.status === "anonymous") throw new CanceledError("There is no authenticated session.");

      context.sentToken = state.status === "authenticated" ? state.session.accessToken : undefined;
      if (context.sentToken) config.headers.set("Authorization", `Bearer ${context.sentToken}`);
      else config.headers.delete("Authorization");
    }
    return config;
  });

  http.interceptors.response.use((response) => {
    const { sessionContext } = response.config as SessionRequest<InternalAxiosRequestConfig>;
    if (sessionContext) requireGeneration(sessionContext.generation);
    return response;
  }, async (error: unknown) => {
    if (!axios.isAxiosError(error) || error.response?.status !== 401 || !error.config) throw error;

    const config = error.config as SessionRequest<InternalAxiosRequestConfig>;
    const context = config.sessionContext;
    if (!context || context.replayed || context.generation !== generation || state.status === "anonymous") {
      throw error;
    }

    // A late 401 can use a token another request already fetched.
    if (state.status !== "authenticated" || state.session.accessToken === context.sentToken) {
      await refreshSession(context.generation);
    }
    requireGeneration(context.generation);
    context.replayed = true;
    return http.request(config);
  });

  async function requestWithSession<T>(config: AxiosRequestConfig): Promise<T> {
    const authorized: SessionRequest<AxiosRequestConfig> = { ...config, sessionContext: { generation, replayed: false } };
    return (await http.request<T>(authorized)).data;
  }

  function bootstrapSession(): Promise<void> {
    if (state.status !== "loading") return Promise.resolve();
    return refreshSession(generation).then(() => undefined, () => undefined);
  }

  const api = {
    async register(input: RegisterRequest): Promise<AuthUser> {
      return (await http.post<AuthUser>("/api/auth/register", input)).data;
    },
    login(input: LoginRequest): Promise<AccessGrant> {
      setSession(null);
      const expected = generation;
      return enqueueCookieWork(async () => {
        requireGeneration(expected);
        const { data } = await http.post<AccessGrant>("/api/auth/login", input);
        requireGeneration(expected);
        publish({ status: "authenticated", session: data });
        return data;
      });
    },
    logout(): Promise<void> {
      setSession(null);
      return enqueueCookieWork(async () => { await http.post("/api/auth/logout"); });
    },
    me(signal?: AbortSignal): Promise<AuthUser> {
      return requestWithSession({ method: "get", url: "/api/auth/me", signal });
    },
    listTasks(query?: TaskListQuery, signal?: AbortSignal): Promise<PaginatedTasks> {
      return requestWithSession({ method: "get", url: "/api/tasks", params: query, signal });
    },
    getTask(id: string, signal?: AbortSignal): Promise<TaskDetail> {
      return requestWithSession({ method: "get", url: `/api/tasks/${encodeURIComponent(id)}`, signal });
    },
    createTask(input: CreateTaskRequest): Promise<TaskDetail> {
      return requestWithSession({ method: "post", url: "/api/tasks", data: input });
    },
    updateTask(id: string, input: UpdateTaskRequest): Promise<TaskDetail> {
      return requestWithSession({ method: "put", url: `/api/tasks/${encodeURIComponent(id)}`, data: input });
    },
    async deleteTask(id: string): Promise<void> {
      await requestWithSession({ method: "delete", url: `/api/tasks/${encodeURIComponent(id)}` });
    },
    getTaskSummary(signal?: AbortSignal): Promise<TaskSummary> {
      return requestWithSession({ method: "get", url: "/api/tasks/summary", signal });
    },
  };

  return {
    api,
    bootstrapSession,
    getAuthState: () => state,
    getServerAuthState: () => loading,
    subscribeAuth: (listener: Listener) => subscribe(stateListeners, listener),
    onSessionExpired: (listener: Listener) => subscribe(expirationListeners, listener),
    setSession,
  };
}

export const { api, bootstrapSession, getAuthState, getServerAuthState, subscribeAuth, onSessionExpired, setSession } =
  createApiClient({ baseURL: process.env.NEXT_PUBLIC_API_URL });
