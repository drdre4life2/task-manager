import assert from "node:assert/strict";
import test from "node:test";
import { changeListFilters, listHref, readListQuery } from "../app/(protected)/tasks/list-query";

test("changing the title search and filters keeps sorting and resets the request to page one", () => {
  const paged = readListQuery("?page=4&sortBy=priority&sortOrder=desc");
  const combined = changeListFilters(paged, { search: "Quarterly", status: "Pending", priority: "High" });

  assert.deepEqual(combined, {
    search: "Quarterly", status: "Pending", priority: "High",
    sortBy: "priority", sortOrder: "desc", page: 1, pageSize: 10,
  });
  const href = listHref(combined);
  assert.deepEqual(readListQuery(new URL(href, "https://local.test").search), combined);
});
