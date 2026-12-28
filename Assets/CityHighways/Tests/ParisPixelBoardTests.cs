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
        public void ParisSitesHaveRealDepthAndKeepThePlannedCityClear()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var zones = new System.Collections.Generic.List<CityPlanner.ExclusionZone>();
            ParisPixelCity.Reserve(zones);
            var plan = CityPlanner.Build(map, exclusionZones: zones, useActiveRelief: false,
                extraParks: ParisPixelCity.Parks());
            var builder = new MeshBuilder();
            Assert.AreEqual(9, zones.Count);
            foreach (var site in ParisPixelCity.Sites)
            {
                Assert.NotNull(map.GetDistrict(site.District), site.Name);
                builder.Clear();
                ParisPixelCity.BuildSite(builder, site, out var center);
                var mesh = builder.ToMesh(site.Name);
                try
                {
                    Assert.Greater(mesh.bounds.size.y, .06f, site.Name);
                    Assert.AreEqual(site.Width, mesh.bounds.size.x, .002f, site.Name);
                    Assert.AreEqual(site.Depth, mesh.bounds.size.z, .002f, site.Name);
                    Assert.AreEqual(site.Center.x / CityPlanner.FieldW, BoardLayout.MapOf(center).x, .0001f);
                    Assert.AreEqual(site.Center.y / CityPlanner.FieldH, BoardLayout.MapOf(center).y, .0001f);
                    Assert.IsTrue(mesh.uv.All(uv => uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1));
                    Assert.IsFalse(plan.Buildings.Any(b => Vector2.Distance(b.Center, site.Center) < site.Radius));
                    Assert.IsFalse(plan.Trees.Any(t => Vector2.Distance(t.At, site.Center) < site.Radius));
                }
                finally { UnityEngine.Object.DestroyImmediate(mesh); }
            }
        }

        [Test]
        public void TiltedAndThreeDimensionalTexturesAreIndependentOfTheFlatPreview()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var flat = ParisPixelBoard.Background(map);
            var streets = ParisPixelBoard.StreetsOnly(map);
            var ground = ParisPixelBoard.Paving(map);
            var paint = ParisPixelCity.Atlas(false);
            var lamps = ParisPixelCity.Atlas(true);
            try
            {
                Assert.AreNotSame(flat, streets);
                Assert.AreSame(streets, ParisPixelBoard.StreetsOnly(map));
                Assert.AreNotSame(streets, ground);
                Assert.AreEqual(flat.width, ground.width);
                Assert.AreEqual(flat.height, streets.height);
                Assert.AreEqual(lamps.width, paint.width);
                Assert.AreEqual(lamps.height, paint.height);
                foreach (var texture in new[] { streets, ground, paint, lamps })
                {
                    Assert.AreEqual(FilterMode.Point, texture.filterMode);
                    Assert.AreEqual(TextureWrapMode.Clamp, texture.wrapMode);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(ground);
                UnityEngine.Object.DestroyImmediate(paint);
                UnityEngine.Object.DestroyImmediate(lamps);
            }
            Assert.AreSame(flat, ParisPixelBoard.Background(map));
        }

        [Test]
        public void ParisParksUseSharedCentresAndRetainTheOrdinaryCityPlan()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var zones = new System.Collections.Generic.List<CityPlanner.ExclusionZone>();
            ParisPixelCity.Reserve(zones);
            var baseline = CityPlanner.Build(map, useActiveRelief: false);
            var pixel = CityPlanner.Build(map, exclusionZones: zones, useActiveRelief: false,
                extraParks: ParisPixelCity.Parks());
            foreach (var park in ParisPixelCity.Parks())
            {
                var centre = new Vector2(park.x, park.y);
                Assert.IsFalse(pixel.Buildings.Any(b => (b.Center - centre).magnitude < park.z));
                Assert.IsTrue(pixel.Trees.Any(t => (t.At - centre).magnitude < park.z));
            }
            var classic = CityPlanner.Build(map, useActiveRelief: false);
            CollectionAssert.AreEqual(baseline.Buildings.Select(b => b.Center), classic.Buildings.Select(b => b.Center));
            CollectionAssert.AreEqual(baseline.Trees.Select(t => t.At), classic.Trees.Select(t => t.At));
        }

        [Test]
        public void ParisBoatsHaveClearWaterOnBothProjections()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var smoothed = City3DScene.PreparedRiverLines(map).Single();
            var straight = map.Rivers[0].Select(p => BoardLayout.World(p.X, p.Y)).ToList();
            var bridges = map.Roads.Where(road => road.IsBridge).ToArray();
            Assert.IsNotEmpty(bridges);
            Assert.AreEqual(4, ParisPixelBoard.FerryStops.Length);
            foreach (var river in new[] { straight, smoothed })
            foreach (float stop in ParisPixelBoard.FerryStops)
            {
                var point = ParisPixelCity.RiverPoint(river, stop, out var tangent);
                Assert.AreEqual(stop, BoardLayout.MapOf(point).x, .0001f);
                Assert.AreEqual(1f, tangent.magnitude, .001f);
                foreach (var bridge in bridges)
                {
                    var a = map.GetLocation(bridge.A);
                    var b = map.GetLocation(bridge.B);
                    var origin = BoardLayout.World(a.X, a.Y);
                    var leg = BoardLayout.World(b.X, b.Y) - origin;
                    leg.y = 0;
                    var delta = point - origin;
                    delta.y = 0;
                    float t = Mathf.Clamp01(Vector3.Dot(delta, leg) / leg.sqrMagnitude);
                    Assert.Greater((delta - t * leg).magnitude, .36f, bridge.Id + " at " + stop);
                }
            }
        }

        [Test]
        public void QuayMeshAndRiverTextureStayIndependentOfGameRandomness()
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var river = City3DScene.PreparedRiverLines(map).Single();
            var state = UnityEngine.Random.state;
            var builder = new MeshBuilder();
            ParisPixelCity.Promenade(builder, river, map, .1425f, .03f, .005f);
            var mesh = builder.ToMesh("Paris quay test");
            var water = ParisPixelCity.Water();
            try
            {
                Assert.AreEqual(state, UnityEngine.Random.state);
                Assert.Greater(mesh.bounds.size.x, BoardLayout.WorldWidth * .90f);
                Assert.Greater(mesh.bounds.size.y, .13f);
                Assert.Less(mesh.vertexCount, 16000);
                Assert.IsTrue(mesh.uv.All(uv => uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1));
                Assert.AreEqual(FilterMode.Point, water.filterMode);
                Assert.AreEqual(TextureWrapMode.Repeat, water.wrapMode);
                Assert.AreEqual(1, water.mipmapCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(water);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void MansardsKeepTheirFootprintAndUseTheParisAtlas(int quality)
        {
            var b = new MeshBuilder();
            foreach (int seed in new[] { -431, 0, 72, 81 })
                ParisPixelCity.House(b, .14f, .10f, .16f, seed, quality);
            var mesh = b.ToMesh("Paris roofs test");
            try
            {
                Assert.AreEqual(.14f, mesh.bounds.size.x, .0001f);
                Assert.AreEqual(.10f, mesh.bounds.size.z, .0001f);
                Assert.GreaterOrEqual(mesh.bounds.max.y, .159f);
                Assert.IsTrue(mesh.uv.All(uv => uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1));
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        [TestCase(0, 0)]
        [TestCase(38, 45)]
        [TestCase(50, 180)]
        [TestCase(60, 315)]
        public void RoadTargetsFollowParisProjectionAtDifferentAngles(int pitch, int yaw)
        {
            var map = CityHighwaysApp.LoadMap(ParisPixelBoard.Path);
            var layout = new BoardLayout(map) { GroundQuads = true };
            layout.SetPerspective(pitch != 0, pitch, yaw);
            layout.Fit(new Rect(0, 0, 1440, 810), 1f);
            foreach (var road in map.Roads)
            {
                var segments = layout.GetSegments(road);
                var middle = segments[segments.Count / 2].Center;
                Assert.AreEqual(road.Id, layout.RoadAt(middle)?.Id, road.Id);
            }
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

            // The returning player sees a rotated city, the other client stays
            // on a tilted table. Both must apply the same next commands.
            var rotated = new BoardLayout(back.Map) { GroundQuads = true };
            rotated.SetPerspective(true, 42, 90);
            rotated.Fit(new Rect(0, 0, 1280, 720), 1);
            var tilted = new BoardLayout(observer.Map);
            tilted.Fit(new Rect(0, 0, 1440, 810), 1);
            Assert.AreNotEqual(rotated.LocationPosition("p23"), tilted.LocationPosition("p23"));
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
