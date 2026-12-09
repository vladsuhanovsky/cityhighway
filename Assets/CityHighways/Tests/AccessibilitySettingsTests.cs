using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class AccessibilitySettingsTests
    {
        [TestCase(0f, 1f)]
        [TestCase(-1f, 1f)]
        [TestCase(0.1f, 0.9f)]
        [TestCase(0.92f, 0.9f)]
        [TestCase(1.08f, 1.1f)]
        [TestCase(1.24f, 1.2f)]
        [TestCase(1.9f, 1.3f)]
        public void ScaleMatchesMenuOption(float input, float expected)
        {
            Assert.AreEqual(expected, DisplaySettings.NormalizeUiScale(input), 0.0001f);
            Assert.AreEqual(expected, DisplaySettings.UiScales[DisplaySettings.UiScaleIndex(input)], 0.0001f);
        }

        [Test]
        public void NonFiniteScaleUsesDefault()
        {
            Assert.AreEqual(1f, DisplaySettings.NormalizeUiScale(float.NaN));
            Assert.AreEqual(1f, DisplaySettings.NormalizeUiScale(float.PositiveInfinity));
            Assert.AreEqual(1f, DisplaySettings.NormalizeUiScale(float.NegativeInfinity));
        }

        [Test]
        public void OldAndNewSettingsKeepCompatibleAccessibilityValues()
        {
            var old = DisplaySettings.FromJson("{\"volume\":0.8}");
            Assert.AreEqual(1f, old.uiScale);
            Assert.IsFalse(old.reducedMotion);
            var saved = new DisplaySettings { uiScale = 1.2f, reducedMotion = true, musicEnabled = true, musicVolume = 0f };
            var restored = DisplaySettings.FromJson(JsonUtility.ToJson(saved));
            Assert.AreEqual(1.2f, restored.uiScale, 0.0001f);
            Assert.IsTrue(restored.reducedMotion);
            Assert.IsTrue(restored.musicEnabled);
            Assert.AreEqual(0f, restored.musicVolume);
            var copy = new DisplaySettings();
            copy.CopyFrom(new DisplaySettings { uiScale = 1.08f, reducedMotion = true });
            Assert.AreEqual(1.1f, copy.uiScale, 0.0001f);
            Assert.IsTrue(copy.reducedMotion);
            Assert.AreEqual(1f, old.minimapScale);
            Assert.AreEqual(1f, old.mapTooltipScale);
            var resized = DisplaySettings.FromJson("{\"minimapScale\":1.28,\"mapTooltipScale\":0.92}");
            Assert.AreEqual(1.3f, resized.minimapScale);
            Assert.AreEqual(.9f, resized.mapTooltipScale);
        }

        [Test, Description("Применяет настройки оформления и сохраняет остальные параметры экрана и звука.")]
        public void ThemeRoundTripChangesOnlyVisualPreferences()
        {
            var source = new DisplaySettings
            {
                menuPalette = 2, menuLight = 1, uiScale = 1.2f, minimapScale = .9f, mapTooltipScale = 1.3f,
                menuKeyArt = false, showMinimap = false, reducedMotion = true,
                accessiblePlayerColors = true, showOwnerMarkers = true
            };
            var target = new DisplaySettings { width = 1280, height = 800, volume = .4f, fullscreen = false };
            Assert.IsTrue(InterfaceThemeProfile.TryApply(InterfaceThemeProfile.Export(source), target));
            Assert.AreEqual(InterfaceThemeProfile.Export(source), InterfaceThemeProfile.Export(target));
            Assert.AreEqual(1280, target.width);
            Assert.AreEqual(800, target.height);
            Assert.AreEqual(.4f, target.volume);
            Assert.IsFalse(target.fullscreen);
        }

        [Test, Description("Отклоняет неподдерживаемые темы без частичного применения.")]
        public void InvalidThemeDoesNotMutateSettings()
        {
            var settings = new DisplaySettings { menuPalette = 1, minimapScale = 1.2f };
            string before = JsonUtility.ToJson(settings);
            string valid = InterfaceThemeProfile.Export(settings);
            var wrongPalette = JsonUtility.FromJson<InterfaceThemeProfile>(valid);
            wrongPalette.menuPalette = 99;
            var wrongScale = JsonUtility.FromJson<InterfaceThemeProfile>(valid);
            wrongScale.mapTooltipScale = 20f;
            var unknownOption = JsonUtility.FromJson<InterfaceThemeProfile>(valid);
            unknownOption.visualOptions = new[] { "city3DQuality" };
            var duplicates = JsonUtility.FromJson<InterfaceThemeProfile>(valid);
            duplicates.visualOptions = new[] { "showMinimap", "showMinimap" };
            foreach (string invalid in new[]
            {
                "{}", "не JSON", new string(' ', InterfaceThemeProfile.MaximumLength + 1),
                valid.Replace("cityhighways-interface-theme", "other-format"),
                JsonUtility.ToJson(wrongPalette), JsonUtility.ToJson(wrongScale),
                JsonUtility.ToJson(unknownOption), JsonUtility.ToJson(duplicates)
            })
            {
                Assert.IsFalse(InterfaceThemeProfile.TryApply(invalid, settings));
                Assert.AreEqual(before, JsonUtility.ToJson(settings));
            }
        }

        [Test]
        public void KnownContrastEndpointsAreCorrect()
        {
            Assert.AreEqual(21f, Palette.ContrastRatio(Color.white, Color.black), 0.001f);
            Assert.AreEqual(1f, Palette.ContrastRatio(Color.white, Color.white), 0.001f);
        }

        [Test]
        public void SolidPlayerAndResourceFillsHaveReadableForeground()
        {
            foreach (Color background in Palette.Players)
                Assert.GreaterOrEqual(Palette.ContrastRatio(background, Palette.TextOn(background)), 4.5f);
            for (int i = 0; i < ResourceInfo.Count; i++)
            {
                Color background = Palette.Card((Resource)i);
                Assert.GreaterOrEqual(Palette.ContrastRatio(background, Palette.TextOn(background)), 4.5f);
            }
        }

        [Test]
        public void SteelFillNoLongerGetsLowContrastWhiteText()
        {
            Color background = Palette.Card(Resource.Steel);
            Assert.Less(Palette.ContrastRatio(background, Color.white), 4.5f);
            Assert.GreaterOrEqual(Palette.ContrastRatio(background, Palette.TextOn(background)), 4.5f);
        }

        [Test]
        public void SolidSrgbSamplesMeetTarget()
        {
            for (int r = 0; r <= 10; r++)
            for (int g = 0; g <= 10; g++)
            for (int b = 0; b <= 10; b++)
            {
                var background = new Color(r / 10f, g / 10f, b / 10f);
                Assert.GreaterOrEqual(Palette.ContrastRatio(background, Palette.TextOn(background)), 4.5f);
            }
        }
    }
}
