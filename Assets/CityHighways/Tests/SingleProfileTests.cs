using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class SingleProfileTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void StyleChangesCommitOrRestoreOriginalLook(bool saved)
        {
            var profile = new PlayerProfile { wallet = 40, emblem = "emblem_gear" };
            profile.owned.Add("emblem_star");
            profile.owned.Add("emblem_gear");
            var owned = profile.owned;
            var history = profile.history;
            int writes = 0;
            string error = Profiles.EquipStyle(profile, ShopKind.Emblem, "emblem_star",
                () => { writes++; return saved; });
            Assert.AreEqual(saved, error == null);
            Assert.AreEqual(1, writes);
            Assert.AreEqual(saved ? "emblem_star" : "emblem_gear", profile.emblem);
            Assert.AreSame(owned, profile.owned);
            Assert.AreSame(history, profile.history);
            Assert.AreEqual(40, profile.wallet);
        }

        [Test]
        public void StyleRequiresOwnershipAndMatchingSlot()
        {
            var profile = new PlayerProfile();
            bool Save() => throw new IOException("Unexpected write");
            Assert.IsNotNull(Profiles.EquipStyle(profile, ShopKind.Emblem, "emblem_star", Save));
            profile.owned.Add("emblem_star");
            Assert.IsNotNull(Profiles.EquipStyle(profile, ShopKind.Frame, "emblem_star", Save));
            Assert.IsNotNull(Profiles.EquipStyle(profile, ShopKind.Emblem, "missing", Save));
            Assert.IsEmpty(profile.emblem);
            Assert.IsEmpty(profile.frame);
        }

        [Test]
        public void FailedGenderSwitchRestoresBothWardrobes()
        {
            var profile = new PlayerProfile
            {
                outfit = Outfit.DefaultFor(CharacterCatalog.Male).Serialize(),
                outfitAlt = Outfit.DefaultFor(CharacterCatalog.Female).Serialize()
            };
            var before = UnityEngine.JsonUtility.ToJson(profile);
            int writes = 0;
            Assert.IsNotNull(Profiles.ChangeGender(profile, CharacterCatalog.Female,
                () => { writes++; return false; }));
            Assert.AreEqual(1, writes);
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(profile));
        }

        [Test]
        public void ContainerCannotEquipUnownedOrMismatchedStyle()
        {
            var profile = new PlayerProfile();
            var drop = new LootItem { Id = "emblem_star", Style = Profiles.Item("emblem_star") };
            Assert.IsNotNull(Containers.Equip(profile, drop));
            profile.owned.Add("emblem_gear");
            drop.Id = "emblem_gear";
            Assert.IsNotNull(Containers.Equip(profile, drop));
            Assert.IsEmpty(profile.emblem);
        }

        [Test]
        public void DailyAndAchievementRewardsAreCountedOnceAtMatchTime()
        {
            var profile = new PlayerProfile { wallet = 9, earnedTotal = 40, achievements = null };
            var day = new System.DateTime(2026, 1, 1);
            var facts = new GameFacts { Completed = 1, Upgrades = 1 };
            var first = Achievements.Apply(profile, facts, day);
            Assert.IsTrue(first.DailyDone);
            Assert.IsTrue(first.Unlocked.Any(a => a.Id == "first_contract"));
            Assert.AreEqual(9 + first.Reward, profile.wallet);
            Assert.AreEqual(40 + first.Reward, profile.earnedTotal);
            Assert.AreEqual(first.Reward, profile.history.Sum(e => e.amount));
            Assert.AreEqual(Achievements.TaskFor(day).Title, profile.history.Single(e => e.source == "daily").note);
            int count = profile.history.Count;
            Assert.AreEqual(0, Achievements.Apply(profile, facts, day).Reward);
            Assert.AreEqual(count, profile.history.Count);
            Assert.AreEqual(1, profile.dailyTotal);
            Assert.AreEqual(40 + first.Reward, profile.earnedTotal);
        }

        [Test]
        public void DeliveryPaysOnceWithoutDailyReward()
        {
            var profile = new PlayerProfile();
            var facts = new GameFacts { Magnate = true, Delivered = 1, Upgrades = 1 };
            var day = new System.DateTime(2026, 1, 1);
            var outcome = Achievements.Apply(profile, facts, day);
            Assert.IsTrue(outcome.Unlocked.Any(a => a.Id == "mg_first"));
            Assert.IsFalse(outcome.DailyDone);
            Assert.AreEqual(outcome.Reward, profile.wallet);
            Assert.AreEqual(outcome.Reward, profile.earnedTotal);
            Assert.AreEqual(outcome.Reward, profile.history.Sum(e => e.amount));
            Assert.AreEqual(0, Achievements.Apply(profile, facts, day.AddDays(1)).Reward);
        }

        [Test]
        public void AlreadyOwnedMasterFramePaysCompensationOnlyOnce()
        {
            var profile = new PlayerProfile();
            var kind = Characters.All.First();
            profile.owned.Add(CharacterMastery.MasterFrame);
            var progress = CharacterMastery.Progress(profile, kind);
            progress.games = progress.wins = progress.metric = 10000;
            var nodes = CharacterMastery.Unlock(profile, kind);
            Assert.IsTrue(nodes.Any(n => n.Item == CharacterMastery.MasterFrame));
            int expected = nodes.Sum(n => n.Influence) + Profiles.Item(CharacterMastery.MasterFrame).Price;
            Assert.IsEmpty(CharacterMastery.Unlock(profile, kind));
            Assert.AreEqual(expected, profile.wallet);
            Assert.AreEqual(expected, profile.earnedTotal);
            Assert.AreEqual(expected, profile.history.Sum(e => e.amount));
            Assert.AreEqual(1, profile.owned.Count(id => id == CharacterMastery.MasterFrame));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedContainerSaveRestoresWalletInventoryAndFullHistory(bool duplicate)
        {
            var profile = new PlayerProfile { wallet = 40, containersOpened = 2 };
            var item = new LootItem { Id = "test", Value = 10 };
            if (duplicate) profile.owned.Add(item.Id);
            for (int i = 0; i < 400; i++) profile.history.Add(new WalletEntry { amount = i });
            var history = profile.history;
            var error = Containers.CommitDrop(profile, Containers.Kinds[0], item,
                () => false, out var drop);
            Assert.IsNotNull(error);
            Assert.IsNull(drop);
            Assert.AreEqual(40, profile.wallet);
            Assert.AreEqual(2, profile.containersOpened);
            Assert.AreEqual(duplicate, profile.Owns(item.Id));
            Assert.AreSame(history, profile.history);
            Assert.AreEqual(400, history.Count);
            Assert.AreEqual(0, history[0].amount);
        }

        [TestCase(14, 15, 10, 0, 2)]
        [TestCase(40, -1, 10, 0, 2)]
        [TestCase(40, 0, 10, 0, 2)]
        [TestCase(int.MaxValue, 15, 40, 0, 20)]
        [TestCase(40, 15, 10, int.MaxValue, 2)]
        public void InvalidContainerDoesNotStartPurchase(int wallet, int price, int value, int opened, int refund)
        {
            var profile = new PlayerProfile { wallet = wallet, containersOpened = opened };
            profile.owned.Add("test");
            var history = profile.history;
            var owned = profile.owned;
            int saves = 0;
            var error = Containers.CommitDrop(profile, new ContainerKind { Price = price, DuplicateRefund = refund },
                new LootItem { Id = "test", Value = value }, () => { saves++; return true; }, out var result);
            Assert.IsNotNull(error);
            Assert.IsNull(result);
            Assert.AreEqual(0, saves);
            Assert.AreEqual(wallet, profile.wallet);
            Assert.AreEqual(opened, profile.containersOpened);
            Assert.AreSame(history, profile.history);
            Assert.AreSame(owned, profile.owned);
            CollectionAssert.AreEqual(new[] { "test" }, profile.owned);
        }

        [TestCase("emblem_star", -1)]
        [TestCase("emblem_star", 1)]
        [TestCase("missing-style", 15)]
        public void UnknownOrRepricedStyleIsRejected(string id, int price)
        {
            var profile = new PlayerProfile { wallet = 40 };
            var before = UnityEngine.JsonUtility.ToJson(profile);
            Assert.IsNotNull(Profiles.Buy(profile, new ShopItem(id, ShopKind.Emblem, "Test", price)));
            Assert.AreEqual(before, UnityEngine.JsonUtility.ToJson(profile));
        }

        [TestCase(false, 25, 1)]
        [TestCase(true, 27, 2)]
        public void ContainerCommitsOnceAndLogsRefundOnlyForDuplicates(bool duplicate, int balance, int entries)
        {
            var profile = new PlayerProfile { wallet = 40 };
            var item = new LootItem { Id = "test", Value = 10 };
            if (duplicate) profile.owned.Add(item.Id);
            int writes = 0;
            Assert.IsNull(Containers.CommitDrop(profile, Containers.Kinds[0], item,
                () => { writes++; return true; }, out var drop));
            Assert.AreEqual(1, writes);
            Assert.AreEqual(duplicate, drop.Duplicate);
            Assert.AreEqual(balance, profile.wallet);
            Assert.AreEqual(1, profile.owned.Count);
            Assert.AreEqual(1, profile.containersOpened);
            Assert.AreEqual(entries, profile.history.Count);
            Assert.AreEqual(-15, profile.history[0].amount);
            if (duplicate) Assert.AreEqual(2, profile.history[1].amount);
        }

        [Test]
        public void InterruptedPurchaseRestoresEquippedItems()
        {
            var profile = new PlayerProfile { wallet = 30, title = "old", outfit = "top=old" };
            Assert.Throws<IOException>(() => Profiles.Purchase(profile, () =>
            {
                profile.wallet -= 10;
                profile.owned.Add("new");
                profile.title = "new";
                profile.outfit = "top=new";
            }, () => throw new IOException()));
            Assert.AreEqual(30, profile.wallet);
            Assert.IsEmpty(profile.owned);
            Assert.AreEqual("old", profile.title);
            Assert.AreEqual("top=old", profile.outfit);
        }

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
