// Run only on a disposable, isolated staging kit. Uses two logical devices holding
// the same newly generated key. No ability to target an existing account.
import { createRequire } from "node:module";
import { randomUUID } from "node:crypto";
import { resolve } from "node:path";
import { pathToFileURL } from "node:url";
const Stage = createRequire(import.meta.url)("./stage.js");
const connection = null;
const revision = () => randomUUID().replaceAll("-","");

export async function rehearse(config, args, request = fetch, log = console.log) {
  if (!config || args.length !== 2 || args[0] !== "--create-test-guest" || args[1] !== config.stage)
    throw Error("Нужен комплект стенда и явное подтверждение --create-test-guest CH_STAGE_ID.");
  let step = "проверка служб";
  try {
    const codes = await Stage.diagnose(config,request);
    if (Object.values(codes).some(code=>code !== "ok")) throw Error();
    const session = await Stage.guestSession(config,request);
    const send = async (label, fields, status, expected) => {
      step = label;
      const response = await session.send(fields);
      if (response.status !== status) throw Error();
      const data = await response.json();
      const target = {id:session.id,verified:false,...expected};
      if (Object.keys(data).length !== Object.keys(target).length ||
          !Object.keys(target).every(k=>Object.hasOwn(data,k) && data[k] === target[k])) throw Error();
      log("OK · "+label);
    };
    const stats = n => ({name:"QA ViaTopia",wallet:10*n,games:n,wins:n-1});
    const write = (baseRevision,revision,n) =>
      ({action:"guest_snapshot",baseRevision,revision,version:"stage-drill",...stats(n)});
    const read = (label,revision,n) => send(label,{},200,{result:"review",revision,...stats(n)});
    const a=revision(), b=revision(), c=revision(), d=revision();
    await send("Новый идентификатор",{},200,{result:"missing",revision:"none"});
    await send("Первая отправка A",write("none",a,1),200,{result:"saved",revision:a});
    await read("Плановая сверка без записи",a,1);
    await read("Сверка после перезапуска",a,1);
    await send("Повтор A после потери ответа",write("none",a,1),200,{result:"repeat",revision:a});
    await send("Новая партия без связи",write("none",a,2),200,{result:"refresh",revision:a});
    await read("До повторной отправки",a,1);
    await send("Обновление B",write(a,b,2),200,{result:"saved",revision:b});
    await send("Устаревшая отправка A",write(a,c,3),409,{result:"conflict",revision:b});
    await read("Сравнение на A",b,2);
    await send("Изменение B во время сравнения",write(b,c,3),200,{result:"saved",revision:c});
    await send("Устаревшее подтверждение A",write(b,d,4),409,{result:"conflict",revision:c});
    await read("Повторное сравнение на A",c,3);
    await send("Подтверждение A",write(c,d,4),200,{result:"saved",revision:d});
    await read("Проверка итоговой сводки",d,4);
    log("Готово · QA ViaTopia · 4 обновления · 4 партии · 3 победы · 40 влияния");
  } catch {
    // Drop raw network errors, including those containing request bodies or URLs.
    throw Error("Проверка остановлена на шаге «"+step+"». Проверьте стенд и наличие тестовой записи.");
  }
}

if (process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url) {
  try { await rehearse(connection,process.argv.slice(2)); }
  catch (error) { console.error(error.message); process.exitCode = 1; }
}
