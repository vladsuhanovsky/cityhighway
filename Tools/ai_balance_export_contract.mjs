// CI-only smoke verification of genuine Unity JSON + CSV, not a balance experiment.
import {readFileSync, readdirSync} from "node:fs";
import {join} from "node:path";
import {parseMatrix} from "./ai_balance_confirmation.mjs";
function assert(ok, message) { if (!ok) throw new Error(message); }
export function verifyExports(root) {
  const runs=readdirSync(root,{withFileTypes:true}).filter(x=>x.isDirectory());
  assert(runs.length>0,"Unity did not create an export fixture");
  for(const run of runs) {
    const load=name=>{
      const dir=join(root,run.name,name);
      return parseMatrix(readFileSync(join(dir,"summary.csv"),"utf8"),
        file=>JSON.parse(readFileSync(join(dir,file),"utf8")),dir);
    };
    const full=load("complete"), limited=load("limited"), cancelled=load("cancelled");
    const variants=["Standard","CompactNetworks","OwnRoads","ReserveBuilder","Expansionist","RiskAverse","NoTrades","NoUpgrades","MinimumContracts","BlindResources"];
    assert(full.first===8100 && full.count===2 && full.cells.size===20,"unexpected complete fixture");
    for(const players of [2,5]) for(const variant of variants)
      assert(full.cells.has("berlin/Standard/"+players+"/"+variant),"missing exploratory export cell");
    for(const cell of full.cells.values()) {
      assert(cell.full && cell.complete.length===2,"real completed fixture is incomplete");
      if(cell.variant==="Standard") assert(cell.complete.every(b=>Math.abs(b.score)<1e-6 && Math.abs(b.win-1/cell.players)<1e-6),"real control is not neutral");
    }
    const l=limited.cells.values().next().value, c=cancelled.cells.values().next().value;
    assert(limited.first===8200 && limited.cells.size===1 && !l.full && l.complete.length===0,"limited fixture incorrectly accepted");
    assert(cancelled.first===8300 && cancelled.cells.size===1 && !c.full && c.complete.length===1,"cancelled fixture incorrectly accepted");
    console.log("Verified real Unity exports:",run.name,"20 completed cells, one limited and one cancelled.");
  }
}
verifyExports(process.argv[2] ?? "artifacts/balance-contract");
