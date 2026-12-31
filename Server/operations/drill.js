// Shared by the offline stopwatch and the PostgreSQL fixture. No connection or player data.
const Drill = (() => {
  const format = "viatopia-drill-v1";
  const limit = 8192;
  const day = 86400000;
  const scenarios = {
    cutover: "Переключение",
    rollback: "Прямой возврат",
    recovery: "Восстановление с изменениями"
  };
  const labels = {
    pause: "Остановка записи",
    snapshot: "Снимки и проверка паузы",
    backup: "Резервная копия",
    restore: "Восстановление и проверка прав",
    compare: "Сверка данных",
    resume: "Возобновление записи"
  };
  function phases(scenario) {
    check(Object.hasOwn(scenarios, scenario));
    return Object.keys(labels).filter(k => scenario !== "rollback" || (k !== "backup" && k !== "restore"));
  }
  function check(ok) {
    if (!ok) throw Error("Нужен завершённый отчёт ViaTopia о репетиции.");
  }
  function fields(obj, keys) {
    check(obj && typeof obj === "object" && !Array.isArray(obj) &&
      Object.keys(obj).length === keys.length && keys.every(k => Object.hasOwn(obj,k)));
  }
  const total = run => Object.values(run.ms).reduce((a,b) => a+b, 0);
  function validate(doc) {
    fields(doc, ["format","source","started","runs"]);
    check(doc.format === format && ["manual","fixture"].includes(doc.source));
    check(typeof doc.started === "string" && Number.isFinite(Date.parse(doc.started)) &&
      new Date(doc.started).toISOString() === doc.started);
    check(Array.isArray(doc.runs) && doc.runs.length === (doc.source === "manual" ? 1 : 3));
    const seen = new Set();
    for (const run of doc.runs) {
      fields(run, ["scenario","ms","bytes"]);
      check(typeof run.scenario === "string" && !seen.has(run.scenario));
      seen.add(run.scenario);
      fields(run.ms, phases(run.scenario));
      for (const ms of Object.values(run.ms)) check(Number.isSafeInteger(ms) && ms >= 0);
      check(total(run) > 0 && total(run) <= day);
      if (doc.source === "manual" || run.scenario === "rollback") check(run.bytes === null);
      else check(Number.isSafeInteger(run.bytes) && run.bytes > 0);
    }
    return doc;
  }
  function parse(text) {
    check(typeof text === "string" && text.length <= limit);
    return validate(JSON.parse(text));
  }
  function report(source, started, runs) {
    return validate({ format, source, started, runs });
  }
  // Round the boundaries, not the durations. Individual intervals must add up exactly.
  function timer(scenario, now = () => performance.now()) {
    let keys = phases(scenario);
    const ms = {};
    const start = now();
    let elapsed = 0, index = 0;
    function read() {
      const t = Math.round(now() - start);
      check(Number.isSafeInteger(t) && t >= elapsed && t <= day);
      return t;
    }
    return {
      get current() { return keys[index]; },
      // A rejected direct return is part of the pre-backup checks, not a new outage.
      recover() {
        check(scenario === "rollback" && keys[index] === "compare");
        elapsed = read();
        ms.snapshot = elapsed - ms.pause;
        scenario = "recovery";
        keys = phases(scenario);
        index = keys.indexOf("backup");
      },
      progress() { return { ...ms, ...(index < keys.length ? { [keys[index]]: read() - elapsed } : {}) }; },
      mark(key) {
        check(index < keys.length && key === keys[index]);
        const t = read();
        ms[key] = t - elapsed;
        elapsed = t;
        index++;
      },
      finish(bytes = null) {
        check(index === keys.length && elapsed > 0);
        return { scenario, ms: { ...ms }, bytes };
      }
    };
  }
  function summary(run, budgetSeconds) {
    const duration = total(run);
    const longest = phases(run.scenario).reduce((a,b) => run.ms[b] > run.ms[a] ? b : a);
    check(budgetSeconds === null || (Number.isInteger(budgetSeconds) && budgetSeconds > 0 && budgetSeconds <= 86400));
    return { duration, longest, delta: budgetSeconds === null ? null : duration - budgetSeconds * 1000 };
  }
  return { limit, scenarios, phases, labels, report, parse, timer, summary };
})();
if (typeof module !== "undefined" && module.exports) module.exports = Drill;
