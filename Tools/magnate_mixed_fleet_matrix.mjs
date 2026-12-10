import {readFileSync,writeFileSync} from "node:fs";
import {createHash} from "node:crypto";
import {execFileSync} from "node:child_process";
const [input,output]=process.argv.slice(2);
if(!input||!output) throw new Error("Usage: node Tools/magnate_mixed_fleet_matrix.mjs <matrix.json> <summary.json>");
const raw=readFileSync(input),matrix=JSON.parse(raw);
function assert(ok,message){if(!ok)throw new Error(message);}
const count=n=>Number.isSafeInteger(n)&&n>=0;
const sum=values=>values.reduce((a,b)=>a+b,0);
assert(matrix.version===1&&matrix.planId==="stage10-magnate-mixed-fleet-v1"&&Array.isArray(matrix.reports)&&matrix.reports.length===8,"Invalid matrix");
const grid=new Map(),maps=new Map();
for(const report of matrix.reports){
  const o=report.options;
  assert(o.mode===2&&o.policy===3&&o.scenario===0&&o.mapId==="generated"&&[1,2].includes(o.magnateDifficulty)&&[2,5].includes(o.players)&&
    o.magnateTrafficPolicy===1&&o.magnateProductionChains===true&&o.magnateProductionBacklog===true&&
    o.magnateSpecializedProduction===true&&o.magnateDynamicCityDemand===true&&o.magnateFleetUpgrades===false&&
    typeof o.magnateSpecializedFleet==="boolean"&&o.firstSeed===15000&&o.matches===8&&o.actionLimit===5000,"Invalid options");
  const key=[o.magnateDifficulty,o.players,o.magnateSpecializedFleet?"Mixed":"Control"].join("/");
  assert(!grid.has(key)&&report.completed===8&&!report.cancelled&&Array.isArray(report.matches)&&report.matches.length===8&&
    report.matches.every((m,i)=>m.seed===15000+i&&m.status==="completed"),"Incomplete or duplicate cell "+key);
  for(const m of report.matches){
    assert(count(m.mapSeed)&&typeof m.mapName==="string"&&m.mapName.length>0,"Invalid generated map");
    const id=JSON.stringify([m.mapSeed,m.mapName]);
    if(maps.has(m.seed))assert(maps.get(m.seed)===id,"Generated map mismatch");
    else maps.set(m.seed,id);
    assert(Array.isArray(m.seats)&&m.seats.length===o.players&&m.seats.every((s,i)=>s.seat===i&&count(s.deliveries)&&Number.isFinite(s.score)),"Invalid seats");
    for(const field of ["fleetDeliveriesByClass","fleetHeavyDeliveriesByClass","fleetPerishableDeliveriesByClass"])
      assert(Array.isArray(m[field])&&m[field].length===3&&m[field].every(count),"Invalid class counters "+field);
    assert(sum(m.fleetDeliveriesByClass)===sum(m.seats.map(s=>s.deliveries)),"Class delivery total mismatch");
    for(let i=0;i<3;i++)assert(m.fleetHeavyDeliveriesByClass[i]+m.fleetPerishableDeliveriesByClass[i]<=m.fleetDeliveriesByClass[i],"Invalid class subtype total");
    assert(m.fleetHeavyDeliveriesByClass[1]===0,"Express carried heavy freight");
    if(!o.magnateSpecializedFleet)assert(sum(m.fleetDeliveriesByClass.slice(1))===0,"Specialized class leaked into control");
    assert(["intendedTraversals","actualTraversals","jamStops","oversizedStops","productionStarted","productionInputsDelivered",
      "productionOutputsReleased","productionCompleted","productionOutputsDiscarded","productionOutputsPending","fleetUpgradesPurchased","fleetUpgradeSpending",
      "developedDistricts","districtGrowthLevels","deliveriesToDevelopedDistricts"].every(k=>count(m[k])),"Invalid diagnostics");
    assert(m.actualTraversals<=m.intendedTraversals&&m.productionCompleted<=m.productionOutputsReleased&&m.productionOutputsPending===0&&
      m.productionInputsDelivered===m.productionOutputsReleased+m.productionOutputsDiscarded&&m.productionInputsDelivered<=m.productionStarted,"Invalid traffic or chain accounting");
    assert(m.fleetUpgradesPurchased===0&&m.fleetUpgradeSpending===0,"Upgrade leaked into experiment");
    assert(m.districtGrowthLevels>=m.developedDistricts&&m.districtGrowthLevels<=2*m.developedDistricts&&
      m.deliveriesToDevelopedDistricts<=sum(m.seats.map(s=>s.deliveries)),"Invalid district growth");
    for(const field of ["productionReleasedByKind","productionCompletedByKind"])
      assert(Array.isArray(m[field])&&m[field].length===7&&m[field].every(count),"Invalid recipe counters");
    assert(sum(m.productionReleasedByKind)===m.productionOutputsReleased&&sum(m.productionCompletedByKind)===m.productionCompleted,"Recipe accounting mismatch");
    for(let i=0;i<7;i++){
      assert(m.productionCompletedByKind[i]<=m.productionReleasedByKind[i],"Completed exceeds released");
      if(![1,2,4].includes(i))assert(m.productionReleasedByKind[i]===0,"Unknown recipe");
    }
  }
  grid.set(key,report);
}
const rows=[];
for(const difficulty of [1,2])for(const players of [2,5])for(const variant of ["Control","Mixed"]){
  const key=[difficulty,players,variant].join("/"),r=grid.get(key),b=grid.get([difficulty,players,"Control"].join("/"));
  assert(r&&b,"Missing "+key);
  const deliveries=m=>sum(m.seats.map(s=>s.deliveries));
  const score=m=>sum(m.seats.map(s=>s.score))/m.seats.length;
  const heavy=m=>sum(m.fleetHeavyDeliveriesByClass),perishable=m=>sum(m.fleetPerishableDeliveriesByClass);
  const mean=(report,f)=>sum(report.matches.map(f))/report.matches.length;
  const total=f=>sum(r.matches.map(m=>m[f]));
  const paired=r.matches.map((m,i)=>({seed:m.seed,deliveryDelta:deliveries(m)-deliveries(b.matches[i]),
    heavyDelta:heavy(m)-heavy(b.matches[i]),perishableDelta:perishable(m)-perishable(b.matches[i]),
    scoreDelta:score(m)-score(b.matches[i])}));
  rows.push({key,games:8,deliveryMean:mean(r,deliveries),deliveryDelta:mean(r,deliveries)-mean(b,deliveries),
    heavyMean:mean(r,heavy),heavyDelta:mean(r,heavy)-mean(b,heavy),perishableMean:mean(r,perishable),perishableDelta:mean(r,perishable)-mean(b,perishable),
    meanSeatScore:mean(r,score),scoreDelta:mean(r,score)-mean(b,score),positiveDeliverySeeds:paired.filter(p=>p.deliveryDelta>0).length,
    jamStops:total("jamStops"),productionCompleted:total("productionCompleted"),
    fleetDeliveriesByClass:Array.from({length:3},(_,i)=>sum(r.matches.map(m=>m.fleetDeliveriesByClass[i]))),
    fleetHeavyDeliveriesByClass:Array.from({length:3},(_,i)=>sum(r.matches.map(m=>m.fleetHeavyDeliveriesByClass[i]))),
    fleetPerishableDeliveriesByClass:Array.from({length:3},(_,i)=>sum(r.matches.map(m=>m.fleetPerishableDeliveriesByClass[i]))),
    productionReleasedByKind:Array.from({length:7},(_,i)=>sum(r.matches.map(m=>m.productionReleasedByKind[i]))),
    productionCompletedByKind:Array.from({length:7},(_,i)=>sum(r.matches.map(m=>m.productionCompletedByKind[i]))),paired});
}
const summary={version:1,planId:matrix.planId,purpose:"exploratory-descriptive",games:64,head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),
runId:process.env.GITHUB_RUN_ID??null,attempt:process.env.GITHUB_RUN_ATTEMPT??null,rawSha256:createHash("sha256").update(raw).digest("hex"),rows};
writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
console.log("Verified mixed fleet:",summary.games,"games;",rows.length,"cells");
for(const r of rows)console.log(r.key,"deliveries",r.deliveryMean,"heavy",r.heavyMean,"perishable",r.perishableMean,"class totals",r.fleetDeliveriesByClass);
if(process.env.GITHUB_STEP_SUMMARY)writeFileSync(process.env.GITHUB_STEP_SUMMARY,["## Magnate mixed fleet — descriptive only","",
"| Difficulty/seats/variant | Deliveries/game | Delta | Heavy/game | Perishable/game | Chains completed |",
"|---|---:|---:|---:|---:|---:|",...rows.map(r=>`| ${r.key} | ${r.deliveryMean.toFixed(2)} | ${r.deliveryDelta.toFixed(2)} | ${r.heavyMean.toFixed(2)} | ${r.perishableMean.toFixed(2)} | ${r.productionCompleted} |`),""].join("\n"),{flag:"a"});
