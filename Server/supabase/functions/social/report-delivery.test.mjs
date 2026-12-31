import { guardStage } from "../_shared/stage.mjs";
import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import { gzipSync } from "node:zlib";
import { recordScope } from "./record-rules.mjs";
import { readBoundedBody, RequestTooLargeError } from "./body-limit.mjs";
import { validateReplayReport } from "./report-validator.mjs";
import { replayFingerprint } from "./report-fingerprint.mjs";
import { magnateReportFingerprint } from "./magnate-report.mjs";
import { upsertPersonalBest, creditClubGameOnce } from "./report-persistence.mjs";

// Exercise the actual HTTP handler, validation, grouping and RPC adapters.
// Only the Deno host, development identity and Supabase client are local.
const source = readFileSync(new URL("./index.ts", import.meta.url), "utf8");
const handler = stripTypeScriptTypes(source.slice(source.indexOf("const cors ="), source.indexOf("async function friends(")));
const player = "steam:123456";
const club = "10000000-1000-4000-8000-000000000001";
const error = { message: "private database details" };
const failure = { data: null, error };
const magnate = { action: "report", mode: "magnate", runId: "a".repeat(32), mapName: "Moscow",
  score: 1200, won: true, stats: { delivered: 11, won: true } };

function coop(tier = 0) {
  const game = {
    version: 1, mode: "coop", mapPath: "CityHighways/Maps/moscow", id: "coop-123", map: "Moscow",
    author: "A", authorSeat: 0, authorScore: 90, won: true, turns: 1, players: ["A", "B"],
    scores: [90, 30], humans: [true, false], history: [{ kind: "pass", player: 0 }],
    start: { seed: 7, players: ["A", "B"], characters: [0, 0],
      config: { Scenario: 1, CoopDifficulty: tier, Cooperative: true, MinPlayers: 2, MaxPlayers: 5 } },
  };
  return { action: "report_rules", mode: game.mode, mapPath: game.mapPath, mapName: game.map,
    score: 90, seed: 7, seats: 2, won: true, stats: { roadPieces: 0, contracts: 0, coopOrders: 1, won: true },
    replay: gzipSync(JSON.stringify(game)).toString("base64") };
}

function fixture(overrides = {}, closes = false, journal = false, live = false) {
  const calls = [], receipts = new Set(), warnings = [];
  const state = { calls, receipts, warnings, best: -101, progress: 0, improvements: 0 };
  function answer(key, normal) {
    calls.push(key);
    if (!Object.hasOwn(overrides, key)) return { error: null, ...normal };
    if (overrides[key] instanceof Error) throw overrides[key];
    return overrides[key];
  }
  const db = {
    from(table) {
      let key = table;
      return {
        select(column) { key = table + "." + column.split(",")[0]; return this; },
        eq() { return this; },
        maybeSingle() {
          if (table === "players") return answer(key, { data: { id: player, banned: false, verified: live } });
          if (table === "club_members") return answer(key, { data: { club_id: club } });
          return answer(key, { data: { goal_kind: "wins", goal_target: 10 } });
        },
        then(resolve) { resolve(answer(key, table === "club_members" ? { count: 8 } : { data: [] })); },
        not() { return answer(key, { count: 1 }); },
        upsert(row, options) {
          assert.equal(table, "match_reports");
          assert.deepEqual(options, { onConflict: "player_id,submission_hash", ignoreDuplicates: true });
          state.reports ??= new Map();
          const result = answer("journal", {});
          if (result.error === null && !state.reports.has(row.submission_hash))
            state.reports.set(row.submission_hash, row);
          return result;
        },
        insert(row) { state.logo = row.logo; return answer("insert", {}); },
      };
    },
    rpc(name, args) {
      if (name === "live_pulse") {
        state.pulse = args;
        return answer(name, { data: true });
      }
      if (name === "journal_best" || name === "record_upsert_best") {
        if (name === "journal_best") assert.ok(state.reports.has(args.p_submission_hash));
        const improved = args.p_score > state.best;
        if (improved) { state.best = args.p_score; state.improvements++; }
        return answer(name, { data: { improved, best: state.best } });
      }
      assert.equal(name, "club_contribute_once");
      state.last = args;
      const accepted = !receipts.has(args.p_submission_hash);
      receipts.add(args.p_submission_hash);
      if (accepted) state.progress += args.p_amount;
      return answer(name, { data: { accepted, closed: accepted && closes } });
    },
  };
  let serve;
  const bindings = {
    guardStage,
    Deno: { env: { get: key => key === "ALLOW_UNVERIFIED" || (journal && key === "MATCH_JOURNAL") ||
      (live && ["STEAM_WEB_API_KEY","STEAM_APP_ID","LIVE_SEATS"].includes(key)) ? "1" : undefined },
      serve: fn => { serve = fn; } },
    fetch: async () => Response.json({response:{params:{result:"OK",steamid:"123456"}}}),
    createClient: () => db, console: { warn: line => warnings.push(line) },
    readBoundedBody, RequestTooLargeError, validateReplayReport, recordScope, replayFingerprint,
    magnateReportFingerprint, upsertPersonalBest, creditClubGameOnce,
  };
  Function(...Object.keys(bindings), handler)(...Object.values(bindings));
  state.post = async (body = magnate) => {
    const res = await serve(new Request("https://example.invalid/social", { method: "POST",
      body: JSON.stringify({ platform: "steam", claimedId: "123456", ...body }) }));
    return { status: res.status, body: await res.json() };
  };
  return state;
}

const retry = { status: 503, body: { error: "storage temporarily unavailable" } };
const missingGoal = { "club_weeks.goal_kind": { data: null, error: null } };
for (const [step, value] of [
  ["players.id", failure], ["players.id", new Error(error.message)],
  ["club_members.club_id", failure], ["club_members.club_id", {}],
  ["club_members.club_id", { data: null }], ["club_weeks.goal_kind", { data: null }],
  ["club_members.club_id", { data: { club_id: " " }, error: null }],
  ["club_weeks.goal_kind", failure], ["club_weeks.goal_kind", new Error(error.message)],
  ["club_weeks.goal_kind", { data: { goal_kind: "unknown", goal_target: 1 }, error: null }],
  ["club_weeks.goal_kind", { data: { goal_kind: "orders", goal_target: 0 }, error: null }],
  ["club_members.player_id", { count: 8, error }], ["club_members.player_id", { count: null, error: null }],
  ["club_members.player_id", { count: 0, error: null }], ["club_members.player_id", { count: 1.5, error: null }],
  ["record_upsert_best", failure], ["record_upsert_best", { data: { improved: true, best: 91 } }],
  ["club_contribute_once", failure], ["club_contribute_once", { data: { accepted: false, closed: true } }],
]) {
  test("no acknowledgement on " + step + " " + (value instanceof Error ? "exception" : JSON.stringify(value)), async () => {
    const f = fixture({ ...(step === "club_members.player_id" ? missingGoal : {}), [step]: value });
    assert.deepEqual(await f.post(coop()), retry);
    if (step !== "club_contribute_once") assert.equal(f.receipts.size, 0);
  });
}

test("missing profile, banned profile and invalid submission stay distinct from storage failures", async () => {
  assert.equal((await fixture({ "players.id": { data: null, error: null } }).post()).status, 404);
  assert.equal((await fixture({ "players.id": { data: { id: player, banned: true }, error: null } }).post()).status, 403);
  const f = fixture();
  assert.equal((await f.post({ ...magnate, runId: "" })).status, 400);
  assert.equal((await f.post({ ...coop(), replay: "invalid" })).status, 400);
  assert.deepEqual(f.calls, ["players.id", "players.id"]);
});

test("non-member gets personal record only", async () => {
  const f = fixture({ "club_members.club_id": { data: null, error: null } });
  assert.deepEqual(await f.post(coop()), { status: 200, body: { improved: true, best: 90, club: null } });
  assert.deepEqual(f.calls, ["players.id", "record_upsert_best", "club_members.club_id"]);
});

test("past week and non-normal co-op skip unavailable club tables", async () => {
  for (const body of [coop(1), coop(2), { ...coop(), skipClub: true }, { ...magnate, skipClub: true }]) {
    const f = fixture({ "club_members.club_id": failure });
    const result = await f.post(body);
    assert.equal(result.status, 200);
    assert.equal(result.body.club, null);
    assert.equal(result.body.best, body.mode === "coop" ? 90 : 1000);
    assert.equal(f.calls.some(key => key.startsWith("club")), false);
  }
});

test("new weekly target uses actual member count", async () => {
  const f = fixture(missingGoal);
  assert.equal((await f.post()).status, 200);
  assert.equal(f.last.p_target, { roads: 250, contracts: 5, orders: 3, wins: 2, cargo: 15 }[f.last.p_kind] * 8);
});

test("failure after saving the record allows exactly one subsequent club credit", async () => {
  const fault = { "club_members.club_id": failure };
  const f = fixture(fault);
  const body = coop();
  assert.deepEqual(await f.post(body), retry);
  delete fault["club_members.club_id"];
  const second = await f.post(body);
  assert.deepEqual(second.body, { improved: false, best: 90, club: { kind: "wins", amount: 1, closed: false, logo: null } });
  assert.equal(f.improvements, 1);
  assert.equal(f.progress, 1);
});

for (const body of [coop(), magnate]) {
  test(body.mode + " retry after commit and lost response does not double credit", async () => {
    const fault = { club_contribute_once: new Error(error.message) };
    const f = fixture(fault);
    assert.deepEqual(await f.post(body), retry);
    delete fault.club_contribute_once;
    const second = await f.post(body);
    assert.equal(second.status, 200);
    assert.deepEqual(second.body.club, { kind: "wins", amount: 0, closed: false, logo: null });
    assert.equal(f.progress, 1);
    assert.equal(f.receipts.size, 1);
    assert.equal(f.last.p_player, player);
    assert.equal(f.last.p_club, club);
  });
}

test("announce only a stored logo and never grant twice", async () => {
  const f = fixture({}, true);
  const first = await f.post();
  assert.equal(first.status, 200);
  assert.ok(f.logo);
  assert.equal(first.body.club.logo, f.logo);
  assert.equal((await f.post()).body.club.closed, false);
  assert.equal(f.calls.filter(key => key === "insert").length, 1);
});

for (const step of ["club_logos.logo", "club_weeks.week", "insert"]) {
  test("post-commit " + step + " failure confirms the goal without promising a logo", async () => {
    const f = fixture({ [step]: failure }, true);
    assert.deepEqual((await f.post()).body.club, { kind: "wins", amount: 1, closed: true, logo: null });
    assert.equal(f.warnings.length, 1);
    assert.ok(!f.warnings[0].includes(error.message));
  });
}

test("journal records personal-only and Magnate submissions once without tickets or replay blobs", async () => {
  const state = fixture({}, false, true);
  for (const body of [magnate, coop(1)]) {
    assert.equal((await state.post(body)).status, 200);
    assert.equal((await state.post(body)).status, 200);
  }
  assert.equal(state.reports.size, 2);
  const [first, second] = state.reports.values();
  assert.equal(first.score, 1000);
  assert.equal(first.seats, null);
  assert.equal(second.mode, "coop");
  assert.equal(second.score, 90);
  assert.equal(second.seats, 2);
  for (const row of state.reports.values()) {
    assert.equal(row.player_id, player);
    assert.match(row.submission_hash, /^[0-9a-f]{64}$/);
    assert.deepEqual(Object.keys(row).sort(), ["game_version","map_name","map_path","mode",
      "player_id","score","seats","submission_hash","won"]);
  }
});

test("rejected submissions produce no journal entry and journal storage failures are retryable", async () => {
  const state = fixture({ journal: failure }, false, true);
  assert.equal((await state.post({ ...magnate, runId: "" })).status, 400);
  assert.equal(state.calls.includes("journal"), false);
  assert.deepEqual(await state.post(coop()), retry);
  assert.equal(state.improvements, 0);
  assert.equal(state.progress, 0);
  const legacy = fixture();
  assert.equal((await legacy.post()).status, 200);
  assert.equal(legacy.calls.includes("journal"), false);
});

const pulse = { action: "live_seat", ticket:"fake", match:"a".repeat(32), connection:"b".repeat(32),
  sequence:1, mode:"coop", mapName:"Moscow", seats:3, seat:1, commands:12, host:false, leaving:false };

test("live pulse is optional, requires verified identity and only transmits seat metadata", async () => {
  assert.equal((await fixture().post(pulse)).status,404);
  const state=fixture({},false,false,true);
  assert.equal((await state.post({...pulse,claimedId:"654321"})).status,403);
  assert.equal((await state.post({...pulse,ticket:""})).status,401);
  assert.equal(state.pulse,undefined);
  assert.deepEqual(await state.post({...pulse,profile:{},reconnectKey:"private"}),{status:200,body:{accepted:true}});
  assert.deepEqual(state.pulse,{p_player:player,p_match:pulse.match,p_connection:pulse.connection,
    p_sequence:1,p_mode:"coop",p_map:"Moscow",p_seats:3,p_seat:1,p_commands:12,p_host:false,p_leaving:false});
  assert.equal(state.improvements,0);
  assert.equal(state.progress,0);
});

test("invalid seats fail before writes and storage details stay private", async () => {
  const state=fixture({live_pulse:failure},false,false,true);
  for(const field of [{seat:3},{seat:-1},{seats:9},{commands:1.5},{host:0},{leaving:null},{match:"bad"},
    {connection:"0".repeat(32)},{sequence:0},{mode:"magnate"},{mapName:" "},{mapName:"x".repeat(65)}])
    assert.equal((await state.post({...pulse,...field})).status,400);
  assert.equal(state.pulse,undefined);
  assert.deepEqual(await state.post(pulse),retry);
  const stale=fixture({live_pulse:{error:null,data:false}},false,false,true);
  assert.deepEqual(await stale.post({...pulse,leaving:true}),{status:200,body:{accepted:false}});
});

test("journal pins a replay to the validated report before any club contribution", async () => {
  const state = fixture({journal_best:failure},false,true);
  assert.deepEqual(await state.post(coop()),retry);
  assert.equal(state.progress,0);
  assert.ok(state.calls.indexOf("journal_best") > state.calls.indexOf("journal"));
  assert.equal(state.calls.includes("record_upsert_best"),false);
  const legacy = fixture();
  assert.equal((await legacy.post(coop())).status,200);
  assert.equal(legacy.calls.includes("journal_best"),false);
});
