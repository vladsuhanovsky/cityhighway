// Stage 10: exact 2x2 factorial grid, with matched seeds and production/demand conservation.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
const [input, output] = process.argv.slice(2);
if (!input || !output) throw new Error("Usage: node Tools/magnate_city_demand_matrix.mjs <matrix.json> <summary.json>");
const raw = readFileSync(input), matrix = JSON.parse(raw);
function assert(ok, message) { if (!ok) throw new Error(message); }
const count = n => Number.isSafeInteger(n) && n >= 0;
const sum = values => values.reduce((a,b)=>a+b,0);
const variants = [
  {id:"Control",specialized:false,demand:false},
  {id:"Specialized",specialized:true,demand:false},
  {id:"Demand",specialized:false,demand:true},
  {id:"Combined",specialized:true,demand:true}
];
assert(matrix.version === 1 && matrix.planId === "stage10-magnate-city-demand-v1" &&
  Array.isArray(matrix.reports) && matrix.reports.length === 16, "Invalid matrix identity or count");
const grid = new Map(), maps = new Map();
for (const report of matrix.reports) {
  const o = report.options;
  assert(o.mode === 2 && o.policy === 3 && o.scenario === 0 && o.mapId === "generated" &&
    [1,2].includes(o.magnateDifficulty) && [2,5].includes(o.players) &&
    o.magnateTrafficPolicy === 1 && o.magnateProductionChains === true && o.magnateProductionBacklog === true &&
    o.magnateFleetUpgrades === false && typeof o.magnateSpecializedProduction === "boolean" &&
    typeof o.magnateDynamicCityDemand === "boolean" &&
    o.firstSeed === 14000 && o.matches === 6 && o.actionLimit === 5000, "Invalid experiment options");
  const variant = variants.find(v=>v.specialized===o.magnateSpecializedProduction && v.demand===o.magnateDynamicCityDemand);
  const key = [o.magnateDifficulty,o.players,variant.id].join("/");
  assert(!grid.has(key) && report.completed === 6 && !report.cancelled &&
    report.matches.length === 6 && report.matches.every((m,i)=>m.seed === 14000+i && m.status === "completed"),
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
      "fleetUpgradesPurchased","fleetUpgradeSpending","developedDistricts","districtGrowthLevels",
      "deliveriesToDevelopedDistricts"].every(k=>count(m[k])), "Invalid diagnostics");
    assert(m.actualTraversals <= m.intendedTraversals && m.productionCompleted <= m.productionOutputsReleased &&
      m.productionOutputsPending === 0 && m.productionInputsDelivered === m.productionOutputsReleased + m.productionOutputsDiscarded &&
      m.productionInputsDelivered <= m.productionStarted && m.productionOutputsDeferred <= m.productionInputsDelivered,
      "Invalid lifecycle or traffic counts");
    assert(m.fleetUpgradesPurchased === 0 && m.fleetUpgradeSpending === 0, "Fleet leaked into experiment");
    for (const field of ["productionReleasedByKind","productionCompletedByKind"])
      assert(Array.isArray(m[field]) && m[field].length === 7 && m[field].every(count), "Invalid recipe array " + field);
    assert(sum(m.productionReleasedByKind) === m.productionOutputsReleased &&
      sum(m.productionCompletedByKind) === m.productionCompleted, "Recipe totals mismatch");
    for (let i=0;i<7;i++) {
      assert(m.productionCompletedByKind[i] <= m.productionReleasedByKind[i], "Completed recipe exceeds released");
      if (i !== 4 && (!variant.specialized || ![1,2].includes(i)))
        assert(m.productionReleasedByKind[i] === 0,"Recipe leaked outside variant");
    }
    assert(m.districtGrowthLevels >= m.developedDistricts && m.districtGrowthLevels <= 2*m.developedDistricts &&
      m.deliveriesToDevelopedDistricts <= sum(m.seats.map(s=>s.deliveries)), "Invalid district growth");
    if (!variant.demand) assert(m.developedDistricts === 0 && m.districtGrowthLevels === 0 &&
      m.deliveriesToDevelopedDistricts === 0, "Demand leaked into control");
  }
  grid.set(key,report);
}
const rows = [];
for (const difficulty of [1,2]) for (const players of [2,5]) for (const variant of variants) {
  const key = [difficulty,players,variant.id].join("/");
  const report = grid.get(key), baseline = grid.get([difficulty,players,"Control"].join("/"));
  assert(report && baseline, "Missing " + key);
  const mean = (r, fn) => sum(r.matches.map(fn))/r.matches.length;
  const deliveries = m=>sum(m.seats.map(s=>s.deliveries));
  const score = m=>sum(m.seats.map(s=>s.score))/m.seats.length;
  const total = field=>sum(report.matches.map(m=>m[field]));
  const intended=total("intendedTraversals"), actual=total("actualTraversals");
  const paired = report.matches.map((m,i)=>({seed:m.seed,deliveryDelta:deliveries(m)-deliveries(baseline.matches[i]),
    jamStopDelta:m.jamStops-baseline.matches[i].jamStops,scoreDelta:score(m)-score(baseline.matches[i])}));
  rows.push({key,games:6,deliveryMean:mean(report,deliveries),deliveryDelta:mean(report,deliveries)-mean(baseline,deliveries),
    positiveDeliverySeeds:paired.filter(p=>p.deliveryDelta>0).length,
    meanSeatScore:mean(report,score),scoreDelta:mean(report,score)-mean(baseline,score),
    intended,actual,throughput:intended?actual/intended:null,overloadedRoadRounds:total("overloadedRoadRounds"),
    jamStops:total("jamStops"),oversizedStops:total("oversizedStops"),productionStarted:total("productionStarted"),
    productionInputsDelivered:total("productionInputsDelivered"),productionOutputsReleased:total("productionOutputsReleased"),
    productionCompleted:total("productionCompleted"),productionOutputsDiscarded:total("productionOutputsDiscarded"),
    productionOutputsDeferred:total("productionOutputsDeferred"),
    productionReleasedByKind:Array.from({length:7},(_,i)=>sum(report.matches.map(m=>m.productionReleasedByKind[i]))),
    productionCompletedByKind:Array.from({length:7},(_,i)=>sum(report.matches.map(m=>m.productionCompletedByKind[i]))),
    developedDistricts:total("developedDistricts"),districtGrowthLevels:total("districtGrowthLevels"),
    deliveriesToDevelopedDistricts:total("deliveriesToDevelopedDistricts"),paired});
}
const summary = {version:1,planId:matrix.planId,purpose:"exploratory-descriptive",games:96,
  head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),runId:process.env.GITHUB_RUN_ID??null,
  attempt:process.env.GITHUB_RUN_ATTEMPT??null,rawSha256:createHash("sha256").update(raw).digest("hex"),rows};
writeFileSync(output,JSON.stringify(summary,null,2)+"\n",{flag:"wx"});
console.log("Verified Magnate city demand:",summary.games,"games;",rows.length,"cells");
for (const row of rows) console.log(row.key,"deliveries",row.deliveryMean.toFixed(2),"delta",row.deliveryDelta.toFixed(2),"chains",row.productionCompleted,"district levels",row.districtGrowthLevels);
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY,[
  "## Magnate city demand — descriptive results only","","96 completed games; no default rule changes.",
  "| Difficulty/seats/variant | Deliveries/game | Delta vs control | Chains completed | District levels |",
  "|---|---:|---:|---:|---:|",...rows.map(r=>`| ${r.key} | ${r.deliveryMean.toFixed(2)} | ${r.deliveryDelta.toFixed(2)} | ${r.productionCompleted} | ${r.districtGrowthLevels} |`),""
].join("\n"),{flag:"a"});
