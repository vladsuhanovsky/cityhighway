import { readFileSync,writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { pathToFileURL } from "node:url";
import { join } from "node:path";
import { metrics,interval,groups,validateMatch } from "./magnate_expanded_balance.mjs";

export const planId="stage10-magnate-order-heldout-v1";
const assert=(ok,message)=>{if(!ok)throw new Error(message);};
const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
const mean=a=>a.reduce((x,y)=>x+y,0)/a.length;
const flags=["magnateProductionChains","magnateProductionBacklog","magnateSpecializedProduction","magnateDynamicCityDemand"];
const share=(m,rank)=>{
  const top=Math.max(...m.seats.map(s=>s.score));
  return m.seats.find(s=>s.openingOrder===rank).score===top ? 1/m.seats.filter(s=>s.score===top).length:0;
};
const describe=values=>({mean:mean(values),interval95:interval(values),positive:values.filter(x=>x>0).length,
  negative:values.filter(x=>x<0).length,zero:values.filter(x=>x===0).length});
const scoreSpread=m=>Math.max(...m.seats.map(s=>s.score))-Math.min(...m.seats.map(s=>s.score));

export function summarizeOrder(shards){
  assert(Array.isArray(shards)&&shards.length===4,"Expected four shards");
  const grid=new Map(), maps=new Map(), seen=new Set();
  for(const shard of shards){
    assert(shard.version===1&&shard.planId===planId&&[0,1,2,3].includes(shard.difficulty)&&
      !seen.has(shard.difficulty)&&Array.isArray(shard.reports)&&shard.reports.length===4,"Invalid shard");
    seen.add(shard.difficulty);
    for(const report of shard.reports){
      const o=report.options;
      assert(report.version===1&&report.mode==="Magnate"&&report.policy==="Logistics"&&
        o.mode===2&&o.policy===3&&o.scenario===0&&o.mapId==="generated"&&
        o.magnateDifficulty===shard.difficulty&&[3,5].includes(o.players)&&
        o.magnateTrafficPolicy===1&&flags.every(k=>o[k]===true)&&
        o.magnateFleetUpgrades===false&&typeof o.magnateRotateOrder==="boolean"&&
        o.firstSeed===16100&&o.matches===32&&o.actionLimit===5000,"Invalid order options");
      const key=[shard.difficulty,o.players,+o.magnateRotateOrder].join("/");
      assert(!grid.has(key)&&report.completed===32&&report.cancelled===false&&
        ["actionLimitReached","rejectedActions","noProgress","generationFailed"].every(k=>report[k]===0)&&
        Array.isArray(report.matches)&&report.matches.length===32,"Incomplete or duplicate order cell");
      report.matches.forEach((m,i)=>{
        assert(m.seed===16100+i,"Seed order mismatch");
        validateMatch(m,o,true);
        const identity=[m.mapSeed,m.mapName,m.hubCount];
        assert(!maps.has(m.seed)||same(maps.get(m.seed),identity),"Map mismatch");
        maps.set(m.seed,identity);
      });
      grid.set(key,report.matches);
    }
  }
  const rows=[];
  for(let difficulty=0;difficulty<4;difficulty++)for(const players of [3,5]){
    const a=grid.get([difficulty,players,0].join("/")), b=grid.get([difficulty,players,1].join("/"));
    assert(a&&b,"Missing order comparison");
    const paired=b.map((m,i)=>{
      const old=a[i];
      assert(m.rounds===old.rounds&&m.initialTruckCount===old.initialTruckCount&&
        same(m.seats.map(s=>[s.startingHubs,s.openingOrder]),old.seats.map(s=>[s.startingHubs,s.openingOrder])),
        "Unmatched initial order or hub placement");
      return {seed:m.seed,secondShareCatchUp:share(old,1),secondShareRotation:share(m,1),
        deltas:Object.fromEntries(Object.entries({...metrics,scoreSpread}).map(([k,fn])=>[k,fn(m)-fn(old)]))};
    });
    const variant=matches=>({games:32,means:Object.fromEntries(Object.entries({...metrics,scoreSpread}).map(([k,fn])=>[k,mean(matches.map(fn))])),
      bySeat:groups(matches,players,"seat"),byOpeningOrder:groups(matches,players,"openingOrder"),
      secondShareExcess:describe(matches.map(m=>share(m,1)-1/players))});
    rows.push({difficulty,players,pairs:32,catchUp:variant(a),rotation:variant(b),
      secondShareDelta:describe(paired.map(p=>p.secondShareRotation-p.secondShareCatchUp)),
      deltas:Object.fromEntries(Object.keys(paired[0].deltas).map(k=>[k,describe(paired.map(p=>p.deltas[k]))])),paired});
  }
  // Aggregate difficulty strata by common seed: not 128 independent maps.
  const pooled=[3,5].map(players=>{
    const cells=rows.filter(r=>r.players===players);
    const perSeed=Array.from({length:32},(_,i)=>({
      catchUp:mean(cells.map(r=>r.paired[i].secondShareCatchUp)),
      rotation:mean(cells.map(r=>r.paired[i].secondShareRotation))}));
    return {players,distinctSeeds:32,catchUpSecondExcess:describe(perSeed.map(p=>p.catchUp-1/players)),
      rotationSecondExcess:describe(perSeed.map(p=>p.rotation-1/players)),
      secondShareDelta:describe(perSeed.map(p=>p.rotation-p.catchUp))};
  });
  return {version:1,planId,purpose:"heldout-descriptive-order-counterfactual",games:512,pairs:256,rows,pooled};
}
if(process.argv[1]&&import.meta.url===pathToFileURL(process.argv[1]).href){
  const [folder,output]=process.argv.slice(2);
  if(!folder||!output)throw new Error("Usage: node Tools/magnate_order_confirmation.mjs <shards-dir> <summary.json>");
  const raws=Array.from({length:4},(_,i)=>readFileSync(join(folder,"shard-"+i+".json")));
  const summary={...summarizeOrder(raws.map(raw=>JSON.parse(raw))),
    head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),
    runId:process.env.GITHUB_RUN_ID??null,attempt:process.env.GITHUB_RUN_ATTEMPT??null,
    rawSha256:raws.map(raw=>createHash("sha256").update(raw).digest("hex"))};
  writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
  const lines=["## Held-out Magnate turn-order experiment","",
    "512 games; paired counterfactual, no automatic rule change.",
    "| Difficulty / players | Second share catch-up | Rotation | Delta deliveries | Delta jams | Delta score spread |",
    "|---|---:|---:|---:|---:|---:|",...summary.rows.map(r=>`| ${r.difficulty} / ${r.players} | ${(r.catchUp.byOpeningOrder[1].sharedWinRate*100).toFixed(1)}% | ${(r.rotation.byOpeningOrder[1].sharedWinRate*100).toFixed(1)}% | ${r.deltas.deliveries.mean.toFixed(2)} | ${r.deltas.jamStops.mean.toFixed(2)} | ${r.deltas.scoreSpread.mean.toFixed(2)} |`)];
  console.log(lines.join("\n"));
  if(process.env.GITHUB_STEP_SUMMARY)writeFileSync(process.env.GITHUB_STEP_SUMMARY,lines.join("\n")+"\n",{flag:"a"});
}
