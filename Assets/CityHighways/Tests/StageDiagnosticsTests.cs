using System;
using System.Text;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace CityHighways.Tests
{
    public class StageDiagnosticsTests
    {
        const string Build = "abcd1234abcd1234abcd1234";
        const string Release = "abcdef123456abcdef123456";
        const string Stage = "11223344556677881122334455667788";
        const string Key = "sb_publishable_xxxxxxxxxxxxxxxxxxxxxxx";
        const string Origin = "https://stage.example.invalid";

        [Test]
        public void BothOverlaysMustComeFromOneUpdateEvenIfTheStageIdWasPreserved()
        {
            var stamp = Build + "." + Release + "." + Release;
            Assert.True(GameIdentity.SameBuild(true,stamp,stamp));
            Assert.True(GameIdentity.SameBuild(false,"",""));
            Assert.False(GameIdentity.SameBuild(false,stamp,stamp));
            Assert.False(GameIdentity.SameBuild(true,stamp,stamp.Replace(Build,Release)));
            Assert.False(GameIdentity.SameBuild(true,stamp,stamp.Replace(Release,Build)));
            foreach (var bad in new[] {null,"",stamp.ToUpperInvariant(),Build,stamp+".",stamp.Replace(Build,new string('0',24))})
                Assert.False(GameIdentity.SameBuild(true,bad,bad));
            Assert.True(GameIdentity.SameBuild(GameIdentity.Staging,CloudProfiles.StageBuild,SocialCloud.StageBuild));
        }

        [Test]
        public void DiagnosticsAreManualAndOnlyVisibleInAnIsolatedReadyStage()
        {
            var card = MenuProfilePage.StageDiagnosticsCard();
            if (!GameIdentity.Staging || !GameIdentity.Ready) { Assert.IsNull(card); return; }
            Assert.NotNull(card);
            Assert.AreEqual("stage-diagnostics", card.name);
            Assert.True(card.Q<Button>("gamepad-stage-check").enabledSelf);
            Assert.AreEqual(DisplayStyle.None,card.Q<Button>("gamepad-stage-copy").style.display.value);
        }

        [TestCase("player-sync")]
        [TestCase("social")]
        public void MetadataProbeNeverIncludesGameplayHeadersOrAPlayer(string service)
        {
            using var request = StageProbe.Request(Origin,Key,Stage,service);
            Assert.AreEqual(Origin+"/functions/v1/"+service,request.url);
            Assert.AreEqual(0,request.redirectLimit);
            Assert.AreEqual(8,request.timeout);
            Assert.AreEqual(Key,request.GetRequestHeader("apikey"));
            Assert.IsNull(request.GetRequestHeader("Authorization"));
            Assert.IsNull(request.GetRequestHeader("X-ViaTopia-Stage"));
            Assert.AreEqual("{\"action\":\"stage_check\",\"stage\":\""+Stage+"\"}",
                Encoding.UTF8.GetString(request.uploadHandler.data));
            Assert.False(request.isDone);
        }

        [Test]
        public void RefuseMalformedSettingsBeforeCreatingARequest()
        {
            foreach(var origin in new[]{"http://stage.invalid",Origin+"/route","https://user@stage.invalid",Origin+"?id=1"})
                Assert.Throws<ArgumentException>(()=>StageProbe.Request(origin,Key,Stage,"social"));
            Assert.Throws<ArgumentException>(()=>StageProbe.Request(Origin,Key,Stage,"../admin"));
            Assert.Throws<ArgumentException>(()=>StageProbe.Request(Origin,"secret",Stage,"social"));
            Assert.Throws<ArgumentException>(()=>StageProbe.Request(Origin,Key,Stage+"\"","social"));
        }

        [Test]
        public void BothDatabaseAndReleaseMustMatch()
        {
            var json = "{\"service\":\"social\",\"ready\":true,\"protocol\":2,\"database\":\"match\",\"release\":\""+Release+"\"}";
            string Code(string value) => StageProbe.Classify("social",Release,200,value);
            Assert.AreEqual("ok",Code(json));
            Assert.AreEqual("release",Code(json.Replace(Release,Build)));
            Assert.AreEqual("release",Code(json.Replace("release","absent")));
            Assert.AreEqual("binding",Code(json.Replace("match","mismatch")));
            Assert.AreEqual("database",Code(json.Replace("match","unavailable")));
            Assert.AreEqual("settings",Code(json.Replace("true","false").Replace("match","unchecked")));
            foreach(var bad in new[]{"{}","broken",null,json.Replace("social","player-sync"),
                json.Replace("true","false"),json.Replace(":2,",":1,"),json+new string(' ',1024)})
                Assert.AreEqual("unexpected",Code(bad));
        }

        [TestCase(0,"offline")]
        [TestCase(401,"access")]
        [TestCase(403,"access")]
        [TestCase(404,"package")]
        [TestCase(429,"limited")]
        [TestCase(502,"gateway")]
        public void GatewayErrorsDoNotExposeResponseBodies(int status,string code)
        {
            Assert.AreEqual(code,StageProbe.Classify("social",Release,status,"private data"));
        }

        [Test]
        public void OnlyCompletedChecksProduceAShareableCode()
        {
            Assert.IsNull(StageProbe.Report(Build,"ok",null));
            Assert.IsNull(StageProbe.Report(Stage,"ok","ok"));
            Assert.AreEqual("VT1-"+Build+"-ok-release",StageProbe.Report(Build,"ok","release"));
            Assert.AreEqual("VT1-"+Build+"-unexpected-unexpected",StageProbe.Report(Build,Key,Origin));
            using var inactive = new StageProbe("social",Release);
            inactive.Dispose();
            inactive.Poll();
            Assert.IsNull(inactive.Code);
        }
    }
}
