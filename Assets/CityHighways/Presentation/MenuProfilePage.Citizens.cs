using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MenuProfilePage
    {
        internal System.Action<PixelCitizen> CitizenChanged;
        CitizenPortrait _walkingPreview, _comparisonPreview;
        bool _showPresets, _showGreetings, _showProgress;
        bool _progressShop, _showLooks;
        string _previewGreeting;
        float _greetingStart;
        bool _comparePortraits;
        int _stageLight;
        PixelCitizen _previewCitizen, _confirmCitizen;
        int _citizenFilter;
        bool _portraitStill, _portraitLeft;

        internal void OpenProfile()
        {
            _confirmCitizen = _previewCitizen = null;
            _status = "";
            Rebuild();
        }

        internal void OpenCitizenGallery(PixelCitizen target = null)
        {
            _citizenFilter = 0;
            _showLooks = false;
            _showProgress = _showPresets = _showGreetings = false;
            _previewGreeting = null;
            _citizenQuery = _status = "";
            _tabOffsets[ProfileSection.Wardrobe] = 0;
            Navigate(ProfileSection.Wardrobe);
            if (target == null || Profiles.Active == null) return;
            _previewCitizen = target.Saved(Profiles.Active);
            _confirmCitizen = null;
            Rebuild();
            _scroll.scrollOffset = Vector2.zero;
        }

        internal void TryNewsLook(PixelCitizen look, string greeting)
        {
            if (look == null || Profiles.Active == null) return;
            OpenCitizenGallery(look);
            _previewCitizen = look;
            _confirmCitizen = null;
            _showPresets = false;
            _showGreetings = greeting != null;
            _previewGreeting = Ui.ReducedMotion ? null : greeting;
            _greetingStart = _time;
            Rebuild();
            _scroll.scrollOffset = Vector2.zero;
        }

        static string CitizenText(string key) => LocalizationService.Get("citizen." + key);
        static string CollectionProgress(PlayerProfile profile) =>
            string.Format(CitizenText("count"), PixelCitizen.All.Count(c => c.Available(profile)), PixelCitizen.All.Length);

        VisualElement CitizenStage(PixelCitizen citizen, float width, bool comparison = false)
        {
            var stage = Ui.Column();
            stage.style.alignItems = Align.Center;
            stage.style.marginTop = stage.style.marginBottom = 6;
            stage.style.flexShrink = 0;
            stage.style.overflow = Overflow.Hidden;
            Ui.Padding(stage, 10, 14);
            Ui.Radius(stage, 8);
            int light = _stageLight;
            var mesh = new ColorMesh();
            stage.generateVisualContent += ctx =>
            {
                float w = stage.layout.width, h = stage.layout.height;
                if (!(w > 0 && h > 0)) return;
                mesh.Clear();
                DrawStreetPortrait(mesh, w, h, light);
                mesh.Flush(ctx);
            };
            var figure = new CitizenPortrait(width);
            figure.Set(citizen);
            figure.Standing = _portraitStill;
            figure.FaceLeft = _portraitLeft;
            if (comparison) _comparisonPreview = figure;
            else _walkingPreview = figure;
            stage.Add(figure);
            return stage;
        }

        // Draw the same-sized street at either preview scale, using a 48 × 64 pixel grid.
        static void DrawStreetPortrait(ColorMesh mesh, float width, float height, int light)
        {
            float dx = width / 48, dy = height / 64;
            void Box(int x, int y, int w, int h, Color color)
            {
                float left = Mathf.Round(dx * x), top = Mathf.Round(dy * y);
                mesh.Rect(new Rect(left, top, Mathf.Round(dx * (x + w)) - left,
                    Mathf.Round(dy * (y + h)) - top), color);
            }
            Color sky = light == 0 ? new Color32(95, 173, 219, 255) :
                light == 1 ? new Color32(112, 80, 146, 255) : new Color32(13, 26, 58, 255);
            Color horizon = light == 0 ? new Color32(214, 240, 233, 255) :
                light == 1 ? new Color32(255, 157, 95, 255) : new Color32(49, 85, 130, 255);
            Color windows = light == 0 ? new Color32(152, 203, 222, 255) : new Color32(255, 214, 122, 255);
            Color far = light == 0 ? new Color32(66, 122, 157, 255) : new Color32(58, 64, 106, 255);
            Color near = new Color32(28, 47, 74, 255);
            Color lamp = new Color32(255, 242, 189, 255);
            mesh.VerticalGradient(new Rect(0, 0, width, height), sky, horizon);
            Box(36, 6, 6, 8, lamp);
            Box(35, 7, 8, 6, lamp);
            if (light == 2)
            {
                Box(35, 6, 5, 6, sky);
                for (int i = 0; i < 13; i++) Box((i * 13 + 1) % 46, 2 + i * 7 % 14, 1, 1, lamp);
            }
            else
            {
                Box(2, 10, 12, 2, horizon);
                Box(5, 8, 5, 2, horizon);
            }
            for (int i = 0; i < 8; i++)
            {
                int x = i * 6, y = 16 + (i * 11 + 5) % 15;
                Box(x, y, 6, 46 - y, i % 2 == 0 ? far : near);
                Box(x + 2, y - 2, 2, 2, far);
                for (int j = y + 2; j < 42; j += 4)
                {
                    if ((i + j) % 3 != 0) Box(x + 1, j, 1, 2, windows);
                    if (j % 5 != 0) Box(x + 4, j, 1, 2, windows);
                }
            }
            Box(0, 43, 48, 10, near);
            for (int x = 1; x < 48; x += 8) Box(x, 47, 5, 1, windows);
            Box(0, 52, 48, 12, far);
            for (int x = 0; x < 48; x += 8) Box(x, 49, 1, 7, near);
            Box(0, 50, 48, 1, windows);
            Box(0, 54, 48, 1, near);
            Box(0, 61, 48, 1, near);
            Box(10, 58, 28, 2, new Color(0, 0, 0, .35f));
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

        VisualElement PresetShelf(PlayerProfile profile, PixelCitizen look, System.Func<bool> current,
            System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-presets";
            shelf.style.marginBottom = 8;
            var hint = Caption(CitizenText(look.Available(profile) ? "preset_hint" : "preset_locked"),
                13, Theme.TextDim, 0, 6);
            hint.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(hint);
            var prompt = Ui.Column();
            var slots = Ui.Column();
            shelf.Add(slots);
            shelf.Add(prompt);
            for (int i = 0; i < PixelCitizen.PresetCount; i++)
            {
                int slot = i;
                var stored = PixelCitizen.Preset(profile, slot);
                string key = "gamepad-citizen-slot-" + slot;
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.flexWrap = Wrap.Wrap;
                row.style.marginBottom = 4;
                slots.Add(row);
                string label = $"{i + 1}  " + (stored?.OutfitLabel ?? CitizenText("preset_empty"));
                var preview = Btn(label, () =>
                {
                    if (!current() || stored == null || stored != PixelCitizen.Preset(profile, slot)) return;
                    _previewCitizen = stored;
                    _confirmCitizen = null;
                    _status = "";
                    refresh(stored == PixelCitizen.Selected(profile) ? key : "gamepad-citizen-choose");
                }, stored != null && stored == look ? ButtonKind.Primary : ButtonKind.Secondary, 14);
                preview.name = key;
                preview.style.height = 54;
                preview.style.paddingLeft = 44;
                preview.style.flexGrow = 1;
                preview.style.flexBasis = 240;
                preview.style.unityTextAlign = TextAnchor.MiddleLeft;
                preview.style.whiteSpace = WhiteSpace.Normal;
                Ui.SetEnabled(preview, stored != null);
                if (stored != null)
                {
                    var icon = new CitizenPortrait(30);
                    icon.Set(stored);
                    icon.style.position = Position.Absolute;
                    icon.style.left = 7;
                    icon.style.top = 2;
                    preview.Add(icon);
                }
                row.Add(preview);
                void Save(PixelCitizen value)
                {
                    if (!current()) return;
                    _confirmCitizen = null;
                    string error = Profiles.SaveCitizenPreset(profile, slot, stored, value);
                    _status = error ?? string.Format(CitizenText(value == null ? "preset_cleared" : "preset_saved"), slot + 1);
                    refresh(value == null ? "gamepad-citizen-presets" : key);
                }
                void Ask(PixelCitizen value, Button origin)
                {
                    if (!current()) return;
                    if (stored == null) { Save(value); return; }
                    prompt.Clear();
                    Ui.Show(slots, false);
                    string message = string.Format(CitizenText(value == null ? "preset_erase" : "preset_replace"),
                        slot + 1, stored.OutfitLabel, value?.OutfitLabel);
                    var question = Caption(message, 14, Theme.Gold, 4, 8);
                    question.style.whiteSpace = WhiteSpace.Normal;
                    prompt.Add(question);
                    var actions = Ui.Row();
                    prompt.Add(actions);
                    var confirm = Btn(CitizenText(value == null ? "preset_clear" : "preset_save"), () =>
                    {
                        if (prompt.Contains(actions)) Save(value);
                    }, ButtonKind.Primary, 14);
                    confirm.name = key + "-confirm";
                    actions.Add(confirm);
                    var cancel = Btn(CitizenText("cancel"), () =>
                    {
                        if (!current()) return;
                        prompt.Clear();
                        Ui.Show(slots, true);
                        origin.Focus();
                    }, ButtonKind.Secondary, 14);
                    cancel.name = key + "-cancel";
                    actions.Add(cancel);
                    cancel.Focus();
                }
                Button save = null;
                save = Btn(CitizenText(stored == null ? "preset_save" : "preset_swap"), () => Ask(look, save),
                    ButtonKind.Secondary, 13);
                save.name = key + "-save";
                Ui.SetEnabled(save, look.Available(profile) && stored != look);
                row.Add(save);
                if (stored == null) continue;
                Button clear = null;
                clear = Btn(CitizenText("preset_clear"), () => Ask(null, clear), ButtonKind.Ghost, 13);
                clear.name = key + "-clear";
                row.Add(clear);
            }
            return shelf;
        }

        internal static PixelCitizen[] ProgressTrack(PlayerProfile profile, bool shop)
        {
            // Completed milestones stay visible so their unlock conditions can be reviewed.
            return PixelCitizen.All.Where(c => shop ? c.Price > 0 : c.Level > 1)
                .OrderBy(c => c.Available(profile) ? 1 : 0)
                .ThenBy(c => shop ? c.Price : c.Level)
                .ThenBy(c => c.Id, System.StringComparer.Ordinal).ToArray();
        }

        VisualElement ProgressShelf(PlayerProfile profile, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-progress";
            shelf.style.marginBottom = 8;
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            shelf.Add(tabs);
            foreach (bool shop in new[] { false, true })
            {
                string key = shop ? "shop" : "levels";
                string id = "gamepad-progress-" + key;
                var track = ProgressTrack(profile, shop);
                var tab = Chip(CitizenText(key) + $"  {track.Count(c => c.Available(profile))}/{track.Length}",
                    _progressShop == shop, () =>
                    {
                        if (!current()) return;
                        _progressShop = shop;
                        refresh(id);
                    });
                tab.name = id;
                tabs.Add(tab);
            }
            string summary = _progressShop ? string.Format(CitizenText("track_balance"), profile.wallet)
                : string.Format(CitizenText("track_rank"), PixelCitizen.Rank(profile), ProfileLevel.Xp(profile));
            shelf.Add(Caption(summary, 14, Theme.Gold, 4, 6));
            var note = Caption(CitizenText("track_help"), 13, Theme.TextDim, 0, 5);
            note.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(note);
            var milestones = Ui.Row();
            milestones.style.flexWrap = Wrap.Wrap;
            shelf.Add(milestones);
            foreach (var item in ProgressTrack(profile, _progressShop))
            {
                bool open = item.Available(profile);
                int left = item.GoalCost - item.GoalProgress(profile);
                string requirement = string.Format(CitizenText(_progressShop ? "price" : "level"),
                    _progressShop ? item.Price : item.Level);
                string remaining = open ? CitizenText("owned") : left == 0 ? CitizenText("track_ready") :
                    string.Format(CitizenText(_progressShop ? "track_short" : "xp_left"), left);
                var card = Btn("", () =>
                {
                    if (!current()) return;
                    _showProgress = false;
                    _previewCitizen = item.Saved(profile);
                    _confirmCitizen = null;
                    _status = "";
                    refresh("gamepad-citizen-color-" + _previewCitizen.ColorKey);
                }, ButtonKind.Secondary, 13);
                card.name = "gamepad-progress-" + item.Id;
                card.style.width = 224;
                card.style.height = StyleKeyword.Auto;
                card.style.minHeight = 90;
                card.style.flexGrow = 1;
                card.style.marginRight = card.style.marginBottom = 5;
                card.style.flexDirection = FlexDirection.Row;
                card.style.alignItems = Align.Center;
                Ui.Padding(card, 6, 8);
                var figure = new CitizenPortrait(36);
                figure.Set(item.Saved(profile));
                figure.style.marginRight = 8;
                card.Add(figure);
                var info = Ui.Column();
                info.pickingMode = PickingMode.Ignore;
                info.style.flexShrink = 1;
                info.style.minWidth = 0;
                var name = Ui.Text((item.Favorite(profile) ? "★ " : "") + item.Title, 14, Theme.Text, true);
                name.style.whiteSpace = WhiteSpace.Normal;
                info.Add(name);
                info.Add(Ui.Text(requirement, 12, Theme.TextDim));
                var meter = new ProgressBar(132, 5, open ? GameColors.Success : Theme.Gold);
                meter.Set(item.GoalProgress(profile) / (float)item.GoalCost);
                info.Add(meter);
                var state = Ui.Text(remaining, 12, open ? GameColors.Success : Theme.Gold);
                state.style.whiteSpace = WhiteSpace.Normal;
                info.Add(state);
                card.Add(info);
                if (PixelCitizen.Goal(profile) == item) Ui.Border(card, 2, Theme.Gold);
                card.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (current() && card.panel != null) _scroll.ScrollTo(card);
                });
                milestones.Add(card);
            }
            return shelf;
        }

        VisualElement GreetingShelf(PlayerProfile profile, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Card(10);
            shelf.name = "citizen-greetings";
            shelf.style.marginBottom = 8;
            var help = Caption(CitizenText(Ui.ReducedMotion ? "greeting_still" : "greeting_help"),
                13, Theme.TextDim, 0, 5);
            help.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(help);
            var choices = Ui.Row();
            choices.style.flexWrap = Wrap.Wrap;
            shelf.Add(choices);
            string active = PixelCitizen.Greeting(profile);
            string pending = _previewGreeting ?? active;
            var controls = new System.Collections.Generic.List<Button>();
            var apply = Btn(CitizenText("greeting_save"), () =>
            {
                if (!current() || pending == active) return;
                _status = Profiles.SetGreeting(profile, pending) ?? CitizenText("greeting_saved");
                refresh("gamepad-greeting-" + pending);
            }, ButtonKind.Primary, 14);
            apply.name = "gamepad-greeting-apply";
            Ui.SetEnabled(apply, pending != active);
            foreach (string key in PixelCitizen.Greetings)
            {
                Button button = null;
                button = Btn((active == key ? "✓ " : "") + CitizenText("greeting." + key), () =>
                {
                    if (!current()) return;
                    pending = key;
                    _greetingStart = _time;
                    _previewGreeting = Ui.ReducedMotion ? null : key;
                    foreach (var choice in controls) Ui.Border(choice, 2, choice == button ? Theme.Gold : Theme.Line);
                    Ui.SetEnabled(apply, pending != active);
                }, ButtonKind.Secondary, 14);
                button.name = "gamepad-greeting-" + key;
                if (key == pending) Ui.Border(button, 2, Theme.Gold);
                button.style.marginRight = button.style.marginBottom = 5;
                controls.Add(button);
                choices.Add(button);
            }
            choices.Add(apply);
            return shelf;
        }

        VisualElement LookShelf(PixelCitizen look, System.Func<bool> current, System.Action<string> refresh)
        {
            var shelf = Ui.Column();
            var hint = Ui.Text(CitizenText("looks_hint"), 12, Theme.TextDim);
            hint.style.whiteSpace = WhiteSpace.Normal;
            shelf.Add(hint);
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            shelf.Add(row);
            for (int i = 0; i < PixelCitizen.Looks.Length; i++)
            {
                var variant = look.TryLook(i);
                string key = PixelCitizen.Looks[i].key;
                string target = "gamepad-citizen-look-" + key;
                var tile = Btn("", () =>
                {
                    if (!current() || look == variant) return;
                    _previewCitizen = variant;
                    _confirmCitizen = null;
                    _status = "";
                    refresh(target);
                }, ButtonKind.Secondary, 12);
                tile.name = target;
                tile.tooltip = variant.OutfitLabel;
                tile.style.width = 104;
                tile.style.height = 96;
                tile.style.marginRight = tile.style.marginBottom = 4;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.Center;
                Ui.Padding(tile, 0, 0);
                var portrait = new CitizenPortrait(40);
                portrait.Set(variant);
                portrait.pickingMode = PickingMode.Ignore;
                tile.Add(portrait);
                var label = Ui.Text(CitizenText("look." + key), 12, look == variant ? Theme.Gold : Theme.Text, true);
                label.pickingMode = PickingMode.Ignore;
                tile.Add(label);
                if (look == variant) Ui.Border(tile, 2, Theme.Gold);
                row.Add(tile);
            }
            return shelf;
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
            var stageRow = Ui.Row();
            stageRow.style.flexShrink = 0;
            stageRow.style.alignItems = Align.Center;
            banner.style.flexWrap = Wrap.Wrap;
            bool comparing = _comparePortraits && look != selected;
            if (comparing)
            {
                var current = Ui.Column();
                current.style.marginRight = 5;
                current.Add(CitizenStage(selected, 58, true));
                current.Add(Ui.Text(CitizenText("active"), 12, Theme.TextDim));
                stageRow.Add(current);
            }
            var preview = Ui.Column();
            preview.Add(CitizenStage(look, comparing ? 58 : 80));
            if (comparing) preview.Add(Ui.Text(CitizenText("preview"), 12, Theme.Gold));
            stageRow.Add(preview);
            banner.Add(stageRow);
            var detail = Ui.Column();
            detail.style.flexGrow = 1;
            detail.style.flexShrink = 1;
            detail.style.minWidth = 260;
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
            bool pinned = PixelCitizen.Goal(profile)?.Id == look.Id;
            if (pinned || !available)
            {
                var goal = Btn(CitizenText(pinned ? "unpin" : "pin"), () =>
                {
                    if (!Current()) return;
                    _confirmCitizen = null;
                    _status = Profiles.SetCitizenGoal(profile, pinned ? null : look.Id) ?? "";
                    Update("gamepad-citizen-goal");
                }, ButtonKind.Ghost, 13);
                goal.name = "gamepad-citizen-goal";
                goal.tooltip = CitizenText("goal_hint");
                heading.Add(goal);
            }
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

            var gearRow = Ui.Row();
            gearRow.style.flexWrap = Wrap.Wrap;
            gearRow.style.alignItems = Align.Center;
            gearRow.style.marginTop = 6;
            detail.Add(gearRow);
            foreach (string key in PixelCitizen.Accessories)
            {
                var variant = look.WithAccessory(key);
                string name = "gamepad-citizen-gear-" + key;
                var chip = Chip((variant == look ? "✓ " : "") + variant.AccessoryTitle,
                    variant == look, () =>
                    {
                        if (!Current() || variant == look) return;
                        _previewCitizen = variant;
                        _confirmCitizen = null;
                        _status = "";
                        Update(name);
                    });
                chip.name = name;
                chip.tooltip = CitizenText("gear_hint");
                chip.style.marginBottom = 4;
                gearRow.Add(chip);
            }
            if (look.StyleKey != "original")
            {
                var reset = Btn(CitizenText("base_look"), () =>
                {
                    if (!Current()) return;
                    _previewCitizen = PixelCitizen.Find(look.Id);
                    _confirmCitizen = null;
                    _status = "";
                    Update("gamepad-citizen-color-original");
                }, ButtonKind.Ghost, 13);
                reset.name = "gamepad-citizen-default";
                gearRow.Add(reset);
            }
            if (!confirming)
            {
                var toggle = Chip(CitizenText("looks"), _showLooks, () =>
                {
                    if (!Current()) return;
                    _showLooks = !_showLooks;
                    Update("gamepad-citizen-looks");
                });
                toggle.name = "gamepad-citizen-looks";
                gearRow.Add(toggle);
                if (_showLooks) detail.Add(LookShelf(look, Current, Update));
            }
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
                    string error = Profiles.ChooseCitizen(profile, look.Id, confirming, paint: look.ColorKey, accessory: look.AccessoryKey);
                    _status = error ?? string.Format(CitizenText("chosen"), look.Title);
                    if (error == null)
                    {
                        CitizenChanged?.Invoke(look);
                        _previewCitizen = null;
                        if (_citizenQuery.Length > 0) _citizenQuery = "";
                    }
                    Update(_showProgress ? "gamepad-citizen-progress" : _citizenFilter == 5 && look.Available(profile)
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
                    Update(_showProgress ? "gamepad-citizen-progress" : _citizenFilter == 5 && look.Available(profile)
                        ? "gamepad-citizen-filter-5" : "gamepad-citizen-" + look.Id);
                }, ButtonKind.Ghost, 14);
                cancel.name = "gamepad-citizen-cancel";
                actions.Add(cancel);
            }
            if (!confirming)
            {
                var progress = Btn(CitizenText("track"), () =>
                {
                    if (!Current()) return;
                    _showProgress = !_showProgress;
                    _showPresets = _showGreetings = false;
                    _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-progress");
                }, _showProgress ? ButtonKind.Primary : ButtonKind.Ghost, 13);
                progress.name = "gamepad-citizen-progress";
                actions.Add(progress);
                var greetings = Btn(CitizenText("greetings"), () =>
                {
                    if (!Current()) return;
                    _showGreetings = !_showGreetings;
                    _showProgress = false;
                    _showPresets = false;
                    _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-greetings");
                }, _showGreetings ? ButtonKind.Primary : ButtonKind.Ghost, 13);
                greetings.name = "gamepad-citizen-greetings";
                actions.Add(greetings);
                var presets = Btn(CitizenText(_showPresets ? "preset_hide" : "presets"), () =>
                {
                    if (!Current()) return;
                    _showPresets = !_showPresets;
                    _showProgress = false;
                    _showGreetings = false;
                    _previewGreeting = null;
                    _status = "";
                    Update("gamepad-citizen-presets");
                }, ButtonKind.Ghost, 13);
                presets.name = "gamepad-citizen-presets";
                actions.Add(presets);
                var scene = Btn(CitizenText(_stageLight == 0 ? "day" : _stageLight == 1 ? "dusk" : "night"), () =>
                {
                    if (!Current()) return;
                    _stageLight = (_stageLight + 1) % 3;
                    Update("gamepad-citizen-light");
                }, ButtonKind.Ghost, 13);
                scene.name = "gamepad-citizen-light";
                scene.tooltip = CitizenText("light_hint");
                actions.Add(scene);
                if (look != selected)
                {
                    var compare = Btn(CitizenText(comparing ? "single" : "compare"), () =>
                    {
                        if (!Current()) return;
                        _comparePortraits = !_comparePortraits;
                        Update("gamepad-citizen-compare");
                    }, ButtonKind.Ghost, 13);
                    compare.name = "gamepad-citizen-compare";
                    actions.Add(compare);
                }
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
            if (_showPresets && !confirming) page.Add(PresetShelf(profile, look, Current, Update));
            if (_showGreetings && !confirming) page.Add(GreetingShelf(profile, Current, Update));
            if (_showProgress && !confirming)
            {
                page.Add(ProgressShelf(profile, Current, Update));
                return;
            }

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
                tile.tooltip = savedLook.OutfitLabel;
                tiles.Add((tile, savedLook.OutfitLabel + " " + access.text, item));
            }
            Filter(_citizenQuery);
        }
    }
}
