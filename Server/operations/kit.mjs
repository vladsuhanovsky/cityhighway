// Read untrusted kit data as text only. Checks detect copy errors, not malicious replacements.
// Always verify against the trusted checkout before shipping a kit.
import { createHash } from "node:crypto";
import { readFileSync, readdirSync, lstatSync, realpathSync } from "node:fs";
import { join, relative, sep, isAbsolute, resolve, dirname, basename } from "node:path";

const format = "viatopia-kit-1";
const ordered = map => [...map.keys()].sort();
const normalized = text => text.replaceAll("\r\n","\n");
const digest = text => createHash("sha256").update(normalized(text)).digest("hex");
function sums(files) {
  return Object.fromEntries(ordered(files).filter(name=>name!=="kit.json")
    .map(name=>[name,digest(files.get(name))]));
}

// Per-route build labels do not contain the URL, key, database label or any user data.
export function stampRoutes(files) {
  const versions = {};
  for (const service of ["player-sync","social"]) {
    const prefix = "functions/"+service+"/";
    const source = ordered(files).filter(name=>name.startsWith(prefix)||name.startsWith("functions/_shared/"))
      .map(name=>[name,digest(files.get(name))]);
    const release = digest(JSON.stringify(source)).slice(0,24);
    const entry = prefix+"index.ts";
    const marker = "createClient, json);";
    const handler = files.get(entry);
    if (!handler || handler.split(marker).length!==2) throw Error("Unexpected stage guard in "+entry);
    files.set(entry,handler.replace(marker,'createClient, json, "'+release+'");'));
    versions[service] = release;
  }
  return versions;
}
// Both Unity overlay files must come from the same package even when the database
// binding survives a rebuild. A rotated public key also changes the build stamp.
export function stampUnity(files, settings, runtimeSources) {
  const paths=["unity/CloudProfiles.cs","unity/SocialCloud.Presence.cs"];
  const hashes=paths.map(path=>digest(files.get(path)));
  // A changed guest client must not present the old diagnostic build code.
  for(const source of runtimeSources)hashes.push(digest(source));
  const build=digest(JSON.stringify([hashes,settings.releases])).slice(0,24);
  const marker='internal const string StageBuild = "";';
  const stamp=[build,settings.releases["player-sync"],settings.releases.social].join(".");
  for(const path of paths) {
    const source=files.get(path);
    if(source.split(marker).length!==2)throw Error("Missing or duplicate Unity build marker");
    files.set(path,source.replace(marker,'internal const string StageBuild = "'+stamp+'";'));
  }
  return build;
}

export function manifest(files) {
  return JSON.stringify({format, files:sums(files)},null,2)+"\n";
}

function readDirectory(root) {
  const files = new Map();
  let total=0;
  function walk(prefix) {
    for(const entry of readdirSync(join(root,prefix),{withFileTypes:true})) {
      const path=prefix+entry.name;
      if(entry.isSymbolicLink() || !/^[a-zA-Z0-9._-]+$/.test(entry.name))
        throw Error("Unexpected file name or link in kit");
      if(entry.isDirectory() && path.split("/").length<4) { walk(path+"/"); continue; }
      if(!entry.isFile() || files.size>=256) throw Error("Unexpected kit structure");
      const file = join(root,path);
      total += lstatSync(file).size;
      if(total>16*1024*1024)throw Error("Kit exceeds size limit");
      files.set(path,normalized(readFileSync(file,"utf8")));
    }
  }
  if(!lstatSync(root).isDirectory())throw Error("Use a kit directory, not a link");
  walk("");
  return files;
}
function mismatches(files,expected) {
  const actual=sums(files);
  return [...new Set([...Object.keys(actual), ...Object.keys(expected)])]
    .filter(k=>!Object.hasOwn(actual,k)||!Object.hasOwn(expected,k)||actual[k]!==expected[k]);
}
function failChanges(names,expected) {
  if(!names.length)return;
  // Do not echo names supplied only by an unknown manifest or file.
  const known=names.filter(name=>expected?.has(name)).slice(0,5);
  throw Error("Kit contents differ ("+names.length+"). "+(known.length?known.join(", ")+". ":"")+"Rebuild from a clean source.");
}

export function inspectKit(root, connectionFor, allowLegacy=false) {
  const files = readDirectory(root);
  const read = path => files.get(path) || "";
  const legacy = !files.has("kit.json");
  if (!legacy) {
    let index;
    try { index=JSON.parse(read("kit.json")); } catch { throw Error("Unreadable kit manifest"); }
    if(index?.format!==format || !index.files || typeof index.files!=="object" || Array.isArray(index.files))
      throw Error("Invalid kit manifest");
    failChanges(mismatches(files,index.files));
    if(read("kit.json")!==manifest(files))throw Error("Noncanonical kit manifest");
  } else if(!allowLegacy)throw Error("Kit manifest required");
  const matches = [...read("admin/index.html").matchAll(/^const connection = (\{[^\n]+\});$/gm)];
  if(matches.length!==1)throw Error("Missing or ambiguous kit connection");
  let raw;
  try { raw=JSON.parse(matches[0][1]); } catch { throw Error("Invalid kit connection"); }
  if(typeof raw?.url!=="string"||typeof raw.key!=="string"||typeof raw.stage!=="string"||
     !/^[a-f0-9]{32}$/.test(raw.stage)||/^0+$/.test(raw.stage))throw Error("Invalid kit label");
  const config=connectionFor({CH_STAGE_URL:raw.url,CH_STAGE_PUBLISHABLE_KEY:raw.key});
  config.stage=raw.stage;
  if(legacy && (raw.releases || matches[0][1]!==JSON.stringify(config)))throw Error("Not a legacy kit");
  for(const name of ["checks/stage-check.mjs","checks/guest-drill.mjs"]) {
    const lines=read(name).split("\n").filter(l=>l.startsWith("const connection = "));
    if(lines.length!==1||lines[0]!==matches[0][0]) throw Error("Mixed kit endpoints");
  }
  function setting(text,field,value) {
    const lines=text.split("\n").map(line=>line.trim()).filter(line=>line.startsWith(field+" "));
    return lines.length===1 && lines[0]===field+' = "'+value+'";';
  }
  const client=read("unity/CloudProfiles.cs");
  const labels=read("stage-flags.env").split("\n").filter(l=>/^\s*CH_STAGE_ID\s*=/.test(l));
  const bindings=read("checks/bind-stage.sql").split("\n").filter(l=>/^\s*\\set\s+stage_id\s/.test(l));
  if(!setting(client,"public const string Url",config.url) ||
     !setting(client,"public const string PublishableKey",config.key) ||
     ![client,read("unity/SocialCloud.Presence.cs")].every(s=>setting(s,"internal const string StageId",config.stage)) ||
     bindings.length!==1 || bindings[0]!=="\\set stage_id "+config.stage ||
     labels.length!==1 || labels[0]!=="CH_STAGE_ID="+config.stage)
    throw Error("Mixed kit identity");
  return {config,files,legacy};
}

export function compareKit(files,expected) {
  failChanges(mismatches(files,sums(expected)),expected);
  if(files.get("kit.json")!==expected.get("kit.json"))throw Error("Kit manifest differs from checkout");
}

export function updateTarget(previous,target,stage) {
  if(previous.config.stage!==stage || previous.config.url!==target.url)
    throw Error("Update requires the same origin and explicit previous CH_STAGE_ID");
  return {...target,stage};
}

export function checkDestination(destination,roots) {
  const path=join(realpathSync(dirname(resolve(destination))),basename(destination));
  for(const root of roots) {
    const rel=relative(realpathSync(root),path);
    if(!rel || (rel!==".." && !rel.startsWith(".."+sep) && !isAbsolute(rel)))
      throw Error("Keep the new kit outside the repository and previous kit");
  }
}

export function changes(previous, next) {
  if(previous.config.stage!==next.config.stage || previous.config.url!==next.config.url)
    throw Error("Compare only kits for the same stage and origin");
  const before=sums(previous.files), after=sums(next.files);
  const paths=[...new Set([...Object.keys(before),...Object.keys(after)])].sort();
  const groups = {
    database:["migrations/"], playerSync:["functions/player-sync/","functions/_shared/"],
    social:["functions/social/","functions/_shared/"], unity:["unity/"], dispatcher:["admin/"],
    flags:["stage-flags.env"], checks:["checks/"], guide:["CHECKLIST.md"]
  };
  const changed=paths.filter(name=>before[name]!==after[name]);
  const affected = Object.keys(groups).filter(group=>changed.some(path=>groups[group].some(prefix=>path.startsWith(prefix))));
  if(changed.some(path=>!Object.values(groups).flat().some(prefix=>path.startsWith(prefix))))affected.push("other");
  return {format:"viatopia-kit-diff-1",legacy:previous.legacy,
    keyChanged:previous.config.key!==next.config.key, changedFiles:changed.length, affected,
    reviewMigrationHistory:changed.some(name=>name.startsWith("migrations/")&&Object.hasOwn(before,name))};
}
