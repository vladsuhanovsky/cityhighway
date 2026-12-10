import test from "node:test";
import {mkdtempSync,mkdirSync,writeFileSync,readFileSync,chmodSync,rmSync,existsSync} from "node:fs";
import {tmpdir} from "node:os";
import {join} from "node:path";
import {sealRange,combineRanges,rangeDirectory} from "./ai_balance_experiment_ci.mjs";
import {signP,holm,parseMatrix,analyze,validatePlan,verifyMatrix} from "./ai_balance_confirmation.mjs";
function assert(ok, message) { if (!ok) throw new Error(message); }
function fixture(first, score=8, variant="CompactNetworks", count=8) {
  const players=2, file=`berlin-Standard-2-${variant}.json`, complete=count;
  const report={format:"cityhighways-balance-paired",version:1,options:{mode:0,policy:1,mapId:"berlin",players,firstSeed:first,matches:count,scenario:0,actionLimit:5000},challengerPolicy:`Smart-${variant}`,opponentPolicy:"Smart",adjustedParameter:variant==="Standard"?"":"Lambda",adjustedValue:variant==="Standard"?0:1.1,cancelled:false,completedBlocks:count,completedMatches:count*players,hasScoreInterval:count>=2,scoreLower95:score,scoreUpper95:score,meanScoreDifference:score,meanSmartWinShare:score>0?1:score<0?0:.5,blocks:Array.from({length:count},(_,i)=>({seed:first+i,complete:true,scoreDifference:score,smartWinShare:score>0?1:score<0?0:.5,rotations:Array.from({length:players},(_,rotation)=>({seed:first+i,status:"completed",actions:30,turns:20,tied:score===0,seats:Array.from({length:players},(_,seat)=>({seat,policy:seat===rotation?`Smart-${variant}`:"Smart",score:100+(seat===rotation?score:0),won:score===0||(score>0?seat===rotation:seat!==rotation)}))}))}))};
  const csv="map,scenario,players,variant,first_seed,blocks,completed_blocks,completed_matches,win_share,mean_score,lower95,upper95,interval,report\n"+`berlin,Standard,2,${variant},${first},${count},${complete},${count*players},${report.meanSmartWinShare},${score},${count>=2?score:""},${count>=2?score:""},${count<2?"unavailable":score>0?"above-zero":score<0?"below-zero":"includes-zero"},${file}\n`;
  return {csv,report,file};
}
function makeMatrix(first,score=8,variant="CompactNetworks") {const f=fixture(first,score,variant);return parseMatrix(f.csv,()=>f.report,String(first));}
function controlledMatrix(first,score=8) {
  const candidate=fixture(first,score), control=fixture(first,0,"Standard");
  return parseMatrix(candidate.csv+control.csv.split("\n")[1]+"\n",file=>file===candidate.file?candidate.report:control.report,String(first));
}
const plan={version:1,id:"test",maps:["berlin"],scenarios:["Standard"],seats:[2],variants:["Standard","CompactNetworks"],firstSeeds:[1,20,40],blocks:8,actionLimit:5000,minimumMeanScoreEffect:5};
function runChecks() {
  let n=0;
  function check(condition,message){assert(condition,message);n++;}
  function throws(fn,message){let failed=false;try{fn();}catch(e){failed=true;}check(failed,message);}
  check(signP([0,0])===1,"all ties");
  check(Math.abs(signP([1,1,1])-.25)<1e-12,"exact sign test");
  check(Math.abs(signP([1,-1,1,-1])-1)<1e-12,"balanced signs");
  const ps=[{key:"a",p:.01},{key:"b",p:.04},{key:"c",p:.03}];holm(ps);check(ps[0].adjustedP===.03&&ps[1].adjustedP===.06&&ps[2].adjustedP===.06,"Holm monotone");
  check(analyze([makeMatrix(1),makeMatrix(20)]).rows[0].status==="insufficient","two ranges insufficient");
  check(analyze([makeMatrix(1),makeMatrix(20),makeMatrix(40)]).rows[0].status==="control-missing","missing control");
  const controlled=[controlledMatrix(1),controlledMatrix(20),controlledMatrix(40)];
  check(analyze(controlled).rows[0].status==="exploratory-candidate","unplanned candidate");
  check(analyze(controlled,5,plan).rows[0].status==="candidate","planned candidate");
  throws(()=>analyze(controlled,5,{...plan,firstSeeds:[1,20,41]}),"plan range mismatch");
  check(analyze([makeMatrix(1),makeMatrix(20,-8),makeMatrix(40)]).rows[0].status==="effect-not-replicated","opposite effect");
  check(analyze([makeMatrix(1,1),makeMatrix(20,1),makeMatrix(40,1)]).rows[0].status==="effect-not-replicated","small effect");
  throws(()=>analyze([makeMatrix(1),makeMatrix(5)]),"overlap");
  throws(()=>analyze([makeMatrix(1),makeMatrix(20,0,"Standard")]),"missing cells");
  const f=fixture(1); f.report.completedMatches=1; throws(()=>parseMatrix(f.csv,()=>f.report,"broken"),"inconsistent totals");
  const incomplete=makeMatrix(20);incomplete.cells.values().next().value.full=false;
  check(analyze([makeMatrix(1),incomplete,makeMatrix(40)]).rows[0].status==="incomplete","incomplete range");
  const corrupt=fixture(1); corrupt.report.blocks[0].rotations[0].seats[0].score++; throws(()=>parseMatrix(corrupt.csv,()=>corrupt.report,"rotation"),"rotation mismatch");
  const csvBad=fixture(1); throws(()=>parseMatrix(csvBad.csv.replace(",above-zero,",",below-zero,"),()=>csvBad.report,"csv"),"CSV mismatch");
  const badScenario=fixture(1); badScenario.report.options.scenario=4; throws(()=>parseMatrix(badScenario.csv,()=>badScenario.report,"scenario"),"scenario mismatch");
  const failedControl=controlledMatrix(20);failedControl.cells.get("berlin/Standard/2/Standard").complete[0].score=1; check(analyze([controlledMatrix(1),failedControl,controlledMatrix(40)],5,plan).rows[0].status==="control-failed","failed control");
  check(signP(Array.from({length:2048},(_,i)=>i%2?1:-1))>.999999,"large balanced sample");
  return n;
}
test("confirmation checks (20 synthetic assertions)",()=>{assert(runChecks()===20,"missing checks");});

test("bootstrap interval cannot extend outside the observed block differences",()=>{
  const f=fixture(1);
  f.report.scoreUpper95=9;
  let rejected=false;
  try { parseMatrix(f.csv.replace(",8,8,above-zero,",",8,9,above-zero,"),()=>f.report,"invalid interval"); } catch { rejected=true; }
  assert(rejected,"impossible bootstrap interval accepted");
});

test("validate plan before simulation and reject overlapping ranges or wrong cells",()=>{
  assert(validatePlan(plan).length===2,"wrong grid");
  let bad=0;
  for(const action of [()=>validatePlan({...plan,firstSeeds:[1,5,40]}),()=>verifyMatrix(makeMatrix(1),plan),()=>validatePlan({...plan,minimumMeanScoreEffect:0})]){
    try{action();}catch{bad++;}
  }
  assert(bad===3,"invalid plan or grid accepted");
  verifyMatrix(controlledMatrix(1),plan);
});
test("secondary economy metrics are paired and missing metrics stay null",()=>{
  const f=fixture(1);
  for(const b of f.report.blocks)for(const [rotation,row] of b.rotations.entries())for(const seat of row.seats){
    seat.contractsCompleted=seat.seat===rotation?5:3;
    seat.tollsPaid=seat.seat===rotation?1:4;
  }
  const m=parseMatrix(f.csv,()=>f.report,"economy");
  const diag=m.cells.values().next().value.complete[0].diagnostics;
  assert(diag.contractsCompleted===2 && diag.tollsPaid===-3 && diag.jamCost===null,"incorrect paired economy");
  f.report.blocks[0].rotations[0].seats[0].tollsPaid=-1;
  let rejected=false;try{parseMatrix(f.csv,()=>f.report,"corrupt");}catch{rejected=true;}
  assert(rejected,"negative toll accepted");
});

test("read-only Unity reports are staged without modification; combine validates same-attempt evidence",()=>{
  const root=mkdtempSync(join(tmpdir(),"balance-ci-contract-"));
  const context={plan,head:"a".repeat(40),planHash:"b".repeat(64),runId:"123",attempt:"2"};
  const sealed=join(root,"sealed");mkdirSync(sealed);
  const sources=[];
  function rejects(fn,message){let failed=false;try{fn();}catch{failed=true;}assert(failed,message);}
  try{
    for(const seed of plan.firstSeeds){
      const raw=join(root,"raw-"+seed);mkdirSync(raw);sources.push(raw);
      const candidate=fixture(seed,8),control=fixture(seed,0,"Standard");
      const csv=candidate.csv+control.csv.split("\n")[1]+"\n";
      writeFileSync(join(raw,"summary.csv"),csv);
      writeFileSync(join(raw,candidate.file),JSON.stringify(candidate.report));
      writeFileSync(join(raw,control.file),JSON.stringify(control.report));
      chmodSync(raw,0o555);
      const dir=rangeDirectory(sealed,seed,context.attempt);
      const manifest=sealRange(raw,dir,seed,context);
      assert(manifest.games===32,"wrong staged game count");
      assert(!existsSync(join(raw,"manifest.json")) && readFileSync(join(raw,"summary.csv"),"utf8")===csv,"raw evidence changed");
      rejects(()=>sealRange(raw,dir,seed,context),"existing evidence overwritten");
    }
    const result=combineRanges(sealed,context);
    assert(result.provenance.games===96 && !result.controlFailed && result.rows.some(r=>r.status==="candidate"),"wrong combined evidence");
    rejects(()=>combineRanges(sealed,{...context,attempt:"1"}),"different attempt accepted");
    rejects(()=>combineRanges(sealed,{...context,head:"c".repeat(40)}),"different commit accepted");
    const dir=rangeDirectory(sealed,plan.firstSeeds[0],context.attempt),file=join(dir,"summary.csv");
    const original=readFileSync(file);
    writeFileSync(file,Buffer.concat([original,Buffer.from("\n")]));
    rejects(()=>combineRanges(sealed,context),"tampered evidence accepted");
    writeFileSync(file,original);
    writeFileSync(join(dir,"unexpected.txt"),"extra");
    rejects(()=>combineRanges(sealed,context),"unexpected evidence accepted");
  }finally{
    for(const raw of sources)chmodSync(raw,0o755);
    rmSync(root,{recursive:true,force:true});
  }
});

test("exploratory trial metadata is validated without widening the frozen plan",()=>{
  for(const [variant,parameter,value] of [
    ["ReserveBuilder","PieceReserve",4],["Expansionist","PieceReserve",0],
    ["RiskAverse","UseLuck",0],["NoTrades","UseTrades",0],["NoUpgrades","UseUpgrades",0],["MinimumContracts","MinimumContractsOnly",1],["BlindResources","PreferBlindResources",1]
  ]) {
    const matrices=[1,20,40].map(first=>{
      const candidate=fixture(first,8,variant), control=fixture(first,0,"Standard");
      candidate.report.adjustedParameter=parameter;
      candidate.report.adjustedValue=value;
      const csv=candidate.csv+control.csv.split("\n")[1]+"\n";
      const load=file=>file===candidate.file?candidate.report:control.report;
      const matrix=parseMatrix(csv,load,String(first));
      candidate.report.adjustedValue=value+1;
      let rejected=false;
      try { parseMatrix(csv,load,"wrong weight"); } catch { rejected=true; }
      assert(rejected,"wrong trial weight accepted");
      return matrix;
    });
    const row=analyze(matrices).rows.find(r=>r.variant===variant);
    assert(row.status==="exploratory-candidate","unexpected exploratory status");
    let rejected=false;
    try { analyze(matrices,5,{...plan,variants:["Standard",variant]}); } catch { rejected=true; }
    assert(rejected,"frozen plan accepted an exploratory variant");
    const exploratory=analyze(matrices,5,{...plan,purpose:"exploratory",variants:["Standard",variant]});
    assert(exploratory.rows.find(r=>r.variant===variant).status==="exploratory-candidate","exploratory plan promoted a candidate");
  }
});

test("exploratory evidence is sealed under its own plan and never promoted",()=>{
  const root=mkdtempSync(join(tmpdir(),"balance-exploration-contract-"));
  const exploration={...plan,id:"exploratory-test",purpose:"exploratory",variants:["Standard","NoTrades"]};
  const context={plan:exploration,head:"a".repeat(40),planHash:"d".repeat(64),runId:"124",attempt:"1"};
  const sealed=join(root,"sealed");mkdirSync(sealed);
  function rejects(fn,message){let failed=false;try{fn();}catch{failed=true;}assert(failed,message);}
  try{
    for(const seed of exploration.firstSeeds){
      const raw=join(root,"raw-"+seed);mkdirSync(raw);
      const candidate=fixture(seed,8,"NoTrades"),control=fixture(seed,0,"Standard");
      candidate.report.adjustedParameter="UseTrades";
      candidate.report.adjustedValue=0;
      writeFileSync(join(raw,"summary.csv"),candidate.csv+control.csv.split("\n")[1]+"\n");
      writeFileSync(join(raw,candidate.file),JSON.stringify(candidate.report));
      writeFileSync(join(raw,control.file),JSON.stringify(control.report));
      sealRange(raw,rangeDirectory(sealed,seed,context.attempt),seed,context);
    }
    const result=combineRanges(sealed,context);
    assert(result.provenance.games===96 && result.planId===exploration.id,"wrong exploratory evidence");
    assert(result.rows.some(r=>r.status==="exploratory-candidate") && !result.rows.some(r=>r.status==="candidate"),"exploratory evidence promoted");
    rejects(()=>combineRanges(sealed,{...context,planHash:"e".repeat(64)}),"different plan hash accepted");
    rejects(()=>combineRanges(sealed,{...context,plan:{...exploration,purpose:undefined}}),"exploration accepted under confirmation gate");
  }finally{rmSync(root,{recursive:true,force:true});}
});
