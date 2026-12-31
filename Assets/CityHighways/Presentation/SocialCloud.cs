using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Социальная часть через облако (Supabase, функция social): рекорды друзей (призраки и рейды), повторы их партий,
    /// клубы строителей. Вход — тем же билетом Steam, что и синхронизация профиля (CloudProfiles): сервер сам узнаёт
    /// SteamID, подставить чужой нельзя. Без Steam облако молчит, а призраки берутся из других профилей на этом
    /// компьютере (Ghosts).
    /// </summary>
    public static partial class SocialCloud
    {
        const string Function = "/functions/v1/social";
        const string TicketIdentity = "cityhighways";
        const float FriendsPeriod = 180f, ClubPeriod = 120f;

        // ---------------------------------------------------------------- Данные

        [Serializable]
        public class RecordInfo
        {
            public long id;
            public string playerId;
            public string name;
            public int ruleCode;
            public string mode;
            public string mapPath;
            public string mapName;
            public int score;
            public bool won;
            public int seats;
            public string date;
        }

        [Serializable]
        public class ClubInfo
        {
            public string id;
            public string name;
            public string tag;
            public string code;
            public bool open;
            public string logo;
            public bool owner;
        }

        [Serializable]
        public class MemberInfo
        {
            public string name;
            public string role;
            public bool me;
            public int amount;
            public int games;
        }

        [Serializable]
        public class WeekInfo
        {
            public string id;
            public string endsAt;
            public string kind;
            public int target;
            public int progress;
            public bool completed;
        }

        [Serializable]
        public class LogoInfo
        {
            public string logo;
            public string week;
        }

        [Serializable]
        public class ClubState
        {
            public ClubInfo club;
            public MemberInfo[] members;
            public WeekInfo week;
            public int weeksDone;
            public LogoInfo[] logos;
            public RecordInfo[] records;
            public string error;

            public bool HasClub => club != null && !string.IsNullOrEmpty(club.id);
        }

        [Serializable]
        public class ClubBrief
        {
            public string id;
            public string name;
            public string tag;
            public string logo;
            public int members;
        }

        [Serializable]
        class ClubListResponse
        {
            public ClubBrief[] clubs;
            public string error;
        }

        [Serializable]
        class FriendsResponse
        {
            public RecordInfo[] records;
            public string error;
        }

        [Serializable]
        class ReplayResponse
        {
            public string replay;
            public string author;
            public string error;
        }

        [Serializable]
        public class ReportClub
        {
            public string kind;
            public int amount;
            public bool closed;
            public string logo;
        }

        [Serializable]
        public class ReportResponse
        {
            public bool improved;
            public int best;
            public ReportClub club;
            public string error;
        }

        [Serializable]
        internal class ReportStats
        {
            public int roadPieces;
            public int contracts;
            public int coopOrders;
            public int delivered;
            public bool won;
        }

        /// <summary>Один плоский запрос на все действия (JsonUtility не умеет «лишних» полей — сервер их пропускает).</summary>
        [Serializable]
        class Request
        {
            public string platform = "steam";
            public string ticket;
            public string claimedId;
            public string action;
            public string version;
            public int rulesVersion;
            // report
            public string mode;
            public string mapPath;
            public string mapName;
            public int score;
            public bool won;
            public int seats;
            public int seed;
            public string replay;
            /// <summary>One Magnate match, reused for any HTTP retry.</summary>
            public string runId;
            /// <summary>Exclude delayed reports from a different ISO week from club progress.</summary>
            public bool skipClub;
            public ReportStats stats;
            // friends
            public string[] ids;
            // replay
            public long recordId;
            // клубы
            public string name;
            public string tag;
            public string logo;
            public string code;
            public string clubId;
            public string query;
            public bool open = true;
        }

        /// <summary>Рекорды друзей Steam (все карты и режимы), последняя загрузка.</summary>
        public static readonly List<RecordInfo> FriendRecords = new List<RecordInfo>();
        /// <summary>Свой клуб; null — ещё не загружен, HasClub = false — не состоит.</summary>
        static ClubState _club;
        public static ClubState Club
        {
            get { EnsureSocialAccount(); return _club; }
            private set { _club = value; }
        }
        public static string Problem { get; private set; } = "";
        /// <summary>Что-то обновилось (друзья, клуб, итог отчёта) — страницы перерисовываются.</summary>
        public static event Action Changed;
        /// <summary>Сообщение после партии («Рекорд на карте обновлён», «Клуб выполнил цель недели!»).</summary>
        public static readonly List<string> News = new List<string>();

        static float _friendsAt = -999f, _clubAt = -999f;
        static bool _friendsBusy, _clubBusy, _clubActionBusy;
        static readonly SocialTicketQueue Tickets = new SocialTicketQueue(() => Time.realtimeSinceStartupAsDouble);
        static readonly SocialAccountScope _accountScope = new SocialAccountScope();
        static readonly SocialRequestGate _friendRequests = new SocialRequestGate();
        static readonly SocialRequestGate _clubRequests = new SocialRequestGate();
        static readonly SocialReplayFlights _replayFlights = new SocialReplayFlights();
        static readonly HashSet<long> _openingReplays = new HashSet<long>();

        /// <summary>The signed-in Steam identity for cloud-derived UI state.</summary>
        public static string CurrentSteamAccount
        {
            get { EnsureSocialAccount(); return _accountScope.Owner; }
        }

        public static int CurrentAccountGeneration
        {
            get { EnsureSocialAccount(); return _accountScope.Generation; }
        }

        public static bool BelongsToCurrentSession(string owner, int generation)
        {
            EnsureSocialAccount();
            return _accountScope.Matches(owner, generation);
        }

        static void EnsureSocialAccount()
        {
            var steam = NetPlatforms.Steam;
            string owner = steam != null && steam.Available ? steam.SteamId : null;
            if (!_accountScope.Update(owner)) return;

            // Club invite codes, friend records, and notifications belong to
            // the old account. They must not survive a Steam account switch.
            Tickets.CancelAll();
            _reportInFlight = null;
            _matchReport?.SwitchAccount();
            _matchReport = null;
            FriendRecords.Clear();
            Club = null;
            News.Clear();
            Problem = "";
            _friendRequests.Invalidate();
            _clubRequests.Invalidate();
            // Complete pending viewers with an explicit cancellation instead
            // of leaving loading controls stuck after a Steam account switch.
            _replayFlights.CancelAll(LocalizationService.Language == "en"
                ? "Steam account changed; replay download cancelled."
                : "Steam-аккаунт изменился, загрузка повтора отменена.");
            _friendsBusy = false;
            _clubBusy = false;
            _clubActionBusy = false;
            _friendsAt = -999f;
            _clubAt = -999f;
            Changed?.Invoke();
        }

        /// <summary>Облако доступно: Steam запущен, профиль уже синхронизирован с сервером.</summary>
        public static bool Available
        {
            get
            {
                var steam = NetPlatforms.Steam;
                return steam != null && steam.Available && !string.IsNullOrEmpty(steam.SteamId) && !string.IsNullOrEmpty(CloudProfiles.ServerId)
                       && CloudProfiles.ServerId == "steam:" + steam.SteamId
                       && !(Profiles.Active?.cloudBanned ?? false);
            }
        }

        /// <summary>Почему облако недоступно — для подсказки на страницах.</summary>
        public static string Unavailable
        {
            get
            {
                var steam = NetPlatforms.Steam;
                if (steam == null || !steam.Available) return LocalizationService.Language == "en" ? "Friends’ records and clubs require Steam: launch the game through Steam." : "Рекорды друзей и клубы работают через Steam: запустите игру из Steam.";
                if (Profiles.Active?.cloudBanned ?? false) return LocalizationService.Language == "en" ? "The account has been blocked by an administrator." : "Аккаунт заблокирован администратором.";
                if (CloudProfiles.ServerId != "steam:" + steam.SteamId)
                    return string.IsNullOrEmpty(CloudProfiles.Problem)
                        ? (LocalizationService.Language == "en" ? "Your profile is still syncing with the server…" : "Профиль ещё синхронизируется с сервером…")
                        : (LocalizationService.Language == "en" ? "Cannot connect to the server: " : "Нет связи с сервером: ") + CloudProfiles.Problem;
                return "";
            }
        }

        /// <summary>Каждый кадр: подтянуть друзей и клуб, когда облако стало доступно, и обновлять раз в несколько минут.</summary>
        public static void Tick()
        {
            // Clear old account data even if the new account is offline.
            EnsureSocialAccount();
            Tickets.Tick();
            if (_acknowledgedPending != null) TrySendQueuedReport();
            if (!Available) return;
            float now = Time.realtimeSinceStartup;
            if (!_friendsBusy && now - _friendsAt > FriendsPeriod) RefreshFriends();
            if (!_clubBusy && !_clubActionBusy && now - _clubAt > ClubPeriod) RefreshClub();
            TrySendQueuedReport();
        }

        // ---------------------------------------------------------------- Транспорт

        static void Send<T>(Request request, Action<T> done, Action<string> failed = null,
            Action<string, long> reportFailure = null, string expectedSteamId = null, long createdUtcTicks = 0) where T : class
        {
            EnsureSocialAccount();
            var steam = NetPlatforms.Steam;
            if (!Available || steam == null)
            {
                failed?.Invoke(Unavailable);
                reportFailure?.Invoke(Unavailable, 0);
                return;
            }
            string owner = _accountScope.Owner;
            int epoch = _accountScope.Generation;
            Tickets.Request(callback => steam.RequestWebApiTicket(TicketIdentity, callback), ticket =>
            {
                try
                {
                    EnsureSocialAccount();
                    // A -> B -> A is still a different session: reject old
                    // callbacks even if the SteamID later matches again.
                    if (!_accountScope.Matches(owner, epoch) ||
                        steam.SteamId != owner ||
                        (expectedSteamId != null && owner != expectedSteamId))
                    {
                        if (expectedSteamId != null)
                            reportFailure?.Invoke("Steam account changed", 0);
                        return;
                    }
                    request.ticket = ticket ?? "";
                    request.claimedId = steam.SteamId;
                    request.version = Application.version;
                    request.rulesVersion = 1;
                    // Older functions must reject scoped results instead of replacing a shared best.
                    string action = request.action;
                    // A ticket requested just before Monday can arrive after rollover.
                    if (action == "report")
                        request.skipClub |= !SocialReportOutbox.SameUtcWeek(createdUtcTicks, DateTime.UtcNow.Ticks);
                    byte[] body;
                    try
                    {
                        if (action == "report" && (request.mode == "classic" || request.mode == "coop"))
                            request.action = "report_rules";
                        body = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(request));
                    }
                    finally { request.action = action; }
                    var web = new UnityWebRequest(CloudProfiles.Url + Function, UnityWebRequest.kHttpVerbPOST)
                    {
                        uploadHandler = new UploadHandlerRaw(body),
                        downloadHandler = new DownloadHandlerBuffer(),
                        timeout = 25
                    };
                    web.SetRequestHeader("Content-Type", "application/json");
                    web.SetRequestHeader("apikey", CloudProfiles.PublishableKey);
                    CloudProfiles.ApplyStageHeader(web);
                    UnityWebRequestAsyncOperation operation;
                    try { operation = web.SendWebRequest(); }
                    catch
                    {
                        web.Dispose();
                        throw;
                    }
                    operation.completed += _ =>
                    {
                        try
                        {
                            EnsureSocialAccount();
                            if (!_accountScope.Matches(owner, epoch) || steam.SteamId != owner)
                            {
                                // The remote POST may have succeeded, but a
                                // stale response must not mutate the next
                                // account's UI. Queue retries remain idempotent.
                                if (expectedSteamId != null)
                                    reportFailure?.Invoke("Steam account changed", 0);
                                return;
                            }
                            string text = web.downloadHandler?.text ?? "";
                            string error = ErrorOf(text);
                            if (web.result != UnityWebRequest.Result.Success || !string.IsNullOrEmpty(error))
                            {
                                Problem = Russian(error ?? web.error ?? "нет ответа");
                                failed?.Invoke(Problem);
                                reportFailure?.Invoke(Problem, web.responseCode);
                                return;
                            }
                            // Unity JsonUtility silently fills missing primitive fields.
                            // Only a structurally valid social.report response may ACK a
                            // persisted game report; malformed HTTP 200 is retriable.
                            if (request.action == "report")
                            {
                                if (!SocialReportAck.TryParse(text, out var ack) ||
                                    !SocialReportAck.Matches(ack, request.mode, request.score, request.skipClub, request.stats))
                                {
                                    Problem = "Invalid social report acknowledgement";
                                    reportFailure?.Invoke(Problem, 0);
                                    return;
                                }
                                Problem = "";
                                done?.Invoke(ack as T);
                                return;
                            }
                            // Every social read is subject to the same bounded
                            // schema checks as the report acknowledgement.
                            // JsonUtility alone accepts {} as an object filled
                            // with defaults and treats JSON null inconsistently.
                            if (request.action == "friends" &&
                                !SocialReadContracts.ValidateFriends(text))
                            {
                                Problem = "Invalid friends response";
                                failed?.Invoke(Problem);
                                return;
                            }
                            if (request.action == "replay" &&
                                !SocialReadContracts.ValidateReplay(text))
                            {
                                Problem = "Invalid social replay response";
                                failed?.Invoke(Problem);
                                return;
                            }
                            if (request.action == "club_list" &&
                                !SocialReadContracts.ValidateClubList(text))
                            {
                                Problem = "Invalid club list response";
                                failed?.Invoke(Problem);
                                return;
                            }
                            if (request.action == "club" ||
                                request.action == "club_create" ||
                                request.action == "club_join" ||
                                request.action == "club_leave" ||
                                request.action == "club_logo" ||
                                request.action == "club_open")
                            {
                                if (!SocialReadContracts.TryParseClub(text, out var state))
                                {
                                    Problem = "Invalid club state response";
                                    failed?.Invoke(Problem);
                                    return;
                                }
                                Problem = "";
                                done?.Invoke(state as T);
                                return;
                            }
                            Problem = "";
                            done?.Invoke(JsonUtility.FromJson<T>(text));
                        }
                        catch (Exception e)
                        {
                            Problem = e.Message;
                            failed?.Invoke(e.Message);
                            reportFailure?.Invoke(e.Message, 0);
                        }
                        finally
                        {
                            web.Dispose();
                        }
                    };
                }
                catch (Exception e)
                {
                    Problem = e.Message;
                    failed?.Invoke(e.Message);
                    reportFailure?.Invoke(e.Message, 0);
                }
            }, () =>
            {
                if (!BelongsToCurrentSession(owner, epoch)) return;
                Problem = LocalizationService.Language == "en"
                    ? "Steam did not confirm sign-in. Please try again."
                    : "Steam не подтвердил вход. Повторите попытку.";
                failed?.Invoke(Problem);
                reportFailure?.Invoke(Problem, 0);
            });
        }

        [Serializable]
        class ErrorOnly
        {
            public string error;
        }

        static string ErrorOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                var e = JsonUtility.FromJson<ErrorOnly>(text);
                return string.IsNullOrEmpty(e?.error) ? null : e.error;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Ошибки сервера — по-русски.</summary>
        public static string Russian(string error)
        {
            switch (error)
            {
                case "already in a club": return "Вы уже состоите в клубе — сначала выйдите из него.";
                case "name too short": return "Название клуба — от 3 символов.";
                case "bad tag": return "Тег — 2–4 буквы или цифры.";
                case "name taken": return "Клуб с таким названием уже есть.";
                case "club not found": return "Клуб не найден — проверьте код.";
                case "club is closed": return "Клуб закрыт: вступить можно только по коду приглашения.";
                case "club is full": return "В клубе уже 30 участников.";
                case "owner only": return "Это может только владелец клуба.";
                case "logo not earned": return "Этот логотип клуб ещё не заработал.";
                case "replay not found": return "Повтор не найден.";
                case "profile not synced yet": return "Профиль ещё не синхронизирован с сервером — попробуйте через минуту.";
                case "banned": return "Аккаунт заблокирован.";
                case "steam ticket rejected": return "Steam не подтвердил вход.";
                case "steam verification is not configured": return "Сервер ещё не настроен для проверки Steam.";
                default: return error;
            }
        }

        // ---------------------------------------------------------------- Друзья и рекорды

        /// <summary>SteamID друзей из клиента Steam.</summary>
        static string[] FriendIds()
        {
            var steam = NetPlatforms.Steam;
            if (steam == null || !steam.Available) return new string[0];
            return steam.Friends().Select(f => f.SteamId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Take(400).ToArray();
        }

        public static void RefreshFriends(Action done = null)
        {
            EnsureSocialAccount();
            _friendsAt = Time.realtimeSinceStartup;
            int requestId = _friendRequests.Begin();
            var ids = FriendIds();
            if (ids.Length == 0)
            {
                // An earlier request may still be in flight, but its reply
                // must not restore records for friends who are no longer here.
                _friendsBusy = false;
                FriendRecords.Clear();
                Changed?.Invoke();
                done?.Invoke();
                return;
            }
            _friendsBusy = true;
            Send<FriendsResponse>(new Request { action = "friends", ids = ids }, response =>
            {
                if (!_friendRequests.IsCurrent(requestId)) return;
                _friendsBusy = false;
                // HTTP 200 + {} is not a valid empty friends list.
                // Keep the last good records until a valid response arrives.
                if (response?.records != null)
                {
                    FriendRecords.Clear();
                    FriendRecords.AddRange(response.records.Where(r => r != null));
                    Changed?.Invoke();
                }
                else
                    Debug.LogWarning("Social friends response has no records array; keeping cached data.");
                done?.Invoke();
            }, _ =>
            {
                if (!_friendRequests.IsCurrent(requestId)) return;
                _friendsBusy = false;
                done?.Invoke();
            });
        }

        /// <summary>Скачать повтор рекорда (друга или клубного товарища) и сразу открыть его.</summary>
        public static void OpenRecordReplay(RecordInfo record, Action<string> failed = null)
        {
            if (record == null || record.id <= 0) return;
            EnsureSocialAccount();
            // Double-clicking a replay row must open one replay screen,
            // not invoke Replays.Play once for every queued subscriber.
            long recordId = record.id;
            if (!_openingReplays.Add(recordId)) return;
            FetchReplay(record, replay =>
            {
                _openingReplays.Remove(recordId);
                Replays.Play?.Invoke(replay);
            }, error =>
            {
                _openingReplays.Remove(recordId);
                failed?.Invoke(error);
            });
        }

        public static void FetchReplay(RecordInfo record, Action<ReplayFile> done, Action<string> failed = null)
        {
            if (record == null || record.id <= 0)
            {
                failed?.Invoke(LocalizationService.Language == "en"
                    ? "The selected social record is unavailable."
                    : "Выбранный рекорд недоступен.");
                return;
            }

            EnsureSocialAccount();
            long recordId = record.id;
            // Both the ghost banner and the friends/clubs screen can request
            // the same record. Share the network request, not the validation:
            // each subscriber retains its clicked record metadata.
            if (!_replayFlights.Begin(record, done, failed, out int token))
                return;

            Send<ReplayResponse>(new Request { action = "replay", recordId = recordId }, response =>
            {
                var replay = Replays.UnpackCloud(response?.replay);
                if (replay == null)
                {
                    _replayFlights.Fail(recordId, token, LocalizationService.Language == "en"
                        ? "The downloaded replay is invalid or too large."
                        : "Скачанный повтор повреждён или слишком велик.");
                    return;
                }

                replay.source = "friend";
                if (!string.IsNullOrEmpty(response.author)) replay.author = response.author;
                _replayFlights.Complete(recordId, token, replay, LocalizationService.Language == "en"
                    ? "The downloaded replay does not match the selected record."
                    : "Скачанный повтор не соответствует выбранному рекорду.");
            }, error => _replayFlights.Fail(recordId, token, error));
        }

        /// <summary>
        /// Итог партии на сервер: рекорд карты (с повтором — если он лучше прежнего) и вклад в цель недели клуба.
        /// Обучение, партии без человека и партии без облака не отправляются.
        /// </summary>
        public static MatchReport ReportGame(Game game, GameSetup setup, ReplayFile replay, Ghost ghost)
        {
            if (game?.Result == null || setup == null || setup.tutorial || setup.practice ||
                replay == null || string.IsNullOrEmpty(replay.id)) return null;
            if (!GameSetup.Maps.Any(map => map.Path == replay.mapPath)) return null;
            int seat = replay.authorSeat;
            if (seat < 0 || seat >= game.Players.Count || replay.humans == null ||
                seat >= replay.humans.Length || !replay.humans[seat]) return null;
            EnsureSocialAccount();
            string key = replay.mode + ":" + replay.id;
            bool personalOnly = replay.IsCoop && game.Config.CoopDifficulty != 0;
            var report = _matchReport = new MatchReport(key, personalOnly: personalOnly);
            if (replay.Actions > Replays.MaxCloudReplayActions || !MatchReport.Matches(game, replay) ||
                replay.mapPath != setup.mapResourcePath || replay.map != game.Map.Name)
            {
                report.Update(key, replay.Actions > Replays.MaxCloudReplayActions ?
                    MatchReport.Stage.TooLarge : MatchReport.Stage.Invalid);
                return report;
            }
            if (!Replays.TryPackReport(replay, out var packed))
            {
                report.Update(key, MatchReport.Stage.TooLarge);
                return report;
            }
            var player = game.Players[seat];
            var score = game.Result.Ranking.FirstOrDefault(s => s.PlayerIndex == seat);
            var stats = new ReportStats
            {
                roadPieces = player.Roads.Sum(r => r.Length),
                contracts = score?.CompletedContracts ?? 0,
                coopOrders = game.IsCooperative ? game.OrdersDone : 0,
                won = replay.won
            };
            var request = new Request
            {
                action = "report",
                mode = replay.mode,
                skipClub = personalOnly,
                mapPath = replay.mapPath,
                mapName = replay.map,
                score = replay.authorScore,
                won = replay.won,
                seats = replay.players?.Length ?? 0,
                seed = replay.start?.seed ?? 0,
                replay = packed,
                stats = stats
            };
            QueueReport(request, replay.mode + ":" + replay.id);
            return report;
        }

        /// <summary>Магнат: рекордов и повторов нет, но доставки и победы идут в цель клуба.</summary>
        public static MatchReport ReportMagnate(LogisticsGame game, int humanIndex)
        {
            // Never send a provisional score or a bot-owned result.
            // The run ID belongs to the finished game object and survives
            // retransmission of the same report within this session.
            if (game == null || game.Phase != MagnatePhase.GameOver ||
                humanIndex < 0 || humanIndex >= game.Players.Count ||
                game.Players[humanIndex].IsBot ||
                !MagnateRunIdentity.IsValid(game.ReportRunId)) return null;
            EnsureSocialAccount();
            var report = _matchReport = new MatchReport("magnate:" + game.ReportRunId, magnate: true);
            var player = game.Players[humanIndex];
            int best = game.Players.Max(p => p.Score);
            QueueReport(new Request
            {
                action = "report",
                mode = "magnate",
                runId = game.ReportRunId,
                mapName = game.Map.Name,
                score = player.Score,
                won = player.Score == best,
                stats = new ReportStats { delivered = player.Delivered, won = player.Score == best }
            }, "magnate:" + game.ReportRunId);
            return report;
        }

        static void AfterReport(ReportResponse response)
        {
            if (response == null) return;
            bool english = LocalizationService.Language == "en";
            if (response.improved) News.Add(english
                ? "Your new personal best is available to friends."
                : "Новый личный рекорд на карте отправлен друзьям.");
            string notice = ClubReportNotice(response.club, english);
            if (notice != null) News.Add(notice);
            RefreshClub();
            Changed?.Invoke();
        }

        internal static string ClubReportNotice(ReportClub club, bool english)
        {
            if (club == null) return null;
            if (club.closed)
            {
                if (string.IsNullOrEmpty(club.logo))
                    return english ? "Weekly club goal reached!" : "Клуб выполнил цель недели!";
                return english
                    ? "Weekly goal reached! See the new logo in Clubs & friends."
                    : "Клуб выполнил цель недели! Новый логотип доступен в разделе «Клубы и друзья».";
            }
            if (club.amount <= 0) return null;
            if (!english) return $"Вклад в цель клуба: +{club.amount} {GoalUnit(club.kind, club.amount)}.";
            string unit = club.kind switch
            {
                "roads" => "km",
                "contracts" => club.amount == 1 ? "contract" : "contracts",
                "orders" => club.amount == 1 ? "order" : "orders",
                "wins" => "win",
                "cargo" => club.amount == 1 ? "delivery" : "deliveries",
                _ => ""
            };
            return $"Club contribution: +{club.amount} {unit}.";
        }

        // ---------------------------------------------------------------- Клубы

        public static void RefreshClub(Action done = null)
        {
            EnsureSocialAccount();
            // An in-flight create/join/leave/logo operation takes priority.
            // A GET started during mutation could return pre-mutation state.
            if (_clubActionBusy)
            {
                done?.Invoke();
                return;
            }
            _clubAt = Time.realtimeSinceStartup;
            int requestId = _clubRequests.Begin();
            _clubBusy = true;
            Send<ClubState>(new Request { action = "club" }, state =>
            {
                if (!_clubRequests.IsCurrent(requestId)) return;
                _clubBusy = false;
                if (state != null)
                {
                    Club = state;
                    Changed?.Invoke();
                }
                else
                    Debug.LogWarning("Social club response is empty; retaining last good state.");
                done?.Invoke();
            }, _ =>
            {
                if (!_clubRequests.IsCurrent(requestId)) return;
                _clubBusy = false;
                Changed?.Invoke();
                done?.Invoke();
            });
        }

        static void ClubAction(Request request, Action<string> failed)
        {
            EnsureSocialAccount();
            if (_clubActionBusy)
            {
                failed?.Invoke(LocalizationService.Language == "en"
                    ? "Another club change is still in progress."
                    : "Предыдущее изменение клуба ещё выполняется.");
                return;
            }

            // A previously started GET must not overwrite the mutation.
            // Serialize mutations so their server-side effects and UI state
            // cannot race each other if the button is clicked repeatedly.
            int requestId = _clubRequests.Begin();
            _clubBusy = false;
            _clubActionBusy = true;
            Send<ClubState>(request, state =>
            {
                if (!_clubRequests.IsCurrent(requestId)) return;
                _clubActionBusy = false;
                if (state == null)
                {
                    _clubAt = -999f;
                    failed?.Invoke(LocalizationService.Language == "en"
                        ? "The server returned an incomplete club response."
                        : "Сервер вернул неполные данные клуба.");
                    return;
                }
                Club = state;
                _clubAt = Time.realtimeSinceStartup;
                Changed?.Invoke();
            }, error =>
            {
                if (!_clubRequests.IsCurrent(requestId)) return;
                _clubActionBusy = false;
                _clubAt = -999f; // A failed/unknown result merits a fresh GET.
                failed?.Invoke(error);
            });
        }

        public static void CreateClub(string name, string tag, string logo, bool open, Action<string> failed) =>
            ClubAction(new Request { action = "club_create", name = name, tag = tag, logo = logo, open = open }, failed);

        public static void JoinClub(string code, string clubId, Action<string> failed) =>
            ClubAction(new Request { action = "club_join", code = code ?? "", clubId = clubId ?? "" }, failed);

        public static void LeaveClub(Action<string> failed) => ClubAction(new Request { action = "club_leave" }, failed);

        public static void SetClubLogo(string logo, Action<string> failed) => ClubAction(new Request { action = "club_logo", logo = logo }, failed);

        public static void SetClubOpen(bool open, Action<string> failed) => ClubAction(new Request { action = "club_open", open = open }, failed);

        public static void ListClubs(string query, Action<ClubBrief[]> done, Action<string> failed)
        {
            Send<ClubListResponse>(new Request
            {
                action = "club_list",
                query = (query ?? "").Trim()
            }, response =>
            {
                // A successful empty list is {"clubs":[]}, not HTTP 200 {}.
                if (response?.clubs == null)
                {
                    failed?.Invoke(LocalizationService.Language == "en"
                        ? "The server returned an incomplete club list."
                        : "Сервер вернул неполный список клубов.");
                    return;
                }
                done?.Invoke(response.clubs.Where(c => c != null &&
                    !string.IsNullOrEmpty(c.id) && !string.IsNullOrEmpty(c.name))
                    .Take(30).ToArray());
            }, failed);
        }

        /// <summary>Тег и герб своего клуба — для лобби и карточки профиля (пусто — не в клубе).</summary>
        public static string ClubTag
        {
            get
            {
                EnsureSocialAccount();
                return Club != null && Club.HasClub ? Club.club.tag : "";
            }
        }

        public static string ClubLogoId
        {
            get
            {
                EnsureSocialAccount();
                return Club != null && Club.HasClub ? Club.club.logo : "";
            }
        }

        // ---------------------------------------------------------------- Тексты целей

        public static string GoalTitle(string kind, int target)
        {
            switch (kind)
            {
                case "roads": return $"Построить {target} км дорог";
                case "contracts": return $"Выполнить {target} контрактов";
                case "orders": return $"Выполнить {target} заказов города в кооперативе";
                case "wins": return $"Одержать {target} побед";
                case "cargo": return $"Доставить {target} грузов в «Логистическом магнате»";
                default: return $"Цель недели: {target}";
            }
        }

        public static string GoalUnit(string kind, int amount)
        {
            switch (kind)
            {
                case "roads": return "км";
                case "contracts": return "контр.";
                case "orders": return "заказ.";
                case "wins": return amount == 1 ? "победа" : "побед";
                case "cargo": return "груз.";
                default: return "";
            }
        }

        public static string GoalHint(string kind)
        {
            switch (kind)
            {
                case "roads": return "Каждый построенный участок дороги — 10 км. Считаются партии соревнования и кооператива.";
                case "contracts": return "Считаются выполненные контракты в соревновании и кооперативе.";
                case "orders": return "Считаются выполненные заказы города в кооперативе — вся команда, а не только ваша дорога.";
                case "wins": return "Победы в любом режиме; в кооперативе — победа команды.";
                case "cargo": return "Доставленные грузы в «Логистическом магнате».";
                default: return "";
            }
        }
    }
}
