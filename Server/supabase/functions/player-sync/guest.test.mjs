import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import vm from "node:vm";
import { guardStage } from "../_shared/stage.mjs";

const source = stripTypeScriptTypes(readFileSync(new URL("./index.ts", import.meta.url), "utf8")
  .replace(/^import .*$/gm, ""));
const guest = {platform:"guest",action:"guest_snapshot",credential:"a".repeat(64),
  name:"Мост",wallet:10,games:4,wins:2,version:"1.2"};
function api(overrides={},result={data:true,error:null}) {
  const values={GUEST_PROFILES:"1",ALLOW_UNVERIFIED:"0",...overrides};
  const calls=[];
  let handle;
  vm.runInNewContext(source,{
    crypto,TextEncoder,Request,Response,guardStage,
    Deno:{env:{get:k=>values[k]},serve:fn=>{handle=fn}},
    fetch:()=>assert.fail("Unexpected Steam request"),
    createClient:()=>({rpc(name,args){
      calls.push({name,args});
      if(name==="stage_matches")return {abortSignal:()=>({data:false,error:null})};
      return result;
    }})
  });
  const post=async(fields={},headers={})=>handle(new Request("https://test.invalid/",{
    method:"POST",headers,body:JSON.stringify({...guest,...fields})}));
  return {calls,post};
}
test("a guest can update a summary after renaming, without uploading a local ID or secret to SQL",async()=>{
  const {post,calls}=api();
  const first=await (await post()).json();
  assert.match(first.id,/^guest:[0-9a-f]{32}$/);
  assert.deepEqual(first,{id:"guest:"+calls[0].args.p_guest,verified:false});
  assert.equal((await (await post({name:"Трасса",games:9})).json()).id,first.id);
  assert.notEqual((await (await post({credential:"b".repeat(64)})).json()).id,first.id);
  assert.equal(calls[1].args.p_games,9);
  assert.equal(calls[1].args.p_name,"Трасса");
  assert.ok(calls.every(c=>c.name==="save_guest_snapshot"));
  assert.ok(!JSON.stringify(calls).includes(guest.credential));
});
test("guest registration has its own switch and cannot use ALLOW_UNVERIFIED",async()=>{
  const {post,calls}=api({GUEST_PROFILES:undefined,ALLOW_UNVERIFIED:"1"});
  assert.equal((await post()).status,404);
  assert.equal(calls.length,0);
});
test("reject forged ownership, extra fields, invalid counters and oversized requests",async()=>{
  const {post,calls}=api();
  for (const fields of [{platform:"steam"},{claimedId:"123456"},{verified:true},{profile:{}},
    {ticket:"x"},{action:"review"},{applied:[1]},{id:"steam:123456"},{credential:"a".repeat(32)},
    {credential:"0".repeat(64)},{name:"  "},{name:"<b>"},{name:"x".repeat(17)},
    {version:"x".repeat(65)},{wins:5},{games:1.5},{wallet:-1},{wallet:"1"},{wallet:2147483648}])
    assert.equal((await post(fields)).status,400);
  assert.equal((await post({name:"x".repeat(1200)})).status,413);
  assert.equal(calls.length,0);
});
test("a missing or mismatched stage does not reach guest writes",async()=>{
  const stage="1".repeat(32);
  const {post,calls}=api({CH_STAGE_ID:stage,STEAM_WEB_API_KEY:"fake",STEAM_APP_ID:"123",
    SYNC_FINISH:"1",SUPABASE_URL:"https://stage.invalid",SUPABASE_SERVICE_ROLE_KEY:"dummy"});
  assert.equal((await post()).status,404);
  assert.equal((await post({},{"x-viatopia-stage":stage})).status,503);
  assert.deepEqual(calls.map(c=>c.name),["stage_matches"]);
});
test("SQL rejection cannot be acknowledged and does not expose a credential",async()=>{
  for(const result of [{data:false,error:null},{data:true,error:{message:guest.credential}}]){
    const response=await api({},result).post();
    assert.equal(response.status,503);
    assert.ok(!(await response.text()).includes(guest.credential));
  }
});
