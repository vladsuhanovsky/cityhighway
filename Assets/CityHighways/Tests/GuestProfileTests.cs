using System;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class GuestProfileTests
    {
        const string Key = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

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
            var body = GuestProfiles.Body(player, Key, "1.2");
            StringAssert.Contains("\"action\":\"guest_snapshot\"",body);
            StringAssert.Contains("\"wallet\":9",body);
            StringAssert.Contains("\"wins\":3",body);
            foreach (string forbidden in new [] { "steamId","local-id","private-revision","hidden-item","history","claimedId","ticket" })
                StringAssert.DoesNotContain(forbidden,body);
            StringAssert.DoesNotContain(Key,JsonUtility.ToJson(player));
            player.name = "New name";
            StringAssert.Contains(Key,GuestProfiles.Body(player,Key,"1.2"));
            player.steamId = "123456";
            Assert.IsNull(GuestProfiles.Body(player,Key,"1.2"));
        }

        [Test]
        public void NoAnonymousUploadUntilNamedAndValid()
        {
            var p = new PlayerProfile {name="Test", needsNickname=true};
            Assert.IsNull(GuestProfiles.Body(p,Key,"v"));
            p.needsNickname = false;
            Assert.IsNull(GuestProfiles.Body(p,"","v"));
            Assert.IsNull(GuestProfiles.Body(p,new string('0',64),"v"));
            p.wins=2;
            Assert.IsNull(GuestProfiles.Body(p,Key,"v"));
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
            string reply = "{\"id\":\"" + id + "\",\"verified\":false}";
            Assert.True(GuestProfiles.Accepted(reply,id));
            Assert.False(GuestProfiles.Accepted(reply,"steam:123456"));
            Assert.False(GuestProfiles.Accepted(reply.Replace("false","true"),id));
            Assert.False(GuestProfiles.Accepted("{}",id));
        }
    }
}
