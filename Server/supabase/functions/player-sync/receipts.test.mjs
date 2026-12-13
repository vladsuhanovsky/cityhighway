import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import vm from "node:vm";

// Run the actual handler with no external network, database or Steam credentials.
const source = stripTypeScriptTypes(readFileSync(new URL("./index.ts", import.meta.url), "utf8")
  .replace(/^import .*$/gm, ""));

function fixture(failure) {
  let handler;
  const applied = new Set();
  const db = {
    from(table) {
      return {
        eq() { return this; }, is() { return this; }, select() { return this; },
        update() { return this; },
        maybeSingle: () => ({ error: failure === "lookup" }),
        upsert: () => ({}),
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
  return applied => handler(new Request("https://example.invalid", {
    method: "POST", body: JSON.stringify({ platform: "steam", claimedId: "123456", applied }),
  }));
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
