// Fixed paired-seed comparison. Descriptive only: not a release or tuning gate.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { pathToFileURL } from "node:url";
import { join } from "node:path";

export const planId = "stage10-magnate-expanded-v1";
const seeds = 64, firstSeed = 16000;
const count = n => Number.isSafeInteger(n) && n >= 0;
const sum = a => a.reduce((x,y)=>x+y,0);
const mean = a => a.length ? sum(a)/a.length : null;
const assert = (ok, message) => { if (!ok) throw new Error(message); };
const keys = ["intendedTraversals","actualTraversals","overloadedRoadRounds","jamStops","oversizedStops",
  "productionStarted","productionInputsDelivered","productionOutputsReleased","productionCompleted",
  "productionOutputsDiscarded","productionOutputsDeferred","productionOutputsPending","fleetUpgradesPurchased",
  "fleetUpgradeSpending","developedDistricts","districtGrowthLevels","deliveriesToDevelopedDistricts",
  "hubCount","hubGrowthLevels","initialTruckCount"];
const seatKeys = ["deliveries","tollsPaid","tollsEarned","hubFees","jams","reputation","hubsOwned","hubInvestment","roadsOwned","highwaysOwned","contractsCompleted"];
const flags = ["magnateProductionChains","magnateProductionBacklog","magnateSpecializedProduction","magnateDynamicCityDemand"];
const same = (a,b) => JSON.stringify(a)===JSON.stringify(b);
const total = (m,k) => sum(m.seats.map(s=>s[k]));
export const metrics = {
  deliveries:m=>total(m,"deliveries"),
  scorePerSeat:m=>total(m,"score")/m.seats.length,
  jamStops:m=>m.jamStops,
  oversizedStops:m=>m.oversizedStops,
  hubGrowth:m=>m.hubGrowthLevels,
  hubsOwned:m=>total(m,"hubsOwned"),
  hubInvestment:m=>total(m,"hubInvestment"),
  highwaysOwned:m=>total(m,"highwaysOwned"),
  developedDistricts:m=>m.developedDistricts,
  districtGrowth:m=>m.districtGrowthLevels,
  chainsCompleted:m=>m.productionCompleted,
  discarded:m=>m.productionOutputsDiscarded,
  reputationPerSeat:m=>total(m,"reputation")/m.seats.length
};

// Fixed bootstrap seed, resample entire seed-pairs within each cell.
// Marginal descriptive intervals, not multiple-comparison-adjusted.
export function interval(deltas) {
  let state=71;
  const samples=[];
  for(let i=0;i<2000;i++){
    let n=0;
    for(let j=0;j<deltas.length;j++){
      state=(Math.imul(state,1664525)+1013904223)>>>0;
      n+=deltas[Math.floor(state/4294967296*deltas.length)];
    }
    samples.push(n/deltas.length);
  }
  samples.sort((a,b)=>a-b);
  return [samples[49],samples[1949]];
}
export function groups(matches, players, by) {
  return Array.from({length:players},(_,index)=>{
    const seats=matches.map(m=>({m,s:m.seats.find(s=>s[by]===index)}));
    return {index,games:seats.length,officialWins:seats.filter(x=>x.s.won).length,
      sharedWinRate:mean(seats.map(({m,s})=>{
        const top=Math.max(...m.seats.map(p=>p.score));
        return s.score===top ? 1/m.seats.filter(p=>p.score===top).length : 0;
      })),
      meanScore:mean(seats.map(x=>x.s.score)),meanDeliveries:mean(seats.map(x=>x.s.deliveries)),
      meanJams:mean(seats.map(x=>x.s.jams)),meanHubInvestment:mean(seats.map(x=>x.s.hubInvestment))};
  });
}
export function validateMatch(m,o,preview) {
  assert(m.status==="completed" && m.phase==="GameOver" && count(m.mapSeed) &&
    typeof m.mapName==="string" && m.mapName.length>0 && count(m.actions) &&
    m.actions>0 && m.actions<=o.actionLimit && count(m.rounds) && m.rounds>0,"Incomplete match");
  assert(keys.every(k=>count(m[k])),"Invalid match diagnostics");
  assert(m.hubCount>0 && m.hubGrowthLevels<=4*m.hubCount && m.initialTruckCount>0,"Invalid infrastructure");
  assert(Array.isArray(m.seats) && m.seats.length===o.players &&
    m.seats.every((s,i)=>s.seat===i && s.policy==="Logistics" && Number.isSafeInteger(s.score) &&
      typeof s.won==="boolean" && count(s.openingOrder) && s.openingOrder<o.players &&
      seatKeys.every(k=>count(s[k])) && s.reputation<=120 && s.highwaysOwned<=s.roadsOwned &&
      Array.isArray(s.startingHubs) && s.startingHubs.length>0 &&
      s.startingHubs.every(h=>typeof h==="string"&&h.length>0)), "Invalid seats");
  assert(new Set(m.seats.map(s=>s.openingOrder)).size===o.players,"Invalid opening order");
  const top=Math.max(...m.seats.map(s=>s.score));
  const winner=m.seats.find(s=>s.score===top);
  assert(m.seats.every(s=>s.won===(s===winner)) && m.tied===(m.seats.filter(s=>s.score===top).length>1),"Invalid winner");
  assert(sum(m.seats.map(s=>s.startingHubs.length))===m.initialTruckCount &&
    total(m,"hubsOwned")<=m.hubCount && total(m,"jams")===m.jamStops+m.oversizedStops &&
    total(m,"tollsPaid")===total(m,"tollsEarned"),"Invalid seat conservation");
  assert(m.actualTraversals<=m.intendedTraversals && m.productionCompleted<=m.productionOutputsReleased &&
    m.productionInputsDelivered<=m.productionStarted && m.productionOutputsPending===0 &&
    m.productionInputsDelivered===m.productionOutputsReleased+m.productionOutputsDiscarded &&
    m.productionOutputsDeferred<=m.productionInputsDelivered,"Invalid traffic or chain lifecycle");
  assert(m.fleetUpgradesPurchased===0 && m.fleetUpgradeSpending===0,"Removed fleet rules leaked");
  for(const field of ["productionReleasedByKind","productionCompletedByKind"])
    assert(Array.isArray(m[field])&&m[field].length===7&&m[field].every(count),"Invalid recipe array");
  assert(sum(m.productionReleasedByKind)===m.productionOutputsReleased &&
    sum(m.productionCompletedByKind)===m.productionCompleted &&
    m.productionCompletedByKind.every((n,i)=>n<=m.productionReleasedByKind[i]&&([1,2,4].includes(i)||n===0)) &&
    m.productionReleasedByKind.every((n,i)=>[1,2,4].includes(i)||n===0),"Invalid recipes");
  assert(m.districtGrowthLevels>=m.developedDistricts && m.districtGrowthLevels<=2*m.developedDistricts &&
    m.deliveriesToDevelopedDistricts<=total(m,"deliveries"),"Invalid demand");
  if(!preview) assert(keys.filter(k=>k.startsWith("production")||k.startsWith("developed")||
    k.startsWith("district")||k==="deliveriesToDevelopedDistricts").every(k=>m[k]===0),"Preview leaked into legacy");
}

export function summarize(shards) {
  assert(Array.isArray(shards)&&shards.length===4,"Expected four difficulty shards");
  const grid=new Map(), maps=new Map(), difficulties=new Set();
  for(const shard of shards){
    assert(shard.version===1&&shard.planId===planId&&[0,1,2,3].includes(shard.difficulty)&&
      !difficulties.has(shard.difficulty)&&Array.isArray(shard.reports)&&shard.reports.length===8,"Invalid shard");
    difficulties.add(shard.difficulty);
    for(const report of shard.reports){
      const o=report.options, preview=o.magnateTrafficPolicy===1;
      assert(report.version===1 && report.mode==="Magnate" && report.policy==="Logistics" &&
        o.mode===2&&o.policy===3&&o.scenario===0&&o.mapId==="generated"&&
        o.magnateDifficulty===shard.difficulty&&[2,3,4,5].includes(o.players)&&
        [0,1].includes(o.magnateTrafficPolicy)&&flags.every(k=>o[k]===preview)&&
        o.magnateFleetUpgrades===false&&(o.magnateRotateOrder===undefined||o.magnateRotateOrder===false)&&o.firstSeed===firstSeed&&o.matches===seeds&&o.actionLimit===5000,"Invalid options");
      const key=[shard.difficulty,o.players,preview?1:0].join("/");
      assert(!grid.has(key)&&report.completed===seeds&&report.cancelled===false&&
        ["actionLimitReached","rejectedActions","noProgress","generationFailed"].every(k=>report[k]===0)&&
        Array.isArray(report.matches)&&report.matches.length===seeds,"Duplicate or incomplete cell "+key);
      report.matches.forEach((m,i)=>{
        assert(m.seed===firstSeed+i,"Seed order mismatch "+key);
        validateMatch(m,o,preview);
        const identity=[m.mapSeed,m.mapName,m.hubCount];
        assert(!maps.has(m.seed)||same(maps.get(m.seed),identity),"Map identity mismatch");
        maps.set(m.seed,identity);
      });
      grid.set(key,report.matches);
    }
  }
  const rows=[];
  for(let d=0;d<4;d++)for(let players=2;players<=5;players++){
    const a=grid.get([d,players,0].join("/")), b=grid.get([d,players,1].join("/"));
    assert(a&&b,"Missing cell");
    const paired=b.map((m,i)=>{
      const old=a[i];
      assert(m.rounds===old.rounds&&m.initialTruckCount===old.initialTruckCount&&
        same(m.seats.map(s=>s.startingHubs),old.seats.map(s=>s.startingHubs)),"Unmatched initial conditions");
      return {seed:m.seed,openingOrderMatched:same(m.seats.map(s=>s.openingOrder),old.seats.map(s=>s.openingOrder)),
        deltas:Object.fromEntries(Object.entries(metrics).map(([k,fn])=>[k,fn(m)-fn(old)]))};
    });
    function variant(matches){
      const intended=sum(matches.map(m=>m.intendedTraversals)),actual=sum(matches.map(m=>m.actualTraversals));
      return {games:seeds,ties:matches.filter(m=>m.tied).length,
        means:Object.fromEntries(Object.entries(metrics).map(([k,fn])=>[k,mean(matches.map(fn))])),
        totals:Object.fromEntries(keys.map(k=>[k,sum(matches.map(m=>m[k]))])),
        throughput:intended?actual/intended:null,
        bySeat:groups(matches,players,"seat"),byOpeningOrder:groups(matches,players,"openingOrder")};
    }
    const deltas=Object.fromEntries(Object.keys(metrics).map(k=>{
      const values=paired.map(p=>p.deltas[k]);
      return [k,{mean:mean(values),interval95:interval(values),positive:values.filter(x=>x>0).length,
        negative:values.filter(x=>x<0).length,zero:values.filter(x=>x===0).length}];
    }));
    rows.push({difficulty:d,players,pairs:seeds,openingOrderMismatches:paired.filter(p=>!p.openingOrderMatched).length,
      legacy:variant(a),preview:variant(b),deltas,paired});
  }
  return {version:1,planId,purpose:"exploratory-descriptive",games:2048,pairs:1024,rows};
}

if(process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href){
  const [folder,output]=process.argv.slice(2);
  if(!folder||!output)throw new Error("Usage: node Tools/magnate_expanded_balance.mjs <shards-dir> <summary.json>");
  const raws=Array.from({length:4},(_,i)=>readFileSync(join(folder,"shard-"+i+".json")));
  const summary={...summarize(raws.map(raw=>JSON.parse(raw))),
    head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),
    runId:process.env.GITHUB_RUN_ID??null,attempt:process.env.GITHUB_RUN_ATTEMPT??null,
    rawSha256:raws.map(raw=>createHash("sha256").update(raw).digest("hex"))};
  writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
  const lines=["## Magnate expanded balance","", "2,048 completed games / 1,024 paired seeds. Descriptive intervals; no automatic tuning.",
    "| Difficulty / players | Legacy deliveries | Preview deliveries | Delta | Jam delta | Chains / game | Opening-order mismatches |",
    "|---|---:|---:|---:|---:|---:|---:|",
    ...summary.rows.map(r=>`| ${r.difficulty} / ${r.players} | ${r.legacy.means.deliveries.toFixed(2)} | ${r.preview.means.deliveries.toFixed(2)} | ${r.deltas.deliveries.mean.toFixed(2)} | ${r.deltas.jamStops.mean.toFixed(2)} | ${r.preview.means.chainsCompleted.toFixed(2)} | ${r.openingOrderMismatches} |`)];
  console.log(lines.join("\n"));
  if(process.env.GITHUB_STEP_SUMMARY)writeFileSync(process.env.GITHUB_STEP_SUMMARY,lines.join("\n")+"\n",{flag:"a"});
}
