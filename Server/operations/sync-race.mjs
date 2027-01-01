// Disposable restore of smoke.sql only. No Supabase credentials or real accounts.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { setTimeout as pause } from "node:timers/promises";

const host = process.env.PGHOST || "";
assert.ok(host === "127.0.0.1" || host.startsWith("/"), "local cluster required");
assert.equal(process.env.PGDATABASE, "sync_race");
const flags = ["-X", "-w", "-qAt", "-v", "ON_ERROR_STOP=1"];
const sql = statement => execFileSync("psql", [...flags, "-c", statement], {
  encoding: "utf8", timeout: 8000
}).trim();
assert.equal(sql("select current_database()"), "sync_race");
assert.equal(sql("select count(*) from public.operation_log where request_id='44444444-4444-4444-8444-444444444444' and reason='internal only'"), "1");
const a = "a".repeat(32), b = "b".repeat(32);
const player = "steam:111111";
sql(`update public.players set verified=true,
  profile='{"steamId":"111111","cloudRevision":"${a}","pendingCloudRevision":"","appliedActions":[81001]}'
  where id='${player}';
  insert into public.admin_actions(id,player_id,kind,amount) overriding system value
  values(81001,'${player}','grant_influence',5)`);

function session(name) {
  const proc = spawn("psql", flags, {
    env: { ...process.env, PGAPPNAME: name }, stdio: ["pipe", "pipe", "inherit"], windowsHide: true
  });
  const done = once(proc, "close");
  let output = "";
  proc.stdout.setEncoding("utf8").on("data", chunk => { output += chunk; });
  proc.stdin.on("error", () => {}); // The exit code reports an early psql failure.
  proc.stdin.write("set statement_timeout='20s';\n");
  return { proc, done, read: () => output.trim() };
}

async function until(test, message) {
  const end = Date.now() + 10000;
  while (!test()) {
    if (Date.now() > end) throw Error(message);
    await pause(50);
  }
}

async function race(commit) {
  const writer = session("fixture_device_b");
  const reader = session("fixture_device_a");
  try {
    writer.proc.stdin.write(`begin;
      update public.players set profile=jsonb_set(profile,'{cloudRevision}',to_jsonb('${b}'::text))
        where id='${player}';
      select 'locked';\n`);
    await until(() => writer.read() === "locked", "B did not lock the profile");
    reader.proc.stdin.end(`set role service_role;
      select public.finish_player_sync('${player}','${a}',array[81001]);\n`);
    // Observe the actual lock wait rather than assuming a particular machine speed.
    await until(() => sql(`select exists(select from pg_stat_activity r, pg_stat_activity w
      where r.application_name='fixture_device_a' and w.application_name='fixture_device_b'
      and w.pid=any(pg_blocking_pids(r.pid)))`) === "t", "A did not wait for B");
    writer.proc.stdin.end(commit ? "commit;\n" : "rollback;\n");
    const [[w], [r]] = await Promise.all([writer.done, reader.done]);
    assert.equal(w, 0);
    assert.equal(r, 0);
    const result = JSON.parse(reader.read());
    if (commit) assert.deepEqual(result, { stale: true });
    else {
      assert.deepEqual(result.acknowledged, [81001]);
      assert.equal(result.stale, false);
    }
    assert.equal(sql("select applied_at is null from public.admin_actions where id=81001"), commit ? "t" : "f");
  } finally {
    for (const { proc } of [reader, writer]) if (proc.exitCode === null) proc.kill();
  }
}

await race(true);
sql(`update public.players set profile=jsonb_set(profile,'{cloudRevision}',to_jsonb('${a}'::text))
    where id='${player}'`);
await race(false);
console.log("two-device lock, commit and rollback passed");

async function guestRace(commit, base) {
  const guest = "c".repeat(32);
  const writer = session("fixture_guest_b"), reader = session("fixture_guest_a");
  const save = (revision, wallet) => `select public.commit_guest_snapshot(
    '${guest}', 'Pilot', ${wallet},4,3,'next','${base}','${revision}');\n`;
  try {
    writer.proc.stdin.write("set role service_role; begin; " + save(b,30));
    await until(()=>writer.read().includes("saved"),"guest B did not lock row");
    reader.proc.stdin.end("set role service_role; " + save(commit ? '4'.repeat(32) : a,10));
    await until(()=>sql(`select exists(select from pg_stat_activity r, pg_stat_activity w
      where r.application_name='fixture_guest_a' and w.application_name='fixture_guest_b'
      and w.pid=any(pg_blocking_pids(r.pid)))`) === "t","guest A did not wait for B");
    writer.proc.stdin.end(commit ? "commit;\n" : "rollback;\n");
    const [[w],[r]] = await Promise.all([writer.done, reader.done]);
    assert.equal(w,0);
    assert.equal(r,0);
    assert.deepEqual(JSON.parse(reader.read()),commit ? {result:"conflict",revision:b} : {result:"saved",revision:a});
    assert.equal(sql(`select wallet from public.players where id='guest:${guest}'`),commit ? "30" : "10");
  } finally {
    for(const {proc} of [reader,writer]) if(proc.exitCode===null) proc.kill();
  }
}
await guestRace(false,"2".repeat(32));
await guestRace(true,a);
console.log("guest revision lock, commit and rollback passed");

// Neither comparison nor a stale confirmation should disturb the winner of the race.
const guestId = "c".repeat(32);
const review = () => JSON.parse(sql(`set role service_role;
  select public.review_guest_snapshot('${guestId}')`));
const confirm = (base, revision, wallet) => JSON.parse(sql(`set role service_role;
  select public.commit_guest_snapshot('${guestId}','Pilot',${wallet},4,3,'next','${base}','${revision}')`));
const before = () => sql(`select row(guest_updates,updated_at,last_seen) from public.players
  where id='guest:${guestId}'`);
const stamp = before();
const reviewed = review();
assert.deepEqual(reviewed,{result:"review",revision:b,name:"Pilot",wallet:30,games:4,wins:3});
assert.equal(before(),stamp);
const newer = "5".repeat(32), replacement = "6".repeat(32);
assert.deepEqual(confirm(b,newer,40),{result:"saved",revision:newer});
const changed = before();
assert.deepEqual(confirm(reviewed.revision,replacement,20),{result:"conflict",revision:newer});
assert.equal(before(),changed);
const latest = review();
assert.equal(latest.wallet,40);
assert.deepEqual(confirm(latest.revision,replacement,20),{result:"saved",revision:replacement});
assert.equal(review().wallet,20);
console.log("guest read, concurrent change and confirmed replacement passed");

const {testGuestFlow} = await import("./guest-integration.mjs");
await testGuestFlow(sql);
