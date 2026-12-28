using System.Collections;
using CityHighways.Core;
using CityHighways.Net;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CityHighways.PlayModeTests
{
    public sealed class OnlineLinkTests
    {
        [UnityTest]
        public IEnumerator RejoinShowsMatchThenSeatWithoutResettingClockOrShowingPrivateValues()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Return check");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            try
            {
                owner.SetActive(true);
                var root = document.rootVisualElement;
                root.style.width = 360;
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    double now = 0;
                    var hub = new LoopbackHub();
                    using var raw = hub.CreateHost();
                    string expected = System.Guid.NewGuid().ToString("N");
                    string key = ReconnectCredentialCache.NewKey();
                    using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Private guest",
                        () => now, key, expected, 1);
                    var card = new OnlineConnectionCard(guest, "LAN", true, () => { });
                    root.Add(card);
                    guest.Poll();
                    now = 5;
                    card.Refresh();
                    yield return null;
                    yield return null;
                    var title = card.Q<Label>("online-connection-title");
                    var clock = card.Q<Label>("online-connection-clock");
                    var hint = card.Q<Label>("online-connection-hint");
                    StringAssert.Contains(code == "ru" ? "Проверяем партию" : "Checking the match", title.text);
                    StringAssert.Contains(code == "ru" ? "ключ" : "key", hint.text);
                    StringAssert.Contains("10", clock.text);
                    string original = clock.text;
                    void CheckPanel()
                    {
                        Assert.Greater(title.worldBound.height, 0);
                        Assert.LessOrEqual(title.worldBound.xMax, clock.worldBound.xMin + 1);
                        card.Query<Label>().ForEach(label =>
                        {
                            StringAssert.DoesNotContain(expected, label.text);
                            StringAssert.DoesNotContain(key, label.text);
                            StringAssert.DoesNotContain("Private guest", label.text);
                            Assert.LessOrEqual(label.worldBound.xMax, root.worldBound.xMax + 1);
                        });
                    }
                    CheckPanel();
                    raw.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    {
                        type = NetMessage.ReturnInfo, version = NetCodec.ProtocolVersion, matchId = expected
                    }));
                    guest.Poll();
                    card.Refresh();
                    yield return null;
                    Assert.AreEqual(original, clock.text);
                    StringAssert.Contains(code == "ru" ? "место" : "seat", title.text);
                    CheckPanel();
                    raw.Send(guest.Transport.LocalId, NetCodec.Encode(new NetMessage
                    {
                        type = NetMessage.ReturnDenied, matchId = expected
                    }));
                    guest.Poll();
                    card.Refresh();
                    Assert.AreEqual(DisplayStyle.None, card.style.display.value);
                    string reason = OnlineConnectionCard.Failure(guest, "fallback");
                    StringAssert.Contains(code == "ru" ? "Место" : "seat", reason);
                    StringAssert.DoesNotContain(expected, reason);
                    card.RemoveFromHierarchy();
                }
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }

        [UnityTest]
        public IEnumerator IdleWarningFitsNarrowPanelAndClearsWhenHostReturns()
        {
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = theme;
            var owner = new GameObject("Connection countdown");
            owner.SetActive(false);
            var document = owner.AddComponent<UIDocument>();
            document.panelSettings = settings;
            string language = LocalizationService.Language;
            double now = 0;
            var hub = new LoopbackHub();
            using var host = new HostSession(hub.CreateHost(), CityHighwaysApp.LoadMap, "Host", () => now);
            using var guest = new ClientSession(hub.Connect(), CityHighwaysApp.LoadMap, "Guest", () => now);
            try
            {
                owner.SetActive(true);
                void Pump()
                {
                    for (int i = 0; i < 3; i++) { guest.Poll(); host.Poll(); }
                }
                Pump();
                host.StartGame(new GameStartInfo
                {
                    players = new[] { "Host", "Guest" }, characters = new int[2],
                    seed = 9, config = new GameConfig()
                }, GameSetup.Maps[0].Path, 0);
                Pump();

                var root = document.rootVisualElement;
                root.style.width = 360;
                var hint = new VisualElement();
                var banner = new OnlineRecoveryBanner(8, hint);
                root.Add(hint);
                root.Add(banner);
                var title = banner.Q<Label>("online-recovery-title");
                var detail = banner.Q<Label>("online-recovery-detail");

                now = NetSession.LinkWarningAfter - 1;
                guest.Poll();
                banner.Tick(guest, 0);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                now++;
                guest.Poll();
                foreach (string code in new[] { "ru", "en" })
                {
                    LocalizationService.SetLanguage(code, savePreference: false);
                    banner.Tick(guest, 0);
                    yield return null;
                    yield return null;
                    Assert.AreEqual(DisplayStyle.Flex, banner.style.display.value);
                    Assert.AreEqual(Visibility.Hidden, hint.style.visibility.value);
                    StringAssert.Contains(code == "ru" ? "ведущим" : "host", title.text);
                    StringAssert.Contains("15", detail.text);
                    Assert.Greater(detail.worldBound.height, 0);
                    banner.Query<VisualElement>().ForEach(child =>
                    {
                        Assert.AreEqual(PickingMode.Ignore, child.pickingMode);
                        Assert.GreaterOrEqual(child.worldBound.xMin, root.worldBound.xMin - 1);
                        Assert.LessOrEqual(child.worldBound.xMax, root.worldBound.xMax + 1);
                    });
                }

                now = NetSession.LinkTimeout - 1;
                guest.Poll();
                banner.Tick(guest, 0);
                StringAssert.Contains("1 s", detail.text);
                Assert.IsFalse(guest.AwaitingHost);
                Pump();
                banner.Tick(guest, 0);
                Assert.AreEqual(DisplayStyle.None, banner.style.display.value);
                Assert.AreEqual(StyleKeyword.Null, hint.style.visibility.keyword);
                Assert.IsFalse(guest.IsClosed);
                Assert.AreEqual(0, guest.Game.History.Count);
            }
            finally
            {
                LocalizationService.SetLanguage(language, savePreference: false);
                Object.Destroy(owner);
                Object.Destroy(theme);
                Object.Destroy(settings);
            }
        }
    }
}
