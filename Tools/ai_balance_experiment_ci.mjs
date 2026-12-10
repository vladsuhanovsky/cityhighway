// Verify and bind each exact Unity range to the checkout and plan; merge only same-run evidence.
import {readFileSync,writeFileSync,readdirSync} from "node:fs";
import {join,resolve} from "node:path";
import {createHash} from "node:crypto";
import {execFileSync} from "node:child_process";
import {parseMatrix,analyze,validatePlan,verifyMatrix} from "./ai_balance_confirmation.mjs";
const hash=bytes=>createHash("sha256").update(bytes).digest("hex");
function assert(ok,msg){if(!ok)throw new Error(msg);}
function files(dir) {
  const names=readdirSync(dir).filter(name=>name==="summary.csv" || (name.endsWith(".json") && name!=="manifest.json")).sort();
  return Object.fromEntries(names.map(name=>[name,hash(readFileSync(join(dir,name)))]));
}
function load(dir) {
  return parseMatrix(readFileSync(join(dir,"summary.csv"),"utf8"),name=>JSON.parse(readFileSync(join(dir,name),"utf8")),dir);
}
function main(args) {
  const raw=readFileSync("Docs/AI_BALANCE_CONFIRMATION_PLAN.json"),plan=JSON.parse(raw);
  const expected=validatePlan(plan), planHash=hash(raw);
  const head=execFileSync("git",["rev-parse","HEAD"],{encoding:"utf8"}).trim();
  assert(/^[a-f0-9]{40}$/.test(head),"invalid HEAD");
  const runId=process.env.GITHUB_RUN_ID,attempt=process.env.GITHUB_RUN_ATTEMPT;
  assert(/^\d+$/.test(runId??"") && /^\d+$/.test(attempt??""),"CI provenance unavailable");
  if(args[0]==="seal" && args.length===3){
    const dir=resolve(args[1]),seed=Number(args[2]),matrix=load(dir);
    verifyMatrix(matrix,plan);
    assert(matrix.first===seed&&[...matrix.cells.values()].every(c=>c.full),"incomplete or unexpected range");
    const digests=files(dir);
    assert(Object.keys(digests).length===expected.length+1,"unexpected file set");
    const manifest={version:1,head,planHash,runId,attempt,seed,games:[...matrix.cells.values()].reduce((n,c)=>n+c.players*c.count,0),files:digests};
    writeFileSync(join(dir,"manifest.json"),JSON.stringify(manifest,null,2)+"\n",{flag:"wx"});
    console.log("Sealed range",seed,manifest.games,"games");
  } else if(args[0]==="combine" && args.length===3) {
    const matrices=[], manifests=[];
    for(const seed of plan.firstSeeds) {
      const dir=join(args[1],"Matrix-"+seed),m=JSON.parse(readFileSync(join(dir,"manifest.json"),"utf8"));
      assert(m.version===1&&m.head===head&&m.planHash===planHash&&m.runId===runId&&m.attempt===attempt&&m.seed===seed,"range provenance mismatch "+seed);
      assert(JSON.stringify(m.files)===JSON.stringify(files(dir)),"range digest mismatch "+seed);
      const matrix=load(dir);verifyMatrix(matrix,plan);
      assert(matrix.first===seed&&[...matrix.cells.values()].every(c=>c.full),"incomplete range "+seed);
      assert(m.games===[...matrix.cells.values()].reduce((n,c)=>n+c.players*c.count,0),"game count mismatch "+seed);
      matrices.push(matrix);manifests.push(m);
    }
    const result=analyze(matrices,plan.minimumMeanScoreEffect,plan);
    assert(!result.controlFailed,"control failed, do not interpret candidates");
    const games=manifests.reduce((n,m)=>n+m.games,0);
    const combined={...result,provenance:{head,planHash,runId,attempt,games,ranges:manifests}};
    writeFileSync(args[2],JSON.stringify(combined,null,2)+"\n",{flag:"wx"});
    const rows=result.rows.filter(r=>r.variant!=="Standard");
    console.log("Confirmed evidence:",games,"games;",rows.filter(r=>r.status==="candidate").length,"candidate cells;",rows.length,"candidate cells evaluated");
    if(process.env.GITHUB_STEP_SUMMARY) {
      const summary=["## AI balance independent experiment", "", "Games: "+games+" · commit "+head, "", "| Cell | Score difference | Win share | Holm p | Status |","|---|---:|---:|---:|---|",...rows.map(r=>"| "+r.key+" | "+r.meanScore.toFixed(2)+" | "+(100*r.winShare).toFixed(1)+"% | "+r.adjustedP.toFixed(4)+" | "+r.status+" |"),"","No gameplay settings changed."].join("\n")+"\n";
      writeFileSync(process.env.GITHUB_STEP_SUMMARY,summary,{flag:"a"});
    }
  }else throw new Error("Usage: seal <matrix-dir> <seed> or combine <download-dir> <report>");
}
try{main(process.argv.slice(2));}catch(e){console.error(e.message);process.exitCode=1;}
