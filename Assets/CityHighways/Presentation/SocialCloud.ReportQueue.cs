using System;
using System.IO;
using CityHighways.Net;
using UnityEngine;

namespace CityHighways.Presentation
{
    public static partial class SocialCloud
    {
        static SocialReportOutbox _reportOutbox;
        static MatchReport _matchReport;
        static SocialReportOutbox.Entry _reportInFlight;
        internal static ReportQueueView.Snapshot CurrentReports()
        {
            string owner = CurrentSteamAccount;
            if (owner == null) return new ReportQueueView.Snapshot();
            return ReportQueueView.Capture(ReportOutbox, owner, Available, _reportInFlight,
                _acknowledgedPending, _diskRetryAfterUtcTicks);
        }
        // The server accepted this report but the local removal failed.
        // Retry the disk operation, never the already-acknowledged HTTP POST.
        static SocialReportOutbox.Entry _acknowledgedPending;
        static long _diskRetryAfterUtcTicks;
        const long DiskRetryTicks = 30 * TimeSpan.TicksPerSecond;

        static void DeferAfterDiskError()
        {
            _diskRetryAfterUtcTicks = DateTime.UtcNow.Ticks + DiskRetryTicks;
            Debug.LogWarning("Social report queue disk update failed; retrying in 30 seconds.");
        }

        static SocialReportOutbox ReportOutbox
        {
            get
            {
                if (_reportOutbox == null)
                {
                    string path = Path.Combine(Application.persistentDataPath,
                        "social", "pending-reports.json");
                    _reportOutbox = new SocialReportOutbox(path);
                }
                return _reportOutbox;
            }
        }

        /// <summary>Local pending reports, including ones from a different Steam account.</summary>
        public static int PendingReports => ReportOutbox.Count;

        /// <summary>Count only the signed-in account's reports in UI.</summary>
        public static int PendingReportsForCurrentAccount
        {
            get
            {
                EnsureSocialAccount();
                // Offline/sign-out must not display a previous account's
                // pending report count merely because SteamId stayed cached.
                string owner = _accountScope.Owner;
                if (!SocialReportOutbox.ValidOwner(owner)) return 0;
                int count = 0;
                foreach (var entry in ReportOutbox.Entries)
                    if (entry.ownerSteamId == owner) count++;
                return count;
            }
        }

        static void QueueReport(Request request, string key)
        {
            EnsureSocialAccount();
            // A report can be persisted while the profile is still syncing,
            // but it MUST be associated with an established Steam identity.
            // Never store a Web API ticket on disk.
            string owner = _accountScope.Owner;
            if (!SocialReportOutbox.ValidOwner(owner))
            {
                _matchReport?.Update(key, MatchReport.Stage.Offline);
                News.Add(LocalizationService.Language == "en"
                    ? "Game report not saved: Steam identity is unavailable."
                    : "Отчёт партии не сохранён: Steam-аккаунт недоступен.");
                Changed?.Invoke();
                return;
            }

            request.ticket = null;
            request.claimedId = null;
            request.version = Application.version;
            bool queued = ReportOutbox.Enqueue(owner, key,
                JsonUtility.ToJson(request), DateTime.UtcNow.Ticks);
            if (!queued)
            {
                _matchReport?.Update(key, MatchReport.Stage.Storage);
                bool recoveryBlocked = ReportOutbox.LoadBlocked;
                News.Add(LocalizationService.Language == "en"
                    ? (recoveryBlocked
                        ? "Report queue is damaged. Old files preserved; new report could not be saved."
                        : "Could not store the game report for later upload (queue is full or disk is unavailable).")
                    : (recoveryBlocked
                        ? "Очередь отчётов повреждена. Старые файлы сохранены, новый отчёт не записан."
                        : "Не удалось сохранить отчёт партии для отправки (очередь заполнена или диск недоступен)."));
                Changed?.Invoke();
                return;
            }
            Changed?.Invoke();
            TrySendQueuedReport();
        }

        /// <summary>Called from the existing SocialCloud.Tick loop and after successful uploads.</summary>
        static void TrySendQueuedReport()
        {
            EnsureSocialAccount();
            if (_reportInFlight != null) return;
            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks < _diskRetryAfterUtcTicks) return;

            if (_acknowledgedPending != null)
            {
                if (!ReportOutbox.Complete(_acknowledgedPending))
                {
                    DeferAfterDiskError();
                    return;
                }
                _acknowledgedPending = null;
                Changed?.Invoke();
            }

            if (_reportInFlight != null || !Available || ReportOutbox.Count == 0) return;
            var steam = NetPlatforms.Steam;
            if (steam == null || !SocialReportOutbox.ValidOwner(steam.SteamId)) return;
            var entry = ReportOutbox.Next(steam.SteamId, nowTicks);
            if (entry != null) SendQueuedReport(entry);
        }

        internal static bool RetryReport(ReportQueueView.Item row, int generation)
        {
            EnsureSocialAccount();
            long now = DateTime.UtcNow.Ticks;
            if (generation != _accountScope.Generation || !Available || _reportInFlight != null ||
                _acknowledgedPending != null || now < _diskRetryAfterUtcTicks) return false;
            var entry = ReportDelivery.Resolve(ReportOutbox, _accountScope.Owner, row, now);
            if (entry == null) return false;
            // Use the ordinary delivery path. Preserve the key, original week and retry history.
            SendQueuedReport(entry);
            return true;
        }

        static void SendQueuedReport(SocialReportOutbox.Entry entry)
        {
            Request request;
            try
            {
                request = JsonUtility.FromJson<Request>(entry.requestJson);
                if (request == null || request.action != "report")
                    throw new InvalidOperationException("Invalid pending social report");
                request.ticket = null;
                request.claimedId = null;
            }
            catch (Exception error)
            {
                // Do not delete the only copy of an unreadable report. Hold
                // this entry for an hour and allow other valid games to upload.
                // A later game patch or manual queue repair may recover it.
                Debug.LogWarning("Unreadable social report retained for later repair: " + error.Message);
                _matchReport?.Update(entry.key, MatchReport.Stage.Check);
                if (!ReportOutbox.Reschedule(entry, DateTime.UtcNow.Ticks, 422))
                    DeferAfterDiskError();
                News.Add(LocalizationService.Language == "en"
                    ? "An unsent game report needs repair. It was kept on disk."
                    : "Неотправленный отчёт требует восстановления. Он сохранён на диске.");
                Changed?.Invoke();
                return;
            }

            int generation = _accountScope.Generation;
            _reportInFlight = entry;
            _matchReport?.Update(entry.key, MatchReport.Stage.Sending);
            bool Finish()
            {
                if (!_accountScope.Matches(entry.ownerSteamId, generation) ||
                    !ReferenceEquals(_reportInFlight, entry)) return false;
                _reportInFlight = null;
                return true;
            }

            void Retry(long status)
            {
                _matchReport?.Update(entry.key, ReportDelivery.NeedsAttention(ReportDelivery.Classify(status))
                    ? MatchReport.Stage.Check : MatchReport.Stage.Retry);
                if (!ReportOutbox.Reschedule(entry, DateTime.UtcNow.Ticks, status))
                    DeferAfterDiskError();
                Changed?.Invoke();
            }


            Send<ReportResponse>(request, response =>
            {
                if (!Finish()) return;
                if (response == null)
                {
                    Retry(0);
                    Debug.LogWarning("Social report response was empty; keeping it for retry.");
                    return;
                }

                // Acknowledge only a successful server response. If removing
                // that ACK from disk fails, retry the write without resending
                // the same HTTP report every frame.
                _matchReport?.Update(entry.key, MatchReport.Stage.Accepted, response);
                if (!ReportOutbox.Complete(entry))
                {
                    _acknowledgedPending = entry;
                    DeferAfterDiskError();
                }
                Changed?.Invoke();
                // The server response is for the original Steam account.
                // If the user switched accounts while HTTP was in flight,
                // do not display their record/club notifications in the new account.
                if (BelongsToCurrentSession(entry.ownerSteamId, generation))
                    AfterReport(response);
                TrySendQueuedReport();
            }, reportFailure: (message, status) =>
            {
                if (!Finish()) return;
                Retry(status);
                Debug.LogWarning("Social report will retry: " + message);
            }, expectedSteamId: entry.ownerSteamId, createdUtcTicks: entry.createdUtcTicks);
            if (ReferenceEquals(_reportInFlight, entry)) Changed?.Invoke();
        }
    }
}
