// A public kit label prevents accidental cross-environment traffic. This is
// independent of Steam authentication and must never grant player privileges.
export async function guardStage(service, request, body, env, createClient, json, release = "") {
  const stage = env("CH_STAGE_ID");
  const header = request.headers.get("x-viatopia-stage");
  const probe = body.action === "stage_check";
  if (!stage && header === null && !probe) return null;
  if (!/^[0-9a-f]{32}$/.test(stage) || (probe
    ? Object.keys(body).length !== 2 || body.stage !== stage || header !== null
    : header !== stage)) return json({ error: "unavailable" }, 404);

  const url = env("SUPABASE_URL"), key = env("SUPABASE_SERVICE_ROLE_KEY");
  const ready = env("ALLOW_UNVERIFIED") === "0" &&
    (service === "social" ? env("LIVE_SEATS") === "1" && env("MATCH_JOURNAL") === "1"
      : service === "player-sync" && env("SYNC_FINISH") === "1") &&
    /^[1-9][0-9]*$/.test(env("STEAM_APP_ID")) && !!env("STEAM_WEB_API_KEY").trim() &&
    !!url.trim() && !!key.trim();
  let database = "unchecked";
  if (ready) {
    database = "unavailable";
    try {
      const client = createClient(url, key, { auth: { persistSession: false } });
      const { data, error } = await client.rpc("stage_matches", { p_stage: stage })
        .abortSignal(AbortSignal.timeout(4500));
      if (error === null && typeof data === "boolean") database = data ? "match" : "mismatch";
    } catch { /* Do not forward URLs, database errors or credentials. */ }
  }
  if (probe) return json({ service, protocol: 2, ready, database, ...(release ? {release} : {}) });
  return database === "match" ? null : json({ error: "stage unavailable" }, 503);
}
