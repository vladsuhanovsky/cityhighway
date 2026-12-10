// Offline, laboratory-only evidence evaluation. No gameplay settings are written.
import { readFileSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

function assert(ok, message) { if (!ok) throw new Error(message); }

function signP(values) {
  const pos = values.filter(x => x > 0).length, neg = values.filter(x => x < 0).length;
  const n = pos + neg;
  if (!n) return 1;
  let logProbability = -n * Math.LN2, sum = Math.exp(logProbability);
  for (let k = 1; k <= Math.min(pos, neg); k++) {
    logProbability += Math.log(n - k + 1) - Math.log(k);
    sum += Math.exp(logProbability);
  }
  return Math.min(1, 2 * sum);
}

function holm(rows) {
  const ordered = [...rows].sort((a,b) => a.p - b.p || a.key.localeCompare(b.key));
  let previous = 0;
  for (let i=0;i<ordered.length;i++) {
    previous = Math.max(previous, Math.min(1, ordered[i].p * (ordered.length-i)));
    ordered[i].adjustedP = previous;
  }
}

function mean(values) { return values.length ? values.reduce((a,b)=>a+b,0)/values.length : null; }
const scenarioCodes = {Standard:0,Winter:1,GreaterMoscow:2,RepairYear:3,Elections:4,SupplySeason:5};
const statuses = new Set(["completed","action-limit","action-rejected","no-progress","generation-failed"]);
function near(a,b) { return Number.isFinite(a) && Number.isFinite(b) && Math.abs(a-b)<1e-6; }
function numericCsv(value) { return typeof value==="string" && value.trim()!=="" ? Number(value) : NaN; }
const diagnosticFields=["contractsCompleted","contractsFailed","tollsPaid","tollsEarned","jamCost","influence"];
function diagnosticMeans(rows) {
  return Object.fromEntries(diagnosticFields.map(k=>[k,rows.length && rows.every(r=>Number.isFinite(r.diagnostics?.[k])) ? mean(rows.map(r=>r.diagnostics[k])) : null]));
}
function rotationMetrics(row, players, challenger, smartSeat, limit, label) {
  assert(Number.isInteger(row.actions) && row.actions>=0 && row.actions<=limit && Number.isInteger(row.turns) && row.turns>=0, label+": invalid action or turn count");
  assert(Array.isArray(row.seats) && row.seats.length===players && row.seats.every((seat,i)=>seat.seat===i && seat.policy===(i===smartSeat?challenger:"Smart") && Number.isSafeInteger(seat.score) && typeof seat.won==="boolean"),label+": invalid seats or policies");
  const winners=row.seats.filter(seat=>seat.won).length;
  assert(winners>0 && row.tied===(winners>1),label+": invalid winner count");
  const smart=row.seats[smartSeat];
  const others=row.seats.filter((_,i)=>i!==smartSeat);
  const diagnostics={};
  for(const k of diagnosticFields){
    const present=row.seats.some(s=>Object.hasOwn(s,k));
    assert(!present || row.seats.every(s=>Number.isSafeInteger(s[k]) && (k==="influence" || s[k]>=0)),label+": invalid diagnostic "+k);
    diagnostics[k]=present?smart[k]-mean(others.map(s=>s[k])):null;
  }
  return {score:smart.score-mean(others.map(seat=>seat.score)),win:smart.won?1/winners:0,actions:row.actions,turns:row.turns,diagnostics};
}
function validatePlan(plan, threshold=plan?.minimumMeanScoreEffect) {
  assert(plan && plan.version===1 && typeof plan.id==="string" && plan.id.length>0 && plan.minimumMeanScoreEffect===threshold && plan.actionLimit>=1 && plan.actionLimit<=5000 && Number.isInteger(plan.actionLimit), "invalid plan or threshold");
  assert(plan.purpose===undefined || plan.purpose==="exploratory", "invalid plan purpose");
  for (const name of ["maps","scenarios","seats","variants","firstSeeds"]) assert(Array.isArray(plan[name]) && plan[name].length>0 && new Set(plan[name]).size===plan[name].length,"invalid plan "+name);
  assert(plan.maps.every(v=>typeof v==="string" && /^[A-Za-z0-9_-]+$/.test(v)) && plan.scenarios.every(v=>Object.hasOwn(scenarioCodes,v)) && plan.seats.every(v=>Number.isInteger(v)&&v>=2&&v<=5) && plan.variants.includes("Standard") && plan.variants.some(v=>v!=="Standard") && plan.variants.every(v=>(plan.purpose==="exploratory"?["Standard","CompactNetworks","OwnRoads","ReserveBuilder","Expansionist","RiskAverse","NoTrades","NoUpgrades","MinimumContracts","BlindResources"]:["Standard","CompactNetworks","OwnRoads"]).includes(v)), "invalid plan cells");
  assert(plan.firstSeeds.length>=3 && plan.firstSeeds.every(v=>Number.isSafeInteger(v)&&v>=0&&v+plan.blocks-1<=2147483647) && Number.isInteger(plan.blocks)&&plan.blocks>=8&&plan.blocks*Math.max(...plan.seats)<=64, "invalid plan ranges");
  const expected=[];
  for(const map of plan.maps) for(const scenario of plan.scenarios) for(const players of plan.seats) for(const variant of plan.variants) expected.push([map,scenario,players,variant].join("/"));
  assert(expected.length<=32, "plan matrix too large");
  const ordered=[...plan.firstSeeds].sort((a,b)=>a-b);
  assert(ordered.every((seed,i)=>i===0 || ordered[i-1]+plan.blocks<=seed), "overlapping plan seed ranges");
  assert(Number.isFinite(threshold) && threshold>0, "invalid minimum effect");
  return expected;
}
function verifyMatrix(matrix, plan) {
  const expected=validatePlan(plan);
  assert(plan.firstSeeds.includes(matrix.first)&&matrix.count===plan.blocks&&matrix.cells.size===expected.length&&expected.every(k=>matrix.cells.has(k)&&matrix.cells.get(k).actionLimit===plan.actionLimit), "matrix does not match plan");
}
function verifyPlan(matrices, plan, threshold) {
  validatePlan(plan,threshold);
  assert(matrices.length===plan.firstSeeds.length && new Set(matrices.map(m=>m.first)).size===matrices.length, "plan matrix count mismatch");
  for(const matrix of matrices) verifyMatrix(matrix,plan);
}

function parseMatrix(csv, load, label) {
  const header = "map,scenario,players,variant,first_seed,blocks,completed_blocks,completed_matches,win_share,mean_score,lower95,upper95,interval,report";
  const lines=csv.trim().split(/\r?\n/);
  assert(lines.shift() === header, `${label}: unexpected summary.csv header`);
  const cells=new Map();
  let range;
  for (const line of lines) {
    const parts=line.split(",");
    assert(parts.length===14, `${label}: invalid CSV row`);
    const [map,scenario,playerText,variant,seedText,countText,completedText,matchText,winText,scoreText,lowerText,upperText,interval,file]=parts;
    const ints=[playerText,seedText,countText,completedText,matchText];
    assert(ints.every(s=>/^\d+$/.test(s)), `${label}: invalid integer`);
    const [players,first,count,completed,matchCount]=ints.map(Number);
    assert([players,first,count,completed,matchCount].every(Number.isSafeInteger) && players>=2 && players<=5 && count>=1 && count*players<=64 && first+count-1<=2147483647 && completed<=count && matchCount<=count*players, `${label}: invalid range or counts`);
    assert(/^[A-Za-z0-9_-]+$/.test(map) && /^[A-Za-z0-9_-]+$/.test(scenario) && ["Standard","CompactNetworks","OwnRoads","ReserveBuilder","Expansionist","RiskAverse","NoTrades","NoUpgrades","MinimumContracts","BlindResources"].includes(variant),`${label}: invalid cell`);
    assert(file===`${map}-${scenario}-${players}-${variant}.json`, `${label}: unexpected report filename`);
    const key=`${map}/${scenario}/${players}/${variant}`;
    assert(!cells.has(key), `${label}: duplicate ${key}`);
    const report=load(file), options=report.options;
    assert(report.format==="cityhighways-balance-paired" && report.version===1 && options && options.mode===0 && options.policy===1 && options.mapId===map && options.players===players && options.firstSeed===first && options.matches===count && Object.hasOwn(scenarioCodes,scenario) && options.scenario===scenarioCodes[scenario] && Number.isInteger(options.actionLimit) && options.actionLimit>=1 && options.actionLimit<=5000 && report.challengerPolicy===`Smart-${variant}` && report.opponentPolicy==="Smart", `${label}: incompatible report ${key}`);
    const adjustment={Standard:[null,0],CompactNetworks:["Lambda",1.1],OwnRoads:["ForeignCost",3.5],ReserveBuilder:["PieceReserve",4],Expansionist:["PieceReserve",0],RiskAverse:["UseLuck",0],NoTrades:["UseTrades",0],NoUpgrades:["UseUpgrades",0],MinimumContracts:["MinimumContractsOnly",1],BlindResources:["PreferBlindResources",1]}[variant];
    assert((adjustment[0]===null ? !report.adjustedParameter : report.adjustedParameter===adjustment[0]) && Number.isFinite(report.adjustedValue) && Math.abs(report.adjustedValue-adjustment[1])<1e-6, `${label}: unexpected variant parameter ${key}`);
    assert(Array.isArray(report.blocks) && report.blocks.length<=count && typeof report.cancelled==="boolean" && report.cancelled===(report.blocks.length!==count), `${label}: invalid blocks ${key}`);
    let finishedMatches=0; const complete=[];
    for (let i=0;i<report.blocks.length;i++) {
      const block=report.blocks[i];
      assert(block.seed===first+i && Array.isArray(block.rotations) && block.rotations.length===players && block.rotations.every(row=>row.seed===block.seed && statuses.has(row.status)), `${label}: invalid rotations ${key}`);
      const n=block.rotations.filter(row=>row.status==="completed").length;
      finishedMatches+=n;
      assert(block.complete===(n===players),`${label}: inconsistent completion ${key}`);
      if (block.complete) {
        assert(Number.isFinite(block.scoreDifference) && Number.isFinite(block.smartWinShare) && block.smartWinShare>=0 && block.smartWinShare<=1, `${label}: invalid block metrics ${key}`);
        const metrics=block.rotations.map((row,seat)=>rotationMetrics(row,players,report.challengerPolicy,seat,options.actionLimit,key));
        const score=mean(metrics.map(v=>v.score)), win=mean(metrics.map(v=>v.win));
        assert(near(score,block.scoreDifference)&&near(win,block.smartWinShare),key+": inconsistent rotation metrics");
        complete.push({score,win,actions:mean(metrics.map(v=>v.actions)),turns:mean(metrics.map(v=>v.turns)),diagnostics:diagnosticMeans(metrics)});
      }
    }
    assert(completed===complete.length && completed===report.completedBlocks && matchCount===finishedMatches && matchCount===report.completedMatches,`${label}: inconsistent totals ${key}`);
    if (complete.length) {
      assert(Number.isFinite(report.meanScoreDifference) && Math.abs(report.meanScoreDifference-mean(complete.map(b=>b.score)))<1e-6 && Number.isFinite(report.meanSmartWinShare) && Math.abs(report.meanSmartWinShare-mean(complete.map(b=>b.win)))<1e-6, `${label}: inconsistent means ${key}`);
    }
    assert(complete.length ? near(numericCsv(winText),report.meanSmartWinShare)&&near(numericCsv(scoreText),report.meanScoreDifference) : winText===""&&scoreText==="", key+": inconsistent CSV means");
    assert(report.hasScoreInterval===(complete.length>=2),key+": inconsistent interval availability");
    if(report.hasScoreInterval) {
      const min=Math.min(...complete.map(b=>b.score)), max=Math.max(...complete.map(b=>b.score));
      assert(near(numericCsv(lowerText),report.scoreLower95)&&near(numericCsv(upperText),report.scoreUpper95)&&report.scoreLower95<=report.scoreUpper95&&report.scoreLower95>=min-1e-6&&report.scoreUpper95<=max+1e-6,key+": inconsistent interval");
      assert(interval===(report.scoreLower95>0?"above-zero":report.scoreUpper95<0?"below-zero":"includes-zero"),key+": inconsistent interval label");
    } else assert(lowerText===""&&upperText===""&&interval==="unavailable",key+": unexpected interval");
    if (!range) range={first,count};
    assert(range.first===first && range.count===count,`${label}: mixed seed ranges`);
    cells.set(key,{key,players,variant,scenarioCode:options.scenario,actionLimit:options.actionLimit,complete,full:!report.cancelled && completed===count && matchCount===count*players,first,count});
  }
  assert(cells.size>0,`${label}: empty matrix`);
  return {label,cells,...range};
}

function analyze(matrices, threshold=5, plan=null) {
  assert(Number.isFinite(threshold) && threshold>0,"minimum effect must be positive");
  assert(matrices.length>=2 && matrices.length<=64,"provide two to 64 matrices");
  if(plan) verifyPlan(matrices,plan,threshold);
  matrices=[...matrices].sort((a,b)=>a.first-b.first);
  for (let i=1;i<matrices.length;i++) assert(matrices[i-1].first+matrices[i-1].count<=matrices[i].first,"overlapping seed ranges");
  const keys=[...matrices[0].cells.keys()].sort();
  for (const m of matrices) assert(m.cells.size===keys.length && keys.every(k=>m.cells.has(k)), `${m.label}: matrix cell sets differ`);
  const rows=[];
  for (const key of keys) {
    const cells=matrices.map(m=>m.cells.get(key)), first=cells[0];
    assert(cells.every(c=>c.scenarioCode===first.scenarioCode && c.actionLimit===first.actionLimit),`${key}: settings differ`);
    const blocks=cells.flatMap(c=>c.complete);
    const score=mean(blocks.map(b=>b.score)), win=mean(blocks.map(b=>b.win));
    const ranges=cells.map(c=>({first:c.first,count:c.count,completed:c.complete.length,meanScore:mean(c.complete.map(b=>b.score)),meanWin:mean(c.complete.map(b=>b.win)),meanActions:mean(c.complete.map(b=>b.actions)),meanTurns:mean(c.complete.map(b=>b.turns)),diagnosticDifferences:diagnosticMeans(c.complete)}));
    const full=cells.every(c=>c.full), enough=matrices.length>=3 && cells.every(c=>c.complete.length>=8) && blocks.length>=24;
    const direction=score===null?0:Math.sign(score);
    const stable=direction!==0 && ranges.every(r=>r.meanScore!==null && direction*r.meanScore>=threshold);
    const winAgrees=win!==null && direction*(win-1/first.players)>0;
    rows.push({key,variant:first.variant,blocks:blocks.length,meanScore:score,winShare:win,neutralWinShare:1/first.players,meanActions:mean(blocks.map(b=>b.actions)),meanTurns:mean(blocks.map(b=>b.turns)),diagnosticDifferences:diagnosticMeans(blocks),ranges,full,enough,stable,winAgrees,p:full && first.variant!=="Standard"?signP(blocks.map(b=>b.score)):1,adjustedP:1});
  }
  const candidates=rows.filter(r=>r.variant!=="Standard");
  assert(candidates.length>0,"matrix contains no candidate variants");
  holm(candidates);
  const controls=new Map(rows.filter(r=>r.variant==="Standard").map(r=>[r.key,r]));
  function goodControl(r) { return r.full && r.ranges.every(v=>near(v.meanScore,0)&&near(v.meanWin,r.neutralWinShare)); }
  const controlFailed=[...controls.values()].some(r=>!goodControl(r));
  for (const r of rows) {
    const control=controls.get(r.key.replace(/[^/]+$/,"Standard"));
    r.status=r.variant==="Standard"?(goodControl(r)?"control":"control-failed"):controlFailed?"control-failed":!r.full?"incomplete":!r.enough?"insufficient":!r.stable?"effect-not-replicated":r.adjustedP>0.05?"not-significant":!r.winAgrees?"win-share-disagrees":!control?"control-missing":plan&&plan.purpose!=="exploratory"?"candidate":"exploratory-candidate";
  }
  return {version:3,diagnosticMethod:"descriptive challenger minus mean opponent per rotation, averaged over complete seed blocks; not additional significance tests",planId:plan?.id??null,purpose:plan?.purpose??(plan?"confirmation":"exploratory"),minimumMeanScoreEffect:threshold,minimumRanges:3,minimumBlocksPerRange:8,alpha:0.05,method:"two-sided exact sign test on nonzero seed-block score differences; Holm across candidate cells",controlIncluded:rows.some(r=>r.variant==="Standard"),controlFailed,rows,gameDifficultyChanged:false};
}

export { signP, holm, parseMatrix, analyze, validatePlan, verifyMatrix };

function main(args) {
  const dirs=[]; let out, threshold, plan;
  for(let i=0;i<args.length;i++) {
    if(args[i]==="--out") { assert(!out && args[i+1] && !args[i+1].startsWith("--"),"missing or duplicate --out"); out=args[++i]; }
    else if(args[i]==="--min-effect") { assert(args[i+1] && !args[i+1].startsWith("--"),"missing --min-effect"); threshold=Number(args[++i]); }
    else if(args[i]==="--plan") { assert(!plan && args[i+1] && !args[i+1].startsWith("--"),"missing or duplicate --plan"); plan=JSON.parse(readFileSync(args[++i],"utf8")); }
    else { assert(!args[i].startsWith("--"),"unknown option: "+args[i]); dirs.push(args[i]); }
  }
  const result=analyze(dirs.map(dir=>parseMatrix(readFileSync(join(dir,"summary.csv"),"utf8"), file=>JSON.parse(readFileSync(join(dir,file),"utf8")),dir)),threshold??plan?.minimumMeanScoreEffect??5,plan);
  const json=JSON.stringify(result,null,2)+"\n";
  if(out) writeFileSync(out,json,{flag:"wx"}); else process.stdout.write(json);
}
if(process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  try { main(process.argv.slice(2)); } catch(error) { console.error(error.message); process.exitCode=1; }
}
