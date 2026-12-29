import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { recordScope, recordMetadata, recordPaths } from "./record-rules.mjs";

const mapPath = "CityHighways/Maps/moscow";
const replay = (Scenario, CoopDifficulty, mode = "coop", path = mapPath) =>
  ({ mode, mapPath: path, start: { config: { Scenario, CoopDifficulty } } });

const setup = readFileSync(new URL("../../../../Assets/CityHighways/Presentation/GameSetup.cs", import.meta.url), "utf8");
const selectable = Array.from(setup.matchAll(/new MapChoice \{ Path = "([^"]+)"/g), m => m[1]);
const retired = Array.from(setup.matchAll(/const string Retired\w+ = "([^"]+)"/g), m => m[1]);
const pathsFor = (...names) => names.map(name => "CityHighways/Maps/" + name);

test("each selectable map has 18 coop and 6 classic record groups", () => {
  assert.deepEqual([...selectable].sort(), pathsFor("amsterdam", "chongqing", "moscow"));
  assertRecordGroups(selectable);
});

test("Paris and Berlin retain replay records but cannot be selected for new matches", () => {
  assert.deepEqual([...retired].sort(), pathsFor("berlin", "paris"));
  for (const city of retired) {
    assert.ok(!selectable.includes(city));
    for (const mode of ["classic", "coop"]) {
      // Unscoped legacy rows use the original map without acquiring default rules.
      assert.deepEqual(recordMetadata(mode, city), { mapPath: city, ruleCode: 0 });
      assert.equal(recordPaths(city, mode)[0], city);
    }
  }
  assertRecordGroups(retired);
});

test("current and archived bests never share a storage key", () => {
  assertRecordGroups([...selectable, ...retired]);
});

function assertRecordGroups(cities) {
  const keys = new Set();
  for (const city of cities) for (const mode of ["classic", "coop"]) {
    const paths = recordPaths(city, mode);
    assert.equal(paths.length, mode === "coop" ? 19 : 7);
    for (let scenario = 0; scenario < 6; scenario++) for (let tier = 0; tier < 3; tier++) {
      const row = recordScope(replay(scenario, tier, mode, city));
      assert.ok(paths.includes(row.path));
      assert.ok(row.path.length <= 200);
      assert.deepEqual(recordMetadata(mode, row.path), {
        mapPath: city, ruleCode: 1 + scenario * 3 + (mode === "coop" ? tier : 0),
      });
      keys.add(mode + ":" + row.path);
    }
  }
  assert.equal(keys.size, cities.length * (18 + 6));
}

test("unknown maps, training games and malformed rules cannot claim a scoped best", () => {
  for (const path of ["CityHighways/Maps/tutorial", "CityHighways/Maps/coop_training", "rules1:1:" + mapPath, "Maps/custom"])
    assert.throws(() => recordScope(replay(0, 0, "classic", path)));
  for (const value of [-1, 1.5, 6, undefined, "1", null])
    assert.throws(() => recordScope(replay(value, 0)));
  for (const value of [-1, 3, undefined, null, "2"])
    assert.throws(() => recordScope(replay(0, value)));
  assert.throws(() => recordScope({ mode: "coop", mapPath }));
});

test("old records and incompatible keys remain unclassified", () => {
  for (const path of [mapPath, "rules1:2:" + mapPath, "rules1:01:" + mapPath, "rules1:19:" + mapPath])
    assert.deepEqual(recordMetadata("classic", path), { mapPath: path, ruleCode: 0 });
});

test("scope uses the replay config, not translated titles or request metadata", () => {
  const value = { ...replay(1, 2), scenario: "Standard", ruleCode: 1 };
  const { path, tier } = recordScope(value);
  assert.equal(tier, 2);
  assert.equal(recordMetadata("coop", path).ruleCode, 6);
  assert.equal(value.mapPath, mapPath);
});

test("real compressed report keeps tiers separate and skips non-normal weekly credit", async () => {
  const { stripTypeScriptTypes } = await import("node:module");
  const { gzipSync } = await import("node:zlib");
  const { validateReplayReport } = await import("./report-validator.mjs");
  const { replayFingerprint } = await import("./report-fingerprint.mjs");
  const { upsertPersonalBest } = await import("./report-persistence.mjs");
  const source = readFileSync(new URL("./index.ts", import.meta.url), "utf8");
  const handler = stripTypeScriptTypes(source.slice(source.indexOf("async function report("),
    source.indexOf("async function friends(")));
  const report = Function("str", "recordScope", "validateReplayReport", "replayFingerprint",
    "upsertPersonalBest", handler + "\nreturn report;")(
    (v, max) => (v ?? "").slice(0, max), recordScope, validateReplayReport, replayFingerprint, upsertPersonalBest);
  const keys = new Set();
  const db = {
    from(table) {
      assert.equal(table, "club_members");
      return { select() { return this; }, eq() { return this; },
        maybeSingle: () => ({ data: { club_id: "club" } }) };
    },
    rpc(name, args) {
      assert.equal(name, "record_upsert_best");
      keys.add(args.p_map_path);
      return { data: { improved: true, best: args.p_score } };
    },
  };
  for (const tier of [1, 2, 1]) {
    const game = { ...replay(1, tier), version: 1, id: "coop-123", map: "Moscow", author: "A", authorSeat: 0,
      authorScore: 90, won: true, turns: 1, players: ["A", "B"], scores: [90, 30],
      humans: [true, false], history: [{ kind: "pass", player: 0 }] };
    game.start.seed = 7;
    game.start.players = game.players;
    game.start.characters = [0, 0];
    Object.assign(game.start.config, { Cooperative: true, MinPlayers: 2, MaxPlayers: 5 });
    const body = {
      mode: "coop", mapPath, mapName: game.map, score: 90, seed: 7, seats: 2, won: true,
      stats: { roadPieces: 0, contracts: 0, coopOrders: 1, won: true },
      replay: gzipSync(JSON.stringify(game)).toString("base64"),
    };
    const inconsistent = structuredClone(game);
    inconsistent.start.config.Cooperative = false;
    const forbiddenDb = new Proxy({}, { get() { assert.fail("invalid report reached the database"); } });
    await assert.rejects(report(forbiddenDb, "steam:123456", { ...body,
      replay: gzipSync(JSON.stringify(inconsistent)).toString("base64") }), /starting rules/);
    await assert.rejects(report(forbiddenDb, "steam:123456", { ...body,
      stats: { ...body.stats, delivered: 1 } }), /stats.delivered/);
    const result = await report(db, "steam:123456", body);
    assert.equal(result.club, null);
  }
  assert.equal(keys.size, 2);
});
