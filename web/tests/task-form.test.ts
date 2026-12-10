import assert from "node:assert/strict";
import { test } from "node:test";
import { blankDraft, buildTaskRequest, draftFromTask, taskFieldErrors } from "../lib/task-form";
import { localDateTimeToUtc, utcToLocalDateTime } from "../lib/task-dates";
import type { TaskDetail } from "../lib/contracts";

const original: TaskDetail = {
  id: "b6a40512-3973-4f42-8519-cd03a22c8520",
  userId: "eb10b2cd-5a5e-4a2c-9548-7287d235aece",
  title: "Scheduled work",
  description: "Notes",
  dueDateUtc: "2026-12-09T23:30:00.1234567+00:00",
  priority: "Medium", status: "Pending",
  createdAtUtc: "2026-12-09T08:00:00Z", updatedAtUtc: "2026-12-09T08:00:00Z", rowVersion: "AAAAAAAAAAE=",
};

test("local conversion crosses the UTC date boundary in Africa/Lagos", () => {
  const previousZone = process.env.TZ;
  process.env.TZ = "Africa/Lagos";
  try {
    assert.equal(localDateTimeToUtc("2026-12-10T00:30"), "2026-12-09T23:30:00.000Z");
    assert.equal(utcToLocalDateTime("2026-12-09T23:30:00.000Z"), "2026-12-10T00:30");
    assert.equal(localDateTimeToUtc("2026-02-30T00:30"), null);
  } finally {
    if (previousZone === undefined) delete process.env.TZ;
    else process.env.TZ = previousZone;
  }
});

test("create form rejects invalid fields and submits trimmed title with UTC due date", () => {
  const now = Date.parse("2026-12-10T10:00:00Z");
  const bad = buildTaskRequest({ ...blankDraft, title: "   ", description: "x".repeat(2001) }, now);
  assert.deepEqual(Object.keys(bad.errors ?? {}).sort(), ["description", "dueDateLocal", "title"]);
  const long = buildTaskRequest({ ...blankDraft, title: "x".repeat(201), dueDateLocal: utcToLocalDateTime("2026-12-09T10:00:00Z") }, now);
  assert.deepEqual(Object.keys(long.errors ?? {}).sort(), ["dueDateLocal", "title"]);

  const dueDateLocal = utcToLocalDateTime("2026-12-10T11:00:00Z");
  const valid = buildTaskRequest({ ...blankDraft, title: "  Plan  ", dueDateLocal }, now);
  assert.deepEqual(valid.request,
    { title: "Plan", description: null, dueDateUtc: "2026-12-10T11:00:00.000Z", priority: "Medium" });
});

test("an edit keeps an overdue instant at full precision and submits the original version", () => {
  const draft = { ...draftFromTask(original), title: "New draft", status: "InProgress" as const };
  const payload = buildTaskRequest(draft, Date.parse("2026-12-11T10:00:00Z"), original);
  assert.deepEqual(payload.request, {
    title: "New draft", description: original.description, dueDateUtc: original.dueDateUtc,
    priority: original.priority, status: "InProgress", rowVersion: original.rowVersion,
  });
});

test("server validator errors use the corresponding local form field", () => {
  assert.deepEqual(taskFieldErrors({ "$.dueDateUtc": ["bad date"], Title: ["too long"] }),
    { dueDateLocal: ["bad date"], title: ["too long"] });
});
