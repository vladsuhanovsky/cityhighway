using System.IO;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class SingleProfileTests
    {
        [Test]
        public void ClassicLessonShowsOwnerWithoutGrantingMatchRewards()
        {
            var lesson = GameSetup.CreateTutorial("Owner", false);
            Assert.AreEqual(0, Profiles.ProgressSeat(lesson));
            Assert.AreEqual(-1, Profiles.RewardSeat(lesson));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void OnlyRegularMatchesRewardTheOwner(bool magnate, bool cooperative)
        {
            var setup = new GameSetup { magnate = magnate, cooperative = cooperative };
            setup.players.Clear();
            setup.players.Add(new PlayerSlot { isBot = true });
            setup.players.Add(new PlayerSlot { name = "Owner" });
            setup.players.Add(new PlayerSlot { name = "Guest" });
            Assert.AreEqual(1, Profiles.RewardSeat(setup));
            setup.practice = true;
            Assert.AreEqual(-1, Profiles.RewardSeat(setup));
            setup.practice = false;
            setup.campaignMission = "mission";
            Assert.AreEqual(-1, Profiles.RewardSeat(setup));
        }

        [Test]
        public void OnlineRewardsUseLocalSeatOnly()
        {
            var setup = new GameSetup();
            Assert.AreEqual(2, Profiles.RewardSeat(setup, 2));
            Assert.AreEqual(-1, Profiles.RewardSeat(setup, -1));
            setup.practice = true;
            Assert.AreEqual(-1, Profiles.RewardSeat(setup, 2));
        }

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
        public void LegacyBackupPreservesBytesAndNeverReplacesPreviousCopy()
        {
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path = Path.Combine(root, "profiles.json");
                File.WriteAllText(path, "{\"profiles\":[],\"unknown\":42}");
                var original = File.ReadAllBytes(path);
                string first = Profiles.BackUpLegacyBook(path);
                CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
                File.WriteAllText(path, "{}");
                string next = Profiles.BackUpLegacyBook(path);
                Assert.AreNotEqual(first, next);
                CollectionAssert.AreEqual(original, File.ReadAllBytes(first));
                Assert.AreEqual("{}", File.ReadAllText(next));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void MissingMigrationSourceDoesNotCreateAnEmptyBackup()
        {
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                Assert.Throws<FileNotFoundException>(() => Profiles.BackUpLegacyBook(Path.Combine(root, "missing.json")));
                Assert.IsEmpty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void UnityRoundTripKeepsOwnerAndArchiveSeparate()
        {
            var book = new ProfileBook { active = "B" };
            book.profiles.Add(new PlayerProfile { name = "A", wallet = 99, steamId = "old" });
            var owner = new PlayerProfile { name = "B", wallet = 6, games = 9, wins = 3,
                campaignId = "campaign", outfit = "top=top_vest", pendingCloudRevision = "pending" };
            owner.owned.Add("top_vest");
            owner.achievements.Add("first_win");
            owner.history.Add(new WalletEntry { amount = 6, source = "game" });
            book.profiles.Add(owner);
            Profiles.SelectPrimary(book);
            var copy = UnityEngine.JsonUtility.FromJson<ProfileBook>(UnityEngine.JsonUtility.ToJson(book));
            Profiles.SelectPrimary(copy);
            Assert.AreEqual(1, copy.profiles.Count);
            var restored = copy.profiles[0];
            Assert.AreEqual("B", copy.active);
            Assert.AreEqual(6, restored.wallet);
            Assert.AreEqual(9, restored.games);
            Assert.AreEqual(3, restored.wins);
            Assert.AreEqual("campaign", restored.campaignId);
            Assert.AreEqual("pending", restored.pendingCloudRevision);
            Assert.AreEqual(owner.outfit, restored.outfit);
            CollectionAssert.AreEqual(owner.owned, restored.owned);
            CollectionAssert.AreEqual(owner.achievements, restored.achievements);
            Assert.AreEqual(6, restored.history[0].amount);
            Assert.AreEqual(1, copy.archivedProfiles.Count);
            Assert.AreEqual(99, copy.archivedProfiles[0].wallet);
            Assert.AreEqual("old", copy.archivedProfiles[0].steamId);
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
