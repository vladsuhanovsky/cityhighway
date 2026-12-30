// Delivery is observed, never forced from the browser.
const Delivery = (() => {
  const states = {
    waiting: "Ждёт синхронизации",
    saved: "Есть квитанция",
    confirmed: "Подтверждено"
  };
  const filters = {
    pending: "Без подтверждения",
    late: "Ждут от 24 часов",
    ...states,
    all: "Все назначения"
  };
  function query(value, state, before) {
    const q = value.trim();
    if (q.startsWith("#") && (!/^#[1-9]\d{0,18}$/.test(q) || BigInt(q.slice(1)) > 9223372036854775807n))
      throw Error("После # укажите номер назначения.");
    const key = /^\d+$/.test(q) ? "steam:" + q : q;
    if (key.length > 64 || !Object.hasOwn(filters, state)) throw Error("Проверьте параметры поиска.");
    return { p_query: key, p_state: state, p_before: before ?? null };
  }
  function page(rows, {p_query: q, p_state: state, p_before: cursor}, now) {
    return rows.filter(r => !cursor || BigInt(r.id) < BigInt(cursor))
      .filter(r => !q || (q.startsWith("#") ? r.id === q.slice(1) :
        r.player_id === q || (!/^(steam|epic):/.test(q) && r.name.toLowerCase().includes(q.toLowerCase()))))
      .map(r => ({ ...r, late: !r.applied_at && now - Date.parse(r.created_at) >= 86400000 }))
      .filter(r => state === "all" || (state === "pending" && !r.applied_at) ||
        (state === "late" && r.late) || state === r.state)
      .sort((a, b) => BigInt(a.id) > BigInt(b.id) ? -1 : 1).slice(0, 11);
  }
  function value(row) {
    switch (row.kind) {
      case "grant_influence": return (row.amount > 0 ? "+" : "") + row.amount + " влияния";
      case "set_wallet": return "Баланс · " + row.amount;
      case "message": return row.note || "Сообщение без текста";
      default: return row.item_id;
    }
  }
  function advice(row) {
    if (row.state === "confirmed") return row.kind === "message"
      ? "Игра подтвердила получение. Отметки о прочтении нет."
      : "Игра подтвердила назначение. Текущее состояние игрока смотрите в профиле.";
    if (row.state === "saved")
      return "В облачном профиле есть квитанция. Дождитесь подтверждения от игры. Повторно выдавать не нужно.";
    if (row.banned) return "Профиль заблокирован. Проверьте причину в профиле и историю действий.";
    return row.late ? "Прошли сутки. Проверьте подключение и сохранение профиля перед новой выдачей."
      : "В облачной копии пока нет квитанции. Дождитесь синхронизации игры.";
  }
  return { states, filters, query, page, value, advice };
})();
if (typeof module !== "undefined" && module.exports) module.exports = Delivery;
