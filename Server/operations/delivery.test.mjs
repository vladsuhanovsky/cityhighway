import test from "node:test";
import assert from "node:assert/strict";
import { createRequire } from "node:module";
const delivery = createRequire(import.meta.url)("./delivery.js");
const now = Date.parse("2026-12-30T12:00:00Z");
const actions = ["waiting", "saved", "confirmed", "waiting"].map((state, i) => ({
  id: String(9007199254740992n + BigInt(i)), name: "Игрок " + i, player_id: "steam:" + (410+i),
  state, created_at: new Date(now - (24+i)*3600000).toISOString(),
  applied_at: state === "confirmed" ? new Date(now).toISOString() : null
}));
const rows = (state, q = "") => delivery.page(actions, delivery.query(q, state), now);

test("pending includes saved receipts until confirmed, including exactly 24h", () => {
  assert.deepEqual(rows("pending").map(r => r.state), ["waiting", "saved", "waiting"]);
  assert.deepEqual(rows("late"), rows("pending"));
  assert.equal(rows("confirmed")[0].late, false);
  assert.equal(delivery.page(actions, delivery.query("", "late"), now - 1).length, 2);
  assert.equal(rows("saved").length, 1);
  assert.ok(actions.every(r => !Object.hasOwn(r, "late")));
});
test("distinguish Steam IDs, nicknames and exact bigint action numbers", () => {
  assert.equal(rows("all", " 411 ")[0].name, "Игрок 1");
  assert.equal(rows("all", "ИГРОК").length, 4);
  assert.deepEqual(rows("all", "#9007199254740993"), rows("saved"));
  assert.deepEqual(rows("all", "#9007199254740992"), rows("all", "steam:410"));
  assert.equal(rows("waiting", "%").length, 0);
});
test("reject ambiguous or out-of-range numbers before sending a request", () => {
  for (const q of ["#0", "#-1", "#abc", "#", "#001", "#9223372036854775808", "a".repeat(65)])
    assert.throws(() => delivery.query(q, "all"));
  assert.throws(() => delivery.query("", "constructor"));
});
test("cursor remains exact when an earlier row leaves the queue", () => {
  const backlog = Array.from({length: 14}, (_, i) => ({
    ...actions[0], id: String(9007199254740993n + BigInt(i))
  }));
  const first = delivery.page(backlog, delivery.query("", "pending"), now);
  assert.equal(first.length, 11);
  backlog.pop();
  const next = delivery.page(backlog, delivery.query("", "pending", first[9].id), now);
  assert.equal(next.length, 4);
  assert.equal(first[10].id, next[0].id);
  assert.equal(new Set([...first.slice(0,10), ...next].map(r => r.id)).size, 14);
});
test("display exact debit, zero balance, message and item without mixing in private reasons", () => {
  assert.equal(delivery.value({kind:"set_wallet", amount:0}), "Баланс · 0");
  assert.equal(delivery.value({kind:"grant_influence", amount:-7}), "-7 влияния");
  assert.equal(delivery.value({kind:"message", note:"hello", reason:"staff"}), "hello");
  assert.equal(delivery.value({kind:"grant_item", item_id:"gear/camera"}), "gear/camera");
  assert.match(delivery.advice({kind:"message", state:"confirmed"}), /прочтении/);
  assert.match(delivery.advice({state:"saved", late:true}), /Повторно выдавать не нужно/);
});
