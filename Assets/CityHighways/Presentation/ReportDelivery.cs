using System;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // Stable values stored beside the original queue, never a response body or ticket.
    internal enum ReportIssue
    {
        Unknown = 0, Unconfirmed = 1, Server = 2, RateLimit = 3, Access = 4,
        Rejected = 5, TooLarge = 6, Service = 7
    }

    internal static class ReportDelivery
    {
        internal static ReportIssue Classify(long status) => status switch
        {
            0 => ReportIssue.Unconfirmed,
            400 or 405 or 422 => ReportIssue.Rejected,
            413 => ReportIssue.TooLarge,
            401 or 403 => ReportIssue.Access,
            404 => ReportIssue.Service,
            429 => ReportIssue.RateLimit,
            >= 500 and < 600 => ReportIssue.Server,
            _ => ReportIssue.Unknown
        };

        internal static bool NeedsAttention(ReportIssue issue) =>
            issue == ReportIssue.Rejected || issue == ReportIssue.TooLarge || issue == ReportIssue.Access;

        internal static string Title(ReportIssue issue) => issue switch
        {
            ReportIssue.Unconfirmed => T("No confirmation", "Нет подтверждения"),
            ReportIssue.Server => T("Server error", "Ошибка сервера"),
            ReportIssue.RateLimit => T("Request limit", "Лимит запросов"),
            ReportIssue.Access => T("Access denied", "Нет доступа"),
            ReportIssue.Rejected => T("Check report", "Нужна проверка отчёта"),
            ReportIssue.TooLarge => T("Upload too large", "Превышен размер отчёта"),
            ReportIssue.Service => T("Service unavailable", "Сервис недоступен"),
            _ => ""
        };

        internal static string Advice(ReportQueueView.Snapshot view, ReportQueueView.Item item, long now)
        {
            if (item.Accepted) return T("The server accepted the result. Only the local queue needs updating.",
                "Сервер принял результат. Осталось обновить очередь на устройстве.");
            if (item.Sending) return T("Waiting for the server to confirm this match.",
                "Ждём подтверждения этой партии от сервера.");
            if (view.DiskRetry > now) return T("Check free space and write access to the game data folder.",
                "Проверьте свободное место и доступ к папке данных игры.");
            if (!view.Available) return T("Check Steam and profile sync. Uploads resume after reconnecting.",
                "Проверьте Steam и синхронизацию профиля. После подключения отправка возобновится.");
            return item.Issue switch
            {
                ReportIssue.Access => T("Check your Steam sign-in and profile sync. The game will retry automatically.",
                    "Проверьте вход в Steam и синхронизацию профиля. Игра повторит отправку сама."),
                ReportIssue.RateLimit => T("Wait for the request limit to reset. The result is still saved.",
                    "Дождитесь снятия ограничения. Отчёт сохранён на устройстве."),
                ReportIssue.TooLarge => T("This report exceeds the upload limit. It is still saved in the queue.",
                    "Размер отчёта превышает лимит отправки. Отчёт сохранён в очереди."),
                ReportIssue.Rejected => T("Check for game updates. The report stays on this device for another attempt.",
                    "Проверьте обновления игры. Отчёт останется на устройстве до повторной попытки."),
                ReportIssue.Server or ReportIssue.Service => T("The service is temporarily unavailable. The game will retry automatically.",
                    "Сервис временно недоступен. Игра повторит отправку автоматически."),
                ReportIssue.Unconfirmed => T("Check your connection. The next attempt uses the same match ID.",
                    "Проверьте соединение. При повторе сохранится номер этой партии."),
                _ => T("The game will send this result automatically.", "Игра отправит результат автоматически.")
            };
        }

        // Never shorten the first retry or a server, access or validation hold.
        // On longer transient backoffs allow one attempt after the initial 15 seconds.
        internal static bool CanExpedite(ReportIssue issue, int attempts, long due, long now)
        {
            if (issue != ReportIssue.Unconfirmed && issue != ReportIssue.Server) return false;
            if (attempts < 2 || now < 0 || due <= now || due > DateTime.MaxValue.Ticks) return false;
            long wait = SocialReportOutbox.RetryDelaySeconds(attempts, 0);
            return due - now <= (wait - 15) * TimeSpan.TicksPerSecond;
        }

        // An old row must not upload the next item at the same list position.
        internal static SocialReportOutbox.Entry Resolve(SocialReportOutbox queue, string owner,
            ReportQueueView.Item row, long now)
        {
            if (!SocialReportOutbox.ValidOwner(owner) || queue == null || queue.LoadBlocked ||
                row == null || row.Sending || row.Accepted || string.IsNullOrEmpty(row.Token)) return null;
            foreach (var e in queue.Entries)
            {
                if (e.ownerSteamId == owner && e.Token == row.Token && e.attempts == row.Attempts &&
                    e.nextAttemptUtcTicks == row.Due && e.Issue == row.Issue &&
                    CanExpedite(e.Issue, e.attempts, e.nextAttemptUtcTicks, now)) return e;
            }
            return null;
        }
    }
}
