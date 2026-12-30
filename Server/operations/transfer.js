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
    fields(doc, ["format", "capture", "capturedAt", "tables", "sequences"]);
    check(doc.format === "cityhighways-transfer-v1" &&
      typeof doc.capture === "string" && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(doc.capture));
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
    return { before: a.capturedAt, after: b.capturedAt, rows, issues: rows.filter(r => r.problem) };
  }
  function sample() {
    const source = {
      format: "cityhighways-transfer-v1",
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
    copy.tables.players.checksum = "b".repeat(64);
    copy.tables.record_pool.count = "1379";
    copy.tables.record_pool.checksum = "c".repeat(64);
    return compare(JSON.stringify(source), JSON.stringify(copy));
  }
  return { limit, compare, sample };
})();

if (typeof module !== "undefined" && module.exports) {
  module.exports = Transfer;
  if (require.main === module) {
    const fs = require("node:fs");
    try {
      if (process.argv.length !== 4) throw Error();
      const inputs = process.argv.slice(2).map(path => {
        const stat = fs.statSync(path);
        if (!stat.isFile() || stat.size > Transfer.limit) throw Error();
        return fs.readFileSync(path, "utf8");
      });
      const { rows, issues } = Transfer.compare(...inputs);
      console.log("Проверено", rows.length, "· расхождений", issues.length);
      for (const item of issues) console.error(item.label, "·", item.problem);
      if (issues.length) process.exitCode = 1;
    } catch {
      console.error("Нужны два разных отчёта transfer.sql. Запустите node transfer.js before.json after.json");
      process.exitCode = 2;
    }
  }
}
