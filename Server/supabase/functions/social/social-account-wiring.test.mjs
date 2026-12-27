import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";

const source = (path) => readFileSync(new URL("../../../../" + path, import.meta.url), "utf8");
const sync = source("Assets/CityHighways/Presentation/CloudProfiles.cs");
const cloudDelivery = source("Assets/CityHighways/Presentation/CloudProfileDelivery.cs");
const cloudResponse = source("Assets/CityHighways/Presentation/CloudProfileResponse.cs");
const schedule = source("Assets/CityHighways/Presentation/CloudProfileSyncSchedule.cs");
const profiles = source("Assets/CityHighways/Presentation/Profiles.cs");
const social = source("Assets/CityHighways/Presentation/SocialCloud.cs");
const delivery = source("Assets/CityHighways/Presentation/SocialCloud.ReportQueue.cs");
const scope = source("Assets/CityHighways/Presentation/SocialAccountScope.cs");
const ghosts = source("Assets/CityHighways/Presentation/Ghosts.cs");
const menu = source("Assets/CityHighways/Presentation/MenuClubPage.cs");

test("Steam account epoch never treats A-B-A as the previous A network session", () => {
  assert.match(scope, /unchecked \{ _generation\+\+; \}/);
  assert.match(scope, /generation == _generation/);
  assert.match(scope, /SocialReportOutbox\.ValidOwner\(steamId\)/);
  assert.match(scope, /string\.Equals\(_owner, owner, StringComparison\.Ordinal\)/);
});

// Check order at the actual call sites. A missing section must not quietly
// turn into slice(-1), and a failure should identify the missing guard.
function section(text, start, end) {
  const first = text.indexOf(start);
  assert.notEqual(first, -1, "Missing " + start);
  const last = end ? text.indexOf(end, first + start.length) : text.length;
  assert.ok(last > first, "Missing end of " + start);
  return text.slice(first, last).replace(/\s+/g, " ");
}

function inOrder(text, ...checks) {
  let offset = 0;
  for (const check of checks) {
    const found = text.indexOf(check, offset);
    assert.ok(found >= offset, "Missing or out of order: " + check);
    offset = found + check.length;
  }
}

const begin = section(sync, "public static void SyncNow()", "static void Send(PlayerProfile");
const send = section(sync, "static void Send(PlayerProfile");
const commit = section(cloudDelivery, "internal static Result Commit(", "static void ApplyAction(");

test("cloud profile sync clears stale state and ignores old ticket or HTTP callbacks", () => {
  const reset = section(sync, "static void EnsureSteamAccount()", "public static string ServerId");
  inOrder(reset, "unchecked { _accountEpoch++; }", "Schedule.Reset(Now);", "AbortRequest();",
    'ServerId = "";', 'LastSuccess = "";', "Messages.Clear();");
  assert.match(sync, /static bool Current\(int epoch, string owner, int token\) =>\s*_accountEpoch == epoch && CurrentSteamId\(\) == owner && Schedule\.IsCurrent\(token\);/);
  inOrder(begin, "EnsureSteamAccount();", "if (!Schedule.TryBegin(Now, out int token)) return;",
    "int epoch = _accountEpoch;", "steam.RequestWebApiTicket(TicketIdentity, ticket =>",
    "EnsureSteamAccount();", "if (!Current(epoch, owner, token) || !Schedule.WaitingForTicket) return;",
    "if (Schedule.TicketExpired(Now))", "Issue.Timeout); return;",
    "if (!Schedule.BeginHttp(token, Now))", "Issue.Timeout); return;",
    "Send(profile, owner, ticket, epoch, token);");
  inOrder(send, "operation.completed += _ =>", "if (ReferenceEquals(_inFlight, web)) _inFlight = null;",
    "EnsureSteamAccount();", "if (!Current(epoch, steamId, token)) { web.Dispose(); return; }",
    "if (Schedule.HttpExpired(Now))", "Issue.Timeout); return;", "web.downloadHandler");
  assert.match(schedule, /public void Reset\(float now\)\s*\{\s*Advance\(\);/);
  assert.match(schedule, /public bool TryBegin\(float now, out int token\)[\s\S]*?if \(Busy \|\| now < _retryAt\) return false;\s*Advance\(\);/);
  assert.match(schedule, /public bool IsCurrent\(int token\) => Busy && token != 0 && token == _token;/);
});

test("profile sync response must match the authenticated Steam identity before applying actions", () => {
  inOrder(send, "if (!ReferenceEquals(Target, profile))", "Issue.Account); return;",
    "if (!CloudProfileResponse.TryRead(text, out var response))", "Issue.Invalid); return;",
    "CloudProfileDelivery.Commit(profile, response, steamId, revision, request.applied, Profiles.TrySaveLocal, Messages)",
    "if (delivery == CloudProfileDelivery.Result.Invalid)", "Issue.Invalid); return;",
    "if (delivery == CloudProfileDelivery.Result.StorageFailed)", "Issue.Storage); return;",
    "ServerId = response.id;", "Schedule.Complete(token, Now);");
  inOrder(commit, "profile.steamId != owner || response.platformUserId != owner ||",
    'response.id != "steam:" + owner ||', "revision != profile.pendingCloudRevision || response.revision != revision ||",
    "!ValidActions(response.actions)) return Result.Invalid;", "ApplyAction(staged, action, messages);",
    "CopyFields(staged, profile);", "saved = persist();");
});

test("profile success and conflict responses use separate validation before changing state", () => {
  inOrder(send, "if (web.responseCode == 409)", "!conflict.verified", 'conflict.id != "steam:" + steamId',
    "conflict.platformUserId != steamId", "!ValidSnapshot(conflict.remote, steamId)",
    "Issue.Invalid); return;", "_remote = conflict.remote;", "_conflict = true;", "Fail(token, message); return;",
    "if (web.result != UnityWebRequest.Result.Success)", "CloudProfileResponse.TryRead(");
  inOrder(section(cloudResponse, "internal static bool TryRead("), "SocialReportAck.TryReadRoot(",
    'root.TryGetValue("banned"', 'root.TryGetValue("actions"', "ReadReceipts(",
    "SocialReportAck.ReadLong(", 'kind == "grant_influence" || kind == "set_wallet"',
    "SocialReportAck.ReadInt(", "response = new CloudProfiles.SyncResponse");
});

test("cloud profile upload and receipt acknowledgement require successful local persistence", () => {
  inOrder(begin, "if (!Profiles.TrySaveLocal())", "Issue.Storage); return;", "if (!Schedule.BeginHttp(token, Now))");
  inOrder(send, "applied = CloudActionReceipts.Batch(profile.appliedActions)", "web.SendWebRequest();",
    "request.applied, Profiles.TrySaveLocal, Messages");
  inOrder(section(cloudDelivery, "static bool ValidActions(", "internal static Result Commit("),
    "if (actions == null) return false;", "if (action == null || action.id <= 0 || !ids.Add(action.id)) return false;");
  inOrder(commit, "CopyFields(profile, before);", "staged.appliedActions = new List<long>",
    "CloudActionReceipts.Confirm(staged.appliedActions, sent ?? Array.Empty<long>(), response.acknowledged, response.actions.Select(a => a.id))",
    "if (!applied.Add(action.id)) continue;", "ApplyAction(staged, action, messages);", "staged.appliedActions.Add(action.id);",
    "CopyFields(staged, profile);", "saved = persist();", "finally { if (!saved) CopyFields(before, profile); }",
    "if (!saved) return Result.StorageFailed;", "notifications.AddRange(messages);");
  assert.match(schedule, /new HashSet<long>\(sent\);[\s\S]*?confirmed\.IntersectWith\(acknowledged\);[\s\S]*?confirmed\.ExceptWith\(outstanding\);[\s\S]*?pending\.RemoveAll\(confirmed\.Contains\)/);
  assert.match(profiles, /public static bool TrySaveLocal\(\) => WriteBook\(false\);/);
  assert.match(profiles, /static bool WriteBook\(bool match\)[\s\S]*?if \(_readFailed\) return false;[\s\S]*?string json = JsonUtility\.ToJson\(book, true\);[\s\S]*?ReplayStorageIO\.WriteAtomic\(FilePath, json\);\s*MatchJournal\.Clear\(FilePath\);[\s\S]*?ProfileBackups\.Capture\(FilePath, json\);[\s\S]*?return true;[\s\S]*?catch \(Exception e\)[\s\S]*?return false;/);
});

test("social availability cannot reuse another Steam account's previous profile sync", () => {
  assert.match(social, /CloudProfiles\.ServerId == "steam:" \+ steam\.SteamId/);
  assert.match(social, /CloudProfiles\.ServerId != "steam:" \+ steam\.SteamId/);
});

test("Steam session change clears cached friends, club, news and busy refresh flags", () => {
  assert.match(social, /if \(!_accountScope\.Update\(owner\)\) return;/);
  assert.match(social, /FriendRecords\.Clear\(\);[\s\S]*?Club = null;[\s\S]*?News\.Clear\(\);/);
  assert.match(social, /_friendsBusy = false;[\s\S]*?_clubBusy = false;/);
  assert.match(social, /public static void Tick\(\)[\s\S]*?EnsureSocialAccount\(\);[\s\S]*?if \(!Available\) return;/);
});

test("ticket callbacks and HTTP responses from older sessions cannot mutate social state", () => {
  assert.match(social, /string owner = _accountScope\.Owner;[\s\S]*?int epoch = _accountScope\.Generation/);
  assert.match(social, /if \(!_accountScope\.Matches\(owner, epoch\) \|\|[\s\S]*?steam\.SteamId != owner/);
  assert.match(social, /if \(expectedSteamId != null\)[\s\S]*?reportFailure\?\.Invoke\("Steam account changed", 0\)/);
  assert.match(social, /operation = web\.SendWebRequest\(\);[\s\S]*?operation\.completed[\s\S]*?EnsureSocialAccount\(\);[\s\S]*?if \(!_accountScope\.Matches\(owner, epoch\)/);
});

test("queued reports stay owner-bound while social UI switches accounts", () => {
  assert.match(delivery, /static void QueueReport\(Request request, string key\)[\s\S]*?EnsureSocialAccount\(\);/);
  assert.match(delivery, /static void TrySendQueuedReport\(\)[\s\S]*?EnsureSocialAccount\(\);/);
  assert.match(delivery, /ReportOutbox\.Next\(steam\.SteamId, nowTicks\)/);
  assert.match(delivery, /expectedSteamId: entry\.ownerSteamId/);
});

test("friends and club ghosts cannot reuse old Steam session replay caches", () => {
  assert.match(ghosts, /SteamOwner = SocialCloud\.CurrentSteamAccount/);
  assert.match(ghosts, /SteamGeneration = SocialCloud\.CurrentAccountGeneration/);
  assert.match(ghosts, /!SocialCloud\.BelongsToCurrentSession\(SteamOwner, SteamGeneration\)/);
  assert.match(ghosts, /_ = SocialCloud\.CurrentSteamAccount/);
});

test("club menu resets session-bound invite, search and club results", () => {
  assert.match(menu, /string owner = SocialCloud\.CurrentSteamAccount/);
  assert.match(menu, /int generation = SocialCloud\.CurrentAccountGeneration/);
  assert.match(menu, /_viewSteamGeneration != generation \|\| _viewSteamAccount != owner/);
  assert.match(menu, /_found = null;[\s\S]*?_query = "";[\s\S]*?_code = "";/);
});

test("lobby club tag and logo never read stale session caches", () => {
  assert.match(social, /public static string ClubTag[\s\S]*?EnsureSocialAccount\(\);[\s\S]*?return Club != null/);
  assert.match(social, /public static string ClubLogoId[\s\S]*?EnsureSocialAccount\(\);[\s\S]*?return Club != null/);
});

test("ticket timeouts and old report callbacks cannot release the next session's upload", () => {
  assert.match(social, /Tickets\.CancelAll\(\);\s*_reportInFlight = null;/);
  assert.match(social, /EnsureSocialAccount\(\);\s*Tickets\.Tick\(\);[\s\S]*?if \(!Available\) return;/);
  assert.match(delivery, /bool Finish\(\)[\s\S]*?!_accountScope\.Matches\(entry\.ownerSteamId, generation\)[\s\S]*?!ReferenceEquals\(_reportInFlight, entry\)\) return false;\s*_reportInFlight = null;/);
  assert.match(delivery, /Send<ReportResponse>\(request, response =>\s*\{\s*if \(!Finish\(\)\) return;/);
  assert.match(delivery, /reportFailure: \(message, status\) =>\s*\{\s*if \(!Finish\(\)\) return;/);
});

test("signed-out menus cannot show a cached SteamId's pending report count", () => {
  assert.match(delivery, /public static int PendingReportsForCurrentAccount[\s\S]*?EnsureSocialAccount\(\);[\s\S]*?string owner = _accountScope\.Owner/);
});

test("direct social club state access always refreshes the current account scope", () => {
  assert.match(social, /public static ClubState Club[\s\S]*?get \{ EnsureSocialAccount\(\); return _club; \}/);
});
