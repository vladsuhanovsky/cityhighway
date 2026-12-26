using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class CoopOrderPlanTests
    {
        [Test]
        public void SnapshotIsIndependentAndPrioritiesSurviveReload()
        {
            var plan = new CoopOrderPlan();
            plan.Cycle("a", false, 3);
            plan.Cycle("a", true, 3);
            var saved = plan.Capture();
            plan.Clear();
            plan.Restore(saved, 3, new[] { "a" });
            Assert.AreEqual(0, plan.Priority(0, "a"));
            Assert.AreEqual(1, plan.Priority(1, "a"));
            Assert.AreEqual(2, plan.Priority(2, "a"));
            plan.Restore(null, 3, new[] { "a" });
            Assert.IsNull(plan.Capture());
        }

        [TestCase(1, 1)]
        [TestCase(0, 0)]
        [TestCase(-1, 2)]
        [TestCase(1, 4)]
        public void RejectsInvalidAndExpiredAssignments(int lead, int support)
        {
            var plan = new CoopOrderPlan();
            plan.Restore(new[] { null, new CoopAssignment { id = "expired", lead = 1 },
                new CoopAssignment { id = "a", lead = lead, support = support } }, 3, new[] { "a" });
            Assert.IsNull(plan.Capture());
        }

        [Test]
        public void CheckpointJsonKeepsSupportWithoutLead()
        {
            var plan = new CoopOrderPlan();
            plan.Cycle("a", true, 2);
            var json = UnityEngine.JsonUtility.ToJson(new SaveFile { coopAssignments = plan.Capture() });
            var file = UnityEngine.JsonUtility.FromJson<SaveFile>(json);
            plan.Restore(file.coopAssignments, 2, new[] { "a" });
            Assert.AreEqual(-1, plan.Seat("a", false));
            Assert.AreEqual(0, plan.Seat("a", true));
        }

        [Test]
        public void BotRespectsDeadlinesBeforeAssignments()
        {
            var bot = new SmartBot(42);
            var orders = new[]
            {
                new CityOrder(new Contract("later", "a", "b", 1), 2),
                new CityOrder(new Contract("open", "a", "b", 2), 1),
                new CityOrder(new Contract("help", "a", "b", 3), 1),
                new CityOrder(new Contract("lead", "a", "b", 4), 1)
            };
            Assert.AreEqual("open", bot.PriorityOrders(orders, 0)[0].Id);
            var plan = new CoopOrderPlan();
            plan.Cycle("later", false, 2);
            plan.Cycle("lead", false, 2);
            plan.Cycle("help", true, 2);
            bot.OrderPriority = plan.Priority;
            var targets = bot.PriorityOrders(orders, 0);
            Assert.AreEqual("lead", targets[0].Id);
            Assert.AreEqual("help", targets[1].Id);
            Assert.AreEqual("open", bot.PriorityOrders(orders, 1)[0].Id);
        }

        static CityOrder Order(string id, int rounds) => new CityOrder(new Contract(id, "a", "b", 2), rounds);

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void RecommendationsAreUrgentFirstAndDoNotMutatePlan(int count)
        {
            var plan = new CoopOrderPlan();
            var pieces = new int[count];
            for (int i = 0; i < count; i++) pieces[i] = i + 1;
            var orders = new[] { Order("later", 3), Order("now", 1) };
            var next = plan.SuggestLeads(orders, pieces);
            Assert.AreEqual(count - 1, next.Seat("now", false));
            Assert.AreEqual(count - 2, next.Seat("later", false));
            Assert.IsNull(plan.Capture());
            Assert.AreEqual(count - 1, next.SuggestLeads(orders, pieces).Seat("now", false));
        }

        [Test]
        public void RecommendationKeepsManualRolesAndSkipsEmptySeats()
        {
            var plan = new CoopOrderPlan();
            plan.Cycle("a", false, 3);
            plan.Cycle("b", true, 3);
            var active = new[] { Order("a", 3), Order("b", 1) };
            var next = plan.SuggestLeads(active, new[] { 10, 0, 3 });
            Assert.AreEqual(0, next.Seat("a", false));
            Assert.AreEqual(0, next.Seat("b", true));
            Assert.AreEqual(2, next.Seat("b", false));
            Assert.AreEqual(-1, plan.SuggestLeads(active, new[] { 10, 0, 0 }).Seat("b", false));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void RolesSkipOccupiedSeatAndWrap(int count)
        {
            var plan = new CoopOrderPlan();
            Assert.AreEqual(-1, plan.Seat("a", false));
            plan.Cycle("a", false, count);
            for (int i = 1; i < count; i++)
            {
                plan.Cycle("a", true, count);
                Assert.AreEqual(i, plan.Seat("a", true));
            }
            plan.Cycle("a", true, count);
            Assert.AreEqual(-1, plan.Seat("a", true));
            Assert.AreEqual(0, plan.Seat("a", false));
            plan.Retain(new CityOrder[0]);
            Assert.AreEqual(-1, plan.Seat("a", false));
        }

        [Test]
        public void AvailabilityOverridesStockWithoutChangingManualRoles()
        {
            var plan = new CoopOrderPlan();
            plan.Cycle("manual", false, 3);
            var active = new[] { Order("manual", 2), Order("closed", 1), Order("open", 2) };
            var next = plan.SuggestLeads(active, new[] { 10, 4, 9 }, (id, seat) => id == "open" && seat == 1);
            Assert.AreEqual(0, next.Seat("manual", false));
            Assert.AreEqual(-1, next.Seat("closed", false));
            Assert.AreEqual(1, next.Seat("open", false));
        }

        [Test]
        public void CrisisForecastCombinesGrowthAndDeadlines()
        {
            var config = CooperativeDifficulty.Apply(new GameConfig(), CoopDifficultyKind.Hard);
            var forecast = CoopCrisisForecast.Calculate(config, 3, 3, 2);
            Assert.AreEqual(1, forecast.Growth);
            Assert.AreEqual(6, forecast.ExpiryCost);
            Assert.AreEqual(10, forecast.Projected);
            Assert.IsTrue(forecast.AtLimit);
            Assert.IsFalse(forecast.EventRisk);
        }

        [TestCase(0, 1, 0, 0)]
        [TestCase(1, 1, 1, 1)]
        [TestCase(2, 2, 0, 1)]
        [TestCase(3, 2, 1, 1)]
        [TestCase(3, 0, 0, 1)]
        public void ForecastRespectsFirstRoundAndInterval(int round, int interval, int growth, int due)
        {
            var config = new GameConfig { CoopCrisisEveryRounds = interval, CoopCrisisPerFailedOrder = 2 };
            var forecast = CoopCrisisForecast.Calculate(config, round, 2, 1);
            Assert.AreEqual(growth, forecast.Growth);
            Assert.AreEqual(due, forecast.Due);
            Assert.AreEqual(2 + growth + 2 * due, forecast.Projected);
        }

        [TestCase(1, true)]
        [TestCase(0, false)]
        public void EventRiskIsSeparateFromScheduledGrowth(int badEvent, bool risk)
        {
            var config = new GameConfig { CoopCrisisMax = 10, CoopCrisisEveryRounds = 2, CoopCrisisPerBadEvent = badEvent };
            var forecast = CoopCrisisForecast.Calculate(config, 2, 9, 0);
            Assert.AreEqual(9, forecast.Projected);
            Assert.AreEqual(risk, forecast.EventRisk);
            Assert.IsFalse(forecast.AtLimit);
        }

        [Test]
        public void DirectAssignmentRejectsDuplicateSeatsAndClearsOneRoleAtATime()
        {
            var plan = new CoopOrderPlan();
            Assert.IsFalse(plan.Assign(null, false, 1, 3));
            Assert.IsFalse(plan.Assign("a", false, 3, 3));
            Assert.IsTrue(plan.Assign("a", true, 2, 3));
            Assert.IsFalse(plan.Assign("a", true, 2, 3));
            Assert.IsFalse(plan.Assign("a", false, 2, 3));
            Assert.IsTrue(plan.Assign("a", false, 1, 3));
            Assert.IsTrue(plan.Assign("a", true, -1, 3));
            Assert.AreEqual(1, plan.Seat("a", false));
            Assert.IsTrue(plan.Assign("a", false, -1, 3));
            Assert.IsNull(plan.Capture());
        }

        [Test]
        public void TeamPreviewBalancesUrgentLeadsBeforeHelpersAndKeepsManualWork()
        {
            var plan = new CoopOrderPlan();
            plan.Assign("later", true, 2, 3);
            var active = new[] { Order("later", 3), Order("urgent", 1) };
            var team = plan.SuggestTeam(active, new[] { 6, 8, 10 }, (id, seat) => true, id => true);
            Assert.AreEqual(1, team.Seat("urgent", false));
            Assert.AreEqual(0, team.Seat("later", false));
            Assert.AreEqual(2, team.Seat("later", true));
            Assert.AreEqual(2, team.Seat("urgent", true));
            Assert.AreEqual(-1, plan.Seat("urgent", false));
            Assert.AreEqual(-1, plan.Seat("later", false));
            plan.Restore(team.Capture(), 3, new[] { "later" });
            Assert.AreEqual(-1, plan.Seat("urgent", true));
            Assert.AreEqual(2, plan.Seat("later", true));
        }

        [Test]
        public void NoAutomaticHelperForShortOrIneligibleRoutes()
        {
            var plan = new CoopOrderPlan();
            var active = new[] { Order("short", 1), Order("solo", 2), Order("blocked", 3) };
            var team = plan.SuggestTeam(active, new[] { 3, 0, 4 },
                (id, seat) => id == "short" || (id == "solo" && seat != 2), id => id != "short");
            Assert.AreEqual(2, team.Seat("short", false));
            Assert.AreEqual(0, team.Seat("solo", false));
            Assert.AreEqual(-1, team.Seat("blocked", false));
            foreach (var order in active) Assert.AreEqual(-1, team.Seat(order.Contract.Id, true));
        }

        [Test]
        public void SupportFirstAndSessionReset()
        {
            var plan = new CoopOrderPlan();
            plan.Cycle("a", true, 3);
            plan.Cycle("a", false, 3);
            plan.Cycle("b", false, 3);
            Assert.AreEqual(1, plan.Seat("a", false));
            Assert.AreEqual(0, plan.Seat("b", false));
            plan.Clear();
            Assert.AreEqual(-1, plan.Seat("a", true));
            Assert.AreEqual(-1, plan.Seat("b", false));
        }
    }
}
