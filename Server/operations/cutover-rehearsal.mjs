// CI only. Create disposable databases and restore only the smoke.sql fixture.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdtempSync, rmSync } from "node:fs";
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
};
function backup(name) {
  const dump=join(scratch,name+".dump");
  run("pg_dump",["-w","-Fc","-d",name,"--exclude-table-data=private.live_seats","-f",dump]);
  return dump;
}

const old="cutover_source", next="cutover_target", back="cutover_recovered";
try {
  restore(old,process.argv[2]);
  assert.equal(sql(old,"select count(*) from public.operation_log where request_id='44444444-4444-4444-8444-444444444444' and reason='internal only'"),"1");
  const baseline=snapshot(old,"baseline");
  file(old,"pause",["-v","expected_database="+next],3);
  const marker=pause(old);
  assert.match(marker,/^[0-9a-f-]{36}$/);
  file(old,"pause",["-v","expected_database="+old],3);
  resume(old,"00000000-0000-4000-8000-000000000000",3);
  file(old,"cutover-smoke");
  const source=snapshot(old,"source");
  compare("cutover",baseline,source,1);
  restore(next,backup(old));
  file(next,"cutover-smoke");
  const restored=snapshot(next,"restored");
  compare("cutover",source,restored,0);
  compare("rollback",source,restored,1);
  resume(next,marker);
  file(old,"cutover-smoke");
  const noChanges=pause(next);
  compare("rollback",source,snapshot(next,"nochanges"),0);
  resume(next,marker,3);
  resume(next,noChanges);
  sql(next,"update public.players set wallet=wallet+1 where id='steam:555555'");
  const newMarker=pause(next);
  const changed=snapshot(next,"changed");
  compare("rollback",source,changed,1);
  // A direct rollback would lose the accepted write. Restore into a fresh
  // database and verify the new state before turning on the returning writer.
  restore(back,backup(next));
  compare("cutover",changed,snapshot(back,"recovered"),0);
  resume(back,newMarker);
  assert.equal(sql(back,"select wallet from public.players where id='steam:555555'"),
    String(Number(sql(old,"select wallet from public.players where id='steam:555555'"))+1));
  assert.equal(sql(back,"select private.cutover_id() is null"),"t");
  file(next,"cutover-smoke");
  file(old,"cutover-smoke");
  console.log("cutover, stale resume, rollback and recovery with a new write passed");
} finally {
  assert.equal(dirname(resolve(scratch)),resolve(tmpdir()));
  assert.ok(basename(scratch).startsWith("cityhighways-drill-"));
  rmSync(scratch,{recursive:true,force:true});
}
