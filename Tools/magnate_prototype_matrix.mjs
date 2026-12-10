// Exact grid and same-generated-map guard for the Stage 10 exploratory prototype.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
const [input, output] = process.argv.slice(2);
if (!input || !output) throw new Error("Usage: node Tools/magnate_prototype_matrix.mjs <matrix.json> <summary.json>");
const raw = readFileSync(input), matrix = JSON.parse(raw);
function assert(ok, message) { if (!ok) throw new Error(message); }
const count = n => Number.isSafeInteger(n) && n >= 0;
assert(matrix.version === 1 && matrix.planId === "stage10-magnate-prototype-v1" &&
  Array.isArray(matrix.reports) && matrix.reports.length === 16, "Invalid matrix identity or count");
const grid = new Map(), maps = new Map();
for (const report of matrix.reports) {
  const o = report.options;
  assert(o.mode === 2 && o.policy === 3 && o.scenario === 0 && o.mapId === "generated" &&
    [1,2].includes(o.magnateDifficulty) && [2,5].includes(o.players) &&
    [0,1].includes(o.magnateTrafficPolicy) && typeof o.magnateProductionChains === "boolean" &&
    o.firstSeed === 12000 && o.matches === 4 && o.actionLimit === 5000, "Invalid experiment options");
  const key = [o.magnateDifficulty,o.players,o.magnateTrafficPolicy,Number(o.magnateProductionChains)].join("/");
  assert(!grid.has(key) && report.completed === 4 && !report.cancelled &&
    report.matches.length === 4 && report.matches.every((m,i)=>m.seed === 12000+i && m.status === "completed"),
    "Duplicate or incomplete cell " + key);
  for (const m of report.matches) {
    const mapKey = String(m.seed);
    assert(count(m.mapSeed) && typeof m.mapName === "string" && m.mapName.length > 0, "Invalid generated map");
    const identity = JSON.stringify([m.mapSeed,m.mapName]);
    if (maps.has(mapKey)) assert(maps.get(mapKey) === identity, "Generated map mismatch " + mapKey);
    else maps.set(mapKey,identity);
    assert(m.seats.length === o.players && m.seats.every((s,i)=>s.seat === i && count(s.deliveries) && Number.isFinite(s.score)), "Invalid seats");
    assert(["intendedTraversals","actualTraversals","overloadedRoadRounds","jamStops","oversizedStops",
      "productionStarted","productionInputsDelivered","productionOutputsReleased","productionCompleted","productionOutputsDiscarded"].every(k=>count(m[k])), "Invalid diagnostics");
    assert(m.actualTraversals <= m.intendedTraversals && m.productionCompleted <= m.productionOutputsReleased &&
      m.productionInputsDelivered === m.productionOutputsReleased + m.productionOutputsDiscarded &&
      m.productionInputsDelivered <= m.productionStarted, "Invalid lifecycle or traffic counts");
    if (!o.magnateProductionChains) assert(m.productionStarted === 0, "Production leaked into control");
  }
  grid.set(key,report);
}
const rows = [];
for (const difficulty of [1,2]) for (const players of [2,5]) for (const traffic of [0,1]) for (const production of [0,1]) {
  const key = [difficulty,players,traffic,production].join("/");
  const report = grid.get(key), baseline = grid.get([difficulty,players,0,0].join("/"));
  assert(report && baseline, "Missing " + key);
  const mean = (r, fn) => r.matches.reduce((n,m)=>n+fn(m),0)/r.matches.length;
  const deliveries = m=>m.seats.reduce((n,s)=>n+s.deliveries,0);
  const score = m=>m.seats.reduce((n,s)=>n+s.score,0)/m.seats.length;
  const total = field=>report.matches.reduce((n,m)=>n+m[field],0);
  const intended=total("intendedTraversals"), actual=total("actualTraversals");
  rows.push({key,games:4,deliveryMean:mean(report,deliveries),deliveryDelta:mean(report,deliveries)-mean(baseline,deliveries),
    meanSeatScore:mean(report,score),scoreDelta:mean(report,score)-mean(baseline,score),
    intended,actual,throughput:intended?actual/intended:null,overloadedRoadRounds:total("overloadedRoadRounds"),
    jamStops:total("jamStops"),oversizedStops:total("oversizedStops"),productionStarted:total("productionStarted"),
    productionInputsDelivered:total("productionInputsDelivered"),productionOutputsReleased:total("productionOutputsReleased"),
    productionCompleted:total("productionCompleted"),productionOutputsDiscarded:total("productionOutputsDiscarded")});
}
const summary = {version:1,planId:matrix.planId,purpose:"exploratory-descriptive",games:64,
  head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),runId:process.env.GITHUB_RUN_ID??null,
  attempt:process.env.GITHUB_RUN_ATTEMPT??null,rawSha256:createHash("sha256").update(raw).digest("hex"),rows};
writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
console.log("Verified Magnate prototype:",summary.games,"games;",rows.length,"cells");
for (const row of rows) console.log(row.key, "deliveries",row.deliveryMean.toFixed(2),"delta",row.deliveryDelta.toFixed(2),"jam stops",row.jamStops,"completed chains",row.productionCompleted);
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY,[
  "## Magnate prototype — descriptive results only","","64 completed games, same requested/generated map seeds; no production rule change.",
  "| Difficulty/seats/traffic/production | Deliveries/game | Delta vs legacy | Intended/actual crossings | Jam stops | Chains completed |",
  "|---|---:|---:|---:|---:|---:|",...rows.map(r=>`| ${r.key} | ${r.deliveryMean.toFixed(2)} | ${r.deliveryDelta.toFixed(2)} | ${r.intended}/${r.actual} | ${r.jamStops} | ${r.productionCompleted} |`),""
].join("\n"),{flag:"a"});
