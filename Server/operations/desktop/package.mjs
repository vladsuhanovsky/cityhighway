// Build input comes only from this checkout. Never execute arbitrary kit HTML.
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { packageFiles, connectionFor } from "../prepare.mjs";

const [output, kit] = process.argv.slice(2);
const demo = !kit;
let config;
if (demo) {
  config = connectionFor({CH_STAGE_URL:"https://demo.invalid",CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"x".repeat(26)});
} else {
  const page = readFileSync(join(kit,"admin/index.html"),"utf8");
  const marker = page.match(/^const connection = (\{[^\r\n]+\});$/m);
  if (!marker) throw Error("Expected an admin page from a prepared kit");
  const raw = JSON.parse(marker[1]);
  config = connectionFor({CH_STAGE_URL:raw.url,CH_STAGE_PUBLISHABLE_KEY:raw.key});
  if (typeof raw.stage !== "string" || !/^[0-9a-f]{32}$/.test(raw.stage)) throw Error("Invalid stage marker");
  config.stage = raw.stage;
  if (!readFileSync(join(kit,"stage-flags.env"),"utf8").split(/\r?\n/).includes("CH_STAGE_ID="+config.stage))
    throw Error("Kit mismatch");
}
const client = readFileSync(new URL("../../../Assets/CityHighways/Presentation/CloudProfiles.cs",import.meta.url),"utf8");
const files = packageFiles(config,client);
const connection = "const connection = "+JSON.stringify(config)+";";
let main = files.get("admin/index.html");
if (!main.includes(connection)) throw Error("No embedded connection");
if (demo) main = main.replace(connection, "const connection = null;");
else if (main.replaceAll("\r\n","\n") !== readFileSync(join(kit,"admin/index.html"),"utf8").replaceAll("\r\n","\n"))
  throw Error("Build the kit and the desktop app from the same commit");
const policy = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src " +
  (demo ? "'none'" : config.url) + "; base-uri 'none'; form-action 'none'";
main = main.replace("<title>", '<meta http-equiv="Content-Security-Policy" content="'+policy+'">\n<title>');
writeFileSync(join(output,"index.html"),main);
writeFileSync(join(output,"drill.html"),files.get("admin/drill.html"));
writeFileSync(join(output,"scope.txt"),demo ? "demo" : config.stage);
