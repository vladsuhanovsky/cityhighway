// CI only. Create disposable databases and restore only the smoke.sql fixture.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import Drill from "./drill.js";
import { mkdtempSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { basename, dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const dir = fileURLToPath(new URL(".", import.meta.url));
const host = process.env.PGHOST || "";
assert.ok(host === "127.0.0.1" || host.startsWith("/"), "local cluster required");
const scratch = mkdtempSync(join(tmpdir(),"cityhighways-drill-"));
function run(cmd, args, expected = 0) {
  const result = spawnSync(cmd, args, { encoding:"utf8", windowsHide:true, timeout:30000 });
  if (result.error) throw result.error;
  assert.equal(result.status, expected, cmd + " " + result.stderr.slice(-800));
  return result.stdout.trim();
}
function db(name, args, status) {
  return run("psql", ["-X","-w","-qAt","-v","ON_ERROR_STOP=1","-d",name,...args],status);
}
const sql = (name, statement) => db(name, ["-c",statement]);
const file = (name, script, args=[], status) => db(name, [...args,"-f",join(dir,script+".sql")],status);
const snapshot = (name, label) => {
  const out = join(scratch,label+".json");
  file(name,"transfer",["-o",out]);
  return out;
};
const compare = (mode, left, right, status) =>
  run(process.execPath,[join(dir,"transfer.js"),"--"+mode,left,right],status);
const pause = name => file(name,"pause",["-v","expected_database="+name]);
const resume = (name,id,status) =>
  file(name,"resume",["-v","expected_database="+name,"-v","pause_id="+id],status);
const restore = (name, dump) => {
  run("createdb",["-w",name]);
  run("pg_restore",["-w","--exit-on-error","--single-transaction","-d",name,dump]);
  file(name,"preflight");
  assert.equal(sql(name,"select guest_updates from public.players where id='guest:'||repeat('c',32)"),"2");
  assert.equal(sql(name,"select count(*) from public.players where platform='guest' and not verified"),"2");
};
function backup(name) {
  const dump=join(scratch,name+".dump");
  run("pg_dump",["-w","-Fc","-d",name,"--exclude-table-data=private.live_seats","-f",dump]);
  return dump;
}

const stage = "a".repeat(32), other = "b".repeat(32);
const bind = (name, id, previous = "none", expected = name, status = 0) =>
  file(name,"bind-stage",["-v","expected_database="+expected,"-v","stage_id="+id,"-v","previous_stage="+previous],status);
const matches = (name, id) => sql(name, "set role service_role; select public.stage_matches('"+id+"')");
function bindRestored(name) {
  // A logical restore must not silently activate the source kit.
  assert.equal(matches(name,stage),"f");
  bind(name,stage);
  assert.equal(matches(name,stage),"t");
}
const old="cutover_source", next="cutover_target", back="cutover_recovered";
try {
  restore(old,process.argv[2]);
  assert.equal(sql(old,"select count(*) from public.operation_log where request_id='44444444-4444-4444-8444-444444444444' and reason='internal only'"),"1");
  bind(old,stage,"none",next,3);
  bind(old,"bad","none",old,3);
  bindRestored(old);
  bind(old,other,"none",old,3);
  assert.equal(matches(old,other),"f");
  bind(old,other,stage);
  assert.equal(matches(old,stage),"f");
  assert.equal(matches(old,other),"t");
  bind(old,stage,other);
  file(old,"stage-binding-smoke");
  const baseline=snapshot(old,"baseline");
  file(old,"pause",["-v","expected_database="+next],3);
  const started = new Date().toISOString();
  const out = Drill.timer("cutover");
  const marker=pause(old);
  out.mark("pause");
  db(old,["-c","set role service_role;select public.commit_guest_snapshot(repeat('c',32),'Paused',0,0,0,'','" + "2".repeat(32) + "','" + "3".repeat(32) + "')"],1);
  db(old,["-c","set role service_role;select public.save_guest_snapshot(repeat('c',32),'Paused',0,0,0,'')"],1);
  assert.equal(sql(old,"select wallet from public.players where id='guest:'||repeat('c',32)"),"9");
  assert.match(marker,/^[0-9a-f-]{36}$/);
  file(old,"pause",["-v","expected_database="+old],3);
  resume(old,"00000000-0000-4000-8000-000000000000",3);
  file(old,"cutover-smoke");
  const source=snapshot(old,"source");
  compare("cutover",baseline,source,1);
  out.mark("snapshot");
  const initialDump = backup(old);
  out.mark("backup");
  restore(next,initialDump);
  bindRestored(next);
  out.mark("restore");
  file(next,"cutover-smoke");
  const restored=snapshot(next,"restored");
  compare("cutover",source,restored,0);
  compare("rollback",source,restored,1);
  out.mark("compare");
  resume(next,marker);
  out.mark("resume");
  file(old,"cutover-smoke");

  const direct = Drill.timer("rollback");
  const noChanges=pause(next);
  direct.mark("pause");
  const original = snapshot(old,"original"), quiet = snapshot(next,"nochanges");
  direct.mark("snapshot");
  compare("rollback",original,quiet,0);
  resume(next,marker,3);
  direct.mark("compare");
  resume(old,marker);
  direct.mark("resume");
  assert.equal(sql(old,"select private.cutover_id() is null"),"t");
  file(next,"cutover-smoke");

  // Re-arm the fixture, never leaving two writers open.
  pause(old);
  const frozen = snapshot(old,"frozen");
  compare("rollback",frozen,snapshot(next,"return"),0);
  resume(next,noChanges);
  sql(next,"update public.players set wallet=wallet+1 where id='steam:555555'");
  const recovery = Drill.timer("recovery");
  const newMarker=pause(next);
  recovery.mark("pause");
  const changed=snapshot(next,"changed");
  compare("rollback",frozen,changed,1);
  recovery.mark("snapshot");
  // A direct rollback would lose the accepted write. Restore into a fresh
  // database and verify the new state before turning on the returning writer.
  const latestDump = backup(next);
  recovery.mark("backup");
  restore(back,latestDump);
  bindRestored(back);
  recovery.mark("restore");
  compare("cutover",changed,snapshot(back,"recovered"),0);
  recovery.mark("compare");
  resume(back,newMarker);
  recovery.mark("resume");
  assert.equal(sql(back,"select wallet from public.players where id='steam:555555'"),
    String(Number(sql(old,"select wallet from public.players where id='steam:555555'"))+1));
  assert.equal(sql(back,"select private.cutover_id() is null"),"t");
  file(next,"cutover-smoke");
  file(old,"cutover-smoke");
  const report = Drill.report("fixture", started, [
    out.finish(statSync(initialDump).size), direct.finish(), recovery.finish(statSync(latestDump).size)
  ]);
  if (process.argv[3]) writeFileSync(process.argv[3], JSON.stringify(report,null,2)+"\n", {flag:"wx"});
  for (const run of report.runs) {
    const { duration, longest } = Drill.summary(run,null);
    console.log(run.scenario, duration, "ms · longest", longest, run.ms[longest], "ms · dump bytes", run.bytes ?? "n/a");
  }
  console.log("cutover, stale resume, rollback and recovery with a new write passed");
} finally {
  assert.equal(dirname(resolve(scratch)),resolve(tmpdir()));
  assert.ok(basename(scratch).startsWith("cityhighways-drill-"));
  rmSync(scratch,{recursive:true,force:true});
}
