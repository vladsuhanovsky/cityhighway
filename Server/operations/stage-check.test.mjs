import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createRequire, stripTypeScriptTypes } from "node:module";
import vm from "node:vm";
import { readBoundedBody, RequestTooLargeError } from "../supabase/functions/social/body-limit.mjs";
const Stage = createRequire(import.meta.url)("./stage.js");
const config = { url: "https://stage.example.invalid", stage: "a".repeat(32), key: "sb_publishable_" + "b".repeat(26) };
const settings = {
  CH_STAGE_ID: config.stage, ALLOW_UNVERIFIED:"0", MATCH_JOURNAL:"1", LIVE_SEATS:"1",
  SYNC_FINISH:"1", STEAM_APP_ID:"123456", STEAM_WEB_API_KEY:"fake-key",
  SUPABASE_URL:"https://internal.invalid", SUPABASE_SERVICE_ROLE_KEY:"never-echo"
};

// Exercise both real POST handlers without any external request or database access.
function handler(service, overrides = {}) {
  const env = {...settings,...overrides};
  const source = readFileSync(new URL("../supabase/functions/" + service + "/index.ts", import.meta.url), "utf8");
  let handle;
  const unexpected = () => assert.fail("probe reached account or storage code");
  vm.runInNewContext(stripTypeScriptTypes(source.replace(/^import .*$/gm,"")), {
    Request, Response, readBoundedBody, RequestTooLargeError, createClient: unexpected, fetch: unexpected,
    Deno: { env: {get: k => env[k]}, serve: fn => {handle = fn;} }
  });
  return (url,options) => handle(new Request(url,options));
}

for(const service of Stage.services) {
  test(service+" probe uses only the package ID and publishable key", async () => {
    const route = handler(service);
    const code = await Stage.check(config,service,async (url,options) => {
      assert.equal(url,config.url+"/functions/v1/"+service);
      assert.equal(options.credentials,"omit");
      assert.equal(options.redirect,"error");
      assert.deepEqual(options.headers,{apikey:config.key,"Content-Type":"application/json"});
      assert.deepEqual(JSON.parse(options.body),{action:"stage_check",stage:config.stage});
      const response=await route(url,options);
      assert.deepEqual(await response.clone().json(),{service,protocol:1,ready:true});
      return response;
    });
    assert.equal(code,"ok");
  });
  test(service+" refuses missing or different kit markers and mixed requests",async () => {
    for(const id of ["","b".repeat(32)]) {
      assert.equal(await Stage.check(config,service,handler(service,{CH_STAGE_ID:id})),"package");
    }
    const mixed=await handler(service)(config.url,{method:"POST",
      body:JSON.stringify({action:"stage_check",stage:config.stage,profile:{}})});
    assert.equal(mixed.status,404);
  });
  test(service+" reports misconfiguration without echoing any values",async () => {
    const flags=service==="social"?["LIVE_SEATS","MATCH_JOURNAL"]:["SYNC_FINISH"];
    for(const flag of ["STEAM_APP_ID","STEAM_WEB_API_KEY","SUPABASE_URL","SUPABASE_SERVICE_ROLE_KEY",...flags]) {
      assert.equal(await Stage.check(config,service,handler(service,{[flag]:""})),"settings");
    }
    assert.equal(await Stage.check(config,service,handler(service,{ALLOW_UNVERIFIED:"1"})),"settings");
  });
}
test("wrong service, invalid contract, network failure or rejected key cannot pass",async () => {
  const check = run => Stage.check(config,"social",run);
  assert.equal(await check(handler("player-sync")),"unexpected");
  assert.equal(await check(async()=>Response.json({service:"social",protocol:1,ready:"true"})),"unexpected");
  assert.equal(await check(async()=>new Response(null,{status:401})),"access");
  assert.equal(await check(async()=>new Response(null,{status:502})),"gateway");
  assert.equal(await check(async()=>{throw new TypeError("no route")}),"offline");
  assert.equal(await check(async()=>{throw new DOMException("timeout","TimeoutError")}),"timeout");
});
test("reject unsafe origins, private keys or unexpected routes before fetch",async () => {
  let calls=0;
  const send=async()=>{calls++;return Response.json({})};
  for(const item of [{url:"http://example.test"},{url:"https://example.test/path"},
    {key:"sb_secret_"+"a".repeat(26)},{stage:""}]) {
    await assert.rejects(Stage.check({...config,...item},"social",send));
  }
  await assert.rejects(Stage.check(config,"../rest/v1",send));
  assert.equal(calls,0);
});
test("unknown write state is never treated as permission to edit",()=>{
  const base={schema:10,paused:false,checked_at:"2026-12-31T12:00:00Z"};
  const full={...base,pending:3,late:1,seats:4};
  assert.equal(Stage.status(base).paused,false);
  assert.equal(Stage.status({...full,paused:true},true).paused,true);
  for(const change of [{paused:0},{paused:null},{schema:9},{checked_at:"invalid"}])
    assert.throws(()=>Stage.status({...base,...change}));
  for(const change of [{late:4},{pending:-1},{seats:1.5},{late:"1"}])
    assert.throws(()=>Stage.status({...full,...change},true));
  assert.throws(()=>Stage.status(base,true));
});
