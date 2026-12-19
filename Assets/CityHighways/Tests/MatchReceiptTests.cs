using System.Collections.Generic;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public class MatchReceiptTests
    {
        [TestCase(0, 0, 0)]
        [TestCase(12, 42, 30)]
        public void RemainderOnly(int amount, int after, int before)
        {
            var c = new Profiles.Credit { Amount = amount, WalletAfter = after };
            Assert.AreEqual(before, c.WalletBefore);
            Assert.AreEqual(amount, c.Total);
            Assert.AreEqual(0, c.Compensation);
            Assert.AreEqual("Остаток влияния +" + amount, MatchReceipt.Summary(c, false));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MasteryAndFrameCompensationAreSeparate(bool duplicate)
        {
            int refund = duplicate ? 35 : 0;
            var c = new Profiles.Credit
            {
                Amount = 12, WalletAfter = 49 + refund, DailyDone = true,
                Bonus = 8 + Achievements.DailyReward + 5 + refund,
                Unlocked = new List<Achievement> { new Achievement { Reward = 3 }, new Achievement { Reward = 5 } },
                Mastery = new List<MasteryNode> { new MasteryNode { Influence = 5 },
                    new MasteryNode { Item = CharacterMastery.MasterFrame } }
            };
            Assert.AreEqual(8, c.AchievementReward);
            Assert.AreEqual(5, c.MasteryReward);
            Assert.AreEqual(refund, c.Compensation);
            Assert.AreEqual(c.WalletAfter, c.WalletBefore + c.Amount + c.AchievementReward +
                c.DailyReward + c.MasteryReward + c.Compensation);
            Assert.AreEqual(duplicate, MatchReceipt.Summary(c, true).Contains("Duplicate frame +35"));
            StringAssert.Contains("Задание дня +" + Achievements.DailyReward, MatchReceipt.Summary(c, false));
        }

        [Test]
        public void MagnateShowsOnlyRemainderAndAchievements()
        {
            var c = new Profiles.Credit { Amount = 10, Bonus = 3, WalletAfter = 20,
                Unlocked = new List<Achievement> { new Achievement { Reward = 3 } } };
            Assert.AreEqual(7, c.WalletBefore);
            Assert.AreEqual("Remaining influence +10  ·  Achievements +3", MatchReceipt.Summary(c, true));
        }
    }
}
