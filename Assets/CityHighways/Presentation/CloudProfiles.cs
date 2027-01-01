using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Профили в облаке (Supabase): профиль игрока Steam хранится на сервере под ID, совпадающим с его SteamID
    /// (запись «steam:&lt;SteamID64&gt;»), чтобы у разработчика был доступ ко всем профилям через админ-панель
    /// (Server/admin/index.html).
    ///
    /// Как это работает: игра просит у Steam билет входа (GetAuthTicketForWebApi) и отправляет его вместе с профилем
    /// в функцию player-sync. Сервер проверяет билет у Steam — только так он узнаёт SteamID, подставить чужой нельзя.
    /// В ответ приходят бан и действия администратора (начислить влияние, выдать или забрать вещь, сообщение) —
    /// игра применяет их и в следующий раз сообщает, какие применила.
    ///
    /// Синхронизация: при запуске, через 8 с после любого сохранения профиля и раз в 5 минут. Для локальной игры доступна отдельная добровольная отправка сводки. Ключ в коде — публичный (publishable): он не даёт доступа к таблицам,
    /// всё идёт через функцию.
    /// </summary>
    public static class CloudProfiles
    {
        internal const string StageId = "";
        internal const string StageBuild = "";

        internal static void ApplyStageHeader(UnityWebRequest web)
        {
            if (!string.IsNullOrEmpty(StageId))
                web.SetRequestHeader("X-ViaTopia-Stage", StageId);
        }

        public const string Url = "https://nswqxnjyxlrtfzdlounk.supabase.co";
        public const string PublishableKey = "sb_publishable_uawmnbX-MRpqMCeWBFZdCA_0yXpJ_qK";
        const string Function = "/functions/v1/player-sync";
        const string TicketIdentity = "cityhighways";

        [Serializable]
        class SyncRequest
        {
            public string platform;
            public string ticket;
            public string claimedId;
            public string version;
            public long[] applied;
            public PlayerProfile profile;
        }

        [Serializable]
        public class AdminAction
        {
            public long id;
            public string kind;
            public int amount;
            public string item;
            public string note;
        }

        [Serializable]
        internal class SyncResponse
        {
            public string id;
            public string platformUserId;
            public bool verified;
            public PlayerProfile remote;
            public string revision;
            public bool repeated;
            public bool unchanged;
            public bool banned;
            public string banReason;
            public AdminAction[] actions;
            public long[] acknowledged;
            public string error;
        }

        [Serializable]
        sealed class ReviewRequest
        {
            public string platform = "steam";
            public string action = "review";
            public string ticket;
            public string claimedId;
        }

        // Separate wire type. A read carries neither a profile nor admin receipts.
        internal static string ReviewBody(string steamId, string ticket) =>
            JsonUtility.ToJson(new ReviewRequest { claimedId = steamId, ticket = ticket });

        internal enum CheckState { Idle, Checking, Current, Updated, Failed, TimedOut, Unsupported }
        internal static CheckState LastCheck { get; private set; }

        static bool _started;
        static readonly CloudProfileSyncSchedule Schedule = new CloudProfileSyncSchedule();
        static string _observedSteamId;
        static bool _conflict;
        static PlayerProfile _remote;
        static PlayerProfile _conflictedLocal;

        internal static bool ValidSnapshot(PlayerProfile remote, string owner) =>
            remote != null && !string.IsNullOrEmpty(owner) && remote.steamId == owner &&
            Guid.TryParseExact(remote.cloudRevision, "N", out _) &&
            string.IsNullOrEmpty(remote.pendingCloudRevision) &&
            remote.games >= 0 && remote.wins >= 0 && remote.wins <= remote.games && remote.wallet >= 0 &&
            remote.earnedTotal >= 0 && remote.containersOpened >= 0 && remote.dailyTotal >= 0 &&
            remote.owned != null && remote.achievements != null && remote.history != null &&
            remote.appliedActions != null && remote.marks != null && remote.masteryDone != null &&
            remote.characterProgress != null;

        internal static PlayerProfile ConflictFor(PlayerProfile local) =>
            _conflict && ReferenceEquals(local, _conflictedLocal) && local != null &&
            local.IsSteam && local.steamId == CurrentSteamId() ? _remote : null;

        internal static bool CommitChoice(ProfileBook book, PlayerProfile local, PlayerProfile chosen, Func<bool> save)
        {
            int index = book.profiles.IndexOf(local);
            if (index < 0 || chosen == null || chosen.steamId != local.steamId) return false;
            book.profiles[index] = chosen;
            bool saved = false;
            try { saved = save(); return saved; }
            finally { if (!saved) book.profiles[index] = local; }
        }

        [Serializable]
        class Backup { public PlayerProfile local, cloud; }

        internal enum ChoiceResult { Saved, Changed, Busy, BackupFailed, SaveFailed }

        // Snapshot both versions, including inventory changes with unchanged counters.
        internal sealed class Review
        {
            readonly string _localJson, _cloudJson;
            internal readonly PlayerProfile Local, Cloud;
            internal readonly PlayerProfile DevicePreview, CloudPreview;

            internal Review(PlayerProfile local, PlayerProfile cloud)
            {
                Local = local;
                Cloud = cloud;
                _localJson = JsonUtility.ToJson(local);
                _cloudJson = JsonUtility.ToJson(cloud);
                DevicePreview = Prepare(false);
                CloudPreview = Prepare(true);
            }

            internal bool Matches() => ValidSnapshot(Cloud, Local.steamId) &&
                JsonUtility.ToJson(Local) == _localJson && JsonUtility.ToJson(Cloud) == _cloudJson;

            internal PlayerProfile Prepare(bool useCloud)
            {
                var chosen = JsonUtility.FromJson<PlayerProfile>(useCloud ? _cloudJson : _localJson);
                Profiles.MigrateCityTeam(chosen);
                chosen.name = Local.name;
                chosen.avatar = Local.avatar;
                chosen.campaignId = Local.campaignId;
                chosen.playerBookVersion = Local.playerBookVersion;
                chosen.needsNickname = Local.needsNickname;
                chosen.customNickname = Local.customNickname;
                chosen.menuNewsSeen |= Local.menuNewsSeen;
                chosen.modeLessons |= Local.modeLessons;
                chosen.modeTraining |= Local.modeTraining;
                chosen.coopTrainingCompleted |= Local.coopTrainingCompleted;
                chosen.cloudBanned = Local.cloudBanned;
                chosen.cloudBanReason = Local.cloudBanReason;
                chosen.cloudRevision = Cloud.cloudRevision;
                chosen.pendingCloudRevision = "";
                return chosen;
            }
        }

        internal static ChoiceResult ApplyReviewed(Review review, bool useCloud, Func<bool> current,
            Action<string> backup, Func<PlayerProfile, bool> commit)
        {
            if (!current() || !review.Matches()) return ChoiceResult.Changed;
            try
            {
                backup(JsonUtility.ToJson(new Backup { local = review.Local, cloud = review.Cloud }));
            }
            catch (Exception) { return ChoiceResult.BackupFailed; }
            if (!current() || !review.Matches()) return ChoiceResult.Changed;
            try
            {
                return commit(review.Prepare(useCloud)) ? ChoiceResult.Saved : ChoiceResult.SaveFailed;
            }
            catch (Exception) { return ChoiceResult.SaveFailed; }
        }

        static bool CurrentReview(Review review) =>
            ReferenceEquals(ConflictFor(review.Local), review.Cloud) && ReferenceEquals(Target, review.Local) &&
            ReferenceEquals(Profiles.Active, review.Local);

        internal static CheckState CompareReview(Review review, PlayerProfile latest)
        {
            if (!ValidSnapshot(latest, review.Local.steamId)) return CheckState.Failed;
            if (latest.cloudRevision != review.Cloud.cloudRevision) return CheckState.Updated;
            // A committed revision must always describe the same profile.
            if (JsonUtility.ToJson(latest) != JsonUtility.ToJson(review.Cloud)) return CheckState.Failed;
            return review.Matches() ? CheckState.Current : CheckState.Updated;
        }

        internal static ChoiceResult Resolve(Review review, bool useCloud)
        {
            EnsureSteamAccount();
            if (Schedule.Busy) return ChoiceResult.Busy;
            var local = review.Local;
            bool CurrentChoice() => !Schedule.Busy && CurrentReview(review);
            var result = ApplyReviewed(review, useCloud, CurrentChoice, json =>
            {
                string path = System.IO.Path.Combine(GameIdentity.DataPath, "profile-backups",
                    Guid.NewGuid().ToString("N") + ".json");
                ReplayStorageIO.WriteAtomic(path, json);
            }, chosen => CommitChoice(Profiles.Book, local, chosen, Profiles.TrySaveLocal));
            if (result != ChoiceResult.Saved) return result;
            _conflict = false;
            _remote = null;
            _conflictedLocal = null;
            LastCheck = CheckState.Idle;
            Messages.Remove(Problem);
            Problem = "";
            LastIssue = Issue.None;
            LastSuccess = "";
            Schedule.Reset(Now);
            Changed?.Invoke();
            return ChoiceResult.Saved;
        }

        internal enum Issue { None, Account, Timeout, Network, Storage, Invalid, Update }
        internal static Issue LastIssue { get; private set; }
        internal static string LastSuccess { get; private set; } = "";
        static UnityWebRequest _inFlight;

        internal enum SyncState { Offline, Conflict, Connecting, Sending, Retry, Pending, Current }

        internal static (SyncState state, int seconds) Status(PlayerProfile profile)
        {
            if (profile == null || !profile.IsSteam || CurrentSteamId() != profile.steamId ||
                _observedSteamId != profile.steamId || !ReferenceEquals(Target, profile))
                return (SyncState.Offline, 0);
            if (_conflict) return (SyncState.Conflict, 0);
            if (Schedule.Busy) return (Schedule.WaitingForTicket ? SyncState.Connecting : SyncState.Sending, Schedule.SecondsLeft(Now));
            if (Problem.Length > 0) return (SyncState.Retry, Schedule.RetrySeconds(Now));
            return (Schedule.Pending || ServerId.Length == 0 || !string.IsNullOrEmpty(profile.pendingCloudRevision)
                ? SyncState.Pending : SyncState.Current, 0);
        }

        internal static void SendPending(PlayerProfile profile)
        {
            if (Status(profile).state == SyncState.Pending && ReferenceEquals(Profiles.Active, profile))
                SyncNow();
        }

        static int _accountEpoch;
        static float Now => Time.realtimeSinceStartup;

        static string CurrentSteamId()
        {
            var steam = NetPlatforms.Steam;
            return steam != null && steam.Available && SocialReportOutbox.ValidOwner(steam.SteamId)
                ? steam.SteamId : null;
        }

        static void EnsureSteamAccount()
        {
            string owner = CurrentSteamId();
            if (string.Equals(_observedSteamId, owner, StringComparison.Ordinal)) return;

            _observedSteamId = owner;
            LastCheck = CheckState.Idle;
            _conflict = false;
            _remote = null;
            _conflictedLocal = null;
            unchecked { _accountEpoch++; }
            // A stale in-flight Steam request must not keep a new account
            // busy or apply another person's admin actions and sync receipt.
            Schedule.Reset(Now);
            AbortRequest();
            ServerId = "";
            Problem = "";
            LastIssue = Issue.None;
            LastSuccess = "";
            Messages.Clear();
            Changed?.Invoke();
        }

        /// <summary>ID записи на сервере («steam:…»), когда сервер его подтвердил; пусто — ещё не синхронизировано.</summary>
        public static string ServerId { get; private set; } = "";
        /// <summary>Последняя ошибка синхронизации (для подсказки); пусто — всё в порядке.</summary>
        public static string Problem { get; private set; } = "";
        /// <summary>Сообщения администратора, ещё не показанные игроку.</summary>
        public static readonly List<string> Messages = new List<string>();
        /// <summary>Профиль изменился с сервера (выдали влияние, вещь, бан) — меню стоит перерисовать.</summary>
        public static event Action Changed;

        static PlayerProfile Target
        {
            get
            {
                var steam = NetPlatforms.Steam;
                if (steam == null || !steam.Available || string.IsNullOrEmpty(steam.SteamId)) return null;
                return Profiles.Book.profiles.FirstOrDefault(p => p.steamId == steam.SteamId);
            }
        }

        /// <summary>Профиль изменился — отправить чуть позже (несколько сохранений подряд уйдут одним запросом).</summary>
        public static void MarkDirty()
        {
            Schedule.MarkDirty(Now);
            GuestProfiles.MarkDirty();
        }

        /// <summary>Каждый кадр из приложения: отложенная и периодическая синхронизация.</summary>
        public static void Tick()
        {
            GuestProfiles.Tick();
            EnsureSteamAccount();
            float now = Now;
            if (!_started)
            {
                _started = true;
                Schedule.Reset(now);
            }
            if (Schedule.TicketExpired(now))
            {
                Fail(Schedule.Token, "Steam auth ticket timed out.", Issue.Timeout);
            }
            else if (Schedule.HttpExpired(now))
            {
                Fail(Schedule.Token, "Profile request timed out.", Issue.Timeout);
                AbortRequest();
            }
            if (!_conflict && Schedule.Due(now)) SyncNow();
        }

        static bool Current(int epoch, string owner, int token) =>
            _accountEpoch == epoch && CurrentSteamId() == owner && Schedule.IsCurrent(token);

        static void AbortRequest()
        {
            var web = _inFlight;
            _inFlight = null;
            // The token is invalidated first. Abort may deliver completion inline.
            if (web != null) web.Abort();
        }

        static void Fail(int token, string problem, Issue issue = Issue.Network)
        {
            if (!Schedule.Fail(token, Now)) return;
            if (LastCheck == CheckState.Checking)
            {
                LastCheck = issue == Issue.Update ? CheckState.Unsupported :
                    issue == Issue.Timeout ? CheckState.TimedOut : CheckState.Failed;
                // Keep the conflict, its notification and both original copies.
                Changed?.Invoke();
                return;
            }
            LastIssue = issue;
            Problem = problem;
            Changed?.Invoke();
        }

        public static void SyncNow() => Begin(null);

        internal static void RefreshReview(Review review)
        {
            if (review != null) Begin(review);
        }

        static void Begin(Review review)
        {
            EnsureSteamAccount();
            if (Schedule.Busy) return;
            if (review == null)
            {
                if (_conflict) return;
            }
            else
            {
                if (!CurrentReview(review)) return;
                // The rejected upload has its own backoff. Checking a conflict
                // is manual and cannot resume writes or send a second request.
                Schedule.Reset(Now);
            }
            var profile = Target;
            var steam = NetPlatforms.Steam;
            if (profile == null || steam == null || _observedSteamId == null)
            {
                Schedule.Defer(Now);
                return;
            }
            if (!Schedule.TryBegin(Now, out int token)) return;
            if (review != null) LastCheck = CheckState.Checking;
            string owner = _observedSteamId;
            int epoch = _accountEpoch;
            try
            {
                steam.RequestWebApiTicket(TicketIdentity, ticket =>
                {
                    EnsureSteamAccount();
                    if (!Current(epoch, owner, token) || !Schedule.WaitingForTicket) return;
                    if (Schedule.TicketExpired(Now))
                    {
                        Fail(token, "Steam auth ticket timed out.", Issue.Timeout);
                        return;
                    }
                    if (string.IsNullOrWhiteSpace(ticket))
                    {
                        Fail(token, "Steam auth ticket unavailable.", Issue.Account);
                        return;
                    }
                    if (!ReferenceEquals(Target, profile))
                    {
                        Fail(token, "Steam profile changed during sync.", Issue.Account);
                        return;
                    }
                    if (review != null)
                    {
                        if (!CurrentReview(review))
                        {
                            Fail(token, "Profile changed during review.", Issue.Account);
                            return;
                        }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(profile.pendingCloudRevision))
                            profile.pendingCloudRevision = Guid.NewGuid().ToString("N");
                        // Persist all pending receipts and progress before sending them.
                        if (!Profiles.TrySaveLocal())
                        {
                            Fail(token, "Local profile could not be saved.", Issue.Storage);
                            return;
                        }
                    }
                    if (!Schedule.BeginHttp(token, Now))
                    {
                        Fail(token, "Steam auth ticket timed out.", Issue.Timeout);
                        return;
                    }
                    try
                    {
                        if (review == null) Send(profile, owner, ticket, epoch, token);
                        else Send(profile, owner, ticket, epoch, token, review);
                    }
                    catch (Exception e) { Fail(token, e.Message); }
                });
            }
            catch (Exception e)
            {
                Fail(token, e.Message);
            }
        }

        static void Send(PlayerProfile profile, string steamId, string ticket, int epoch, int token, Review review = null)
        {
            string revision = profile.pendingCloudRevision;
            var request = review != null ? null : new SyncRequest
            {
                platform = "steam",
                ticket = ticket,
                claimedId = steamId,
                version = Application.version,
                applied = CloudActionReceipts.Batch(profile.appliedActions),
                profile = profile
            };
            var body = System.Text.Encoding.UTF8.GetBytes(review == null
                ? JsonUtility.ToJson(request) : ReviewBody(steamId, ticket));
            var web = new UnityWebRequest(Url + Function, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(body),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = CloudProfileSyncSchedule.RequestTimeout
            };
            web.SetRequestHeader("Content-Type", "application/json");
            web.SetRequestHeader("apikey", PublishableKey);
            CloudProfiles.ApplyStageHeader(web);
            UnityWebRequestAsyncOperation operation;
            try { operation = web.SendWebRequest(); }
            catch
            {
                web.Dispose();
                throw;
            }
            _inFlight = web;
            operation.completed += _ =>
            {
                if (ReferenceEquals(_inFlight, web)) _inFlight = null;
                EnsureSteamAccount();
                if (!Current(epoch, steamId, token))
                {
                    web.Dispose();
                    return;
                }
                try
                {
                    if (Schedule.HttpExpired(Now))
                    {
                        Fail(token, "Profile request timed out.", Issue.Timeout);
                        return;
                    }
                    if (!ReferenceEquals(Target, profile))
                    {
                        Fail(token, "Steam profile changed during sync.", Issue.Account);
                        return;
                    }
                    var text = web.downloadHandler?.text ?? "";
                    if (review != null)
                    {
                        if (!CurrentReview(review) || web.responseCode != 200 ||
                            web.result != UnityWebRequest.Result.Success ||
                            !CloudProfileResponse.TryReadReview(text, steamId, out var latest))
                        {
                            Fail(token, "Profile review unavailable.", web.responseCode == 426 ? Issue.Update : Issue.Invalid);
                            return;
                        }
                        var result = CompareReview(review, latest);
                        if (result == CheckState.Updated) _remote = latest;
                        LastCheck = result;
                        Schedule.Complete(token, Now);
                        Changed?.Invoke();
                        return;
                    }
                    if (web.responseCode == 409)
                    {
                        if (!CloudProfileResponse.TryReadConflict(text, out var conflict) ||
                            !conflict.verified ||
                            conflict.id != "steam:" + steamId || conflict.platformUserId != steamId ||
                            !ValidSnapshot(conflict.remote, steamId))
                        {
                            Fail(token, "Cloud profile could not be verified.", Issue.Invalid);
                            return;
                        }
                        string message = LocalizationService.Language == "en"
                            ? "Cloud profile differs. Progress is saved on this device. Cloud upload paused."
                            : "Облачный профиль отличается. Прогресс сохранён на этом устройстве. Загрузка в облако приостановлена.";
                        LastCheck = CheckState.Idle;
                        _conflictedLocal = profile;
                        _remote = conflict.remote;
                        _conflict = true;
                        if (Problem != message) Messages.Add(message);
                        Fail(token, message);
                        return;
                    }
                    if (web.result != UnityWebRequest.Result.Success)
                    {
                        Fail(token, web.error ?? "No profile sync response.",
                            web.responseCode == 426 ? Issue.Update : web.responseCode == 401 ? Issue.Account : Issue.Network);
                        return;
                    }
                    if (!CloudProfileResponse.TryRead(text, out var response))
                    {
                        Fail(token, "Invalid profile sync response.", Issue.Invalid);
                        return;
                    }
                    var delivery = CloudProfileDelivery.Commit(profile, response, steamId, revision,
                        request.applied, Profiles.TrySaveLocal, Messages);
                    if (delivery == CloudProfileDelivery.Result.Invalid)
                    {
                        Fail(token, "Invalid profile sync response.", Issue.Invalid);
                        return;
                    }
                    if (delivery == CloudProfileDelivery.Result.StorageFailed)
                    {
                        Fail(token, "Local profile could not be saved.", Issue.Storage);
                        return;
                    }
                    _conflict = false;
                    _remote = null;
                    _conflictedLocal = null;
                    if (delivery == CloudProfileDelivery.Result.FollowUp) Schedule.MarkDirty(Now, 1f);
                    Problem = "";
                    LastIssue = Issue.None;
                    LastSuccess = DateTime.Now.ToString("HH:mm");
                    ServerId = response.id;
                    Schedule.Complete(token, Now);
                    Changed?.Invoke();
                }
                catch (Exception e)
                {
                    Fail(token, e.Message, Issue.Invalid);
                }
                finally
                {
                    web.Dispose();
                }
            };
        }
    }
}
