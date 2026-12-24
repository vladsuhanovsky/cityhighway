using System;
using System.Linq;
using CityHighways.Presentation;
using CityHighways.Core;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class ProfileEconomyTests
    {
        [Test]
        public void DistrictMapsEachPlayableRoleToExactlyOneBranch()
        {
            Assert.AreEqual(4, MasteryBranch.All.Count);
            CollectionAssert.AreEquivalent(Characters.All, MasteryBranch.All.SelectMany(b => b.Roles));
            Assert.IsNull(MasteryBranch.For(CharacterKind.None));
            foreach (var role in Characters.All)
            {
                var nodes = CharacterMastery.Tree(role);
                Assert.AreEqual(CharacterMastery.StagesPerRole, nodes.Count);
                var p = new PlayerProfile { masteryDone = nodes.Select(n => n.Id).ToList() };
                Assert.AreEqual(nodes.Count, CharacterMastery.DoneCount(p, role));
                Assert.AreEqual(nodes.Count, MasteryBranch.For(role).Count(p));
            }
        }

        [Test]
        public void DistrictReusesOnlyKnownStagesWithoutChangingLegacyProfiles()
        {
            var p = new PlayerProfile { wallet = 22, masteryDone = null };
            var branch = MasteryBranch.For(CharacterKind.Foreman);
            Assert.AreEqual(0, branch.Count(p));
            Assert.IsNull(p.masteryDone);
            p.masteryDone = new System.Collections.Generic.List<string>
                { "Foreman.1", "Foreman.1", "Bridger.2", "Bridger.6", "Unknown.1", "Official.1" };
            Assert.AreEqual(2, branch.Count(p));
            Assert.AreEqual(3, MasteryBranch.All.Sum(b => b.Count(p)));
            Assert.AreEqual(6, p.masteryDone.Count);
            Assert.AreEqual(22, p.wallet);
            Assert.IsEmpty(p.characterProgress);
        }

        [Test]
        public void DistrictProgressHasThreeDistinctThresholdsAndNoDuplicateUpgrade()
        {
            foreach (var b in MasteryBranch.All)
            {
                var p = new PlayerProfile();
                Assert.AreEqual(0, b.Level(b.Count(p)));
                int changes = 0;
                foreach (var role in b.Roles)
                foreach (var node in CharacterMastery.Tree(role))
                {
                    int before = b.Count(p);
                    p.masteryDone.Add(node.Id);
                    int count = before + 1;
                    Assert.AreEqual(count, b.Count(p));
                    bool upgrade = count == 1 || count == (b.Capacity + 1) / 2 || count == b.Capacity;
                    if (upgrade) changes++;
                    Assert.AreEqual(changes, b.Level(count));
                    Assert.AreEqual(upgrade ? b.Building(changes) : null, b.Upgrade(p, before));
                    Assert.IsNull(b.Upgrade(p, count));
                }
                Assert.AreEqual(3, changes);
            }
        }

        [Test]
        public void DistrictFollowsActualMatchUnlocksAndSkipsMagnate()
        {
            var p = new PlayerProfile();
            var facts = new GameFacts { Character = CharacterKind.Official, Completed = 30, Won = true, Magnate = true };
            var b = MasteryBranch.For(facts.Character);
            Assert.IsEmpty(CharacterMastery.AfterGame(p, facts));
            Assert.AreEqual(0, b.Count(p));
            facts.Magnate = false;
            Assert.AreEqual(3, CharacterMastery.AfterGame(p, facts).Count);
            Assert.AreEqual(b.Building(2), b.Upgrade(p, 0));
            Assert.AreEqual(15, p.wallet);
            Assert.IsEmpty(CharacterMastery.AfterGame(p, facts));
            Assert.IsNull(b.Upgrade(p, 3));
            Assert.AreEqual(2, CharacterMastery.AfterGame(p, facts).Count);
            Assert.AreEqual(b.Building(3), b.Upgrade(p, 3));
            Assert.AreEqual(35, p.wallet);
            Assert.IsTrue(p.owned.Contains(CharacterMastery.MasterFrame));
            Assert.IsEmpty(CharacterMastery.AfterGame(p, facts));
            Assert.AreEqual(35, p.wallet);
        }

        [Test]
        public void DistrictNextGoalRequiresPrerequisitesAndUsesRelativeProgress()
        {
            var p = new PlayerProfile();
            const CharacterKind role = CharacterKind.Bridger;
            var progress = CharacterMastery.Progress(p, role);
            MasteryNode Next() => MasteryBranch.Next(p, role, progress);
            Assert.AreEqual("Bridger.1", Next().Id);
            progress.games = 3;
            progress.wins = 2;
            progress.metric = 2;
            CharacterMastery.Unlock(p, role);
            Assert.AreEqual("Bridger.4", Next().Id);
            progress.metric = 4;
            Assert.AreEqual("Bridger.3", Next().Id);
            progress.metric = 10;
            CharacterMastery.Unlock(p, role);
            Assert.AreEqual("Bridger.4", Next().Id);
            progress.wins = 3;
            CharacterMastery.Unlock(p, role);
            Assert.IsNull(Next());
        }

        [Test]
        public void CityTeamHonorsOldUnlocksExactlyOnce()
        {
            foreach (int games in new[] { 0, 22, 23, 162, 163 })
            {
                var old = new PlayerProfile { games = games, wallet = 90, pixelCitizen = "painter" };
                old.owned.Add("citizen/painter");
                Profiles.MigrateCityTeam(old);
                Assert.AreEqual(games >= 23, old.Owns("citizen/mechanic"));
                Assert.AreEqual(games >= 163, old.Owns("citizen/dispatcher"));
                Assert.AreEqual("painter", PixelCitizen.Selected(old).Id);
                int count = old.owned.Count;
                old.games = 1000;
                Profiles.MigrateCityTeam(old);
                Assert.AreEqual(count, old.owned.Count);
                Assert.AreEqual(90, old.wallet);
                Assert.IsEmpty(old.history);
            }
        }

        [Test]
        public void CaseOnlyCitizensCannotBeBoughtWithInfluence()
        {
            var p = new PlayerProfile { wallet = 5000, games = 1000, cityTeamMigrated = true };
            Profiles.MigrateCityTeam(p);
            var pool = Containers.Pool(p);
            foreach (var id in PixelCitizen.CityTeam)
            {
                var look = PixelCitizen.Find(id);
                Assert.IsFalse(look.Available(p));
                Assert.IsNotNull(Profiles.ChooseCitizen(p, id, true, () => true));
                var item = pool.Single(x => x.Id == look.Ownership);
                Assert.IsTrue(item.Exclusive);
                Assert.IsFalse(look.GoalReady(p));
            }
            Assert.AreEqual(5000, p.wallet);
            Assert.IsEmpty(p.history);
            Assert.IsEmpty(p.owned);
            var hero = pool.Single(x => x.Id == "citizen/dispatcher");
            Assert.IsNull(Containers.CommitDrop(p, Containers.Kinds[1], hero, () => true, out var drop));
            Assert.IsFalse(drop.Duplicate);
            Assert.AreEqual(0, drop.Refund);
            Assert.IsTrue(hero.Citizen.GoalReady(p));
            Assert.IsNull(Profiles.ChooseCitizen(p, "dispatcher", false, () => true));
            Assert.AreEqual(4970, p.wallet);
            Assert.AreEqual("dispatcher", PixelCitizen.Selected(p).Id);
        }

        [Test]
        public void FixedRefundsAreIndependentOfItemValueAndRollbackTogether()
        {
            foreach (var kind in Containers.Kinds)
            {
                int refund = kind.Id == "box_gold" ? 6 : kind.Id == "box_mayor" ? 3 : 2;
                foreach (string id in new[] { "citizen/astronomer", "emblem_crown", "title_cardinal", "frame_gold", "gear/camera" })
                {
                    var p = new PlayerProfile { wallet = int.MaxValue };
                    var item = Containers.Pool(p).Single(x => x.Id == id);
                    p.owned.Add(item.Id);
                    Assert.IsNotNull(Containers.CommitDrop(p, kind, item, () => false, out var failed));
                    Assert.IsNull(failed);
                    Assert.AreEqual(int.MaxValue, p.wallet);
                    Assert.IsEmpty(p.history);
                    Assert.AreEqual(0, p.containersOpened);
                    Assert.IsNull(Containers.CommitDrop(p, kind, item, () => true, out var drop));
                    Assert.IsTrue(drop.Duplicate);
                    Assert.AreEqual(refund, drop.Refund);
                    Assert.AreEqual(int.MaxValue - kind.Price + refund, p.wallet);
                    CollectionAssert.AreEqual(new[] { -kind.Price, refund }, p.history.Select(x => x.amount));
                    Assert.AreEqual(1, p.owned.Count);
                    Assert.AreEqual(1, p.containersOpened);
                }
            }
        }

        [Test]
        public void RepeatProbabilityOnlyCountsCompletedTiers()
        {
            var p = new PlayerProfile();
            var pool = Containers.Pool(p);
            foreach (var kind in Containers.Kinds)
            {
                var weights = Containers.EffectiveOdds(pool, kind);
                p.owned.Clear();
                int expected = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    foreach (var item in pool.Where(x => (int)x.Level == i))
                    {
                        Assert.AreEqual(expected, Containers.DuplicatePercent(p, pool, weights));
                        p.owned.Add(item.Id);
                    }
                    expected += weights[i];
                }
                Assert.AreEqual(100, Containers.DuplicatePercent(p, pool, weights));
            }
        }

        [Test]
        public void DistrictWalkersUseOwnedLooksAndNeverCloneTheHero()
        {
            var p = new PlayerProfile { pixelCitizen = "painter" };
            p.owned.AddRange(new[] { "citizen/painter", "citizen/mechanic", "citizen/botanist" });
            p.favoriteCitizens.Add("botanist");
            p.citizenPaints.Add("botanist/ice+hood");
            var visitors = MenuProfilePage.DistrictTeam(p, PixelCitizen.Selected(p));
            CollectionAssert.AreEqual(new[] { "botanist", "mechanic" }, visitors.Select(v => v.Id));
            Assert.AreEqual("ice+hood", visitors[0].StyleKey);
        }

        [Test]
        public void GearRequiresOwnershipForApplicationPresetsAndQuickStyles()
        {
            foreach (var gear in PixelCitizen.CaseGear)
            {
                var p = new PlayerProfile { wallet = 120, pixelCitizen = "builder", cityTeamMigrated = true };
                var hero = PixelCitizen.Selected(p);
                int i = Array.FindIndex(PixelCitizen.Looks, x => x.gear == gear);
                var look = hero.TryLook(i);
                Assert.IsFalse(look.GearAvailable(p));
                Assert.IsNotNull(Profiles.ChooseCitizen(p, "robot", true, () => true, accessory: gear));
                Assert.IsNotNull(Profiles.SaveCitizenPreset(p, 0, null, look, () => true));
                Assert.IsNotNull(MainMenuView.ApplyQuickStyle(p, hero, i, look, () => true));
                Assert.IsFalse(MainMenuView.QuickMatch(p, look, -1, 3, new string[0], i));
                Assert.AreEqual(120, p.wallet);
                Assert.IsEmpty(p.owned);
                var item = Containers.Pool(p).Single(x => x.Gear == gear);
                Assert.IsTrue(item.Exclusive);
                Assert.IsNotNull(Containers.Equip(p, item));
                Assert.IsNull(Containers.CommitDrop(p, Containers.Kinds[1], item, () => true, out _));
                Assert.IsNull(MainMenuView.ApplyQuickStyle(p, hero, i, look, () => true));
                Assert.IsTrue(Containers.IsEquipped(p, item));
                Assert.IsNull(Profiles.SaveCitizenPreset(p, 0, null, look, () => true));
                Assert.AreSame(look, PixelCitizen.Preset(p, 0));
                Assert.AreEqual(90, p.wallet);
            }
        }

        [Test]
        public void ExistingAccessoriesSurviveAppliedLooksAndSavedSlots()
        {
            var p = new PlayerProfile { pixelCitizen = "student" };
            p.citizenPaints.Add("student/ice+camera");
            p.citizenPresets.Add("builder/forest+satchel");
            Profiles.MigrateCityTeam(p);
            Profiles.MigrateCityTeam(p);
            CollectionAssert.AreEquivalent(new[] { "gear/camera", "gear/satchel" }, p.owned);
            Assert.AreEqual("ice+camera", PixelCitizen.Selected(p).StyleKey);
            Assert.AreEqual("forest+satchel", PixelCitizen.Preset(p, 0).StyleKey);
            Assert.IsEmpty(p.history);
        }

        [Test]
        public void LobbyStyleSlotsRejectUnknownAndMismatchedIds()
        {
            Assert.AreEqual("emblem_crown", MenuOnlinePage.SeatStyle("emblem_crown", ShopKind.Emblem));
            Assert.IsNull(MenuOnlinePage.SeatStyle("emblem_crown", ShopKind.Title));
            Assert.IsNull(MenuOnlinePage.SeatStyle("unlisted", ShopKind.Frame));
            Assert.IsNull(MenuOnlinePage.SeatStyle(null, ShopKind.Title));
        }

        [Test]
        public void CaseCitizensUseTheSameOwnershipAsTheGallery()
        {
            var profile = new PlayerProfile { wallet = 120, pixelCitizen = "builder" };
            var pool = Containers.Pool(profile);
            var paid = pool.Where(x => x.Citizen != null).ToList();
            Assert.AreEqual(15, paid.Count);
            Assert.IsFalse(pool.Any(x => x.Clothing != null));
            Assert.IsTrue(paid.All(x => x.Citizen.DropValue > 0 && x.Id == x.Citizen.Ownership));
            Assert.AreEqual(4, paid.Select(x => x.Level).Distinct().Count());
            var item = paid.First(x => x.Citizen.Id == "astronaut");
            Assert.IsNull(Containers.CommitDrop(profile, Containers.Kinds[2], item, () => true, out var drop));
            Assert.IsFalse(drop.Duplicate);
            Assert.AreEqual(60, profile.wallet);
            Assert.IsTrue(item.Citizen.Available(profile));
            Assert.AreEqual("builder", profile.pixelCitizen);
            Assert.IsNull(Profiles.ChooseCitizen(profile, item.Citizen.Id, false, () => true));
            Assert.IsTrue(Containers.IsEquipped(profile, item));
            Assert.AreEqual(60, profile.wallet);
        }

        [Test]
        public void CaseCandidatesExcludeOwnedRewardsUntilTierComplete()
        {
            var profile = new PlayerProfile();
            var pool = Containers.Pool(profile);
            for (int tier = 0; tier < 4; tier++)
            {
                var group = pool.Where(x => (int)x.Level == tier).ToList();
                Assert.Greater(group.Count, 1);
                foreach (var item in group)
                {
                    var choices = Containers.Candidates(profile, pool, tier);
                    Assert.IsTrue(choices.Contains(item));
                    Assert.IsTrue(choices.All(x => !Containers.Owns(profile, x)));
                    profile.owned.Add(item.Id);
                }
                CollectionAssert.AreEquivalent(group, Containers.Candidates(profile, pool, tier));
            }
        }

        [Test]
        public void CasePurchaseRollbackAndCitizenDuplicateLimit()
        {
            var profile = new PlayerProfile { wallet = 15, pixelCitizen = "builder" };
            var item = Containers.Pool(profile).First(x => x.Id == "citizen/astronaut");
            var kind = Containers.Kinds[0];
            Assert.IsNotNull(Containers.CommitDrop(profile, kind, item, () => false, out var failed));
            Assert.IsNull(failed);
            Assert.AreEqual(15, profile.wallet);
            Assert.AreEqual(0, profile.containersOpened);
            Assert.IsFalse(Containers.Owns(profile, item));
            profile.owned.Add(item.Id);
            Assert.IsNull(Containers.CommitDrop(profile, kind, item, () => true, out var duplicate));
            Assert.IsTrue(duplicate.Duplicate);
            Assert.AreEqual(2, duplicate.Refund);
            Assert.AreEqual(2, profile.wallet);
            Assert.AreEqual(1, profile.containersOpened);
            Assert.AreEqual(1, profile.owned.Count(x => x == item.Id));
        }

        [Test]
        public void PixelRewardsMatchEveryAdvertisedRollWithoutLegacyOutfit()
        {
            var profile = new PlayerProfile();
            var pool = Containers.Pool(profile);
            CollectionAssert.AllItemsAreUnique(pool.Select(x => x.Id).ToArray());
            foreach (var kind in Containers.Kinds)
            {
                var counts = new int[4];
                for (int roll = 0; roll < 100; roll++)
                {
                    var item = Containers.RollAny(pool, kind, new FixedRoll(roll));
                    counts[(int)item.Level]++;
                    Assert.IsTrue(item.Citizen != null || item.Gear != null || (item.Style != null && !item.Style.Mastery));
                }
                CollectionAssert.AreEqual(kind.Odds, counts);
            }
        }

        [TestCase("bridges5")]
        [TestCase("upgrades3")]
        [TestCase("score130")]
        [TestCase("big_win")]
        [TestCase("mg_nojam")]
        [TestCase("mg_cold")]
        [TestCase("mg_legend")]
        public void RewardRequiresCorrectModeAndThresholdAndPaysOnce(string id)
        {
            var date = new DateTime(2026, 1, 1);
            var profile = new PlayerProfile();
            var facts = new GameFacts { Magnate = id.StartsWith("mg_", StringComparison.Ordinal) };
            bool Earned() => Achievements.Apply(profile, facts, date).Unlocked.Any(a => a.Id == id);
            switch (id)
            {
                case "bridges5":
                    facts.Bridges = 4;
                    Assert.IsFalse(Earned());
                    facts.Bridges++;
                    break;
                case "upgrades3":
                    facts.Upgrades = 2;
                    Assert.IsFalse(Earned());
                    facts.Upgrades++;
                    break;
                case "score130":
                    facts.Total = 129;
                    Assert.IsFalse(Earned());
                    facts.Total++;
                    break;
                case "big_win":
                    facts.Players = 5;
                    Assert.IsFalse(Earned());
                    facts.Won = true;
                    facts.Cooperative = true;
                    Assert.IsFalse(Earned());
                    facts.Cooperative = false;
                    facts.Players = 4;
                    Assert.IsFalse(Earned());
                    facts.Players = 5;
                    break;
                case "mg_nojam":
                    facts.Delivered = 5;
                    Assert.IsFalse(Earned());
                    facts.Delivered++;
                    facts.Jams = 1;
                    Assert.IsFalse(Earned());
                    facts.Jams = 0;
                    break;
                case "mg_cold":
                    facts.PerishableOnTime = 3;
                    Assert.IsFalse(Earned());
                    facts.PerishableOnTime++;
                    break;
                case "mg_legend":
                    facts.Reputation = Enum.GetValues(typeof(ReputationLevel)).Cast<ReputationLevel>()
                        .First(level => level != ReputationLevel.Legendary);
                    Assert.IsFalse(Earned());
                    facts.Reputation = ReputationLevel.Legendary;
                    break;
            }
            facts.Magnate = !facts.Magnate;
            Assert.IsFalse(Earned());
            facts.Magnate = !facts.Magnate;
            int before = profile.wallet;
            var result = Achievements.Apply(profile, facts, date);
            Assert.AreEqual(1, result.Unlocked.Count(a => a.Id == id));
            Assert.AreEqual(before + result.Reward, profile.wallet);
            Assert.IsFalse(Earned());
            Assert.AreEqual(before + result.Reward, profile.wallet);
            Assert.AreEqual(1, profile.achievements.Count(key => key == id));
        }

        [TestCase("travel")]
        [TestCase("seasons")]
        [TestCase("companies")]
        [TestCase("veteran")]
        public void CumulativeRewardSurvivesReloadAndPaysOnce(string id)
        {
            var date = new DateTime(2026, 1, 1);
            var profile = new PlayerProfile();
            var goal = Achievements.All.Single(a => a.Id == id);
            var cities = new[] { "Москва", "Амстердам", "Чунцин" };
            var seasons = new[] { ScenarioKind.Winter, ScenarioKind.GreaterMoscow,
                ScenarioKind.RepairYear, ScenarioKind.Elections };
            var characters = Characters.All.ToArray();
            GameFacts facts = null;
            for (int i = 0; i < goal.Target; i++)
            {
                facts = new GameFacts { Character = CharacterKind.None, Won = id == "seasons" || id == "companies" };
                if (id == "travel") facts.Map = cities[i];
                if (id == "seasons") facts.Scenario = seasons[i];
                if (id == "companies") facts.Character = characters[i];
                if (i == goal.Target - 1)
                {
                    profile = Reload(profile);
                    Assert.AreEqual(goal.Target - 1, goal.Progress(profile));
                }
                profile.games++;
                if (facts.Won) profile.wins++;
                var outcome = Achievements.Apply(profile, facts, date);
                Assert.AreEqual(i == goal.Target - 1, outcome.Unlocked.Any(a => a.Id == id));
            }
            profile = Reload(profile);
            int wallet = profile.wallet, earned = profile.earnedTotal;
            int entries = profile.history.Count;
            Assert.AreEqual(1, profile.achievements.Count(key => key == id));
            Assert.AreEqual(0, Achievements.Apply(profile, facts, date).Reward);
            Assert.AreEqual(wallet, profile.wallet);
            Assert.AreEqual(earned, profile.earnedTotal);
            Assert.AreEqual(entries, profile.history.Count);
        }

        static PlayerProfile Reload(PlayerProfile profile) =>
            UnityEngine.JsonUtility.FromJson<PlayerProfile>(UnityEngine.JsonUtility.ToJson(profile));

        sealed class FixedRoll : Random
        {
            readonly int roll;
            bool first = true;
            public FixedRoll(int roll) { this.roll = roll; }
            public override int Next(int maxValue)
            {
                if (!first) return 0;
                first = false;
                Assert.AreEqual(100, maxValue);
                return roll;
            }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void EveryRollMatchesPublishedOdds(string gender)
        {
            var profile = new PlayerProfile { outfit = Outfit.DefaultFor(gender).Serialize() };
            Assert.AreEqual(gender, profile.Outfit.Gender);
            var pool = Containers.Pool(profile);
            CollectionAssert.AllItemsAreUnique(pool.Select(i => i.Id).ToArray());
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, pool.Select(i => (int)i.Level).Distinct().ToArray());
            foreach (var kind in Containers.Kinds)
            {
                Assert.Greater(kind.Price, 0);
                Assert.AreEqual(100, kind.Odds.Sum());
                Assert.IsTrue(kind.Odds.All(x => x >= 0));
                var counts = new int[4];
                for (int roll = 0; roll < 100; roll++)
                    counts[(int)Containers.RollAny(pool, kind, new FixedRoll(roll)).Level]++;
                CollectionAssert.AreEqual(kind.Odds, counts, kind.Id);
            }
        }

        [TestCase("m")]
        [TestCase("f")]
        public void PaidItemsFitAndMasteryTitlesStayOutOfContainers(string gender)
        {
            var profile = new PlayerProfile { outfit = Outfit.DefaultFor(gender).Serialize() };
            var pool = Containers.Pool(profile);
            Assert.IsTrue(pool.All(i => i.Clothing == null && i.Value > 0));
            CollectionAssert.AreEquivalent(PixelCitizen.All.Where(x => x.DropValue > 0).Select(x => x.Ownership).ToArray(),
                pool.Where(i => i.Citizen != null).Select(i => i.Id).ToArray());
            CollectionAssert.AreEquivalent(Profiles.Catalog.Where(i => !i.Mastery).Select(i => i.Id).ToArray(),
                pool.Where(i => i.Style != null).Select(i => i.Id).ToArray());
        }

        [Test]
        public void AllDailyTasksAppearOncePerCycleAcrossYearBoundary()
        {
            var tasks = Achievements.DailyTasks;
            var start = new DateTime(2025, 12, 28);
            var scheduled = Enumerable.Range(0, tasks.Count)
                .Select(i => Achievements.TaskFor(start.AddDays(i)).Id).ToArray();
            CollectionAssert.AllItemsAreUnique(scheduled);
            CollectionAssert.AreEquivalent(tasks.Select(t => t.Id).ToArray(), scheduled);
            Assert.AreEqual(scheduled[0], Achievements.TaskFor(start.AddDays(tasks.Count)).Id);
        }

        [Test]
        public void EachAchievementHasOneRewardAndOneCompletionRule()
        {
            CollectionAssert.AllItemsAreUnique(Achievements.All.Select(a => a.Id).ToArray());
            foreach (var a in Achievements.All)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(a.Id));
                Assert.Greater(a.Reward, 0, a.Id);
                Assert.AreNotEqual(a.Progress != null, a.Check != null, a.Id);
                if (a.Cumulative) Assert.Greater(a.Target, 0, a.Id);
            }
        }
    }
}
