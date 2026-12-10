import test from "node:test";
import assert from "node:assert/strict";
import {mkdtempSync,writeFileSync,readFileSync,rmSync} from "node:fs";
import {tmpdir} from "node:os";
import {join} from "node:path";
import {spawnSync} from "node:child_process";
import {fileURLToPath} from "node:url";
const script=fileURLToPath(new URL("./magnate_city_demand_matrix.mjs",import.meta.url));
function fixture() {
  const reports=[];
  for(const magnateDifficulty of [1,2]) for(const players of [2,5])
  for(const magnateSpecializedProduction of [false,true]) for(const magnateDynamicCityDemand of [false,true]) {
    const specialized=magnateSpecializedProduction,demand=magnateDynamicCityDemand;
    reports.push({options:{mode:2,policy:3,scenario:0,mapId:"generated",magnateDifficulty,players,
      magnateTrafficPolicy:1,magnateProductionChains:true,magnateProductionBacklog:true,magnateFleetUpgrades:false,
      magnateSpecializedProduction,magnateDynamicCityDemand,firstSeed:14000,matches:6,actionLimit:5000},
      completed:6,cancelled:false,matches:Array.from({length:6},(_,i)=>({seed:14000+i,mapSeed:14000+i,
        mapName:"City "+i,status:"completed",seats:Array.from({length:players},(_,seat)=>({seat,deliveries:10+Number(specialized)+Number(demand),score:5})),
        intendedTraversals:10,actualTraversals:8,overloadedRoadRounds:2,jamStops:2,oversizedStops:0,
        productionStarted:4,productionInputsDelivered:3,productionOutputsReleased:2,productionCompleted:1,
        productionOutputsDiscarded:1,productionOutputsDeferred:1,productionOutputsPending:0,
        fleetUpgradesPurchased:0,fleetUpgradeSpending:0,
        productionReleasedByKind:specialized?[0,1,1,0,0,0,0]:[0,0,0,0,2,0,0],
        productionCompletedByKind:specialized?[0,1,0,0,0,0,0]:[0,0,0,0,1,0,0],
        developedDistricts:demand?2:0,districtGrowthLevels:demand?3:0,deliveriesToDevelopedDistricts:demand?4:0}))});
  }
  return {version:1,planId:"stage10-magnate-city-demand-v1",reports};
}
function run(matrix) {
  const dir=mkdtempSync(join(tmpdir(),"magnate-city-demand-"));
  try {
    const input=join(dir,"input.json"), output=join(dir,"summary.json");
    writeFileSync(input,JSON.stringify(matrix));
    const env={...process.env};delete env.GITHUB_STEP_SUMMARY;
    const result=spawnSync(process.execPath,[script,input,output],{encoding:"utf8",env});
    return {...result,summary:result.status===0?JSON.parse(readFileSync(output,"utf8")):null};
  } finally {rmSync(dir,{recursive:true,force:true});}
}
test("accepts exact grid with independent and combined effects",()=>{
  const result=run(fixture());
  assert.equal(result.status,0,result.stderr);
  assert.equal(result.summary.games,96);
  assert.equal(result.summary.rows.length,16);
  const control=result.summary.rows.find(r=>r.key==="1/2/Control");
  const combined=result.summary.rows.find(r=>r.key==="1/2/Combined");
  assert.equal(control.deliveryDelta,0);
  assert.equal(combined.deliveryDelta,4);
  assert.equal(combined.positiveDeliverySeeds,6);
  assert.deepEqual(combined.productionReleasedByKind,[0,6,6,0,0,0,0]);
  assert.equal(combined.districtGrowthLevels,18);
});
for(const [name,mutate] of [
  ["duplicate cell",m=>m.reports[1]=m.reports[0]],
  ["different generated map",m=>m.reports[1].matches[0].mapSeed++],
  ["unfinished game",m=>m.reports[0].matches[0].status="action-limit"],
  ["pending output in completed game",m=>m.reports[0].matches[0].productionOutputsPending=1],
  ["incorrect recipe accounting",m=>m.reports[0].matches[0].productionReleasedByKind[4]++],
  ["specialized recipe in control",m=>{m.reports[0].matches[0].productionReleasedByKind=[0,1,0,0,1,0,0];}],
  ["completed exceeds recipe releases",m=>m.reports[2].matches[0].productionCompletedByKind=[0,0,0,0,1,0,0]],
  ["growth exceeds maximum",m=>m.reports[1].matches[0].districtGrowthLevels=5],
  ["growth in control",m=>{m.reports[0].matches[0].developedDistricts=1;m.reports[0].matches[0].districtGrowthLevels=1;}],
  ["unexpected fleet investment",m=>{m.reports[0].matches[0].fleetUpgradesPurchased=1;m.reports[0].matches[0].fleetUpgradeSpending=4;}]
]) test("rejects "+name,()=>{
  const m=fixture();mutate(m);
  const r=run(m);
  assert.notEqual(r.status,0);
  assert.equal(r.summary,null);
});
