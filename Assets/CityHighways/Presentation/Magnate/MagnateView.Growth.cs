using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MagnateView
    {
        readonly Dictionary<string, int> _visibleGrowth = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, Location> _growthAnchors = new Dictionary<string, Location>(StringComparer.Ordinal);
        bool _growthAnchorsReady;

        // A single representative non-hub location per district, closest to
        // its centroid. Stable tie-break, no RNG, no extra interactive nodes.
        void PrepareGrowthAnchors()
        {
            if (_growthAnchorsReady) return;
            _growthAnchorsReady = true;
            foreach (var district in _game.Map.Districts)
            {
                var locations = _game.Map.LocationsIn(district.Id);
                if (locations.Count == 0) continue;
                float x = locations.Average(l => l.X), y = locations.Average(l => l.Y);
                var anchor = locations.Where(l => _game.HubAt(l.Id) == null)
                    .OrderBy(l => (l.X - x) * (l.X - x) + (l.Y - y) * (l.Y - y))
                    .ThenBy(l => l.Id, StringComparer.Ordinal).FirstOrDefault();
                if (anchor != null) _growthAnchors.Add(district.Id, anchor);
            }
        }

        // Movement has already updated the model; defer the visible changes
        // until its animation finishes. Resume starts at the saved boundary.
        void SyncDistrictGrowth(bool sceneRebuilt = false)
        {
            if (!_setup.IsMagnateEconomyPreview || !_game.Config.DynamicCityDemand) return;
            PrepareGrowthAnchors();
            bool stable = _animating == null && _game.LastReport == _shownReport;
            foreach (var district in _game.Map.Districts)
            {
                _visibleGrowth.TryGetValue(district.Id, out int visible);
                int level = stable ? Mathf.Clamp(_game.DistrictDemandLevel(district.Id), 0, 2) : visible;
                if (level != visible) _visibleGrowth[district.Id] = level;
                if (sceneRebuilt || level != visible)
                    _city3D?.SetDistrictGrowth(district.Id, level);
            }
        }

        void DrawDistrictGrowth(Painter2D p, Func<Location, Vector2> position, bool mini)
        {
            if (!_setup.IsMagnateEconomyPreview || !Has(Layer.DistrictGrowth)) return;
            foreach (var pair in _growthAnchors)
            {
                if (!_visibleGrowth.TryGetValue(pair.Key, out int level) || level <= 0) continue;
                Vector2 center = position(pair.Value) + (mini ? new Vector2(-4f, -5f) : new Vector2(-19f, -19f));
                DrawGrowthBadge(p, center, level, mini ? 0.53f : 1f);
            }
        }

        // Shape encodes level as one/two upward chevrons, not just color.
        // Gold/cream is distinct from traffic colors and cargo squares.
        static void DrawGrowthBadge(Painter2D p, Vector2 center, int level, float scale)
        {
            Disc(p, center, 9.5f * scale, new Color(0.06f, 0.09f, 0.12f, 0.94f));
            p.strokeColor = new Color(1f, 0.88f, 0.57f, 1f);
            p.lineWidth = Mathf.Max(1f, 1.8f * scale);
            for (int i = 0; i < level; i++)
            {
                float y = (i - (level - 1) * 0.5f) * 5f * scale;
                p.BeginPath();
                p.MoveTo(center + new Vector2(-4f * scale, y + 2f * scale));
                p.LineTo(center + new Vector2(0f, y - 2f * scale));
                p.LineTo(center + new Vector2(4f * scale, y + 2f * scale));
                p.Stroke();
            }
        }
    }
}
