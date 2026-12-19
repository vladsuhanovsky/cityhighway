using System;
using CityHighways.Presentation;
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
