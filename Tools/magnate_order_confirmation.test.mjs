import test from "node:test";
import assert from "node:assert/strict";
import { summarizeOrder, planId } from "./magnate_order_confirmation.mjs";

function fixture(){
  return Array.from({length:4},(_,difficulty)=>({version:1,difficulty,planId,
    reports:[3,5].flatMap(players=>[false,true].map(preview=>({
      version:1,mode:"Magnate",policy:"Logistics",completed:32,cancelled:false,
      actionLimitReached:0,rejectedActions:0,noProgress:0,generationFailed:0,
      options:{mode:2,policy:3,scenario:0,mapId:"generated",magnateDifficulty:difficulty,players,
        magnateTrafficPolicy:1,magnateProductionChains:true,magnateProductionBacklog:true,
        magnateSpecializedProduction:true,magnateDynamicCityDemand:true,magnateFleetUpgrades:false,magnateRotateOrder:preview,
        firstSeed:16100,matches:32,actionLimit:5000},
      matches:Array.from({length:32},(_,i)=>({seed:16100+i,mapSeed:16100+i,mapName:"Test city",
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

test("fixed held-out matrix and clustered summary",()=>{
  const result=summarizeOrder(fixture());
  assert.equal(result.games,512);
  assert.equal(result.pairs,256);
  assert.equal(result.rows.length,8);
  assert.equal(result.rows[0].deltas.deliveries.mean,3);
  assert.deepEqual(result.rows[0].deltas.deliveries.interval95,[3,3]);
  assert.equal(result.rows[0].secondShareDelta.mean,0);
  assert.equal(result.pooled[0].distinctSeeds,32);
});
test("rotation effect uses paired fractional winners",()=>{
  const f=fixture(),m=f[0].reports[1].matches[1];
  m.seats[1].score=m.seats[0].score; m.tied=true;
  const r=summarizeOrder(f).rows[0];
  assert.equal(r.secondShareDelta.mean,-.5/32);
});
for(const [name,mutate] of [
  ["missing shard",f=>f.pop()],
  ["duplicate cell",f=>f[0].reports[1]=f[0].reports[0]],
  ["incomplete run",f=>f[0].reports[0].completed--],
  ["wrong seed range",f=>f[0].reports[0].options.firstSeed=16000],
  ["map mismatch",f=>f[0].reports[1].matches[0].mapSeed++],
  ["starting hub mismatch",f=>f[0].reports[1].matches[0].seats[0].startingHubs[0]="different"],
  ["different initial order",f=>{const s=f[0].reports[1].matches[0].seats;[s[0].openingOrder,s[1].openingOrder]=[s[1].openingOrder,s[0].openingOrder]}],
  ["disabled economy flag",f=>f[0].reports[0].options.magnateDynamicCityDemand=false],
  ["invalid chain",f=>f[0].reports[1].matches[0].productionOutputsDiscarded++]
])test("reject "+name,()=>{const f=fixture();mutate(f);assert.throws(()=>summarizeOrder(f));});
