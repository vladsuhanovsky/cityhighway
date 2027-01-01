// Build input comes only from this checkout. Never execute arbitrary kit HTML.
import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { packageFiles, connectionFor, verifyKit } from "../prepare.mjs";

const [output, kit] = process.argv.slice(2);
const demo = !kit;
let config, files;
if (demo) {
  config = connectionFor({CH_STAGE_URL:"https://demo.invalid",CH_STAGE_PUBLISHABLE_KEY:"sb_publishable_"+"x".repeat(26)});
  const client=readFileSync(new URL("../../../Assets/CityHighways/Presentation/CloudProfiles.cs",import.meta.url),"utf8");
  files=packageFiles(config,client);
} else {
  ({config,files}=verifyKit(kit));
}
let main=files.get("admin/index.html");
if (demo) {
  const marker=/^const connection = \{[^\r\n]+\};$/gm;
  if(main.match(marker)?.length!==1)throw Error("No embedded connection");
  main=main.replace(marker,"const connection = null;");
}
const policy = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src " +
  (demo ? "'none'" : config.url) + "; base-uri 'none'; form-action 'none'";
main = main.replace("<title>", '<meta http-equiv="Content-Security-Policy" content="'+policy+'">\n<title>');
writeFileSync(join(output,"index.html"),main);
writeFileSync(join(output,"drill.html"),files.get("admin/drill.html"));
writeFileSync(join(output,"scope.txt"),demo ? "demo" : config.stage);
