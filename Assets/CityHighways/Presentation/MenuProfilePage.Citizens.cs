using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MenuProfilePage
    {
        internal System.Action<PixelCitizen> CitizenChanged;
        CitizenPortrait _walkingPreview;
        PixelCitizen _previewCitizen, _confirmCitizen;
        int _citizenFilter;

        internal void OpenProfile()
        {
            _confirmCitizen = _previewCitizen = null;
            _status = "";
            Rebuild();
        }

        static string CitizenText(string key) => LocalizationService.Get("citizen." + key);
        static string CollectionProgress(PlayerProfile profile) =>
            string.Format(CitizenText("count"), PixelCitizen.All.Count(c => c.Available(profile)), PixelCitizen.All.Length);

        VisualElement CitizenStage(PixelCitizen citizen, float width)
        {
            var stage = Ui.Column();
            stage.style.alignItems = Align.Center;
            stage.style.backgroundColor = new Color(.07f, .12f, .19f);
            stage.style.marginTop = stage.style.marginBottom = 8;
            Ui.Padding(stage, 10, 20);
            Ui.Radius(stage, 10);
            _walkingPreview = new CitizenPortrait(width);
            _walkingPreview.Set(citizen);
            stage.Add(_walkingPreview);
            var curb = Ui.Box();
            curb.style.width = width;
            curb.style.height = 4;
            curb.style.backgroundColor = Theme.TextDim;
            stage.Add(curb);
            return stage;
        }

        static string AccessLabel(PlayerProfile profile, PixelCitizen citizen)
        {
            if (citizen == PixelCitizen.Selected(profile)) return CitizenText("active");
            if (citizen.Available(profile)) return CitizenText("owned");
            return citizen.Price > 0 ? string.Format(CitizenText("price"), citizen.Price)
                : string.Format(CitizenText("level"), citizen.Level);
        }

        void CitizenGallery(PlayerProfile profile)
        {
            var selected = PixelCitizen.Selected(profile);
            var look = _previewCitizen ?? selected;
            bool available = look.Available(profile);
            bool buying = !available && look.Price > 0;
            bool confirming = buying && look == _confirmCitizen;
            var page = Ui.Column();
            page.name = "citizen-gallery";
            _content.Add(page);

            bool Current() => _content.Contains(page) && Profiles.Active == profile && _shownProfile == profile;
            void Update(string target)
            {
                Rebuild();
                var next = _content.Q<Button>(target);
                _scroll.scrollOffset = Vector2.zero;
                next?.schedule.Execute(() =>
                {
                    if (next.panel != null && _content.Contains(next) && next.enabledInHierarchy &&
                        next.resolvedStyle.display != DisplayStyle.None) next.Focus();
                });
            }

            var banner = Card(12);
            banner.style.flexDirection = FlexDirection.Row;
            banner.style.alignItems = Align.Center;
            banner.style.marginBottom = 10;
            banner.Add(CitizenStage(look, 80));
            var detail = Ui.Column();
            detail.style.flexGrow = 1;
            detail.style.flexShrink = 1;
            detail.style.minWidth = 0;
            detail.style.marginLeft = 18;
            banner.Add(detail);
            detail.Add(Ui.Text(look.Title, 23, Theme.Gold, true));
            detail.Add(Caption(CollectionProgress(profile) + "   ·   " + AccessLabel(profile, look), 14, Theme.Text, 0, 4));
            string note = CitizenText("scope");
            if (confirming) note = string.Format(CitizenText("balance"), profile.wallet, profile.wallet - look.Price);
            else if (buying && profile.wallet < look.Price) note = string.Format(CitizenText("short"), look.Price - profile.wallet);
            else if (!available && !buying) note = string.Format(CitizenText("progress"), PixelCitizen.Rank(profile), look.Level);
            var info = Caption(note, 13, confirming ? Theme.Gold : Theme.TextDim, 0, 6);
            info.style.whiteSpace = WhiteSpace.Normal;
            detail.Add(info);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 8;
            detail.Add(actions);
            if (look != selected && (available || buying))
            {
                string label = available ? CitizenText("wear") : string.Format(
                    CitizenText(confirming ? "confirm" : "buy"), look.Price);
                var choose = Btn(label, () =>
                {
                    if (!Current()) return;
                    if (buying && !confirming)
                    {
                        _confirmCitizen = look;
                        Update("gamepad-citizen-cancel");
                        return;
                    }
                    if (confirming && _confirmCitizen != look) return;
                    _confirmCitizen = null;
                    string error = Profiles.ChooseCitizen(profile, look.Id, confirming);
                    _status = error ?? string.Format(CitizenText("chosen"), look.Title);
                    if (error == null)
                    {
                        CitizenChanged?.Invoke(look);
                        _previewCitizen = null;
                        _citizenFilter = 0;
                        _citizenQuery = "";
                    }
                    Update("gamepad-citizen-" + look.Id);
                }, ButtonKind.Primary, 14);
                choose.name = "gamepad-citizen-choose";
                choose.style.marginRight = 6;
                Ui.SetEnabled(choose, !buying || profile.wallet >= look.Price);
                actions.Add(choose);
            }
            if (look != selected)
            {
                var cancel = Btn(CitizenText("cancel"), () =>
                {
                    if (!Current()) return;
                    _previewCitizen = _confirmCitizen = null;
                    _status = "";
                    Update("gamepad-citizen-" + look.Id);
                }, ButtonKind.Ghost, 14);
                cancel.name = "gamepad-citizen-cancel";
                actions.Add(cancel);
            }
            page.Add(banner);

            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            string[] keys = { "all", "owned", "levels", "shop" };
            for (int i = 0; i < keys.Length; i++)
            {
                int filter = i;
                var chip = Chip(CitizenText(keys[i]), i == _citizenFilter, () =>
                {
                    if (!Current()) return;
                    _citizenFilter = filter;
                    _confirmCitizen = null;
                    _status = "";
                    Update("gamepad-citizen-filter-" + filter);
                });
                chip.name = "gamepad-citizen-filter-" + i;
                chip.style.flexGrow = 1;
                filters.Add(chip);
            }
            page.Add(filters);
            var tiles = new System.Collections.Generic.List<(Button button, string terms)>();
            MenuSearchBar search = null;
            var empty = Ui.Text(CitizenText("empty"), 14, Theme.TextDim);
            void Filter(string query)
            {
                _citizenQuery = query ?? "";
                var words = MenuSearchBar.Terms(_citizenQuery);
                int hits = 0;
                foreach (var tile in tiles)
                {
                    bool match = MenuSearchBar.Matches(tile.terms, words);
                    Ui.Show(tile.button, match);
                    if (match) hits++;
                }
                search?.Count(hits, tiles.Count);
                Ui.Show(empty, hits == 0);
            }
            search = CitizenSearch(Filter);
            page.Add(search);
            page.Add(empty);
            var grid = Ui.Row();
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.Center;
            page.Add(grid);
            foreach (var item in PixelCitizen.All)
            {
                bool unlocked = item.Available(profile);
                if ((_citizenFilter == 1 && !unlocked) || (_citizenFilter == 2 && item.Level <= 1) ||
                    (_citizenFilter == 3 && item.Price == 0)) continue;
                var tile = Btn("", () =>
                {
                    if (!Current()) return;
                    _previewCitizen = item;
                    _confirmCitizen = null;
                    _status = "";
                    Update(item != selected && (unlocked || (item.Price > 0 && profile.wallet >= item.Price))
                        ? "gamepad-citizen-choose" : "gamepad-citizen-" + item.Id);
                }, ButtonKind.Secondary, 14);
                tile.name = "gamepad-citizen-" + item.Id;
                tile.style.width = 146;
                tile.style.height = 142;
                tile.style.flexShrink = 0;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                tile.style.marginRight = tile.style.marginTop = 8;
                if (look == item) Ui.Border(tile, 2, Theme.Gold);
                var figure = new CitizenPortrait(48);
                figure.Set(item);
                tile.Add(figure);
                var title = Ui.Text((item == selected ? "✓ " : "") + item.Title, 14, Theme.Text, true);
                title.pickingMode = PickingMode.Ignore;
                tile.Add(title);
                var access = Ui.Text(AccessLabel(profile, item), 12, unlocked ? GameColors.Success : Theme.Gold);
                access.pickingMode = PickingMode.Ignore;
                tile.Add(access);
                tile.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (Current() && tile.panel != null) _scroll.ScrollTo(tile);
                });
                grid.Add(tile);
                tiles.Add((tile, item.Title + " " + access.text));
            }
            Filter(_citizenQuery);
        }
    }
}
