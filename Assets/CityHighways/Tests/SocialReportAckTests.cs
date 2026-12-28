using System;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class SocialReportAckTests
    {
        static SocialCloud.ReportResponse Result(int best = 70, bool improved = false) =>
            new SocialCloud.ReportResponse { best = best, improved = improved };

        static readonly SocialCloud.ReportStats Stats = new SocialCloud.ReportStats
        {
            roadPieces = 7, contracts = 4, coopOrders = 5, delivered = 8, won = true
        };

        [TestCase("classic", 70, 70, true, true)]
        [TestCase("classic", 70, 71, true, false)]
        [TestCase("coop", 70, 69, false, false)]
        [TestCase("coop", 70, 80, false, true)]
        [TestCase("classic", -50, -50, false, true)]
        [TestCase("magnate", 3000, 1000, false, true)]
        [TestCase("magnate", -200, -100, false, true)]
        [TestCase("magnate", 50, 50, true, false)]
        [TestCase("magnate", 50, 51, false, false)]
        [TestCase("other", 0, 0, false, false)]
        public void RecordMustMatchSubmittedModeAndScore(string mode, int score, int best, bool improved, bool valid)
        {
            Assert.AreEqual(valid, SocialReportAck.Matches(Result(best, improved), mode, score, true, Stats));
        }

        [TestCase("classic", "roads", 70, true)]
        [TestCase("classic", "roads", 7, false)]
        [TestCase("coop", "contracts", 4, true)]
        [TestCase("classic", "orders", 5, false)]
        [TestCase("coop", "orders", 5, true)]
        [TestCase("magnate", "wins", 1, true)]
        [TestCase("magnate", "roads", 70, false)]
        [TestCase("magnate", "cargo", 8, true)]
        [TestCase("coop", "cargo", 8, false)]
        [TestCase("classic", "wins", 2, false)]
        [TestCase("classic", "unknown", 0, false)]
        [TestCase("coop", "orders", 0, true)]
        [TestCase("magnate", "contracts", 0, true)]
        public void CreditMustMatchModeAndStats(string mode, string kind, int amount, bool valid)
        {
            var ack = Result();
            ack.club = new SocialCloud.ReportClub { kind = kind, amount = amount };
            Assert.AreEqual(valid, SocialReportAck.Matches(ack, mode, 70, false, Stats));
            Assert.IsFalse(SocialReportAck.Matches(ack, mode, 70, true, Stats));
        }

        [TestCase("classic", "roads", 600)]
        [TestCase("coop", "contracts", 20)]
        [TestCase("coop", "orders", 15)]
        [TestCase("magnate", "cargo", 80)]
        public void CreditUsesServerCapsBeforeMultiplication(string mode, string kind, int cap)
        {
            var stats = new SocialCloud.ReportStats
            {
                roadPieces = int.MaxValue, contracts = 200, coopOrders = 40, delivered = 500
            };
            var ack = Result();
            ack.club = new SocialCloud.ReportClub { kind = kind, amount = cap };
            Assert.IsTrue(SocialReportAck.Matches(ack, mode, 70, false, stats));
            ack.club.amount++;
            Assert.IsFalse(SocialReportAck.Matches(ack, mode, 70, false, stats));
            ack.club = new SocialCloud.ReportClub { kind = "wins", amount = 1 };
            Assert.IsFalse(SocialReportAck.Matches(ack, mode, 70, false, stats));
        }

        [Test]
        public void DuplicateDoesNotAnnounceProgressOrUnlockLogo()
        {
            var ack = Result();
            ack.club = new SocialCloud.ReportClub { kind = "wins" };
            Assert.IsTrue(SocialReportAck.Matches(ack, "classic", 70, false, Stats));
            Assert.IsNull(SocialCloud.ClubReportNotice(ack.club, true));
            ack.club.closed = true;
            Assert.IsFalse(SocialReportAck.Matches(ack, "classic", 70, false, Stats));
            ack.club.closed = false;
            ack.club.amount = 1;
            ack.club.logo = "1.1.1.1";
            Assert.IsFalse(SocialReportAck.Matches(ack, "classic", 70, false, Stats));
        }

        [TestCase(true, "logo", "Weekly", "delivery", "deliveries")]
        [TestCase(false, "логотип", "Клуб", "груз.", "груз.")]
        public void NewsOnlyPromisesConfirmedRewards(bool english, string logo, string goal, string one, string many)
        {
            var ack = Result();
            ack.club = new SocialCloud.ReportClub { kind = "cargo", amount = 1 };
            StringAssert.Contains(one, SocialCloud.ClubReportNotice(ack.club, english));
            ack.club.amount = 8;
            StringAssert.Contains(many, SocialCloud.ClubReportNotice(ack.club, english));
            ack.club.closed = true;
            Assert.IsTrue(SocialReportAck.Matches(ack, "magnate", 70, false, Stats));
            string notice = SocialCloud.ClubReportNotice(ack.club, english);
            StringAssert.Contains(goal, notice);
            StringAssert.DoesNotContain(logo, notice);
            ack.club.logo = "1.1.1.1";
            Assert.IsTrue(SocialReportAck.Matches(ack, "magnate", 70, false, Stats));
            StringAssert.Contains(logo, SocialCloud.ClubReportNotice(ack.club, english));
        }

        [Test]
        public void AcceptsRecordOnlyResponseWithNoClub()
        {
            Assert.IsTrue(SocialReportAck.TryParse(
                "{\"improved\":false,\"best\":0,\"club\":null}", out var response));
            Assert.IsNotNull(response);
            Assert.IsFalse(response.improved);
            Assert.AreEqual(0, response.best);
            Assert.IsNull(response.club);
        }

        [Test]
        public void AcceptsImprovedRecordAndClubContribution()
        {
            Assert.IsTrue(SocialReportAck.TryParse(
                "{\"improved\":true,\"best\":87,\"club\":{\"kind\":\"roads\",\"amount\":3,\"closed\":false,\"logo\":null}}",
                out var response));
            Assert.IsTrue(response.improved);
            Assert.AreEqual(87, response.best);
            Assert.AreEqual("roads", response.club.kind);
            Assert.AreEqual(3, response.club.amount);
        }

        [Test]
        public void AcceptsCompletedClubGoalWithLogo()
        {
            Assert.IsTrue(SocialReportAck.TryParse(
                "{\"improved\":false,\"best\":-100,\"club\":{\"kind\":\"wins\",\"amount\":1,\"closed\":true,\"logo\":\"star.sun.gold.2\"}}",
                out var response));
            Assert.IsTrue(response.club.closed);
            Assert.AreEqual("star.sun.gold.2", response.club.logo);
        }

        [Test]
        public void AcceptsHarmlessUnknownFieldsWithoutConfusingNestedKeys()
        {
            string json = "{\"metadata\":{\"best\":99999,\"array\":[true,null,{\"detail\":\"hi\"}]},\"improved\":false,\"best\":50,\"club\":null}";
            Assert.IsTrue(SocialReportAck.TryParse(json, out var response));
            Assert.AreEqual(50, response.best);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{}")]
        [TestCase("[]")]
        [TestCase("null")]
        [TestCase("not json")]
        [TestCase("{\"improved\":false,\"best\":50}")]
        [TestCase("{\"improved\":false,\"club\":null}")]
        [TestCase("{\"best\":50,\"club\":null}")]
        [TestCase("{\"improved\":\"false\",\"best\":50,\"club\":null}")]
        [TestCase("{\"improved\":0,\"best\":50,\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":\"50\",\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":50.0,\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":1e2,\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":1001,\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":-101,\"club\":null}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":false}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{\"kind\":\"roads\",\"amount\":3,\"closed\":false}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{\"kind\":\"roads\",\"amount\":3,\"closed\":\"false\",\"logo\":null}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{\"kind\":\"roads\",\"amount\":-1,\"closed\":false,\"logo\":null}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{\"kind\":\"roads\",\"amount\":3.5,\"closed\":false,\"logo\":null}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":{\"kind\":\"roads\",\"amount\":3,\"closed\":false,\"logo\":99}}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":null,\"best\":99}")]
        [TestCase("{\"improved\":false,\"best\":50,\"club\":null} trailing")]
        [TestCase("{\"note\":\"\\\"improved\\\":true,\\\"best\\\":55,\\\"club\\\":null\"}")]
        [TestCase("{\"improved\":false,\"best\":01,\"club\":null}")]
        public void RejectsIncompleteMalformedOrSpoofedAcknowledgement(string json)
        {
            Assert.IsFalse(SocialReportAck.TryParse(json, out var response), json);
            Assert.IsNull(response);
        }

        [Test]
        public void RejectsOversizedOrDeeplyNestedAcknowledgement()
        {
            string large = "{\"improved\":false,\"best\":0,\"club\":null,\"padding\":\"" +
                new string('x', SocialReportAck.MaxCharacters) + "\"}";
            Assert.IsFalse(SocialReportAck.TryParse(large, out _));
            string deeplyNested = "{\"improved\":false,\"best\":0,\"club\":null,\"extra\":" +
                new string('[', 20) + "0" + new string(']', 20) + "}";
            Assert.IsFalse(SocialReportAck.TryParse(deeplyNested, out _));
        }

        [Test]
        public void EscapedFieldsCannotImpersonateMissingRootAcknowledgement()
        {
            string json = "{\"log\":\"a \\\"best\\\":9 \\\"improved\\\":true \\\"club\\\":null\"}";
            Assert.IsFalse(SocialReportAck.TryParse(json, out _));
        }
    }
}
