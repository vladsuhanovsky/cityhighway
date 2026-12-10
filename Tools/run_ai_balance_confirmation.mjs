// Explicit local execution only. The plan is frozen before launching any Unity process.
import {readFileSync,writeFileSync,mkdirSync,existsSync} from "node:fs";
import {resolve,join} from "node:path";
import {spawnSync} from "node:child_process";
import {createHash} from "node:crypto";
import {fileURLToPath} from "node:url";
import {parseMatrix,analyze,validatePlan,verifyMatrix} from "./ai_balance_confirmation.mjs";
const project=resolve(fileURLToPath(new URL("..",import.meta.url)));
const planPath=join(project,"Docs","AI_BALANCE_CONFIRMATION_PLAN.json");
const hash=bytes=>createHash("sha256").update(bytes).digest("hex");
function assert(ok,msg){if(!ok)throw new Error(msg);}
function git(args){const p=spawnSync("git",args,{cwd:project,encoding:"utf8"});assert(p.status===0,"git failed: "+p.stderr);return p.stdout.trim();}
function main(args) {
  const raw=readFileSync(planPath), plan=JSON.parse(raw);
  assert(plan.version===1 && plan.id==="stage9-confirmation-v1","unexpected plan");
  validatePlan(plan);
  const count=plan.maps.length*plan.scenarios.length*plan.variants.length*plan.blocks*plan.seats.reduce((a,b)=>a+b,0);
  if(!args.length){
    console.log("Plan:",plan.id, "games:",count*plan.firstSeeds.length,"ranges:",plan.firstSeeds.join(", "), "minimum effect:",plan.minimumMeanScoreEffect);
    console.log('To explicitly run: node Tools/run_ai_balance_confirmation.mjs --execute "<absolute path to Unity executable>"');
    return;
  }
  assert(args.length===2 && args[0]==="--execute","expected --execute and Unity executable");
  const unity=resolve(args[1]);assert(existsSync(unity),"Unity executable not found");
  const head=git(["rev-parse","HEAD"]);
  assert(!git(["status","--porcelain","--untracked-files=normal"]),"Use a clean checkout before running the experiment.");
  const verify=()=>{
    assert(git(["rev-parse","HEAD"])===head,"HEAD changed during experiment");
    assert(!git(["status","--porcelain","--untracked-files=normal"]),"Checkout changed during experiment");
    assert(hash(readFileSync(planPath))===hash(raw),"Plan changed during experiment");
  };
  const root=join(project,"artifacts","balance-lab","Confirmation-"+new Date().toISOString().replace(/[:.]/g,"-"));
  mkdirSync(root,{recursive:true});
  const manifest={version:1,commit:head,planHash:hash(raw),plan,expectedGames:count*plan.firstSeeds.length,status:"running",ranges:[]};
  const save=()=>writeFileSync(join(root,"manifest.json"),JSON.stringify(manifest,null,2)+"\n");
  save();
  try{
    const matrices=[];
    for(const seed of plan.firstSeeds){
      verify();
      const directory=join(root,"Matrix-"+seed), log=join(root,"Unity-"+seed+".log");
      const flags=["-batchmode","-nographics","-quit","-projectPath",project,"-executeMethod","AiBalanceLabWindow.RunSmartMatrix",
        "-balanceMaps",plan.maps.join(","),"-balanceScenarios",plan.scenarios.join(","),"-balanceSeats",plan.seats.join(","),
        "-balanceVariants",plan.variants.join(","),"-balanceSeed",String(seed),"-balanceMatches",String(plan.blocks),
        "-balanceActions",String(plan.actionLimit),"-balanceOutput",directory,"-logFile",log];
      console.log("Running range",seed,"expected games",count);
      const run=spawnSync(unity,flags,{cwd:project,stdio:"inherit"});
      assert(!run.error && run.status===0,"Unity failed; see "+log);
      verify();
      const matrix=parseMatrix(readFileSync(join(directory,"summary.csv"),"utf8"),file=>JSON.parse(readFileSync(join(directory,file),"utf8")),directory);
      verifyMatrix(matrix,plan);
      assert(matrix.first===seed && [...matrix.cells.values()].every(c=>c.full),"incomplete or wrong seed range "+seed);
      matrices.push(matrix);
      manifest.ranges.push({seed,directory,complete:true});save();
    }
    const result=analyze(matrices,plan.minimumMeanScoreEffect,plan);
    writeFileSync(join(root,"confirmation.json"),JSON.stringify(result,null,2)+"\n",{flag:"wx"});
    manifest.status="completed";save();console.log("Results:",root);
  }catch(error){manifest.status="failed";manifest.error=error.message;save();throw error;}
}
try {main(process.argv.slice(2));} catch(error){console.error(error.message);process.exitCode=1;}
