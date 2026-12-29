using System;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class OnlineMapReturnTests
    {
        sealed class TestStore : IReconnectStore, IReturnCardStore
        {
            string _key, _target, _scope, _card;
            public bool Drop;
            public int Writes;
            public void Write(string target, string value) { _target = target; _key = value; }
            public string Read(string target) => target == _target ? _key : null;
            public void WriteCard(string target, string value)
            {
                Writes++;
                if (Drop) return;
                _scope = target;
                _card = value;
            }
            public string ReadCard(string target) => target == _scope ? _card : null;
            public void RemoveCard(string target) { if (target == _scope) _card = null; }
        }

        [TestCase("moscow", false)]
        [TestCase("amsterdam", false)]
        [TestCase("chongqing", false)]
        [TestCase("moscow", true)]
        [TestCase("amsterdam", true)]
        [TestCase("chongqing", true)]
        public void TcpObserversSeeBotAndReturnBeforeTheFirstMove(string city, bool stepAway)
        {
            string path = "CityHighways/Maps/" + city;
            var wire = TcpTransport.HostLoopback();
            string address = wire.HostAddresses.Single();
            using var host = new HostSession(wire, CityHighwaysApp.LoadMap, "Host");
            string key = ReconnectCredentialCache.NewKey();
            using var player = new ClientSession(TcpTransport.Connect(address), CityHighwaysApp.LoadMap,
                "Player", reconnectKey: key);
            void Until(Func<bool> done, params ClientSession[] guests)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (!done() && timer.Elapsed.TotalSeconds < 6)
                {
                    host.Poll();
                    foreach (var guest in guests) guest.Poll();
                    System.Threading.Thread.Sleep(1);
                }
                Assert.IsTrue(done());
            }
            Until(() => player.Joined, player);
            using var observer = new ClientSession(TcpTransport.Connect(address), CityHighwaysApp.LoadMap, "Observer");
            Until(() => observer.Joined && player.Seats.Count == 3, player, observer);
            host.StartGame(new GameStartInfo
            {
                players = host.Seats.Select(s => s.name).ToArray(), characters = new int[3],
                seed = 42, config = new GameConfig()
            }, path, 0);
            Until(() => player.InGame && observer.InGame, player, observer);
            // Exercise a silently dropped first write at zero actions, then
            // restore a fresh client from the saved card without another move.
            var profile = new PlayerProfile { campaignId = Guid.NewGuid().ToString("N") };
            var route = new OnlineMatchReturn.Route(profile, "local:" + profile.campaignId, "", "lan:" + address);
            var store = new TestStore { Drop = true };
            var keys = new ReconnectCredentialCache(store);
            Assert.IsTrue(keys.CommitStarted(profile, route.Owner, "", route.Destination, key));
            var shelf = new OnlineReturnShelf(store, keys);
            shelf.Begin(route, player, 0, 0);
            Assert.IsFalse(shelf.Verified);
            Assert.IsNull(shelf.Load(profile, ""));
            store.Drop = false;
            shelf.Update(player, 29, 29);
            Assert.AreEqual(1, store.Writes);
            shelf.Update(player, 30, 30);
            Assert.IsTrue(shelf.Verified);
            shelf.Update(player, 61, 61);
            Assert.AreEqual(2, store.Writes);
            if (stepAway)
            {
                var carried = shelf.StepAway(player, profile, "", 65, 65);
                Assert.NotNull(carried);
                Assert.IsTrue(carried.SteppedAway);
                Assert.IsFalse(carried.SessionOnly);
                Assert.AreEqual(player.LocalSeat, carried.Seat);
                shelf.End(false); // CloseNet after returning to the menu.
            }
            else shelf.End(true);
            var restarted = new OnlineReturnShelf(store, new ReconnectCredentialCache(store));
            var offer = restarted.Load(profile, "");
            Assert.NotNull(offer);
            var board = observer.Game;
            int events = 0;
            observer.SeatsChanged += () => events++;
            if (stepAway) player.Dispose();
            else player.Transport.Dispose();
            Until(() => OnlineSeatIndicator.Covered(observer.Seats[1]), observer);
            using var back = new ClientSession(TcpTransport.Connect(address), CityHighwaysApp.LoadMap, "Player",
                reconnectKey: restarted.ResumeSeat(profile, "", offer), returnMatchId: offer.MatchId, returnSeat: offer.Seat) { Outfit = "hat=new" };
            Until(() => back.InGame && observer.Seats[1].connected, back, observer);
            Assert.IsTrue(offer.Continues(back));
            Assert.AreEqual("hat=new", observer.Seats[1].outfit);
            Assert.AreEqual(2, events);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.AreEqual(path, back.MapPath);
            Assert.AreSame(board, observer.Game);
            Assert.IsEmpty(board.History);
            Assert.AreEqual(host.MatchId, back.MatchId);

            // The returning player sees a rotated city, the other client stays
            // on a tilted table. Both must apply the same next commands.
            var rotated = new BoardLayout(back.Map) { GroundQuads = true };
            rotated.SetPerspective(true, 42, 90);
            rotated.Fit(new Rect(0, 0, 1280, 720), 1);
            var tilted = new BoardLayout(observer.Map);
            tilted.Fit(new Rect(0, 0, 1440, 810), 1);
            Assert.AreNotEqual(rotated.LocationPosition(back.Map.Locations[0].Id), tilted.LocationPosition(back.Map.Locations[0].Id));
            ActionResult Keep(Game g, int seat) => g.KeepInitialContracts(seat,
                g.Players[seat].PendingContracts.Take(2).Select(contract => contract.Id).ToList());
            Assert.IsTrue(host.Perform(g => Keep(g, 0)).Success);
            Until(() => back.Game.History.Count == 1 && board.History.Count == 1, back, observer);
            Assert.IsTrue(back.Perform(g => Keep(g, 1)).Success);
            Until(() => !back.AwaitingHost && board.History.Count == 2, back, observer);
            Assert.AreEqual(JsonUtility.ToJson(host.Game.CreateSave()), JsonUtility.ToJson(back.Game.CreateSave()));
            Assert.AreEqual(JsonUtility.ToJson(host.Game.CreateSave()), JsonUtility.ToJson(board.CreateSave()));
        }
    }
}
