using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    [Serializable]
    internal sealed class InterfaceThemeProfile
    {
        internal const int MaximumLength = 4096;
        const string Format = "cityhighways-interface-theme";
        const int Version = 1;
        static readonly HashSet<string> KnownOptions = new HashSet<string>(StringComparer.Ordinal)
        {
            "menuKeyArt", "showMinimap", "reducedMotion", "accessiblePlayerColors", "showOwnerMarkers"
        };

        public string format;
        public int version;
        public int menuPalette = -1;
        public int menuLight = -1;
        public float uiScale;
        public float minimapScale;
        public float mapTooltipScale;
        public string[] visualOptions;

        internal static string Export(DisplaySettings settings)
        {
            var options = new List<string>();
            if (settings.menuKeyArt) options.Add("menuKeyArt");
            if (settings.showMinimap) options.Add("showMinimap");
            if (settings.reducedMotion) options.Add("reducedMotion");
            if (settings.accessiblePlayerColors) options.Add("accessiblePlayerColors");
            if (settings.showOwnerMarkers) options.Add("showOwnerMarkers");
            return JsonUtility.ToJson(new InterfaceThemeProfile
            {
                format = Format,
                version = Version,
                menuPalette = Mathf.Clamp(settings.menuPalette, 0, MenuBackground.PaletteNames.Length - 1),
                menuLight = Mathf.Clamp(settings.menuLight, 0, 2),
                uiScale = DisplaySettings.NormalizeUiScale(settings.uiScale),
                minimapScale = DisplaySettings.NormalizeUiScale(settings.minimapScale),
                mapTooltipScale = DisplaySettings.NormalizeUiScale(settings.mapTooltipScale),
                visualOptions = options.ToArray()
            }, true);
        }

        internal static bool TryApply(string json, DisplaySettings settings)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > MaximumLength) return false;
            var profile = new InterfaceThemeProfile();
            try { JsonUtility.FromJsonOverwrite(json, profile); }
            catch (ArgumentException) { return false; }

            if (profile.format != Format || profile.version != Version ||
                profile.menuPalette < 0 || profile.menuPalette >= MenuBackground.PaletteNames.Length ||
                profile.menuLight < 0 || profile.menuLight > 2 ||
                Array.IndexOf(DisplaySettings.UiScales, profile.uiScale) < 0 ||
                Array.IndexOf(DisplaySettings.UiScales, profile.minimapScale) < 0 ||
                Array.IndexOf(DisplaySettings.UiScales, profile.mapTooltipScale) < 0 ||
                profile.visualOptions == null || profile.visualOptions.Length > KnownOptions.Count)
                return false;

            var options = new HashSet<string>(StringComparer.Ordinal);
            foreach (string option in profile.visualOptions)
                if (!KnownOptions.Contains(option) || !options.Add(option)) return false;

            settings.menuPalette = profile.menuPalette;
            settings.menuLight = profile.menuLight;
            settings.uiScale = profile.uiScale;
            settings.minimapScale = profile.minimapScale;
            settings.mapTooltipScale = profile.mapTooltipScale;
            settings.menuKeyArt = options.Contains("menuKeyArt");
            settings.showMinimap = options.Contains("showMinimap");
            settings.reducedMotion = options.Contains("reducedMotion");
            settings.accessiblePlayerColors = options.Contains("accessiblePlayerColors");
            settings.showOwnerMarkers = options.Contains("showOwnerMarkers");
            return true;
        }
    }
}
