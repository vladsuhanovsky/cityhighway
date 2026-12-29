using System;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One interrupted client match. No transport, UI,
    // reconnect secret or pending local move is retained here.
    internal sealed class OnlineMatchReturn
    {
        internal sealed class Route
        {
            readonly PlayerProfile _profile;
            internal readonly string Owner, Account, Destination;
            internal Route(PlayerProfile profile, string owner, string account, string destination)
            {
                _profile = profile;
                Owner = owner;
                Account = account;
                Destination = destination;
            }

            internal bool Matches(PlayerProfile profile, string account) =>
                profile != null && ReferenceEquals(profile, _profile) && !profile.cloudBanned &&
                !profile.needsNickname && CampaignStorage.Owner(profile) == Owner && account == Account;

            internal static string CurrentAccount()
            {
                var steam = NetPlatforms.Steam;
                return steam != null && steam.Available ? steam.SteamId : "";
            }

            internal bool Current => Matches(Profiles.Active, CurrentAccount());

            internal string Service => Destination.StartsWith("lan:", StringComparison.Ordinal) ? "LAN" :
                Destination.StartsWith("steam:", StringComparison.Ordinal) ? "Steam" : "UGS";

            // Compare invitation aliases only when offering a choice. Always
            // restore using the original destination and its exact key scope.
            internal bool SameDestination(string invitation)
            {
                if (string.IsNullOrEmpty(invitation) || string.IsNullOrEmpty(Destination)) return false;
                if (Destination.StartsWith("ugs-code:", StringComparison.Ordinal))
                    return invitation.StartsWith("ugs-code:", StringComparison.Ordinal) &&
                        string.Equals(Destination, invitation, StringComparison.OrdinalIgnoreCase);
                if (!Destination.StartsWith("lan:", StringComparison.Ordinal)) return Destination == invitation;
                return invitation.StartsWith("lan:", StringComparison.Ordinal) &&
                    LanEndpoint(Destination.Substring(4)) == LanEndpoint(invitation.Substring(4));
            }

            static string LanEndpoint(string address)
            {
                int colon = address.LastIndexOf(':');
                int port = TcpTransport.DefaultPort;
                if (colon > 0 && ushort.TryParse(address.Substring(colon + 1), out var number))
                {
                    port = number;
                    address = address.Substring(0, colon);
                }
                return address.ToLowerInvariant() + ":" + port;
            }

            internal INetTransport Connect(Func<IUgsPlatform> ugs)
            {
                if (!Current) return null;
                if (Destination.StartsWith("lan:", StringComparison.Ordinal))
                    return TcpTransport.Connect(Destination.Substring("lan:".Length));
                if (Destination.StartsWith("ugs-code:", StringComparison.Ordinal))
                    return ugs()?.JoinByCode(Destination.Substring("ugs-code:".Length));
                if (Destination.StartsWith("ugs-id:", StringComparison.Ordinal))
                    return ugs()?.JoinById(Destination.Substring("ugs-id:".Length));
                if (Destination.StartsWith("steam:", StringComparison.Ordinal) &&
                    ulong.TryParse(Destination.Substring("steam:".Length), out var lobby) &&
                    NetPlatforms.Steam?.Available == true)
                    return NetPlatforms.Steam.Join(lobby);
                return null;
            }
        }

        internal readonly Route Target;
        internal readonly float Played;
        internal readonly int Seat, Turn;
        internal readonly string MatchId;
        readonly string _map, _city, _opening;
        readonly int _timer;
        readonly bool _coop;
        internal readonly bool Unconfirmed;
        internal bool SessionOnly { get; private set; }
        internal bool SteppedAway { get; private set; }
        internal DateTime? RestartUntil { get; private set; }
        readonly string _pendingMoveId;
        readonly int _pendingMoveCount;
        readonly GameCommand[] _confirmed;
        internal readonly SeatTotals? Before;

        // Only aggregate counts from the last confirmed board. These stay
        // in memory and are never added to a return card or a network message.
        internal readonly struct SeatTotals
        {
            readonly int _seat, _pieces, _hand, _contracts, _points;

            SeatTotals(PlayerState player)
            {
                _seat = player.Index;
                _pieces = player.RoadPieces;
                _hand = player.HandSize;
                _contracts = player.Contracts.Count;
                _points = player.RoadPoints;
            }

            internal static SeatTotals? Read(Game game, int seat) =>
                game != null && seat >= 0 && seat < game.Players.Count ? new SeatTotals(game.Players[seat]) : null;

            static string Value(int? before, int now) =>
                before.HasValue && before.Value != now ? $"{before.Value} → {now}" : now.ToString();

            internal static Func<string> Caption(SeatTotals? previous, Game game, int seat)
            {
                if (!(Read(game, seat) is SeatTotals current)) return null;
                if (previous?._seat != seat) previous = null;
                string pieces = Value(previous?._pieces, current._pieces);
                string hand = Value(previous?._hand, current._hand);
                string contracts = Value(previous?._contracts, current._contracts);
                string points = Value(previous?._points, current._points);
                // No capture of the live game or its player. The snapshot can
                // be translated after later turns without changing its values.
                return () => T(
                    $"On return · Road pieces {pieces} · Resources {hand} · Contracts {contracts} · Road points {points}",
                    $"При возврате · Участки {pieces} · Ресурсы {hand} · Контракты {contracts} · Очки за дороги {points}");
            }
        }
        readonly OnlineReturnCheckpoint _checkpoint;
        internal int ConfirmedCount => _checkpoint?.count ?? _confirmed.Length;
        internal bool Restored => _checkpoint != null;
        internal bool SameCard(OnlineReturnCheckpoint saved) => Restored && saved != null &&
            JsonUtility.ToJson(saved) == JsonUtility.ToJson(_checkpoint);
        internal bool Fresh => !Restored || _checkpoint.Fresh(DateTime.UtcNow.Ticks);

        internal OnlineMatchReturn(Route target, OnlineReturnCheckpoint checkpoint)
        {
            Target = target;
            _checkpoint = checkpoint;
            Played = checkpoint.played;
            Seat = checkpoint.seat;
            MatchId = checkpoint.matchId ?? "";
            Turn = checkpoint.turn;
            Unconfirmed = checkpoint.unconfirmed;
            _pendingMoveId = checkpoint.pendingMoveId;
            _pendingMoveCount = checkpoint.pendingMoveCount;
            _map = checkpoint.map;
            _city = checkpoint.city;
            _timer = checkpoint.timer;
            _coop = checkpoint.coop;
        }

        OnlineMatchReturn(Route target, ClientSession previous, float played)
        {
            Target = target;
            Played = played;
            Seat = previous.LocalSeat;
            MatchId = previous.MatchId;
            Turn = previous.Game.TurnNumber;
            Unconfirmed = previous.HasUnconfirmedMove;
            _pendingMoveId = previous.PendingMoveId;
            _pendingMoveCount = previous.PendingMoveCount;
            _map = previous.MapPath;
            _city = previous.Map.Name;
            _timer = previous.TurnSeconds;
            _coop = previous.Game.IsCooperative;
            _opening = JsonUtility.ToJson(previous.Game.StartInfo);
            _confirmed = previous.Game.History.ToArray();
            Before = SeatTotals.Read(previous.Game, Seat);
        }

        // The shelf has validated this live client. Snapshot before Dispose
        // fences incoming replies, preserving any unconfirmed submission.
        internal static OnlineMatchReturn BeforeExit(Route route, ClientSession client, float played, DateTime? until) =>
            new OnlineMatchReturn(route, client, played)
            {
                SteppedAway = true, RestartUntil = until, SessionOnly = !until.HasValue
            };

        internal static OnlineMatchReturn Capture(Route target, ClientSession previous, float played, bool sessionOnly = false,
            DateTime? restartUntil = null)
        {
            if (target == null || previous == null || previous.HostEndedMatch || !previous.IsClosed || !previous.InGame ||
                previous.LocalSeat <= 0 || previous.Game?.StartInfo == null ||
                previous.Game.Phase == GamePhase.GameOver) return null;
            return new OnlineMatchReturn(target, previous, played) { SessionOnly = sessionOnly, RestartUntil = restartUntil };
        }

        internal bool CanReturn => Fresh && Target.Current &&
            ModeAccess.Open(Profiles.Active, _coop ? GameMode.Coop : GameMode.Classic);

        // A reused address may now lead to a lobby, a different match or an
        // earlier snapshot. The host may have advanced the game with a bot.
        internal bool Continues(ClientSession client)
        {
            if (client == null || client.IsClosed || !client.InGame || client.LocalSeat != Seat ||
                (!string.IsNullOrEmpty(MatchId) && client.MatchId != MatchId) ||
                client.MapPath != _map || client.TurnSeconds != _timer || client.Game?.StartInfo == null ||
                client.Game.Phase == GamePhase.GameOver || client.Game.History.Count < ConfirmedCount) return false;
            if (Restored) return _checkpoint.Matches(client.Game);
            if (JsonUtility.ToJson(client.Game.StartInfo) != _opening) return false;
            for (int i = 0; i < _confirmed.Length; i++)
                if (!GameRedo.SameCommand(_confirmed[i], client.Game.History[i])) return false;
            return true;
        }

        // Called after Continues has validated the original match, seat and prefix.
        internal ClientSession.MoveConfirmation Confirmation(ClientSession client) =>
            !Unconfirmed || client == null ? ClientSession.MoveConfirmation.Unavailable :
                client.CheckReturnedMove(MatchId, Seat, ConfirmedCount, _pendingMoveId, _pendingMoveCount);

        internal string Notice(ClientSession.MoveConfirmation result)
        {
            if (!Unconfirmed) return T("Reconnected · See journal", "Связь восстановлена · См. журнал");
            return result switch
            {
                ClientSession.MoveConfirmation.Confirmed =>
                    T("Reconnected · Last move accepted", "Связь восстановлена · Ход принят"),
                ClientSession.MoveConfirmation.NotConfirmed =>
                    T("Move not confirmed · Check the board", "Ход не подтверждён · Проверьте поле"),
                _ => T("Move status unknown · See journal", "Статус хода неизвестен · См. журнал")
            };
        }

        static string MoveSummary(bool unconfirmed, ClientSession.MoveConfirmation result)
        {
            if (!unconfirmed) return "";
            return result switch
            {
                ClientSession.MoveConfirmation.Confirmed => T(
                    " · The host accepted your last move. Nothing was resent.",
                    " · Ведущий принял ваш последний ход. Повторной отправки не было."),
                ClientSession.MoveConfirmation.NotConfirmed => T(
                    " · The host did not confirm your last move. Check the board for bot actions. Nothing was resent.",
                    " · Ведущий не подтвердил последний ход. Проверьте действия бота на поле. Ход повторно не отправлялся."),
                _ => T(" · Last move status unavailable. Nothing was resent.",
                    " · Статус последнего хода неизвестен. Повторной отправки не было.")
            };
        }

        // Summarize only the suffix accepted by the host. A command at our seat
        // could have come from the temporary bot, not necessarily from our UI.
        internal string[] Journal(Game game,
            ClientSession.MoveConfirmation result = ClientSession.MoveConfirmation.Unavailable) =>
            JournalCaptions(game, result).Select(caption => caption()).ToArray();

        // Keep only the numbers and the decision made at the point of return.
        // Language changes must not recount later turns or retain a former client.
        internal Func<string>[] JournalCaptions(Game game, ClientSession.MoveConfirmation result)
        {
            int added = game.History.Count - ConfirmedCount;
            int seat = Seat, from = Turn, to = game.TurnNumber;
            bool pending = Unconfirmed;
            string Summary()
            {
                string text = added <= 0
                    ? T($"Reconnected · Seat {seat + 1} · No new actions.",
                        $"Связь восстановлена · Место {seat + 1} · Новых действий нет.")
                    : T($"Reconnected · Turns {from} → {to} · New actions {added}",
                        $"Связь восстановлена · Ход {from} → {to} · Новых действий {added}");
                return text + MoveSummary(pending, result);
            }
            if (added <= 0) return new Func<string>[] { Summary };
            return new Func<string>[] { Summary, SeatSummaryText(game, seat, ConfirmedCount) };
        }

        internal static string SeatSummary(Game game, int seat, int from) => SeatSummaryText(game, seat, from)();

        // Capture the counts at the time of recovery. Changing the language
        // later must not include subsequent turns or retain the old board.
        internal static Func<string> SeatSummaryText(Game game, int seat, int from)
        {
            int local = 0, builds = 0, upgrades = 0, draws = 0;
            for (int i = from; i < game.History.Count; i++)
            {
                var command = game.History[i];
                if (command.player != seat) continue;
                local++;
                switch (command.kind)
                {
                    case GameCommand.Build:
                    case GameCommand.BuildFree: builds++; break;
                    case GameCommand.Upgrade: upgrades++; break;
                    case GameCommand.DrawDeck:
                    case GameCommand.DrawFaceUp: draws++; break;
                }
            }
            return () => T($"Seat {seat + 1} · Actions {local} · Roads built {builds} · Upgrades {upgrades} · Resource draws {draws}",
                $"Место {seat + 1} · Действий {local} · Построено дорог {builds} · Улучшений {upgrades} · Взятий ресурсов {draws}");
        }

        // A stored checkpoint expires. A live return can still use the in-memory
        // seat afterwards, but must stop advertising a restart window.
        internal string WindowText(DateTime utcNow, out bool expired, out bool urgent)
        {
            expired = Restored && !_checkpoint.Fresh(utcNow.Ticks);
            urgent = false;
            if (expired)
                return T("This return card has expired. Ask the host for a new invitation.",
                    "Срок карточки истёк. Попросите новое приглашение у ведущего.");
            DateTime? end = Restored ? _checkpoint.ExpiresUtc : RestartUntil;
            if (SessionOnly || !end.HasValue || end.Value <= utcNow)
            {
                urgent = true;
                return T("Rejoin before closing the game. The return card is only in memory.",
                    "Карточка хранится в памяти. Вернитесь до закрытия игры.");
            }
            int minutes = (int)Math.Ceiling((end.Value - utcNow).TotalMinutes);
            urgent = minutes <= 15;
            string time = end.Value.ToLocalTime().ToString("dd.MM HH:mm");
            string left = minutes >= 60
                ? T($"{minutes / 60} h {minutes % 60:00} min", $"{minutes / 60} ч {minutes % 60:00} мин")
                : T($"{minutes} min", $"{minutes} мин");
            return Restored
                ? T($"Card expires {time} · {left} left", $"Карточка до {time} · Осталось {left}")
                : T($"After restarting the game, rejoin by {time} in this Windows session · {left} left",
                    $"После перезапуска игры можно вернуться до {time} в этом сеансе Windows · Осталось {left}");
        }

        internal enum Intent { SameRoom, OtherRoom, Host }

        internal Intent RoomIntent(string destination) => destination == null ? Intent.Host :
            Target.SameDestination(destination) ? Intent.SameRoom : Intent.OtherRoom;

        internal VisualElement JoinChoice(Func<bool> current, Action resume, Action joinNew, Action cancel,
            Intent intent = Intent.SameRoom)
        {
            VisualElement card = null;
            bool consumed = false;
            void Select(Action action)
            {
                if (consumed || card?.panel == null || !card.enabledInHierarchy) return;
                consumed = true;
                if (current()) action();
                else cancel();
            }
            card = Panel(() => Select(resume), () => Select(cancel), () => Select(joinNew), intent);
            return card;
        }

        internal VisualElement Panel(Action retry, Action dismiss = null, Action joinNew = null, Intent intent = Intent.SameRoom)
        {
            var card = MenuSkin.Card(12);
            card.name = joinNew == null ? "online-return" : "online-join-choice";
            card.style.flexShrink = 0;
            card.style.backgroundColor = MenuSkin.Inset;
            card.style.borderLeftWidth = 4;
            card.style.borderLeftColor = Theme.Gold;
            card.style.marginBottom = 10;
            void Line(string message, int size, Color color, bool bold = false)
            {
                var label = Ui.Text(message, size, color, bold);
                label.enableRichText = false;
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.marginBottom = 5;
                card.Add(label);
            }
            if (joinNew != null)
                Line(T("Which game do you want to join?", "К какой игре подключиться?"), 19, Theme.Text, true);
            string mode = _coop ? T("Cooperative", "Кооператив") : T("Competitive", "Соревнование");
            Line(CityMapText.Name(_city) + " · " + mode + " · " + Target.Service, 17, Theme.Gold, true);
            string progress = Turn == 0 ? T("Choosing contracts", "Выбор контрактов") :
                T($"Confirmed turn {Turn}", $"Подтверждённый ход {Turn}");
            string details = T($"Seat {Seat + 1}", $"Место {Seat + 1}") + " · " + progress;
            Line(details, 15, Theme.Text, true);
            if (SteppedAway)
                Line(T("A bot is playing for you. Rejoin while the host is still playing.",
                    "За вас играет бот. Вернитесь, пока ведущий не завершил партию."), 14, Theme.Gold, true);
            var window = Ui.Text("", 14, MenuSkin.Muted);
            window.name = "online-return-window";
            window.style.whiteSpace = WhiteSpace.Normal;
            window.style.marginBottom = 5;
            card.Add(window);
            if (Unconfirmed)
                Line(NetCodec.ValidMoveId(_pendingMoveId) && _pendingMoveCount > 0
                    ? T("We’ll check whether the host accepted your last move. It won’t be sent again.",
                        "Проверим, принял ли ведущий последний ход. Повторно его не отправим.")
                    : T("Last move unconfirmed. It will not be sent again.",
                        "Последний ход не подтверждён. Повторно его не отправим."), 15, Theme.Gold, true);
            if (joinNew != null)
            {
                string reason = intent switch
                {
                    Intent.Host => T("You are about to host a new room.", "Вы собираетесь создать новую комнату."),
                    Intent.OtherRoom => T("This invitation is for another room.", "Это приглашение в другую комнату."),
                    _ => T("This invitation matches a previous room.", "По этому приглашению вы уже играли.")
                };
                Line(reason + T(" Starting a new match will replace this return card. You can leave the lobby before then.",
                    " С началом новой партии эта карточка исчезнет. До этого можно выйти из лобби."), 14, Theme.Gold);
            }
            else if (SteppedAway)
                Line(T("Check the journal for changes when you return.",
                    "После возвращения проверьте изменения в журнале."), 14, MenuSkin.Muted);
            else Line(!string.IsNullOrEmpty(MatchId)
                ? T("We’ll check the match before requesting your seat. A bot may have played for you. Check the log on return.",
                    "Сначала сверим партию, затем запросим ваше место. За вас мог сходить бот. После возврата проверьте журнал.")
                : T("The host must still be playing. A bot may have moved for you. Check the log before repeating your last action.",
                    "Ведущий должен оставаться в игре. За вас мог сходить бот. Перед повтором действия проверьте журнал."),
                14, MenuSkin.Muted);
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            var resume = MenuSkin.Button(T("Rejoin match", "Вернуться в партию"), retry, ButtonKind.Primary, 16);
            resume.name = "gamepad-return-match";
            resume.style.flexGrow = 2;
            resume.style.flexBasis = 205;
            row.Add(resume);
            void UpdateWindow()
            {
                string message = WindowText(DateTime.UtcNow, out bool expired, out bool urgent);
                if (window.text == message) return;
                window.text = message;
                window.style.color = expired ? Theme.Danger : urgent ? Theme.Gold : MenuSkin.Muted;
                resume.SetEnabled(!expired);
            }
            UpdateWindow();
            card.schedule.Execute(UpdateWindow).Every(1000);
            if (joinNew != null)
            {
                var fresh = MenuSkin.Button(intent == Intent.Host ? T("Create room", "Создать комнату")
                    : T("Join new lobby", "Войти в новое лобби"), joinNew, ButtonKind.Secondary, 15);
                fresh.name = "gamepad-join-fresh";
                fresh.style.flexGrow = 2;
                fresh.style.flexBasis = 205;
                row.Add(fresh);
            }
            if (dismiss != null)
            {
                // Dismissing a return card also removes the stored copy. Keep the
                // invitation's Cancel action separate from permanent removal.
                Button hide = null;
                hide = MenuSkin.Button(joinNew != null ? T("Cancel", "Отмена") : T("Forget match", "Забыть партию"),
                    joinNew != null ? dismiss : ConfirmForget, ButtonKind.Ghost, 14);
                void ConfirmForget()
                {
                    if (row.panel == null || !row.enabledInHierarchy || row.style.display.value == DisplayStyle.None) return;
                    Ui.Show(row, false);
                    var confirm = Ui.Column();
                    confirm.name = "online-forget-confirm";
                    var message = Ui.Text(T("Forget this match? You won’t be able to reclaim this seat.",
                        "Забыть партию? Вернуться на это место больше не получится."), 14, Theme.Gold, true);
                    message.style.whiteSpace = WhiteSpace.Normal;
                    confirm.Add(message);
                    void Cancel()
                    {
                        if (confirm.panel == null) return;
                        confirm.RemoveFromHierarchy();
                        Ui.Show(row, true);
                        hide.Focus();
                    }
                    var cancel = MenuSkin.Button(T("Keep return card", "Оставить карточку"), Cancel);
                    cancel.name = "gamepad-keep-return";
                    Ui.MarkBack(cancel, Cancel);
                    confirm.Add(cancel);
                    var forget = MenuSkin.Button(T("Forget match", "Забыть партию"), () =>
                    {
                        if (confirm.panel == null || !confirm.enabledInHierarchy) return;
                        confirm.SetEnabled(false);
                        dismiss();
                    }, ButtonKind.Ghost, 14);
                    forget.name = "gamepad-forget-return";
                    confirm.Add(forget);
                    card.Add(confirm);
                    cancel.Focus();
                }
                hide.name = joinNew == null ? "gamepad-dismiss-return" : "gamepad-cancel-join-choice";
                hide.style.flexGrow = 1;
                hide.style.flexBasis = 120;
                hide.style.marginLeft = 5;
                row.Add(hide);
            }
            if (joinNew != null)
            {
                foreach (var button in row.Children())
                {
                    button.style.marginRight = 5;
                    button.style.marginLeft = 0;
                    button.style.marginTop = 5;
                    button.style.minHeight = 40;
                    button.style.minWidth = 0;
                }
            }
            card.Add(row);
            return card;
        }
    }
}
