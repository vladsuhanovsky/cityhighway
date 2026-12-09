// Offline, laboratory-only evidence evaluation. No gameplay settings are written.
import { readFileSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

function assert(ok, message) { if (!ok) throw new Error(message); }

function signP(values) {
  const pos = values.filter(x => x > 0).length, neg = values.filter(x => x < 0).length;
  const n = pos + neg;
  if (!n) return 1;
  let probability = Math.pow(0.5, n), sum = probability;
  for (let k = 1; k <= Math.min(pos, neg); k++) { probability *= (n - k + 1) / k; sum += probability; }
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

function parseMatrix(csv, load, label) {
  const header = "map,scenario,players,variant,first_seed,blocks,completed_blocks,completed_matches,win_share,mean_score,lower95,upper95,interval,report";
  const lines=csv.trim().split(/\r?\n/);
  assert(lines.shift() === header, `${label}: unexpected summary.csv header`);
  const cells=new Map();
  let range;
  for (const line of lines) {
    const parts=line.split(",");
    assert(parts.length===14, `${label}: invalid CSV row`);
    const [map,scenario,playerText,variant,seedText,countText,completedText,matchText,,,,,,file]=parts;
    const ints=[playerText,seedText,countText,completedText,matchText];
    assert(ints.every(s=>/^\d+$/.test(s)), `${label}: invalid integer`);
    const [players,first,count,completed,matchCount]=ints.map(Number);
    assert([players,first,count,completed,matchCount].every(Number.isSafeInteger) && players>=2 && players<=5 && count>=1 && count*players<=64 && first+count-1<=2147483647 && completed<=count && matchCount<=count*players, `${label}: invalid range or counts`);
    assert(/^[A-Za-z0-9_-]+$/.test(map) && /^[A-Za-z0-9_-]+$/.test(scenario) && ["Standard","CompactNetworks","OwnRoads"].includes(variant),`${label}: invalid cell`);
    assert(file===`${map}-${scenario}-${players}-${variant}.json`, `${label}: unexpected report filename`);
    const key=`${map}/${scenario}/${players}/${variant}`;
    assert(!cells.has(key), `${label}: duplicate ${key}`);
    const report=load(file), options=report.options;
    assert(report.format==="cityhighways-balance-paired" && report.version===1 && options && options.mode===0 && options.policy===1 && options.mapId===map && options.players===players && options.firstSeed===first && options.matches===count && Number.isInteger(options.scenario) && Number.isInteger(options.actionLimit) && options.actionLimit>=1 && options.actionLimit<=5000 && report.challengerPolicy===`Smart-${variant}` && report.opponentPolicy==="Smart", `${label}: incompatible report ${key}`);
    const adjustment={Standard:[null,0],CompactNetworks:["Lambda",1.1],OwnRoads:["ForeignCost",3.5]}[variant];
    assert((adjustment[0]===null ? !report.adjustedParameter : report.adjustedParameter===adjustment[0]) && Number.isFinite(report.adjustedValue) && Math.abs(report.adjustedValue-adjustment[1])<1e-6, `${label}: unexpected variant parameter ${key}`);
    assert(Array.isArray(report.blocks) && report.blocks.length<=count && typeof report.cancelled==="boolean" && report.cancelled===(report.blocks.length!==count), `${label}: invalid blocks ${key}`);
    let finishedMatches=0; const complete=[];
    for (let i=0;i<report.blocks.length;i++) {
      const block=report.blocks[i];
      assert(block.seed===first+i && Array.isArray(block.rotations) && block.rotations.length===players && block.rotations.every(row=>row.seed===block.seed && typeof row.status==="string"), `${label}: invalid rotations ${key}`);
      const n=block.rotations.filter(row=>row.status==="completed").length;
      finishedMatches+=n;
      assert(block.complete===(n===players),`${label}: inconsistent completion ${key}`);
      if (block.complete) {
        assert(Number.isFinite(block.scoreDifference) && Number.isFinite(block.smartWinShare) && block.smartWinShare>=0 && block.smartWinShare<=1, `${label}: invalid block metrics ${key}`);
        complete.push({score:block.scoreDifference,win:block.smartWinShare});
      }
    }
    assert(completed===complete.length && completed===report.completedBlocks && matchCount===finishedMatches && matchCount===report.completedMatches,`${label}: inconsistent totals ${key}`);
    if (complete.length) {
      assert(Number.isFinite(report.meanScoreDifference) && Math.abs(report.meanScoreDifference-mean(complete.map(b=>b.score)))<1e-6 && Number.isFinite(report.meanSmartWinShare) && Math.abs(report.meanSmartWinShare-mean(complete.map(b=>b.win)))<1e-6, `${label}: inconsistent means ${key}`);
    }
    if (!range) range={first,count};
    assert(range.first===first && range.count===count,`${label}: mixed seed ranges`);
    cells.set(key,{key,players,variant,scenarioCode:options.scenario,actionLimit:options.actionLimit,complete,full:!report.cancelled && completed===count && matchCount===count*players,first,count});
  }
  assert(cells.size>0,`${label}: empty matrix`);
  return {label,cells,...range};
}

function analyze(matrices, threshold=5) {
  assert(Number.isFinite(threshold) && threshold>0,"minimum effect must be positive");
  assert(matrices.length>=2,"provide at least two matrices");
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
    const ranges=cells.map(c=>({first:c.first,count:c.count,completed:c.complete.length,meanScore:mean(c.complete.map(b=>b.score))}));
    const full=cells.every(c=>c.full), enough=matrices.length>=3 && cells.every(c=>c.complete.length>=8) && blocks.length>=24;
    const direction=score===null?0:Math.sign(score);
    const stable=direction!==0 && ranges.every(r=>r.meanScore!==null && direction*r.meanScore>=threshold);
    const winAgrees=win!==null && direction*(win-1/first.players)>0;
    rows.push({key,variant:first.variant,blocks:blocks.length,meanScore:score,winShare:win,neutralWinShare:1/first.players,ranges,full,enough,stable,winAgrees,p:full && first.variant!=="Standard"?signP(blocks.map(b=>b.score)):1,adjustedP:1});
  }
  const candidates=rows.filter(r=>r.variant!=="Standard");
  assert(candidates.length>0,"matrix contains no candidate variants");
  holm(candidates);
  const controlFailed=rows.some(r=>r.variant==="Standard" && (!r.full || Math.abs(r.meanScore??Infinity)>1e-6 || Math.abs((r.winShare??Infinity)-r.neutralWinShare)>1e-6));
  for (const r of rows) {
    r.status=r.variant==="Standard"?"control":controlFailed?"control-failed":!r.full?"incomplete":!r.enough?"insufficient":!r.stable?"effect-not-replicated":r.adjustedP>0.05?"not-significant":!r.winAgrees?"win-share-disagrees":"candidate";
  }
  return {version:1,minimumMeanScoreEffect:threshold,minimumRanges:3,minimumBlocksPerRange:8,alpha:0.05,method:"two-sided exact sign test on nonzero seed-block score differences; Holm across candidate cells",controlIncluded:rows.some(r=>r.variant==="Standard"),controlFailed,rows,gameDifficultyChanged:false};
}

export { signP, holm, parseMatrix, analyze };

function main(args) {
  const dirs=[]; let out, threshold=5;
  for(let i=0;i<args.length;i++) {
    if(args[i]==="--out") { assert(!out && args[i+1] && !args[i+1].startsWith("--"),"missing or duplicate --out"); out=args[++i]; }
    else if(args[i]==="--min-effect") { assert(args[i+1] && !args[i+1].startsWith("--"),"missing --min-effect"); threshold=Number(args[++i]); }
    else { assert(!args[i].startsWith("--"),"unknown option: "+args[i]); dirs.push(args[i]); }
  }
  const result=analyze(dirs.map(dir=>parseMatrix(readFileSync(join(dir,"summary.csv"),"utf8"), file=>JSON.parse(readFileSync(join(dir,file),"utf8")),dir)),threshold);
  const json=JSON.stringify(result,null,2)+"\n";
  if(out) writeFileSync(out,json,{flag:"wx"}); else process.stdout.write(json);
}
if(process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  try { main(process.argv.slice(2)); } catch(error) { console.error(error.message); process.exitCode=1; }
}
