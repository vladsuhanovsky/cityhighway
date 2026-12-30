import test from "node:test";
import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
const { compare, limit, sample } = createRequire(import.meta.url)("./transfer.js");
const names = ["players", "admins", "admin_actions", "records", "clubs", "club_members",
  "club_weeks", "club_contrib", "club_logos", "club_report_receipts", "match_reports",
  "operation_log", "record_pool"];
const base = {
  format: "cityhighways-transfer-v1",
  capture: "abcde000-0000-4000-8000-000000000001",
  capturedAt: "2026-12-29T00:00:00.000Z",
  tables: Object.fromEntries(names.map(k => [k, { count: "0", checksum: "a".repeat(64) }])),
  sequences: {
    records: { last: "1", called: false, maximum: "0" },
    admin_actions: { last: "9007199254740993", called: true, maximum: "9007199254740993" }
  }
};
const source = JSON.stringify(base);
function copy(change = () => {}) {
  const target = structuredClone(base);
  target.capture = "abcde000-0000-4000-8000-000000000002";
  change(target);
  return JSON.stringify(target);
}

test("independent captures agree, even above the JS safe integer range", () => {
  const result = compare(source, copy());
  assert.equal(result.rows.length, 15);
  assert.equal(result.issues.length, 0);
  assert.equal(result.rows.at(-1).right, "9007199254740994");
});
test("reject one capture compared against itself, including reformatting", () => {
  assert.throws(() => compare(source, JSON.stringify(base, null, 2)));
});
test("every table detects data drift with the same number of rows", () => {
  for (const key of names) {
    const { issues } = compare(source, copy(d => { d.tables[key].checksum = "b".repeat(64); }));
    assert.deepEqual(issues.map(x => x.problem), ["Содержимое"]);
  }
});
test("demo distinguishes lost rows from altered content", () => {
  assert.deepEqual(sample().issues.map(x => x.problem), ["Содержимое", "Число строк"]);
});
test("cannot approve equally broken counters, exhaustion, or a stale next ID", () => {
  for (const last of ["9007199254740992", "9223372036854775807"]) {
    const mutate = d => { d.sequences.admin_actions.last = last; };
    const bad = copy(mutate);
    const other = JSON.parse(source);
    mutate(other);
    assert.equal(compare(JSON.stringify(other), bad).issues[0].problem, "Недопустимый ID");
    assert.equal(compare(source, bad).issues[0].problem, "Недопустимый ID");
  }
  assert.equal(compare(source, copy(d => { d.sequences.records.called = true; })).issues[0].problem, "Счётчик ID");
});
test("reject unsupported, partial, excessive or malformed reports", () => {
  for (const change of [
    d => { d.format = "v2"; }, d => { delete d.tables.record_pool; }, d => { d.extra = {}; },
    d => { d.sequences.records.called = "false"; }, d => { d.tables.players.checksum = 0; },
    d => { d.tables.players.count = "01"; }, d => { d.tables.players.count = -1; },
    d => { d.capturedAt = "2026-02-31T00:00:00.000Z"; }, d => { d.capture = "abc"; },
    d => { d.tables.players.count = "9223372036854775808"; }, d => { delete d.sequences; }
  ]) assert.throws(() => compare(source, copy(change)));
  assert.throws(() => compare(source, " ".repeat(limit) + copy()));
  assert.throws(() => compare(source, "private-value"), e => !e.message.includes("private-value"));
});
test("SQL covers the intended durable tables without Auth or temporary seats", () => {
  const sql = readFileSync(new URL("./transfer.sql", import.meta.url), "utf8");
  for (const key of names) assert.ok(sql.includes("from " + (key === "record_pool" ? "private." : "public.") + key + " t"));
  assert.doesNotMatch(sql, /auth\.users|private\.live_seats/i);
});
