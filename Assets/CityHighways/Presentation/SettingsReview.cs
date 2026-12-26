using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    internal enum SettingsGroup { Screen, Sound, Gameplay, Controls, Access, Review }

    /// <summary>
    /// Compare against the values at entry, even after the bounded undo history rolls over.
    /// No PlayerPrefs writes, UI objects or engine calls are needed to build or restore a diff.
    /// </summary>
    internal sealed class SettingsReview
    {
        internal sealed class Change
        {
            internal readonly SettingsGroup Group;
            internal readonly string Id, Caption;
            readonly Func<string> _before, _after;
            readonly Action<DisplaySettings> _revert;

            internal Change(SettingsGroup group, string id, string caption, Func<string> before,
                Func<string> after, Action<DisplaySettings> revert)
            {
                Group = group;
                Id = id;
                Caption = caption;
                _before = before;
                _after = after;
                _revert = revert;
            }

            internal string Before => _before();
            internal string After => _after();
            internal void Revert(DisplaySettings display) => _revert?.Invoke(display);
        }

        readonly DisplaySettings _start;
        readonly bool _sound;
        readonly int _quality;

        internal SettingsReview(DisplaySettings display, bool sound, int quality)
        {
            _start = display.Snapshot();
            _sound = sound;
            _quality = quality;
        }

        // Resolution and key bindings are indivisible. Restoring half a pair or one
        // side of a swapped binding would produce a configuration the UI cannot select.
        internal (bool sound, int quality) Revert(IEnumerable<Change> changes,
            DisplaySettings target, bool sound, int quality)
        {
            foreach (var change in changes)
            {
                change.Revert(target);
                if (change.Id == "sound") sound = _sound;
                if (change.Id == "quality") quality = _quality;
            }
            return (sound, quality);
        }

        const string Detail = "menu.settings.detail.";
        const string Review = "menu.settings_review.";
        static string T(string key) => LocalizationService.Get(key);
        static string Toggle(bool value) => T(value ? "menu.traffic.on" : "menu.traffic.off");
        static string Percent(float value) => Math.Round(value * 100, 1) + "%";
        static string Mode(int value) => T("menu.traffic." + (value == 1 ? "on" : value == 2 ? "off" : "auto"));
        static string Choice(string[] names, int index) =>
            index >= 0 && index < names.Length ? names[index] : index.ToString();

        static string Resolution((int width, int height) size) => size.width > 0 && size.height > 0
            ? size.width + " × " + size.height : T("menu.traffic.auto");

        static string Quality((int selected, int effective) level)
        {
            string name = Choice(QualitySettings.names, level.effective);
            return level.selected < 0 ? T("menu.traffic.auto") + " · " + name : name;
        }

        static string HiddenGuests(WalkOptions walk)
        {
            var names = new[] { "mechanic", "dispatcher", "painter", "botanist", "astronomer" }
                .Where(id => !walk.Invited(id)).Select(id => T("citizen.name." + id)).ToArray();
            return names.Length == 0 ? T(Review + "none") : string.Join(", ", names);
        }

        internal static readonly string[] Actions = { "rotate_left", "rotate_right", "tilt_up", "tilt_down", "north_up" };

        internal static string CameraCaption(CameraAction action) =>
            T("menu.settings.camera_key." + Actions[(int)action]);

        static string Bindings(DisplaySettings display, DisplaySettings other)
        {
            var values = new List<string>();
            for (int i = 0; i < Actions.Length; i++)
            {
                var action = (CameraAction)i;
                var key = DisplaySettings.CameraKey(display, action);
                if (key != DisplaySettings.CameraKey(other, action))
                    values.Add(CameraCaption(action) + " · " + key);
            }
            return string.Join("\n", values);
        }

        internal List<Change> Compare(DisplaySettings now, bool sound, int quality)
        {
            var changes = new List<Change>();
            var old = _start;
            var group = SettingsGroup.Screen;
            void Add<TValue>(string id, string caption, TValue before, TValue after,
                Func<TValue, string> format, Action<DisplaySettings> revert)
            {
                if (EqualityComparer<TValue>.Default.Equals(before, after)) return;
                changes.Add(new Change(group, id, caption, () => format(before), () => format(after), revert));
            }

            Add("fullscreen", Detail + "004", old.fullscreen, now.fullscreen,
                v => T(Detail + (v ? "006" : "007")), d => d.fullscreen = old.fullscreen);
            Add("resolution", Detail + "008", (old.width, old.height), (now.width, now.height),
                Resolution, d => { d.width = old.width; d.height = old.height; });
            Add("quality", Detail + "009", (old.quality, old.quality < 0 ? _quality : old.quality),
                (now.quality, now.quality < 0 ? quality : now.quality), Quality, d => d.quality = old.quality);
            Add("light", Detail + "012", old.menuLight, now.menuLight,
                i => T(Detail + (14 + i).ToString("000")), d => d.menuLight = old.menuLight);
            Add("palette", Detail + "020", old.menuPalette, now.menuPalette,
                i => T("menu.palette." + i), d => d.menuPalette = old.menuPalette);
            Add("festive", "menu.home.festive", old.menuFestive, now.menuFestive, Toggle, d => d.menuFestive = old.menuFestive);
            Add("art", Detail + "022", old.menuKeyArt, now.menuKeyArt, Toggle, d => d.menuKeyArt = old.menuKeyArt);
            Add("weather", Review + "weather", old.menuWeather, now.menuWeather,
                v => T("citizen.weather." + MenuHighwayOverlay.NormalizeWeather(v)), d => d.menuWeather = old.menuWeather);
            Add("walkReduced", "citizen.walk.open", old.menuWalkWhenReduced, now.menuWalkWhenReduced,
                Toggle, d => d.menuWalkWhenReduced = old.menuWalkWhenReduced);
            Add("pace", Review + "pace", old.Walk.PaceKey, now.Walk.PaceKey,
                v => T("citizen.walk." + v), d => d.menuWalkPace = old.menuWalkPace);
            Add("sidewalk", Review + "sidewalk", old.Walk.DecorKey, now.Walk.DecorKey,
                v => T("citizen.walk." + v), d => d.menuSidewalk = old.menuSidewalk);
            Add("solo", "citizen.walk.alone", old.menuSoloWalk, now.menuSoloWalk, Toggle, d => d.menuSoloWalk = old.menuSoloWalk);
            Add("guests", Review + "guests", old.menuHiddenGuests, now.menuHiddenGuests,
                v => HiddenGuests(new WalkOptions(0, 0, false, v)), d => d.menuHiddenGuests = old.menuHiddenGuests);
            Add("speed", Detail + "062", old.cameraSpeed, now.cameraSpeed,
                i => Choice(DisplaySettings.SpeedNames, i), d => d.cameraSpeed = old.cameraSpeed);
            Add("smooth", Detail + "064", old.smoothCamera, now.smoothCamera, Toggle, d => d.smoothCamera = old.smoothCamera);
            Add("left-drag", Detail + "068", old.leftDragRotates, now.leftDragRotates, Toggle, d => d.leftDragRotates = old.leftDragRotates);
            Add("invert-tilt", Detail + "073", old.invertTilt, now.invertTilt, Toggle, d => d.invertTilt = old.invertTilt);
            Add("zoom", Detail + "077", old.zoomSpeed, now.zoomSpeed,
                i => T(Detail + (79 + i).ToString("000")), d => d.zoomSpeed = old.zoomSpeed);

            group = SettingsGroup.Sound;
            Add("sound", Detail + "027", _sound, sound, Toggle, null);
            Add("volume", Detail + "031", old.volume, now.volume, Percent, d => d.volume = old.volume);
            Add("music", "menu.settings.music", old.musicEnabled, now.musicEnabled, Toggle, d => d.musicEnabled = old.musicEnabled);
            Add("music-volume", "menu.settings.music_volume", old.musicVolume, now.musicVolume, Percent, d => d.musicVolume = old.musicVolume);
            Add("ui-sounds", Detail + "033", old.uiSounds, now.uiSounds, Toggle, d => d.uiSounds = old.uiSounds);

            group = SettingsGroup.Gameplay;
            Add("tilt", Detail + "040", old.tiltedBoard, now.tiltedBoard, Toggle, d => d.tiltedBoard = old.tiltedBoard);
            Add("city", Detail + "044", old.city3D, now.city3D, Toggle, d => d.city3D = old.city3D);
            Add("angle", Detail + "048", old.tiltDegrees, now.tiltDegrees, v => v + "°", d => d.tiltDegrees = old.tiltDegrees);
            Add("city-quality", Detail + "050", old.city3DQuality, now.city3DQuality,
                i => Choice(DisplaySettings.City3DQualityNames, i), d => d.city3DQuality = old.city3DQuality);
            Add("map", Detail + "052", old.showMinimap, now.showMinimap, Toggle, d => d.showMinimap = old.showMinimap);

            group = SettingsGroup.Controls;
            if (!old.SameCameraKeys(now))
            {
                var current = now.Snapshot();
                changes.Add(new Change(group, "keys", Review + "bindings",
                    () => Bindings(old, current), () => Bindings(current, old), d => d.CopyCameraKeys(old)));
            }

            group = SettingsGroup.Access;
            Add("motion", Detail + "101", old.reducedMotion, now.reducedMotion, Toggle, d => d.reducedMotion = old.reducedMotion);
            Add("traffic", "menu.traffic.title", old.menuTrafficMode, now.menuTrafficMode, Mode, d => d.menuTrafficMode = old.menuTrafficMode);
            Add("particles", "menu.weather_motion.title", old.menuWeatherMotion, now.menuWeatherMotion, Mode, d => d.menuWeatherMotion = old.menuWeatherMotion);
            Add("scale", Detail + "105", old.uiScale, now.uiScale, Percent, d => d.uiScale = old.uiScale);
            Add("map-scale", "menu.settings.scale.minimap", old.minimapScale, now.minimapScale, Percent, d => d.minimapScale = old.minimapScale);
            Add("tooltip-scale", "menu.settings.scale.tooltip", old.mapTooltipScale, now.mapTooltipScale, Percent, d => d.mapTooltipScale = old.mapTooltipScale);
            Add("colors", Review + "colors", old.accessiblePlayerColors, now.accessiblePlayerColors, Toggle, d => d.accessiblePlayerColors = old.accessiblePlayerColors);
            Add("markers", Review + "markers", old.showOwnerMarkers, now.showOwnerMarkers, Toggle, d => d.showOwnerMarkers = old.showOwnerMarkers);
            return changes;
        }
    }
}
