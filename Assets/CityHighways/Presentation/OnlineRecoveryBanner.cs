using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One passive, non-modal surface for the client. The session owns all
    // deadlines. Reading the countdown cannot extend the wait or send a move.
    internal sealed class OnlineRecoveryBanner : VisualElement
    {
        readonly Label _title, _detail;
        readonly VisualElement _turnHint;
        readonly VisualElement[] _segments = new VisualElement[(int)ClientRecovery.TimeoutSeconds];
        readonly VisualElement _meter;
        const int LinkWarning = ClientRecovery.MaxSyncAttempts + 1;
        int _attempt = -1, _seconds = -1;
        string _language;
        bool _pendingMove;
        float _receiptTime;

        internal OnlineRecoveryBanner(float top, VisualElement turnHint = null)
        {
            _turnHint = turnHint;
            name = "online-recovery";
            style.position = Position.Absolute;
            style.top = top;
            style.left = Length.Percent(50);
            style.translate = new Translate(Length.Percent(-50), 0);
            style.width = Length.Percent(92);
            style.maxWidth = 540;
            style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(this, 10, 14);
            Ui.Border(this, 1, Theme.Line);
            style.borderLeftWidth = 4;
            Ui.Radius(this, 3);

            _title = Line("online-recovery-title", 17, true);
            _detail = Line("online-recovery-detail", 15, false);
            _detail.style.marginTop = 3;
            _meter = Ui.Row();
            _meter.style.marginTop = 8;
            for (int i = 0; i < _segments.Length; i++)
            {
                var cell = Ui.Box();
                cell.style.height = 5;
                cell.style.flexGrow = 1;
                cell.style.flexBasis = 0;
                if (i > 0) cell.style.marginLeft = 4;
                _segments[i] = cell;
                _meter.Add(cell);
            }
            Add(_meter);
            pickingMode = PickingMode.Ignore;
            this.Query<VisualElement>().ForEach(child => child.pickingMode = PickingMode.Ignore);
            Ui.Show(this, false);
        }

        Label Line(string id, int size, bool bold)
        {
            var label = Ui.Text("", size, Theme.Text, bold);
            label.name = id;
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            Add(label);
            return label;
        }

        void Show(string title, string detail, Color accent, bool countdown)
        {
            _title.text = title;
            _detail.text = detail;
            _title.style.color = accent;
            style.borderLeftColor = accent;
            Ui.Show(_meter, countdown);
            if (_turnHint != null) _turnHint.style.visibility = Visibility.Hidden;
            Ui.Show(this, true);
        }

        internal void Hide()
        {
            if (_attempt < 0 && _receiptTime <= 0) return;
            _attempt = _seconds = -1;
            _receiptTime = 0;
            if (_turnHint != null) _turnHint.style.visibility = StyleKeyword.Null;
            Ui.Show(this, false);
        }

        internal static string DisconnectMessage(ClientSession.DisconnectCause cause, string fallback)
        {
            switch (cause)
            {
                case ClientSession.DisconnectCause.WrongMatch:
                    return T("The original match is unavailable. Check with the host before trying again.",
                        "Прежняя партия недоступна. Уточните у ведущего, продолжается ли игра.");
                case ClientSession.DisconnectCause.SeatUnavailable:
                    return T("Your seat is unavailable. Wait for the host to detect the disconnect, then try again.",
                        "Место пока недоступно. Дождитесь, пока ведущий заметит обрыв связи, и попробуйте снова.");
                case ClientSession.DisconnectCause.LinkTimeout:
                    return T("Connection timed out. Reconnect to the host.",
                        "Связь с ведущим прервалась. Подключитесь повторно.");
                case ClientSession.DisconnectCause.HistoryTimeout:
                    return T("The host did not respond to either history request.",
                        "Ведущий не ответил на оба запроса истории партии.");
                case ClientSession.DisconnectCause.HostLeft:
                    return T("Connection to the host was lost.", "Связь с ведущим потеряна.");
                case ClientSession.DisconnectCause.InvalidHistory:
                    return T("The host’s game history could not be restored.",
                        "Не удалось восстановить историю партии ведущего.");
                default: return fallback;
            }
        }

        internal void Tick(ClientSession client, float delta)
        {
            if (client.IsClosed) { Hide(); return; }
            if (!client.AwaitingHost)
            {
                int remaining = client.LinkWarningSeconds;
                if (remaining > 0)
                {
                    if (_attempt == LinkWarning && _seconds == remaining && _language == LocalizationService.Language)
                        return;
                    _attempt = LinkWarning;
                    _seconds = remaining;
                    _language = LocalizationService.Language;
                    _receiptTime = 0;
                    Color linkColor = remaining <= NetSession.PulseInterval ? Theme.Danger : Theme.Gold;
                    Show(T("No signal from the host", "Нет связи с ведущим"),
                        T($"Checking connection · Disconnect in {remaining} s",
                          $"Проверяем связь · До отключения {remaining} с"), linkColor, true);
                    int duration = NetSession.LinkTimeout - NetSession.LinkWarningAfter;
                    for (int i = 0; i < _segments.Length; i++)
                        _segments[i].style.backgroundColor = i * duration < remaining * _segments.Length
                            ? linkColor : MenuSkin.Blue;
                    return;
                }
                if (_receiptTime > delta) _receiptTime -= delta;
                else Hide();
                return;
            }

            // Do not flash for ordinary round trips.
            int attempt = client.SyncAttempt;
            int seconds = client.ReplySeconds;
            if (attempt == 0 && seconds >= ClientRecovery.TimeoutSeconds) { Hide(); return; }
            bool pending = client.HasUnconfirmedMove;
            if (_attempt == attempt && _seconds == seconds && _language == LocalizationService.Language &&
                _pendingMove == pending) return;
            _receiptTime = 0;
            _attempt = attempt;
            _seconds = seconds;
            _pendingMove = pending;
            _language = LocalizationService.Language;

            bool last = attempt == ClientRecovery.MaxSyncAttempts;
            string title = attempt == 0 ? T("Move sent · Waiting for host", "Ход отправлен · Ждём ведущего")
                : T($"Checking history · Attempt {attempt} of {ClientRecovery.MaxSyncAttempts}",
                    $"Сверяем историю · Попытка {attempt} из {ClientRecovery.MaxSyncAttempts}");
            string timer = last ? T($"Disconnect in {seconds} s", $"До отключения {seconds} с")
                : attempt == 0 ? T($"History check in {seconds} s", $"До сверки {seconds} с")
                : T($"Retry in {seconds} s", $"До повтора {seconds} с");
            string detail = pending ? T("Your move will not be sent again.", "Ход отправлен один раз.")
                : T("Waiting for the host’s copy.", "Ждём копию партии от ведущего.");
            Color accent = last ? Theme.Danger : Theme.Gold;
            Show(title, timer + " · " + detail, accent, true);
            for (int i = 0; i < _segments.Length; i++)
                _segments[i].style.backgroundColor = i < seconds ? accent : MenuSkin.Blue;
        }

        internal string Receipt(ClientSession.HistoryCheck check)
        {
            _attempt = _seconds = -1;
            _receiptTime = check.Unconfirmed ? 8f : 4f;
            var text = ReceiptText(check);
            Show(text.title, text.detail, check.Unconfirmed ? Theme.Gold : GameColors.Success, false);
            return text.title + " · " + text.detail;
        }

        internal static (string title, string detail) ReceiptText(ClientSession.HistoryCheck check)
        {
            string title;
            if (check.Submitted == 0)
                title = T("History synchronized", "История синхронизирована");
            else if (check.Receipt == ClientSession.MoveConfirmation.Confirmed)
                title = T("Host accepted your move", "Ведущий принял ваш ход");
            else if (check.Receipt == ClientSession.MoveConfirmation.NotConfirmed)
                title = T("Your move is unconfirmed", "Ваш ход не подтверждён");
            else if (!check.Unconfirmed)
                title = T("Move found in history", "Ход найден в истории");
            else if (check.Matched == 0)
                title = T("Last move unconfirmed", "Последний ход не подтверждён");
            else
                title = T($"Matching actions · {check.Matched} of {check.Submitted}",
                    $"Совпало действий · {check.Matched} из {check.Submitted}");
            bool same = check.Unconfirmed && check.Submitted > 0 && check.Matched == check.Submitted;
            string detail = same
                ? T("The same action is on the board. Nothing was resent.",
                    "Такое действие уже есть на поле. Повторной отправки не было.")
                : check.Unconfirmed
                ? T("Check the board before acting again. Nothing was resent.",
                    "Проверьте поле перед следующим ходом. Повторной отправки не было.")
                : check.Added == 0 ? T("No new actions.", "Новых действий нет.")
                : T($"New actions in the host’s history · {check.Added}", $"Новых действий в истории ведущего · {check.Added}");
            return (title, detail);
        }
    }
}
