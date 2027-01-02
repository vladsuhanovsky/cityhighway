// Shared by the operator console and the packaged Node checker.
const Stage = (() => {
  const services = Object.freeze(["player-sync", "social"]);
  function status(value, summary = false) {
    if (value?.schema !== 13 || typeof value.paused !== "boolean" ||
        typeof value.checked_at !== "string" || !Number.isFinite(Date.parse(value.checked_at)))
      throw Error("Нет достоверного ответа о состоянии записи.");
    if (summary && (["pending","late","seats","guests","guest_legacy"].some(k => !Number.isSafeInteger(value[k]) || value[k] < 0)
        || value.late > value.pending || value.guest_legacy > value.guests)) throw Error("Некорректная сводка стенда.");
    return value;
  }

  function validate(config, service) {
    if (!services.includes(service) || !/^[0-9a-f]{32}$/.test(config.stage) ||
        !/^https:\/\/[a-z0-9.-]+$/.test(config.url) || new URL(config.url).origin !== config.url ||
        !/^sb_publishable_[a-zA-Z0-9_-]{20,180}$/.test(config.key)) throw Error("Invalid stage settings");
  }
  async function check(config, service, request = fetch, observed = null) {
    validate(config,service);
    try {
      const response = await request(config.url + "/functions/v1/" + service, {
        method: "POST", redirect: "error", cache: "no-store", credentials: "omit",
        headers: { apikey: config.key, "Content-Type": "application/json" },
        body: JSON.stringify({ action: "stage_check", stage: config.stage }),
        signal: AbortSignal.timeout(8000)
      });
      if (response.status === 404) return "package";
      if (response.status === 401 || response.status === 403) return "access";
      if (response.status === 429) return "limited";
      if (response.status !== 200) return "gateway";
      const result = await response.json();
      if (result?.protocol !== 2 || result.service !== service || typeof result.ready !== "boolean")
        return "unexpected";
      if (!result.ready) return result.database === "unchecked" ? "settings" : "unexpected";
      if (result.database === "match") {
        if (config.releases) {
          const expected = config.releases[service];
          if (observed && typeof result.release === "string" && /^[0-9a-f]{24}$/.test(result.release))
            observed[service] = result.release;
          if (typeof expected !== "string" || !/^[0-9a-f]{24}$/.test(expected) || result.release !== expected)
            return "release";
        }
        return "ok";
      }
      if (result.database === "mismatch") return "binding";
      return result.database === "unavailable" ? "database" : "unexpected";
    } catch (error) {
      return error?.name === "TimeoutError" ? "timeout" : "offline";
    }
  }

  // Probe the same read path as Unity. A fresh key has no server record.
  // Never reuse a player's key and never pass admin authorization to a game service.
  function hex(bytes) {
    return Array.from(bytes, b=>b.toString(16).padStart(2,"0")).join("");
  }
  async function guestSession(config, request = fetch) {
    validate(config,"player-sync");
    const credential = hex(crypto.getRandomValues(new Uint8Array(32)));
    const hash = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(credential));
    const id = "guest:" + hex(new Uint8Array(hash,0,16));
    async function send(fields = {}) {
      const response = await request(config.url + "/functions/v1/player-sync", {
        method:"POST", credentials:"omit", cache:"no-store", redirect:"error",
        headers:{apikey:config.key,"Content-Type":"application/json","X-ViaTopia-Stage":config.stage},
        body:JSON.stringify({action:"guest_review", ...fields, platform:"guest", credential}),
        signal:AbortSignal.timeout(8000)
      });
      return response;
    }
    return { id, send };
  }

  async function guests(config, request) {
    try {
      const probe = await guestSession(config,request);
      const response = await probe.send();
      if (response.status === 401 || response.status === 403) return "access";
      if (response.status === 404) return "disabled";
      if (response.status === 503) return "review";
      if (response.status === 429) return "limited";
      if (response.status !== 200) return "gateway";
      const data = await response.json().catch(()=>null);
      return data?.id === probe.id && data.verified === false && data.result === "missing" &&
        data.revision === "none" && Object.keys(data).length === 4 ? "ok" : "unexpected";
    } catch (error) {
      return error?.name === "TimeoutError" ? "timeout" : "offline";
    }
  }

  async function diagnose(config, request = fetch, observed = null) {
    const [sync,social] = await Promise.all(services.map(service=>check(config,service,request,observed)));
    const guest = sync === "ok" ? await guests(config,request) : "skipped";
    return { sync, social, guest };
  }

  // Explicit allowlist for a shareable diagnostic report. No account or environment fields.
  function report(codes, demo = false) {
    const safe = value => typeof value === "string" && Object.hasOwn(hints,value) ? value : "unexpected";
    return { format:"viatopia-stage-1", checkedAt:new Date().toISOString(), demo:demo === true,
      sync:safe(codes.sync), social:safe(codes.social), guest:safe(codes.guest) };
  }

  // Parse only the intentionally small Unity support code. Do not retain arbitrary pasted data.
  function compareClient(code, build, current) {
    const matched=typeof code==="string" && code.length<=96 &&
      /^VT1-([a-f0-9]{24})-([a-z]+)-([a-z]+)$/.exec(code.trim());
    const valid=["ok","access","package","gateway","binding","settings","database","timeout",
      "offline","unexpected","limited","release"];
    if(!matched || !valid.includes(matched[2]) || !valid.includes(matched[3]))
      throw Error("Вставьте код VT1 из раздела «Аккаунт» тестовой игры.");
    if(matched[1]!==build) return {state:"different"};
    const services=["sync","social"].map((key,i)=>{
      const client=matched[i+2], consoleCode=current[key];
      const state=consoleCode==="ok" ? (client==="ok"?"ok":"client")
        : client==="ok" ? "dispatcher" : (client===consoleCode?"both":"different");
      return {client,dispatcher:consoleCode,state};
    });
    return {state:services.every(s=>s.state==="ok")?"ok":"check",services};
  }

  // Keep the baseline in memory and never compare two accounts by display name.
  function guestSnapshot(row) {
    if (row?.platform !== "guest" || row.verified !== false || typeof row.id !== "string" ||
        !/^guest:[0-9a-f]{32}$/.test(row.id) || typeof row.name !== "string" ||
        typeof row.game_version !== "string" || typeof row.last_seen !== "string" ||
        !Number.isFinite(Date.parse(row.last_seen)) ||
        ![row.guest_updates,row.games,row.wins,row.wallet].every(n=>Number.isSafeInteger(n)&&n>=0) ||
        row.wins>row.games) return null;
    const {id,name,guest_updates,games,wins,wallet,last_seen,game_version}=row;
    return Object.freeze({id,name,guest_updates,games,wins,wallet,last_seen,game_version});
  }

  function guestDelta(baseline,row) {
    const current=guestSnapshot(row);
    if (!current || !baseline || current.id!==baseline.id) return null;
    const writes=current.guest_updates-baseline.guest_updates;
    const changed=["name","wallet","games","wins","game_version"].filter(key=>baseline[key]!==current[key]);
    const touched=baseline.last_seen!==current.last_seen;
    const state=writes<0?"rollback":!current.guest_updates?"legacy":!baseline.guest_updates?"upgrade":
      writes?"updated":changed.length||touched?"inconsistent":"unchanged";
    return {state,writes,changed,current};
  }

  const hints = Object.freeze({
    release: "Версия службы отличается. Разместите функцию с зависимостями из текущего комплекта.",
    disabled: "Проверьте GUEST_PROFILES=1 и версию player-sync.",
    review: "Проверьте миграцию 13 и доступ службы к review_guest_snapshot.",
    limited: "Шлюз ограничил частоту запросов. Повторите проверку позже.",
    skipped: "Сначала восстановите синхронизацию профилей.",
    ok: "Настройки и привязка базы к комплекту проверены.",
    binding: "Метка базы не совпала. Проверьте адрес службы и привязку после восстановления.",
    database: "База не ответила на проверку. Проверьте доступ службы, миграцию 11 и соединение.",
    package: "Проверьте маршрут и идентификатор комплекта.",
    access: "Шлюз отклонил запрос. Проверьте клиентский ключ и правила доступа.",
    gateway: "Проверьте маршрут шлюза и версию функции.",
    unexpected: "Ответ другой службы или несовместимой версии.",
    settings: "Проверьте настройки функции, Steam и запрет входа без проверки.",
    timeout: "Нет ответа за 8 секунд.",
    offline: "Проверьте сеть, HTTPS, разрешения браузера и доступность службы."
  });
  return { services, status, check, hints, diagnose, report, guestSession, compareClient, guestSnapshot, guestDelta };
})();
if (typeof module !== "undefined" && module.exports) module.exports = Stage;
