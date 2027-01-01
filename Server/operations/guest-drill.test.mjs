import test from "node:test";
import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { createHash } from "node:crypto";
import { rehearse } from "./guest-drill.mjs";
const Stage = createRequire(import.meta.url)("./stage.js");
const config={url:"https://stage.example.invalid",stage:"a".repeat(32),key:"sb_publishable_"+"b".repeat(26)};
const args=["--create-test-guest",config.stage];
function fixture(reply, binding="match") {
  const calls=[];
  const request = async (url,options)=>{
    const service=new URL(url).pathname.split("/").pop();
    const body=JSON.parse(options.body);
    if(body.action==="stage_check")
      return Response.json({service,protocol:2,ready:true,database:service==="social"?"match":binding});
    calls.push({url,options,body});
    const id="guest:"+createHash("sha256").update(body.credential).digest("hex").slice(0,32);
    const missing={id,verified:false,revision:"none",result:"missing"};
    return reply ? reply(missing,body) : Response.json(missing);
  };
  return {calls,request};
}

test("automatic diagnostics only compare fresh guests through the bound player route",async()=>{
  const {calls,request}=fixture();
  for(let i=0;i<2;i++)assert.deepEqual(await Stage.diagnose(config,request),{sync:"ok",social:"ok",guest:"ok"});
  assert.equal(calls.length,2);
  assert.notEqual(calls[0].body.credential,calls[1].body.credential);
  for(const {url,options,body} of calls) {
    assert.equal(url,config.url+"/functions/v1/player-sync");
    assert.equal(options.credentials,"omit");
    assert.equal(options.redirect,"error");
    assert.equal(options.cache,"no-store");
    assert.deepEqual(options.headers,{apikey:config.key,"Content-Type":"application/json","X-ViaTopia-Stage":config.stage});
    assert.match(body.credential,/^[a-f0-9]{64}$/);
    assert.deepEqual(body,{action:"guest_review",platform:"guest",credential:body.credential});
  }
});

test("no guest request follows an unavailable or mismatched player route",async()=>{
  for(const binding of ["unavailable","mismatch","unknown"]){
    const {calls,request}=fixture(null,binding);
    assert.equal((await Stage.diagnose(config,request)).guest,"skipped");
    assert.equal(calls.length,0);
  }
});

test("guest comparison detects disabled service, throttling, malformed and misrouted replies",async()=>{
  for (const [status,reason] of [[401,"access"],[403,"access"],[404,"disabled"],[429,"limited"],[503,"review"],[502,"gateway"]]){
    const f=fixture(()=>new Response(null,{status}));
    assert.equal((await Stage.diagnose(config,f.request)).guest,reason);
  }
  for(const change of [{verified:true},{id:"guest:other"},{result:"saved"},{revision:"bad"},{wallet:3}]){
    const f=fixture(row=>Response.json({...row,...change}));
    assert.equal((await Stage.diagnose(config,f.request)).guest,"unexpected");
  }
  for(const [error,expected] of [[Error("secret"),"offline"],[new DOMException("slow","TimeoutError"),"timeout"]]){
    const f=fixture(()=>{throw error});
    assert.equal((await Stage.diagnose(config,f.request)).guest,expected);
  }
});

test("shareable report discards secrets, account data and unknown codes",()=>{
  const report=Stage.report({...config,token:"secret",player:"private",sync:"ok",social:"limited",guest:config.url},true);
  assert.deepEqual(report,{format:"viatopia-stage-1",demo:true,checkedAt:report.checkedAt,sync:"ok",social:"limited",guest:"unexpected"});
  assert.ok(Number.isFinite(Date.parse(report.checkedAt)));
});

test("rehearsal refuses implicit writes, other kits and failed diagnostics",async()=>{
  const f=fixture(null,"mismatch");
  for(const flags of [[],["--create-test-guest"],[args[0],"0".repeat(32)],[...args,"override"]]){
    await assert.rejects(rehearse(config,flags,()=>assert.fail("no request")),/CH_STAGE_ID/);
  }
  await assert.rejects(rehearse(config,args,f.request),/проверка служб/);
  assert.equal(f.calls.length,0);
});

test("a failed write stops the drill and hides raw transport errors",async()=>{
  const logs=[];
  const f=fixture((row,body)=>{
    if(body.action==="guest_snapshot")throw Error(JSON.stringify({...config,...body}));
    return Response.json(row);
  });
  await assert.rejects(rehearse(config,args,f.request,line=>logs.push(line)),error=>{
    assert.match(error.message,/Первая отправка A/);
    const text=logs.join("")+error.message;
    for(const value of [...Object.values(config),...f.calls.map(c=>c.body.credential)]) assert.ok(!text.includes(value));
    return true;
  });
  assert.equal(f.calls.length,3);
  assert.notEqual(f.calls[0].body.credential,f.calls[1].body.credential);
  assert.equal(f.calls[1].body.credential,f.calls[2].body.credential);
});
