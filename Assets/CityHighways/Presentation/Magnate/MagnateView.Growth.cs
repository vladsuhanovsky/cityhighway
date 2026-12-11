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
        readonly Dictionary<string, string> _growthAnchors = new Dictionary<string, string>(StringComparer.Ordinal);
        bool _growthAnchorsReady;

        void PrepareGrowthAnchors()
        {
            if (_growthAnchorsReady) return;
            _growthAnchorsReady = true;
            // One badge per district, at a stable non-hub destination.
            foreach (var location in _game.Map.Locations.OrderBy(l => l.Id, StringComparer.Ordinal))
            {
                if (string.IsNullOrEmpty(location.DistrictId) || _game.HubAt(location.Id) != null ||
                    _growthAnchors.ContainsKey(location.DistrictId)) continue;
                _growthAnchors.Add(location.DistrictId, location.Id);
            }
        }

        void SyncDistrictGrowth()
        {
            if (!_setup.IsMagnateEconomyPreview || _city3D == null) return;
            foreach (var district in _game.Map.Districts)
                _city3D.SetMagnateDistrictGrowth(district.Id, _game.DistrictDemandLevel(district.Id));
        }

        void DrawDistrictGrowth(Painter2D p)
        {
            if (!_setup.IsMagnateEconomyPreview || !Has(Layer.DistrictNames)) return;
            PrepareGrowthAnchors();
            foreach (var pair in _growthAnchors)
            {
                int level = MagnateDistrictGrowth.ClampLevel(_game.DistrictDemandLevel(pair.Key));
                if (level == 0) continue;
                var at = _map.ScreenPositionOf(pair.Value) + new Vector2(-16f, -16f);
                // One or two ascending bars: shape as well as color carries
                // the level, in either flat or 3D view.
                Rotated(p, at, Vector2.right, 7f, 6f, new Color(0.06f, 0.08f, 0.10f, 0.9f));
                Rotated(p, at + new Vector2(-3f, 1.5f), Vector2.up, 2.5f, 1.7f, Theme.Gold);
                if (level > 1)
                    Rotated(p, at + new Vector2(3f, -1f), Vector2.up, 5f, 1.7f, Theme.Gold);
            }
        }

        void AddDistrictGrowthSummary()
        {
            PrepareGrowthAnchors();
            _popupBody.Add(Pad(Hint(En
                ? "District development: gold rising bars show demand levels 1–2. The double horizontal bar at a hub means output is waiting for space."
                : "Развитие районов: золотые растущие столбики обозначают уровни спроса 1–2. Двойная горизонтальная полоска у хаба — продукция ждёт места.")));
            foreach (var district in _game.Map.Districts)
            {
                if (!_growthAnchors.ContainsKey(district.Id)) continue;
                int level = _game.DistrictDemandLevel(district.Id);
                _popupBody.Add(Pad(Hint(En
                    ? $"{Place(district.Name)} · development {level}/2 · demand ×{level + 1}"
                    : $"{Place(district.Name)} · развитие {level}/2 · спрос ×{level + 1}")));
            }
        }
    }
}
