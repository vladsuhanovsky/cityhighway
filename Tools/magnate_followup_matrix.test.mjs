import test from "node:test";
import assert from "node:assert/strict";
import {mkdtempSync,writeFileSync,readFileSync,rmSync} from "node:fs";
import {tmpdir} from "node:os";
import {join} from "node:path";
import {spawnSync} from "node:child_process";
import {fileURLToPath} from "node:url";
const script=fileURLToPath(new URL("./magnate_followup_matrix.mjs",import.meta.url));
function fixture() {
  const reports=[];
  for(const magnateDifficulty of [1,2]) for(const players of [2,5])
  for(const [magnateTrafficPolicy,magnateProductionChains,magnateProductionBacklog,magnateFleetUpgrades] of
    [[0,false,false,false],[1,false,false,false],[1,true,false,false],[1,true,true,false],[1,false,false,true]]) {
    reports.push({options:{mode:2,policy:3,scenario:0,mapId:"generated",magnateDifficulty,players,
      magnateTrafficPolicy,magnateProductionChains,magnateProductionBacklog,magnateFleetUpgrades,
      firstSeed:13000,matches:8,actionLimit:5000},completed:8,cancelled:false,
      matches:Array.from({length:8},(_,i)=>({seed:13000+i,mapSeed:13000+i,mapName:"City "+i,status:"completed",
        seats:Array.from({length:players},(_,seat)=>({seat,deliveries:10+magnateTrafficPolicy,score:5})),
        intendedTraversals:10,actualTraversals:8,overloadedRoadRounds:2,jamStops:2-magnateTrafficPolicy,oversizedStops:0,
        productionStarted:magnateProductionChains?2:0,productionInputsDelivered:magnateProductionChains?2:0,
        productionOutputsReleased:magnateProductionChains?1:0,productionCompleted:magnateProductionChains?1:0,
        productionOutputsDiscarded:magnateProductionChains?1:0,productionOutputsDeferred:magnateProductionBacklog?1:0,
        productionOutputsPending:0,fleetUpgradesPurchased:magnateFleetUpgrades?1:0,fleetUpgradeSpending:magnateFleetUpgrades?4:0}))});
  }
  return {version:1,planId:"stage10-magnate-followup-v1",reports};
}
function run(matrix) {
  const dir=mkdtempSync(join(tmpdir(),"magnate-followup-"));
  try {
    const input=join(dir,"input.json"), output=join(dir,"summary.json");
    writeFileSync(input,JSON.stringify(matrix));
    const env={...process.env};delete env.GITHUB_STEP_SUMMARY;
    const result=spawnSync(process.execPath,[script,input,output],{encoding:"utf8",env});
    return {...result,summary:result.status===0?JSON.parse(readFileSync(output,"utf8")):null};
  } finally {rmSync(dir,{recursive:true,force:true});}
}
test("accepts exact grid and pairs each intervention with its own control",()=>{
  const result=run(fixture());
  assert.equal(result.status,0,result.stderr);
  assert.equal(result.summary.games,160);
  assert.equal(result.summary.rows.length,20);
  assert.equal(result.summary.rows.find(r=>r.key==="1/2/Priority").deliveryDelta,2);
  assert.equal(result.summary.rows.find(r=>r.key==="1/2/Priority").positiveDeliverySeeds,8);
  assert.equal(result.summary.rows.find(r=>r.key==="1/2/Backlog").control,"Chains");
  assert.equal(result.summary.rows.find(r=>r.key==="1/2/Fleet").control,"Priority");
});
for(const [name,mutate] of [
  ["duplicate cell",m=>m.reports[1]=m.reports[0]],
  ["different generated map",m=>m.reports[1].matches[0].mapSeed++],
  ["unfinished game",m=>m.reports[0].matches[0].status="action-limit"],
  ["pending output in completed game",m=>m.reports[0].matches[0].productionOutputsPending=1],
  ["lost production accounting",m=>m.reports[2].matches[0].productionOutputsDiscarded=0],
  ["incorrect spending",m=>m.reports[4].matches[0].fleetUpgradeSpending=3],
  ["fleet leak into control",m=>{m.reports[0].matches[0].fleetUpgradesPurchased=1;m.reports[0].matches[0].fleetUpgradeSpending=4;}]
]) test("rejects "+name,()=>{
  const m=fixture();mutate(m);
  const r=run(m);
  assert.notEqual(r.status,0);
  assert.equal(r.summary,null);
});
