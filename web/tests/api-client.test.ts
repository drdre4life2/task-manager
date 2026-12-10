import assert from "node:assert/strict";
import { test } from "node:test";
import { AxiosError, type AxiosResponse, type InternalAxiosRequestConfig } from "axios";
import { createApiClient, parseApiError } from "../lib/api-client";

const oldGrant = { accessToken: "old-token", expiresAtUtc: "2026-12-10T12:00:00Z" };
const newGrant = { accessToken: "rotated-token", expiresAtUtc: "2026-12-10T12:15:00Z" };

function response(config: InternalAxiosRequestConfig, data: unknown, status = 200): AxiosResponse {
  return { config, data, status, statusText: String(status), headers: {} };
}

function unauthorized(config: InternalAxiosRequestConfig): AxiosError {
  return new AxiosError("Unauthorized", AxiosError.ERR_BAD_REQUEST, config, undefined, response(config, {}, 401));
}

test("three protected 401s share one refresh and each replay once with its new token", async () => {
  const calls: string[] = [];
  const client = createApiClient({
    adapter: async (config) => {
      assert.equal(config.withCredentials, true);
      if (config.url === "/api/auth/refresh") {
        assert.equal(config.headers.get("Authorization"), undefined);
        calls.push("refresh");
        return response(config, newGrant);
      }
      const bearer = config.headers.get("Authorization");
      calls.push(String(bearer));
      if (bearer === "Bearer old-token") throw unauthorized(config);
      return response(config, { ok: true });
    },
  });
  client.setSession(oldGrant);

  const results = await Promise.all([client.api.me(), client.api.listTasks(), client.api.getTaskSummary()]);
  assert.deepEqual(results, [{ ok: true }, { ok: true }, { ok: true }]);
  await client.api.me();
  assert.equal(calls.filter((call) => call === "refresh").length, 1);
  assert.equal(calls.filter((call) => call === "Bearer old-token").length, 3);
  assert.equal(calls.filter((call) => call === "Bearer rotated-token").length, 4);
});

test("a failed refresh rejects every waiter and emits one expiration event", async () => {
  const calls: string[] = [];
  const client = createApiClient({
    adapter: async (config) => {
      calls.push(config.url!);
      throw unauthorized(config);
    },
  });
  client.setSession(oldGrant);
  let redirects = 0;
  let clears = 0;
  client.onSessionExpired(() => { redirects += 1; });
  client.subscribeAuth(() => { if (client.getAuthState().status === "anonymous") clears += 1; });

  const results = await Promise.allSettled([client.api.me(), client.api.listTasks(), client.api.getTaskSummary()]);
  assert.ok(results.every((result) => result.status === "rejected"));
  assert.equal(client.getAuthState().status, "anonymous");
  assert.equal(redirects, 1);
  assert.equal(clears, 1);
  assert.equal(calls.length, 4);
  assert.equal(calls.filter((url) => url === "/api/auth/refresh").length, 1);
  await assert.rejects(client.api.login({ email: "user@example.com", password: "bad password" }), { status: 401 });
  assert.equal(calls.filter((url) => url === "/api/auth/refresh").length, 1);
});

test("bootstrap stays loading while the cookie restores a session", async () => {
  const started = Promise.withResolvers<void>();
  const finish = Promise.withResolvers<void>();
  const client = createApiClient({
    adapter: async (config) => {
      started.resolve();
      await finish.promise;
      return response(config, newGrant);
    },
  });
  const bootstrap = client.bootstrapSession();
  await started.promise;
  assert.equal(client.getAuthState().status, "loading");
  finish.resolve();
  await bootstrap;
  assert.deepEqual(client.getAuthState(), { status: "authenticated", session: newGrant });
});

test("logout waits for the refresh cookie and stale work cannot restore the session", async () => {
  const started = Promise.withResolvers<void>();
  const finish = Promise.withResolvers<void>();
  const calls: string[] = [];
  const client = createApiClient({
    adapter: async (config) => {
      calls.push(config.url!);
      if (config.url === "/api/auth/refresh") {
        started.resolve();
        await finish.promise;
        return response(config, newGrant);
      }
      if (config.url === "/api/auth/logout") return response(config, null, 204);
      throw unauthorized(config);
    },
  });
  client.setSession(oldGrant);
  const pending = assert.rejects(client.api.me());
  await started.promise;
  const logout = client.api.logout();
  assert.equal(client.getAuthState().status, "anonymous");
  assert.deepEqual(calls, ["/api/auth/me", "/api/auth/refresh"]);
  finish.resolve();
  await Promise.all([pending, logout]);
  assert.equal(client.getAuthState().status, "anonymous");
  assert.deepEqual(calls, ["/api/auth/me", "/api/auth/refresh", "/api/auth/logout"]);
});

test("error parsing keeps field errors, HTTP status, and trace ID and handles network errors", () => {
  const config = { headers: {} } as InternalAxiosRequestConfig;
  const problem = {
    title: "Invalid request",
    status: 400,
    traceId: "test-trace",
    errors: { dueDateUtc: ["Required."] },
  };
  const result = parseApiError(new AxiosError("Validation", undefined, config, undefined, response(config, problem, 400)));
  assert.deepEqual(result, { message: problem.title, status: 400, traceId: "test-trace", errors: problem.errors });
  const network = parseApiError(new AxiosError("Network Error", AxiosError.ERR_NETWORK));
  assert.match(network.message, /Unable to reach the API/);
  assert.equal(network.status, undefined);
});
