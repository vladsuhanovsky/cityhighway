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

        static GuestProfiles.Comparison Review(string revision)
        {
            var json = Reply("review",revision).TrimEnd('}') + ",\"name\":\"Guest\",\"games\":5,\"wins\":2,\"wallet\":12}";
            return GuestProfiles.Comparison.Read(200,json,"guest:test");
        }

        [Test]
        public void ComparisonNeverSendsLocalStatisticsOrAcceptsMalformedSummaries()
        {
            var body = GuestProfiles.ReviewBody(Key);
            StringAssert.Contains("guest_review",body);
            foreach (var field in new[]{"wallet","games","wins","revision","name"})
                StringAssert.DoesNotContain(field,body);
            Assert.IsNull(GuestProfiles.ReviewBody("guest:test"));
            var revision = Guid.NewGuid().ToString("N");
            var good = Review(revision);
            Assert.AreEqual("Guest",good.name);
            Assert.AreEqual(12,good.wallet);
            Assert.IsNull(Review("none"));
            var json = JsonUtility.ToJson(good);
            Assert.IsNull(GuestProfiles.Comparison.Read(503,json,"guest:test"));
            foreach (var bad in new[]{Reply("review",revision),Reply("missing",revision),
                json.Replace("guest:test","guest:other"),json.Replace("false","true"),
                json.Replace("Guest","<tag>"),json.Replace("\"wins\":2","\"wins\":6"),"bad json"})
                Assert.IsNull(GuestProfiles.Comparison.Read(200,bad,"guest:test"),bad);
        }

        [Test]
        public void ReviewUsesTheLatestReadAndAnotherConcurrentChangePausesAgain()
        {
            var cursor = Started();
            string Next() => Guid.NewGuid().ToString("N");
            Assert.AreEqual(GuestProfiles.State.Conflict,cursor.Receive(409,Reply("conflict",Next()),"guest:test"));
            var newer = Review(Next());
            Assert.True(cursor.Confirm(newer));
            Assert.AreEqual(newer.revision,cursor.Base);
            Assert.False(cursor.Confirm(newer));
            cursor.Begin();
            var latest = Next();
            Assert.AreEqual(GuestProfiles.State.Conflict,cursor.Receive(409,Reply("conflict",latest),"guest:test"));
            Assert.AreEqual(latest,new GuestProfiles.Cursor(cursor.Serialized).Conflict);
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
            Assert.False(cursor.Confirm(null));
            var check = Review(other);
            Assert.True(cursor.Confirm(check));
            cursor.Begin();
            Assert.AreEqual(other,cursor.Base);
            Assert.AreNotEqual(pending,cursor.Pending);
            Assert.AreEqual(GuestProfiles.State.Conflict,cursor.Receive(409,Reply("conflict","none"),"guest:test"));
            Assert.True(cursor.Confirm(GuestProfiles.Comparison.Read(200,Reply("missing","none"),"guest:test")));
            Assert.AreEqual("none",cursor.Base);
        }

        static PlayerProfile LocalGuest() => new PlayerProfile {name="Guest",games=5,wins=2,wallet=12};

        static GuestProfiles.Cursor Confirmed(PlayerProfile player)
        {
            var c = new GuestProfiles.Cursor();
            var body = c.Prepare(player,Key,"1",out var stamp,out var checking);
            Assert.False(checking);
            StringAssert.Contains("guest_snapshot",body);
            Assert.AreEqual(GuestProfiles.State.Current,c.Receive(200,Reply("saved",c.Pending),"guest:test",stamp));
            return c;
        }

        [Test]
        public void RestartAndUnrelatedSavesOnlyReadAnUnchangedSnapshot()
        {
            var player = LocalGuest();
            var c = Confirmed(player);
            var receipt = c.Receipt;
            Assert.False(receipt.Contains(Key) || receipt.Contains("Guest"));
            var revision = c.Base;
            player.campaignId="new-campaign";
            player.owned.Add("another-hat");
            for (var i=0;i<3;i++)
            {
                c = new GuestProfiles.Cursor(c.Serialized,receipt);
                var body = c.Prepare(player,Key,"1",out var stamp,out var checking);
                Assert.True(checking);
                Assert.AreEqual(GuestProfiles.ReviewBody(Key),body);
                Assert.IsNull(c.Pending);
                Assert.AreEqual(GuestProfiles.State.Current,c.Check(Review(revision),Key,"1",stamp));
                Assert.AreEqual(revision,c.Base);
                Assert.AreEqual(receipt,c.Receipt);
            }
        }

        [TestCase("name")]
        [TestCase("wallet")]
        [TestCase("games")]
        [TestCase("wins")]
        [TestCase("version")]
        public void AnySharedChangeQueuesOneConditionalWrite(string field)
        {
            var player=LocalGuest();
            var c=Confirmed(player);
            var original=c.Base;
            if(field=="name") player.name="New";
            if(field=="wallet") player.wallet++;
            if(field=="games") player.games++;
            if(field=="wins") player.wins++;
            var version=field=="version"?"2":"1";
            var body=c.Prepare(player,Key,version,out var stamp,out var checking);
            Assert.False(checking);
            StringAssert.Contains("\"baseRevision\":\""+original+"\"",body);
            var pending=c.Pending;
            c=new GuestProfiles.Cursor(c.Serialized,c.Receipt);
            Assert.AreEqual(body,c.Prepare(player,Key,version,out _,out checking));
            Assert.False(checking);
            Assert.AreEqual(GuestProfiles.State.Current,c.Receive(200,Reply("repeat",pending),"guest:test",stamp));
            Assert.True(c.Unchanged(stamp));
        }

        [Test]
        public void ReceiptCannotHideAPendingRetryOrAChangeDuringARequest()
        {
            var p=LocalGuest();
            var c=Confirmed(p);
            c.Prepare(p,Key,"1",out var old,out var checking);
            Assert.True(checking);
            p.games++;
            Assert.AreEqual(GuestProfiles.State.Current,c.Check(Review(c.Base),Key,"1",old));
            Assert.False(c.Unchanged(GuestProfiles.Stamp(p,Key,"1")));
            c.Prepare(p,Key,"1",out var sent,out checking);
            Assert.False(checking);
            var pending=c.Pending;
            p.games--;
            var restored=new GuestProfiles.Cursor(c.Serialized,c.Receipt);
            restored.Prepare(p,Key,"1",out var current,out checking);
            Assert.False(checking);
            Assert.AreEqual(pending,restored.Pending);
            Assert.AreNotEqual(sent,current);
            Assert.AreEqual(GuestProfiles.State.Pending,
                restored.Receive(200,Reply("refresh",pending),"guest:test",current));
            Assert.IsEmpty(restored.Receipt);
            Assert.False(restored.Unchanged(current));
        }

        [TestCase("new")]
        [TestCase("missing")]
        [TestCase("diverged")]
        public void ReadCannotOverwriteAMissingOrChangedServerSnapshot(string reason)
        {
            var p=LocalGuest();
            var c=Confirmed(p);
            var old=c.Base;
            var remote=reason=="missing"?GuestProfiles.Comparison.Read(200,Reply("missing","none"),"guest:test"):
                Review(reason=="new"?Guid.NewGuid().ToString("N"):old);
            if(reason=="diverged")remote.wallet++;
            c.Prepare(p,Key,"1",out var stamp,out _);
            Assert.AreEqual(GuestProfiles.State.Conflict,c.Check(remote,Key,"1",stamp));
            c=new GuestProfiles.Cursor(c.Serialized,c.Receipt);
            Assert.AreEqual(old,c.Base);
            Assert.AreEqual(remote.revision,c.Conflict);
            Assert.IsNull(c.Prepare(p,Key,"1",out _,out _));
            Assert.True(c.Confirm(remote));
            StringAssert.Contains("guest_snapshot",c.Prepare(p,Key,"1",out _,out _));
        }

        [Test]
        public void MalformedReceiptsAndFailedReadsNeverCountAsAcknowledgements()
        {
            var p=LocalGuest();
            var c=Confirmed(p);
            var stamp=GuestProfiles.Stamp(p,Key,"1");
            foreach(var bad in new[]{null,"","invalid",c.Receipt.Replace(c.Base,Guid.NewGuid().ToString("N")),c.Receipt+"0"})
                Assert.False(new GuestProfiles.Cursor(c.Serialized,bad).Unchanged(stamp));
            Assert.False(c.Unchanged(GuestProfiles.Stamp(p,new string('b',64),"1")));
            Assert.AreEqual(GuestProfiles.State.Retry,c.Check(null,Key,"1",stamp));
            Assert.True(c.Unchanged(stamp));
            Assert.IsNull(c.Conflict);
        }
    }
}
