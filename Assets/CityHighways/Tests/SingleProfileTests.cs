using System.IO;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class SingleProfileTests
    {
        [TestCase(0, false, false)]
        [TestCase(1, true, false)]
        [TestCase(-1, true, true)]
        public void LocalSeat(int expected, bool firstBot, bool secondBot)
        {
            var setup = new GameSetup();
            setup.players.Clear();
            setup.players.Add(new PlayerSlot { name = "Same", isBot = firstBot });
            setup.players.Add(new PlayerSlot { name = "Same", isBot = secondBot });
            Assert.AreEqual(expected, Profiles.ProgressSeat(setup));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void NetworkSeatNeverFallsBackToFirstLocal(int seat)
        {
            Assert.AreEqual(seat, Profiles.ProgressSeat(new GameSetup(), seat));
        }

        [Test]
        public void LegacySelectionIsStableAndDoesNotPoolRewards()
        {
            var book = new ProfileBook { active = " OWNER " };
            var guest = new PlayerProfile { name = "Guest", wallet = 99 };
            var owner = new PlayerProfile { name = "Owner", wallet = 7, games = 12 };
            book.profiles.Add(guest);
            book.profiles.Add(owner);
            Profiles.SelectPrimary(book);
            Profiles.SelectPrimary(book);
            Assert.AreEqual(1, book.profiles.Count);
            Assert.AreSame(owner, book.profiles[0]);
            Assert.AreEqual("Owner", book.active);
            Assert.AreEqual(7, owner.wallet);
            Assert.AreEqual(12, owner.games);
            Assert.AreEqual(1, book.archivedProfiles.Count);
            Assert.AreSame(guest, book.archivedProfiles[0]);
        }

        [Test]
        public void MalformedEntryStopsMigrationBeforeMutation()
        {
            var book = new ProfileBook();
            book.profiles.Add(new PlayerProfile());
            book.profiles.Add(null);
            Assert.Throws<InvalidDataException>(() => Profiles.SelectPrimary(book));
            Assert.AreEqual(2, book.profiles.Count);
        }
    }
}
