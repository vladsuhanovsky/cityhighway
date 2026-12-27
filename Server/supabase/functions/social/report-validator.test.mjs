import test from "node:test";
import assert from "node:assert/strict";
import { gzipSync } from "node:zlib";
import {
  MAX_REPLAY_BASE64,
  MAX_REPLAY_JSON_BYTES,
  MAX_REPLAY_ACTIONS,
  validateRecordFields,
  unpackReplay,
  validateReplayReport,
} from "./report-validator.mjs";

const baseReplay = () => ({
  version: 1,
  id: "20261124-100000-1234",
  date: "2026-11-24 10:00",
  mode: "classic",
  map: "Москва",
  mapPath: "CityHighways/Maps/Moscow",
  author: "Human",
  authorSeat: 0,
  authorScore: 120,
  won: true,
  turns: 5,
  players: ["Human", "Bot"],
  scores: [120, 50],
  humans: [true, false],
  start: { seed: -17, players: ["Human", "Bot"], characters: [0, 6],
    config: { Cooperative: false, MinPlayers: 2, MaxPlayers: 5, Scenario: 0, CoopDifficulty: 0 } },
  history: [{ kind: "draw_deck", player: 0 }],
});

const pack = (replay) => gzipSync(Buffer.from(JSON.stringify(replay), "utf8")).toString("base64");
const request = (replay = baseReplay()) => ({
  action: "report",
  mode: replay.mode,
  mapPath: replay.mapPath,
  mapName: replay.map,
  score: replay.authorScore,
  won: replay.won,
  seats: replay.players.length,
  seed: replay.start.seed,
  replay: pack(replay),
  stats: { roadPieces: 12, contracts: 2, coopOrders: 0, won: replay.won },
});
const reject = (body, part) => assert.rejects(() => validateReplayReport(body),
  (error) => error.message.includes(part));

test("accepts valid serialized Classic replay", async () => {
  const incoming = request();
  const result = await validateReplayReport(incoming);
  assert.equal(result.score, 120);
  assert.equal(result.mode, "classic");
  assert.equal(result.replay.history.length, 1);
});

test("accepts valid cooperative replay with Cyrillic map name", async () => {
  const replay = baseReplay();
  replay.mode = "coop";
  replay.start.config.Cooperative = true;
  replay.map = "Амстердам";
  replay.won = false;
  replay.authorScore = -15;
  replay.scores[0] = -15;
  const result = await validateReplayReport(request(replay));
  assert.equal(result.replay.mode, "coop");
  assert.equal(result.replay.authorScore, -15);
});

test("rejects client score not matching replay author score", async () => {
  const incoming = request();
  incoming.score = 1000;
  await reject(incoming, "replay score/outcome");
});

test("rejects client outcome not matching replay", async () => {
  const incoming = request();
  incoming.won = false;
  // The club report agrees with the claimed outcome, so this test
  // reaches the separate replay-vs-request consistency guard.
  incoming.stats.won = false;
  await reject(incoming, "replay score/outcome");
});

test("rejects forged total within replay score array", async () => {
  const replay = baseReplay();
  replay.scores[0] = 999;
  await reject(request(replay), "author is not a human");
});

test("rejects replay from a different map", async () => {
  const incoming = request();
  incoming.mapPath = "CityHighways/Maps/Amsterdam";
  await reject(incoming, "replay map/mode");
});

test("rejects mismatched map display names", async () => {
  const incoming = request();
  incoming.mapName = "Другая карта";
  await reject(incoming, "replay map/mode");
});

test("rejects mismatched Classic/cooperative mode", async () => {
  const incoming = request();
  incoming.mode = "coop";
  await reject(incoming, "replay map/mode");
});

test("rejects altered seed", async () => {
  const incoming = request();
  incoming.seed += 1;
  await reject(incoming, "initial seed");
});

test("rejects author seat outside array", async () => {
  const replay = baseReplay();
  replay.authorSeat = 5;
  await reject(request(replay), "author seat");
});

test("rejects a bot posing as the reporting player", async () => {
  const replay = baseReplay();
  replay.humans[0] = false;
  await reject(request(replay), "author is not a human");
});

test("rejects inconsistent player array sizes", async () => {
  const replay = baseReplay();
  replay.humans.pop();
  await reject(request(replay), "player arrays");
});

test("rejects unsupported replay format version", async () => {
  const replay = baseReplay();
  replay.version = 2;
  await reject(request(replay), "replay version");
});

test("rejects missing game start metadata", async () => {
  const replay = baseReplay();
  const incoming = request(replay);
  replay.start = null;
  incoming.replay = pack(replay);
  await reject(incoming, "initial seed");
});

test("rejects unknown command kinds and invalid actor indices", async () => {
  const replay = baseReplay();
  replay.history = [{ kind: "teleport_score", player: 0 }];
  await reject(request(replay), "action history");
  replay.history = [{ kind: "draw_deck", player: 99 }];
  await reject(request(replay), "action history");
  replay.history = [{ kind: "draw_deck", player: "0" }];
  await reject(request(replay), "action history");
});

test("accepts all supported serialized game-command kinds", async () => {
  const replay = baseReplay();
  const kinds = [
    "keep_initial", "choose_character", "draw_face_up", "draw_deck", "build", "build_free",
    "draw_contracts", "keep_contracts", "pass", "draw_luck",
    "choose_luck", "upgrade", "propose_trade", "respond_trade",
    "influence", "bid", "bribe", "accuse"
  ];
  replay.start.characters[0] = -1;
  replay.history = kinds.map((kind) => ({ kind, player: 0, option: 3 }));
  const result = await validateReplayReport(request(replay));
  assert.equal(result.replay.history.length, kinds.length);
});

test("rejects absent and malformed command history", async () => {
  const replay = baseReplay();
  replay.history = [];
  await reject(request(replay), "action history");
  replay.history = [null];
  await reject(request(replay), "action history");
});

test("rejects absurd action history length", async () => {
  const replay = baseReplay();
  replay.history = Array.from({ length: MAX_REPLAY_ACTIONS + 1 }, () => ({}));
  await reject(request(replay), "action history");
});

test("rejects score and seat clamping instead of silently changing results", async () => {
  for (const value of [1001, -101, 12.5, "120", null, NaN]) {
    const incoming = request();
    incoming.score = value;
    await reject(incoming, "score");
  }
  for (const value of [0, 9, "2", 1.5]) {
    const incoming = request();
    incoming.seats = value;
    await reject(incoming, "seats");
  }
});

test("rejects negative or fractional club progress before contribution", async () => {
  for (const key of ["roadPieces", "contracts", "coopOrders"]) {
    for (const amount of [-1, 1.5, "12", 10001]) {
      const incoming = request();
      incoming.stats[key] = amount;
      await reject(incoming, "stats." + key);
    }
  }
});

test("rejects a club victory flag inconsistent with the game report", async () => {
  const incoming = request();
  incoming.stats.won = false;
  await reject(incoming, "stats.won");
});

test("rejects missing or non-object club statistics", async () => {
  for (const value of [null, [], "stats", 1, undefined]) {
    const incoming = request();
    incoming.stats = value;
    await reject(incoming, "stats");
  }
});

test("rejects malformed modes, identifiers and outcomes", async () => {
  for (const value of ["magnate", "spectator", "", null]) {
    const incoming = request();
    incoming.mode = value;
    await reject(incoming, "mode");
  }
  const incoming = request();
  incoming.mapPath = "bad\npath";
  await reject(incoming, "mapPath");
  const badOutcome = request();
  badOutcome.won = "true";
  await reject(badOutcome, "won");
});

test("rejects bad base64 instead of treating it as an empty replay", async () => {
  for (const value of ["", "*".repeat(8), "AA==junk", "abc", "Y Q=="]) {
    const incoming = request();
    incoming.replay = value;
    await reject(incoming, value === "" ? "replay size" : "base64");
  }
});

test("rejects valid base64 containing non-gzip bytes", async () => {
  const incoming = request();
  incoming.replay = Buffer.from("not a gzip", "utf8").toString("base64");
  await reject(incoming, "gzip or JSON");
});

test("rejects a decompression bomb within the compressed upload cap", async () => {
  const compressed = gzipSync(Buffer.from("x".repeat(MAX_REPLAY_JSON_BYTES + 4096)));
  assert.ok(compressed.toString("base64").length < MAX_REPLAY_BASE64);
  await assert.rejects(() => unpackReplay(compressed.toString("base64")),
    /decompressed size/);
});

test("rejects compressed payload exceeding upload size", async () => {
  const incoming = request();
  incoming.replay = "A".repeat(MAX_REPLAY_BASE64 + 1);
  await reject(incoming, "replay size");
});

test("handles invalid encoded UTF-8 without crashing edge runtime", async () => {
  const incoming = request();
  incoming.replay = gzipSync(Uint8Array.from([0xff, 0xfe, 0xff])).toString("base64");
  await reject(incoming, "gzip or JSON");
});

test("metadata-only checks do not implicitly verify gameplay score", async () => {
  const replay = baseReplay();
  replay.authorScore = 900;
  replay.scores[0] = 900;
  const accepted = await validateReplayReport(request(replay));
  assert.equal(accepted.score, 900);
  // This is intentionally accepted: replay engine verification remains
  // a separate Stage 3 requirement. Matching client fields are not proof.
});

test("validates request fields without needing decompression", () => {
  const incoming = request();
  assert.equal(validateRecordFields(incoming), incoming);
  incoming.seed = "17";
  assert.throws(() => validateRecordFields(incoming), /seed/);
});

test("rejects reports Unity cannot reopen by id", async () => {
  for (const id of ["", "index", "CoM1", "nul", "x/y", "-x", "x".repeat(81), 9, null])
    await reject(request({ ...baseReplay(), id }), "replay id");
  await validateReplayReport(request({ ...baseReplay(), id: "A" + "_".repeat(79) }));
});

test("players, author and roles must describe the same table", async () => {
  for (const players of [[], null, ["Bot", "Human"], ["Human", "Bot", "C"]]) {
    const replay = baseReplay();
    replay.start.players = players;
    await reject(request(replay), "starting players");
  }
  for (const name of [" ", "X\nY"]) {
    const replay = baseReplay();
    replay.players[1] = replay.start.players[1] = name;
    await reject(request(replay), "starting players");
  }
  await reject(request({ ...baseReplay(), author: "Bot" }), "author name");
  for (const characters of [null, [], [1], [1, 2, 3], [0, 7], [0, -2], ["2", 0], [1.5, 6]]) {
    const replay = baseReplay();
    replay.start.characters = characters;
    await reject(request(replay), "starting characters");
  }
});

test("mode, seats and scenario must be compatible with official rules", async () => {
  for (const seats of [1, 6, 8]) await reject({ ...request(), seats }, "seats");
  for (const patch of [{ Cooperative: 0 }, { Cooperative: true }, { MinPlayers: 1 },
    { MaxPlayers: 8 }, { Scenario: 6 }, { Scenario: -1 }, { Scenario: "1" }]) {
    const replay = baseReplay();
    Object.assign(replay.start.config, patch);
    await reject(request(replay), "starting rules");
  }
  const coop = baseReplay();
  coop.mode = "coop";
  Object.assign(coop.start.config, { Cooperative: true, CoopDifficulty: 3 });
  await reject(request(coop), "starting rules");
});

test("classic scores constrain only unambiguous outcomes", async () => {
  const replay = baseReplay();
  replay.scores[1] = 121;
  await reject(request(replay), "classic winner");
  replay.scores[1] = 120;
  await validateReplayReport(request(replay));
  replay.won = false;
  await validateReplayReport(request(replay));
  replay.scores[1] = 119;
  await reject(request(replay), "classic winner");
  replay.mode = "coop";
  replay.start.config.Cooperative = true;
  await validateReplayReport(request(replay));
});

test("a replay cannot report cargo or credit co-op orders in classic", async () => {
  for (const key of ["delivered", "coopOrders"]) for (const amount of [1, "0", null]) {
    const body = request();
    body.stats[key] = amount;
    await reject(body, "stats." + key);
  }
  const body = request();
  body.stats.delivered = 0;
  await validateReplayReport(body);
});

test("setup actions cannot repeat, replace a match or follow normal moves", async () => {
  const initial = { kind: "keep_initial", player: 0 };
  const draft = { kind: "choose_character", player: 0, option: 3 };
  const pass = { kind: "pass", player: 0 };
  const replay = baseReplay();
  for (const history of [[pass, initial], [initial, initial, pass]])
    await reject(request({ ...replay, history }), "setup order");
  await reject(request({ ...replay, history: [initial] }), "setup only");
  await reject(request({ ...replay, history: [draft, pass] }), "character choice");
  await reject(request({ ...replay, history: [{ ...pass, player: -1 }] }), "action history");
  await reject(request({ ...replay, turns: 0 }), "turn count");
  replay.start.characters[0] = -1;
  await reject(request({ ...replay, history: [initial, pass] }), "missing character choice");
  await validateReplayReport(request({ ...replay, history: [draft, initial, pass] }));
});
