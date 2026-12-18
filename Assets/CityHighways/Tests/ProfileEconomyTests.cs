using System;
using System.Linq;
using CityHighways.Presentation;
using CityHighways.Core;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class ProfileEconomyTests
    {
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
            Assert.IsTrue(pool.Any(i => i.Clothing != null));
            Assert.IsTrue(pool.All(i => i.Value > 0 && (i.Clothing == null || i.Clothing.Fits(gender))));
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
