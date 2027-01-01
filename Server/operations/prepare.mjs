// Offline packaging only. Does not connect to either database or deploy anything.
import { randomUUID } from "node:crypto";
import { readFileSync, writeFileSync, mkdirSync, existsSync } from "node:fs";
import { dirname, join, resolve, relative, sep, isAbsolute } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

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
      () => "const connection = " + JSON.stringify(config) + ";"));
  }
  const ui = template.replace(stageTag, () => "<script>" + stage + "</script>")
    .replace(tag, () => "<script>" + transfer + "</script>")
    .replace(deliveryTag, () => "<script>" + delivery + "</script>");
  files.set("checks/transfer.js", transfer);
  for (const check of ["transfer", "pause", "resume"])
    files.set("checks/" + check + ".sql", read("Server/operations/" + check + ".sql"));
  if (ui.split("const connection = null;").length !== 2) throw Error("Invalid console template");
  files.set("admin/index.html", ui.replace("const connection = null;", "const connection = " + JSON.stringify(config) + ";"));
  files.set("unity/CloudProfiles.cs", clientFor(client, config));
  const presence = read("Assets/CityHighways/Presentation/SocialCloud.Presence.cs");
  if (!presence.includes("#if CITYHIGHWAYS_STAGE_PRESENCE")) throw Error("Missing staging presence gate");
  files.set("unity/SocialCloud.Presence.cs","#define CITYHIGHWAYS_STAGE_PRESENCE\n" + markStage(presence, config));
  for (const sql of ["20261119_players_admin", "20261120_social_records_clubs",
    "20261125_idempotent_social_records", "20261230_operations", "20261231_live_seats", "20270101_result_review",
    "20270102_delivery", "20270103_sync_finish", "20270104_cutover", "20270105_stage_status", "20270106_stage_binding", "20270107_guest_profiles",
    "20270108_guest_revisions"]) {
    const path = "migrations/" + sql + ".sql";
    files.set(path, read("Server/supabase/" + path));
  }
  files.set("checks/bind-stage.sql", "\\set stage_id " + config.stage + "\n" + read("Server/operations/bind-stage.sql"));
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
  files.set("stage-flags.env", "CH_STAGE_ID=" + config.stage + "\nMATCH_JOURNAL=1\nLIVE_SEATS=1\nSYNC_FINISH=1\nGUEST_PROFILES=1\nALLOW_UNVERIFIED=0\n");
  files.set("checks/preflight.sql",read("Server/operations/preflight.sql"));
  files.set("CHECKLIST.md",read("Server/operations/README.md"));
  return files;
}

if (process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url) {
  const destination = process.argv[2] && resolve(process.argv[2]);
  if (!destination || existsSync(destination)) throw Error("Specify a new, empty output path outside the repository");
  const config = connectionFor(process.env);
  const files = packageFiles(config, read("Assets/CityHighways/Presentation/CloudProfiles.cs"));
  if (process.argv[2] === "--check") {
    console.log("Verified staging inputs and", files.size, "files. No output written.");
  } else {
    const rel = relative(root,destination);
    if (!rel.startsWith(".."+sep) && !isAbsolute(rel))
      throw Error("Keep the staging build outside the repository");
    mkdirSync(destination);
    for (const [name, text] of files) {
      const file = join(destination,name);
      mkdirSync(dirname(file),{recursive:true});
      writeFileSync(file,text,{flag:"wx"});
    }
    console.log("Prepared",files.size,"files for",config.url,"without any deployment.");
  }
}
