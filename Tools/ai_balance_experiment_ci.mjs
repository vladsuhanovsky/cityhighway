// Validate exact evidence in a runner-owned staging directory. Never modify Unity-owned raw output.
import {readFileSync,writeFileSync,readdirSync,mkdirSync} from "node:fs";
import {join,resolve} from "node:path";
import {createHash} from "node:crypto";
import {execFileSync} from "node:child_process";
import {fileURLToPath} from "node:url";
import {parseMatrix,analyze,validatePlan,verifyMatrix} from "./ai_balance_confirmation.mjs";
const hash=bytes=>createHash("sha256").update(bytes).digest("hex");
function assert(ok,msg){if(!ok)throw new Error(msg);}
function expectedFiles(plan) {
  const keys=validatePlan(plan);
  const names=["summary.csv",...keys.map(key=>key.replaceAll("/","-")+".json")].sort();
  assert(new Set(names).size===names.length,"duplicate expected file names");
  return names;
}
function assertFileSet(dir,names,manifest=false) {
  const entries=readdirSync(dir,{withFileTypes:true});
  const expected=[...names,...(manifest?["manifest.json"]:[])].sort();
  assert(entries.every(entry=>entry.isFile()) && JSON.stringify(entries.map(e=>e.name).sort())===JSON.stringify(expected),"unexpected file set: "+dir);
}
function digests(dir,names) {
  return Object.fromEntries(names.map(name=>[name,hash(readFileSync(join(dir,name)))]));
}
function load(dir) {
  return parseMatrix(readFileSync(join(dir,"summary.csv"),"utf8"),name=>JSON.parse(readFileSync(join(dir,name),"utf8")),dir);
}
function verifyRange(dir,seed,plan) {
  const matrix=load(dir);
  verifyMatrix(matrix,plan);
  assert(matrix.first===seed&&[...matrix.cells.values()].every(c=>c.full),"incomplete or unexpected range "+seed);
  return matrix;
}
function countGames(matrix) {
  return [...matrix.cells.values()].reduce((n,c)=>n+c.players*c.count,0);
}
function validateContext(context) {
  assert(/^[a-f0-9]{40}$/.test(context.head??"") && /^[a-f0-9]{64}$/.test(context.planHash??"") &&
    /^\d+$/.test(context.runId??"") && /^\d+$/.test(context.attempt??""),"CI provenance unavailable");
  validatePlan(context.plan);
}
export function rangeDirectory(root,seed,attempt) {
  return join(root,"Matrix-"+seed+"-attempt-"+attempt);
}
export function sealRange(source,dir,seed,context) {
  validateContext(context);
  const {plan,head,planHash,runId,attempt}=context;
  assert(plan.firstSeeds.includes(seed),"unexpected seed");
  const names=expectedFiles(plan);
  assertFileSet(source,names);
  // No chmod/chown and no manifest in the container-owned source. Creating files
  // with wx in a new directory prevents overwriting earlier evidence.
  mkdirSync(dir);
  for(const name of names)writeFileSync(join(dir,name),readFileSync(join(source,name)),{flag:"wx"});
  const matrix=verifyRange(dir,seed,plan);
  const files=digests(dir,names);
  assert(JSON.stringify(files)===JSON.stringify(digests(source,names)),"staged evidence differs from raw source");
  const manifest={version:1,head,planHash,runId,attempt,seed,games:countGames(matrix),files};
  writeFileSync(join(dir,"manifest.json"),JSON.stringify(manifest,null,2)+"\n",{flag:"wx"});
  return manifest;
}
export function combineRanges(root,context) {
  validateContext(context);
  const {plan,head,planHash,runId,attempt}=context;
  const names=expectedFiles(plan), matrices=[], manifests=[];
  for(const seed of plan.firstSeeds) {
    const dir=rangeDirectory(root,seed,attempt);
    assertFileSet(dir,names,true);
    const m=JSON.parse(readFileSync(join(dir,"manifest.json"),"utf8"));
    assert(m.version===1&&m.head===head&&m.planHash===planHash&&m.runId===runId&&m.attempt===attempt&&m.seed===seed,"range provenance mismatch "+seed);
    assert(JSON.stringify(m.files)===JSON.stringify(digests(dir,names)),"range digest mismatch "+seed);
    const matrix=verifyRange(dir,seed,plan);
    assert(m.games===countGames(matrix),"game count mismatch "+seed);
    matrices.push(matrix);manifests.push(m);
  }
  const result=analyze(matrices,plan.minimumMeanScoreEffect,plan);
  assert(!result.controlFailed,"control failed, do not interpret candidates");
  const games=manifests.reduce((n,m)=>n+m.games,0);
  return {...result,provenance:{head,planHash,runId,attempt,games,ranges:manifests}};
}
function main(args) {
  const decisions=args[0]==="--decisions";
  const exploratory=decisions || args[0]==="--exploratory";
  if(exploratory) args=args.slice(1);
  const raw=readFileSync(decisions?"Docs/AI_BALANCE_DECISIONS_PLAN.json":exploratory?"Docs/AI_BALANCE_EXPLORATION_PLAN.json":"Docs/AI_BALANCE_CONFIRMATION_PLAN.json"),plan=JSON.parse(raw);
  const expectedId=decisions?"stage9-decisions-v1":exploratory?"stage9-exploration-v1":"stage9-confirmation-v1";
  assert(plan.id===expectedId && (exploratory?plan.purpose==="exploratory":plan.purpose!=="exploratory"),"unexpected plan identity");
  const context={plan,planHash:hash(raw),head:execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim(),
    runId:process.env.GITHUB_RUN_ID,attempt:process.env.GITHUB_RUN_ATTEMPT};
  validateContext(context);
  if(args[0]==="seal" && args.length===4) {
    const manifest=sealRange(resolve(args[1]),resolve(args[2]),Number(args[3]),context);
    console.log("Sealed range",manifest.seed,manifest.games,"games");
  } else if(args[0]==="combine" && args.length===3) {
    const result=combineRanges(args[1],context);
    writeFileSync(args[2],JSON.stringify(result,null,2)+"\n",{flag:"wx"});
    const rows=result.rows.filter(r=>r.variant!=="Standard"), games=result.provenance.games;
    const candidateStatus=exploratory?"exploratory-candidate":"candidate";
    if(exploratory) assert(!rows.some(r=>r.status==="candidate"),"exploratory evidence cannot confirm a candidate");
    console.log(exploratory?"Exploratory evidence:":"Confirmed evidence:",games,"games;",rows.filter(r=>r.status===candidateStatus).length,exploratory?"exploratory candidate cells;":"candidate cells;",rows.length,"candidate cells evaluated");
    if(process.env.GITHUB_STEP_SUMMARY) {
      const summary=[exploratory?"## AI balance exploratory calibration":"## AI balance independent experiment", "", "Games: "+games+" · commit "+context.head, "", "| Cell | Score difference | Win share | Holm p | Status |","|---|---:|---:|---:|---|",...rows.map(r=>"| "+r.key+" | "+r.meanScore.toFixed(2)+" | "+(100*r.winShare).toFixed(1)+"% | "+r.adjustedP.toFixed(4)+" | "+r.status+" |"),"","No gameplay settings changed."].join("\n")+"\n";
      writeFileSync(process.env.GITHUB_STEP_SUMMARY,summary,{flag:"a"});
    }
  }else throw new Error("Usage: [--exploratory|--decisions] seal <raw-dir> <new-staging-dir> <seed> or combine <download-dir> <report>");
}
if(process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  try{main(process.argv.slice(2));}catch(e){console.error(e.message);process.exitCode=1;}
}
