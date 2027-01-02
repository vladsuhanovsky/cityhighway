// Offline packaging only. Does not connect to either database or deploy anything.
import { randomUUID } from "node:crypto";
import { readFileSync, writeFileSync, mkdirSync, existsSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

import { stampUnity, stampRoutes, manifest, changes, inspectKit, compareKit, updateTarget, checkDestination } from "./kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, "../..");
const read = path => readFileSync(join(root, path), "utf8");

export function connectionFor(env) {
  const url = env.CH_STAGE_URL || "";
  const key = env.CH_STAGE_PUBLISHABLE_KEY || "";
  if (!/^https:\/\/[a-z0-9.-]+$/.test(url) || new URL(url).origin !== url ||
      !url.includes(".") || /\.supabase\.co$/.test(url) || url.endsWith("."))
    throw Error("Set CH_STAGE_URL to a dedicated HTTPS origin without a path");
  if (!/^sb_publishable_[a-zA-Z0-9_-]{20,180}$/.test(key))
    throw Error("Only a staging publishable key is allowed");
  return { url, key, stage: randomUUID().replaceAll("-", "") };
}

function markStage(source, config) {
  const marker = 'internal const string StageId = "";';
  if (!/^[0-9a-f]{32}$/.test(config.stage) || source.split(marker).length !== 2)
    throw Error("Unexpected Unity staging marker");
  return source.replace(marker, 'internal const string StageId = "' + config.stage + '";');
}

export function clientFor(source, config) {
  for (const [field, value] of [["Url", config.url], ["PublishableKey", config.key]]) {
    const pattern = new RegExp('(public const string ' + field + ' = )"[^"]*";', 'g');
    if ((source.match(pattern) || []).length !== 1) throw Error("Unexpected Unity configuration layout");
    source = source.replace(pattern, (_, prefix) => prefix + JSON.stringify(value) + ";");
  }
  return markStage(source, config);
}

export function packageFiles(config, client) {
  const files = new Map();
  files.set("functions/_shared/stage.mjs", read("Server/supabase/functions/_shared/stage.mjs"));
  // Include only local function dependencies. No test fixtures, .env files or database dumps.
  function addFunction(path) {
    if (files.has(path)) return;
    if (!/^functions\/(social|player-sync)\/[a-z0-9-]+\.(mjs|ts)$/.test(path)) throw Error("Unexpected import");
    const source = read("Server/supabase/" + path);
    files.set(path,source);
    for (const [,dep] of source.matchAll(/from\s+["']\.\/([^"']+)["']/g))
      addFunction(path.slice(0,path.lastIndexOf("/")+1) + dep);
  }
  addFunction("functions/player-sync/index.ts");
  addFunction("functions/social/index.ts");
  const settings = {url:config.url,key:config.key,stage:config.stage,releases:stampRoutes(files)};
  files.set("unity/CloudProfiles.cs", clientFor(client, config));
  const presence = read("Assets/CityHighways/Presentation/SocialCloud.Presence.cs");
  if (!presence.includes("#if CITYHIGHWAYS_STAGE_PRESENCE")) throw Error("Missing staging presence gate");
  files.set("unity/SocialCloud.Presence.cs","#define CITYHIGHWAYS_STAGE_PRESENCE\n" + markStage(presence, config));
  const runtime=unitySources.filter(name=>!files.has("unity/"+name))
    .map(name=>read("Assets/CityHighways/Presentation/"+name));
  settings.build=stampUnity(files,settings,runtime);
  const drill = read("Server/operations/drill.js");
  const stopwatch = read("Server/operations/drill.html");
  const drillTag = '<script src="drill.js"></script>';
  if (stopwatch.split(drillTag).length !== 2 || /<\/script/i.test(drill)) throw Error("Invalid stopwatch");
  files.set("admin/drill.html", stopwatch.replace(drillTag, () => "<script>" + drill + "</script>"));
  const transfer = read("Server/operations/transfer.js");
  const tag = '<script src="transfer.js"></script>';
  const template = read("Server/operations/index.html");
  if (template.split(tag).length !== 2 || /<\/script/i.test(transfer)) throw Error("Invalid transfer script");
  const delivery = read("Server/operations/delivery.js");
  const deliveryTag = '<script src="delivery.js"></script>';
  if (template.split(deliveryTag).length !== 2 || /<\/script/i.test(delivery)) throw Error("Invalid delivery script");
  const stage = read("Server/operations/stage.js");
  const stageTag = '<script src="stage.js"></script>';
  if (template.split(stageTag).length !== 2 || /<\/script/i.test(stage)) throw Error("Invalid stage script");
  files.set("checks/stage.js",stage);
  for (const script of ["stage-check.mjs","guest-drill.mjs"]) {
    const source = read("Server/operations/" + script);
    if (source.split("const connection = null;").length !== 2) throw Error("Invalid kit checker");
    files.set("checks/"+script,source.replace("const connection = null;",
      () => "const connection = " + JSON.stringify(settings) + ";"));
  }
  const ui = template.replace(stageTag, () => "<script>" + stage + "</script>")
    .replace(tag, () => "<script>" + transfer + "</script>")
    .replace(deliveryTag, () => "<script>" + delivery + "</script>");
  files.set("checks/transfer.js", transfer);
  for (const check of ["transfer", "pause", "resume"])
    files.set("checks/" + check + ".sql", read("Server/operations/" + check + ".sql"));
  if (ui.split("const connection = null;").length !== 2) throw Error("Invalid console template");
  files.set("admin/index.html", ui.replace("const connection = null;", "const connection = " + JSON.stringify(settings) + ";"));
  for (const sql of ["20261119_players_admin", "20261120_social_records_clubs",
    "20261125_idempotent_social_records", "20261230_operations", "20261231_live_seats", "20270101_result_review",
    "20270102_delivery", "20270103_sync_finish", "20270104_cutover", "20270105_stage_status", "20270106_stage_binding", "20270107_guest_profiles",
    "20270108_guest_revisions"]) {
    const path = "migrations/" + sql + ".sql";
    files.set(path, read("Server/supabase/" + path));
  }
  files.set("checks/bind-stage.sql", "\\set stage_id " + config.stage + "\n" + read("Server/operations/bind-stage.sql"));
  files.set("stage-flags.env", "CH_STAGE_ID=" + config.stage + "\nMATCH_JOURNAL=1\nLIVE_SEATS=1\nSYNC_FINISH=1\nGUEST_PROFILES=1\nALLOW_UNVERIFIED=0\n");
  files.set("checks/preflight.sql",read("Server/operations/preflight.sql"));
  files.set("CHECKLIST.md",read("Server/operations/README.md"));
  files.set("kit.json",manifest(files));
  return files;
}

const clientSource = () => read("Assets/CityHighways/Presentation/CloudProfiles.cs");

export function verifyKit(path) {
  const {config,files}=inspectKit(path,connectionFor);
  const expected=packageFiles(config,clientSource());
  compareKit(files,expected);
  // Only serve regenerated source from this checkout, never HTML supplied by the kit.
  return {config,files:expected};
}

// Compare an unpacked Unity project without modifying it or following paths in the kit.
const unitySources = ["CloudProfiles.cs","SocialCloud.Presence.cs","GameIdentity.cs",
  "MenuProfilePage.Stage.cs","GuestProfiles.cs","MenuProfilePage.cs"];
export function verifyUnity(kit,project) {
  const {files}=verifyKit(kit);
  const dir="Assets/CityHighways/Presentation/";
  const changed=[];
  for(const name of unitySources) {
    const expected=files.get("unity/"+name) ?? read(dir+name);
    let source;
    try { source=readFileSync(join(project,dir,name),"utf8"); }
    catch { changed.push(name); continue; }
    if(source.replaceAll("\r\n","\n")!==expected.replaceAll("\r\n","\n")) changed.push(name);
  }
  if(changed.length)throw Error("Unity sources missing or different: "+changed.join(", "));
  return JSON.parse(files.get("admin/index.html").match(/^const connection = (.*);$/m)[1]).build;
}

function prepare(args) {
  const [mode,previous,stage,out]=args;
  if(mode==="--verify-unity" && args.length===3) {
    const build=verifyUnity(previous,args[2]);
    console.log("Unity staging sources match ·",build.slice(0,8));
    return;
  }
  if(mode==="--compare" && args.length===3) {
    const before=inspectKit(previous,connectionFor,true);
    const after=verifyKit(args[2]);
    console.log(JSON.stringify(changes(before,after)));
    return;
  }
  if(mode==="--verify" && args.length===2) {
    const {files}=verifyKit(previous);
    console.log("Kit matches this checkout ·", files.size, "files");
    return;
  }
  const update=mode==="--update" || mode==="--update-501";
  if(!mode || (update ? args.length!==4 : args.length!==1 || (mode.startsWith("-") && mode!=="--check")))
    throw Error("Use OUTPUT, --check, --verify KIT, --verify-unity KIT PROJECT, --compare OLD NEW or --update KIT STAGE_ID OUTPUT");
  let config=connectionFor(process.env);
  if(update) {
    const old=inspectKit(previous,connectionFor,mode==="--update-501");
    if(old.legacy)console.warn("Legacy kit: identity checks only. Verify its origin independently.");
    config=updateTarget(old,config,stage);
  }
  const files=packageFiles(config,clientSource());
  if(mode==="--check") {
    console.log("Verified staging inputs and",files.size,"files. No output written.");
    return;
  }
  const destination=resolve(update?out:mode);
  if(existsSync(destination))throw Error("Choose a new output directory");
  checkDestination(destination,update?[root,previous]:[root]);
  mkdirSync(destination);
  for(const [name,text] of files) {
    const file=join(destination,name);
    mkdirSync(dirname(file),{recursive:true});
    writeFileSync(file,text,{flag:"wx"});
  }
  verifyKit(destination);
  console.log(update?"Updated kit, same stage.":"New stage.",files.size,"files verified. No deployment.");
}

if(process.argv[1] && pathToFileURL(resolve(process.argv[1])).href===import.meta.url) {
  try { prepare(process.argv.slice(2)); }
  catch(error) {
    console.error(error.code ? "Kit file operation failed: "+error.code : error.message);
    process.exitCode=1;
  }
}
