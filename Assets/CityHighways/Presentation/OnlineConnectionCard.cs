using System;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One card per connection attempt. The network session owns deadlines,
    // including when the page is hidden or the UI scheduler is paused.
    internal sealed class OnlineConnectionCard : VisualElement
    {
        readonly NetSession _session;
        readonly string _opening;
        readonly bool _returning;
        readonly Label _title, _timer, _hint;
        readonly Label _first, _second;
        readonly VisualElement[] _ticks = new VisualElement[15];
        internal readonly Button Cancel;
        int _lastSeconds = -1;
        bool _lastCheck;
        NetSession.JoinStep _lastStep;

        internal OnlineConnectionCard(NetSession session, string opening, bool returning, Action cancel)
        {
            _session = session;
            _opening = opening;
            _returning = returning;
            name = "online-connection";
            style.width = Length.Percent(100);
            style.maxWidth = 780;
            style.alignSelf = Align.Center;
            style.flexShrink = 0;
            style.marginTop = 16;
            var panel = MenuSkin.Card(18);
            panel.style.borderTopColor = Theme.Gold;
            panel.style.borderTopWidth = 3;
            Add(panel);

            var header = Ui.Row();
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 12;
            var icon = new MenuIcon(MenuIcon.Glyph.Globe, 28, Theme.Gold);
            icon.style.marginRight = 12;
            header.Add(icon);
            _title = Text("", 21, Theme.Text);
            _title.name = "online-connection-title";
            _title.style.flexGrow = 1;
            _title.style.flexShrink = 1;
            header.Add(_title);
            _timer = Text("", 18, Theme.Gold);
            _timer.name = "online-connection-clock";
            _timer.style.marginLeft = 8;
            _timer.style.flexShrink = 0;
            header.Add(_timer);
            panel.Add(header);

            var stages = Ui.Row();
            stages.style.alignItems = Align.Stretch;
            panel.Add(stages);
            _first = Step(session.IsHost ? T("Create lobby", "Создание лобби") : T("1 · Connect", "1 · Соединение"));
            stages.Add(_first);
            if (!session.IsHost)
            {
                _second = Step(returning ? T("2 · Verify match", "2 · Проверка партии")
                    : T("2 · Confirm seat", "2 · Подтверждение места"));
                _second.style.marginLeft = 6;
                stages.Add(_second);
            }

            var meter = Ui.Row();
            meter.style.marginTop = 10;
            meter.style.marginBottom = 12;
            panel.Add(meter);
            for (int i = 0; i < _ticks.Length; i++)
            {
                var cell = Ui.Box();
                cell.style.height = 6;
                cell.style.flexGrow = 1;
                cell.style.flexBasis = 0;
                if (i > 0) cell.style.marginLeft = 4;
                _ticks[i] = cell;
                meter.Add(cell);
            }
            _hint = Text("", 15, MenuSkin.Muted, false);
            _hint.name = "online-connection-hint";
            _hint.style.minHeight = 42;
            panel.Add(_hint);
            Cancel = MenuSkin.Button(LocalizationService.Get("menu.invite.cancel"), () =>
            {
                if (this.panel != null && !session.IsClosed && session.ConnectionStep != NetSession.JoinStep.Ready)
                    cancel();
            }, ButtonKind.Secondary, 16);
            Cancel.name = "gamepad-cancel-connection";
            Cancel.style.marginTop = 12;
            Cancel.style.minHeight = 42;
            panel.Add(Cancel);
            Refresh();
            schedule.Execute(Refresh).Every(200);
        }

        static Label Text(string text, int size, Color color, bool bold = true)
        {
            var label = Ui.Text(text, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.minWidth = 0;
            return label;
        }

        static Label Step(string text)
        {
            var label = Text(text, 15, Theme.Text);
            label.style.flexBasis = 0;
            label.style.flexGrow = 1;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.minHeight = 38;
            Ui.Padding(label, 6, 8);
            return label;
        }

        internal void Refresh()
        {
            var step = _session.ConnectionStep;
            if (step == NetSession.JoinStep.Closed || step == NetSession.JoinStep.Ready)
            {
                Ui.Show(this, false);
                return;
            }
            int seconds = _session.ConnectionSeconds;
            bool checking = _session is ClientSession guest && guest.CheckingMatch;
            if (_lastStep == step && _lastSeconds == seconds && _lastCheck == checking) return;
            _lastCheck = checking;
            _lastStep = step;
            _lastSeconds = seconds;
            bool seat = step == NetSession.JoinStep.AssigningSeat;
            double limit = seat ? ClientSession.HelloTimeoutSeconds : NetSession.ConnectTimeoutSeconds;
            _title.text = checking ? T("Checking the match", "Проверяем партию")
                : !seat ? _opening : _returning
                ? T("Checking your seat and match history", "Сверяем место и историю партии")
                : T("Waiting for the host", "Ждём подтверждения ведущего");
            _timer.text = T($"{seconds} s left", $"Осталось {seconds} с");
            var accent = seconds <= 5 ? Theme.Gold : GameColors.Success;
            _timer.style.color = accent;
            _first.style.backgroundColor = seat ? MenuSkin.Inset : MenuSkin.Blue;
            _first.style.color = seat ? GameColors.Success : Theme.Text;
            if (_second != null)
            {
                _second.style.backgroundColor = seat ? MenuSkin.Blue : MenuSkin.Inset;
                _second.style.color = seat ? Theme.Text : MenuSkin.Muted;
            }
            for (int i = 0; i < _ticks.Length; i++)
                _ticks[i].style.backgroundColor = i * limit < seconds * _ticks.Length ? accent : MenuSkin.Edge;
            if (checking)
                _hint.text = T("Waiting for the original match. Your name and seat key have not been sent.",
                    "Ждём подтверждения от ведущего. Имя и ключ места ещё не отправлены.");
            else if (seat)
                _hint.text = _returning
                    ? T("Only the original match and seat will be accepted. Your last move will not be sent again.",
                        "Вернёмся только в прежнюю партию на ваше место. Последний ход повторно не отправляем.")
                    : T("Connected. Once your seat is confirmed, you can wait in the lobby without a time limit.",
                        "Связь установлена. После подтверждения места можно ждать начала партии без ограничения времени.");
            else if (limit - seconds >= 10)
                _hint.text = Hint(_session.Transport, _session.IsHost);
            else
                _hint.text = _session.IsHost
                    ? T("When the lobby is ready, you can invite players and set up the match.",
                        "Когда лобби откроется, можно будет пригласить игроков и настроить партию.")
                    : T("Connecting to the lobby. You can cancel and return to connection settings.",
                        "Устанавливаем связь с лобби. Можно отменить подключение и вернуться к настройкам.");
        }

        static string Hint(INetTransport transport, bool host)
        {
            if (transport is TcpTransport) return host
                ? T("Check that another game is not already hosting on this port.",
                    "Проверьте, не запущена ли на этом порту другая партия.")
                : T("Check the address and port with the host. Both devices must be on the same local network.",
                    "Сверьте адрес и порт с ведущим. Оба устройства должны быть в одной локальной сети.");
            if (transport is ILobbyCodeSource) return host
                ? T("Check your internet connection and access to Unity Gaming Services.",
                    "Проверьте подключение к интернету и доступ к Unity Gaming Services.")
                : T("Ask the host if the room is still open and the invitation is current.",
                    "Уточните у ведущего, открыта ли комната и действует ли приглашение.");
            return T("Check your connection and make sure the game service is available.",
                "Проверьте соединение и доступность игрового сервиса.");
        }

        internal static string Failure(NetSession session, string fallback)
        {
            if (session.TimedOutAt == NetSession.JoinStep.AssigningSeat &&
                session is ClientSession timedOut && timedOut.MatchCheckTimedOut)
                return T("The host did not confirm the original match in time. Check the connection and try again.",
                    "Ведущий не успел подтвердить прежнюю партию. Проверьте связь и повторите попытку.");
            if (session.TimedOutAt == NetSession.JoinStep.AssigningSeat)
                return T("The host did not confirm your seat in time. Check that the lobby is open before retrying.",
                    "Ведущий не успел подтвердить место. Перед повтором уточните, открыто ли лобби.");
            if (session.TimedOutAt == NetSession.JoinStep.Connecting)
                return (session.IsHost ? T("Lobby creation timed out. ", "Время создания лобби истекло. ")
                    : T("Connection timed out. ", "Время подключения истекло. ")) + Hint(session.Transport, session.IsHost);
            if (session is ClientSession client && client.DisconnectedBy != ClientSession.DisconnectCause.Other)
                return OnlineRecoveryBanner.DisconnectMessage(client.DisconnectedBy, fallback);
            return string.IsNullOrWhiteSpace(fallback) ? LocalizationService.Get("menu.invite.disconnected") : fallback;
        }
    }
}
