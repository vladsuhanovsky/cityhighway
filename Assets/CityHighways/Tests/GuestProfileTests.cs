using System;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class GuestProfileTests
    {
        const string Key = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        static GuestProfiles.Cursor Started()
        {
            var cursor = new GuestProfiles.Cursor();
            cursor.Begin();
            return cursor;
        }

        static string Reply(string result, string revision) =>
            "{\"id\":\"guest:test\",\"verified\":false,\"result\":\"" + result + "\",\"revision\":\"" + revision + "\"}";

        [Test]
        public void ScopeIsLocalToOneBookAndDeployment()
        {
            var owner = Guid.NewGuid().ToString("N");
            const string url = "https://stage.example.invalid";
            var a = GuestProfiles.Scope(owner, "a", url);
            Assert.IsNotNull(a);
            Assert.IsNull(GuestProfiles.Scope("", "a", url));
            Assert.IsNull(GuestProfiles.Scope(Guid.Empty.ToString("N"), "a", url));
            Assert.AreNotEqual(a, GuestProfiles.Scope(owner, "b", url));
            Assert.AreNotEqual(a, GuestProfiles.Scope(owner, "a", "https://another.invalid"));
            Assert.AreNotEqual(a, GuestProfiles.Scope(Guid.NewGuid().ToString("N"), "a", url));
        }

        [Test]
        public void SummaryOmitsInventoryLocalIdentifiersAndCloudState()
        {
            var player = new PlayerProfile { name = "Pilot", games = 8, wins = 3, wallet = 9,
                campaignId = "local-id", cloudRevision = "private-revision" };
            player.owned.Add("hidden-item");
            var body = GuestProfiles.Body(player, Key, "1.2", Started());
            StringAssert.Contains("\"action\":\"guest_snapshot\"",body);
            StringAssert.Contains("\"wallet\":9",body);
            StringAssert.Contains("\"wins\":3",body);
            foreach (string forbidden in new [] { "steamId","local-id","private-revision","hidden-item","history","claimedId","ticket" })
                StringAssert.DoesNotContain(forbidden,body);
            StringAssert.DoesNotContain(Key,JsonUtility.ToJson(player));
            player.name = "New name";
            StringAssert.Contains(Key,GuestProfiles.Body(player,Key,"1.2",Started()));
            player.steamId = "123456";
            Assert.IsNull(GuestProfiles.Body(player,Key,"1.2",Started()));
        }

        [Test]
        public void NoAnonymousUploadUntilNamedAndValid()
        {
            var p = new PlayerProfile {name="Test", needsNickname=true};
            Assert.IsNull(GuestProfiles.Body(p,Key,"v",Started()));
            p.needsNickname = false;
            Assert.IsNull(GuestProfiles.Body(p,"","v",Started()));
            Assert.IsNull(GuestProfiles.Body(p,new string('0',64),"v",Started()));
            p.wins=2;
            Assert.IsNull(GuestProfiles.Body(p,Key,"v",Started()));
        }

        [Test]
        public void OnlyThePublicGuestIdentifierCanAcknowledgeThisSnapshot()
        {
            var secret = GuestProfiles.NewKey();
            string id = GuestProfiles.SupportId(secret);
            Assert.AreEqual(64,secret.Length);
            Assert.AreEqual(38,id.Length);
            StringAssert.StartsWith("guest:",id);
            Assert.AreNotEqual(id,GuestProfiles.SupportId(GuestProfiles.NewKey()));
            Assert.IsNull(GuestProfiles.SupportId(id));
            var cursor = Started();
            string reply = Reply("saved",cursor.Pending);
            var before = cursor.Serialized;
            foreach (var bad in new [] {reply.Replace("false","true"), "{}", "bad json",
                Reply("repeat",Guid.NewGuid().ToString("N")),reply.Replace("guest:test","steam:123456")})
                Assert.AreEqual(GuestProfiles.State.Retry, cursor.Receive(200,bad,"guest:test"));
            Assert.AreEqual(before,cursor.Serialized);
            Assert.AreEqual(GuestProfiles.State.Current,cursor.Receive(200,reply,"guest:test"));
        }

        [TestCase("repeat", GuestProfiles.State.Current)]
        [TestCase("refresh", GuestProfiles.State.Pending)]
        public void LostReplyUsesThePendingRevisionAfterRestart(string result, object expected)
        {
            var cursor = Started();
            string revision = cursor.Pending;
            var player = new PlayerProfile {name="Local"};
            var body = GuestProfiles.Body(player,Key,"1",cursor);
            StringAssert.Contains("\"baseRevision\":\"none\"",body);
            StringAssert.Contains(revision,body);
            cursor = new GuestProfiles.Cursor(cursor.Serialized);
            cursor.Begin();
            Assert.AreEqual(revision,cursor.Pending);
            Assert.AreEqual(expected,cursor.Receive(200,Reply(result,revision),"guest:test"));
            Assert.AreEqual(revision,cursor.Base);
            Assert.IsNull(cursor.Pending);
            cursor.Begin();
            Assert.AreNotEqual(revision,cursor.Pending);
            StringAssert.Contains(revision,GuestProfiles.Body(player,Key,"1",cursor));
        }

        [Test]
        public void ConflictSurvivesRestartAndOnlyTheReviewedVersionCanBeReplaced()
        {
            var cursor = Started();
            var other = Guid.NewGuid().ToString("N");
            var conflict = Reply("conflict",other);
            var pending = cursor.Pending;
            Assert.AreEqual(GuestProfiles.State.Retry,cursor.Receive(200,conflict,"guest:test"));
            Assert.AreEqual(GuestProfiles.State.Conflict,cursor.Receive(409,conflict,"guest:test"));
            cursor = new GuestProfiles.Cursor(cursor.Serialized);
            cursor.Begin();
            Assert.AreEqual(other,cursor.Conflict);
            Assert.IsNull(GuestProfiles.Body(new PlayerProfile {name="Test"},Key,"1",cursor));
            Assert.False(cursor.Confirm(pending));
            Assert.True(cursor.Confirm(other));
            cursor.Begin();
            Assert.AreEqual(other,cursor.Base);
            Assert.AreNotEqual(pending,cursor.Pending);
            Assert.AreEqual(GuestProfiles.State.Conflict,cursor.Receive(409,Reply("conflict","none"),"guest:test"));
            Assert.False(cursor.Confirm(other));
        }
    }
}
