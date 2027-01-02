import test from "node:test";
import { spawnSync } from "node:child_process";
import { mkdtempSync, writeFileSync, unlinkSync, rmdirSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import assert from "node:assert/strict";
import { connectionFor, clientFor, packageFiles } from "./prepare.mjs";

const env = { CH_STAGE_URL:"https://stage.example.invalid", CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"x".repeat(26) };
const config = connectionFor(env);
const source = 'public const string Url = "original";\npublic const string PublishableKey = "previous";\ninternal const string StageId = "";\ninternal const string StageBuild = "";';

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
  assert.throws(()=>clientFor(source.replace("StageId", "NoMarker"),config));
  assert.throws(()=>clientFor(clientFor(source,config),config));
});
test("isolated package has matching targets, all dependencies and only public settings",()=>{
  const files=packageFiles(config,source);
  const keys=[...files.keys()];
  assert.equal(keys.filter(k=>k.startsWith("migrations/")&&k.endsWith(".sql")).length,13);
  assert.ok(files.has("migrations/20270108_guest_revisions.sql"));
  assert.ok(files.has("migrations/20270107_guest_profiles.sql"));
  assert.ok(files.has("migrations/20270106_stage_binding.sql"));
  assert.ok(files.get("checks/bind-stage.sql").startsWith("\\set stage_id "+config.stage+"\n"));
  assert.match(files.get("functions/_shared/stage.mjs"), /stage_matches/);
  assert.match(files.get("admin/index.html"), /rpc\/ops_bound_status/);
  for (const service of ["player-sync","social"])
    assert.ok(files.get("functions/"+service+"/index.ts").includes("../_shared/stage.mjs"));
  assert.ok(files.has("migrations/20270105_stage_status.sql"));
  assert.match(config.stage,/^[0-9a-f]{32}$/);
  assert.notEqual(config.stage,connectionFor(env).stage);
  assert.ok(files.get("admin/index.html").includes(files.get("checks/stage.js")));
  for(const path of ["checks/stage-check.mjs","checks/guest-drill.mjs","admin/index.html"]) {
    assert.ok(files.get(path).includes(config.stage));
    assert.ok(!files.get(path).includes("const connection = null;"));
  }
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
  const drill = files.get("admin/drill.html");
  assert.match(files.get("admin/index.html"), /href="drill\.html"/);
  assert.match(drill, /const Drill =/);
  assert.doesNotMatch(drill, /<script src=|fetch\(|XMLHttpRequest|localStorage|sessionStorage/);
  assert.ok(!drill.includes(config.key) && !drill.includes(config.url) && !drill.includes(config.stage));
  assert.match(files.get("admin/index.html"), /const Delivery =/);
  assert.match(files.get("admin/index.html"), /rpc\/ops_deliveries/);
  assert.ok(files.has("migrations/20261231_live_seats.sql"));
  assert.ok(files.get("unity/SocialCloud.Presence.cs").startsWith("#define CITYHIGHWAYS_STAGE_PRESENCE\n"));
  for (const file of ["unity/CloudProfiles.cs", "unity/SocialCloud.Presence.cs"]) {
    assert.ok(files.get(file).includes('internal const string StageId = "' + config.stage + '";'));
  }
  assert.ok(files.get("admin/index.html").includes("ViaTopia · Диспетчерская"));
  assert.ok(keys.includes("functions/social/report-validator.mjs"));
  assert.ok(keys.includes("functions/player-sync/index.ts"));
  assert.ok(keys.every(k=>!k.includes(".test.")&&!k.includes("smoke")));
  for(const path of ["admin/index.html","unity/CloudProfiles.cs"]){
    const text=files.get(path);
    assert.ok(text.includes(config.url)&&text.includes(config.key));
    assert.ok(!text.includes("SUPABASE_SERVICE_ROLE_KEY"));
  }
  assert.ok(!files.get("unity/CloudProfiles.cs").includes("previous"));
  assert.equal(files.get("stage-flags.env"),"CH_STAGE_ID="+config.stage+"\nMATCH_JOURNAL=1\nLIVE_SEATS=1\nSYNC_FINISH=1\nGUEST_PROFILES=1\nALLOW_UNVERIFIED=0\n");
  assert.ok(!files.get("admin/index.html").includes("const connection = null;"));
});

test("packaged checker requires both services and never prints credentials", () => {
  const files = packageFiles(config, source);
  const dir = mkdtempSync(join(tmpdir(), "cityhighways-check-"));
  const releases = JSON.parse(files.get("checks/stage-check.mjs").match(/^const connection = (.*);$/m)[1]).releases;
  const checker = join(dir, "stage-check.mjs");
  const shared = join(dir, "stage.js");
  try {
    writeFileSync(shared, files.get("checks/stage.js"));
    writeFileSync(checker, files.get("checks/stage-check.mjs"));
    for (const failed of ["", "social", "player-sync", "guest"]) {
      const fixture = `
        globalThis.fetch = async (url, options) => {
          const service = new URL(url).pathname.split("/").pop();
          const body = JSON.parse(options.body);
          if(body.action==="guest_review"){
            if("${failed}"==="guest")return new Response(null,{status:404});
            const hash = await crypto.subtle.digest("SHA-256",new TextEncoder().encode(body.credential));
            return Response.json({id:"guest:"+Buffer.from(hash).toString("hex").slice(0,32),
              verified:false,result:"missing",revision:"none"});
          }
          const ready = service !== "${failed}" && JSON.parse(options.body).stage === "${config.stage}";
          return Response.json({service, protocol:2, ready, release:(${JSON.stringify(releases)})[service], database:ready?"match":"unchecked"});
        };`;
      const run = spawnSync(process.execPath, ["--import", "data:text/javascript," + encodeURIComponent(fixture), checker],
        { encoding: "utf8", timeout: 10000 });
      assert.equal(run.status, failed ? 1 : 0, run.stderr);
      assert.match(run.stdout, /^player-sync · /m);
      assert.match(run.stdout, /^social · /m);
      assert.match(run.stdout, /^guest · /m);
      const json = spawnSync(process.execPath, ["--import","data:text/javascript,"+encodeURIComponent(fixture),checker,"--json"],
        {encoding:"utf8",timeout:10000});
      assert.equal(json.status,failed?1:0,json.stderr);
      const report=JSON.parse(json.stdout);
      assert.equal(report.demo,false);
      assert.equal(report.guest,failed==="guest"?"disabled":failed==="player-sync"?"skipped":"ok");
      for(const value of Object.values(config)) assert.ok(!json.stdout.includes(value));
      for (const value of Object.values(config)) assert.ok(!(run.stdout + run.stderr).includes(value));
    }
  } finally {
    for (const path of [checker, shared]) {
      try { unlinkSync(path); } catch (error) { if (error.code !== "ENOENT") throw error; }
    }
    rmdirSync(dir);
  }
});
