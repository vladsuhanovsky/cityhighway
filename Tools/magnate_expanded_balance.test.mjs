import test from "node:test";
import assert from "node:assert/strict";
import { summarize, planId } from "./magnate_expanded_balance.mjs";

function fixture(){
  return Array.from({length:4},(_,difficulty)=>({version:1,difficulty,planId,
    reports:[2,3,4,5].flatMap(players=>[false,true].map(preview=>({
      version:1,mode:"Magnate",policy:"Logistics",completed:64,cancelled:false,
      actionLimitReached:0,rejectedActions:0,noProgress:0,generationFailed:0,
      options:{mode:2,policy:3,scenario:0,mapId:"generated",magnateDifficulty:difficulty,players,
        magnateTrafficPolicy:preview?1:0,magnateProductionChains:preview,magnateProductionBacklog:preview,
        magnateSpecializedProduction:preview,magnateDynamicCityDemand:preview,magnateFleetUpgrades:false,
        firstSeed:16000,matches:64,actionLimit:5000},
      matches:Array.from({length:64},(_,i)=>({seed:16000+i,mapSeed:16000+i,mapName:"Test city",
        status:"completed",phase:"GameOver",rounds:16,actions:players*31,tied:false,
        intendedTraversals:10,actualTraversals:preview?9:5,overloadedRoadRounds:1,
        jamStops:preview?1:3,oversizedStops:0,productionStarted:preview?1:0,
        productionInputsDelivered:preview?1:0,productionOutputsReleased:preview?1:0,
        productionCompleted:preview?1:0,productionOutputsDiscarded:0,productionOutputsDeferred:0,
        productionOutputsPending:0,fleetUpgradesPurchased:0,fleetUpgradeSpending:0,
        productionReleasedByKind:[0,0,0,0,preview?1:0,0,0],productionCompletedByKind:[0,0,0,0,preview?1:0,0,0],
        developedDistricts:preview?1:0,districtGrowthLevels:preview?1:0,deliveriesToDevelopedDistricts:0,
        hubCount:3,hubGrowthLevels:1,initialTruckCount:players*3,
        seats:Array.from({length:players},(_,seat)=>({seat,policy:"Logistics",won:seat===0,
          score:10-seat+(preview?1:0),openingOrder:(seat+i)%players,startingHubs:["airport","station","port"],
          deliveries:preview?3:2,tollsPaid:0,tollsEarned:0,hubFees:0,jams:seat===0?(preview?1:3):0,
          reputation:10,hubsOwned:seat===0?1:0,hubInvestment:seat===0?3:0,roadsOwned:2,highwaysOwned:1,
          contractsCompleted:0}))}))
    }))) }));
}
test("full paired grid and deterministic summaries",()=>{
  const result=summarize(fixture());
  assert.equal(result.games,2048);
  assert.equal(result.pairs,1024);
  assert.equal(result.rows.length,16);
  const row=result.rows[0];
  assert.equal(row.deltas.deliveries.mean,2);
  assert.deepEqual(row.deltas.deliveries.interval95,[2,2]);
  assert.equal(row.deltas.jamStops.mean,-2);
  assert.equal(row.openingOrderMismatches,0);
  assert.equal(row.preview.bySeat[0].sharedWinRate,1);
  assert.equal(row.preview.byOpeningOrder[0].sharedWinRate,.5);
  assert.equal(row.preview.throughput,.9);
});
test("ties retain official winner and split win share",()=>{
  const f=fixture(), m=f[0].reports[0].matches[0];
  m.seats[1].score=m.seats[0].score; m.tied=true;
  const r=summarize(f).rows[0].legacy;
  assert.equal(r.ties,1);
  assert.equal(r.bySeat[0].officialWins,64);
  assert.equal(r.bySeat[0].sharedWinRate,63.5/64);
  assert.equal(r.bySeat[1].sharedWinRate,.5/64);
});
test("opening order mismatch is counted rather than silently matched",()=>{
  const f=fixture(), m=f[0].reports[1].matches[0];
  [m.seats[0].openingOrder,m.seats[1].openingOrder]=[m.seats[1].openingOrder,m.seats[0].openingOrder];
  assert.equal(summarize(f).rows[0].openingOrderMismatches,1);
});
for(const [name,mutate] of [
  ["missing shard",f=>f.pop()],
  ["duplicate cell",f=>f[0].reports[1]=f[0].reports[0]],
  ["incomplete run",f=>f[0].reports[0].completed--],
  ["seed mismatch",f=>f[0].reports[0].matches[0].seed++],
  ["map mismatch",f=>f[0].reports[1].matches[0].mapSeed++],
  ["starting hub mismatch",f=>f[0].reports[1].matches[0].seats[0].startingHubs[0]="different"],
  ["duplicate order",f=>f[0].reports[0].matches[0].seats[1].openingOrder=0],
  ["wrong winner",f=>f[0].reports[0].matches[0].seats[1].won=true],
  ["chain conservation",f=>f[0].reports[1].matches[0].productionOutputsDiscarded++],
  ["legacy contamination",f=>f[0].reports[0].matches[0].developedDistricts=f[0].reports[0].matches[0].districtGrowthLevels=1],
  ["fleet contamination",f=>f[0].reports[1].matches[0].fleetUpgradesPurchased=1],
  ["jam conservation",f=>f[0].reports[0].matches[0].jamStops++],
  ["invalid highway count",f=>f[0].reports[0].matches[0].seats[0].highwaysOwned=3]
])test("reject "+name,()=>{const f=fixture();mutate(f);assert.throws(()=>summarize(f));});
