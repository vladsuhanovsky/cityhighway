// City Highways — синхронизация профиля игрока.
//
// Игра присылает: платформу, билет входа (Steam: GetAuthTicketForWebApi("cityhighways")), профиль целиком,
// номера уже применённых действий администратора. Функция проверяет билет у Steam (ISteamUserAuth/
// AuthenticateUserTicket) и только так узнаёт SteamID — подделать чужой ID нельзя. Затем сохраняет профиль
// (кроме бана — его ставит только администратор), отмечает применённые действия и возвращает новые.
//
// Секреты функции: STEAM_WEB_API_KEY (издательский ключ Web API из Steamworks), STEAM_APP_ID.
// ALLOW_UNVERIFIED=1 — только для разработки (AppID 480 без своего ключа): SteamID берётся из запроса, профиль
// помечается verified=false.
import { guardStage } from "../_shared/stage.mjs";
import "jsr:@supabase/functions-js/edge-runtime.d.ts";
import { createClient } from "npm:@supabase/supabase-js@2";

const cors = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Headers": "authorization, x-client-info, apikey, content-type, x-viatopia-stage",
  "Access-Control-Allow-Methods": "POST, OPTIONS",
};

function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { ...cors, "Content-Type": "application/json" } });
}

type Verified = { userId: string; verified: boolean } | { error: string };

async function verifySteam(ticket: string, claimed: string): Promise<Verified> {
  const key = Deno.env.get("STEAM_WEB_API_KEY") ?? "";
  const appId = Deno.env.get("STEAM_APP_ID") ?? "";
  if (key && appId && ticket) {
    const url = `https://partner.steam-api.com/ISteamUserAuth/AuthenticateUserTicket/v1/?key=${encodeURIComponent(key)}` +
      `&appid=${encodeURIComponent(appId)}&ticket=${encodeURIComponent(ticket)}&identity=cityhighways`;
    const response = await fetch(url);
    if (!response.ok) return { error: `steam http ${response.status}` };
    const data = await response.json();
    const params = data?.response?.params;
    if (!params || params.result !== "OK" || !params.steamid) return { error: "steam ticket rejected" };
    return { userId: String(params.steamid), verified: true };
  }
  if (Deno.env.get("ALLOW_UNVERIFIED") === "1" && /^\d{5,20}$/.test(claimed)) return { userId: claimed, verified: false };
  return { error: "steam verification is not configured" };
}

const int = (v: unknown) => (Number.isFinite(Number(v)) ? Math.trunc(Number(v)) : 0);
const str = (v: unknown, max = 200) => (typeof v === "string" ? v.slice(0, max) : "");
const list = (v: unknown) => (Array.isArray(v) ? v.filter((x) => typeof x === "string").slice(0, 2000) : []);

// Match the Unity profile reader. A partial upload must not turn a missing
// balance into zero, discard inventory or make a later conflict unreadable.
const signed = (v: unknown) => typeof v === "number" && Number.isInteger(v) &&
  v >= -2147483648 && v <= 2147483647;
const counter = (v: unknown) => signed(v) && Number(v) >= 0;
const receipt = (id: unknown): id is number => typeof id === "number" && Number.isSafeInteger(id) && id > 0;
const array = (v: unknown): v is unknown[] => Array.isArray(v) && v.length <= 8192;
const textList = (v: unknown) => array(v) && v.every(item => typeof item === "string");

function validUpload(p: any) {
  if (!p || typeof p !== "object" || Array.isArray(p) ||
      !counter(p.wallet) || !counter(p.earnedTotal) || !counter(p.games) || !counter(p.wins) ||
      p.wins > p.games || !counter(p.dailyTotal) || !counter(p.containersOpened)) return false;
  if (![p.owned, p.achievements, p.marks, p.masteryDone].every(textList)) return false;
  for (const key of ["citizenPresets", "favoriteCitizens", "citizenPaints"])
    if (key in p && !textList(p[key])) return false;
  if (!array(p.appliedActions) || !p.appliedActions.every(receipt) ||
      new Set(p.appliedActions).size !== p.appliedActions.length) return false;
  if (!array(p.history) || !p.history.every((row: any) => row && signed(row.amount) &&
      typeof row.source === "string" && typeof row.time === "string" &&
      (row.note === undefined || typeof row.note === "string"))) return false;
  return array(p.characterProgress) && p.characterProgress.every((role: any) =>
    role && typeof role.kind === "string" && role.kind.trim().length > 0 &&
    counter(role.games) && counter(role.wins) && role.wins <= role.games && signed(role.metric));
}

// Guests can publish a display-only summary. No player-selected ID or cloud state.
async function guestSnapshot(body: any) {
  if (Deno.env.get("GUEST_PROFILES") !== "1") return json({ error: "disabled" }, 404);
  const review = body.action === "guest_review";
  const fields = ["action","platform","credential"];
  if (!review) fields.push("name","wallet","games","wins","version");
  const conditional = "baseRevision" in body || "revision" in body;
  const revision = (v: unknown) => typeof v === "string" && /^[0-9a-f]{32}$/.test(v) && !/^0+$/.test(v);
  if (!review && conditional) {
    fields.push("baseRevision","revision");
    if (!revision(body.revision) || body.revision === body.baseRevision ||
        (body.baseRevision !== "none" && !revision(body.baseRevision)))
      return json({ error: "invalid revision" }, 400);
  }
  const clean = (s: unknown, length: number) => typeof s === "string" && s.length <= length &&
    !/[<>\u0000-\u001f\u007f-\u009f]/.test(s);
  if (Object.keys(body).length !== fields.length || !fields.every(k => Object.hasOwn(body,k)) ||
      body.platform !== "guest" ||
      typeof body.credential !== "string" || !/^[0-9a-f]{64}$/.test(body.credential) ||
      /^0+$/.test(body.credential)) return json({ error: "invalid guest request" }, 400);
  const summary = (s: any) => clean(s.name,16) && s.name.trim() && counter(s.wallet) &&
    counter(s.games) && counter(s.wins) && s.wins <= s.games;
  if (!review && (body.action !== "guest_snapshot" || !summary(body) || !clean(body.version,64)))
    return json({ error: "invalid guest summary" }, 400);
  try {
    const hash = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(body.credential));
    const guest = Array.from(new Uint8Array(hash,0,16), b => b.toString(16).padStart(2,"0")).join("");
    const db = createClient(Deno.env.get("SUPABASE_URL")!, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!, {
      auth: { persistSession: false },
    });
    const identity = { id: "guest:" + guest, verified: false };
    if (review) {
      const { data, error } = await db.rpc("review_guest_snapshot",{ p_guest: guest });
      if (error === null && data?.result === "missing" && data.revision === "none")
        return json({ ...identity, result:"missing", revision:"none" });
      if (error === null && data?.result === "review" && revision(data.revision) && summary(data)) {
        const { name, wallet, games, wins } = data;
        return json({ ...identity, result:"review", revision:data.revision, name, wallet, games, wins });
      }
      // An unversioned record could change without detection between review and confirmation.
      return json({ error: "comparison unavailable" },503);
    }
    const args = {
      p_guest: guest, p_name: body.name.trim(), p_wallet: body.wallet,
      p_games: body.games, p_wins: body.wins, p_version: body.version
    };
    if (conditional) {
      const { data, error } = await db.rpc("commit_guest_snapshot",
        { ...args, p_base: body.baseRevision, p_revision: body.revision });
      if (error === null && data?.result === "conflict" && data.revision !== body.revision &&
          data.revision !== body.baseRevision && (data.revision === "none" || revision(data.revision)))
        return json({ ...identity, result:"conflict", revision:data.revision },409);
      if (error === null && data?.revision === body.revision && ["saved","repeat","refresh"].includes(data.result))
        return json({ ...identity, result:data.result, revision:data.revision });
    } else {
      const { data, error } = await db.rpc("save_guest_snapshot",args);
      if (error === null && data === true) return json(identity);
      if (error === null && data === false) return json({error:"update required"},409);
    }
  } catch { /* Never echo a credential or include the submitted summary in an error. */ }
  return json({ error: "guest service unavailable" }, 503);
}

Deno.serve(async (req: Request) => {
  if (req.method === "OPTIONS") return new Response("ok", { headers: cors });
  if (req.method !== "POST") return json({ error: "POST only" }, 405);
  const raw = await req.text();
  if (raw.length > 512 * 1024) return json({ error: "too large" }, 413);
  let body: any;
  try {
    body = JSON.parse(raw);
  } catch {
    return json({ error: "bad json" }, 400);
  }

  if (!body || typeof body !== "object" || Array.isArray(body)) return json({ error: "bad request" }, 400);
  const blocked = await guardStage("player-sync", req, body,
    (key: string) => Deno.env.get(key) ?? "", createClient, json);
  if (blocked) return blocked;
  if (body.platform === "guest" || body.action === "guest_snapshot" || body.action === "guest_review") {
    if (raw.length > 1024) return json({ error: "too large" }, 413);
    return guestSnapshot(body);
  }
  const platform = str(body.platform, 16);
  if (platform !== "steam") return json({ error: "unsupported platform" }, 400);
  const who = await verifySteam(str(body.ticket, 4096), str(body.claimedId, 32));
  if ("error" in who) return json({ error: who.error }, 401);

  const id = `${platform}:${who.userId}`;
  const db = createClient(Deno.env.get("SUPABASE_URL")!, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!, {
    auth: { persistSession: false },
  });

  const valid = (v: unknown) => typeof v === "string" && /^[0-9a-f]{32}$/.test(v);

  // A review is a read, even when the stored profile predates revision tracking.
  // Never run the upload path, stamp a legacy profile or acknowledge receipts here.
  if (body.action !== undefined) {
    if (body.action !== "review" || "profile" in body || "applied" in body)
      return json({ error: "invalid review request" }, 400);
    if (!who.verified || body.claimedId !== who.userId)
      return json({ error: "verified account required" }, 401);
    const { data, error } = await db.from("players").select("profile, verified").eq("id", id).maybeSingle();
    if (error) return json({ error: "profile lookup failed" }, 503);
    const remote = data?.profile;
    if (data?.verified !== true || remote?.steamId !== who.userId ||
        !valid(remote.cloudRevision) || remote.pendingCloudRevision !== "")
      return json({ error: "profile unavailable" }, 409);
    return json({ action: "review", id, platformUserId: who.userId, verified: true, remote });
  }

  // Без проверки (режим разработки) нельзя перезаписать профиль, который уже входил с настоящим билетом.
  if (!who.verified) {
    const { data: existing, error: existingError } = await db.from("players").select("verified").eq("id", id).maybeSingle();
    if (existingError) return json({ error: "profile lookup failed" }, 503);
    if (existing?.verified) return json({ error: "profile is verified; ticket required" }, 401);
  }

  const finishSync = Deno.env.get("SYNC_FINISH") === "1";
  if (finishSync && !who.verified) return json({ error: "verified account required" }, 401);

  const p = body.profile;
  const revision = p?.pendingCloudRevision;
  const base = p?.cloudRevision ?? "";
  if (!valid(revision) || (base !== "" && !valid(base)) || base === revision)
    return json({ error: "profile client update required" }, 426);
  if (body.claimedId !== who.userId || p.steamId !== who.userId)
    return json({ error: "profile account mismatch" }, 401);
  if (!validUpload(p)) return json({ error: "invalid profile data" }, 422);
  const conflict = async () => {
    const unavailable = () => json({ error: "profile_conflict" }, 409);
    // Never return private profile data on the development identity fallback.
    if (!who.verified || body.claimedId !== who.userId) return unavailable();
    const { data, error } = await db.from("players").select("profile, verified").eq("id", id).maybeSingle();
    if (error || !data?.verified || data.profile?.steamId !== who.userId) return unavailable();
    let remote = data.profile;
    if (remote.cloudRevision == null) {
      // Give a legacy snapshot a revision before offering the user a conditional replacement.
      remote = { ...remote, cloudRevision: crypto.randomUUID().replaceAll("-", ""), pendingCloudRevision: "" };
      const stamped = await db.from("players").update({ profile: remote })
        .eq("id", id).eq("verified", true).is("profile->>cloudRevision", null).select("id").maybeSingle();
      if (stamped.error || !stamped.data) return unavailable();
    }
    if (!valid(remote.cloudRevision)) return unavailable();
    return json({ error: "profile_conflict", id, platformUserId: who.userId, verified: true, remote }, 409);
  };
  const { data: current, error: readError } = await db.from("players")
    .select("profile, verified").eq("id", id).maybeSingle();
  if (readError) return json({ error: "profile lookup failed" }, 503);
  if (!who.verified && current?.verified) return json({ error: "profile is verified; ticket required" }, 401);
  if (current?.profile?.steamId && current.profile.steamId !== who.userId)
    return json({ error: "profile_conflict" }, 409);
  const previous = current?.profile?.cloudRevision ?? "";
  const repeated = previous === revision;
  if (!repeated && (previous !== base || (!current && base !== ""))) return conflict();

  // An unversioned save can be adopted only by a matching local snapshot.
  // JSONB object ordering is independent of Unity serialization order.
  let unchanged = false;
  if (current && !repeated) {
    const canonical = (value: any): any => Array.isArray(value) ? value.map(canonical) :
      value && typeof value === "object" ? Object.fromEntries(
        Object.keys(value).sort().map(k => [k, canonical(value[k])])) : value;
    const snapshot = ({ cloudRevision, pendingCloudRevision, ...progress }: any) =>
      JSON.stringify(canonical(progress));
    const same = snapshot(current.profile) === snapshot(p);
    if (!previous && !same) return conflict();
    unchanged = same && !!previous && current.verified === who.verified;
  }
  const row = {
    id,
    platform,
    platform_user_id: who.userId,
    name: str(p.name, 64),
    verified: who.verified,
    wallet: int(p.wallet),
    earned_total: int(p.earnedTotal),
    games: int(p.games),
    wins: int(p.wins),
    containers_opened: int(p.containersOpened),
    owned: list(p.owned),
    outfit: str(p.outfit, 1000),
    emblem: str(p.emblem, 64),
    title: str(p.title, 64),
    frame: str(p.frame, 64),
    achievements: list(p.achievements),
    profile: { ...p, cloudRevision: revision, pendingCloudRevision: "" },
    game_version: str(body.version, 32),
    last_seen: new Date().toISOString(),
  };
  if (!repeated && !unchanged) {
    if (!current) {
      const { error } = await db.from("players").insert(row);
      if (error?.code === "23505") return conflict();
      if (error) return json({ error: "profile insert failed" }, 503);
    } else {
      // The version predicate is evaluated by PostgreSQL in the write itself.
      let update = db.from("players").update(row).eq("id", id);
      update = base ? update.eq("profile->>cloudRevision", base)
                    : update.is("profile->>cloudRevision", null);
      if (!who.verified) update = update.eq("verified", false);
      const { data, error } = await update.select("id").maybeSingle();
      if (error) return json({ error: "profile update failed" }, 503);
      if (!data) return conflict();
    }
  }

  // Действия, которые игра уже применила, — отмечаем; остальные отдаём.
  // A retry can carry newer local progress under the same pending revision.
  // Only confirm receipts present in the copy actually committed to storage.
  const committed = repeated || unchanged ? current?.profile : row.profile;
  const saved = new Set<number>(Array.isArray(committed?.appliedActions) ? committed.appliedActions : []);
  const requested: unknown[] = Array.isArray(body.applied) ? body.applied : [];
  const applied = [...new Set(requested.filter(receipt).filter(n => saved.has(n)))].slice(0, 500);
  if (finishSync) {
    // Unchanged uploads keep the stored base revision. Echo the request revision
    // to Unity as usual, but lock and compare the actual committed version.
    const { data: result, error } = await db.rpc("finish_player_sync", {
      p_player: id, p_revision: committed.cloudRevision, p_receipts: applied,
    });
    if (error) return json({ error: "profile finalization failed" }, 503);
    if (result?.stale === true) return conflict();
    if (result?.stale !== false || typeof result.banned !== "boolean" ||
        typeof result.banReason !== "string" || !Array.isArray(result.actions) ||
        !Array.isArray(result.acknowledged) ||
        !result.acknowledged.every((n: unknown) => receipt(n) && applied.includes(n)))
      return json({ error: "invalid finalization response" }, 503);
    return json({
      id, platformUserId: who.userId, verified: true, revision, repeated, unchanged,
      banned: result.banned, banReason: result.banReason,
      acknowledged: result.acknowledged, actions: result.actions,
    });
  }

  if (applied.length > 0) {
    const { error: ackError } = await db.from("admin_actions").update({ applied_at: new Date().toISOString() })
      .eq("player_id", id).is("applied_at", null).in("id", applied);
    if (ackError) return json({ error: "action acknowledgement failed" }, 503);
  }
  const { data: player, error: playerError } = await db.from("players").select("banned, ban_reason").eq("id", id).single();
  if (playerError || !player || typeof player.banned !== "boolean") return json({ error: "player status unavailable" }, 503);
  const { data: actions, error: actionsError } = await db.from("admin_actions").select("id, kind, amount, item_id, note")
    .eq("player_id", id).is("applied_at", null).order("id");
  if (actionsError || !Array.isArray(actions)) return json({ error: "actions unavailable" }, 503);

  return json({
    id,
    platformUserId: who.userId,
    verified: who.verified,
    banned: player.banned,
    revision, repeated, unchanged,
    acknowledged: applied,
    banReason: player?.ban_reason ?? "",
    actions: actions.map((a) => ({ id: a.id, kind: a.kind, amount: a.amount, item: a.item_id, note: a.note })),
  });
});
