// Run from the prepared kit. The two routes verify their database binding without accessing profiles.
import { createRequire } from "node:module";
const Stage = createRequire(import.meta.url)("./stage.js");
const connection = null;
if (!connection) throw Error("Run checks/stage-check.mjs from the prepared staging kit");
const codes = await Stage.diagnose(connection);
if (process.argv.includes("--json")) {
  console.log(JSON.stringify(Stage.report(codes)));
} else {
  for (const [label,code] of [["player-sync",codes.sync],["social",codes.social],["guest",codes.guest]]) {
    console.log(label, "·", label === "guest" && code === "ok"
      ? "Сравнение доступно. Тестовый профиль не создавался." : Stage.hints[code]);
  }
}
if (Object.values(codes).some(code=>code !== "ok")) process.exitCode = 1;
