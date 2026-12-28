using System;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public sealed class ParisPixelBoardTests
    {
        [Test]
        public void OnlyTheOfficialParisResourceGetsTheTrial()
        {
            var selected = GameSetup.Maps.Where(m => ParisPixelBoard.Supports(m.Path)).ToArray();
            Assert.AreEqual(1, selected.Length);
            Assert.AreEqual("Paris", selected[0].EnglishTitle);
            Assert.IsFalse(ParisPixelBoard.Supports("Workshop/Maps/paris"));
            Assert.IsFalse(ParisPixelBoard.Supports("Париж"));
            Assert.IsFalse(ParisPixelBoard.Supports(null));
        }

        [Test]
        public void PixelArtReusesPointTexturesWithoutAlteringTheGameOrRandomStream()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var game = new Game(map, new[] { "A", "B" }, new GameConfig(), 42);
            string before = JsonUtility.ToJson(game.CreateSave());
            var state = UnityEngine.Random.state;
            var terrain = ParisPixelBoard.Background(map);
            Assert.AreEqual(FilterMode.Point, terrain.filterMode);
            Assert.AreEqual(TextureWrapMode.Clamp, terrain.wrapMode);
            Assert.AreEqual(1, terrain.mipmapCount);
            Assert.AreSame(terrain, ParisPixelBoard.Background(map));
            foreach (var group in map.Roads.GroupBy(r => r.Resource))
            {
                var surface = ParisPixelBoard.Surface(group.First());
                Assert.AreEqual(FilterMode.Point, surface.filterMode);
                foreach (var road in group) Assert.AreSame(surface, ParisPixelBoard.Surface(road));
            }
            Assert.AreEqual(state, UnityEngine.Random.state);
            Assert.AreEqual(before, JsonUtility.ToJson(game.CreateSave()));
        }

        [Test]
        public void TcpParisObserversSeeBotAndReturnBeforeTheFirstMove()
        {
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
            }, ParisPixelBoard.Path, 0);
            Until(() => player.InGame && observer.InGame, player, observer);
            var board = observer.Game;
            int events = 0;
            observer.SeatsChanged += () => events++;
            player.Transport.Dispose();
            Until(() => OnlineSeatIndicator.Covered(observer.Seats[1]), observer);
            using var back = new ClientSession(TcpTransport.Connect(address), CityHighwaysApp.LoadMap, "Player",
                reconnectKey: key, returnMatchId: host.MatchId, returnSeat: 1) { Outfit = "hat=new" };
            Until(() => back.InGame && observer.Seats[1].connected, back, observer);
            Assert.AreEqual("hat=new", observer.Seats[1].outfit);
            Assert.AreEqual(2, events);
            Assert.AreEqual(1, back.LocalSeat);
            Assert.AreEqual(ParisPixelBoard.Path, back.MapPath);
            Assert.AreSame(board, observer.Game);
            Assert.IsEmpty(board.History);
            Assert.AreEqual(host.MatchId, back.MatchId);
        }
    }
}
