using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class CoopOrderPlanTests
    {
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
