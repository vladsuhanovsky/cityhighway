// Run from the prepared kit. The two routes verify their database binding without accessing profiles.
import { createRequire } from "node:module";
const Stage = createRequire(import.meta.url)("./stage.js");
const connection = null;
if (!connection) throw Error("Run checks/stage-check.mjs from the prepared staging kit");
const results = await Promise.all(Stage.services.map(service => Stage.check(connection, service)));
for (const [i, code] of results.entries()) {
  console.log(Stage.services[i], "·", Stage.hints[code]);
  if (code !== "ok") process.exitCode = 1;
}
