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
        bool _portraitStill, _portraitLeft;

        internal void OpenProfile()
        {
            _confirmCitizen = _previewCitizen = null;
            _status = "";
            Rebuild();
        }

        internal void OpenCitizenGallery()
        {
            _citizenFilter = 0;
            _citizenQuery = _status = "";
            _tabOffsets[ProfileSection.Wardrobe] = 0;
            Navigate(ProfileSection.Wardrobe);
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
            _walkingPreview.Standing = _portraitStill;
            _walkingPreview.FaceLeft = _portraitLeft;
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
            if (citizen.Id == PixelCitizen.Selected(profile).Id) return CitizenText("active");
            if (citizen.Available(profile)) return CitizenText("owned");
            return citizen.Price > 0 ? string.Format(CitizenText("price"), citizen.Price)
                : string.Format(CitizenText("level"), citizen.Level);
        }

        internal static bool MatchesFilter(PixelCitizen item, PlayerProfile profile, int filter)
        {
            switch (filter)
            {
                case 1: return item.Available(profile);
                case 2: return item.Level > 1;
                case 3: return item.Price > 0;
                case 4: return item.Favorite(profile);
                case 5: return item.Price > 0 && !item.Available(profile) && profile.wallet >= item.Price;
                default: return true;
            }
        }

        void CitizenGallery(PlayerProfile profile)
        {
            var matches = new System.Collections.Generic.List<PixelCitizen>();
            var selected = PixelCitizen.Selected(profile);
            var look = _previewCitizen ?? selected;
            bool recoloring = look.Id == selected.Id && look != selected;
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
            var heading = Ui.Row();
            heading.style.flexWrap = Wrap.Wrap;
            heading.style.alignItems = Align.Center;
            var titleLabel = Ui.Text(look.Title, 23, Theme.Gold, true);
            titleLabel.style.marginRight = 10;
            heading.Add(titleLabel);
            bool favorite = look.Favorite(profile);
            var bookmark = Btn(CitizenText(favorite ? "unstar" : "star"), () =>
            {
                if (!Current()) return;
                _confirmCitizen = null;
                _status = Profiles.SetCitizenFavorite(profile, look.Id, !favorite) ?? "";
                Update("gamepad-citizen-star");
            }, ButtonKind.Ghost, 13);
            bookmark.name = "gamepad-citizen-star";
            bookmark.tooltip = CitizenText("star_hint");
            heading.Add(bookmark);
            detail.Add(heading);
            detail.Add(Caption(CollectionProgress(profile) + "   ·   " + AccessLabel(profile, look), 14, Theme.Text, 0, 4));
            string note = CitizenText(recoloring ? "recolor_note" : "scope");
            if (confirming) note = string.Format(CitizenText("balance"), profile.wallet, profile.wallet - look.Price);
            else if (buying && profile.wallet < look.Price) note = string.Format(CitizenText("short"), look.Price - profile.wallet);
            else if (!available && !buying) note = string.Format(CitizenText("progress"), PixelCitizen.Rank(profile), look.Level);
            if (!available && !buying) note += "  " + string.Format(CitizenText("xp_left"), look.RemainingXp(profile));
            var info = Caption(note, 13, confirming ? Theme.Gold : Theme.TextDim, 0, 6);
            info.style.whiteSpace = WhiteSpace.Normal;
            detail.Add(info);
            var colors = Ui.Row();
            colors.style.alignItems = Align.Center;
            colors.style.flexWrap = Wrap.Wrap;
            colors.style.marginTop = 6;
            detail.Add(colors);
            foreach (var color in PixelCitizen.Colors)
            {
                var painted = look.Painted(color.key);
                string id = "gamepad-citizen-color-" + color.key;
                var swatch = Btn("", () =>
                {
                    if (!Current() || look == painted) return;
                    _previewCitizen = painted;
                    _confirmCitizen = null;
                    _status = "";
                    Update(id);
                }, ButtonKind.Secondary, 13);
                swatch.name = id;
                swatch.tooltip = CitizenText("color." + color.key);
                swatch.style.width = 40;
                swatch.style.height = 34;
                swatch.style.marginRight = 5;
                swatch.style.justifyContent = Justify.Center;
                swatch.style.alignItems = Align.Center;
                Ui.Padding(swatch, 0, 0);
                var sample = Ui.Box();
                sample.style.backgroundColor = painted.Coat;
                sample.style.width = 28;
                sample.style.height = 22;
                sample.style.borderBottomWidth = 6;
                sample.style.borderBottomColor = painted.Trim;
                sample.pickingMode = PickingMode.Ignore;
                swatch.Add(sample);
                if (painted == look) Ui.Border(swatch, 2, Theme.Gold);
                colors.Add(swatch);
            }
            colors.Add(Ui.Text("✓ " + CitizenText("color." + look.ColorKey), 13, Theme.Gold, true));

            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 8;
            detail.Add(actions);
            if (look != selected && (available || buying))
            {
                string label = available ? CitizenText(recoloring ? "apply_color" : "wear") : string.Format(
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
                    string error = Profiles.ChooseCitizen(profile, look.Id, confirming, paint: look.ColorKey);
                    _status = error ?? string.Format(CitizenText("chosen"), look.Title);
                    if (error == null)
                    {
                        CitizenChanged?.Invoke(look);
                        _previewCitizen = null;
                        if (_citizenQuery.Length > 0) _citizenQuery = "";
                    }
                    Update(_citizenFilter == 5 && look.Available(profile)
                        ? "gamepad-citizen-filter-5" : "gamepad-citizen-" + look.Id);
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
                    Update(_citizenFilter == 5 && look.Available(profile)
                        ? "gamepad-citizen-filter-5" : "gamepad-citizen-" + look.Id);
                }, ButtonKind.Ghost, 14);
                cancel.name = "gamepad-citizen-cancel";
                actions.Add(cancel);
            }
            if (!confirming && !Ui.ReducedMotion)
            {
                var pose = Btn(CitizenText(_portraitStill ? "walk" : "stand"), () =>
                {
                    if (!Current()) return;
                    _portraitStill = !_portraitStill;
                    Update("gamepad-citizen-pose");
                }, ButtonKind.Ghost, 13);
                pose.name = "gamepad-citizen-pose";
                actions.Add(pose);
                if (!_portraitStill)
                {
                    var flip = Btn(CitizenText("turn"), () =>
                    {
                        if (!Current()) return;
                        _portraitLeft = !_portraitLeft;
                        Update("gamepad-citizen-turn");
                    }, ButtonKind.Ghost, 13);
                    flip.name = "gamepad-citizen-turn";
                    actions.Add(flip);
                }
            }
            page.Add(banner);

            var browse = Ui.Row();
            browse.style.alignItems = Align.Center;
            browse.style.justifyContent = Justify.Center;
            void Browse(int delta)
            {
                if (!Current() || matches.Count == 0) return;
                int at = matches.FindIndex(c => c.Id == look.Id);
                int target = at < 0 ? (delta > 0 ? 0 : matches.Count - 1)
                    : (at + delta + matches.Count) % matches.Count;
                _previewCitizen = matches[target].Saved(profile);
                _confirmCitizen = null;
                _status = "";
                Update(delta > 0 ? "gamepad-citizen-next" : "gamepad-citizen-prev");
            }
            var prev = Btn("‹", () => Browse(-1), ButtonKind.Secondary, 20);
            var nextLook = Btn("›", () => Browse(1), ButtonKind.Secondary, 20);
            prev.name = "gamepad-citizen-prev";
            nextLook.name = "gamepad-citizen-next";
            prev.tooltip = CitizenText("previous");
            nextLook.tooltip = CitizenText("next_look");
            var position = Ui.Text("", 14, Theme.Text, true);
            position.style.marginLeft = position.style.marginRight = 16;
            browse.Add(prev);
            browse.Add(position);
            browse.Add(nextLook);
            browse.style.marginBottom = 8;
            page.Add(browse);

            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            string[] keys = { "all", "owned", "levels", "shop", "favorites", "ready" };
            for (int i = 0; i < keys.Length; i++)
            {
                int filter = i;
                var chip = Chip(CitizenText(keys[i]) + "  " + PixelCitizen.All.Count(c => MatchesFilter(c, profile, filter)), i == _citizenFilter, () =>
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
            var tiles = new System.Collections.Generic.List<(Button button, string terms, PixelCitizen citizen)>();
            MenuSearchBar search = null;
            var empty = Ui.Text(CitizenText("empty"), 14, Theme.TextDim);
            empty.style.whiteSpace = WhiteSpace.Normal;
            void Filter(string query)
            {
                _citizenQuery = query ?? "";
                var words = MenuSearchBar.Terms(_citizenQuery);
                matches.Clear();
                int hits = 0;
                foreach (var tile in tiles)
                {
                    bool match = MenuSearchBar.Matches(tile.terms, words);
                    Ui.Show(tile.button, match);
                    if (match)
                    {
                        matches.Add(tile.citizen);
                        hits++;
                    }
                }
                search?.Count(hits, tiles.Count);
                int index = matches.FindIndex(c => c.Id == look.Id);
                position.text = index < 0 ? string.Format(CitizenText("found"), hits)
                    : $"{index + 1} / {hits}";
                Ui.Show(browse, hits > 1 || (hits == 1 && index < 0));
                empty.text = CitizenText(words.Length != 0 ? "empty" :
                    _citizenFilter == 4 ? "no_stars" : _citizenFilter == 5 ? "no_ready" : "empty");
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
                if (!MatchesFilter(item, profile, _citizenFilter)) continue;
                var savedLook = item.Saved(profile);
                var tile = Btn("", () =>
                {
                    if (!Current()) return;
                    _previewCitizen = savedLook;
                    _confirmCitizen = null;
                    _status = "";
                    Update(savedLook != selected && (unlocked || (item.Price > 0 && profile.wallet >= item.Price))
                        ? "gamepad-citizen-choose" : "gamepad-citizen-color-" + savedLook.ColorKey);
                }, ButtonKind.Secondary, 14);
                tile.name = "gamepad-citizen-" + item.Id;
                tile.style.width = 146;
                tile.style.height = 142;
                tile.style.flexShrink = 0;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                tile.style.marginRight = tile.style.marginTop = 8;
                if (look.Id == item.Id) Ui.Border(tile, 2, Theme.Gold);
                var figure = new CitizenPortrait(48);
                figure.Set(look.Id == item.Id ? look : savedLook);
                tile.Add(figure);
                var title = Ui.Text((item.Id == selected.Id ? "✓ " : "") + (item.Favorite(profile) ? "★ " : "") + item.Title, 14, Theme.Text, true);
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
                tiles.Add((tile, item.Title + " " + access.text + " " + CitizenText("color." + savedLook.ColorKey), item));
            }
            Filter(_citizenQuery);
        }
    }
}
