using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;

namespace CityHighways.Net
{
    /// <summary>
    /// Сетевая партия поверх любого канала. Хост держит настоящую партию и рассылает принятые команды,
    /// клиент применяет их по порядку. Игровой код не знает о сети: он вызывает Perform(действие),
    /// а сессия решает, выполнить ли действие сразу (хост) или проверить на копии и отправить хосту (клиент).
    /// </summary>
    public abstract class NetSession : IDisposable
    {
        public const int MaxSeats = 5;

        // Both directions send independent pulses so even one-way loss can
        // release a seat. Poll drains queued packets before checking the clock.
        public const int PulseInterval = 5;
        public const int LinkWarningAfter = 15;
        public const int LinkTimeout = 30;

        protected sealed class Link
        {
            double _deadline, _nextSend, _lastPoll;
            bool _resumeGrace;
            int _sent, _received;

            public Link(double now)
            {
                _lastPoll = now;
                _deadline = now + LinkTimeout;
                _nextSend = now + PulseInterval;
            }

            public bool Accept(int sequence, double now)
            {
                if (sequence <= _received) return false;
                _received = sequence;
                _resumeGrace = false;
                _deadline = now + LinkTimeout;
                return true;
            }

            public bool Expired(double now)
            {
                // A suspended local process never polled its transport. Allow
                // one round trip after resuming, without extending it on each
                // subsequent stall or counting it as a received pulse.
                if (!_resumeGrace && now - _lastPoll >= LinkWarningAfter && _deadline < now + 2 * PulseInterval)
                {
                    _resumeGrace = true;
                    _deadline = now + 2 * PulseInterval;
                }
                _lastPoll = now;
                return now >= _deadline;
            }

            public int Warning(double now) => _deadline - now > LinkTimeout - LinkWarningAfter
                ? 0 : Math.Max(1, (int)Math.Ceiling(_deadline - now));

            public NetMessage Next(double now, int history)
            {
                if (now < _nextSend) return null;
                _nextSend = now + PulseInterval;
                return new NetMessage { type = NetMessage.Pulse, sequence = ++_sent, from = history };
            }
        }

        protected readonly Func<string, CityMap> LoadMap;

        public enum JoinStep { Connecting, AssigningSeat, Ready, Closed }
        public const int ConnectTimeoutSeconds = 30;
        protected readonly Func<double> Clock;
        double _joinDeadline;
        JoinStep _joinStep = JoinStep.Connecting;
        public JoinStep ConnectionStep => IsClosed ? JoinStep.Closed : _joinStep;
        public JoinStep? TimedOutAt { get; private set; }

        public int ConnectionSeconds
        {
            get
            {
                if (IsClosed || _joinStep == JoinStep.Ready) return 0;
                double limit = _joinStep == JoinStep.Connecting ? ConnectTimeoutSeconds : ClientSession.HelloTimeoutSeconds;
                return (int)Math.Ceiling(Math.Min(limit, Math.Max(0, _joinDeadline - Clock())));
            }
        }

        protected void AwaitSeat()
        {
            if (_joinStep != JoinStep.Connecting || IsClosed) return;
            _joinStep = JoinStep.AssigningSeat;
            _joinDeadline = Clock() + ClientSession.HelloTimeoutSeconds;
        }

        protected void Connected() => _joinStep = JoinStep.Ready;

        protected NetSession(INetTransport transport, Func<string, CityMap> loadMap, Func<double> now = null)
        {
            Clock = now ?? (() => (double)System.Diagnostics.Stopwatch.GetTimestamp() /
                System.Diagnostics.Stopwatch.Frequency);
            _joinDeadline = Clock() + ConnectTimeoutSeconds;
            Transport = transport;
            LoadMap = loadMap;
            Transport.Received += (peer, data) =>
            {
                if (IsClosed) return;
                var message = NetCodec.Decode(data);
                if (message != null) OnMessage(peer, message);
            };
            Transport.PeerConnected += peer => { if (!IsClosed) OnPeerConnected(peer); };
            Transport.PeerDisconnected += peer => { if (!IsClosed) OnPeerDisconnected(peer); };
            Transport.Failed += text => RaiseClosed(text);
        }

        public INetTransport Transport { get; }
        public abstract bool IsHost { get; }
        public List<NetSeat> Seats { get; protected set; } = new List<NetSeat>();
        public int LocalSeat { get; protected set; } = -1;
        public bool InGame { get; protected set; }
        public bool IsClosed { get; private set; }
        public string MapPath { get; protected set; } = "";
        // Public instance identifier, separate from the secret used to reclaim a seat.
        public string MatchId { get; protected set; } = "";
        public int TurnSeconds { get; protected set; }

        /// <summary>Партия этой сессии (после старта). Клиент заменяет её целиком при пересинхронизации.</summary>
        public Game Game { get; protected set; }
        public CityMap Map { get; protected set; }

        /// <summary>Состав стола изменился (лобби или замена вышедшего игрока ботом).</summary>
        public event Action SeatsChanged;
        /// <summary>Партия началась (или клиент переподключился к идущей).</summary>
        public event Action Started;
        /// <summary>Клиент получил партию заново целиком — интерфейсу нужно перепривязаться к новому Game.</summary>
        public event Action Resynced;
        /// <summary>Сессия закончилась: хост ушёл, нас отключили, связь потеряна. Текст — для игрока.</summary>
        public event Action<string> Closed;
        /// <summary>Сообщение без разрыва (например, хост отклонил ход).</summary>
        public event Action<string> Notice;

        protected void RaiseSeatsChanged() => SeatsChanged?.Invoke();
        protected void RaiseStarted() => Started?.Invoke();
        protected void RaiseResynced() => Resynced?.Invoke();
        protected void RaiseNotice(string text) => Notice?.Invoke(text);

        protected void RaiseClosed(string text)
        {
            if (IsClosed) return;
            IsClosed = true;
            Closed?.Invoke(text);
        }

        public bool IsBotSeat(int seat) => seat >= 0 && seat < Seats.Count && Seats[seat].isBot;

        public virtual void Poll()
        {
            if (IsClosed) return;
            // Deliver an already queued Ready, lobby or Start before testing
            // the deadline. UI updates never own or extend these deadlines.
            Transport.Poll();
            if (IsClosed || _joinStep == JoinStep.Ready) return;
            if (IsHost && Transport.IsReady) Connected();
            else if (!IsHost && Transport.IsReady && _joinStep == JoinStep.Connecting)
                OnPeerConnected(Transport.HostId);
            if (IsClosed || _joinStep == JoinStep.Ready || Clock() < _joinDeadline) return;
            TimedOutAt = _joinStep;
            RaiseClosed(_joinStep == JoinStep.AssigningSeat
                ? "Хост не подтвердил подключение. Подключитесь повторно."
                : "Истекло время подключения к лобби.");
        }

        /// <summary>
        /// Выполнить действие местного игрока. action получает партию, на которой нужно действовать:
        /// у хоста — настоящую, у клиента — копию для проверки (принятое хостом придёт обратно командами).
        /// </summary>
        public abstract ActionResult Perform(Func<Game, ActionResult> action);

        /// <summary>Клиент ждёт ответа хоста на свой ход — новых действий пока не принимаем.</summary>
        public virtual bool AwaitingHost => false;

        protected void Send(ulong peer, NetMessage message) => Transport.Send(peer, NetCodec.Encode(message));

        protected abstract void OnMessage(ulong peer, NetMessage message);
        protected abstract void OnPeerConnected(ulong peer);
        protected abstract void OnPeerDisconnected(ulong peer);

        // Validate the unseen suffix before any live game events can fire.
        protected bool ValidBatch(GameCommand[] commands, int first, int seat = -1)
        {
            if (first >= commands.Length) return false;
            if (commands.Length - first == 1) return true; // Normal single move is checked inline.
            try
            {
                var preview = Game.Replay(Map, Game.StartInfo, Game.History);
                for (int i = first; i < commands.Length; i++)
                {
                    var command = commands[i];
                    if (command == null || (seat >= 0 && command.player != seat)) return false;
                    int before = preview.History.Count;
                    if (!preview.Execute(command).Success || preview.History.Count != before + 1)
                        return false;
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        protected Game BuildGame(GameStartInfo start, IEnumerable<GameCommand> history)
        {
            var map = LoadMap(MapPath);
            var game = Game.Replay(map, start, history);
            Map = map;
            return game;
        }

        bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            bool notify = !IsClosed;
            // Polling the final Bye can also deliver a queued Ready or Start.
            // Fence all callbacks before draining the transport.
            IsClosed = true;
            try { if (notify) SendGoodbye(); }
            finally { Transport.Dispose(); }
        }

        protected virtual void SendGoodbye() { }
    }

    // ====================================================================== Хост

    public sealed class HostSession : NetSession
    {
        int _sent;
        int _rosterRevision;
        // Indexes are fixed after StartGame. A bot can advance the board
        // without replacing the last client receipt for that seat.
        readonly (string id, int from, int count)[] _accepted = new (string, int, int)[MaxSeats];

        readonly Dictionary<ulong, Link> _links = new Dictionary<ulong, Link>();
        readonly List<ulong> _expired = new List<ulong>(MaxSeats);

        public int SeatWarningSeconds(int seat) =>
            !IsClosed && seat > 0 && seat < Seats.Count && _links.TryGetValue(Seats[seat].PeerId, out var link)
                ? link.Warning(Clock()) : 0;

        void Monitor(ulong peer, bool supported)
        {
            if (supported) _links[peer] = new Link(Clock());
        }

        // Host-only credentials keyed by the seat object, unaffected by lobby reindexing.
        readonly Dictionary<NetSeat, string> _reconnectKeys = new Dictionary<NetSeat, string>();

        public HostSession(INetTransport transport, Func<string, CityMap> loadMap, string hostName,
            Func<double> now = null) : base(transport, loadMap, now)
        {
            if (transport.IsReady) Connected();
            transport.Ready += () => { if (!IsClosed) Connected(); };
            Seats.Add(new NetSeat { name = Clean(hostName, "Хост") });
            LocalSeat = 0;
        }

        public override bool IsHost => true;

        static string Clean(string name, string fallback)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) name = fallback;
            return name.Length > 16 ? name.Substring(0, 16) : name;
        }

        int SeatOf(ulong peer)
        {
            string key = peer.ToString();
            for (int i = 0; i < Seats.Count; i++)
                if (Seats[i].peer == key && Seats[i].connected && !Seats[i].isBot) return i;
            return -1;
        }

        // ---------------------------------------------------------------- Лобби

        public bool CanAddSeat => !IsClosed && !InGame && Seats.Count < MaxSeats;

        public void AddBot(int botLevel)
        {
            if (!CanAddSeat) return;
            int bots = Seats.Count(s => s.isBot);
            Seats.Add(new NetSeat { name = "Бот " + (bots + 1), isBot = true, botLevel = botLevel });
            BroadcastLobby();
        }

        /// <summary>Убрать место: бота — просто, человека — с сообщением «вас отключили».</summary>
        public void RemoveSeat(int seat)
        {
            if (IsClosed || InGame || seat <= 0 || seat >= Seats.Count) return;
            var removed = Seats[seat];
            Seats.RemoveAt(seat);
            _reconnectKeys.Remove(removed);
            _links.Remove(removed.PeerId);
            if (!removed.isBot && removed.PeerId != 0)
                Send(removed.PeerId, new NetMessage { type = NetMessage.Bye, text = "Хост убрал вас из лобби." });
            BroadcastLobby();
        }

        public void SetCharacter(int seat, int character)
        {
            if (IsClosed || InGame || seat < 0 || seat >= Seats.Count) return;
            Seats[seat].character = character;
            BroadcastLobby();
        }

        void BroadcastLobby()
        {
            for (int i = 0; i < Seats.Count; i++)
            {
                var s = Seats[i];
                if (s.isBot || s.PeerId == 0) continue;
                Send(s.PeerId, new NetMessage { type = NetMessage.Lobby, seats = Seats.ToArray(), seat = i,
                    map = MapPath, heartbeat = _links.ContainsKey(s.PeerId) });
            }
            RaiseSeatsChanged();
        }

        NetMessage Roster() => new NetMessage
        {
            type = NetMessage.Seats, matchId = MatchId, rosterRevision = _rosterRevision,
            seats = Seats.ToArray()
        };

        void AttachReceipt(NetMessage packet, int seat)
        {
            var accepted = _accepted[seat];
            packet.moveId = accepted.id;
            packet.moveFrom = accepted.from;
            packet.moveCount = accepted.count;
        }

        void SendSnapshot(ulong peer, int seat, string syncId)
        {
            var snapshot = Roster();
            snapshot.type = NetMessage.Sync;
            snapshot.start = Game.StartInfo;
            snapshot.commands = Game.History.ToArray();
            if (NetCodec.ValidMoveId(syncId))
            {
                snapshot.syncId = syncId;
                AttachReceipt(snapshot, seat);
            }
            Send(peer, snapshot);
        }

        void BroadcastSeats()
        {
            var message = Roster();
            foreach (var s in Seats)
                if (!s.isBot && s.PeerId != 0 && s.connected)
                    Send(s.PeerId, message);
            RaiseSeatsChanged();
        }

        // ---------------------------------------------------------------- Старт

        /// <summary>
        /// Начать партию: start собирает меню (имена по местам, персонажи, зерно, правила). Каждый клиент
        /// получает начальные условия и свой номер места; у всех строится одна и та же партия.
        /// </summary>
        public void StartGame(GameStartInfo start, string mapPath, int turnSeconds)
        {
            if (IsClosed || InGame) return;
            MapPath = mapPath;
            TurnSeconds = turnSeconds;
            // Хост строит партию из того же JSON, что получат клиенты: числа правил совпадут до бита.
            start = NetCodec.RoundTrip(start);
            Game = BuildGame(start, null);
            MatchId = Guid.NewGuid().ToString("N");
            _rosterRevision = 1;
            _sent = Game.History.Count;
            InGame = true;
            Transport.SetJoinable(false); // новых игроков в идущую партию не пускаем (вернуться можно)
            for (int i = 0; i < Seats.Count; i++)
            {
                var s = Seats[i];
                if (s.isBot || s.PeerId == 0) continue;
                Send(s.PeerId, StartMessage(i));
            }
            RaiseStarted();
        }

        NetMessage StartMessage(int seat) => new NetMessage
        {
            type = NetMessage.Start, matchId = MatchId, rosterRevision = _rosterRevision,
            moveReceipts = true, liveReceipts = true, moveId = _accepted[seat].id,
            moveFrom = _accepted[seat].from, moveCount = _accepted[seat].count,
            heartbeat = _links.ContainsKey(Seats[seat].PeerId),
            seat = seat,
            start = Game.StartInfo,
            commands = Game.History.ToArray(),
            seats = Seats.ToArray(),
            map = MapPath,
            turnSeconds = TurnSeconds
        };

        // ---------------------------------------------------------------- Ход партии

        public override ActionResult Perform(Func<Game, ActionResult> action)
        {
            if (IsClosed) return ActionResult.Fail("Связь потеряна.");
            if (Game == null) return ActionResult.Fail("Партия ещё не началась.");
            return action(Game);
        }

        public override void Poll()
        {
            base.Poll();
            if (IsClosed) return;
            CheckLinks();
            Flush();
        }

        void CheckLinks()
        {
            if (_links.Count == 0) return;
            double now = Clock();
            _expired.Clear();
            foreach (var pair in _links)
            {
                if (pair.Value.Expired(now))
                {
                    _expired.Add(pair.Key);
                    continue;
                }
                var pulse = pair.Value.Next(now, _sent);
                if (pulse != null) Send(pair.Key, pulse);
            }
            // Disconnect callbacks may change the roster. Resolve by peer,
            // never by a lobby index captured before another removal.
            foreach (ulong peer in _expired)
            {
                if (IsClosed) break;
                if (!_links.ContainsKey(peer)) continue;
                Send(peer, new NetMessage { type = NetMessage.LinkExpired });
                OnPeerDisconnected(peer);
            }
        }

        /// <summary>Разослать команды, появившиеся с прошлого раза (ходы хоста, ботов и принятые ходы клиентов).</summary>
        public void Flush() => Flush(-1);

        void Flush(int receiptSeat)
        {
            if (Game == null || IsClosed || Game.History.Count <= _sent) return;
            var message = new NetMessage
            {
                type = NetMessage.Commands, matchId = MatchId,
                from = _sent,
                commands = Game.History.Skip(_sent).ToArray()
            };
            _sent = Game.History.Count;
            // Encode the public batch before attaching any private data.
            var data = NetCodec.Encode(message);
            for (int i = 0; i < Seats.Count; i++)
            {
                var s = Seats[i];
                if (s.isBot || s.PeerId == 0 || !s.connected) continue;
                if (i != receiptSeat) Transport.Send(s.PeerId, data);
                else
                {
                    AttachReceipt(message, i);
                    Send(s.PeerId, message);
                }
            }
        }

        protected override void OnPeerConnected(ulong peer)
        {
            // Ждём hello с именем и версией.
        }

        protected override void OnPeerDisconnected(ulong peer)
        {
            _links.Remove(peer);
            int seat = SeatOf(peer);
            if (seat < 0) return;
            if (!InGame)
            {
                _reconnectKeys.Remove(Seats[seat]);
                Seats.RemoveAt(seat);
                BroadcastLobby();
                return;
            }
            // Во время партии место не пропадает: за игрока доигрывает бот, а сам он может вернуться.
            Seats[seat].connected = false;
            Seats[seat].isBot = true;
            _rosterRevision++;
            BroadcastSeats();
        }

        protected override void OnMessage(ulong peer, NetMessage message)
        {
            switch (message.type)
            {
                case NetMessage.Pulse:
                    // A change of controller can happen without a single new command.
                    // Repair only the missing roster, once per fresh pulse from this guest.
                    if (_links.TryGetValue(peer, out var link) && link.Accept(message.sequence, Clock()) &&
                        InGame && message.matchId == MatchId && message.rosterRevision > 0 &&
                        message.rosterRevision < _rosterRevision && SeatOf(peer) >= 0)
                        Send(peer, Roster());
                    break;
                case NetMessage.ReturnCheck:
                    // No lobby slot, peer link, bot takeover or cosmetics change during the probe.
                    if (peer != 0 && peer != Transport.LocalId && SeatOf(peer) < 0)
                        Send(peer, new NetMessage
                        {
                            type = NetMessage.ReturnInfo, version = NetCodec.ProtocolVersion,
                            matchId = InGame && Game.Phase != GamePhase.GameOver ? MatchId : ""
                        });
                    break;
                case NetMessage.Hello:
                    OnHello(peer, message);
                    break;
                case NetMessage.Submit:
                    OnSubmit(peer, message);
                    break;
                case NetMessage.SyncRequest:
                    int requester = SeatOf(peer);
                    if (InGame && requester >= 0 &&
                        (string.IsNullOrEmpty(message.matchId) || message.matchId == MatchId))
                        SendSnapshot(peer, requester, message.syncId);
                    break;
                case NetMessage.Bye:
                    OnPeerDisconnected(peer);
                    break;
            }
        }

        void OnHello(ulong peer, NetMessage message)
        {
            if (message.version != NetCodec.ProtocolVersion)
            {
                Send(peer, new NetMessage { type = NetMessage.Reject, text = "Разные версии игры: обновите City Highways у всех игроков." });
                return;
            }
            if (peer == 0 || peer == Transport.LocalId) return;
            if (SeatOf(peer) >= 0) return;
            if (!ReconnectCredentialCache.IsValid(message.reconnectKey))
            {
                Send(peer, new NetMessage { type = NetMessage.Reject, text = "Не удалось подтвердить ключ подключения." });
                return;
            }
            bool returning = !string.IsNullOrEmpty(message.matchId);
            if (returning && (!InGame || Game.Phase == GamePhase.GameOver || message.matchId != MatchId))
            {
                Send(peer, new NetMessage { type = NetMessage.ReturnDenied });
                return;
            }
            string name = Clean(message.name, "Игрок");
            string key = peer.ToString();

            if (InGame)
            {
                // Peer IDs may change on reconnect; names are not credentials.
                int back = Seats.FindIndex(s => !s.connected && s.isBot &&
                    _reconnectKeys.TryGetValue(s, out var credential) &&
                    string.Equals(credential, message.reconnectKey, StringComparison.Ordinal));
                if (returning && (back < 0 || back != message.seat))
                {
                    Send(peer, new NetMessage { type = NetMessage.ReturnDenied, matchId = MatchId });
                    return;
                }
                if (back < 0)
                {
                    Send(peer, new NetMessage { type = NetMessage.Reject, text = "Партия уже идёт. Не найдено ваше отключённое место." });
                    return;
                }
                Seats[back].peer = key;
                Seats[back].connected = true;
                Seats[back].emblem = message.emblem ?? Seats[back].emblem;
                Seats[back].title = message.title ?? Seats[back].title;
                Seats[back].frame = message.frame ?? Seats[back].frame;
                Seats[back].outfit = message.outfit ?? Seats[back].outfit;
                Seats[back].clubTag = message.clubTag ?? Seats[back].clubTag;
                Seats[back].clubLogo = message.clubLogo ?? Seats[back].clubLogo;
                Seats[back].isBot = false;
                _rosterRevision++;
                Monitor(peer, message.heartbeat);
                Send(peer, StartMessage(back));
                BroadcastSeats();
                return;
            }
            if (_reconnectKeys.Values.Contains(message.reconnectKey))
            {
                Send(peer, new NetMessage { type = NetMessage.Reject, text = "Это место уже занято." });
                return;
            }
            if (Seats.Count >= MaxSeats)
            {
                Send(peer, new NetMessage { type = NetMessage.Reject, text = "За столом уже нет мест." });
                return;
            }
            // Одинаковые имена путают — добавляем номер.
            string unique = name;
            for (int n = 2; Seats.Any(s => s.name == unique); n++) unique = Clean(name, "Игрок") + " " + n;
            var joined = new NetSeat
            {
                name = unique, peer = key, emblem = message.emblem ?? "", title = message.title ?? "", frame = message.frame ?? "", outfit = message.outfit ?? "",
                clubTag = message.clubTag ?? "", clubLogo = message.clubLogo ?? ""
            };
            _reconnectKeys.Add(joined, message.reconnectKey);
            Seats.Add(joined);
            Monitor(peer, message.heartbeat);
            BroadcastLobby();
        }

        void OnSubmit(ulong peer, NetMessage message)
        {
            int seat = SeatOf(peer);
            if (!InGame || seat < 0) return;
            bool tagged = !string.IsNullOrEmpty(message.moveId);
            string replyTo = message.liveReceipts ? message.moveId : null;
            if ((tagged && (!NetCodec.ValidMoveId(message.moveId) || message.matchId != MatchId ||
                    _accepted[seat].id == message.moveId)) ||
                message.from != Game.History.Count || message.commands == null || !ValidBatch(message.commands, 0, seat))
            {
                // Клиент отстал или опередил — пусть возьмёт партию целиком.
                SendSnapshot(peer, seat, replyTo);
                return;
            }
            int before = Game.History.Count;
            foreach (var command in message.commands)
            {
                string error = null;
                if (command == null) error = "Пустая команда.";
                else if (command.player != seat) error = "Это не ваш ход.";
                else
                {
                    var result = Game.Execute(command);
                    if (!result.Success) error = result.Error;
                }
                if (error != null)
                {
                    Send(peer, new NetMessage { type = NetMessage.Reject, text = "Хост не принял ход: " + error });
                    SendSnapshot(peer, seat, replyTo);
                    Flush();
                    return;
                }
            }
            bool accepted = tagged && Game.History.Count - before == message.commands.Length;
            if (accepted)
                _accepted[seat] = (message.moveId, before, message.commands.Length);
            Flush(accepted && message.liveReceipts ? seat : -1);
        }

        protected override void SendGoodbye()
        {
            foreach (var s in Seats)
                if (!s.isBot && s.PeerId != 0 && s.connected)
                    Send(s.PeerId, new NetMessage { type = NetMessage.Bye, text = "Хост закрыл игру." });
            Transport.Poll();
        }
    }

    // ====================================================================== Клиент

    public sealed class ClientSession : NetSession
    {
        readonly string _name;
        readonly string _reconnectKey;
        readonly string _returnMatchId;
        readonly int _returnSeat;
        Func<bool> _canJoin;
        bool _probeSent, _helloSent;
        public bool CheckingMatch => _probeSent && !_helloSent && !IsClosed;
        public bool MatchCheckTimedOut => _probeSent && !_helloSent && TimedOutAt == JoinStep.AssigningSeat;
        Link _link;
        public int LinkWarningSeconds => IsClosed || _link == null ? 0 : _link.Warning(Clock());

        void LinkLost()
        {
            DisconnectedBy = DisconnectCause.LinkTimeout;
            RaiseClosed("Связь с ведущим прервалась. Подключитесь повторно.");
        }
        readonly ClientRecovery _recovery = new ClientRecovery();
        // Keep only the outstanding batch until an authoritative answer. It is
        // never retransmitted, serialized into a save or transferred to a new session.
        GameCommand[] _submitted;
        int _submittedFrom;
        public bool HostEndedMatch { get; private set; }
        public bool HasUnconfirmedMove => _submitted != null;
        public string PendingMoveId { get; private set; }
        public int PendingMoveCount => _submitted?.Length ?? 0;
        int _rosterRevision;
        bool _moveReceipts, _liveReceipts;
        string _syncId;
        string _acceptedId;
        int _acceptedFrom, _acceptedCount;

        public enum MoveConfirmation { Unavailable, NotConfirmed, Confirmed }

        // Check the private receipt against the original position, not just
        // similar actions made by the bot or another player after a drop.
        public MoveConfirmation CheckReturnedMove(string match, int seat, int from, string moveId, int count)
        {
            if (IsClosed || !InGame || Game == null || !_moveReceipts || MatchId != match ||
                LocalSeat != seat || !NetCodec.ValidMoveId(moveId) || from < 0 ||
                from > Game.History.Count || count <= 0) return MoveConfirmation.Unavailable;
            if (moveId != _acceptedId || from != _acceptedFrom || count != _acceptedCount ||
                count > Game.History.Count - from) return MoveConfirmation.NotConfirmed;
            for (int i = 0; i < count; i++)
                if (Game.History[from + i].player != seat) return MoveConfirmation.NotConfirmed;
            return MoveConfirmation.Confirmed;
        }
        public enum DisconnectCause { Other, HostLeft, HistoryTimeout, InvalidHistory, LinkTimeout, WrongMatch, SeatUnavailable }
        public DisconnectCause DisconnectedBy { get; private set; }
        public int SyncAttempt => IsClosed ? 0 : _recovery.SyncAttempt;
        public int ReplySeconds => AwaitingHost ? _recovery.SecondsLeft(Clock()) : 0;
        public const double HelloTimeoutSeconds = 15;

        public readonly struct HistoryCheck
        {
            public readonly int Submitted, Matched, Added;
            public readonly bool Snapshot;
            public readonly MoveConfirmation Receipt;
            public bool Unconfirmed => Matched < Submitted || Receipt == MoveConfirmation.NotConfirmed;

            internal HistoryCheck(int submitted, int matched, int added, bool snapshot,
                MoveConfirmation receipt = MoveConfirmation.Unavailable)
            {
                Submitted = submitted;
                Matched = matched;
                Added = added;
                Snapshot = snapshot;
                Receipt = receipt;
            }
        }

        // Raised after the authoritative game is visible to the HUD. A match
        // describes the exact commands at that history offset, not who sent them.
        public event Action<HistoryCheck> HistoryChecked;
        // A later history-only repair must not erase the last move shown in the journal.
        public HistoryCheck? LastMoveCheck { get; private set; }

        void FinishUpdate(int before, bool snapshot, NetMessage reply)
        {
            int submitted = _submitted?.Length ?? 0;
            int matched = 0;
            while (matched < submitted && _submittedFrom + matched < Game.History.Count &&
                   GameRedo.SameCommand(_submitted[matched], Game.History[_submittedFrom + matched]))
                matched++;
            // A matching action by itself does not prove that our request won.
            // Keep the Start receipt separate for the original return checkpoint.
            var receipt = MoveConfirmation.Unavailable;
            if (_liveReceipts && submitted > 0)
            {
                bool exact = reply.matchId == MatchId && reply.moveId == PendingMoveId &&
                    reply.moveFrom == _submittedFrom && reply.moveCount == submitted && matched == submitted;
                receipt = exact ? MoveConfirmation.Confirmed : MoveConfirmation.NotConfirmed;
            }
            var result = new HistoryCheck(submitted, matched, Game.History.Count - before, snapshot, receipt);
            if (submitted > 0) LastMoveCheck = result;
            bool delayed = submitted > 0 && ReplySeconds < ClientRecovery.TimeoutSeconds;
            _submitted = null;
            PendingMoveId = null;
            _syncId = null;
            _recovery.Complete();
            if (snapshot) RaiseResynced();
            if (snapshot || delayed || result.Unconfirmed) HistoryChecked?.Invoke(result);
        }

        public ClientSession(INetTransport transport, Func<string, CityMap> loadMap, string name,
            Func<double> now = null, string reconnectKey = null, string returnMatchId = null,
            int returnSeat = -1, Func<bool> canJoin = null) : base(transport, loadMap, now)
        {
            _canJoin = canJoin;
            _returnMatchId = returnMatchId;
            _returnSeat = returnSeat;
            _name = name;
            _reconnectKey = ReconnectCredentialCache.IsValid(reconnectKey) ? reconnectKey : ReconnectCredentialCache.NewKey();
            Transport.Ready += BeginJoin;
        }

        public override bool IsHost => false;
        public bool Joined => Seats.Count > 0;
        /// <summary>Оформление своего профиля — уходит хосту в hello.</summary>
        public string Emblem = "", Title = "", Frame = "", Outfit = "";
        /// <summary>Клуб строителей — тег и логотип для лобби.</summary>
        public string ClubTag = "", ClubLogo = "";
        public override bool AwaitingHost => !IsClosed && _recovery.Pending;
        public bool Synchronizing => !IsClosed && _recovery.Synchronizing;

        void RejectReturn(bool seatUnavailable = false)
        {
            DisconnectedBy = seatUnavailable ? DisconnectCause.SeatUnavailable : DisconnectCause.WrongMatch;
            RaiseClosed(seatUnavailable ? "Ваше место пока недоступно." : "Ведущий не подтвердил прежнюю партию.");
        }

        void BeginJoin()
        {
            if (IsClosed || _helloSent || _probeSent) return;
            AwaitSeat();
            if (string.IsNullOrEmpty(_returnMatchId))
            {
                SendHello();
                return;
            }
            if (!NetCodec.ValidMatchId(_returnMatchId) || _returnSeat <= 0 || _returnSeat >= MaxSeats)
            {
                RejectReturn();
                return;
            }
            _probeSent = true;
            Send(Transport.HostId, new NetMessage { type = NetMessage.ReturnCheck, version = NetCodec.ProtocolVersion });
        }

        void SendHello()
        {
            if (IsClosed || _helloSent) return;
            // A transport connection and a match check can span an account
            // change. Recheck the caller's authority just before sending any
            // player data, then release the menu callback for the live game.
            var canJoin = _canJoin;
            _canJoin = null;
            if (canJoin != null && !canJoin())
            {
                RejectReturn();
                return;
            }
            _helloSent = true;
            Send(Transport.HostId, new NetMessage
            {
                type = NetMessage.Hello, version = NetCodec.ProtocolVersion, name = _name,
                reconnectKey = _reconnectKey, heartbeat = true,
                matchId = _returnMatchId, seat = _returnSeat,
                emblem = Emblem, title = Title, frame = Frame, outfit = Outfit, clubTag = ClubTag, clubLogo = ClubLogo
            });
        }

        protected override void OnPeerConnected(ulong peer)
        {
            if (peer == Transport.HostId) BeginJoin();
        }

        protected override void OnPeerDisconnected(ulong peer)
        {
            if (peer != Transport.HostId) return;
            DisconnectedBy = DisconnectCause.HostLeft;
            RaiseClosed("Хост вышел из игры.");
        }

        public override void Poll()
        {
            base.Poll();
            if (IsClosed) return;
            double now = Clock();
            if (_link != null)
            {
                if (_link.Expired(now))
                {
                    LinkLost();
                    return;
                }
                var pulse = _link.Next(now, 0);
                if (pulse != null)
                {
                    if (InGame && _rosterRevision > 0)
                    {
                        pulse.matchId = MatchId;
                        pulse.rosterRevision = _rosterRevision;
                    }
                    Send(Transport.HostId, pulse);
                }
            }
            switch (_recovery.Tick(now))
            {
                case ClientRecovery.NextAction.RequestSync:
                    SendSyncRequest();
                    break;
                case ClientRecovery.NextAction.Close:
                    DisconnectedBy = DisconnectCause.HistoryTimeout;
                    RaiseClosed("Хост не ответил на запрос синхронизации.");
                    break;
            }
        }

        void SendSyncRequest()
        {
            // Both attempts concern one outstanding wait. A delayed response
            // to either one may complete it, but never a subsequent move.
            if (_liveReceipts) _syncId ??= Guid.NewGuid().ToString("N");
            Send(Transport.HostId, new NetMessage
            {
                type = NetMessage.SyncRequest, syncId = _syncId,
                matchId = _liveReceipts ? MatchId : null
            });
        }

        void RequestSync()
        {
            if (IsClosed || !_recovery.BeginSync(Clock())) return;
            SendSyncRequest();
        }

        public override ActionResult Perform(Func<Game, ActionResult> action)
        {
            if (IsClosed) return ActionResult.Fail("Связь потеряна.");
            if (Game == null) return ActionResult.Fail("Партия ещё не началась.");
            if (AwaitingHost) return ActionResult.Fail("Ждём ответа хоста…");
            // Копия партии по истории: действие проверяется по тем же правилам, но настоящая партия
            // меняется только командами от хоста — так у всех одинаковый порядок ходов.
            Game copy;
            try { copy = Game.Replay(Map, Game.StartInfo, Game.History); }
            catch (Exception)
            {
                RequestSync();
                return ActionResult.Fail("Не удалось проверить ход. Ждём синхронизации с хостом.");
            }
            int before = copy.History.Count;
            var result = action(copy);
            if (copy.History.Count > before)
            {
                _submitted = copy.History.Skip(before).ToArray();
                _submittedFrom = Game.History.Count;
                PendingMoveId = _moveReceipts ? Guid.NewGuid().ToString("N") : null;
                _syncId = _liveReceipts ? PendingMoveId : null;
                _recovery.BeginSubmit(Clock());
                Send(Transport.HostId, new NetMessage
                {
                    type = NetMessage.Submit, liveReceipts = _liveReceipts,
                    moveId = PendingMoveId, matchId = _moveReceipts ? MatchId : null,
                    from = _submittedFrom,
                    commands = _submitted
                });
            }
            return result;
        }

        protected override void OnMessage(ulong peer, NetMessage message)
        {
            if (peer != Transport.HostId) return;
            if (CheckingMatch)
            {
                // Both phases share the original seat deadline. Ignore unsolicited
                // starts and never fall back to a normal join on this connection.
                if (message.type != NetMessage.ReturnInfo || message.version != NetCodec.ProtocolVersion ||
                    message.matchId != _returnMatchId) RejectReturn();
                else SendHello();
                return;
            }
            if (!InGame && !string.IsNullOrEmpty(_returnMatchId))
            {
                if (message.type == NetMessage.ReturnDenied)
                {
                    RejectReturn(message.matchId == _returnMatchId);
                    return;
                }
                if (message.type == NetMessage.Lobby || (message.type == NetMessage.Start &&
                    (!_helloSent || message.matchId != _returnMatchId || message.seat != _returnSeat)))
                {
                    RejectReturn();
                    return;
                }
            }
            switch (message.type)
            {
                case NetMessage.LinkExpired:
                    if (_link != null) LinkLost();
                    break;
                case NetMessage.Pulse:
                    // Liveness is not a move receipt. Only authoritative
                    // commands or a checked snapshot can confirm a submission.
                    if (_link != null && _link.Accept(message.sequence, Clock()) &&
                        InGame && !AwaitingHost && message.from > Game.History.Count)
                        RequestSync();
                    break;
                case NetMessage.Lobby:
                    if (InGame) break;
                    if (!ValidClientSeats(message.seats, message.seat))
                    {
                        RaiseClosed("Не удалось подтвердить место в лобби.");
                        return;
                    }
                    Seats = message.seats.ToList();
                    LocalSeat = message.seat;
                    if (message.heartbeat) _link ??= new Link(Clock());
                    Connected();
                    MapPath = message.map ?? MapPath;
                    RaiseSeatsChanged();
                    break;
                case NetMessage.Reject:
                    if (InGame) RaiseNotice(message.text);
                    else RaiseClosed(message.text);
                    break;
                case NetMessage.Bye:
                    HostEndedMatch = InGame;
                    if (string.IsNullOrEmpty(message.text) || message.text == "Хост закрыл игру.")
                        DisconnectedBy = DisconnectCause.HostLeft;
                    RaiseClosed(string.IsNullOrEmpty(message.text) ? "Хост закрыл игру." : message.text);
                    break;
                case NetMessage.Start:
                    if (InGame) break;
                    try
                    {
                        if (message.start?.players == null || !ValidClientSeats(message.seats, message.seat) ||
                            message.seats.Length != message.start.players.Length || string.IsNullOrEmpty(message.map))
                            throw new InvalidOperationException("Некорректные начальные условия.");
                        if (!string.IsNullOrEmpty(message.matchId) && !NetCodec.ValidMatchId(message.matchId))
                            throw new InvalidOperationException("Некорректный идентификатор партии.");
                        MatchId = message.matchId ?? "";
                        _rosterRevision = MatchId.Length == 0 ? 0 : Math.Max(0, message.rosterRevision);
                        _moveReceipts = message.moveReceipts && MatchId.Length != 0;
                        _liveReceipts = _moveReceipts && message.liveReceipts;
                        if (_moveReceipts && NetCodec.ValidMoveId(message.moveId))
                        {
                            _acceptedId = message.moveId;
                            _acceptedFrom = message.moveFrom;
                            _acceptedCount = message.moveCount;
                        }
                        MapPath = message.map;
                        Game = BuildGame(message.start, message.commands);
                        Seats = message.seats.ToList();
                        LocalSeat = message.seat;
                        TurnSeconds = message.turnSeconds;
                        InGame = true;
                        if (message.heartbeat) _link ??= new Link(Clock());
                        Connected();
                        _recovery.Complete();
                    }
                    catch (Exception e)
                    {
                        RaiseClosed("Не удалось начать сетевую партию: " + e.Message);
                        break;
                    }
                    RaiseStarted();
                    break;
                case NetMessage.Seats:
                    if (InGame) ApplyRoster(message);
                    break;
                case NetMessage.Commands:
                    Apply(message);
                    break;
                case NetMessage.Sync:
                    if (!InGame || Game == null) break;
                    if (!string.IsNullOrEmpty(message.matchId) && message.matchId != MatchId) break;
                    if (_liveReceipts)
                    {
                        if (AwaitingHost && (message.matchId != MatchId || message.syncId != _syncId)) break;
                        if (!AwaitingHost && !string.IsNullOrEmpty(message.syncId)) break;
                    }
                    // A delayed snapshot must never roll back commands already accepted locally.
                    int beforeSync = Game.History.Count;
                    if (message.commands == null)
                    {
                        RequestSync();
                        break;
                    }
                    if (message.commands.Length < beforeSync) break;
                    if (message.start == null || message.start.seed != Game.Seed ||
                        message.start.players == null || !message.start.players.SequenceEqual(Game.StartInfo.players) ||
                        !MatchesOverlap(0, message.commands, Game.History.Count))
                    {
                        RequestSync();
                        break;
                    }
                    try
                    {
                        if (message.start?.players == null || message.start.players.Length != Seats.Count ||
                            (message.seats != null && (message.seats.Length != Seats.Count ||
                             message.seats.Any(seat => seat == null))))
                            throw new InvalidOperationException("Некорректный состав партии.");
                        // A sync repairs history, never renegotiates the opening rules or characters.
                        // A second reply to a retry must not reset the board, clear
                        // the journal or show a second confirmation.
                        bool advanced = message.commands.Length > beforeSync;
                        if (!advanced && !AwaitingHost) break;
                        if (advanced) Game = BuildGame(Game.StartInfo, message.commands);
                        ApplyRoster(message);
                    }
                    catch (Exception e)
                    {
                        DisconnectedBy = DisconnectCause.InvalidHistory;
                        RaiseClosed("Не удалось восстановить партию: " + e.Message);
                        return;
                    }
                    FinishUpdate(beforeSync, true, message);
                    break;
            }
        }

        void ApplyRoster(NetMessage message)
        {
            // A delayed snapshot may still advance the board while carrying an
            // older roster. Never let it put a returning player back under AI.
            if (_rosterRevision > 0 && (message.matchId != MatchId ||
                message.rosterRevision <= _rosterRevision)) return;
            if (!ValidClientSeats(message.seats, LocalSeat) || message.seats.Length != Seats.Count) return;
            if (_rosterRevision > 0) _rosterRevision = message.rosterRevision;
            Seats = message.seats.ToList();
            RaiseSeatsChanged();
        }

        static bool ValidClientSeats(NetSeat[] seats, int index) =>
            seats != null && seats.Length <= MaxSeats && index > 0 && index < seats.Length &&
            seats.All(s => s != null) && !seats[index].isBot && seats[index].connected;

        bool MatchesOverlap(int from, GameCommand[] commands, int count)
        {
            for (int i = 0; i < count; i++)
                if (!GameRedo.SameCommand(Game.History[from + i], commands[i])) return false;
            return true;
        }

        void Apply(NetMessage message)
        {
            if (Game == null || _recovery.Synchronizing) return;
            if (!string.IsNullOrEmpty(message.matchId) && message.matchId != MatchId) return;
            int have = Game.History.Count;
            if (message.from < 0 || message.from > have || message.commands == null)
            {
                RequestSync();
                return;
            }
            // Duplicate/empty batches cannot acknowledge a pending move.
            int skip = have - message.from;
            if (!MatchesOverlap(message.from, message.commands, Math.Min(skip, message.commands.Length)))
            {
                RequestSync();
                return;
            }
            if (skip >= message.commands.Length) return;
            if (!ValidBatch(message.commands, skip))
            {
                RequestSync();
                return;
            }
            try
            {
                for (int i = skip; i < message.commands.Length; i++)
                {
                    int before = Game.History.Count;
                    if (!Game.Execute(message.commands[i]).Success || Game.History.Count != before + 1)
                    {
                        RequestSync();
                        return;
                    }
                }
            }
            catch (Exception)
            {
                RequestSync();
                return;
            }
            FinishUpdate(have, false, message);
        }

        protected override void SendGoodbye()
        {
            if (Transport.IsReady)
            {
                Send(Transport.HostId, new NetMessage { type = NetMessage.Bye });
                Transport.Poll();
            }
        }
    }
}
