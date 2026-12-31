using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;

namespace CityHighways.Presentation
{
    // A compact receipt, never a playable save. Only the host supplies a live
    // game. Do not copy hands, commands, names or the seat credential here.
    [Serializable]
    internal sealed class OnlineReturnCheckpoint
    {
        public int version, protocol, seat, turn, timer, count;
        public long saved;
        public string scope, destination, map, city, fingerprint;
        public string matchId;
        // A correlation id and length only. Neither can replay a move or reclaim a seat.
        public string pendingMoveId;
        public int pendingMoveCount;
        public float played;
        public bool coop, unconfirmed;
        const long Lifetime = 8 * TimeSpan.TicksPerHour;
        internal DateTime ExpiresUtc => new DateTime(saved + Lifetime, DateTimeKind.Utc);

        [Serializable]
        sealed class Prefix
        {
            public GameStartInfo start;
            public GameCommand[] commands;
        }

        static string Hash(string value)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }

        internal static string Scope(string owner, string account) =>
            Hash(GameIdentity.ReturnScope + "\n" + owner + "\n" + account);

        static string Fingerprint(Game game, int length) => Hash(JsonUtility.ToJson(new Prefix
        {
            start = game.StartInfo,
            commands = game.History.Take(length).ToArray()
        }));

        internal bool Matches(Game game) => game.IsCooperative == coop &&
            game.History.Count >= count && Fingerprint(game, count) == fingerprint;

        internal bool Fresh(long now) => saved > 0 && saved <= now && now - saved < Lifetime;

        static bool ValidRoute(string route)
        {
            if (string.IsNullOrEmpty(route) || route.Length > 140 || route.Trim() != route) return false;
            int split = route.IndexOf(':');
            if (split < 1) return false;
            string value = route.Substring(split + 1);
            if (value != value.Trim()) return false;
            switch (route.Substring(0, split))
            {
                case "lan": return MenuInvitation.TryValue(value, MenuInvitation.LanLimit, true, out _);
                case "ugs-id": return MenuInvitation.TryValue(value, 128, false, out _);
                case "ugs-code": return MenuInvitation.TryValue(value, MenuInvitation.RoomLimit, false, out _);
                case "steam": return ulong.TryParse(value, out var id) && id != 0 && value == id.ToString();
                default: return false;
            }
        }

        internal bool Valid(string expected, long now) =>
            ((version == 1 && string.IsNullOrEmpty(matchId)) || (version == 2 && NetCodec.ValidMatchId(matchId))) &&
            protocol == NetCodec.ProtocolVersion && scope == expected && Fresh(now) &&
            seat > 0 && seat < NetSession.MaxSeats && turn >= 0 && timer >= 0 && count >= 0 &&
            played >= 0 && !float.IsInfinity(played) && !string.IsNullOrWhiteSpace(map) && map.Length <= 256 &&
            !string.IsNullOrWhiteSpace(city) && city.Length <= 128 && !city.Any(char.IsControl) &&
            fingerprint?.Length == 44 && ValidRoute(destination);

        internal static OnlineReturnCheckpoint Create(OnlineMatchReturn.Route route, ClientSession client,
            float seconds, long now)
        {
            if (route == null || !CampaignStorage.ValidOwner(route.Owner) || client == null ||
                !client.InGame || client.HostEndedMatch || client.Game?.StartInfo == null ||
                client.Game.Phase == GamePhase.GameOver) return null;
            var game = client.Game;
            return new OnlineReturnCheckpoint
            {
                version = string.IsNullOrEmpty(client.MatchId) ? 1 : 2, matchId = client.MatchId,
                protocol = NetCodec.ProtocolVersion, saved = now,
                scope = Scope(route.Owner, route.Account), destination = route.Destination,
                seat = client.LocalSeat, turn = game.TurnNumber, timer = client.TurnSeconds,
                map = client.MapPath, city = client.Map.Name, coop = game.IsCooperative,
                count = game.History.Count, fingerprint = Fingerprint(game, game.History.Count),
                played = seconds, unconfirmed = client.HasUnconfirmedMove,
                pendingMoveId = client.PendingMoveId,
                pendingMoveCount = client.PendingMoveId == null ? 0 : client.PendingMoveCount
            };
        }
    }

    // Optional OS session storage. An unavailable store never interrupts play.
    internal sealed class OnlineReturnShelf
    {
        readonly IReturnCardStore _store;
        readonly ReconnectCredentialCache _keys;
        readonly Func<long> _now;
        OnlineMatchReturn.Route _active;
        ClientSession _client;
        bool _canStore;
        int _savedCount;
        DateTime? _expires;
        string _verifiedCard;
        internal bool Verified => _active != null && _expires.HasValue;
        // A successful card write alone does not guarantee that the stored
        // credential still belongs to this live seat.
        internal DateTime? VerifiedDeadline(PlayerProfile profile)
        {
            if (!Verified || profile == null) return null;
            if (!_active.Matches(profile, _active.Account) || _expires.Value.Ticks <= _now()) return null;
            var live = _keys.ActiveSeat(profile, _active.Owner, _active.Account, _active.Destination);
            if (live == null || live != _keys.SavedSeat(_active.Owner, _active.Account, _active.Destination)) return null;
            try
            {
                string scope = OnlineReturnCheckpoint.Scope(_active.Owner, _active.Account);
                return _store.ReadCard(scope) == _verifiedCard ? _expires : null;
            }
            catch (Exception) { return null; }
        }
        bool _pending;
        string _pendingMoveId;
        double _next;

        internal OnlineReturnShelf(IReturnCardStore store, ReconnectCredentialCache keys, Func<long> now = null)
        {
            _store = store;
            _keys = keys;
            _now = now ?? (() => DateTime.UtcNow.Ticks);
        }

        internal OnlineMatchReturn Load(PlayerProfile profile, string account) =>
            Read(profile, account, null, out _);

        internal string ResumeSeat(PlayerProfile profile, string account, OnlineMatchReturn offer)
        {
            if (offer == null || !offer.Target.Matches(profile, account)) return null;
            Read(profile, account, offer, out string key);
            return key;
        }

        OnlineMatchReturn Read(PlayerProfile profile, string account, OnlineMatchReturn expected, out string key)
        {
            key = null;
            if (_store == null || profile == null || profile.needsNickname || profile.cloudBanned) return null;
            try
            {
                string owner = CampaignStorage.Owner(profile);
                if (!CampaignStorage.ValidOwner(owner)) return null;
                string scope = OnlineReturnCheckpoint.Scope(owner, account);
                string json = _store.ReadCard(scope);
                if (string.IsNullOrEmpty(json) || json.Length > 2400) return null;
                var card = JsonUtility.FromJson<OnlineReturnCheckpoint>(json);
                if (card == null || !card.Valid(scope, _now()) ||
                    (expected != null && !expected.SameCard(card))) return null;
                key = _keys.SavedSeat(owner, account, card.destination);
                if (key == null) return null;
                var route = new OnlineMatchReturn.Route(profile, owner, account, card.destination);
                return new OnlineMatchReturn(route, card);
            }
            catch (Exception) { return null; }
        }

        internal void Remove(string owner, string account)
        {
            if (_store == null || !CampaignStorage.ValidOwner(owner)) return;
            try { _store.RemoveCard(OnlineReturnCheckpoint.Scope(owner, account)); }
            catch (Exception) { }
        }

        internal void Begin(OnlineMatchReturn.Route route, ClientSession client, float seconds, double realtime,
            bool seatStored = true)
        {
            _client = client;
            _active = route;
            _expires = null;
            _verifiedCard = null;
            _canStore = false;
            if (_store == null || route == null || client == null) return;
            Remove(route.Owner, route.Account);
            if (!seatStored || _keys.SavedSeat(route.Owner, route.Account, route.Destination) == null) return;
            _canStore = true;
            Update(client, seconds, realtime, true);
        }

        internal void Update(ClientSession client, float seconds, double realtime, bool force = false)
        {
            if (_active == null || client != _client || client?.Game == null) return;
            if (client.Game.Phase == GamePhase.GameOver || client.HostEndedMatch)
            {
                End(false);
                return;
            }
            if (!_canStore) return;
            // A missing write must be retried even if nobody moved. Throttle retries
            // just like ordinary changes and never treat a previous room as saved.
            // A disconnect or application quit flushes the latest confirmed prefix immediately.
            if (!force && (realtime < _next || (Verified && client.Game.History.Count == _savedCount &&
                client.HasUnconfirmedMove == _pending && client.PendingMoveId == _pendingMoveId))) return;
            _next = realtime + 30;
            _expires = null;
            _verifiedCard = null;
            try
            {
                var card = OnlineReturnCheckpoint.Create(_active, client, seconds, _now());
                if (card == null || !card.Valid(card.scope, card.saved)) return;
                string json = JsonUtility.ToJson(card);
                _store.WriteCard(card.scope, json);
                // The optional platform store may silently reject a write.
                if (_store.ReadCard(card.scope) != json ||
                    _keys.SavedSeat(_active.Owner, _active.Account, _active.Destination) == null) return;
                _verifiedCard = json;
                _expires = card.ExpiresUtc;
                _savedCount = card.count;
                _pending = card.unconfirmed;
                _pendingMoveId = card.pendingMoveId;
            }
            catch (Exception) { }
        }

        // Only a live guest whose original identity is still available can
        // hand the seat to the bot voluntarily. Never generate a replacement key.
        internal bool CanStepAway(ClientSession client, PlayerProfile profile, string account) =>
            client != null && ReferenceEquals(client, _client) && !client.IsClosed &&
            client.InGame && !client.HostEndedMatch && client.LocalSeat > 0 &&
            client.Game?.StartInfo != null && client.Game.Phase != GamePhase.GameOver &&
            _active != null && _active.Matches(profile, account) &&
            _keys.ActiveSeat(profile, _active.Owner, account, _active.Destination) != null;

        internal OnlineMatchReturn StepAway(ClientSession client, PlayerProfile profile, string account,
            float seconds, double realtime)
        {
            if (!CanStepAway(client, profile, account)) return null;
            Update(client, seconds, realtime, true);
            // The OS store can be unavailable or replaced during a game. In that
            // case keep the live offer, but do not advertise a restart option.
            var deadline = VerifiedDeadline(profile);
            var offer = OnlineMatchReturn.BeforeExit(_active, client, seconds, deadline);
            End(deadline.HasValue);
            return offer;
        }

        internal void End(bool keep)
        {
            if (!keep && _active != null) Remove(_active.Owner, _active.Account);
            _active = null;
            _client = null;
            _expires = null;
            _verifiedCard = null;
            _canStore = false;
        }
    }
}
