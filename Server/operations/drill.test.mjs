import test from "node:test";
import assert from "node:assert/strict";
import Drill from "./drill.js";

const stamp = "2026-12-31T12:30:45.123Z";
function measure(scenario) {
  let time = 0;
  const timer = Drill.timer(scenario, () => time);
  while (timer.current) {
    time += 150.4;
    timer.mark(timer.current);
  }
  return timer.finish(scenario === "rollback" ? null : 94210);
}
const fixture = () => Drill.report("fixture", stamp, ["cutover","rollback","recovery"].map(measure));

test("cumulative time matches rounded monotonic boundaries, even after long gaps",()=>{
  let t = 5000;
  const clock = Drill.timer("rollback", () => t);
  assert.throws(()=>clock.finish());
  assert.throws(()=>clock.mark("resume"));
  t += 0.6;
  clock.mark("pause");
  assert.throws(()=>clock.mark("pause"));
  t += 0.6;
  clock.mark("snapshot");
  t += 0.6;
  clock.mark("compare");
  t += 60000;
  assert.equal(clock.progress().resume,60000);
  clock.mark("resume");
  t += 100;
  const run = clock.finish();
  assert.deepEqual(run.ms,{pause:1,snapshot:0,compare:1,resume:60000});
  assert.equal(Drill.summary(run,60).delta,2);
  assert.equal(Drill.summary(run,61).delta,-998);
  assert.equal(Drill.summary(run,null).longest,"resume");
  assert.throws(()=>clock.mark(undefined));
  assert.equal(clock.current,undefined);
});

test("reject invalid clock readings and prevent false completed reports",()=>{
  for (const bad of [Infinity,NaN,-1,86400001]) {
    let now = 0;
    const c = Drill.timer("cutover",()=>now);
    now = bad;
    assert.throws(()=>c.mark("pause"));
  }
  const clock = Drill.timer("cutover",()=>1);
  while (clock.current) clock.mark(clock.current);
  assert.throws(()=>clock.finish());
});

test("a manual drill cannot acquire fixture results or accept a partial measurement",()=>{
  const run = measure("cutover");
  assert.throws(()=>Drill.report("manual",stamp,[run]));
  run.bytes = null;
  const doc = Drill.report("manual",stamp,[run]);
  assert.deepEqual(Drill.parse(JSON.stringify(doc)),doc);
  assert.equal(Drill.summary(run,null).duration,902);
  assert.equal(Drill.summary(run,null).delta,null);
  for (const invalid of [-1,0,1.3,86401,"1"]) assert.throws(()=>Drill.summary(run,invalid));
  delete run.ms.restore;
  assert.throws(()=>Drill.report("manual",stamp,[run]));
});

test("strict offline format rejects wrong sources, missing drills, oversized and extra fields",()=>{
  const doc = fixture();
  assert.deepEqual(Drill.parse(JSON.stringify(doc)),doc);
  for (const change of [
    d=>d.format="cityhighways-transfer-v2",d=>d.started="now",d=>d.source="manual",
    d=>d.source="production",d=>d.operator="unknown",d=>d.runs.pop(),
    d=>d.runs[1]=d.runs[0],d=>d.runs[1].scenario="constructor",
    d=>d.runs[2].ms.secret=12,d=>d.runs[0].bytes=0,d=>d.runs[0].bytes=1e20,
    d=>d.runs[0].ms.pause=-1,d=>d.runs[0].ms.backup="1",d=>d.runs[1].ms.restore=40,
    d=>d.runs[2].ms.compare=86400000,d=>d.runs[1].bytes=42
  ]){
    const changed = structuredClone(doc);
    change(changed);
    assert.throws(()=>Drill.parse(JSON.stringify(changed)));
  }
  assert.throws(()=>Drill.parse(" ".repeat(Drill.limit)+JSON.stringify(doc)));
  assert.throws(()=>Drill.parse("{"));
});

test("switching from direct return to recovery keeps time spent finding the new write",()=>{
  let t = 0;
  const timer = Drill.timer("rollback",()=>t);
  assert.throws(()=>timer.recover());
  t = 230;
  timer.mark("pause");
  t = 300;
  timer.mark("snapshot");
  t = 1200;
  timer.recover();
  assert.throws(()=>timer.recover());
  assert.equal(timer.current,"backup");
  for (const k of ["backup","restore","compare","resume"]) {
    t += 250;
    timer.mark(k);
  }
  const run = timer.finish();
  assert.equal(run.scenario,"recovery");
  assert.equal(run.ms.snapshot,970);
  assert.equal(Drill.summary(run,2).delta,200);
  assert.doesNotThrow(()=>Drill.report("manual",stamp,[run]));
});
