import test from "node:test";
import assert from "node:assert/strict";
import { createRequire, stripTypeScriptTypes } from "node:module";
import { mkdtempSync, readFileSync, writeFileSync, rmSync, existsSync, renameSync, mkdirSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { spawnSync } from "node:child_process";
import vm from "node:vm";
import { connectionFor, packageFiles, verifyKit } from "./prepare.mjs";
import { manifest, stampRoutes, stampUnity, changes, inspectKit } from "./kit.mjs";
import { guardStage } from "../supabase/functions/_shared/stage.mjs";
import { readBoundedBody, RequestTooLargeError } from "../supabase/functions/social/body-limit.mjs";
const Stage=createRequire(import.meta.url)("./stage.js");
const script=fileURLToPath(new URL("./prepare.mjs",import.meta.url));
const desktop=fileURLToPath(new URL("./desktop/package.mjs",import.meta.url));
const env={CH_STAGE_URL:"https://stage.example.invalid", CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"x".repeat(26)};
const call=(args,extra={},entry=script)=>spawnSync(process.execPath,[entry,...args],{
  env:{...process.env,...env,...extra},encoding:"utf8",timeout:15000
});
function good(run) {
  assert.equal(run.status,0,run.stderr);
  return run.stdout;
}
function fixture(t) {
  const dir=mkdtempSync(join(tmpdir(),"viatopia-qa-"));
  t.after(()=>rmSync(dir,{recursive:true,force:true}));
  const kit=join(dir,"original");
  good(call([kit]));
  return {dir,kit,stage:verifyKit(kit).config.stage};
}

test("fresh installs isolate books, updates keep the book even with a rotated key",t=>{
  const {dir,kit,stage}=fixture(t);
  const updated=join(dir,"updated"),fresh=join(dir,"fresh");
  const key="sb_publishable_"+"z".repeat(26);
  good(call(["--update",kit,stage,updated],{CH_STAGE_PUBLISHABLE_KEY:key}));
  good(call(["--verify",updated],{CH_STAGE_PUBLISHABLE_KEY:"",CH_STAGE_URL:""}));
  good(call([fresh]));
  assert.notEqual(verifyKit(fresh).config.stage,stage);
  const result=verifyKit(updated);
  assert.equal(result.config.stage,stage);
  assert.equal(result.config.key,key);
  const report=good(call(["--compare",kit,updated]));
  for(const secret of [key,stage,...Object.values(env)])assert.ok(!report.includes(secret));
  assert.deepEqual(JSON.parse(report),{format:"viatopia-kit-diff-1",legacy:false,keyChanged:true,
    changedFiles:5,affected:["unity","dispatcher","checks"],reviewMigrationHistory:false});
  assert.equal(call(["--compare",kit,fresh]).status,1);
  assert.equal(verifyKit(kit).config.key,env.CH_STAGE_PUBLISHABLE_KEY);
});

test("reject other origins, wrong labels, nested targets, unknown options and overwrites",t=>{
  const {dir,kit,stage}=fixture(t);
  const output=join(dir,"invalid"),nested=join(kit,"new");
  for(const [args,extra] of [
    [["--update",kit,stage,output],{CH_STAGE_URL:"https://another.example.invalid"}],
    [["--update",kit,"a".repeat(32),output]],
    [["--update",kit,stage,nested]],[["--update",kit,stage,kit]],
    [["--update",kit,stage]],[["--typo",output]],[["--verify",kit,output]]
  ]) {
    const run=call(args,extra);
    assert.equal(run.status,1);
    assert.ok(!run.stderr.includes(stage)&&!run.stderr.includes(env.CH_STAGE_PUBLISHABLE_KEY));
  }
  assert.ok(!existsSync(output)&&!existsSync(nested));
  verifyKit(kit);
});

test("desktop and verification reject changed dependencies, even with a rewritten manifest",t=>{
  const {dir,kit}=fixture(t);
  const out=join(dir,"desktop");
  mkdirSync(out);
  const files=verifyKit(kit).files;
  const path="functions/social/body-limit.mjs";
  const updated=files.get(path)+"\n// mixed dependency";
  writeFileSync(join(kit,path),updated);
  assert.throws(()=>verifyKit(kit),/contents differ/);
  files.set(path,updated);
  writeFileSync(join(kit,"kit.json"),manifest(files));
  assert.throws(()=>verifyKit(kit),/body-limit[.]mjs/);
  assert.equal(call([out,kit],{},desktop).status,1);
  assert.ok(!existsSync(join(out,"index.html")));
});

test("line endings are portable, extra or missing files fail inspection",t=>{
  const {dir,kit}=fixture(t);
  const file=join(kit,"unity/CloudProfiles.cs");
  writeFileSync(file,readFileSync(file,"utf8").replace(/\r?\n/g,"\r\n"));
  verifyKit(kit);
  const extra=join(kit,"extra.env");
  writeFileSync(extra,"unexpected");
  assert.throws(()=>verifyKit(kit));
  renameSync(extra,join(dir,"outside"));
  renameSync(file,join(dir,"missing"));
  assert.throws(()=>verifyKit(kit));
});

test("legacy import is explicit and cannot bypass a stripped manifest on a new kit",t=>{
  const {dir,kit,stage}=fixture(t);
  const next=join(dir,"next");
  renameSync(join(kit,"kit.json"),join(dir,"saved.json"));
  assert.equal(call(["--update-501",kit,stage,next]).status,1);
  for(const name of ["admin/index.html","checks/stage-check.mjs","checks/guest-drill.mjs"]) {
    const file=join(kit,name);
    writeFileSync(file,readFileSync(file,"utf8").replace(/^const connection = (.*);$/m,(_,data)=>{
      const fields=JSON.parse(data);
      delete fields.releases;
      delete fields.build;
      return "const connection = "+JSON.stringify(fields)+";";
    }));
  }
  assert.equal(call(["--update",kit,stage,next]).status,1);
  good(call(["--update-501",kit,stage,next]));
  assert.equal(verifyKit(next).config.stage,stage);
  writeFileSync(join(kit,"stage-flags.env"),"CH_STAGE_ID="+"b".repeat(32));
  assert.throws(()=>inspectKit(kit,connectionFor,true),/identity/);
});

test("change plan distinguishes new migrations from changed migration history",()=>{
  const config=connectionFor(env);
  const old={config,legacy:false,files:new Map([["migrations/1.sql","one"]])};
  const next={config,files:new Map([...old.files,["migrations/2.sql","two"]])};
  assert.equal(changes(old,next).reviewMigrationHistory,false);
  next.files.set("migrations/1.sql","modified");
  assert.equal(changes(old,next).reviewMigrationHistory,true);
  assert.deepEqual(changes(old,next).affected,["database"]);
});

test("each service label covers its dependencies and the common guard, independently of platform",()=>{
  const files=new Map([["functions/_shared/stage.mjs","shared"],["functions/social/lib.mjs","abc\n"],
    ...Stage.services.map(name=>["functions/"+name+"/index.ts","createClient, json);"])]);
  const original=stampRoutes(new Map(files));
  files.set("functions/social/lib.mjs","abc\r\n");
  assert.deepEqual(stampRoutes(new Map(files)),original);
  files.set("functions/social/lib.mjs","changed");
  const social=stampRoutes(new Map(files));
  assert.equal(social["player-sync"],original["player-sync"]);
  assert.notEqual(social.social,original.social);
  files.set("functions/_shared/stage.mjs","next");
  const shared=stampRoutes(new Map(files));
  for (const service of Stage.services)assert.notEqual(social[service],shared[service]);
});

test("packaged handlers identify their own release and mismatches prevent a guest probe",async()=>{
  const config=connectionFor(env);
  const client=readFileSync(new URL("../../Assets/CityHighways/Presentation/CloudProfiles.cs",import.meta.url),"utf8");
  const kit=packageFiles(config,client);
  const target=JSON.parse(kit.get("checks/stage-check.mjs").match(/^const connection = (.*);$/m)[1]);
  const flags={CH_STAGE_ID:target.stage,STEAM_WEB_API_KEY:"fixture",STEAM_APP_ID:"123456",
    ALLOW_UNVERIFIED:"0",SUPABASE_URL:"fixture",SUPABASE_SERVICE_ROLE_KEY:"fixture",
    LIVE_SEATS:"1",MATCH_JOURNAL:"1",SYNC_FINISH:"1"};
  const routes={};
  for(const name of Stage.services) {
    const source=kit.get("functions/"+name+"/index.ts").replace(/^import .*$/gm,"");
    vm.runInNewContext(stripTypeScriptTypes(source),{
      Request,Response,guardStage,readBoundedBody,RequestTooLargeError,
      createClient:()=>({rpc:()=>({abortSignal:()=>({data:true,error:null})})}),
      Deno:{env:{get:k=>flags[k]},serve:fn=>{routes[name]=fn}}
    });
    const send=(url,options)=>routes[name](new Request(url,options));
    assert.equal(await Stage.check(target,name,send),"ok");
    assert.equal(await Stage.check(target,name,async()=>Response.json({service:name,protocol:2,
      ready:true,database:"match"})),"release");
  }
  const mixed={...target,releases:{...target.releases,"player-sync":target.releases.social}};
  let calls=0;
  const observed={};
  const codes=await Stage.diagnose(mixed,(url,opts)=>{
    calls++;
    return routes[url.split("/").pop()](new Request(url,opts));
  },observed);
  assert.deepEqual(observed,target.releases);
  assert.equal(calls,2);
  assert.deepEqual(codes,{sync:"release",social:"ok",guest:"skipped"});
});

test("rebuild into a separate directory is reproducible and never carries an extra file forward",t=>{
  const {dir,kit,stage}=fixture(t);
  const target=join(dir,"repeat");
  const stamp=readFileSync(join(kit,"kit.json"),"utf8");
  good(call(["--update",kit,stage,target]));
  assert.equal(readFileSync(join(target,"kit.json"),"utf8"),stamp);
  assert.deepEqual(JSON.parse(good(call(["--compare",kit,target]))).affected,[]);
  writeFileSync(join(kit,"notes.txt"),"not a kit input");
  assert.equal(call(["--update",kit,stage,join(dir,"bad")]).status,1);
  assert.ok(!existsSync(join(dir,"bad")));
});

test("inconsistent Unity, flag or binding labels reject an update even with matching checksums",t=>{
  const {kit}=fixture(t);
  const files=verifyKit(kit).files;
  for(const [name,extra] of [
    ["unity/SocialCloud.Presence.cs",'internal const string StageId = "other";'],
    ["stage-flags.env","  CH_STAGE_ID=other"], ["checks/bind-stage.sql","\\set stage_id other"]
  ]) {
    const original=files.get(name);
    files.set(name,original+"\n"+extra);
    writeFileSync(join(kit,name),files.get(name));
    writeFileSync(join(kit,"kit.json"),manifest(files));
    assert.throws(()=>inspectKit(kit,connectionFor),/identity/);
    files.set(name,original);
    writeFileSync(join(kit,name),original);
  }
});

test("client overlay stamp pairs the routes and key, and --verify-unity checks the selected project",t=>{
  const {dir,kit,stage}=fixture(t);
  const updated=join(dir,"next");
  good(call(["--update",kit,stage,updated],{CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"u".repeat(26)}));
  const project=join(dir,"Unity");
  const presentation=join(project,"Assets/CityHighways/Presentation");
  mkdirSync(presentation,{recursive:true});
  const old=verifyKit(kit),current=verifyKit(updated);
  for(const name of ["CloudProfiles.cs","SocialCloud.Presence.cs","GameIdentity.cs",
      "MenuProfilePage.Stage.cs","GuestProfiles.cs","MenuProfilePage.cs"]) {
    const source=current.files.get("unity/"+name) ??
      readFileSync(new URL("../../Assets/CityHighways/Presentation/"+name,import.meta.url),"utf8");
    writeFileSync(join(presentation,name),source);
  }
  const settings=JSON.parse(current.files.get("checks/stage-check.mjs").match(/^const connection = (.*);$/m)[1]);
  assert.match(settings.build,/^[a-f0-9]{24}$/);
  for(const name of ["CloudProfiles.cs","SocialCloud.Presence.cs"]) {
    const stamp=[settings.build,settings.releases["player-sync"],settings.releases.social].join(".");
    assert.ok(current.files.get("unity/"+name).includes('StageBuild = "'+stamp+'";'));
    assert.ok(!old.files.get("unity/"+name).includes(stamp));
  }
  const run=()=>call(["--verify-unity",updated,project]);
  assert.ok(good(run()).includes(settings.build.slice(0,8)));
  const stale=old.files.get("unity/SocialCloud.Presence.cs");
  writeFileSync(join(presentation,"SocialCloud.Presence.cs"),stale);
  const failed=run();
  assert.equal(failed.status,1);
  assert.match(failed.stderr,/SocialCloud[.]Presence[.]cs/);
  assert.equal(readFileSync(join(presentation,"SocialCloud.Presence.cs"),"utf8"),stale);
  assert.ok(!failed.stderr.includes(stage));
});

test("dispatcher compares only matching Unity builds, preserves each service result and rejects unknown fields",()=>{
  const build="abcd1234".repeat(3), current={sync:"ok",social:"release"};
  const compare=code=>Stage.compareClient(code,build,current);
  const code="VT1-"+build+"-offline-ok";
  assert.deepEqual(compare(code),{state:"check",services:[
    {client:"offline",dispatcher:"ok",state:"client"},
    {client:"ok",dispatcher:"release",state:"dispatcher"}
  ]});
  assert.equal(compare(code.replace(build,"a".repeat(24))).state,"different");
  assert.equal(compare("VT1-"+build+"-ok-release").services[1].state,"both");
  assert.equal(compare("VT1-"+build+"-ok-timeout").services[1].state,"different");
  assert.equal(Stage.compareClient("VT1-"+build+"-ok-ok",build,{sync:"ok",social:"ok"}).state,"ok");
  for(const bad of [null,"",code+"-extra",code.replace("offline","constructor"),"secret",code.repeat(4)])
    assert.throws(()=>compare(bad),/VT1/);
});

test("client build covers runtime code without changing the database binding or service labels",()=>{
  const marker='internal const string StageBuild = "";';
  const settings={stage:"a".repeat(32),releases:{"player-sync":"b".repeat(24),social:"c".repeat(24)}};
  function stamp(source) {
    const files=new Map([["unity/CloudProfiles.cs",marker],["unity/SocialCloud.Presence.cs",marker]]);
    return stampUnity(files,settings,[source]);
  }
  assert.notEqual(stamp("old"),stamp("new"));
  assert.equal(stamp("old\r\n"),stamp("old\n"));
  assert.equal(settings.stage,"a".repeat(32));
  assert.equal(settings.releases.social,"c".repeat(24));
});
