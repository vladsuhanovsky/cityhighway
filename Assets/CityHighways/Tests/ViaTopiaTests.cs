using System;
using System.IO;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Networking;

namespace CityHighways.Tests
{
    public class ViaTopiaTests
    {
        [Test]
        public void UnityRequestsUseOnlyTheCurrentKitHeaderWithoutSending()
        {
            using (var request = new UnityWebRequest("https://example.invalid/", UnityWebRequest.kHttpVerbPOST))
            {
                request.SetRequestHeader("apikey", "local-test");
                CloudProfiles.ApplyStageHeader(request);
                Assert.AreEqual("local-test", request.GetRequestHeader("apikey"));
                string actual = request.GetRequestHeader("X-ViaTopia-Stage");
                Assert.AreEqual(CloudProfiles.StageId, actual ?? "");
                Assert.AreEqual(SocialCloud.StageId, CloudProfiles.StageId);
            }
        }

        [Test]
        public void MenuLoadsTheRealTransparentTitleWithoutMipmaps()
        {
            var image = MenuWordmark.Home(530, 88) as Image;
            Assert.NotNull(image);
            Assert.AreEqual("home-viatopia", image.name);
            Assert.AreEqual(PickingMode.Ignore, image.pickingMode);
            Assert.AreSame(MenuWordmark.Texture, image.image);
            Assert.AreEqual(1774, image.image.width);
            Assert.AreEqual(887, image.image.height);
            Assert.AreEqual(1, MenuWordmark.Texture.mipmapCount);
            Assert.AreEqual(FilterMode.Point, image.image.filterMode);
            Assert.AreEqual(MenuWordmark.UV, image.uv);
            Assert.AreEqual(ScaleMode.ScaleToFit, image.scaleMode);
            Assert.AreEqual("ViaTopia", ((Label)MenuWordmark.Create(null, 320)).text);
        }

        [TestCase(320, 42)]
        [TestCase(530, 88)]
        [TestCase(640, 90)]
        public void MenuKeepsTitleProportions(int width, int size)
        {
            var mark = MenuWordmark.Home(width, size);
            float w = mark.style.width.value.value, h = mark.style.height.value.value;
            Assert.That(w, Is.InRange(250f, width * 1.12f + .1f));
            Assert.AreEqual(MenuWordmark.Aspect, w / h, .001f);
        }

        [Test]
        public void OldProgressIsReusedAsOneUnitAndAnExistingNewProfileWins()
        {
            string root = Path.Combine(Path.GetTempPath(), "via-" + Guid.NewGuid().ToString("N"));
            string parent = Path.Combine(root, "CityHighways");
            string old = Path.Combine(parent, "City Highways"), current = Path.Combine(parent, "ViaTopia");
            string Resolve() => GameIdentity.Resolve(current, "CityHighways", "ViaTopia");
            try
            {
                Directory.CreateDirectory(current);
                Directory.CreateDirectory(old);
                File.WriteAllText(Path.Combine(old, "Player.log"), "log");
                Assert.AreEqual(current, Resolve());
                string backup = Path.Combine(old, "cityhighways_save.json.bak");
                File.WriteAllText(backup, "backup");
                Assert.AreEqual(old, Resolve());
                Assert.AreEqual(current, GameIdentity.Resolve(current, "Other", "ViaTopia"));
                Assert.AreEqual(current, GameIdentity.Resolve(current, "CityHighways", "ViaTopia Stage"));
                File.WriteAllText(Path.Combine(current, "cityhighways_profiles.json"), "new");
                Assert.AreEqual(current, Resolve());
                Assert.AreEqual("backup", File.ReadAllText(backup));
                Assert.IsFalse(File.Exists(Path.Combine(current, "cityhighways_save.json.bak")));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void OnlyMatchingOverlaysCanRunAsTheIsolatedStageProduct()
        {
            string a = new string('a',32), b = new string('b',32);
            Assert.IsTrue(GameIdentity.MatchesKit("", "", "CityHighways", "ViaTopia"));
            Assert.IsTrue(GameIdentity.MatchesKit(a, a, "CityHighways Stage", "ViaTopia Stage"));
            Assert.IsFalse(GameIdentity.MatchesKit(a, b, "CityHighways Stage", "ViaTopia Stage"));
            Assert.IsFalse(GameIdentity.MatchesKit(a, "", "CityHighways", "ViaTopia"));
            Assert.IsFalse(GameIdentity.MatchesKit("", a, "CityHighways", "ViaTopia"));
            Assert.IsFalse(GameIdentity.MatchesKit(a, a, "CityHighways", "ViaTopia"));
            Assert.IsFalse(GameIdentity.MatchesKit("", "", "CityHighways Stage", "ViaTopia Stage"));
        }

        [Test]
        public void WindowsImportsOnlyRecognizedSettingsWithOrWithoutUnitySuffix()
        {
            Assert.AreEqual("CityHighways.Language", LegacyPreferences.Key("CityHighways.Language_h3812", out bool number));
            Assert.IsFalse(number);
            Assert.AreEqual("CityHighways.TutorialDone.v1", LegacyPreferences.Key("CityHighways.TutorialDone.v1", out number));
            Assert.IsTrue(number);
            Assert.IsNull(LegacyPreferences.Key("CityHighways.Unknown", out _));
            Assert.IsNull(LegacyPreferences.Key("Screenmanager Resolution Width_h182942802", out _));
        }
    }
}
