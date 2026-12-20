using System;
using CityHighways.Presentation;
using CityHighways.Net;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class StatsIdentityTests
    {
        [Test]
        public void LegacyBookGetsStableLocalIdAcrossRenameAndReload()
        {
            var book = new ProfileBook { active = "Before" };
            book.profiles.Add(new PlayerProfile { name = "Before", games = 8 });
            Profiles.SelectPrimary(book);
            string id = book.playerId;
            Assert.IsTrue(Guid.TryParseExact(id, "N", out _));
            book.active = book.profiles[0].name = "After";
            var restored = JsonUtility.FromJson<ProfileBook>(JsonUtility.ToJson(book));
            Profiles.SelectPrimary(restored);
            Assert.AreEqual(id, restored.playerId);
            Assert.AreEqual(8, restored.profiles[0].games);
            StringAssert.DoesNotContain(id, JsonUtility.ToJson(restored.profiles[0]));
        }

        [TestCase(0)]
        [TestCase(2)]
        public void OnlyTheOwnerSeatGetsAnId(int owner)
        {
            var book = new ProfileBook();
            string id = Profiles.EnsurePlayerId(book);
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(i == owner ? id : "", StatsLog.OwnerId(book, owner, i));
            Assert.AreEqual("", StatsLog.OwnerId(book, -1, 0));
        }

        [Test]
        public void NamesCannotMergeOwnerGuestBotOrLegacyRows()
        {
            var owner = new PlayerStat { kind = "human", name = "Alex", playerId = "owner" };
            var guest = new PlayerStat { kind = "human", name = "Alex", guest = true, seat = 1 };
            var legacy = JsonUtility.FromJson<PlayerStat>("{\"kind\":\"human\",\"name\":\"Alex\"}");
            var bot = new PlayerStat { kind = "smart", name = "Alex" };
            CollectionAssert.AllItemsAreUnique(new[] { StatsLog.Identity(owner), StatsLog.Identity(guest),
                StatsLog.Identity(legacy), StatsLog.Identity(bot) });
            string key = StatsLog.Identity(owner);
            owner.name = "Renamed";
            Assert.AreEqual(key, StatsLog.Identity(owner));
            owner.playerId = "another";
            Assert.AreNotEqual(key, StatsLog.Identity(owner));
        }

        [TestCase("human", true)]
        [TestCase("smart", false)]
        [TestCase("random", false)]
        public void LoadedGuestsAndBotsCannotClaimOwnerHistory(string kind, bool guest)
        {
            var owner = new PlayerStat { kind = "human", name = "Alex", playerId = "owner",
                achievements = new[] { "First" } };
            var other = new PlayerStat { kind = kind, guest = guest, name = "Alex", seat = 1,
                playerId = owner.playerId, achievements = owner.achievements, total = 42 };
            Assert.AreNotEqual(StatsLog.Identity(owner), StatsLog.Identity(other));
            var game = new GameStat { results = new[] { owner, other } };
            Assert.IsTrue(StatsLog.PrepareLoadedGame(game));
            Assert.AreEqual("owner", owner.playerId);
            CollectionAssert.AreEqual(new[] { "First" }, owner.achievements);
            Assert.IsEmpty(other.playerId);
            Assert.IsEmpty(other.achievements);
            Assert.AreEqual(42, other.total);
        }

        [Test]
        public void LegacyAchievementsSurviveAndIncompleteMatchesAreSkipped()
        {
            var legacy = new PlayerStat { kind = "human", name = "Alex", playerId = " ",
                achievements = new[] { "First" } };
            Assert.IsFalse(StatsLog.PrepareLoadedGame(null));
            Assert.IsFalse(StatsLog.PrepareLoadedGame(new GameStat { results = new PlayerStat[0] }));
            Assert.IsFalse(StatsLog.PrepareLoadedGame(new GameStat { results = new[] { legacy, null } }));
            Assert.IsTrue(StatsLog.PrepareLoadedGame(new GameStat { results = new[] { legacy } }));
            Assert.AreEqual("legacy:Alex", StatsLog.Identity(legacy));
            CollectionAssert.AreEqual(new[] { "First" }, legacy.achievements);
        }

        [Test]
        public void ReconnectedOwnerKeepsHistoryEvenWithStaleBotSlot()
        {
            var setup = new GameSetup();
            setup.players.Clear();
            setup.players.Add(new PlayerSlot("Alex", true));
            var seats = new[] { new NetSeat { isBot = true } };
            var row = new PlayerStat { kind = StatsLog.ResultKind(setup, 0, seats, 0),
                playerId = "owner", achievements = new[] { "First" } };
            Assert.IsTrue(StatsLog.PrepareLoadedGame(new GameStat { results = new[] { row } }));
            Assert.AreEqual("id:owner", StatsLog.Identity(row));
            Assert.AreEqual(1, row.achievements.Length);
            Assert.AreEqual("smart", StatsLog.ResultKind(setup, 0, null, -1));
        }

        [TestCase(true, "peer", 0, "human")]
        [TestCase(false, "peer", 0, "human")]
        [TestCase(true, "", 1, "random")]
        [TestCase(true, "", 0, "smart")]
        public void TemporaryBotAndPermanentBotsHaveDistinctHistory(bool bot, string peer, int level, string expected)
        {
            var seats = new[] { new NetSeat { isBot = bot, peer = peer, botLevel = level } };
            Assert.AreEqual(expected, StatsLog.ResultKind(null, 0, seats, 1));
        }

        [Test]
        public void SameNameGuestsAtDifferentSeatsStaySeparate()
        {
            var row = new PlayerStat { kind = "human", guest = true, seat = 1, name = "Alex" };
            string key = StatsLog.Identity(row);
            row.seat++;
            Assert.AreNotEqual(key, StatsLog.Identity(row));
        }
    }
}
