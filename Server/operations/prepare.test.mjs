import test from "node:test";
import assert from "node:assert/strict";
import { connectionFor, clientFor, packageFiles } from "./prepare.mjs";

const env = { CH_STAGE_URL:"https://stage.example.invalid", CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"x".repeat(26) };
const config = connectionFor(env);
const source = 'public const string Url = "original";\npublic const string PublishableKey = "previous";';

test("reject non-stage origins and server tokens", () => {
  for (const url of ["http://stage.example.invalid","https://prod.supabase.co","https://a.example/path",
    "https://a.example?key=1","https://a.example#b","https://user@stage.example",""])
    assert.throws(()=>connectionFor({...env,CH_STAGE_URL:url}));
  for (const key of ["", "service_role", "sb_secret_"+"x".repeat(26), "sb_publishable_</script>"])
    assert.throws(()=>connectionFor({...env,CH_STAGE_PUBLISHABLE_KEY:key}));
});
test("reject missing or ambiguous Unity settings", () => {
  assert.throws(()=>clientFor("",config));
  assert.throws(()=>clientFor(source+source,config));
});
test("isolated package has matching targets, all dependencies and only public settings",()=>{
  const files=packageFiles(config,source);
  const keys=[...files.keys()];
  assert.equal(keys.filter(k=>k.startsWith("migrations/")&&k.endsWith(".sql")).length,9);
  assert.ok(files.has("migrations/20270104_cutover.sql"));
  assert.match(files.get("checks/pause.sql"), /expected_database/);
  assert.match(files.get("checks/resume.sql"), /pause_id/);
  assert.ok(files.has("migrations/20270103_sync_finish.sql"));
  assert.ok(files.has("migrations/20270102_delivery.sql"));
  assert.ok(files.has("migrations/20270101_result_review.sql"));
  assert.match(files.get("checks/preflight.sql"), /begin transaction read only/);
  assert.match(files.get("checks/transfer.sql"), /repeatable read read only/);
  assert.ok(files.get("admin/index.html").includes(files.get("checks/transfer.js")));
  assert.ok(!files.get("admin/index.html").includes("<script src="));
  assert.match(files.get("admin/index.html"), /const Delivery =/);
  assert.match(files.get("admin/index.html"), /rpc\/ops_deliveries/);
  assert.ok(files.has("migrations/20261231_live_seats.sql"));
  assert.ok(files.get("unity/SocialCloud.Presence.cs").startsWith("#define CITYHIGHWAYS_STAGE_PRESENCE\n"));
  assert.ok(keys.includes("functions/social/report-validator.mjs"));
  assert.ok(keys.includes("functions/player-sync/index.ts"));
  assert.ok(keys.every(k=>!k.includes(".test.")&&!k.includes("smoke")));
  for(const path of ["admin/index.html","unity/CloudProfiles.cs"]){
    const text=files.get(path);
    assert.ok(text.includes(config.url)&&text.includes(config.key));
    assert.ok(!text.includes("SUPABASE_SERVICE_ROLE_KEY"));
  }
  assert.ok(!files.get("unity/CloudProfiles.cs").includes("previous"));
  assert.equal(files.get("stage-flags.env"),"MATCH_JOURNAL=1\nLIVE_SEATS=1\nSYNC_FINISH=1\nALLOW_UNVERIFIED=0\n");
  assert.ok(!files.get("admin/index.html").includes("const connection = null;"));
});
