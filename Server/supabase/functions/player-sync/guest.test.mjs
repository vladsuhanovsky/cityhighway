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
  const review = async (extra={}) => handle(new Request("https://test.invalid/",{
    method:"POST",body:JSON.stringify({platform:"guest",action:"guest_review",credential:guest.credential,...extra})}));
  return {calls,post,review};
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
  for(const result of [{data:null,error:null},{data:true,error:{message:guest.credential}}]){
    const response=await api({},result).post();
    assert.equal(response.status,503);
    assert.ok(!(await response.text()).includes(guest.credential));
  }
});

const revision = "1".repeat(32), baseRevision = "2".repeat(32);
test("versioned summaries require both markers and echo only the accepted receipt", async()=>{
  for (const result of ["saved","repeat","refresh"]) {
    const {post,calls}=api({}, {data:{result,revision,private:"hidden"},error:null});
    const response=await post({baseRevision,revision});
    assert.equal(response.status,200);
    assert.deepEqual(await response.json(),{id:"guest:"+calls[0].args.p_guest,verified:false,result,revision});
    assert.equal(calls[0].name,"commit_guest_snapshot");
    assert.equal(calls[0].args.p_base,baseRevision);
    assert.equal(calls[0].args.p_revision,revision);
  }
  const request = api();
  for (const value of [{revision},{baseRevision},{revision,baseRevision:revision},{revision,baseRevision:""},
      {baseRevision,revision:"none"},{baseRevision,revision:"0".repeat(32)},{revision,baseRevision:"steam:123456"}])
    assert.equal((await request.post(value)).status,400);
  assert.equal(request.calls.length,0);
});
test("conflicts disclose only a valid current revision and never trigger a second write",async()=>{
  for (const current of ["3".repeat(32),"none"]) {
    const {post,calls}=api({}, {data:{result:"conflict",revision:current,name:"hidden"},error:null});
    const res=await post({revision,baseRevision});
    assert.equal(res.status,409);
    assert.deepEqual(await res.json(),{id:"guest:"+calls[0].args.p_guest,verified:false,result:"conflict",revision:current});
    assert.equal(calls.length,1);
  }
  for(const data of [{result:"saved",revision:baseRevision},{result:"conflict",revision},
    {result:"conflict",revision:"invalid"},{result:"conflict",revision:baseRevision},true,null]) {
    const {post,calls}=api({},{data,error:null});
    assert.equal((await post({revision,baseRevision})).status,503);
    assert.equal(calls.length,1);
  }
});
test("unversioned writes are refused after the guest upgrades",async()=>{
  const {post,calls}=api({},{data:false,error:null});
  const response=await post();
  assert.equal(response.status,409);
  assert.deepEqual(await response.json(),{error:"update required"});
  assert.equal(calls[0].name,"save_guest_snapshot");
});

test("comparison reads only the guest's own summary and excludes private columns",async()=>{
  const stats={name:"Мост",wallet:8,games:4,wins:3};
  const {review,calls}=api({},{data:{result:"review",revision,...stats,profile:{},private:"hidden"},error:null});
  const response=await review();
  assert.equal(response.status,200);
  assert.equal(calls.length,1);
  assert.equal(calls[0].name,"review_guest_snapshot");
  assert.deepEqual(Object.keys(calls[0].args),["p_guest"]);
  const id="guest:"+calls[0].args.p_guest;
  assert.equal(id,(await (await api().post()).json()).id);
  assert.deepEqual(await response.json(),{id,verified:false,result:"review",revision,...stats});
  for (const extra of [{platform:"steam"},{credential:id},{id},{wallet:1},{revision},{baseRevision},{name:"A"}])
    assert.equal((await review(extra)).status,400);
  assert.equal(calls.length,1);
});
test("comparison cannot turn missing, legacy or malformed rows into a write",async()=>{
  const missing=api({},{data:{result:"missing",revision:"none",private:"hidden"},error:null});
  const response=await missing.review();
  assert.equal(response.status,200);
  assert.deepEqual(await response.json(),{id:"guest:"+missing.calls[0].args.p_guest,
    verified:false,result:"missing",revision:"none"});
  const row={result:"review",revision,name:"A",wallet:1,games:2,wins:1};
  for (const data of [null,{...row,revision:"none"},{...row,name:"<b>"},{...row,wins:3},
      {...row,wallet:-1},{...row,result:"missing"},{result:"saved",revision}]) {
    const {review,calls}=api({},{data,error:null});
    assert.equal((await review()).status,503);
    assert.deepEqual(calls.map(c=>c.name),["review_guest_snapshot"]);
  }
  const disabled=api({GUEST_PROFILES:"0"});
  assert.equal((await disabled.review()).status,404);
  assert.equal(disabled.calls.length,0);
});
