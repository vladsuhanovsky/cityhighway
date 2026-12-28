using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One small overlay on an existing portrait and one line in the expanded
    // player list. Neither changes the hit area or replaces the seat control.
    internal sealed class OnlineSeatIndicator
    {
        readonly int _index;
        readonly Label _badge, _line;
        enum State { Normal, Waiting, Covered, Recovered }
        State _state;
        bool _initialized;
        string _language;
        int _seconds;
        float _until;

        internal OnlineSeatIndicator(int index, VisualElement portraitRing, VisualElement row)
        {
            _index = index;
            _badge = Ui.Text("", 11, MenuSkin.Inset, true);
            _badge.name = "online-seat-badge-" + index;
            _badge.pickingMode = PickingMode.Ignore;
            _badge.style.position = Position.Absolute;
            _badge.style.right = -3;
            _badge.style.bottom = -2;
            _badge.style.width = 22;
            _badge.style.height = 16;
            _badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            Ui.Radius(_badge, 2);
            Ui.Border(_badge, 1, MenuSkin.Inset);
            portraitRing.Add(_badge);
            _line = Ui.Text("", 14, Theme.Gold, true);
            _line.name = "online-seat-detail-" + index;
            _line.pickingMode = PickingMode.Ignore;
            _line.style.marginTop = 5;
            _line.style.whiteSpace = WhiteSpace.Normal;
            row.Add(_line);
            Ui.Show(_badge, false);
            Ui.Show(_line, false);
        }

        internal static bool Covered(NetSeat seat) => seat != null && !seat.connected && seat.isBot;

        // Only a change of state produces an announcement. A timer tick,
        // initial snapshot or language change only repaints the two labels.
        internal string Refresh(NetSession session, float now, bool finished)
        {
            bool live = !finished && session.InGame && !session.IsClosed &&
                _index > 0 && _index < session.Seats.Count;
            var seat = live ? session.Seats[_index] : null;
            int seconds = seat != null && !seat.isBot && session is HostSession host
                ? host.SeatWarningSeconds(_index) : 0;
            State next = Covered(seat) ? State.Covered : seconds > 0 ? State.Waiting : State.Normal;
            if (next == State.Normal && seat != null && seat.connected && !seat.isBot)
            {
                if (_state == State.Waiting || _state == State.Covered) _until = now + 4f;
                if (now < _until) next = State.Recovered;
            }

            var previous = _state;
            bool announce = _initialized && next != previous && next != State.Normal;
            if (_initialized && next == previous && _seconds == seconds &&
                _language == LocalizationService.Language) return null;
            _initialized = true;
            _language = LocalizationService.Language;
            _seconds = seconds;
            _state = next;
            Ui.Show(_badge, next != State.Normal);
            Ui.Show(_line, next != State.Normal);
            if (next == State.Normal) return null;

            Color color;
            switch (next)
            {
                case State.Waiting:
                    color = seconds <= NetSession.PulseInterval ? Theme.Danger : Theme.Gold;
                    _badge.text = seconds.ToString();
                    _line.text = T($"No signal · Bot takes over in {seconds} s",
                        $"Нет связи · Бот заменит игрока через {seconds} с");
                    break;
                case State.Covered:
                    color = Theme.Gold;
                    _badge.text = T("AI", "ИИ");
                    _line.text = T("A bot is playing until the player returns.",
                        "До возвращения игрока ходит бот.");
                    break;
                default:
                    color = Theme.Success;
                    _badge.text = "OK";
                    _line.text = T("Connection restored", "Связь восстановлена");
                    break;
            }
            _badge.style.backgroundColor = color;
            _line.style.color = color;
            if (!announce) return null;
            int place = _index + 1;
            return next switch
            {
                State.Waiting => T($"Seat {place} · No signal from player", $"Место {place} · Нет связи с игроком"),
                State.Covered => T($"Seat {place} · Bot took over", $"Место {place} · Игрока заменил бот"),
                _ when previous == State.Covered =>
                    T($"Seat {place} · Player returned", $"Место {place} · Игрок вернулся"),
                _ => T($"Seat {place} · Connection restored", $"Место {place} · Связь восстановлена")
            };
        }

        internal Color Accent => _line.style.color.value;
    }
}
