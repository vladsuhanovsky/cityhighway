// Imported only by sync-race.mjs after identifying its disposable local database.
// Exercise the same handlers as the kit, replacing the Supabase transport with psql.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes, createRequire } from "node:module";
import vm from "node:vm";
import { guardStage } from "../supabase/functions/_shared/stage.mjs";
import { readBoundedBody, RequestTooLargeError } from "../supabase/functions/social/body-limit.mjs";
import { rehearse } from "./guest-drill.mjs";
const Stage = createRequire(import.meta.url)("./stage.js");

export async function testGuestFlow(sql) {
  const config = {url:"https://stage.example.invalid",stage:"f".repeat(32),key:"sb_publishable_"+"x".repeat(24)};
  const env = {
    CH_STAGE_ID:config.stage, ALLOW_UNVERIFIED:"0", MATCH_JOURNAL:"1", LIVE_SEATS:"1",
    SYNC_FINISH:"1", GUEST_PROFILES:"1", STEAM_APP_ID:"123456", STEAM_WEB_API_KEY:"fixture",
    SUPABASE_URL:"https://internal.invalid", SUPABASE_SERVICE_ROLE_KEY:"fixture"
  };
  assert.equal(sql("select current_database() = 'sync_race' and private.bound_stage() is null"),"t");
  sql("alter database sync_race set viatopia.stage_id = 'ffffffffffffffffffffffffffffffff'");
  const count = () => Number(sql("select count(*) from public.players where platform='guest'"));
  const initial = count();
  let firstGuest;
  const rpc = (name,args) => {
    if (name === "stage_matches") {
      assert.equal(args.p_stage,config.stage);
      return { abortSignal:()=>({data:sql("set role service_role; select public.stage_matches('"+config.stage+"')")==="t",error:null}) };
    }
    const {p_guest:id,p_base:base,p_revision:revision,p_games:games,p_wins:wins,p_wallet:wallet} = args;
    assert.match(id,/^[a-f0-9]{32}$/);
    const query = stmt => ({data:JSON.parse(sql("set role service_role; select public."+stmt)),error:null});
    if (name==="review_guest_snapshot") {
      const row = () => sql(`select row(guest_revision,guest_updates,last_seen,updated_at,wallet,games,wins)
        from public.players where id='guest:${id}'`);
      const before=row();
      const result=query("review_guest_snapshot('"+id+"')");
      assert.equal(row(),before,"review modified guest data or timestamps");
      return result;
    }
    assert.equal(name,"commit_guest_snapshot");
    assert.match(base,/^(none|[a-f0-9]{32})$/);
    assert.match(revision,/^[a-f0-9]{32}$/);
    assert.equal(args.p_version,"stage-drill");
    assert.equal(args.p_name,"QA ViaTopia");
    assert.ok([wallet,games,wins].every(Number.isSafeInteger));
    firstGuest ??= id;
    assert.equal(id,firstGuest);
    return query(`commit_guest_snapshot('${id}','QA ViaTopia',${wallet},${games},${wins},
      'stage-drill','${base}','${revision}')`);
  };
  const handlers = {};
  for (const service of Stage.services) {
    const source = readFileSync(new URL("../supabase/functions/"+service+"/index.ts",import.meta.url),"utf8");
    vm.runInNewContext(stripTypeScriptTypes(source.replace(/^import .*$/gm,"")),{
      crypto,TextEncoder,Request,Response,guardStage,readBoundedBody,RequestTooLargeError,
      fetch:()=>assert.fail("Unexpected external request"),createClient:()=>({rpc}),
      Deno:{env:{get:key=>env[key]},serve:fn=>{handlers[service]=fn}}
    });
  }
  const route = (url,options) => handlers[new URL(url).pathname.split("/").pop()](new Request(url,options));
  assert.deepEqual(await Stage.diagnose(config,route),{sync:"ok",social:"ok",guest:"ok"});
  assert.equal(count(),initial);
  env.GUEST_PROFILES="0";
  assert.equal((await Stage.diagnose(config,route)).guest,"disabled");
  env.GUEST_PROFILES="1";
  await rehearse(config,["--create-test-guest",config.stage],route);
  assert.equal(count(),initial+1);
  assert.equal(sql(`select row(guest_updates,wallet,games,wins) from public.players where id='guest:${firstGuest}'`),"(4,40,4,3)");
}
