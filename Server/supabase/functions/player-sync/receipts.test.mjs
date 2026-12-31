import { guardStage } from "../_shared/stage.mjs";
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import vm from "node:vm";

// Run the actual handler with no external network, database or Steam credentials.
const source = stripTypeScriptTypes(readFileSync(new URL("./index.ts", import.meta.url), "utf8")
  .replace(/^import .*$/gm, ""));

const a = "a".repeat(32), b = "b".repeat(32), c = "c".repeat(32);
function profileFields(wallet = 10) {
  return { steamId: "123456", wallet, earnedTotal: 20, games: 4, wins: 1, dailyTotal: 0,
    containersOpened: 0, owned: [], achievements: [], marks: [], masteryDone: [],
    history: [], appliedActions: [], characterProgress: [] };
}

function fixture(failure, initial = null, verified = false, finish = null) {
  let player = initial;
  let handler;
  const applied = new Set();
  const writes = [];
  const db = {
    async rpc(name, args) {
      assert.equal(name, "finish_player_sync");
      assert.ok(finish);
      return finish(JSON.parse(JSON.stringify(args)), player);
    },
    from(table) {
      return {
        eq(k, v) { if (k === "profile->>cloudRevision") this.expected = v; return this; },
        is(k, v) { return this.eq(k, v); }, select() { return this; },
        update(row) { writes.push(table); this.row = row; return this; },
        maybeSingle() {
          if (failure === "lookup") return { error: true };
          if (!this.row) return { data: player };
          if (failure === "race" || (player.profile.cloudRevision ?? null) !== this.expected) return { data: null };
          player = this.row;
          return { data: { id: player.id } };
        },
        insert(row) {
          writes.push(table);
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
    Request, Response, crypto, guardStage,
    fetch: async () => Response.json({ response: { params: { result: "OK", steamid: "123456" } } }),
    createClient: () => db,
    Deno: { env: { get: key => key === "CH_STAGE_ID" ? "" : key === "SYNC_FINISH" ? (finish ? "1" : "") :
      verified ? "test" : key === "ALLOW_UNVERIFIED" ? "1" : "" }, serve: fn => { handler = fn; } },
  });
  const sync = (applied, base = "", revision = a, wallet = 10, fields = {}, claimedId = "123456") => handler(new Request("https://example.invalid", {
    method: "POST", body: JSON.stringify({ platform: "steam", ticket: "mock", claimedId, applied,
      profile: { ...profileFields(wallet), cloudRevision: base, pendingCloudRevision: revision,
        appliedActions: [...new Set(applied.filter(id => Number.isSafeInteger(id) && id > 0))], ...fields } }),
  }));
  sync.review = (overrides = {}) => handler(new Request("https://example.invalid", {
    method: "POST", body: JSON.stringify({ platform: "steam", action: "review", ticket: "mock", claimedId: "123456", ...overrides }),
  }));
  sync.writes = writes;
  sync.player = () => player;
  return sync;
}

test("review reads the latest committed profile without applying or acknowledging anything", async () => {
  const sync = fixture(null, null, true);
  await sync([]);
  await sync([], a, b, 73);
  const before = JSON.stringify(sync.player());
  sync.writes.length = 0;
  const response = await sync.review();
  assert.equal(response.status, 200);
  const result = await response.json();
  assert.deepEqual(result, { action: "review", id: "steam:123456", platformUserId: "123456",
    verified: true, remote: { ...profileFields(73), cloudRevision: b, pendingCloudRevision: "" } });
  assert.equal(JSON.stringify(sync.player()), before);
  assert.deepEqual(sync.writes, []);
  assert.equal((await (await sync([], b, c, 74)).json()).actions[0].id, 7);
});

for (const [title, verified, stored, overrides, status] of [
  ["development session", false, {}, {}, 401],
  ["different ticket owner", true, {}, { claimedId: "999999" }, 401],
  ["different stored owner", true, { steamId: "999999" }, {}, 409],
  ["unversioned profile", true, { cloudRevision: null }, {}, 409],
  ["uncommitted profile", true, { pendingCloudRevision: b }, {}, 409],
  ["mixed upload", true, {}, { profile: { wallet: 9 } }, 400],
  ["mixed receipts", true, {}, { applied: [7] }, 400],
  ["unknown action", true, {}, { action: "refresh" }, 400],
]) {
  test("review rejects " + title + " without a snapshot or writes", async () => {
    const profile = { steamId: "123456", cloudRevision: a, pendingCloudRevision: "", ...stored };
    const sync = fixture(null, { verified: true, profile }, verified);
    const response = await sync.review(overrides);
    assert.equal(response.status, status);
    assert.equal((await response.json()).remote, undefined);
    assert.deepEqual(sync.writes, []);
  });
}

test("missing, unverified and unreadable rows never yield a review", async () => {
  for (const [failure, row, expected] of [[null, null, 409], ["lookup", null, 503],
    [null, { verified: false, profile: { steamId: "123456", cloudRevision: a, pendingCloudRevision: "" } }, 409]]) {
    const sync = fixture(failure, row, true);
    const response = await sync.review();
    assert.equal(response.status, expected);
    assert.equal((await response.json()).remote, undefined);
    assert.deepEqual(sync.writes, []);
  }
});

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
  await sync([7], a, b, 20);
  const result = await (await sync([7], a, b, 20)).json();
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

test("a retry cannot acknowledge a receipt that exists only on the device", async () => {
  const sync = fixture();
  await sync([]);
  sync.writes.length = 0;
  const retry = await (await sync([7], "", a, 20)).json();
  assert.equal(retry.repeated, true);
  assert.deepEqual(retry.acknowledged, []);
  assert.equal(retry.actions[0].id, 7);
  assert.deepEqual(sync.writes, []);
  assert.equal(sync.player().wallet, 10);
  const next = await (await sync([7], a, b, 20)).json();
  assert.deepEqual(next.acknowledged, [7]);
  assert.deepEqual(next.actions, []);
  assert.equal(sync.player().wallet, 20);
});

test("acknowledgements are distinct and limited to the committed profile", async () => {
  const sync = fixture();
  const result = await (await sync([9, 7, 7, 9], "", a, 0, { appliedActions: [9] })).json();
  assert.deepEqual(result.acknowledged, [9]);
  assert.equal(result.actions[0].id, 7);
  assert.equal(sync.player().profile.wallet, 0);
});

for (const [label, fields] of [
  ["missing wallet", { wallet: undefined }], ["negative wallet", { wallet: -1 }],
  ["truncated balance", { wallet: 3.5 }], ["text balance", { wallet: "0" }],
  ["counter overflow", { earnedTotal: 2147483648 }], ["wins above games", { wins: 5 }],
  ["missing items", { owned: null }], ["invalid item", { owned: [false] }],
  ["bad paints", { citizenPaints: [null] }], ["missing history", { history: undefined }],
  ["bad entry", { history: [{ amount: false, time: "", source: "game" }] }],
  ["invalid role", { characterProgress: [{ kind: "Lucky", games: 1, wins: 2, metric: 0 }] }],
  ["duplicate receipt", { appliedActions: [7, 7] }], ["unsafe receipt", { appliedActions: [2 ** 53] }],
]) {
  test("invalid upload leaves cloud and receipts intact: " + label, async () => {
    const sync = fixture(null, null, true);
    await sync([]);
    sync.writes.length = 0;
    const response = await sync([7], a, b, 20, fields);
    assert.equal(response.status, 422);
    assert.deepEqual(sync.writes, []);
    assert.equal(sync.player().wallet, 10);
    assert.equal(sync.player().profile.cloudRevision, a);
    assert.equal((await (await sync([], a, c, 30)).json()).actions[0].id, 7);
  });
}

test("both account fields must match the verified owner before any write", async () => {
  const sync = fixture(null, null, true);
  assert.equal((await sync([7], "", a, 15, { steamId: "999999" })).status, 401);
  assert.equal((await sync([7], "", a, 15, {}, "999999")).status, 401);
  assert.equal(sync.player(), null);
  assert.deepEqual(sync.writes, []);
});

test("a conflicting stored account cannot be overwritten or exposed", async () => {
  const prior = { verified: true, profile: { ...profileFields(), steamId: "999999", cloudRevision: a } };
  const sync = fixture(null, prior, true);
  const response = await sync([7], a, b, 50);
  assert.equal(response.status, 409);
  assert.deepEqual(await response.json(), { error: "profile_conflict" });
  assert.deepEqual(sync.writes, []);
  assert.equal(sync.player(), prior);
});

test("valid zero wallet, signed entries and role metrics remain intact", async () => {
  const sync = fixture(null, null, true);
  const fields = {
    history: [{ amount: -10, time: "12:30", source: "shop", note: "Знак" }],
    characterProgress: [{ kind: "Foreman", games: 1, wins: 1, metric: -3 }],
    citizenPresets: ["helmet"], citizenPaints: ["blue"], favoriteCitizens: ["mechanic"],
  };
  const response = await sync([7], "", a, 0, fields);
  assert.equal(response.status, 200);
  assert.deepEqual((await response.json()).acknowledged, [7]);
  const stored = JSON.parse(JSON.stringify(sync.player().profile));
  assert.equal(stored.wallet, 0);
  for (const [key, value] of Object.entries(fields)) assert.deepEqual(stored[key], value);
});

test("oversize body and too many inventory rows do not create a player", async () => {
  const sync = fixture(null, null, true);
  const large = await sync([7], "", a, 10, { name: "x".repeat(512 * 1024) });
  assert.equal(large.status, 413);
  const overflow = await sync([7], "", a, 10, { owned: Array(8193).fill("a") });
  assert.equal(overflow.status, 422);
  assert.deepEqual(sync.writes, []);
  assert.equal(sync.player(), null);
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
  const sync = fixture(null, { profile: profileFields(15) });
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

test("only verified matching owners receive conflict data", async () => {
  const profile = { steamId: "123456", wallet: 90, cloudRevision: b };
  const authorized = fixture(null, { verified: true, profile }, true);
  const response = await authorized([], a, c);
  assert.equal(response.status, 409);
  assert.deepEqual((await response.json()).remote, profile);
  const dev = fixture(null, { verified: false, profile });
  assert.equal((await (await dev([], a, c)).json()).remote, undefined);
  const mismatch = fixture(null, { verified: true, profile: { ...profile, steamId: "999999" } }, true);
  assert.equal((await (await mismatch([], a, c)).json()).remote, undefined);
});

test("a choice based on a superseded preview cannot overwrite a third device", async () => {
  const sync = fixture(null, { verified: true, profile: { steamId: "123456", wallet: 10, cloudRevision: a } }, true);
  const preview = (await (await sync([], "", b)).json()).remote;
  assert.equal((await sync([], a, c, 30)).status, 200);
  assert.equal((await sync([], preview.cloudRevision, b, 25)).status, 409);
  assert.equal(sync.player().wallet, 30);
});

test("legacy preview stamps only the revision and preserves the remote wallet", async () => {
  const sync = fixture(null, { verified: true, profile: { steamId: "123456", wallet: 70 } }, true);
  const result = await (await sync([])).json();
  assert.match(result.remote.cloudRevision, /^[a-f0-9]{32}$/);
  assert.equal(result.remote.wallet, 70);
});

const finished = (fields = {}) => ({ data: {
  stale: false, banned: false, banReason: "", actions: [], acknowledged: [], ...fields
} });

test("staged sync checks the committed base on a no-op, not the temporary request ID", async () => {
  const calls = [];
  const sync = fixture(null, null, true, args => {
    calls.push(args);
    return finished({ banned: true, banReason: "visible" });
  });
  await sync([]);
  const body = await (await sync([], a, b)).json();
  assert.equal(body.unchanged, true);
  assert.equal(body.revision, b);
  assert.equal(body.banned, true);
  assert.equal(body.banReason, "visible");
  assert.deepEqual(calls.map(x => x.p_revision), [a, a]);
  assert.deepEqual(sync.writes, ["players"]);
  assert.equal((await sync.review()).status, 200);
  assert.equal(calls.length, 2);
});

test("a second device winning before receipt confirmation returns the new comparison only", async () => {
  const sync = fixture(null, null, true, (args, row) => {
    assert.deepEqual(args, { p_player: "steam:123456", p_revision: a, p_receipts: [7] });
    row.profile = { ...row.profile, wallet: 42, appliedActions: [], cloudRevision: b };
    return { data: { stale: true } };
  });
  const reply = await sync([7]);
  const body = await reply.json();
  assert.equal(reply.status, 409);
  assert.equal(body.remote.cloudRevision, b);
  assert.equal(body.remote.wallet, 42);
  assert.equal(body.acknowledged, undefined);
  assert.equal(body.actions, undefined);
  assert.deepEqual(sync.writes, ["players"]);
});

test("retry after a lost final response only sends receipts from the committed snapshot", async () => {
  let count = 0;
  const sync = fixture(null, null, true, args => {
    assert.deepEqual(args.p_receipts, [7]);
    return ++count === 1 ? { error: true } : finished({ acknowledged: [7] });
  });
  assert.equal((await sync([7])).status, 503);
  const retry = await (await sync([7, 8], "", a, 87)).json();
  assert.equal(retry.repeated, true);
  assert.deepEqual(retry.acknowledged, [7]);
  assert.equal(sync.player().wallet, 10);
  assert.deepEqual(sync.writes, ["players"]);
});

test("staged mode refuses the development identity before creating a profile", async () => {
  const sync = fixture(null, null, false, () => assert.fail("unexpected finalization"));
  assert.equal((await sync([])).status, 401);
  assert.deepEqual(sync.writes, []);
});

for (const [label, result] of [
  ["missing response", { data: null }], ["missing status", finished({ banned: null })],
  ["unexpected receipt", finished({ acknowledged: [99] })], ["missing queue", finished({ actions: null })],
  ["database error", { error: true }]
]) test("staged mode never falls back to legacy confirmation on " + label, async () => {
  const sync = fixture(null, null, true, () => result);
  const reply = await sync([7]);
  assert.equal(reply.status, 503);
  assert.equal((await reply.json()).actions, undefined);
  assert.deepEqual(sync.writes, ["players"]);
});
