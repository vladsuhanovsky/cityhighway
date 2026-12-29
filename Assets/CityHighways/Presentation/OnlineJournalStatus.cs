using CityHighways.Net;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // A read-only line above the log, independent of filters and unread events.
    // Update only while the journal is open. Never render addresses or receipt IDs.
    internal sealed class OnlineJournalStatus : VisualElement
    {
        enum State { Host, Guest, Sending, Repair, Silent, Lost, Accepted, Found, Unconfirmed }

        readonly Label _summary;
        (State state, int history, int replacements, int timer, int attempt, string language) _last;

        internal OnlineJournalStatus()
        {
            name = "online-journal-status";
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0;
            style.marginBottom = 6;
            style.backgroundColor = MenuSkin.Inset;
            style.borderLeftWidth = 3;
            Ui.Padding(this, 5, 9);
            _summary = Ui.Text("", 14, Theme.Text, true);
            _summary.name = "online-journal-summary";
            _summary.enableRichText = false;
            _summary.pickingMode = PickingMode.Ignore;
            _summary.style.whiteSpace = WhiteSpace.Normal;
            Add(_summary);
        }

        internal void Refresh(NetSession session)
        {
            if (session?.Game == null) return;
            int history = session.Game.History.Count;
            int replacements = 0, timer = 0, attempt = 0;
            var state = State.Host;
            for (int i = 0; i < session.Seats.Count; i++)
            {
                if (OnlineSeatIndicator.Covered(session.Seats[i])) replacements++;
                if (session is HostSession host)
                {
                    int left = host.SeatWarningSeconds(i);
                    if (left > 0 && (timer == 0 || left < timer)) timer = left;
                }
            }

            if (session.IsClosed) state = State.Lost;
            else if (session is ClientSession client)
            {
                if (client.AwaitingHost)
                {
                    attempt = client.SyncAttempt;
                    timer = client.ReplySeconds;
                    state = attempt == 0 ? State.Sending : State.Repair;
                }
                else if (client.LinkWarningSeconds > 0)
                {
                    timer = client.LinkWarningSeconds;
                    state = State.Silent;
                }
                else if (client.LastMoveCheck is ClientSession.HistoryCheck check)
                    state = check.Unconfirmed ? State.Unconfirmed :
                        check.Receipt == ClientSession.MoveConfirmation.Confirmed ? State.Accepted : State.Found;
                else state = State.Guest;
            }

            var key = (state, history, replacements, timer, attempt, LocalizationService.Language);
            if (_last == key) return;
            _last = key;
            bool warning = state == State.Silent || state == State.Unconfirmed || state == State.Repair ||
                state == State.Sending || (state == State.Host && timer > 0);
            style.borderLeftColor = state == State.Lost ? Theme.Danger : warning ? Theme.Gold :
                state == State.Accepted ? GameColors.Success : MenuSkin.Blue;
            string status;
            switch (state)
            {
                case State.Host:
                    status = timer > 0 ? T($"Guest timeout in {timer} s", $"До отключения гостя {timer} с")
                        : T("Host", "Ведущий");
                    break;
                case State.Sending:
                    status = T($"Waiting for host · {timer} s", $"Ждём ведущего · {timer} с");
                    break;
                case State.Repair:
                    status = T($"Checking history {attempt}/{ClientRecovery.MaxSyncAttempts} · {timer} s",
                        $"Сверка истории {attempt}/{ClientRecovery.MaxSyncAttempts} · {timer} с");
                    break;
                case State.Silent:
                    status = T($"Host timeout in {timer} s", $"Нет связи с ведущим · {timer} с");
                    break;
                case State.Lost: status = T("Disconnected", "Связь прервана"); break;
                case State.Accepted: status = T("Your last move was accepted", "Ваш последний ход принят"); break;
                case State.Found: status = T("Your last move matches history", "Ваш ход совпал с историей"); break;
                case State.Unconfirmed: status = T("Your last move is unconfirmed", "Ваш последний ход не подтверждён"); break;
                default: status = T("Guest", "Гость"); break;
            }
            string count = T($"Actions in history · {history}", $"Действий в истории · {history}");
            string bots = replacements == 0 ? "" : T($"  ·  Stand-ins · {replacements}", $"  ·  Временных ботов · {replacements}");
            _summary.text = status + "  ·  " + count + bots;
        }
    }
}
