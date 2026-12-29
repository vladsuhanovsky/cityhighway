using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using GameView = CityHighways.Presentation.GameView;
using OnlineReturnCheckpoint = CityHighways.Presentation.OnlineReturnCheckpoint;
using OnlineReturnShelf = CityHighways.Presentation.OnlineReturnShelf;
using OnlineMatchReturn = CityHighways.Presentation.OnlineMatchReturn;
using Profile = CityHighways.Presentation.PlayerProfile;
using PlayerLook = CityHighways.Presentation.PlayerLook;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    /// <summary>
    /// Сетевая партия через «сеть в памяти»: лобби, старт, ходы хоста, клиента и бота, отключение игрока.
    /// Главное условие — у хоста и клиентов после каждой рассылки одна и та же партия.
    /// </summary>
    public class NetSessionTests
    {
        static CityMap LoadSmall(string path) => TestCities.Small();

        [Test]
        public void RejoinJournalTranslatesTheOriginalGapAfterLaterTurns()
        {
            string language = Presentation.LocalizationService.Language;
            try
            {
                var game = new Game(TestCities.Small(), new[] { "Alice", "Bob" }, new GameConfig(), 9);
                var offer = new OnlineMatchReturn(null, new OnlineReturnCheckpoint
                {
                    seat = 1, turn = 0, count = 0, unconfirmed = true, destination = "lan:private"
                });
                var receipt = ClientSession.MoveConfirmation.Confirmed;
                var empty = offer.JournalCaptions(game, receipt);
                Assert.IsTrue(SelectStartingContracts(game, 0).Success);
                var captions = offer.JournalCaptions(game, receipt);
                Assert.IsTrue(SelectStartingContracts(game, 1).Success);
                Assert.AreEqual(2, game.History.Count);
                foreach (string code in new[] { "ru", "en", "ru" })
                {
                    Presentation.LocalizationService.SetLanguage(code, savePreference: false);
                    bool ru = code == "ru";
                    StringAssert.Contains(ru ? "Новых действий нет" : "No new actions", empty.Single()());
                    StringAssert.Contains(ru ? "Новых действий 1" : "New actions 1", captions[0]());
                    StringAssert.Contains(ru ? "принял" : "accepted", captions[0]());
                    StringAssert.Contains(ru ? "Действий 0" : "Actions 0", captions[1]());
                    StringAssert.DoesNotContain("private", captions[0]());
                }
            }
            finally { Presentation.LocalizationService.SetLanguage(language, savePreference: false); }
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void SeatTotalsCompareOnlyTheSameSeatAndNeverFollowLaterTurns(string language)
        {
            string original = Presentation.LocalizationService.Language;
            try
            {
                var game = new Game(TestCities.Small(), new[] { "Alice", "Bob" }, new GameConfig(), 9);
                var before = OnlineMatchReturn.SeatTotals.Read(game, 1);
                Assert.IsTrue(SelectStartingContracts(game, 0).Success);
                Assert.IsTrue(SelectStartingContracts(game, 1).Success);
                int kept = game.Players[1].Contracts.Count;
                Assert.Greater(kept, 0);
                Assert.IsNull(OnlineMatchReturn.SeatTotals.Caption(before, game, -1));
                Assert.IsNull(OnlineMatchReturn.SeatTotals.Caption(before, game, 2));
                var caption = OnlineMatchReturn.SeatTotals.Caption(before, game, 1);
                var restart = OnlineMatchReturn.SeatTotals.Caption(null, game, 1);
                var other = OnlineMatchReturn.SeatTotals.Caption(before, game, 0);
                int hand = game.Players[1].HandSize;
                Presentation.LocalizationService.SetLanguage(language, savePreference: false);
                string text = caption();
                StringAssert.Contains(language == "ru" ? $"Контракты 0 → {kept}" : $"Contracts 0 → {kept}", text);
                StringAssert.Contains(language == "ru" ? $"Ресурсы {hand}" : $"Resources {hand}", text);
                StringAssert.DoesNotContain("Bob", text);
                StringAssert.DoesNotContain("→", restart());
                StringAssert.DoesNotContain("→", other());
                Assert.IsTrue(game.DrawCardFromDeck().Success);
                Presentation.LocalizationService.SetLanguage(language == "ru" ? "en" : "ru", savePreference: false);
                Assert.AreNotEqual(text, caption());
                Presentation.LocalizationService.SetLanguage(language, savePreference: false);
                Assert.AreEqual(text, caption());
            }
            finally { Presentation.LocalizationService.SetLanguage(original, savePreference: false); }
        }

        static void Pump(IEnumerable<NetSession> sessions, int rounds = 3)
        {
            for (int i = 0; i < rounds; i++)
                foreach (var s in sessions) s.Poll();
        }

        static string Json(Game game) => JsonUtility.ToJson(game.CreateSave());

        static GameStartInfo Start(HostSession host, int seed) => new GameStartInfo
        {
            players = host.Seats.Select(s => s.name).ToArray(),
            characters = new int[host.Seats.Count],
            seed = seed,
            config = new GameConfig()
        };

        [Test]
        public void Lobby_JoinAddBotAndStart_GivesEveryoneTheSameGame()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Хост");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Клиент");
            var all = new NetSession[] { host, client };
            Pump(all);

            Assert.AreEqual(2, host.Seats.Count);
            Assert.AreEqual(2, client.Seats.Count, "Клиент получил состав лобби");
            Assert.AreEqual(1, client.LocalSeat);

            host.AddBot(0);
            Pump(all);
            Assert.AreEqual(3, client.Seats.Count);
            Assert.IsTrue(client.Seats[2].isBot);

            host.StartGame(Start(host, 11), "small", 90);
            Pump(all);
            Assert.IsTrue(client.InGame);
            Assert.AreEqual(90, client.TurnSeconds);
            Assert.AreEqual(Json(host.Game), Json(client.Game));
        }

        /// <summary>Вся партия: место 0 — хост, место 1 — клиент, место 2 — бот хоста. Состояния совпадают на каждом шаге.</summary>
        [Test]
        public void FullGame_HostClientAndBot_StayInSync()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Хост");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Клиент");
            var all = new NetSession[] { host, client };
            Pump(all);
            host.AddBot(0);
            Pump(all);
            host.StartGame(Start(host, 5), "small", 0);
            Pump(all);

            var bots = Enumerable.Range(0, 3).Select(i => (IBot)new SmartBot(100 + i)).ToArray();
            int steps = 0;
            while (host.Game.Phase != GamePhase.GameOver)
            {
                Assert.Less(++steps, 20000, "Партия не закончилась");
                int acting = host.Game.ActingPlayerIndex;
                if (acting == client.LocalSeat)
                {
                    // Клиент ходит только по своей (уже догнавшей хоста) партии.
                    if (!client.AwaitingHost && client.Game.History.Count == host.Game.History.Count)
                    {
                        var result = client.Perform(g => bots[acting].Act(g));
                        Assert.IsTrue(result.Success, result.Error);
                    }
                }
                else
                {
                    var result = host.Perform(g => bots[acting].Act(g));
                    Assert.IsTrue(result.Success, result.Error);
                }
                Pump(all);
                if (client.Game.History.Count == host.Game.History.Count && steps % 25 == 0)
                    Assert.AreEqual(Json(host.Game), Json(client.Game), $"Расхождение на шаге {steps}");
            }
            Pump(all, 5);
            Assert.AreEqual(host.Game.History.Count, client.Game.History.Count);
            Assert.AreEqual(Json(host.Game), Json(client.Game));
            Assert.AreEqual(GamePhase.GameOver, client.Game.Phase);
        }

        [Test]
        public void ClientMove_OutOfTurn_IsNotSent_AndHostRejectsForeignCommands()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Хост");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Клиент");
            var all = new NetSession[] { host, client };
            Pump(all);
            host.StartGame(Start(host, 3), "small", 0);
            Pump(all);

            // Стартовые контракты: сначала выбирает хост (место 0). Клиент сейчас не может ходить.
            Assert.AreEqual(0, host.Game.ActingPlayerIndex);
            var copyAttempt = client.Perform(g => g.DrawCardFromDeck());
            Assert.IsFalse(copyAttempt.Success);
            Assert.IsFalse(client.AwaitingHost, "Неудачное действие хосту не отправляется");

            // Подделка: клиент шлёт команду за хоста — хост не принимает, партия не меняется.
            int before = host.Game.History.Count;
            var forged = new NetMessage
            {
                type = NetMessage.Submit,
                from = before,
                commands = new[] { GameCommand.KeepInitialContracts(0, host.Game.Players[0].PendingContracts.Take(2).Select(c => c.Id)) }
            };
            client.Transport.Send(client.Transport.HostId, NetCodec.Encode(forged));
            string notice = null;
            client.Notice += text => notice = text;
            Pump(all);
            Assert.AreEqual(before, host.Game.History.Count);
            Assert.IsNotNull(notice, "Клиент узнал, что ход отклонён");
        }

        sealed class SessionStore : IReconnectStore, IReturnCardStore
        {
            public string Card, Scope, Key, KeyTarget;
            public int Writes;
            public bool Unavailable;
            public string Read(string target) => KeyTarget == target ? Key : null;
            public void Write(string target, string key) { KeyTarget = target; Key = key; }
            public string ReadCard(string target)
            {
                if (Unavailable) throw new InvalidOperationException();
                return Scope == target ? Card : null;
            }
            public void WriteCard(string target, string value)
            {
                if (Unavailable) throw new InvalidOperationException();
                Scope = target;
                Card = value;
                Writes++;
            }
            public void RemoveCard(string target)
            {
                if (Unavailable) throw new InvalidOperationException();
                if (target == Scope) Card = null;
            }
        }

        [TestCase("ru")]
        [TestCase("en")]
        public void StoredReturnWindowUsesUtcAndExpiresAtTheExactBoundary(string language)
        {
            string original = Presentation.LocalizationService.Language;
            try
            {
                Presentation.LocalizationService.SetLanguage(language, savePreference: false);
                var now = new DateTime(2030, 3, 31, 0, 55, 0, DateTimeKind.Utc);
                var checkpoint = new OnlineReturnCheckpoint { saved = now.Ticks };
                var offer = new OnlineMatchReturn(null, checkpoint);
                string text = offer.WindowText(now, out bool expired, out bool urgent);
                StringAssert.Contains(language == "ru" ? "8 ч 00 мин" : "8 h 00 min", text);
                Assert.IsFalse(urgent || expired);
                Assert.AreEqual(now.AddHours(8), checkpoint.ExpiresUtc);
                offer.WindowText(now.AddMinutes(465).AddTicks(-1), out expired, out urgent);
                Assert.IsFalse(urgent || expired);
                text = offer.WindowText(now.AddMinutes(465), out expired, out urgent);
                Assert.IsTrue(urgent && !expired);
                StringAssert.Contains("15", text);
                text = offer.WindowText(now.AddHours(8).AddTicks(-1), out expired, out urgent);
                StringAssert.Contains(language == "ru" ? "1 мин" : "1 min", text);
                Assert.IsTrue(urgent && !expired);
                text = offer.WindowText(now.AddHours(8), out expired, out urgent);
                Assert.IsTrue(expired);
                StringAssert.Contains(language == "ru" ? "истёк" : "expired", text);
                offer.WindowText(now.AddSeconds(-1), out expired, out urgent);
                Assert.IsTrue(expired);
            }
            finally { Presentation.LocalizationService.SetLanguage(original, savePreference: false); }
        }

        [TestCase(null, "Host")]
        [TestCase("lan:server:27777", "SameRoom")]
        [TestCase("lan:another", "OtherRoom")]
        [TestCase("steam:42", "OtherRoom")]
        public void RoomChoiceDistinguishesHostingFromTheOriginalInvitation(string destination, string expected)
        {
            var route = new OnlineMatchReturn.Route(new Profile(), "owner", "", "lan:server:27777");
            var offer = new OnlineMatchReturn(route, new OnlineReturnCheckpoint());
            Assert.AreEqual(expected, offer.RoomIntent(destination).ToString());
        }

        [TestCase("lan:127.0.0.1:27777", false, false)]
        [TestCase("lan:127.0.0.1:27777", true, true)]
        [TestCase("steam:123456", true, false)]
        [TestCase("ugs-id:abc-123", false, true)]
        [TestCase("ugs-code:ABCD", true, true)]
        public void GuestCanStepAwayAndReclaimOnlyTheOriginalGame(string destination, bool persistent, bool cooperative)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            var route = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "A", destination);
            var store = new SessionStore();
            var keys = new ReconnectCredentialCache(persistent ? store : null);
            var shelf = new OnlineReturnShelf(persistent ? store : null, keys);
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string key = ReconnectCredentialCache.NewKey();
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var both = new NetSession[] { host, guest };
            Pump(both);
            Assert.IsFalse(shelf.CanStepAway(guest, profile, "A"));
            var start = Start(host, 9);
            start.config.Cooperative = cooperative;
            host.StartGame(start, "small", 60);
            Pump(both);
            bool saved = keys.CommitStarted(profile, route.Owner, "A", destination, key);
            Assert.AreEqual(persistent, saved);
            shelf.Begin(route, guest, 2, 0, saved);
            Assert.IsTrue(shelf.CanStepAway(guest, profile, "A"));
            Assert.IsNull(shelf.StepAway(guest, profile, "B", 3, 1));
            Assert.IsNull(shelf.StepAway(guest, new Profile { campaignId = profile.campaignId }, "A", 3, 1));
            Assert.IsFalse(guest.IsClosed);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(both);

            // The guest exits while the host's reply is still in flight.
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            host.Poll();
            Assert.IsTrue(guest.HasUnconfirmedMove);
            var offer = shelf.StepAway(guest, profile, "A", 17, 2);
            Assert.NotNull(offer);
            Assert.IsTrue(offer.SteppedAway);
            Assert.IsTrue(offer.Unconfirmed);
            Assert.AreEqual(!persistent, offer.SessionOnly);
            Assert.AreEqual(persistent, offer.RestartUntil.HasValue);
            if (persistent)
            {
                var end = offer.RestartUntil.Value;
                Assert.AreEqual(DateTimeKind.Utc, end.Kind);
                offer.WindowText(end.AddMinutes(-60), out bool expired, out bool urgent);
                Assert.IsFalse(expired || urgent);
                offer.WindowText(end, out expired, out urgent);
                Assert.IsTrue(urgent && !expired, "The active client still has the seat in memory");
            }
            Assert.AreEqual(17, offer.Played);
            Assert.IsTrue(offer.Before.HasValue);
            Assert.IsNull(shelf.StepAway(guest, profile, "A", 18, 3));
            shelf.End(false); // ShowMenu closes the detached session
            guest.Dispose();
            host.Poll();
            Assert.IsTrue(host.Seats[1].isBot);
            Assert.AreEqual(2, host.Game.History.Count);
            var bot = new SmartBot(123);
            Assert.IsTrue(host.Perform(g => bot.Act(g)).Success);
            Assert.Greater(host.Game.History.Count, 2);

            string resumeKey = keys.ActiveSeat(profile, route.Owner, "A", destination);
            if (persistent)
            {
                StringAssert.DoesNotContain(key, store.Card);
                var afterRestart = new OnlineReturnShelf(store, new ReconnectCredentialCache(store));
                offer = afterRestart.Load(profile, "A");
                Assert.IsTrue(offer.Restored);
                Assert.AreEqual(17, offer.Played);
                Assert.IsFalse(offer.Before.HasValue);
                resumeKey = afterRestart.ResumeSeat(profile, "A", offer);
            }
            else Assert.IsNull(shelf.Load(profile, "A"));
            Assert.AreEqual(key, resumeKey);
            using var back = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: resumeKey,
                returnMatchId: offer.MatchId, returnSeat: offer.Seat);
            Pump(new NetSession[] { host, back }, 6);
            Assert.IsTrue(offer.Continues(back));
            Assert.IsFalse(host.Seats[1].isBot);
            Assert.AreEqual(ClientSession.MoveConfirmation.Confirmed, offer.Confirmation(back));
            Assert.AreEqual(Json(host.Game), Json(back.Game));
        }

        [TestCase("missing")]
        [TestCase("replaced")]
        [TestCase("unavailable")]
        [TestCase("closed")]
        [TestCase("banned")]
        public void StepAwayHandlesLateStorageAndIdentityChanges(string change)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            var route = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "", "lan:test");
            var store = new SessionStore();
            var keys = new ReconnectCredentialCache(store);
            var shelf = new OnlineReturnShelf(store, keys);
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string key = ReconnectCredentialCache.NewKey();
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var both = new NetSession[] { host, guest };
            Pump(both);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(both);
            shelf.Begin(route, guest, 1, 0, keys.CommitStarted(profile, route.Owner, "", route.Destination, key));
            Assert.IsTrue(shelf.Verified);
            Assert.IsNotNull(shelf.VerifiedDeadline(profile));
            string original = store.Card;
            store.Card = "{}";
            Assert.IsNull(shelf.VerifiedDeadline(profile));
            store.Card = original;
            if (change == "closed") guest.Dispose();
            if (change == "banned") profile.cloudBanned = true;
            if (change == "missing") store.Key = null;
            if (change == "replaced") store.Key = ReconnectCredentialCache.NewKey();
            if (change == "unavailable") store.Unavailable = true;
            if (change == "missing" || change == "replaced" || change == "unavailable")
                Assert.IsNull(shelf.VerifiedDeadline(profile));
            var offer = shelf.StepAway(guest, profile, "", 3, 2);
            if (change == "closed" || change == "banned")
            {
                Assert.IsNull(offer);
                shelf.End(false);
                Assert.IsNull(store.Card);
                return;
            }
            Assert.IsTrue(offer.SessionOnly);
            Assert.IsNull(offer.RestartUntil);
            Assert.AreEqual(key, keys.ActiveSeat(profile, route.Owner, "", route.Destination));
            if (!store.Unavailable) Assert.IsNull(store.Card);
        }

        [TestCase("lan:127.0.0.1:27777")]
        [TestCase("steam:123456")]
        [TestCase("ugs-id:abc-123")]
        [TestCase("ugs-code:ABCD")]
        public void RestartReclaimsOnlyTheOriginalSeatAndChecksConfirmedHistory(string destination)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            string owner = "local:" + profile.campaignId;
            var route = new OnlineMatchReturn.Route(profile, owner, "A", destination);
            var store = new SessionStore();
            var keys = new ReconnectCredentialCache(store);
            string key = keys.For(profile, "A", destination, owner);
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "OriginalHost");
            using var client = new ClientSession(hub.Connect(), LoadSmall, "OriginalGuest", reconnectKey: key);
            var both = new NetSession[] { host, client };
            Pump(both);
            host.StartGame(Start(host, 9), "small", 60);
            Pump(both);
            keys.Remember(owner, "A", destination, key);
            var shelf = new OnlineReturnShelf(store, keys);
            shelf.Begin(route, client, 5, 0);
            Assert.AreEqual(1, store.Writes);
            var bots = new[] { new SmartBot(1), new SmartBot(2) };
            void Move() => Assert.IsTrue(host.Perform(g => bots[g.ActingPlayerIndex].Act(g)).Success);
            Move();
            Pump(both);
            shelf.Update(client, 12, 10);
            Assert.AreEqual(1, store.Writes);
            shelf.Update(client, 37, 32);
            Assert.AreEqual(2, store.Writes);
            shelf.Update(client, 67, 62);
            Assert.AreEqual(2, store.Writes);
            client.Dispose();
            shelf.Update(client, 70, 65, true);
            shelf.End(true);
            Assert.AreEqual(3, store.Writes);
            StringAssert.DoesNotContain(key, store.Card);
            StringAssert.DoesNotContain("OriginalGuest", store.Card);
            StringAssert.DoesNotContain("OriginalHost", store.Card);
            StringAssert.DoesNotContain(destination, store.Scope);
            StringAssert.DoesNotContain(owner, store.Card);

            // New app objects, same OS session. The host kept playing.
            Pump(new NetSession[] { host });
            Move();
            Move();
            var next = new Profile { campaignId = profile.campaignId, name = "Renamed" };
            var fresh = new ReconnectCredentialCache(store);
            var restarted = new OnlineReturnShelf(store, fresh);
            Assert.IsNull(restarted.Load(next, "B"));
            Assert.IsNull(restarted.Load(new Profile { campaignId = Guid.NewGuid().ToString("N") }, "A"));
            var offer = restarted.Load(next, "A");
            Assert.NotNull(offer);
            Assert.IsTrue(offer.Restored);
            Assert.AreEqual(70, offer.Played);
            Assert.AreEqual(destination, offer.Target.Destination);
            Assert.IsNull(restarted.ResumeSeat(profile, "A", offer));
            Assert.IsNull(restarted.ResumeSeat(next, "B", offer));
            store.Key = null;
            Assert.IsNull(restarted.ResumeSeat(next, "A", offer));
            store.Key = key;
            string original = store.Card;
            var changed = JsonUtility.FromJson<OnlineReturnCheckpoint>(original);
            changed.saved--;
            store.Card = JsonUtility.ToJson(changed);
            Assert.IsNull(restarted.ResumeSeat(next, "A", offer));
            store.Card = original;
            Assert.AreEqual(key, restarted.ResumeSeat(next, "A", offer));
            using var back = new ClientSession(hub.Connect(), LoadSmall, "Renamed",
                reconnectKey: restarted.ResumeSeat(next, "A", offer), returnMatchId: offer.MatchId, returnSeat: offer.Seat);
            Pump(new NetSession[] { host, back });
            Assert.IsTrue(offer.Continues(back));
            StringAssert.Contains("2", offer.Journal(back.Game)[0]);
            string kind = back.Game.History[0].kind;
            back.Game.History[0].kind = "changed";
            Assert.IsFalse(offer.Continues(back));
            back.Game.History[0].kind = kind;
            back.Game.StartInfo.seed++;
            Assert.IsFalse(offer.Continues(back));
            restarted.Remove(owner, "A");
            Assert.IsNull(restarted.Load(next, "A"));
            Assert.AreEqual(key, store.Key);
        }

        [TestCase("expired")]
        [TestCase("future")]
        [TestCase("version")]
        [TestCase("protocol")]
        [TestCase("scope")]
        [TestCase("key")]
        [TestCase("storage")]
        [TestCase("bad-route")]
        [TestCase("seat")]
        [TestCase("banned")]
        [TestCase("nickname")]
        [TestCase("damaged")]
        [TestCase("explicit-leave")]
        [TestCase("host-ended")]
        public void InvalidOrRetiredCardsCannotBeReopened(string reason)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            string owner = "local:" + profile.campaignId;
            var route = new OnlineMatchReturn.Route(profile, owner, "", "lan:test");
            var store = new SessionStore();
            var keys = new ReconnectCredentialCache(store);
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var client = new ClientSession(hub.Connect(), LoadSmall, "Guest");
            var both = new NetSession[] { host, client };
            Pump(both);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(both);
            long now = DateTime.UtcNow.Ticks;
            var shelf = new OnlineReturnShelf(store, keys, () => now);
            shelf.Begin(route, client, 2, 0);
            Assert.IsNull(store.Card);
            keys.Remember(owner, "", route.Destination, ReconnectCredentialCache.NewKey());
            shelf.Begin(route, client, 2, 0);
            Assert.NotNull(shelf.Load(profile, ""));
            var card = JsonUtility.FromJson<OnlineReturnCheckpoint>(store.Card);
            switch (reason)
            {
                case "expired": now += 8 * TimeSpan.TicksPerHour; break;
                case "future": now--; break;
                case "key": store.Key = null; break;
                case "storage":
                    store.Unavailable = true;
                    shelf.Update(client, 5, 5, true);
                    shelf.End(false);
                    break;
                case "banned": profile.cloudBanned = true; break;
                case "nickname": profile.needsNickname = true; break;
                case "damaged": store.Card = "{"; break;
                case "explicit-leave": shelf.End(false); break;
                case "host-ended":
                    host.Dispose();
                    client.Poll();
                    Assert.IsTrue(client.HostEndedMatch);
                    Assert.IsNull(OnlineMatchReturn.Capture(route, client, 3));
                    shelf.Update(client, 3, 3, true);
                    break;
                default:
                    if (reason == "version") card.version++;
                    if (reason == "protocol") card.protocol++;
                    if (reason == "scope") card.scope = "other";
                    if (reason == "seat") card.seat = 0;
                    if (reason == "bad-route")
                    {
                        card.destination = "lan:addr:99999";
                        keys.Remember(owner, "", card.destination, ReconnectCredentialCache.NewKey());
                    }
                    store.Card = JsonUtility.ToJson(card);
                    break;
            }
            Assert.IsNull(shelf.Load(profile, ""));
        }

        [Test]
        public void ReturnRouteRequiresOriginalProfileAndAccountEvenAfterRename()
        {
            var profile = new Profile { name = "Player", campaignId = "0123456789abcdef0123456789abcdef" };
            var route = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "A", "ugs-code:ABCD");
            Assert.IsFalse(route.Matches(new Profile { name = profile.name, campaignId = profile.campaignId }, "A"));
            profile.name = "Renamed";
            Assert.IsTrue(route.Matches(profile, "A"));
            Assert.IsFalse(route.Matches(profile, "B"));
            profile.cloudBanned = true;
            Assert.IsFalse(route.Matches(profile, "A"));
            profile.cloudBanned = false;
            profile.needsNickname = true;
            Assert.IsFalse(route.Matches(profile, "A"));
            profile.needsNickname = false;
            profile.campaignId = Guid.NewGuid().ToString("N");
            Assert.IsFalse(route.Matches(profile, "A"));
        }

        [TestCase("map")]
        [TestCase("timer")]
        [TestCase("seed")]
        [TestCase("history")]
        [TestCase("short")]
        [TestCase("lobby")]
        [TestCase("same")]
        public void ReturnChecksStartAndEveryConfirmedAction(string difference)
        {
            var route = new OnlineMatchReturn.Route(new Profile(), null, "", "lan:test");
            ClientSession Table(bool replacement)
            {
                var hub = new LoopbackHub();
                var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
                var client = new ClientSession(hub.Connect(), LoadSmall, "Player");
                var sessions = new NetSession[] { host, client };
                Pump(sessions);
                if (replacement && difference == "lobby") return client;
                host.StartGame(Start(host, replacement && difference == "seed" ? 11 : 9),
                    replacement && difference == "map" ? "another" : "small",
                    replacement && difference == "timer" ? 60 : 0);
                Pump(sessions);
                var bots = new[] { new SmartBot(1), new SmartBot(2) };
                int actions = replacement && difference == "short" ? 1 : 4;
                for (int i = 0; i < actions; i++)
                    Assert.IsTrue(host.Perform(g => bots[g.ActingPlayerIndex].Act(g)).Success);
                Pump(sessions);
                Assert.IsTrue(client.InGame);
                if (replacement) return client;
                // Replay the original start as it arrived from a legacy v11 host.
                // This exercises every fallback check without a match id masking it.
                var old = new LoopbackHub();
                var raw = old.CreateHost();
                var legacy = new ClientSession(old.Connect(), LoadSmall, "Player");
                legacy.Poll();
                raw.Send(legacy.Transport.LocalId, NetCodec.Encode(new NetMessage
                {
                    type = NetMessage.Start, seat = 1, start = host.Game.StartInfo,
                    commands = host.Game.History.ToArray(), seats = host.Seats.ToArray(),
                    map = host.MapPath, turnSeconds = host.TurnSeconds
                }));
                legacy.Poll();
                Assert.IsTrue(legacy.InGame);
                Assert.IsEmpty(legacy.MatchId);
                client.Dispose();
                host.Dispose();
                return legacy;
            }
            var previous = Table(false);
            Assert.IsNull(OnlineMatchReturn.Capture(route, previous, 0));
            previous.Dispose();
            var offer = OnlineMatchReturn.Capture(route, previous, 22);
            Assert.NotNull(offer);
            var candidate = Table(true);
            if (difference == "history") candidate.Game.History[0].kind = "changed";
            Assert.AreEqual(difference == "same", offer.Continues(candidate));
            if (difference == "same") Assert.AreEqual(1, offer.Journal(candidate.Game).Length);
            candidate.Dispose();
            Assert.IsFalse(offer.Continues(candidate));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReusedAddressCannotReceiveHelloOrClaimOriginalIdentity(bool alreadyPlaying)
        {
            string key = ReconnectCredentialCache.NewKey();
            var original = new LoopbackHub();
            using var host = new HostSession(original.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(original.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            guest.Dispose();
            var route = new OnlineMatchReturn.Route(new Profile(), null, "", "lan:test");
            var offer = OnlineMatchReturn.Capture(route, guest, 5);
            Assert.IsTrue(NetCodec.ValidMatchId(offer.MatchId));

            var next = new LoopbackHub();
            using var replacement = new HostSession(next.CreateHost(), LoadSmall, "Host");
            using var twin = new ClientSession(next.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var table = new NetSession[] { replacement, twin };
            Pump(table);
            if (alreadyPlaying)
            {
                replacement.StartGame(Start(replacement, 9), "small", 0);
                Pump(table);
                Assert.AreEqual(Json(host.Game), Json(replacement.Game));
                Assert.AreNotEqual(host.MatchId, replacement.MatchId);
                Assert.IsFalse(offer.Continues(twin));
            }
            twin.Dispose();
            replacement.Poll();
            int seats = replacement.Seats.Count;
            var packets = new List<NetMessage>();
            replacement.Transport.Received += (_, data) => packets.Add(NetCodec.Decode(data));
            using var back = new ClientSession(next.Connect(), LoadSmall, "Private name",
                reconnectKey: key, returnMatchId: offer.MatchId, returnSeat: offer.Seat)
                { Title = "Private title", Outfit = "Private look", ClubTag = "TAG" };
            Pump(new NetSession[] { replacement, back });
            Assert.IsTrue(back.IsClosed);
            Assert.AreEqual(ClientSession.DisconnectCause.WrongMatch, back.DisconnectedBy);
            Assert.AreEqual(seats, replacement.Seats.Count);
            if (alreadyPlaying) Assert.IsTrue(replacement.Seats[1].isBot);
            var probe = packets.Single();
            Assert.AreEqual(NetMessage.ReturnCheck, probe.type);
            foreach (var value in new[] { probe.reconnectKey, probe.matchId, probe.name, probe.outfit, probe.title, probe.clubTag })
                Assert.IsTrue(string.IsNullOrEmpty(value));
        }

        [TestCase("lan:host", "lan:HOST:27777", true)]
        [TestCase("lan:host:027777", "lan:host", true)]
        [TestCase("lan:host:7777", "lan:host", false)]
        [TestCase("lan:localhost", "lan:127.0.0.1", false)]
        [TestCase("lan:a", "lan:ab", false)]
        [TestCase("ugs-code:abcD", "ugs-code:ABCD", true)]
        [TestCase("ugs-id:abcD", "ugs-id:ABCD", false)]
        [TestCase("ugs-id:ABCD", "ugs-code:ABCD", false)]
        [TestCase("steam:1234", "steam:1234", true)]
        [TestCase("steam:1234", "steam:12345", false)]
        [TestCase("steam:1234", null, false)]
        public void InvitationAliasesOfferChoiceWithoutChangingCredentialScope(string destination,
            string invitation, bool same)
        {
            var profile = new Profile();
            var route = new OnlineMatchReturn.Route(profile, "owner", "account", destination);
            Assert.AreEqual(same, route.SameDestination(invitation));
            Assert.AreEqual(destination, route.Destination);
        }

        [TestCase("lan:host")]
        [TestCase("ugs-code:room")]
        [TestCase("ugs-id:room-id")]
        [TestCase("steam:123456")]
        public void NewLobbyDoesNotTakeOldSeatUntilAnotherGameStarts(string destination)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            string owner = "local:" + profile.campaignId;
            var route = new OnlineMatchReturn.Route(profile, owner, "", destination);
            var store = new SessionStore();
            var cache = new ReconnectCredentialCache(store);
            var shelf = new OnlineReturnShelf(store, cache);
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string old = ReconnectCredentialCache.NewKey();
            using var first = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: old);
            var pair = new NetSession[] { host, first };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            shelf.Begin(route, first, 3, 0, cache.CommitStarted(profile, owner, "", destination, old));
            shelf.End(true);
            first.Dispose();
            host.Poll();
            var offer = shelf.Load(profile, "");
            Assert.NotNull(offer);
            string card = store.Card;

            // A plain invitation to the running game must not silently take over its bot.
            using var ordinary = new ClientSession(hub.Connect(), LoadSmall, "Guest",
                reconnectKey: ReconnectCredentialCache.NewKey());
            Pump(new NetSession[] { host, ordinary });
            Assert.IsTrue(ordinary.IsClosed);
            Assert.IsTrue(host.Seats[1].isBot);
            Assert.AreEqual(old, cache.ActiveSeat(profile, owner, "", destination));

            var next = new LoopbackHub();
            using var replacement = new HostSession(next.CreateHost(), LoadSmall, "Host");
            string fresh = ReconnectCredentialCache.NewKey();
            using var waiting = new ClientSession(next.Connect(), LoadSmall, "Guest", reconnectKey: fresh);
            var table = new NetSession[] { replacement, waiting };
            waiting.Started += () => shelf.Begin(route, waiting, 0, 0,
                cache.CommitStarted(profile, owner, "", destination, fresh));
            Pump(table);
            Assert.IsTrue(waiting.Joined);
            Assert.AreEqual(card, store.Card);
            Assert.AreEqual(old, shelf.ResumeSeat(profile, "", offer));
            Assert.AreEqual(old, cache.ActiveSeat(profile, owner, "", destination));

            replacement.StartGame(Start(replacement, 9), "small", 0);
            Pump(table);
            Assert.AreEqual(fresh, cache.ActiveSeat(profile, owner, "", destination));
            Assert.IsNull(shelf.ResumeSeat(profile, "", offer));
            var current = shelf.Load(profile, "");
            Assert.AreEqual(waiting.MatchId, current.MatchId);
            Assert.AreEqual(fresh, shelf.ResumeSeat(profile, "", current));
            StringAssert.DoesNotContain(old, store.Card);
            StringAssert.DoesNotContain(fresh, store.Card);

            // A failed key write cannot bind the remaining disk key to a new match.
            shelf.Begin(route, waiting, 0, 1, seatStored: false);
            shelf.Update(waiting, 4, 2, true);
            Assert.IsNull(store.Card);
            Assert.IsNull(shelf.Load(profile, ""));
        }

        [TestCase("seat")]
        [TestCase("occupied")]
        [TestCase("credential")]
        [TestCase("valid")]
        public void MatchIdentityCannotReplaceSeatChecks(string reason)
        {
            string key = ReconnectCredentialCache.NewKey();
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            if (reason != "occupied") guest.Dispose();
            host.Poll();
            int updates = 0;
            host.SeatsChanged += () => updates++;
            using var back = new ClientSession(hub.Connect(), LoadSmall, "New name",
                reconnectKey: reason == "credential" ? ReconnectCredentialCache.NewKey() : key,
                returnMatchId: host.MatchId, returnSeat: reason == "seat" ? 2 : 1)
                { Outfit = "New look" };
            Pump(new NetSession[] { host, back }, 5);
            Assert.AreEqual(reason == "valid", back.InGame);
            Assert.AreEqual(reason == "valid" ? 1 : 0, updates);
            if (reason == "valid")
            {
                Assert.AreEqual(host.MatchId, back.MatchId);
                Assert.AreEqual("New look", host.Seats[1].outfit);
            }
            else
            {
                Assert.AreEqual(ClientSession.DisconnectCause.SeatUnavailable, back.DisconnectedBy);
                Assert.AreNotEqual("New look", host.Seats[1].outfit);
                Assert.AreEqual(reason != "occupied", host.Seats[1].isBot);
            }
        }

        [TestCase("wrong-version")]
        [TestCase("lobby")]
        [TestCase("early-start")]
        [TestCase("wrong-seat")]
        [TestCase("changed-id")]
        [TestCase("missing-id")]
        [TestCase("timeout")]
        [TestCase("late")]
        public void ReturnHandshakeCannotFallBackOrRestartDeadline(string reason)
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var raw = hub.CreateHost();
            string expected = Guid.NewGuid().ToString("N");
            using var client = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now,
                ReconnectCredentialCache.NewKey(), expected, 1);
            var received = new List<NetMessage>();
            raw.Received += (_, bytes) => received.Add(NetCodec.Decode(bytes));
            void Reply(NetMessage message) => raw.Send(client.Transport.LocalId, NetCodec.Encode(message));
            client.Poll();
            raw.Poll();
            Assert.AreEqual(NetMessage.ReturnCheck, received.Single().type);
            Assert.IsTrue(client.CheckingMatch);
            var response = new NetMessage
            {
                type = NetMessage.ReturnInfo, matchId = expected, version = NetCodec.ProtocolVersion
            };
            now = ClientSession.HelloTimeoutSeconds - 1;
            if (reason == "wrong-version") response.version--;
            if (reason == "early-start") response.type = NetMessage.Start;
            if (reason == "lobby") response.type = NetMessage.Lobby;
            if (reason != "timeout") { Reply(response); Reply(response); }
            client.Poll();
            raw.Poll();
            bool hello = reason == "wrong-seat" || reason == "changed-id" || reason == "missing-id" || reason == "late";
            Assert.AreEqual(hello ? 1 : 0, received.Count(m => m.type == NetMessage.Hello));
            if (hello)
            {
                Assert.AreEqual(1, client.ConnectionSeconds);
                if (reason != "late") Reply(new NetMessage
                {
                    type = NetMessage.Start, seat = reason == "wrong-seat" ? 2 : 1,
                    matchId = reason == "missing-id" ? "" : reason == "changed-id" ? Guid.NewGuid().ToString("N") : expected
                });
            }
            now++;
            client.Poll();
            Assert.IsTrue(client.IsClosed);
            Assert.IsFalse(client.InGame);
            Assert.IsNull(client.Game);
            Assert.AreEqual(reason == "timeout", client.MatchCheckTimedOut);
            if (reason == "timeout" || reason == "late")
                Assert.AreEqual(NetSession.JoinStep.AssigningSeat, client.TimedOutAt);
            else Assert.AreEqual(ClientSession.DisconnectCause.WrongMatch, client.DisconnectedBy);
            Reply(response);
            client.Poll();
            raw.Poll();
            Assert.AreEqual(hello ? 2 : 1, received.Count);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ProfileChangeBeforeHelloStopsAllPlayerData(bool rejoin)
        {
            var hub = new LoopbackHub();
            using var raw = hub.CreateHost();
            string expected = Guid.NewGuid().ToString("N");
            bool active = rejoin;
            int checks = 0;
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest",
                reconnectKey: ReconnectCredentialCache.NewKey(), returnMatchId: rejoin ? expected : null,
                returnSeat: rejoin ? 1 : -1, canJoin: () => { checks++; return active; });
            var packets = new List<NetMessage>();
            raw.Received += (_, data) => packets.Add(NetCodec.Decode(data));
            guest.Poll();
            raw.Poll();
            if (rejoin)
            {
                Assert.IsTrue(guest.CheckingMatch);
                active = false;
                raw.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                {
                    type = NetMessage.ReturnInfo, matchId = expected, version = NetCodec.ProtocolVersion
                }));
                guest.Poll();
                raw.Poll();
            }
            Assert.IsTrue(guest.IsClosed);
            Assert.AreEqual(1, checks);
            Assert.AreEqual(rejoin ? 1 : 0, packets.Count);
            Assert.IsTrue(packets.All(message => message.type == NetMessage.ReturnCheck));
        }

        [Test]
        public void CheckpointRequiresItsOriginalMatchAndReadsLegacyCards()
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            string owner = "local:" + profile.campaignId;
            var route = new OnlineMatchReturn.Route(profile, owner, "", "lan:test");
            var hub = new LoopbackHub();
            string key = ReconnectCredentialCache.NewKey();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: key);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            var store = new SessionStore();
            var keys = new ReconnectCredentialCache(store);
            keys.Remember(owner, "", route.Destination, key);
            var shelf = new OnlineReturnShelf(store, keys);
            shelf.Begin(route, guest, 12, 0);
            var offer = shelf.Load(profile, "");
            Assert.AreEqual(host.MatchId, offer.MatchId);
            var card = JsonUtility.FromJson<OnlineReturnCheckpoint>(store.Card);
            Assert.AreEqual(2, card.version);
            foreach (string value in new[] { "", "bad", Guid.Empty.ToString("N"), " " + host.MatchId })
            {
                card.matchId = value;
                store.Card = JsonUtility.ToJson(card);
                Assert.IsNull(shelf.Load(profile, ""));
            }
            card.matchId = Guid.NewGuid().ToString("N");
            store.Card = JsonUtility.ToJson(card);
            Assert.IsNull(shelf.ResumeSeat(profile, "", offer));
            card.version = 1;
            store.Card = JsonUtility.ToJson(card);
            Assert.IsNull(shelf.Load(profile, ""));
            card.matchId = "";
            store.Card = JsonUtility.ToJson(card);
            var legacy = shelf.Load(profile, "");
            Assert.AreEqual("", legacy.MatchId);
            Assert.IsTrue(legacy.Continues(guest));
            Assert.AreEqual(key, shelf.ResumeSeat(profile, "", legacy));
            Assert.IsNull(shelf.ResumeSeat(profile, "", offer));
        }

        [Test]
        public void ClientDisconnect_InGame_SeatBecomesBot_AndCanReturn()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Хост");
            string key = ReconnectCredentialCache.NewKey();
            var client = new ClientSession(hub.Connect(), LoadSmall, "Клиент", reconnectKey: key);
            Pump(new NetSession[] { host, client });
            host.StartGame(Start(host, 9), "small", 0);
            Pump(new NetSession[] { host, client });

            client.Transport.Dispose(); // связь оборвалась без «до свидания»
            client.Dispose();
            var offer = OnlineMatchReturn.Capture(new OnlineMatchReturn.Route(new Profile(), null, "", "lan:test"), client, 74f);
            Pump(new NetSession[] { host });
            Assert.IsTrue(host.Seats[1].isBot);
            Assert.IsFalse(host.Seats[1].connected);

            // Хост доигрывает пару ходов, затем игрок возвращается с ключом места.
            var bots = new IBot[] { new SmartBot(1), new SmartBot(2) };
            for (int i = 0; i < 6; i++)
                Assert.IsTrue(host.Perform(g => bots[g.ActingPlayerIndex].Act(g)).Success);
            Pump(new NetSession[] { host });

            var back = new ClientSession(hub.Connect(), LoadSmall, "Новое имя", reconnectKey: key);
            Pump(new NetSession[] { host, back });
            Assert.IsTrue(back.InGame);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.IsFalse(host.Seats[1].isBot, "Место снова у человека");
            Assert.IsTrue(offer.Continues(back));
            var lines = offer.Journal(back.Game);
            Assert.AreEqual(2, lines.Length);
            StringAssert.Contains("6", lines[0]);
            foreach (string line in lines)
            {
                StringAssert.DoesNotContain(key, line);
                StringAssert.DoesNotContain("lan:test", line);
            }
            Assert.AreEqual(74f, offer.Played);
            Assert.AreEqual(1, offer.Seat);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
        }

        [Test]
        public void FreshClientReclaimsRunningGameWithStoredKey()
        {
            var store = new ReconnectCredentialCacheTests.Store();
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var cache = new ReconnectCredentialCache(store);
            string key = cache.For(new object(), "", "lan:host", "owner");
            var first = new ClientSession(hub.Connect(), LoadSmall, "Client", reconnectKey: key);
            first.Started += () => cache.Remember("owner", "", "lan:host", key);
            Pump(new NetSession[] { host, first });
            Assert.IsNull(store.Key);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(new NetSession[] { host, first });
            Assert.AreEqual(key, store.Key);
            first.Transport.Dispose();
            Pump(new NetSession[] { host });
            var fresh = new ReconnectCredentialCache(store);
            var back = new ClientSession(hub.Connect(), LoadSmall, "Client",
                reconnectKey: fresh.For(new object(), "", "lan:host", "owner"));
            Pump(new NetSession[] { host, back });
            Assert.IsTrue(back.InGame);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
        }

        [Test]
        public void SameNicknameCannotTakeDisconnectedSeat()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string key = ReconnectCredentialCache.NewKey();
            var original = new ClientSession(hub.Connect(), LoadSmall, "Client", reconnectKey: key);
            Pump(new NetSession[] { host, original });
            host.StartGame(Start(host, 9), "small", 0);
            Pump(new NetSession[] { host, original });
            original.Transport.Dispose();
            Pump(new NetSession[] { host });
            var stranger = new ClientSession(hub.Connect(), LoadSmall, "Client");
            Pump(new NetSession[] { host, stranger });
            Assert.IsTrue(stranger.IsClosed);
            Assert.IsFalse(stranger.InGame);
            Assert.IsTrue(host.Seats[1].isBot);
            var back = new ClientSession(hub.Connect(), LoadSmall, "Client", reconnectKey: key);
            Pump(new NetSession[] { host, back });
            Assert.IsTrue(back.InGame);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.IsFalse(host.Seats[1].isBot);
        }

        [Test]
        public void ReconnectKeyCannotClaimTwoLiveSeats()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string key = ReconnectCredentialCache.NewKey();
            var first = new ClientSession(hub.Connect(), LoadSmall, "First", reconnectKey: key);
            Pump(new NetSession[] { host, first });
            var duplicate = new ClientSession(hub.Connect(), LoadSmall, "Second", reconnectKey: key);
            Pump(new NetSession[] { host, first, duplicate });
            Assert.IsTrue(duplicate.IsClosed);
            Assert.AreEqual(2, host.Seats.Count);
            Assert.IsFalse(first.IsClosed);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(new NetSession[] { host, first });
            var activeClaim = new ClientSession(hub.Connect(), LoadSmall, "Second", reconnectKey: key);
            Pump(new NetSession[] { host, first, activeClaim });
            Assert.IsTrue(activeClaim.IsClosed);
            Assert.IsTrue(first.InGame);
            Assert.IsTrue(host.Seats[1].connected);
        }

        [Test]
        public void DuplicateNamesReconnectToTheirOwnSeatsAndKeysAreNotBroadcast()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string firstKey = ReconnectCredentialCache.NewKey(), secondKey = ReconnectCredentialCache.NewKey();
            var first = new ClientSession(hub.Connect(), LoadSmall, "Same", reconnectKey: firstKey);
            var second = new ClientSession(hub.Connect(), LoadSmall, "Same", reconnectKey: secondKey);
            var all = new NetSession[] { host, first, second };
            var observed = new List<string>();
            first.Transport.Received += (_, data) => observed.Add(System.Text.Encoding.UTF8.GetString(data));
            Pump(all);
            Assert.AreNotEqual(host.Seats[1].name, host.Seats[2].name);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            second.Transport.Dispose();
            Pump(new NetSession[] { host, first });
            var back = new ClientSession(hub.Connect(), LoadSmall, "Same", reconnectKey: secondKey);
            Pump(new NetSession[] { host, first, back });
            Assert.AreEqual(2, back.LocalSeat);
            Assert.IsTrue(first.InGame);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
            Assert.IsNotEmpty(observed);
            Assert.IsFalse(observed.Any(x => x.Contains(firstKey) || x.Contains(secondKey)));
        }

        [Test]
        public void ReconnectedLookReachesHostAndOtherPlayer()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var observer = new ClientSession(hub.Connect(), LoadSmall, "Observer");
            string key = ReconnectCredentialCache.NewKey();
            var player = new ClientSession(hub.Connect(), LoadSmall, "Player", reconnectKey: key)
                { Emblem = "emblem_star", Outfit = "hat=old" };
            var all = new NetSession[] { host, observer, player };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            int index = player.LocalSeat;
            player.Transport.Dispose();
            Pump(new NetSession[] { host, observer });
            Assert.AreEqual("hat=old", GameView.SeatLook(observer.Seats[index]).Outfit);

            int updates = 0;
            observer.SeatsChanged += () => updates++;
            var back = new ClientSession(hub.Connect(), LoadSmall, "Player", reconnectKey: key)
                { Emblem = "emblem_gear", Title = "title_new", Frame = "frame_new", Outfit = "hat=new" };
            Pump(new NetSession[] { host, observer, back });
            Assert.AreEqual(index, back.LocalSeat);
            Assert.Greater(updates, 0);
            foreach (var session in new NetSession[] { host, observer, back })
            {
                var look = GameView.SeatLook(session.Seats[index]);
                Assert.AreEqual("emblem_gear", look.Emblem);
                Assert.AreEqual("title_new", look.Title);
                Assert.AreEqual("frame_new", look.Frame);
                Assert.AreEqual("hat=new", look.Outfit);
            }
        }

        [Test]
        public void PermanentBotCannotInheritHumanCosmetics()
        {
            var seat = new NetSeat { isBot = true, emblem = "emblem_star", outfit = "hat=old" };
            Assert.AreEqual(PlayerLook.None, GameView.SeatLook(seat));
            Assert.AreEqual(PlayerLook.None, GameView.SeatLook(null));
        }

        [Test]
        public void KickedLobbySeatDoesNotReserveCredential()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            string key = ReconnectCredentialCache.NewKey();
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client", reconnectKey: key);
            Pump(new NetSession[] { host, client });
            host.RemoveSeat(1);
            Pump(new NetSession[] { host, client });
            Assert.IsTrue(client.IsClosed);
            var fresh = new ClientSession(hub.Connect(), LoadSmall, "Client", reconnectKey: key);
            Pump(new NetSession[] { host, fresh });
            Assert.IsTrue(fresh.Joined);
            Assert.AreEqual(2, host.Seats.Count);
        }

        [Test]
        public void InvalidHelloAndOldProtocolAreRejectedWithoutCreatingSeat()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var raw = hub.Connect();
            string rejection = null;
            raw.Received += (_, data) => { var packet = NetCodec.Decode(data); if (packet.type == NetMessage.Reject) rejection = packet.text; };
            raw.Send(raw.HostId, NetCodec.Encode(new NetMessage { type = NetMessage.Hello, version = NetCodec.ProtocolVersion, name = "Client" }));
            host.Poll();
            raw.Poll();
            Assert.IsNotNull(rejection);
            Assert.AreEqual(1, host.Seats.Count);
            rejection = null;
            raw.Send(raw.HostId, NetCodec.Encode(new NetMessage { type = NetMessage.Hello, version = NetCodec.ProtocolVersion - 1, reconnectKey = ReconnectCredentialCache.NewKey() }));
            host.Poll();
            raw.Poll();
            Assert.IsNotNull(rejection);
            Assert.AreEqual(1, host.Seats.Count);
        }

        static ActionResult SelectStartingContracts(Game game, int seat) =>
            game.KeepInitialContracts(seat, game.Players[seat].PendingContracts.Take(2).Select(c => c.Id).ToList());

        [Test]
        public void TcpLoopback_DelayedReceiptAndNewClientReturnToTheSameHistory()
        {
            double now = 0;
            string key = ReconnectCredentialCache.NewKey();
            var wire = TcpTransport.HostLoopback();
            using var host = new HostSession(wire, LoadSmall, "Host");
            Assert.AreEqual(1, wire.HostAddresses.Count);
            string address = wire.HostAddresses.Single();
            StringAssert.StartsWith("127.0.0.1:", address);
            using var first = new ClientSession(TcpTransport.Connect(address), LoadSmall, "Guest", () => now, key);
            void Until(Func<bool> ready, ClientSession guest, string step)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (!ready() && timer.Elapsed.TotalSeconds < 5)
                {
                    host.Poll();
                    guest?.Poll();
                    Assert.IsFalse(host.IsClosed || (guest?.IsClosed ?? false), step);
                    System.Threading.Thread.Sleep(1);
                }
                Assert.IsTrue(ready(), step);
            }
            Until(() => first.Joined, first, "Lobby");
            host.StartGame(Start(host, 9), "small", 0);
            Until(() => first.InGame, first, "Start");
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Until(() => first.Game.History.Count == 1, first, "Host move");

            var checks = new List<ClientSession.HistoryCheck>();
            first.HistoryChecked += checks.Add;
            Assert.IsTrue(first.Perform(g => SelectStartingContracts(g, 1)).Success);
            string move = first.PendingMoveId;
            Assert.IsTrue(NetCodec.ValidMoveId(move));
            // Do not poll the host until both requests have been issued.
            now = ClientRecovery.TimeoutSeconds;
            first.Poll();
            Assert.AreEqual(1, first.SyncAttempt);
            now += ClientRecovery.TimeoutSeconds;
            first.Poll();
            Assert.AreEqual(2, first.SyncAttempt);
            Until(() => !first.AwaitingHost, first, "Recover pending move");
            Assert.AreEqual(1, checks.Count);
            Assert.AreEqual(1, checks[0].Matched);
            Assert.AreEqual(ClientSession.MoveConfirmation.Confirmed, checks[0].Receipt);
            Assert.IsTrue(checks[0].Snapshot);
            Assert.AreEqual(2, host.Game.History.Count);
            Assert.AreEqual(Json(host.Game), Json(first.Game));

            Assert.IsNull(first.PendingMoveId);
            var db = new SessionStore();
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            var target = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "", "lan:" + address);
            var keys = new ReconnectCredentialCache(db);
            keys.Remember(target.Owner, "", target.Destination, key);
            var shelf = new OnlineReturnShelf(db, keys);
            shelf.Begin(target, first, 24, now);
            shelf.End(true);
            first.Transport.Dispose();
            Until(() => host.Seats[1].isBot, null, "Bot takeover");
            var bot = new SmartBot(42);
            Assert.IsTrue(host.Perform(g => bot.Act(g)).Success);
            var next = new Profile { campaignId = profile.campaignId };
            var resumed = new OnlineReturnShelf(db, new ReconnectCredentialCache(db));
            var offer = resumed.Load(next, "");
            Assert.NotNull(offer);
            Assert.AreEqual("lan:" + address, offer.Target.Destination);
            using var back = new ClientSession(TcpTransport.Connect(address), LoadSmall, "Returning", () => now,
                resumed.ResumeSeat(next, "", offer), offer.MatchId, offer.Seat);
            Until(() => back.InGame, back, "Rejoin");
            Assert.AreEqual(ClientSession.MoveConfirmation.Confirmed,
                back.CheckReturnedMove(host.MatchId, 1, 1, move, 1));
            Assert.IsTrue(offer.Continues(back));
            Assert.AreEqual(1, back.LocalSeat);
            Assert.IsFalse(host.Seats[1].isBot);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
            int before = host.Game.History.Count;
            var actor = host.Game.ActingPlayerIndex == back.LocalSeat ? (NetSession)back : host;
            Assert.IsTrue(actor.Perform(g => bot.Act(g)).Success);
            Until(() => back.Game.History.Count > before && !back.AwaitingHost, back, "After rejoin");
            Assert.AreEqual(Json(host.Game), Json(back.Game));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SyncChecksExactSubmittedCommandsAndIgnoresDuplicateReplies(bool match)
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(pair);
            var checks = new List<ClientSession.HistoryCheck>();
            guest.HistoryChecked += checks.Add;
            int repairs = 0;
            guest.Resynced += () => repairs++;
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            Assert.IsTrue(guest.HasUnconfirmedMove);
            now = 7;
            guest.Poll();
            Assert.IsTrue(guest.Synchronizing);
            Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(1,
                g.Players[1].PendingContracts.Take(match ? 2 : 3).Select(c => c.Id).ToList())).Success);
            string token = guest.PendingMoveId;
            void Snapshot() => host.Transport.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Sync, start = host.Game.StartInfo, commands = host.Game.History.ToArray(),
                seats = host.Seats.ToArray(), matchId = host.MatchId, syncId = token,
                moveId = token, moveFrom = 1, moveCount = 1
            }));
            Snapshot();
            guest.Poll();
            Assert.IsFalse(guest.IsClosed);
            var repaired = guest.Game;
            Snapshot();
            Pump(pair);
            Assert.AreSame(repaired, guest.Game);
            Assert.AreEqual(1, repairs);
            Assert.AreEqual(1, checks.Count);
            Assert.AreEqual(1, checks[0].Added);
            Assert.AreEqual(1, checks[0].Submitted);
            Assert.AreEqual(match ? 1 : 0, checks[0].Matched);
            Assert.AreEqual(!match, checks[0].Unconfirmed);
            Assert.IsFalse(guest.HasUnconfirmedMove);
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
        }

        [Test]
        public void UnchangedSnapshotKeepsBoardAndReportsMissingMoveWithoutResubmission()
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(new RosterWire(hub.Connect()) { LegacyStart = true }, LoadSmall, "Guest");
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(pair);
            var board = guest.Game;
            var checks = new List<ClientSession.HistoryCheck>();
            guest.HistoryChecked += checks.Add;
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            host.Transport.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Sync, start = host.Game.StartInfo, commands = host.Game.History.ToArray(), seats = host.Seats.ToArray()
            }));
            guest.Poll();
            Assert.IsFalse(guest.IsClosed);
            Assert.AreSame(board, guest.Game);
            Assert.IsFalse(guest.AwaitingHost);
            Assert.AreEqual(0, checks.Single().Added);
            Assert.IsTrue(checks.Single().Unconfirmed);
            Assert.AreEqual(1, board.History.Count);
        }

        [TestCase(true, false, false, false)]
        [TestCase(true, false, true, false)]
        [TestCase(false, false, true, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, true, true, false)]
        [TestCase(true, false, true, true)]
        public void ReturnChecksPrivateReceiptEvenIfBotMakesIdenticalMove(bool accepted, bool bot,
            bool restart, bool oldCard)
        {
            var profile = new Profile { campaignId = Guid.NewGuid().ToString("N") };
            var route = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "", "lan:host");
            var store = new SessionStore();
            var cache = new ReconnectCredentialCache(store);
            var shelf = new OnlineReturnShelf(store, cache);
            string key = ReconnectCredentialCache.NewKey();
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", reconnectKey: key);
            using var observer = new ClientSession(hub.Connect(), LoadSmall, "Observer");
            var observed = new List<string>();
            observer.Transport.Received += (_, data) => observed.Add(System.Text.Encoding.UTF8.GetString(data));
            var submits = new List<NetMessage>();
            host.Transport.Received += (_, data) =>
            {
                var message = NetCodec.Decode(data);
                if (message.type == NetMessage.Submit) submits.Add(message);
            };
            var all = new NetSession[] { host, guest, observer };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(all);
            shelf.Begin(route, guest, 2, 0, cache.CommitStarted(profile, route.Owner, "", route.Destination, key));

            // Queue the disconnect just before or after the request. Never deliver the reply.
            if (!accepted) guest.Transport.Dispose();
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            string id = guest.PendingMoveId;
            Assert.IsTrue(NetCodec.ValidMoveId(id));
            if (accepted) guest.Transport.Dispose();
            host.Poll();
            guest.Dispose();
            Assert.IsTrue(host.Seats[1].isBot);
            if (bot) Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 1)).Success);
            Assert.AreEqual(accepted || bot ? 2 : 1, host.Game.History.Count);
            Assert.AreEqual(1, guest.Game.History.Count);
            shelf.Update(guest, 8, 2, true);
            shelf.End(true);
            var card = JsonUtility.FromJson<OnlineReturnCheckpoint>(store.Card);
            Assert.AreEqual(id, card.pendingMoveId);
            Assert.AreEqual(1, card.pendingMoveCount);
            StringAssert.DoesNotContain(key, store.Card);
            StringAssert.DoesNotContain("commands", store.Card);
            if (oldCard)
            {
                card.pendingMoveId = "";
                card.pendingMoveCount = 0;
                store.Card = JsonUtility.ToJson(card);
            }
            var offer = restart ? new OnlineReturnShelf(store, new ReconnectCredentialCache(store)).Load(profile, "")
                : OnlineMatchReturn.Capture(route, guest, 8);
            Assert.NotNull(offer);
            Assert.IsTrue(offer.Unconfirmed);
            using var back = new ClientSession(hub.Connect(), LoadSmall, "Returning", reconnectKey: key,
                returnMatchId: offer.MatchId, returnSeat: offer.Seat);
            Pump(new NetSession[] { host, back, observer }, 5);
            Assert.IsTrue(offer.Continues(back));
            var result = offer.Confirmation(back);
            Assert.AreEqual(oldCard ? ClientSession.MoveConfirmation.Unavailable :
                accepted ? ClientSession.MoveConfirmation.Confirmed : ClientSession.MoveConfirmation.NotConfirmed, result);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
            Assert.AreEqual(1, submits.Count);
            Assert.AreEqual(id, submits[0].moveId);
            StringAssert.DoesNotContain(id, string.Join("", observed));
            string journal = string.Join("", offer.Journal(back.Game, result));
            foreach (string value in new[] { id, key, route.Destination, host.MatchId })
                StringAssert.DoesNotContain(value, journal);
            Assert.AreEqual(ClientSession.MoveConfirmation.Unavailable,
                back.CheckReturnedMove(host.MatchId, 2, 1, id, 1));
            Assert.AreEqual(ClientSession.MoveConfirmation.Unavailable,
                back.CheckReturnedMove(Guid.NewGuid().ToString("N"), 1, 1, id, 1));
            Assert.AreEqual(ClientSession.MoveConfirmation.NotConfirmed,
                back.CheckReturnedMove(host.MatchId, 1, 0, id, 1));
            Assert.AreEqual(ClientSession.MoveConfirmation.NotConfirmed,
                back.CheckReturnedMove(host.MatchId, 1, 1, id, int.MaxValue));
            Assert.AreEqual(ClientSession.MoveConfirmation.NotConfirmed,
                back.CheckReturnedMove(host.MatchId, 1, 1, Guid.NewGuid().ToString("N"), 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DelayedMoveReceiptIsPrivateEvenWhenHistoryIsRequestedTwice(bool forceSync)
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            var wire = new RosterWire(hub.Connect());
            var other = new RosterWire(hub.Connect());
            using var guest = new ClientSession(wire, LoadSmall, "Guest", () => now);
            using var observer = new ClientSession(other, LoadSmall, "Observer", () => now);
            var all = new NetSession[] { host, guest, observer };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(all);
            var checks = new List<ClientSession.HistoryCheck>();
            var requests = new List<NetMessage>();
            host.Transport.Received += (peer, data) =>
            {
                if (peer == wire.LocalId) requests.Add(NetCodec.Decode(data));
            };
            guest.HistoryChecked += checks.Add;
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            string id = guest.PendingMoveId;
            now = forceSync ? ClientRecovery.TimeoutSeconds : 2;
            guest.Poll();
            if (forceSync)
            {
                now += ClientRecovery.TimeoutSeconds;
                guest.Poll();
                Assert.AreEqual(2, guest.SyncAttempt);
            }
            Pump(all);
            Assert.AreEqual(1, requests.Count(p => p.type == NetMessage.Submit));
            Assert.AreEqual(forceSync ? 2 : 0, requests.Count(p => p.type == NetMessage.SyncRequest));
            Assert.IsTrue(requests.Where(p => p.type == NetMessage.SyncRequest)
                .All(p => p.syncId == id && p.matchId == host.MatchId));
            Assert.IsFalse(guest.AwaitingHost);
            var check = checks.Single();
            Assert.AreEqual(forceSync, check.Snapshot);
            Assert.AreEqual(ClientSession.MoveConfirmation.Confirmed, check.Receipt);
            Assert.IsFalse(check.Unconfirmed);
            Assert.AreEqual(1, check.Matched);
            Assert.AreEqual(1, check.Added);
            Assert.IsTrue(wire.Packets.Any(p => p.type == NetMessage.Commands && p.moveId == id));
            Assert.IsTrue(other.Packets.Any(p => p.type == NetMessage.Commands && p.from == 1));
            Assert.IsFalse(other.Packets.Any(p => p.moveId == id || p.syncId == id));
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
            Assert.AreEqual(Json(host.Game), Json(observer.Game));
        }

        [Test]
        public void LateHistoryReplyCannotCompleteANewerSubmissionOrExtendItsDeadline()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            var wire = new RosterWire(hub.Connect());
            using var guest = new ClientSession(wire, LoadSmall, "Guest", () => now);
            var all = new NetSession[] { host, guest };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(all);
            void Send(NetMessage packet) => host.Transport.Send(wire.LocalId, NetCodec.Encode(packet));
            Send(new NetMessage { type = NetMessage.Commands, from = 90 });
            Pump(all);
            var old = wire.Packets.Single(p => p.type == NetMessage.Sync);
            Assert.IsTrue(NetCodec.ValidMoveId(old.syncId));
            Assert.IsFalse(guest.AwaitingHost);
            var checks = new List<ClientSession.HistoryCheck>();
            guest.HistoryChecked += checks.Add;
            var original = guest.Game;
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            string token = guest.PendingMoveId;
            Assert.AreNotEqual(old.syncId, token);
            Send(old);
            old.syncId = null;
            Send(old);
            old.syncId = token;
            old.matchId = Guid.NewGuid().ToString("N");
            Send(old);
            now = ClientRecovery.TimeoutSeconds;
            guest.Poll();
            Assert.IsTrue(guest.Synchronizing);
            Assert.AreEqual(1, guest.SyncAttempt);
            Assert.AreEqual(token, guest.PendingMoveId);
            Assert.AreSame(original, guest.Game);
            Assert.IsEmpty(checks);
            Assert.IsFalse(guest.Perform(g => g.Pass()).Success);
            Pump(all);
            Assert.IsFalse(guest.AwaitingHost);
            Assert.AreEqual(ClientSession.MoveConfirmation.Confirmed, checks.Single().Receipt);
            Assert.AreEqual(2, guest.Game.History.Count);
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
        }

        [TestCase("missing")]
        [TestCase("wrong-id")]
        [TestCase("offset")]
        [TestCase("count")]
        public void IdenticalHistoryCannotStandInForALiveReceipt(string mismatch)
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest");
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(pair);
            var checks = new List<ClientSession.HistoryCheck>();
            guest.HistoryChecked += checks.Add;
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            string token = guest.PendingMoveId;
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 1)).Success);
            // The real host rejects the stale submission and returns its
            // authoritative copy without a receipt for that guest.
            if (mismatch != "missing")
                host.Transport.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                {
                    type = NetMessage.Sync, start = host.Game.StartInfo, commands = host.Game.History.ToArray(),
                    matchId = host.MatchId, syncId = token, seats = host.Seats.ToArray(),
                    moveId = mismatch == "wrong-id" ? Guid.NewGuid().ToString("N") : token,
                    moveFrom = mismatch == "offset" ? 0 : 1, moveCount = mismatch == "count" ? 2 : 1
                }));
            Pump(pair);
            var check = checks.Single();
            Assert.IsTrue(check.Snapshot);
            Assert.AreEqual(1, check.Matched);
            Assert.IsTrue(check.Unconfirmed);
            Assert.AreEqual(ClientSession.MoveConfirmation.NotConfirmed, check.Receipt);
            Assert.IsFalse(guest.AwaitingHost);
            Assert.AreEqual(2, host.Game.History.Count);
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
        }

        [Test]
        public void InvalidReceiptsDoNotAdvanceTheGameAndUntaggedClientsStillWork()
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest");
            var all = new NetSession[] { host, guest };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(all);
            var copy = Game.Replay(guest.Map, guest.Game.StartInfo, guest.Game.History);
            Assert.IsTrue(SelectStartingContracts(copy, 1).Success);
            void Submit(string id, string match, params GameCommand[] commands)
            {
                guest.Transport.Send(guest.Transport.HostId, NetCodec.Encode(new NetMessage
                {
                    type = NetMessage.Submit, from = 1, moveId = id, matchId = match, commands = commands
                }));
                Pump(all);
            }
            var valid = copy.History[1];
            string token = Guid.NewGuid().ToString("N");
            Submit(token, Guid.NewGuid().ToString("N"), valid);
            Submit("invalid", host.MatchId, valid);
            Submit(Guid.Empty.ToString("N"), host.MatchId, valid);
            Submit(token, host.MatchId, valid, valid);
            Submit(token, host.MatchId, copy.History[0]);
            Assert.AreEqual(1, host.Game.History.Count);
            Submit(null, null, valid);
            Assert.AreEqual(2, host.Game.History.Count);
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
        }

        [Test]
        public void DisconnectRetainsWarningWithoutPersistingTheMove()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(pair);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(pair);
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            for (int i = 0; i <= ClientRecovery.MaxSyncAttempts; i++)
            {
                now += ClientRecovery.TimeoutSeconds;
                guest.Poll();
            }
            Assert.IsTrue(guest.IsClosed);
            Assert.AreEqual(0, guest.ReplySeconds);
            var route = new OnlineMatchReturn.Route(new Profile(), "owner", "", "lan:test");
            var offer = OnlineMatchReturn.Capture(route, guest, 8);
            Assert.IsTrue(offer.Unconfirmed);
            Assert.AreEqual(1, guest.Game.History.Count);
            StringAssert.DoesNotContain("lan:test", offer.Journal(guest.Game)[0]);
        }

        [Test]
        public void ClientWaitsForFullSyncAndRejectsDuplicateOrGapPackets()
        {
            double now = 0;
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client", () => now);
            var all = new NetSession[] { host, client };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(0, g.Players[0].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
            Pump(all);
            Assert.IsTrue(client.Perform(g => g.KeepInitialContracts(1, g.Players[1].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
            Assert.IsTrue(client.AwaitingHost);
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Commands, from = 0, commands = host.Game.History.ToArray()
            }));
            client.Poll();
            Assert.IsTrue(client.AwaitingHost, "Duplicate batch is not acknowledgement");
            now = ClientRecovery.TimeoutSeconds;
            client.Poll();
            Assert.IsTrue(client.Synchronizing);
            Assert.IsTrue(client.AwaitingHost);
            Assert.IsFalse(client.Perform(g => g.Pass()).Success);
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Commands, from = 99, commands = new[] { GameCommand.Pass(0) }
            }));
            client.Poll();
            Assert.IsTrue(client.Synchronizing);
            Pump(all, 5);
            Assert.IsFalse(client.AwaitingHost);
            Assert.AreEqual(Json(host.Game), Json(client.Game));
        }

        [Test]
        public void RecoveryClosesAfterBoundedSyncAttemptsAndIgnoresLatePackets()
        {
            double now = 0;
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client", () => now);
            var all = new NetSession[] { host, client };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            int closed = 0;
            client.Closed += _ => closed++;
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Commands, from = 99, commands = new[] { GameCommand.Pass(0) }
            }));
            client.Poll();
            Assert.IsTrue(client.Synchronizing);
            now = 6;
            client.Poll();
            Assert.IsFalse(client.IsClosed);
            now = 12;
            client.Poll();
            Assert.IsTrue(client.IsClosed);
            Assert.AreEqual(1, closed);
            Assert.IsFalse(client.Perform(g => g.Pass()).Success);
            Pump(all);
            Assert.AreEqual(1, closed);
        }

        [Test]
        public void InvalidStartClosesWithoutThrowingOrStartingGame()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client");
            Pump(new NetSession[] { host, client });
            int started = 0, closed = 0;
            client.Started += () => started++;
            client.Closed += _ => closed++;
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage { type = NetMessage.Start }));
            Assert.DoesNotThrow(() => client.Poll());
            Assert.IsTrue(client.IsClosed);
            Assert.IsFalse(client.InGame);
            Assert.AreEqual(0, started);
            Assert.AreEqual(1, closed);
        }

        [Test]
        public void StaleSyncDoesNotRollBackAcceptedHistory()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client");
            var all = new NetSession[] { host, client };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(0, g.Players[0].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
            Pump(all);
            string before = Json(client.Game);
            int resynced = 0;
            client.Resynced += () => resynced++;
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Sync, start = host.Game.StartInfo, commands = new GameCommand[0], seats = host.Seats.ToArray()
            }));
            client.Poll();
            Assert.AreEqual(before, Json(client.Game));
            Assert.AreEqual(0, resynced);
        }

        // A controllable adapter for deadlines. Queue and release events
        // through Poll just like the live transports.
        sealed class JoiningTransport : INetTransport
        {
            public bool IsHost { get; set; }
            public ulong LocalId => IsHost ? 1UL : 2UL;
            public ulong HostId => 1;
            public bool IsReady { get; private set; }
            public string Kind => "Test";
            public string ConnectHint => "";
            public bool CanInvite => false;
            public void Invite() { }
            public void SetJoinable(bool joinable) { }
            public event Action Ready;
            public event Action<ulong> PeerConnected;
            public event Action<ulong> PeerDisconnected { add { } remove { } }
            public event Action<ulong, byte[]> Received;
            public event Action<string> Failed;
            public Action Queued;
            public int Hellos, Disposals;
            public void Send(ulong peer, byte[] data)
            {
                if (NetCodec.Decode(data).type == NetMessage.Hello) Hellos++;
            }
            public void Poll()
            {
                var next = Queued;
                Queued = null;
                next?.Invoke();
            }
            public void Connect()
            {
                IsReady = true;
                Ready?.Invoke();
                if (!IsHost) PeerConnected?.Invoke(HostId);
            }
            public void Fail() => Failed?.Invoke("provider unavailable");
            public void Lobby() => Received?.Invoke(HostId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Lobby, seat = 1, seats = new[] { new NetSeat(), new NetSeat() }
            }));
            public void Dispose() => Disposals++;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StalledTransportTimesOutOnceAndLateEventsCannotReopenIt(bool hosting)
        {
            double now = 4;
            var wire = new JoiningTransport { IsHost = hosting };
            using NetSession session = hosting
                ? (NetSession)new HostSession(wire, LoadSmall, "Host", () => now)
                : new ClientSession(wire, LoadSmall, "Guest", () => now);
            int closed = 0, seats = 0;
            session.Closed += _ => closed++;
            session.SeatsChanged += () => seats++;
            Assert.AreEqual(NetSession.JoinStep.Connecting, session.ConnectionStep);
            Assert.AreEqual(NetSession.ConnectTimeoutSeconds, session.ConnectionSeconds);
            now += NetSession.ConnectTimeoutSeconds - .01;
            session.Poll();
            Assert.AreEqual(1, session.ConnectionSeconds);
            Assert.IsFalse(session.IsClosed);
            now += .02;
            session.Poll();
            Assert.AreEqual(NetSession.JoinStep.Connecting, session.TimedOutAt);
            Assert.AreEqual(NetSession.JoinStep.Closed, session.ConnectionStep);
            Assert.AreEqual(0, session.ConnectionSeconds);
            wire.Connect();
            wire.Lobby();
            wire.Fail();
            session.Poll();
            Assert.AreEqual(1, closed);
            Assert.AreEqual(0, seats);
            Assert.AreEqual(0, wire.Hellos);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void QueuedTransportReadyWinsAndLobbyWaitIsUnlimited(bool hosting)
        {
            double now = 0;
            var wire = new JoiningTransport { IsHost = hosting };
            using NetSession session = hosting
                ? (NetSession)new HostSession(wire, LoadSmall, "Host", () => now)
                : new ClientSession(wire, LoadSmall, "Guest", () => now);
            wire.Queued = wire.Connect;
            now = NetSession.ConnectTimeoutSeconds;
            session.Poll();
            if (!hosting)
            {
                Assert.AreEqual(NetSession.JoinStep.AssigningSeat, session.ConnectionStep);
                Assert.AreEqual(ClientSession.HelloTimeoutSeconds, session.ConnectionSeconds);
                now += ClientSession.HelloTimeoutSeconds - 1;
                wire.Queued = wire.Connect;
                session.Poll();
                Assert.AreEqual(1, wire.Hellos);
                Assert.AreEqual(1, session.ConnectionSeconds);
                wire.Queued = wire.Lobby;
                now++;
                session.Poll();
            }
            now += 3600;
            session.Poll();
            Assert.AreEqual(NetSession.JoinStep.Ready, session.ConnectionStep);
            Assert.IsNull(session.TimedOutAt);
            Assert.AreEqual(0, session.ConnectionSeconds);
        }

        [Test]
        public void ProviderErrorAtDeadlineTakesPriorityAndCannotAffectRetry()
        {
            double now = 0;
            var wire = new JoiningTransport();
            using var first = new ClientSession(wire, LoadSmall, "Guest", () => now);
            string reason = "";
            first.Closed += text => reason = text;
            wire.Queued = wire.Fail;
            now = NetSession.ConnectTimeoutSeconds;
            first.Poll();
            Assert.AreEqual("provider unavailable", reason);
            Assert.IsNull(first.TimedOutAt);
            var secondWire = new JoiningTransport();
            using var second = new ClientSession(secondWire, LoadSmall, "Guest", () => now);
            wire.Connect();
            wire.Lobby();
            Assert.AreEqual(0, wire.Hellos);
            Assert.AreEqual(NetSession.JoinStep.Connecting, second.ConnectionStep);
            secondWire.Connect();
            secondWire.Lobby();
            Assert.AreEqual(NetSession.JoinStep.Ready, second.ConnectionStep);
        }

        [Test]
        public void CancellingAnAssignedTransportCannotConsumeQueuedLobbyOrStart()
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest");
            int starts = 0, updates = 0;
            guest.Started += () => starts++;
            guest.SeatsChanged += () => updates++;
            guest.Poll();
            host.Poll();
            Assert.AreEqual(2, host.Seats.Count);
            host.StartGame(Start(host, 9), "small", 0);
            guest.Dispose();
            guest.Dispose();
            guest.Poll();
            Assert.IsTrue(guest.IsClosed);
            Assert.IsFalse(guest.InGame);
            Assert.AreEqual(0, starts);
            Assert.AreEqual(0, updates);
            host.Poll();
            Assert.IsTrue(host.Seats[1].isBot);
        }

        [Test]
        public void SeatDeadlineIsSeparateFromTransportAndRepeatedReadyCannotExtendIt()
        {
            double now = 0;
            var wire = new JoiningTransport();
            var guest = new ClientSession(wire, LoadSmall, "Guest", () => now);
            now = 28;
            wire.Connect();
            now += ClientSession.HelloTimeoutSeconds;
            wire.Queued = wire.Connect;
            guest.Poll();
            Assert.AreEqual(NetSession.JoinStep.AssigningSeat, guest.TimedOutAt);
            Assert.AreEqual(1, wire.Hellos);
            guest.Dispose();
            guest.Dispose();
            Assert.AreEqual(1, wire.Disposals);
        }

        [Test]
        public void ClosingTcpWhileConnectingLeavesNoCallbacksForNextTable()
        {
            using var host = TcpTransport.HostLoopback();
            int received = 0;
            for (int i = 0; i < 4; i++)
            {
                var wire = TcpTransport.Connect(host.HostAddresses.Single());
                wire.Ready += () => received++;
                wire.Failed += _ => received++;
                wire.Dispose();
                wire.Poll();
            }
            using var retry = TcpTransport.Connect(host.HostAddresses.Single());
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!retry.IsReady && timer.Elapsed.TotalSeconds < 5)
            {
                host.Poll();
                retry.Poll();
                System.Threading.Thread.Sleep(1);
            }
            Assert.IsTrue(retry.IsReady);
            Assert.AreEqual(0, received);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HelloDeadlineIsBoundedButQueuedLobbyWins(bool reply)
        {
            double now = 0;
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var transport = hub.Connect();
            transport.Poll(); // ready before ClientSession subscribes
            var client = new ClientSession(transport, LoadSmall, "Client", () => now);
            int closed = 0;
            client.Closed += _ => closed++;
            client.Poll();
            now = ClientSession.HelloTimeoutSeconds - 0.01;
            client.Poll();
            Assert.IsFalse(client.IsClosed);
            if (reply) host.Poll();
            now = ClientSession.HelloTimeoutSeconds;
            client.Poll();
            Assert.AreEqual(reply, client.Joined);
            Assert.AreEqual(!reply, client.IsClosed);
            now += 60;
            Pump(new NetSession[] { host, client });
            Assert.AreEqual(reply ? 0 : 1, closed);
            Assert.AreEqual(reply, client.Joined);
        }

        [TestCase(0, false)]
        [TestCase(2, false)]
        [TestCase(1, true)]
        public void LobbyRequiresAnAssignedHumanSeat(int seat, bool bot)
        {
            var hub = new LoopbackHub();
            var raw = hub.CreateHost();
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client");
            client.Poll();
            raw.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Lobby, seat = seat,
                seats = new[] { new NetSeat(), new NetSeat { isBot = bot } }
            }));
            client.Poll();
            Assert.IsTrue(client.IsClosed);
            Assert.IsFalse(client.Joined);
        }

        [TestCase("seed")]
        [TestCase("player")]
        [TestCase("history")]
        [TestCase("overlap")]
        public void ConflictingPacketsWaitForMatchingHistory(string conflict)
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client");
            var sessions = new NetSession[] { host, client };
            Pump(sessions);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(sessions);
            Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(0,
                g.Players[0].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
            Pump(sessions);
            var original = client.Game;
            var start = Start(host, conflict == "seed" ? 11 : 9);
            if (conflict == "player") start.players[1] = "Other";
            var commands = host.Game.History.ToArray();
            if (conflict == "history" || conflict == "overlap") commands[0] = GameCommand.Pass(0);
            if (conflict == "overlap")
            {
                Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(1,
                    g.Players[1].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
                commands = commands.Concat(host.Game.History.Skip(1)).ToArray();
            }
            host.Transport.Send(client.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = conflict == "overlap" ? NetMessage.Commands : NetMessage.Sync,
                start = start, commands = commands, from = 0
            }));
            client.Poll();
            Assert.AreEqual(1, client.Game.History.Count);
            Assert.AreSame(original, client.Game);
            Assert.IsTrue(client.Synchronizing);
            Assert.IsFalse(client.IsClosed);
            Pump(sessions);
            Assert.IsFalse(client.AwaitingHost);
            Assert.IsFalse(client.IsClosed);
            Assert.AreEqual(Json(host.Game), Json(client.Game));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InvalidBatchDoesNotCommitItsValidPrefix(bool submit)
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Client");
            var sessions = new NetSession[] { host, client };
            Pump(sessions);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(sessions);
            if (submit)
            {
                Assert.IsTrue(host.Perform(g => g.KeepInitialContracts(0,
                    g.Players[0].PendingContracts.Take(2).Select(c => c.Id).ToList())).Success);
                Pump(sessions);
            }
            int player = submit ? 1 : 0;
            var preview = Game.Replay(LoadSmall("small"), host.Game.StartInfo, host.Game.History);
            Assert.IsTrue(preview.KeepInitialContracts(player,
                preview.Players[player].PendingContracts.Take(2).Select(c => c.Id).ToList()).Success);
            var keep = preview.History.Last();
            var sender = sessions[player];
            var receiver = sessions[1 - player];
            string before = Json(receiver.Game);
            sender.Transport.Send(receiver.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = submit ? NetMessage.Submit : NetMessage.Commands,
                from = receiver.Game.History.Count,
                commands = new[] { keep, keep }
            }));
            receiver.Poll();
            Assert.AreEqual(before, Json(receiver.Game));
            if (!submit) Assert.IsTrue(client.Synchronizing);
            Pump(sessions);
            Assert.IsFalse(client.IsClosed);
            Assert.IsFalse(client.AwaitingHost);
            Assert.AreEqual(before, Json(client.Game));
        }

        static string Warning(NetSession session) =>
            CityHighways.Presentation.MenuOnlinePage.LinkWarning(session);

        [Test]
        public void TcpLoopback_HeartbeatKeepsIdleSeatThenReleasesItWithSocketStillOpen()
        {
            double now = 0;
            var wire = TcpTransport.HostLoopback();
            using var host = new HostSession(wire, LoadSmall, "Host", () => now);
            using var guest = new ClientSession(TcpTransport.Connect(wire.HostAddresses.Single()),
                LoadSmall, "Guest", () => now);
            void Until(Func<bool> ready)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (!ready() && timer.Elapsed.TotalSeconds < 5)
                {
                    host.Poll();
                    guest.Poll();
                    System.Threading.Thread.Sleep(1);
                }
                Assert.IsTrue(ready());
            }
            Until(() => guest.Joined);
            int sent = 0, received = 0;
            host.Transport.Received += (_, data) => { if (NetCodec.Decode(data).type == NetMessage.Pulse) sent++; };
            guest.Transport.Received += (_, data) => { if (NetCodec.Decode(data).type == NetMessage.Pulse) received++; };
            for (int i = 1; i <= 8; i++)
            {
                now += NetSession.PulseInterval;
                Until(() => sent >= i && received >= i);
            }
            Assert.IsFalse(guest.IsClosed);
            Assert.AreEqual(2, host.Seats.Count);
            for (int i = 0; i < NetSession.LinkTimeout / NetSession.PulseInterval; i++)
            {
                now += NetSession.PulseInterval;
                host.Poll();
            }
            Assert.AreEqual(1, host.Seats.Count);
            Until(() => guest.IsClosed);
            Assert.AreEqual(ClientSession.DisconnectCause.LinkTimeout, guest.DisconnectedBy);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QuietTableStaysConnectedWithoutAddingCommands(bool started)
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            var all = new NetSession[] { host, guest };
            Pump(all);
            if (started) host.StartGame(Start(host, 1), "small", 0);
            Pump(all);
            int pulses = 0, changes = 0;
            guest.Transport.Received += (_, data) =>
            {
                var message = NetCodec.Decode(data);
                if (message.type != NetMessage.Pulse) return;
                Assert.AreEqual(++pulses, message.sequence);
                Assert.IsTrue(string.IsNullOrEmpty(message.reconnectKey));
            };
            guest.SeatsChanged += () => changes++;
            for (int i = 0; i < 36; i++)
            {
                now += NetSession.PulseInterval;
                Pump(all);
                Assert.AreEqual("", Warning(host));
                Assert.AreEqual("", Warning(guest));
                Assert.AreEqual(0, guest.LinkWarningSeconds);
                Assert.IsFalse(guest.IsClosed || guest.AwaitingHost || host.Seats[1].isBot);
            }
            Assert.AreEqual(36, pulses);
            Assert.AreEqual(0, changes);
            if (started) Assert.AreEqual(0, guest.Game.History.Count);
        }

        [Test]
        public void LobbyShowsCountdownAndQueuedSignalWinsAtDeadline()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            Pump(new NetSession[] { host, guest });
            now = NetSession.LinkWarningAfter - .01;
            Assert.AreEqual("", Warning(guest));
            now = NetSession.LinkWarningAfter;
            StringAssert.Contains("Guest", Warning(host));
            StringAssert.Contains("15", Warning(guest));
            now = NetSession.LinkTimeout - .05;
            Assert.AreEqual(1, guest.LinkWarningSeconds);
            host.Poll();
            now = NetSession.LinkTimeout;
            guest.Poll();
            host.Poll();
            Assert.IsFalse(guest.IsClosed);
            Assert.AreEqual(2, host.Seats.Count);
            Assert.AreEqual("", Warning(host));
            Assert.AreEqual("", Warning(guest));
        }

        [Test]
        public void LobbyExpiresOnlySilentPeersAndReindexesSurvivingSeat()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var a = new ClientSession(hub.Connect(), LoadSmall, "A", () => now);
            using var b = new ClientSession(hub.Connect(), LoadSmall, "B", () => now);
            using var active = new ClientSession(hub.Connect(), LoadSmall, "C", () => now);
            Pump(new NetSession[] { host, a, b, active });
            Assert.AreEqual(3, active.LocalSeat);
            for (int i = 0; i < 6; i++)
            {
                now += NetSession.PulseInterval;
                Pump(new NetSession[] { host, active });
            }
            Pump(new NetSession[] { a, b, host, active });
            Assert.AreEqual(2, host.Seats.Count);
            Assert.AreEqual("C", host.Seats[1].name);
            Assert.AreEqual(1, active.LocalSeat);
            Assert.AreEqual(ClientSession.DisconnectCause.LinkTimeout, a.DisconnectedBy);
            Assert.IsTrue(b.IsClosed);
            Assert.IsFalse(active.IsClosed);
            Assert.AreEqual("", Warning(host));
        }

        [Test]
        public void SilentGuestBecomesBotAndCanReturnWithoutWaitingForSocketClose()
        {
            double now = 0;
            string key = ReconnectCredentialCache.NewKey();
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var first = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now, key);
            var all = new NetSession[] { host, first };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            for (now = NetSession.PulseInterval; now <= NetSession.LinkTimeout; now += NetSession.PulseInterval)
                host.Poll();
            Assert.IsTrue(host.Seats[1].isBot);
            Assert.IsFalse(host.Seats[1].connected);
            using var back = new ClientSession(hub.Connect(), LoadSmall, "Return", () => now, key);
            Pump(new NetSession[] { host, back, first });
            Assert.IsFalse(first.HostEndedMatch);
            Assert.IsTrue(first.IsClosed);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.IsFalse(host.Seats[1].isBot);
            Assert.AreEqual(Json(host.Game), Json(back.Game));
            first.Dispose();
            now += NetSession.PulseInterval;
            Pump(new NetSession[] { host, back });
            Assert.IsTrue(host.Seats[1].connected);
            Assert.IsFalse(back.IsClosed);
        }

        [Test]
        public void DuplicateOrForeignPulsesCannotHideLostHost()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            Pump(new NetSession[] { host, guest });
            using var other = hub.Connect();
            int closed = 0;
            guest.Closed += _ => closed++;
            void Signal(INetTransport sender, int number) => sender.Send(guest.Transport.LocalId,
                NetCodec.Encode(new NetMessage { type = NetMessage.Pulse, sequence = number }));
            Signal(host.Transport, 2);
            guest.Poll();
            for (now = NetSession.PulseInterval; now < NetSession.LinkTimeout; now += NetSession.PulseInterval)
                guest.Poll();
            Signal(host.Transport, 1);
            Signal(host.Transport, 2);
            Signal(other, 3);
            guest.Poll();
            Signal(host.Transport, 4);
            guest.Poll();
            Assert.AreEqual(1, closed);
            Assert.IsTrue(guest.IsClosed);
            Assert.AreEqual(ClientSession.DisconnectCause.LinkTimeout, guest.DisconnectedBy);
            Assert.AreEqual(0, guest.LinkWarningSeconds);
        }

        // Hold only roster packets. Hello, Start, pulses and normal game traffic
        // still run through the production client and host sessions.
        sealed class RosterWire : INetTransport
        {
            readonly LoopbackTransport _wire;
            public int Drop;
            public bool LegacyStart;
            public readonly List<NetMessage> Packets = new List<NetMessage>();

            public RosterWire(LoopbackTransport wire)
            {
                _wire = wire;
                wire.Received += (peer, data) =>
                {
                    var packet = NetCodec.Decode(data);
                    if (LegacyStart && packet.type == NetMessage.Start)
                    {
                        packet.liveReceipts = false;
                        data = NetCodec.Encode(packet);
                    }
                    Packets.Add(packet);
                    if (packet.type == NetMessage.Seats && Drop > 0) { Drop--; return; }
                    Received?.Invoke(peer, data);
                };
            }

            public event Action<ulong, byte[]> Received;
            public event Action Ready { add => _wire.Ready += value; remove => _wire.Ready -= value; }
            public event Action<ulong> PeerConnected { add => _wire.PeerConnected += value; remove => _wire.PeerConnected -= value; }
            public event Action<ulong> PeerDisconnected { add => _wire.PeerDisconnected += value; remove => _wire.PeerDisconnected -= value; }
            public event Action<string> Failed { add => _wire.Failed += value; remove => _wire.Failed -= value; }
            public bool IsHost => false;
            public ulong LocalId => _wire.LocalId;
            public ulong HostId => _wire.HostId;
            public bool IsReady => _wire.IsReady;
            public string Kind => _wire.Kind;
            public string ConnectHint => "";
            public bool CanInvite => false;
            public void Invite() { }
            public void SetJoinable(bool joinable) { }
            public void Send(ulong peer, byte[] data) => _wire.Send(peer, data);
            public void Poll() => _wire.Poll();
            public void Dispose() => _wire.Dispose();
        }

        [TestCase(1)]
        [TestCase(2)]
        public void IdleRosterRepairsLostTakeoverAndReturnWithoutHistoryOrDuplicateEvents(int losses)
        {
            double now = 0;
            var hub = new LoopbackHub();
            string key = ReconnectCredentialCache.NewKey();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var player = new ClientSession(hub.Connect(), LoadSmall, "Player", () => now, key);
            var wire = new RosterWire(hub.Connect());
            using var observer = new ClientSession(wire, LoadSmall, "Observer", () => now);
            var all = new NetSession[] { host, player, observer };
            Pump(all);
            host.AddBot(1);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            int updates = 0;
            observer.SeatsChanged += () => updates++;
            var initial = observer.Game;
            wire.Drop = losses;
            player.Transport.Dispose();
            var active = new NetSession[] { host, observer };
            Pump(active);
            Assert.IsFalse(observer.Seats[1].isBot);
            for (int i = 0; i < losses; i++)
            {
                now += NetSession.PulseInterval;
                Pump(active);
            }
            Assert.IsTrue(observer.Seats[1].isBot);
            Assert.IsFalse(observer.Seats[1].connected);
            Assert.AreEqual(1, updates);
            var old = wire.Packets.Last(p => p.type == NetMessage.Seats);
            Assert.AreEqual(0, old.commands?.Length ?? 0);
            StringAssert.DoesNotContain(key, JsonUtility.ToJson(old));
            Assert.IsTrue(string.IsNullOrEmpty(old.moveId));

            wire.Drop = 1;
            using var back = new ClientSession(hub.Connect(), LoadSmall, "Back", () => now, key,
                host.MatchId, 1) { Outfit = "hat=new" };
            active = new NetSession[] { host, observer, back };
            Pump(active, 5);
            Assert.IsTrue(observer.Seats[1].isBot);
            now += NetSession.PulseInterval;
            Pump(active);
            Assert.AreEqual("hat=new", observer.Seats[1].outfit);
            Assert.IsFalse(observer.Seats[1].isBot);
            Assert.AreEqual(2, updates);
            int packets = wire.Packets.Count(p => p.type == NetMessage.Seats);
            now += NetSession.PulseInterval;
            Pump(active);
            Assert.AreEqual(packets, wire.Packets.Count(p => p.type == NetMessage.Seats));
            Assert.IsFalse(wire.Packets.Any(p => p.type == NetMessage.Sync));
            Assert.AreSame(initial, observer.Game);
            Assert.IsEmpty(observer.Game.History);

            // Replay old and duplicate packets, then advance history with an older roster.
            host.Transport.Send(wire.LocalId, NetCodec.Encode(old));
            host.Transport.Send(wire.LocalId, NetCodec.Encode(wire.Packets.Last(p => p.type == NetMessage.Seats)));
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            old.type = NetMessage.Sync;
            old.start = host.Game.StartInfo;
            old.commands = host.Game.History.ToArray();
            host.Transport.Send(wire.LocalId, NetCodec.Encode(old));
            observer.Poll();
            Assert.AreEqual(1, observer.Game.History.Count);
            Assert.IsFalse(observer.Seats[1].isBot);
            Assert.IsTrue(observer.Seats[3].isBot);
            Assert.AreEqual(2, updates);
        }

        [TestCase("legacy")]
        [TestCase("wrong-match")]
        [TestCase("invalid-seat")]
        [TestCase("missing-revision")]
        public void RosterUpdatesRespectStartCapabilitiesAndOwnSeat(string mode)
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var first = new ClientSession(hub.Connect(), LoadSmall, "First");
            using var second = new ClientSession(hub.Connect(), LoadSmall, "Second");
            var all = new NetSession[] { host, first, second };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            var old = new LoopbackHub();
            using var raw = old.CreateHost();
            using var guest = new ClientSession(old.Connect(), LoadSmall, "Guest");
            guest.Poll();
            void Reply(NetMessage message)
            {
                raw.Send(guest.Transport.LocalId, NetCodec.Encode(message));
                guest.Poll();
            }
            bool legacy = mode == "legacy";
            Reply(new NetMessage
            {
                type = NetMessage.Start, matchId = host.MatchId, seat = 1, start = host.Game.StartInfo,
                map = "small", seats = host.Seats.ToArray(), rosterRevision = legacy ? 0 : 1
            });
            Assert.IsTrue(guest.InGame);
            int updates = 0;
            guest.SeatsChanged += () => updates++;
            var seats = guest.Seats.ToArray();
            seats[2] = new NetSeat { isBot = true, connected = false };
            if (mode == "invalid-seat") seats[1] = seats[2];
            Reply(new NetMessage
            {
                type = NetMessage.Seats, seats = seats,
                matchId = legacy ? null : mode == "wrong-match" ? Guid.NewGuid().ToString("N") : host.MatchId,
                rosterRevision = legacy || mode == "missing-revision" ? 0 : 2
            });
            Assert.AreEqual(legacy ? 1 : 0, updates);
            Assert.AreEqual(legacy, guest.Seats[2].isBot);
            Assert.IsFalse(guest.Seats[1].isBot);
            if (legacy) return;
            seats[1] = host.Seats[1];
            Reply(new NetMessage { type = NetMessage.Seats, seats = seats, matchId = host.MatchId, rosterRevision = 2 });
            Assert.AreEqual(1, updates);
            Assert.IsTrue(guest.Seats[2].isBot);
        }

        [Test]
        public void HeartbeatDoesNotAcknowledgeOrResubmitPendingMove()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            var all = new NetSession[] { host, guest };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            Assert.IsTrue(host.Perform(g => SelectStartingContracts(g, 0)).Success);
            Pump(all);
            int submits = 0;
            host.Transport.Received += (_, data) => { if (NetCodec.Decode(data).type == NetMessage.Submit) submits++; };
            Assert.IsTrue(guest.Perform(g => SelectStartingContracts(g, 1)).Success);
            for (int i = 1; i <= 3; i++)
            {
                now += ClientRecovery.TimeoutSeconds;
                host.Transport.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    { type = NetMessage.Pulse, sequence = i, from = 2 }));
                guest.Poll();
                Assert.IsTrue(guest.HasUnconfirmedMove);
            }
            Assert.AreEqual(ClientSession.DisconnectCause.HistoryTimeout, guest.DisconnectedBy);
            host.Poll();
            Assert.AreEqual(1, submits);
        }

        [Test]
        public void HistoryHintRequestsOneSnapshotWithoutApplyingAnyMove()
        {
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest");
            var all = new NetSession[] { host, guest };
            Pump(all);
            host.StartGame(Start(host, 9), "small", 0);
            Pump(all);
            int requests = 0;
            host.Transport.Received += (_, data) => { if (NetCodec.Decode(data).type == NetMessage.SyncRequest) requests++; };
            for (int i = 1; i <= 3; i++)
                host.Transport.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    { type = NetMessage.Pulse, sequence = i, from = 1 }));
            guest.Poll();
            Assert.IsTrue(guest.Synchronizing);
            Assert.AreEqual(0, guest.Game.History.Count);
            Pump(all);
            Assert.AreEqual(1, requests);
            Assert.IsFalse(guest.AwaitingHost);
            Assert.AreEqual(Json(host.Game), Json(guest.Game));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LocalSuspendAllowsOneRoundTripWithoutUnboundedExtensions(bool resumes)
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), LoadSmall, "Guest", () => now);
            var pair = new NetSession[] { host, guest };
            Pump(pair);
            now = 90;
            guest.Poll();
            Assert.IsFalse(guest.IsClosed);
            Assert.AreEqual(2 * NetSession.PulseInterval, guest.LinkWarningSeconds);
            if (resumes)
            {
                Pump(pair);
                Assert.AreEqual(0, guest.LinkWarningSeconds);
                Assert.IsFalse(guest.IsClosed);
                Assert.AreEqual(2, host.Seats.Count);
            }
            else
            {
                now += 90;
                guest.Poll();
                Assert.IsTrue(guest.IsClosed);
            }
        }

        [Test]
        public void LegacyGuestDoesNotReceiveSignalsOrExpire()
        {
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), LoadSmall, "Host", () => now);
            using var wire = hub.Connect();
            wire.Send(host.Transport.LocalId, NetCodec.Encode(new NetMessage
            {
                type = NetMessage.Hello, name = "Old", version = NetCodec.ProtocolVersion,
                reconnectKey = ReconnectCredentialCache.NewKey()
            }));
            var replies = new List<NetMessage>();
            wire.Received += (_, data) => replies.Add(NetCodec.Decode(data));
            host.Poll();
            host.StartGame(Start(host, 7), "small", 0);
            now = 3600;
            host.Poll();
            wire.Poll();
            Assert.AreEqual(2, replies.Count);
            Assert.IsTrue(replies.All(m => !m.heartbeat));
            Assert.AreEqual(0, host.SeatWarningSeconds(1));
            Assert.IsFalse(host.Seats[1].isBot);
        }

        [Test]
        public void ClosedHostCannotPerformOrChangeLobby()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Host");
            host.Dispose();
            host.AddBot(0);
            Assert.AreEqual(1, host.Seats.Count);
            Assert.IsFalse(host.Perform(g => g.Pass()).Success);
        }

        [Test]
        public void HostLeaves_ClientIsClosedWithMessage()
        {
            var hub = new LoopbackHub();
            var host = new HostSession(hub.CreateHost(), LoadSmall, "Хост");
            var client = new ClientSession(hub.Connect(), LoadSmall, "Клиент");
            Pump(new NetSession[] { host, client });
            string closed = null;
            client.Closed += text => closed = text;
            host.Dispose();
            Pump(new NetSession[] { client });
            Assert.IsNotNull(closed);
            Assert.IsTrue(client.IsClosed);
        }
    }
}
