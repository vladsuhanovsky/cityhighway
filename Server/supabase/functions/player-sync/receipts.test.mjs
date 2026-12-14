import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import vm from "node:vm";

// Run the actual handler with no external network, database or Steam credentials.
const source = stripTypeScriptTypes(readFileSync(new URL("./index.ts", import.meta.url), "utf8")
  .replace(/^import .*$/gm, ""));

const a = "a".repeat(32), b = "b".repeat(32), c = "c".repeat(32);
function fixture(failure, initial = null) {
  let player = initial;
  let handler;
  const applied = new Set();
  const db = {
    from(table) {
      return {
        eq(k, v) { if (k === "profile->>cloudRevision") this.expected = v; return this; },
        is(k, v) { return this.eq(k, v); }, select() { return this; },
        update(row) { this.row = row; return this; },
        maybeSingle() {
          if (failure === "lookup") return { error: true };
          if (!this.row) return { data: player };
          if (failure === "race" || (player.profile.cloudRevision ?? null) !== this.expected) return { data: null };
          player = this.row;
          return { data: { id: player.id } };
        },
        insert(row) {
          if (player || failure === "duplicate") return { error: { code: "23505" } };
          player = row;
          return {};
        },
        single: () => ({ data: { banned: true }, error: failure === "status" }),
        in(column, ids) {
          assert.equal(table, "admin_actions");
          if (failure === "ack") return { error: true };
          for (const id of ids) applied.add(id);
          return {};
        },
        order: () => ({ error: failure === "actions",
          data: applied.has(7) ? [] : [{ id: 7, kind: "grant_influence", amount: 10 }] }),
      };
    },
  };
  vm.runInNewContext(source, {
    Request, Response, createClient: () => db,
    Deno: { env: { get: key => key === "ALLOW_UNVERIFIED" ? "1" : "" }, serve: fn => { handler = fn; } },
  });
  const sync = (applied, base = "", revision = a, wallet = 10) => handler(new Request("https://example.invalid", {
    method: "POST", body: JSON.stringify({ platform: "steam", claimedId: "123456", applied, profile: { wallet, cloudRevision: base, pendingCloudRevision: revision } }),
  }));
  sync.player = () => player;
  return sync;
}

for (const stage of ["lookup", "ack", "status", "actions"]) {
  test("no successful sync on failed " + stage, async () => {
    const response = await fixture(stage)([7]);
    assert.equal(response.status, 503);
    const body = await response.json();
    assert.ok(body.error);
    assert.equal(body.acknowledged, undefined);
    assert.equal(body.banned, undefined);
  });
}

test("retry after lost response acknowledges the same receipt without redelivery", async () => {
  const sync = fixture();
  assert.equal((await (await sync([])).json()).actions[0].id, 7);
  await sync([7]);
  const result = await (await sync([7])).json();
  assert.deepEqual(result.acknowledged, [7]);
  assert.deepEqual(result.actions, []);
  assert.equal(result.banned, true);
});

test("acknowledgements are limited to valid IDs in this batch", async () => {
  const ids = Array.from({ length: 501 }, (_, i) => i + 1);
  const response = await fixture()([0, -1, 2.5, "3", Number.MAX_SAFE_INTEGER + 1, ...ids]);
  assert.deepEqual((await response.json()).acknowledged, ids.slice(0, 500));
});

test("stale device cannot replace progress or acknowledge an action", async () => {
  const sync = fixture();
  assert.equal((await sync([])).status, 200);
  assert.equal((await sync([], a, b, 20)).status, 200);
  assert.equal((await sync([7], a, c, 5)).status, 409);
  assert.equal(sync.player().wallet, 20);
  assert.equal((await (await sync([], b, c, 30)).json()).actions[0].id, 7);
});

test("lost response survives restart without replacing the committed snapshot", async () => {
  const sync = fixture();
  await sync([]);
  const retry = await (await sync([], "", a, 55)).json();
  assert.equal(retry.repeated, true);
  assert.equal(retry.revision, a);
  assert.equal(sync.player().wallet, 10);
  assert.equal((await sync([], a, b, 55)).status, 200);
  assert.equal(sync.player().wallet, 55);
});

test("atomic update and first insert reject simultaneous writers", async () => {
  assert.equal((await fixture("duplicate")([])).status, 409);
  const sync = fixture("race");
  await sync([]);
  assert.equal((await sync([], a, b, 11)).status, 409);
  assert.equal(sync.player().profile.cloudRevision, a);
});

test("unknown base, invalid revision and divergent legacy data fail closed", async () => {
  assert.equal((await fixture()([], b, a)).status, 409);
  assert.equal((await fixture()([], "", "bad")).status, 426);
  const sync = fixture(null, { profile: { wallet: 15 } });
  assert.equal((await sync([])).status, 409);
  assert.equal((await sync([], "", a, 15)).status, 200);
});

test("periodic upload without changes keeps the shared revision", async () => {
  const sync = fixture();
  await sync([]);
  const result = await (await sync([], a, b)).json();
  assert.equal(result.unchanged, true);
  assert.equal(sync.player().profile.cloudRevision, a);
  assert.equal((await sync([], a, c, 20)).status, 200);
});
