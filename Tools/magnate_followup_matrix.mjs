// Exact follow-up grid, same-map pairing and lifecycle guards. No balance promotion is automatic.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
const [input, output] = process.argv.slice(2);
if (!input || !output) throw new Error("Usage: node Tools/magnate_followup_matrix.mjs <matrix.json> <summary.json>");
const raw = readFileSync(input), matrix = JSON.parse(raw);
function assert(ok, message) { if (!ok) throw new Error(message); }
const count = n => Number.isSafeInteger(n) && n >= 0;
const variants = [
  {id:"Legacy",flags:"0/0/0/0",control:"Legacy"},
  {id:"Priority",flags:"1/0/0/0",control:"Legacy"},
  {id:"Chains",flags:"1/1/0/0",control:"Priority"},
  {id:"Backlog",flags:"1/1/1/0",control:"Chains"},
  {id:"Fleet",flags:"1/0/0/1",control:"Priority"}
];
assert(matrix.version === 1 && matrix.planId === "stage10-magnate-followup-v1" &&
  Array.isArray(matrix.reports) && matrix.reports.length === 20, "Invalid matrix identity or count");
const grid = new Map(), maps = new Map();
for (const report of matrix.reports) {
  const o = report.options;
  assert(o.mode === 2 && o.policy === 3 && o.scenario === 0 && o.mapId === "generated" &&
    [1,2].includes(o.magnateDifficulty) && [2,5].includes(o.players) &&
    [o.magnateProductionChains,o.magnateProductionBacklog,o.magnateFleetUpgrades].every(v=>typeof v==="boolean") &&
    o.firstSeed === 13000 && o.matches === 8 && o.actionLimit === 5000, "Invalid experiment options");
  const flags = [o.magnateTrafficPolicy,Number(o.magnateProductionChains),Number(o.magnateProductionBacklog),Number(o.magnateFleetUpgrades)].join("/");
  const variant = variants.find(v=>v.flags===flags);
  assert(variant,"Unknown option combination");
  const key = [o.magnateDifficulty,o.players,variant.id].join("/");
  assert(!grid.has(key) && report.completed === 8 && !report.cancelled &&
    report.matches.length === 8 && report.matches.every((m,i)=>m.seed === 13000+i && m.status === "completed"),
    "Duplicate or incomplete cell " + key);
  for (const m of report.matches) {
    const mapKey = String(m.seed);
    assert(count(m.mapSeed) && typeof m.mapName === "string" && m.mapName.length > 0, "Invalid generated map");
    const identity = JSON.stringify([m.mapSeed,m.mapName]);
    if (maps.has(mapKey)) assert(maps.get(mapKey) === identity, "Generated map mismatch " + mapKey);
    else maps.set(mapKey,identity);
    assert(m.seats.length === o.players && m.seats.every((s,i)=>s.seat === i && count(s.deliveries) && Number.isFinite(s.score)), "Invalid seats");
    assert(["intendedTraversals","actualTraversals","overloadedRoadRounds","jamStops","oversizedStops",
      "productionStarted","productionInputsDelivered","productionOutputsReleased","productionCompleted",
      "productionOutputsDiscarded","productionOutputsDeferred","productionOutputsPending",
      "fleetUpgradesPurchased","fleetUpgradeSpending"].every(k=>count(m[k])), "Invalid diagnostics");
    assert(m.actualTraversals <= m.intendedTraversals && m.productionCompleted <= m.productionOutputsReleased &&
      m.productionOutputsPending === 0 && m.productionInputsDelivered === m.productionOutputsReleased + m.productionOutputsDiscarded &&
      m.productionInputsDelivered <= m.productionStarted && m.productionOutputsDeferred <= m.productionInputsDelivered,
      "Invalid lifecycle or traffic counts");
    assert(m.fleetUpgradeSpending === 4*m.fleetUpgradesPurchased && m.fleetUpgradesPurchased <= 5*o.players,"Invalid fleet spending");
    if (!o.magnateProductionChains) assert(m.productionStarted === 0, "Production leaked into control");
    if (!o.magnateProductionBacklog) assert(m.productionOutputsDeferred === 0, "Backlog leaked into control");
    if (!o.magnateFleetUpgrades) assert(m.fleetUpgradesPurchased === 0, "Fleet upgrade leaked into control");
  }
  grid.set(key,report);
}
const rows = [];
for (const difficulty of [1,2]) for (const players of [2,5]) for (const variant of variants) {
  const key = [difficulty,players,variant.id].join("/");
  const report = grid.get(key), baseline = grid.get([difficulty,players,variant.control].join("/"));
  assert(report && baseline, "Missing " + key);
  const mean = (r, fn) => r.matches.reduce((n,m)=>n+fn(m),0)/r.matches.length;
  const deliveries = m=>m.seats.reduce((n,s)=>n+s.deliveries,0);
  const score = m=>m.seats.reduce((n,s)=>n+s.score,0)/m.seats.length;
  const total = field=>report.matches.reduce((n,m)=>n+m[field],0);
  const intended=total("intendedTraversals"), actual=total("actualTraversals");
  const paired = report.matches.map((m,i)=>({seed:m.seed,deliveryDelta:deliveries(m)-deliveries(baseline.matches[i]),
    jamStopDelta:m.jamStops-baseline.matches[i].jamStops,scoreDelta:score(m)-score(baseline.matches[i])}));
  rows.push({key,control:variant.control,games:8,deliveryMean:mean(report,deliveries),
    deliveryDelta:mean(report,deliveries)-mean(baseline,deliveries),
    positiveDeliverySeeds:paired.filter(p=>p.deliveryDelta>0).length,
    reducedJamSeeds:paired.filter(p=>p.jamStopDelta<0).length,
    meanSeatScore:mean(report,score),scoreDelta:mean(report,score)-mean(baseline,score),
    intended,actual,throughput:intended?actual/intended:null,overloadedRoadRounds:total("overloadedRoadRounds"),
    jamStops:total("jamStops"),oversizedStops:total("oversizedStops"),productionStarted:total("productionStarted"),
    productionInputsDelivered:total("productionInputsDelivered"),productionOutputsReleased:total("productionOutputsReleased"),
    productionCompleted:total("productionCompleted"),productionOutputsDiscarded:total("productionOutputsDiscarded"),
    productionOutputsDeferred:total("productionOutputsDeferred"),fleetUpgradesPurchased:total("fleetUpgradesPurchased"),
    fleetUpgradeSpending:total("fleetUpgradeSpending"),paired});
}
const summary = {version:1,planId:matrix.planId,purpose:"exploratory-descriptive",games:160,
  head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),runId:process.env.GITHUB_RUN_ID??null,
  attempt:process.env.GITHUB_RUN_ATTEMPT??null,rawSha256:createHash("sha256").update(raw).digest("hex"),rows};
writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
console.log("Verified Magnate follow-up:",summary.games,"games;",rows.length,"cells");
for (const row of rows) console.log(row.key, "control",row.control,"delivery delta",row.deliveryDelta.toFixed(2),"positive seeds",row.positiveDeliverySeeds,"jam stops",row.jamStops,"completed chains",row.productionCompleted,"upgrades",row.fleetUpgradesPurchased);
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY,[
  "## Magnate follow-up — descriptive results only","","160 completed games, same requested/generated map seeds; no default rule changes.",
  "| Difficulty/seats/variant | Control | Deliveries/game | Delta | Positive seeds | Jam stops | Chains completed | Fleet upgrades |",
  "|---|---|---:|---:|---:|---:|---:|---:|",...rows.map(r=>`| ${r.key} | ${r.control} | ${r.deliveryMean.toFixed(2)} | ${r.deliveryDelta.toFixed(2)} | ${r.positiveDeliverySeeds}/8 | ${r.jamStops} | ${r.productionCompleted} | ${r.fleetUpgradesPurchased} |`),""
].join("\n"),{flag:"a"});
