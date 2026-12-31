// Same offline checks in the console and Node CLI. Never log file contents.
const Transfer = (() => {
  const labels = Object.freeze({
      "players": "Профили",
      "admins": "Администраторы",
      "admin_actions": "Назначения игрокам",
      "records": "Рекорды",
      "clubs": "Клубы",
      "club_members": "Участники клубов",
      "club_weeks": "Недельные цели",
      "club_contrib": "Вклад игроков",
      "club_logos": "Эмблемы",
      "club_report_receipts": "Квитанции партий",
      "match_reports": "Отчёты о партиях",
      "operation_log": "Журнал действий",
      "record_pool": "Архив повторов"
  });
  const areas = Object.keys(labels);
  const counters = ["records", "admin_actions"];
  const limit = 32768;
  const max = 9223372036854775807n;
  function check(condition) {
    if (!condition) throw Error("Неверный формат отчёта. Сформируйте его с помощью transfer.sql.");
  }
  function fields(obj, keys) {
    check(obj && typeof obj === "object" && !Array.isArray(obj) &&
      Object.keys(obj).length === keys.length && keys.every(key => Object.hasOwn(obj, key)));
  }
  function integer(value) {
    check(typeof value === "string" && /^(0|[1-9]\d{0,18})$/.test(value) && BigInt(value) <= max);
  }
  function parse(text) {
    check(typeof text === "string" && text.length <= limit);
    let doc;
    try { doc = JSON.parse(text); } catch { check(false); }
    const legacy = doc?.format === "cityhighways-transfer-v1";
    const uuid = value => typeof value === "string" && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(value);
    fields(doc, ["format", "capture", "capturedAt", "tables", "sequences", ...(legacy ? [] : ["pause"])]);
    check(uuid(doc.capture) && (legacy || (doc.format === "cityhighways-transfer-v2" &&
      (doc.pause === null || uuid(doc.pause)))));
    check(typeof doc.capturedAt === "string" && Number.isFinite(Date.parse(doc.capturedAt)) &&
      new Date(doc.capturedAt).toISOString() === doc.capturedAt);
    fields(doc.tables, areas);
    for (const key of areas) {
      const row = doc.tables[key];
      fields(row, ["count", "checksum"]);
      integer(row.count);
      check(typeof row.checksum === "string" && /^[0-9a-f]{64}$/.test(row.checksum));
    }
    fields(doc.sequences, counters);
    for (const key of counters) {
      const seq = doc.sequences[key];
      fields(seq, ["last", "called", "maximum"]);
      integer(seq.last);
      integer(seq.maximum);
      check(seq.last !== "0" && typeof seq.called === "boolean");
    }
    return doc;
  }
  function next(seq) {
    return BigInt(seq.last) + (seq.called ? 1n : 0n);
  }
  function compare(source, target) {
    const a = parse(source), b = parse(target);
    if (a.capture === b.capture) throw Error("Выбран один и тот же отчёт. Снимите второй отчёт после восстановления.");
    const rows = areas.map(key => {
      const left = a.tables[key], right = b.tables[key];
      const problem = left.count !== right.count ? "Число строк" :
        left.checksum !== right.checksum ? "Содержимое" : "";
      return { label: labels[key], left: left.count, right: right.count, problem };
    });
    for (const key of counters) {
      const l = a.sequences[key], r = b.sequences[key];
      const unsafe = s => next(s) <= BigInt(s.maximum) || next(s) > max;
      const problem = unsafe(l) || unsafe(r) ? "Недопустимый ID" :
        l.last !== r.last || l.called !== r.called || l.maximum !== r.maximum ? "Счётчик ID" : "";
      rows.push({ label: labels[key] + " · следующий ID", left: String(next(l)), right: String(next(r)), problem });
    }
    const issues = rows.filter(r => r.problem);
    const paused = a.pause === undefined || b.pause === undefined ? "unknown" :
      !a.pause || !b.pause ? "open" : a.pause === b.pause ? "shared" : "separate";
    return { before: a.capturedAt, after: b.capturedAt, rows, issues, paused };
  }
  function assess(result, mode) {
    if (mode === "compare") return { ok: !result.issues.length, message: "Только сверка данных" };
    check(mode === "cutover" || mode === "rollback");
    if (result.paused === "unknown") return { ok: false, message: "Нужны новые отчёты с состоянием записи." };
    if (result.paused === "open") return { ok: false, message: "Запись не остановлена на обеих базах. Проверьте паузу." };
    if (mode === "cutover" && result.paused !== "shared")
      return { ok: false, message: "Копия и источник относятся к разным паузам. Повторите восстановление." };
    if (mode === "rollback" && result.paused !== "separate")
      return { ok: false, message: "Для отката заново остановите запись на новом сервере и снимите свежие отчёты." };
    if (result.issues.length) return { ok: false, message: mode === "rollback"
      ? "Прямой возврат заблокирован. Перенесите новые данные и проверьте восстановление."
      : "Устраните расхождения перед переключением." };
    return { ok: true, message: mode === "rollback"
      ? "Данные совпали после повторной паузы. Проверьте маршрутизацию и состояние серверов."
      : "Данные и пауза совпали. До включения записи проверьте серверы, доступ и маршрутизацию." };
  }
  function sample(mode = "cutover") {
    const source = {
      format: "cityhighways-transfer-v2",
      pause: "10000000-0000-4000-8000-000000000001",
      capture: "00000000-0000-4000-8000-000000000001",
      capturedAt: "2026-12-30T09:00:00.000Z",
      tables: Object.fromEntries(areas.map((key, i) =>
        [key, { count: String([248, 2, 39, 126, 16, 104, 49, 314, 18, 826, 1940, 62, 1380][i]), checksum: "a".repeat(64) }])),
      sequences: { records: { last: "143", called: true, maximum: "143" },
        admin_actions: { last: "39", called: true, maximum: "39" } }
    };
    const copy = structuredClone(source);
    copy.capture = "00000000-0000-4000-8000-000000000002";
    copy.capturedAt = "2026-12-30T09:14:00.000Z";
    if (mode === "rollback") copy.pause = "10000000-0000-4000-8000-000000000002";
    copy.tables.players.checksum = "b".repeat(64);
    copy.tables.record_pool.count = "1379";
    copy.tables.record_pool.checksum = "c".repeat(64);
    return compare(JSON.stringify(source), JSON.stringify(copy));
  }
  return { limit, compare, assess, sample };
})();

if (typeof module !== "undefined" && module.exports) {
  module.exports = Transfer;
  if (require.main === module) {
    const fs = require("node:fs");
    try {
      const args = process.argv.slice(2);
      const mode = args.length === 2 ? "compare" : args.shift()?.replace(/^--/, "");
      if (args.length !== 2 || !["compare", "cutover", "rollback"].includes(mode)) throw Error();
      const inputs = args.map(path => {
        const stat = fs.statSync(path);
        if (!stat.isFile() || stat.size > Transfer.limit) throw Error();
        return fs.readFileSync(path, "utf8");
      });
      const result = Transfer.compare(...inputs);
      const { rows, issues } = result;
      const decision = Transfer.assess(result, mode);
      console.log(decision.message);
      console.log("Проверено", rows.length, "· расхождений", issues.length);
      for (const item of issues) console.error(item.label, "·", item.problem);
      if (!decision.ok) process.exitCode = 1;
    } catch {
      console.error("Нужны два разных отчёта transfer.sql. Запустите node transfer.js before.json after.json");
      process.exitCode = 2;
    }
  }
}
