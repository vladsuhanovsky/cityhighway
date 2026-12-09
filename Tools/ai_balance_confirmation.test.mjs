import test from "node:test";
import {signP,holm,parseMatrix,analyze} from "./ai_balance_confirmation.mjs";
function assert(ok, message) { if (!ok) throw new Error(message); }
function fixture(first, score=8, variant="CompactNetworks", count=8) {
  const players=2, file=`berlin-Standard-2-${variant}.json`, complete=count;
  const report={format:"cityhighways-balance-paired",version:1,options:{mode:0,policy:1,mapId:"berlin",players,firstSeed:first,matches:count,scenario:0,actionLimit:5000},challengerPolicy:`Smart-${variant}`,opponentPolicy:"Smart",adjustedParameter:variant==="Standard"?"":"Lambda",adjustedValue:variant==="Standard"?0:1.1,cancelled:false,completedBlocks:count,completedMatches:count*players,meanScoreDifference:score,meanSmartWinShare:score>0?.75:score<0?.25:.5,blocks:Array.from({length:count},(_,i)=>({seed:first+i,complete:true,scoreDifference:score,smartWinShare:score>0?.75:score<0?.25:.5,rotations:Array.from({length:players},()=>({seed:first+i,status:"completed"}))}))};
  const csv="map,scenario,players,variant,first_seed,blocks,completed_blocks,completed_matches,win_share,mean_score,lower95,upper95,interval,report\n"+`berlin,Standard,2,${variant},${first},${count},${complete},${count*players},0.75,${score},0,0,includes-zero,${file}\n`;
  return {csv,report,file};
}
function makeMatrix(first,score=8,variant="CompactNetworks") {const f=fixture(first,score,variant);return parseMatrix(f.csv,()=>f.report,String(first));}
function runChecks() {
  let n=0;
  function check(condition,message){assert(condition,message);n++;}
  function throws(fn,message){let failed=false;try{fn();}catch(e){failed=true;}check(failed,message);}
  check(signP([0,0])===1,"all ties");
  check(signP([1,1,1])===.25,"exact sign test");
  check(signP([1,-1,1,-1])===1,"balanced signs");
  const ps=[{key:"a",p:.01},{key:"b",p:.04},{key:"c",p:.03}];holm(ps);check(ps[0].adjustedP===.03&&ps[1].adjustedP===.06&&ps[2].adjustedP===.06,"Holm monotone");
  check(analyze([makeMatrix(1),makeMatrix(20)]).rows[0].status==="insufficient","two ranges insufficient");
  check(analyze([makeMatrix(1),makeMatrix(20),makeMatrix(40)]).rows[0].status==="candidate","consistent effect");
  check(analyze([makeMatrix(1),makeMatrix(20,-8),makeMatrix(40)]).rows[0].status==="effect-not-replicated","opposite effect");
  check(analyze([makeMatrix(1,1),makeMatrix(20,1),makeMatrix(40,1)]).rows[0].status==="effect-not-replicated","small effect");
  throws(()=>analyze([makeMatrix(1),makeMatrix(5)]),"overlap");
  throws(()=>analyze([makeMatrix(1),makeMatrix(20,0,"Standard")]),"missing cells");
  const f=fixture(1); f.report.completedMatches=1; throws(()=>parseMatrix(f.csv,()=>f.report,"broken"),"inconsistent totals");
  const incomplete=makeMatrix(20);incomplete.cells.values().next().value.full=false;
  check(analyze([makeMatrix(1),incomplete,makeMatrix(40)]).rows[0].status==="incomplete","incomplete range");
  return n;
}
test("confirmation checks (12 synthetic assertions)",()=>{assert(runChecks()===12,"missing checks");});
