// Shared by the operator console and the packaged Node checker.
const Stage = (() => {
  const services = Object.freeze(["player-sync", "social"]);
  function status(value, summary = false) {
    if (value?.schema !== 10 || typeof value.paused !== "boolean" ||
        typeof value.checked_at !== "string" || !Number.isFinite(Date.parse(value.checked_at)))
      throw Error("Нет достоверного ответа о состоянии записи.");
    if (summary && (["pending","late","seats"].some(k => !Number.isSafeInteger(value[k]) || value[k] < 0)
        || value.late > value.pending)) throw Error("Некорректная сводка стенда.");
    return value;
  }

  async function check(config, service, request = fetch) {
    if (!services.includes(service) || !/^[0-9a-f]{32}$/.test(config.stage) ||
        !/^https:\/\/[a-z0-9.-]+$/.test(config.url) || new URL(config.url).origin !== config.url ||
        !/^sb_publishable_[a-zA-Z0-9_-]{20,180}$/.test(config.key)) throw Error("Invalid stage settings");
    try {
      const response = await request(config.url + "/functions/v1/" + service, {
        method: "POST", redirect: "error", cache: "no-store", credentials: "omit",
        headers: { apikey: config.key, "Content-Type": "application/json" },
        body: JSON.stringify({ action: "stage_check", stage: config.stage }),
        signal: AbortSignal.timeout(8000)
      });
      if (response.status === 404) return "package";
      if (response.status === 401 || response.status === 403) return "access";
      if (response.status !== 200) return "gateway";
      const result = await response.json();
      if (result?.protocol !== 1 || result.service !== service || typeof result.ready !== "boolean")
        return "unexpected";
      return result.ready ? "ok" : "settings";
    } catch (error) {
      return error?.name === "TimeoutError" ? "timeout" : "offline";
    }
  }

  const hints = Object.freeze({
    ok: "Служба отвечает. Обязательные настройки заданы.",
    package: "Проверьте маршрут и идентификатор комплекта.",
    access: "Шлюз отклонил запрос. Проверьте клиентский ключ и правила доступа.",
    gateway: "Проверьте маршрут шлюза и версию функции.",
    unexpected: "Ответ другой службы или несовместимой версии.",
    settings: "Проверьте настройки функции, Steam и запрет входа без проверки.",
    timeout: "Нет ответа за 8 секунд.",
    offline: "Проверьте сеть, HTTPS, разрешения браузера и доступность службы."
  });
  return { services, status, check, hints };
})();
if (typeof module !== "undefined" && module.exports) module.exports = Stage;
