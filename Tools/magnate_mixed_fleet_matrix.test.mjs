import test from "node:test";
import assert from "node:assert/strict";
import {mkdtempSync,writeFileSync,readFileSync,rmSync} from "node:fs";
import {tmpdir} from "node:os";
import {join} from "node:path";
import {spawnSync} from "node:child_process";
import {fileURLToPath} from "node:url";
const script=fileURLToPath(new URL("./magnate_mixed_fleet_matrix.mjs",import.meta.url));
function fixture(){
  const reports=[];
  for(const magnateDifficulty of [1,2])for(const players of [2,5])for(const mixed of [false,true]){
    reports.push({options:{mode:2,policy:3,scenario:0,mapId:"generated",magnateDifficulty,players,
      magnateTrafficPolicy:1,magnateProductionChains:true,magnateProductionBacklog:true,magnateFleetUpgrades:false,
      magnateSpecializedProduction:true,magnateDynamicCityDemand:true,magnateSpecializedFleet:mixed,
      firstSeed:15000,matches:8,actionLimit:5000},completed:8,cancelled:false,
      matches:Array.from({length:8},(_,i)=>({seed:15000+i,mapSeed:15000+i,mapName:"City "+i,status:"completed",
        seats:Array.from({length:players},(_,seat)=>({seat,deliveries:6,score:10})),
        fleetDeliveriesByClass:mixed?[2*players,2*players,2*players]:[6*players,0,0],
        fleetHeavyDeliveriesByClass:mixed?[0,0,players]:[players,0,0],
        fleetPerishableDeliveriesByClass:mixed?[0,players,0]:[players,0,0],
        intendedTraversals:30,actualTraversals:25,jamStops:2,oversizedStops:1,
        productionStarted:4,productionInputsDelivered:3,productionOutputsReleased:2,productionCompleted:1,
        productionOutputsDiscarded:1,productionOutputsPending:0,fleetUpgradesPurchased:0,fleetUpgradeSpending:0,
        developedDistricts:2,districtGrowthLevels:3,deliveriesToDevelopedDistricts:4,
        productionReleasedByKind:[0,1,1,0,0,0,0],productionCompletedByKind:[0,0,1,0,0,0,0]}))});
  }
  return {version:1,planId:"stage10-magnate-mixed-fleet-v1",reports};
}
function run(matrix){
  const dir=mkdtempSync(join(tmpdir(),"magnate-mixed-fleet-"));
  try{
    const input=join(dir,"input.json"),output=join(dir,"summary.json");
    writeFileSync(input,JSON.stringify(matrix));
    const env={...process.env};delete env.GITHUB_STEP_SUMMARY;
    const r=spawnSync(process.execPath,[script,input,output],{encoding:"utf8",env});
    return {...r,summary:r.status===0?JSON.parse(readFileSync(output,"utf8")):null};
  }finally{rmSync(dir,{recursive:true,force:true});}
}
test("accepts exact matched grid and reconciles class totals",()=>{
  const r=run(fixture());
  assert.equal(r.status,0,r.stderr);
  assert.equal(r.summary.games,64);
  assert.equal(r.summary.rows.length,8);
  const mixed=r.summary.rows.find(r=>r.key==="1/2/Mixed");
  assert.deepEqual(mixed.fleetDeliveriesByClass,[32,32,32]);
  assert.equal(mixed.heavyMean,2);
  assert.equal(mixed.deliveryDelta,0);
  assert.equal(mixed.paired.length,8);
});
for(const [name,mutate] of [
  ["duplicate cell",m=>m.reports[1]=m.reports[0]],
  ["different generated map",m=>m.reports[1].matches[0].mapSeed++],
  ["unfinished game",m=>m.reports[0].matches[0].status="action-limit"],
  ["class total mismatch",m=>m.reports[1].matches[0].fleetDeliveriesByClass[0]++],
  ["express hauling heavy freight",m=>m.reports[1].matches[0].fleetHeavyDeliveriesByClass=[0,1,1]],
  ["class leak into control",m=>m.reports[0].matches[0].fleetDeliveriesByClass=[11,1,0]],
  ["invalid subtype count",m=>m.reports[1].matches[0].fleetPerishableDeliveriesByClass=[0,5,0]],
  ["unbalanced production",m=>m.reports[1].matches[0].productionOutputsDiscarded=0],
  ["unexpected upgrade",m=>{m.reports[1].matches[0].fleetUpgradesPurchased=1;m.reports[1].matches[0].fleetUpgradeSpending=4;}]
])test("rejects "+name,()=>{
  const m=fixture();mutate(m);
  const r=run(m);
  assert.notEqual(r.status,0);
  assert.equal(r.summary,null);
});
