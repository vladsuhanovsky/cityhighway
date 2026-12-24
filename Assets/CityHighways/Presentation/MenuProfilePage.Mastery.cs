using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Прогресс ролей и условия открытия наград.</summary>
    public sealed partial class MenuProfilePage
    {
        CharacterKind _masteryKind = CharacterKind.None;

        bool _masteryActiveOnly, _masteryRoles;
        VisualElement _districtArt;
        float _districtClock;
        int _districtFrame;
        string _districtWeather;

        void TickDistrict(float dt)
        {
            if (_districtArt == null) return;
            if ((TrafficPaused?.Invoke() ?? Ui.ReducedMotion) && Ui.ReducedMotion &&
                (!WeatherMoving || _districtWeather == "clear")) return;
            _districtClock += dt;
            int frame = Mathf.FloorToInt(_districtClock * 24);
            if (frame == _districtFrame) return;
            _districtFrame = frame;
            _districtArt.MarkDirtyRepaint();
        }

        void MasteryTab(PlayerProfile profile)
        {
            // Если условия выполнены, а узел ещё не открыт (например, профиль со старой версии) — открыть сейчас.
            var fresh = new List<string>();
            foreach (var kind in Characters.All)
                foreach (var node in CharacterMastery.Unlock(profile, kind))
                    fresh.Add($"{CharacterLocalization.Title(kind)} — {node.Title}");
            if (fresh.Count > 0)
            {
                Profiles.Save();
                _status = string.Format(LocalizationService.Get("mastery.unlocked"), string.Join(", ", fresh));
                _statusLabel.text = _status;
                Ui.Show(_statusLabel, true);
                _setupChanged?.Invoke();
            }
            if (_masteryKind == CharacterKind.None)
            {
                // По умолчанию — персонаж, которым играли больше всего.
                _masteryKind = Characters.All.OrderByDescending(k => CharacterMastery.Progress(profile, k).games).First();
            }

            var navigation = Ui.Row();
            navigation.style.flexWrap = Wrap.Wrap;
            void View(string key, bool roles)
            {
                string id = "gamepad-mastery-view-" + key;
                var tab = Chip(LocalizationService.Get("mastery.district." + key), roles == _masteryRoles, () =>
                {
                    if (_masteryRoles == roles || !_content.Contains(navigation) || Profiles.Active != profile) return;
                    _masteryRoles = roles;
                    RefreshProfileSection(id);
                });
                tab.name = id;
                tab.style.flexGrow = 1;
                navigation.Add(tab);
            }
            View("map", false);
            View("roles", true);
            _content.Add(navigation);
            if (!_masteryRoles)
            {
                District(profile);
                return;
            }

            var intro = Card(14f);
            intro.style.marginBottom = 12f;
            intro.Add(Ui.Text(LocalizationService.Get("mastery.header"), 18f, Theme.Text, true));

            var chips = Ui.Row();
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginTop = 10f;
            foreach (var kind in Characters.All) chips.Add(MasteryChip(profile, kind));
            intro.Add(chips);
            _content.Add(intro);

            _content.Add(MasteryTreeCard(profile, _masteryKind));
        }

        internal static int DistrictPlot(float x, float width)
        {
            if (!(width > 0 && x >= 0 && x < width) || float.IsInfinity(width)) return -1;
            return System.Math.Min(3, (int)(x / width * 4));
        }

        internal static PixelCitizen[] DistrictTeam(PlayerProfile profile, PixelCitizen hero) =>
            PixelCitizen.CityTeam.Select(PixelCitizen.Find)
                .Where(item => item.Id != hero.Id && item.Available(profile))
                .OrderByDescending(item => item.Favorite(profile))
                .Select(item => item.Saved(profile)).ToArray();

        void District(PlayerProfile profile)
        {
            var branches = MasteryBranch.All;
            var current = MasteryBranch.For(_masteryKind) ?? branches[0];
            var counts = branches.Select(b => b.Count(profile)).ToArray();
            int[] levels = branches.Select((b, i) => b.Level(counts[i])).ToArray();
            int selected = branches.ToList().IndexOf(current);
            int level = levels[selected];
            bool preview = false;
            var card = Card(12);
            var head = Ui.Row();
            head.style.flexWrap = Wrap.Wrap;
            var name = Ui.Text(current.Title, 18, Theme.Text, true);
            name.enableRichText = false;
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.minWidth = 0;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            head.Add(name);
            head.Add(Ui.Text(string.Format(LocalizationService.Get("mastery.district.total"),
                counts.Sum(), branches.Sum(b => b.Capacity)), 16, Theme.Gold, true));
            card.Add(head);
            void SelectBranch(MasteryBranch branch)
            {
                if (branch == current || !_content.Contains(card) || Profiles.Active != profile) return;
                _masteryKind = branch.Roles.OrderByDescending(k => CharacterMastery.Progress(profile, k).games).First();
                RefreshProfileSection("gamepad-district-" + branch.Key);
            }
            var art = new VisualElement { name = "mastery-district-map", pickingMode = PickingMode.Position };
            int hovered = -1;
            art.RegisterCallback<PointerMoveEvent>(e =>
            {
                int plot = DistrictPlot(e.localPosition.x, art.contentRect.width);
                if (plot == hovered) return;
                hovered = plot;
                art.tooltip = plot < 0 ? "" : branches[plot].Title + " · " + branches[plot].Building(levels[plot]);
                art.MarkDirtyRepaint();
            });
            art.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                hovered = -1;
                art.tooltip = "";
                art.MarkDirtyRepaint();
            });
            art.RegisterCallback<ClickEvent>(e =>
            {
                if (e.button != 0) return;
                int plot = DistrictPlot(e.localPosition.x, art.contentRect.width);
                if (plot >= 0) SelectBranch(branches[plot]);
            });
            art.style.height = 160;
            art.style.marginTop = art.style.marginBottom = 8;
            var mesh = new ColorMesh();
            var hero = PixelCitizen.Selected(profile);
            var walkers = DistrictTeam(profile, hero);
            _districtArt = art;
            art.style.overflow = Overflow.Hidden;
            _districtWeather = MenuHighwayOverlay.WeatherFor(ReadMenuWeather?.Invoke(), hero);
            string gesture = PixelCitizen.Greeting(profile);
            art.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.newRect.width > 0 && e.newRect.width != e.oldRect.width)
                    art.style.height = Mathf.Ceil(e.newRect.width * DistrictHeight / DistrictWidth);
            });
            art.generateVisualContent += ctx =>
            {
                if (!(art.contentRect.width > 0)) return;
                mesh.Clear();
                float t = _districtFrame / 24f;
                float greetingTime = Mathf.Repeat(t, 7f);
                int pose = Ui.ReducedMotion || gesture == "off" || greetingTime >= PixelCitizen.GreetingDuration
                    ? -1 : PixelCitizen.GreetingFrame(gesture, greetingTime, false);
                float scale = art.contentRect.width / DistrictWidth;
                DrawDistrict(mesh, levels, selected, hero, scale,
                    (TrafficPaused?.Invoke() ?? Ui.ReducedMotion) ? 0f : t, pose,
                    walkers, Ui.ReducedMotion ? -1f : t);
                if (WeatherMoving && _districtWeather != "clear")
                    MenuHighwayOverlay.DrawWeather(mesh, art.contentRect.width, art.contentRect.height, t * .46f, _districtWeather);
                if (hovered >= 0 && hovered != selected)
                    mesh.Rect(new Rect((80 * hovered + 2) * scale, 54 * scale, 76 * scale, 2 * scale), Theme.Text);
                mesh.Flush(ctx);
            };
            card.Add(art);

            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < branches.Count; i++)
            {
                var branch = branches[i];
                string id = "gamepad-district-" + branch.Key;
                var tab = Chip($"{branch.Title}   {levels[i]}/{MasteryBranch.MaxLevel}", branch == current, () => SelectBranch(branch));
                tab.style.flexBasis = 188;
                tab.style.flexGrow = 1;
                tab.style.whiteSpace = WhiteSpace.Normal;
                tab.name = id;
                tabs.Add(tab);
            }
            card.Add(tabs);
            var building = Ui.Text(current.Building(level), 18, Theme.Gold, true);
            building.style.marginTop = 5;
            var upgrade = Ui.Row();
            upgrade.style.alignItems = Align.Center;
            upgrade.style.flexWrap = Wrap.Wrap;
            building.style.flexGrow = 1;
            building.style.whiteSpace = WhiteSpace.Normal;
            upgrade.Add(building);
            if (level < MasteryBranch.MaxLevel)
            {
                Button toggle = null;
                toggle = Btn(LocalizationService.Get("mastery.district.preview"), () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    preview = !preview;
                    levels[selected] = preview ? level + 1 : level;
                    toggle.text = LocalizationService.Get(preview ? "mastery.district.back" : "mastery.district.preview");
                    name.text = preview ? LocalizationService.Get("mastery.district.previewing") : current.Title;
                    building.text = current.Building(levels[selected]);
                    art.MarkDirtyRepaint();
                }, ButtonKind.Secondary, 14);
                toggle.name = "gamepad-district-preview";
                upgrade.Add(toggle);
            }
            card.Add(upgrade);
            string next = level == MasteryBranch.MaxLevel ? LocalizationService.Get("mastery.district.complete")
                : string.Format(LocalizationService.Get("mastery.district.next"),
                    current.Building(level + 1), counts[selected], current.Threshold(level + 1));
            card.Add(Caption(next, 15, Theme.Text, 0, 3));
            var goals = Ui.Row();
            goals.style.flexWrap = Wrap.Wrap;
            foreach (var role in current.Roles)
            {
                var progress = CharacterMastery.Progress(profile, role);
                var target = MasteryBranch.Next(profile, role, progress);
                var tile = Ui.Column();
                tile.style.flexBasis = 300;
                tile.style.flexGrow = 1;
                tile.style.marginRight = 6;
                tile.style.marginTop = 9;
                tile.style.backgroundColor = (Color)new Color32(11, 28, 48, 255);
                Ui.Padding(tile, 9, 10);
                var title = CharacterLocalization.Title(role);
                tile.Add(Ui.Text(title, 16, Theme.Text, true));
                var goal = Caption(target == null ? LocalizationService.Get("profile.nav.mastered")
                    : $"{target.Goal}   ·   {target.Current(progress)}/{target.Target}", 15, ProfileMuted, 0, 3);
                goal.style.flexGrow = 1;
                tile.Add(goal);
                var more = Btn(LocalizationService.Get("mastery.district.details"), () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    _masteryKind = role;
                    _masteryActiveOnly = false;
                    _masteryRoles = true;
                    RefreshProfileSection("gamepad-mastery-" + role);
                }, ButtonKind.Secondary, 14);
                more.name = "gamepad-district-role-" + role;
                more.style.marginTop = 8;
                tile.Add(more);
                goals.Add(tile);
            }
            card.Add(goals);
            card.Add(Caption(LocalizationService.Get("mastery.district.hint"), 14, ProfileMuted, 0, 8));
            _content.Add(card);
        }

        const int DistrictWidth = 320, DistrictHeight = 68;

        // Все четыре участка, тротуар и герой используют одну пиксельную сетку.
        internal static void DrawDistrict(ColorMesh mesh, int[] levels, int selected, PixelCitizen hero, float scale, float trafficTime = 0, int pose = -1,
            PixelCitizen[] walkers = null, float walkTime = -1f)
        {
            const int ink = 0x09172C, light = 0xFFF4BC, gold = 0xFFBD43, steel = 0x527394;
            void B(int x, int y, int w, int h, int color)
            {
                float left = Mathf.Round(x * scale), top = Mathf.Round(y * scale);
                mesh.Rect(new Rect(left, top, Mathf.Round((x + w) * scale) - left, Mathf.Round((y + h) * scale) - top),
                    new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255));
            }
            void Windows(int x, int y, int cols, int rows, int tint)
            {
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                        B(x + 5 * c, y + 5 * r, 3, 3, (r * 7 + c * 3 + x) % 5 < 2 ? tint : 0x2F516F);
            }
            void Pine(int x, int y)
            {
                B(x - 1, y - 5, 2, 5, ink);
                for (int i = 1; i < 5; i++)
                {
                    B(x - i, y - 14 + i * 2, i * 2, 3, 0x103044);
                    B(x - i, y - 14 + i * 2, i, 2, 0x238578);
                }
            }
            void Car(int x, int y, int paint)
            {
                B(x, y, 15, 4, ink); B(x + 3, y - 3, 9, 3, ink);
                B(x + 4, y - 2, 7, 2, 0xABE3FF); B(x + 7, y - 2, 1, 2, ink);
                B(x, y, 15, 2, paint); B(x, y, 2, 1, 0xFE4F52); B(x + 13, y, 2, 1, light);
                B(x + 2, y + 3, 3, 2, ink); B(x + 10, y + 3, 3, 2, ink);
            }
            B(0, 0, 320, 68, 0x142C50);
            B(0, 8, 320, 42, 0x254972); B(0, 16, 320, 34, 0x545881);
            B(0, 23, 320, 27, 0xA3607D); B(0, 28, 320, 22, 0xF3886F);
            B(0, 35, 320, 15, 0xFFBE70);
            for (int x = 7; x < 320; x += 13) B(x, (x * 7) % 14 + 1, 1, 1, 0xBFE1FF);
            for (int i = 0; i <= 8; i++)
            {
                int w = i <= 3 ? 9 : i <= 5 ? 8 : i == 6 ? 7 : i == 7 ? 6 : 4;
                B(156 - w, 23 - i, 2 * w, 1, light);
                if (i % 3 != 1) B(156 - w, 24 + i, 2 * w, 1, light);
            }
            for (int x = 0; x < 320; x += 10)
            {
                int y = 23 + x * 7 % 17;
                B(x, y, 10, 50 - y, 0x374367);
                B(x + 3, y - 2, 4, 2, 0x374367);
                Windows(x + 1, y + 2, 2, 2, 0xEE9E75);
            }
            for (int x = 0; x < 320; x += 16) B(x, 37 + x % 9, 16, 13 - x % 9, 0x1B3350);
            B(0, 49, 320, 7, 0x59748F); B(0, 50, 320, 1, 0x9EBBCB);
            B(0, 56, 320, 12, 0x111C31);
            for (int x = 0; x < 320; x += 16)
            {
                B(x, 55, 8, 1, 0xACCDDE); B(x, 61, 8, 1, 0xB29156);
            }
            for (int i = 0; i < levels.Length; i++)
            {
                int x = i * 80 + 10, level = levels[i];
                Pine(x - 5, 50);
                B(x - 1, 48, 48, 2, ink);
                int paint = i == 0 ? gold : i == 1 ? 0x39D6C1 : i == 2 ? 0x77B7FF : 0xFF625A;
                if (level == 0)
                {
                    for (int p = 3; p < 46; p += 12) B(x + p, 41, 2, 7, ink);
                    B(x + 1, 42, 43, 3, paint);
                    for (int p = 4; p < 43; p += 6)
                        for (int k = 0; k < 3; k++) B(x + p - k, 42 + k, 3, 1, ink);
                    B(x + 18, 35, 10, 7, ink); B(x + 22, 36, 2, 5, paint); B(x + 20, 38, 6, 1, paint);
                }
                else if (i == 0)
                {
                    // Стройбаза, цех, башенный кран.
                    int y = 37 - level * 4;
                    B(x + 1, y, 32, 48 - y, ink); B(x + 1, y, 32, 2, paint);
                    Windows(x + 3, y + 4, 6, level, light);
                    B(x + 5, 41, 11, 7, steel); B(x + 19, 41, 11, 7, steel);
                    if (level >= 2)
                    {
                        B(x + 34, 20, 8, 28, ink); B(x + 36, 20, 3, 28, 0xCE7034);
                        for (int j = 0; j < 5; j++) B(x + 34, 21 + j * 5, 8, 1, paint);
                    }
                    if (level == 3)
                    {
                        B(x + 35, 7, 5, 14, paint); B(x + 36, 5, 3, 2, 0xFF505C);
                        B(x + 3, 12, 46, 5, ink); B(x + 3, 12, 46, 1, paint); B(x + 3, 16, 46, 1, paint);
                        for (int j = 5; j < 48; j += 5) B(x + j, 13, 2, 3, paint);
                        B(x + 10, 17, 1, 5, ink); B(x + 8, 22, 5, 2, gold);
                        B(x + 30, 17, 6, 5, paint); B(x + 31, 18, 4, 3, ink);
                    }
                }
                else if (i == 1)
                {
                    // Склад и разгрузочные ворота.
                    if (level == 3)
                    {
                        B(x + 26, 16, 16, 20, ink); B(x + 25, 16, 18, 2, paint);
                        Windows(x + 27, 20, 3, 2, light);
                    }
                    int w = level == 1 ? 22 : 44;
                    B(x, 32, w, 16, ink); B(x + 3, 29, w - 6, 3, paint);
                    B(x, 32, w, 2, 0x278F95);
                    for (int j = 2; j < w; j += 11)
                    {
                        B(x + j, 36, 7, 12, steel); B(x + j + 1, 38, 5, 2, light);
                        B(x + j, 43, 7, 1, ink);
                    }
                    B(x + 25, 41, 16, 7, paint); B(x + 42, 43, 5, 5, 0xDBF2FF);
                    B(x + 27, 47, 3, 3, ink); B(x + 41, 47, 3, 3, ink);
                }
                else if (i == 2)
                {
                    // Деловой центр.
                    for (int t = 0; t < level; t++)
                    {
                        int xx = x + 1 + t * 12, y = 32 - t * 10;
                        B(xx, y, 18, 48 - y, ink); B(xx + 2, y - 2, 14, 2, paint);
                        B(xx + 15, y, 3, 48 - y, 0x305B95);
                        Windows(xx + 1, y + 2, 3, 2 + t * 2, light);
                        B(xx + 5, 44, 5, 4, paint);
                    }
                    if (level == 3) { B(x + 33, 5, 1, 5, steel); B(x + 32, 4, 3, 2, 0xFF625A); }
                }
                else
                {
                    // Диспетчерская с сигнальной башней.
                    B(x + 1, 34, 26, 14, ink); B(x, 33, 28, 2, paint);
                    Windows(x + 3, 37, 5, 1, 0x89EFFF);
                    B(x + 10, 42, 7, 6, steel);
                    B(x + 37, 29, 2, 19, ink); B(x + 35, 26, 6, 12, ink);
                    B(x + 37, 28, 2, 2, paint); B(x + 37, 31, 2, 2, gold); B(x + 37, 34, 2, 2, 0x55EB93);
                    if (level >= 2)
                    {
                        B(x + 10, 20, 9, 13, ink); B(x + 13, 21, 3, 12, steel);
                        B(x + 2, 17, 25, 8, ink); B(x, 15, 29, 2, paint);
                        for (int j = 4; j < 25; j += 6) B(x + j, 18, 4, 5, 0x8EE0F8);
                    }
                    if (level == 3)
                    {
                        B(x + 14, 6, 2, 9, ink); B(x + 13, 5, 4, 3, light);
                        for (int d = 5; d <= 9; d += 4)
                            for (int side = -1; side <= 1; side += 2)
                            {
                                B(x + 14 + side * d, 4, 2, 5, paint);
                                B(x + 14 + side * (d - 1), 3, 2, 1, paint);
                                B(x + 14 + side * (d - 1), 9, 2, 1, paint);
                            }
                    }
                }
                if (selected == i)
                {
                    B(x - 8, 54, 76, 2, gold);
                    B(x + 48, 51, 18, 2, ink);
                    hero.Draw(mesh, (x + 57) * scale, 28 * scale, scale, pose);
                    B(x + 52, 19, 10, 1, ink);
                    for (int j = 0; j < 5; j++) B(x + 52 + j, 20 + j, 10 - j * 2, 1, ink);
                    for (int j = 0; j < 4; j++) B(x + 53 + j, 20 + j, 8 - j * 2, 1, gold);
                }
                else Pine(x + 57, 50);
            }
            // The selected hero keeps the full plot. Smaller figures walk on the other sidewalks.
            if (walkers != null && walkers.Length > 0)
            {
                int index = 0;
                for (int plot = 0; plot < levels.Length && index < walkers.Length; plot++)
                {
                    if (plot == selected) continue;
                    bool still = walkTime < 0;
                    float time = still ? 0f : walkTime + plot * 2.3f;
                    float phase = Mathf.Repeat(time, 12f);
                    float offset = still ? 40 : 9 + Mathf.PingPong(time, 6f) * 10;
                    float unit = scale * .56f;
                    int frame = still ? -1 : PixelCitizen.Step(time * .65f);
                    walkers[index++].Draw(mesh, (plot * 80 + offset) * scale, 54 * scale - PixelCitizen.Height * unit,
                        unit, frame, phase >= 6f);
                }
            }
            Car(DistrictCar(16, trafficTime), 60, 0xFF615D);
            Car(DistrictCar(94, trafficTime), 62, gold);
            Car(DistrictCar(202, trafficTime), 60, 0x52D6D9);
            Car(DistrictCar(284, trafficTime), 62, 0xB7D1FF);
        }

        internal static int DistrictCar(int start, float time) =>
            Mathf.FloorToInt(Mathf.Repeat(start + 16 + 32 * time, DistrictWidth + 16)) - 16;

        static Color AccentOf(CharacterKind kind) => Avatar3DCatalog.For(kind)?.accent ?? GameColors.Accent;

        VisualElement MasteryChip(PlayerProfile profile, CharacterKind kind)
        {
            var accent = AccentOf(kind);
            bool selected = kind == _masteryKind;
            int done = CharacterMastery.DoneCount(profile, kind);
            var chip = Ui.Row();
            chip.pickingMode = PickingMode.Position;
            chip.style.alignItems = Align.Center;
            chip.style.flexBasis = 242;
            chip.style.flexGrow = 1;
            chip.style.minHeight = 58;
            chip.name = "gamepad-mastery-" + kind;
            chip.style.marginRight = 8f;
            chip.style.marginBottom = 8f;
            chip.style.backgroundColor = selected ? ProfileBlue : (Color)new Color32(11, 28, 48, 255);
            Ui.Radius(chip, 3f);
            Ui.Border(chip, selected ? 2f : 1f, selected ? accent : Theme.Line);
            Ui.Padding(chip, 6f, 8f);
            var icon = new CharacterIcon(32f, kind, selected ? accent : Theme.TextDim);
            icon.pickingMode = PickingMode.Ignore;
            icon.style.marginRight = 8f;
            chip.Add(icon);
            var texts = Ui.Column();
            texts.pickingMode = PickingMode.Ignore;
            texts.style.flexGrow = 1f;
            var name = Ui.Text(CharacterLocalization.Title(kind), 15f, selected ? Theme.Gold : Theme.Text, true);
            name.pickingMode = PickingMode.Ignore;
            texts.Add(name);
            var bar = Ui.Box();
            bar.pickingMode = PickingMode.Ignore;
            bar.style.height = 5f;
            bar.style.marginTop = 4f;
            bar.style.backgroundColor = GameColors.Background;
            Ui.Radius(bar, 2.5f);
            var fill = Ui.Box();
            fill.pickingMode = PickingMode.Ignore;
            fill.style.height = 5f;
            fill.style.width = Length.Percent(100f * done / CharacterMastery.StagesPerRole);
            fill.style.backgroundColor = accent;
            Ui.Radius(fill, 2.5f);
            bar.Add(fill);
            texts.Add(bar);
            chip.Add(texts);
            var count = Ui.Text($"{done}/{CharacterMastery.StagesPerRole}", 12f, done == CharacterMastery.StagesPerRole ? GameColors.Warning : Theme.TextDim, true);
            count.pickingMode = PickingMode.Ignore;
            count.style.marginLeft = 6f;
            chip.Add(count);
            void SelectRole()
            {
                if (_masteryKind == kind || Profiles.Active != profile || !_content.Contains(chip)) return;
                Ui.ButtonClicked?.Invoke();
                _masteryKind = kind;
                RefreshProfileSection(chip.name);
            }
            chip.RegisterCallback<ClickEvent>(_ => SelectRole());
            GamepadSelectable.Attach(chip, SelectRole);
            return chip;
        }

        VisualElement MasteryTreeCard(PlayerProfile profile, CharacterKind kind)
        {
            var accent = AccentOf(kind);
            var progress = CharacterMastery.Progress(profile, kind);
            var metric = CharacterMastery.Metric(kind);
            var card = Card(16f);
            card.style.borderTopWidth = 4f;
            card.style.borderTopColor = accent;

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            head.style.flexWrap = Wrap.Wrap;
            var icon = new CharacterIcon(52f, kind, accent);
            icon.style.marginRight = 12f;
            head.Add(icon);
            var titles = Ui.Column();
            titles.style.flexBasis = 205;
            titles.style.flexGrow = 1f;
            titles.style.flexShrink = 1f;
            titles.Add(Ui.Text(CharacterLocalization.Title(kind), 22f, Theme.Text, true));
            var ability = Caption(CharacterLocalization.Ability(kind, new GameConfig()), 12f, Theme.TextDim, 0f, 2f);
            ability.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(ability);
            head.Add(titles);
            foreach (var (value, label) in new[] { (progress.games, LocalizationService.Get("mastery.stat.games")), (progress.wins, LocalizationService.Get("mastery.stat.wins")), (progress.metric, metric.label) })
            {
                var stat = Ui.Column();
                stat.style.alignItems = Align.Center;
                stat.style.marginLeft = 18f;
                stat.Add(Ui.Text(value.ToString(), 22f, accent, true));
                stat.Add(Ui.Text(label, 14f, ProfileMuted));
                head.Add(stat);
            }
            card.Add(head);

            var nodes = CharacterMastery.Tree(kind);
            var active = nodes.Where(n => CharacterMastery.Available(profile, n) && !CharacterMastery.Done(profile, n)).ToList();
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginTop = 14;
            void Filter(string key, bool only)
            {
                string id = "gamepad-mastery-" + key;
                var chip = Chip(LocalizationService.Get("profile.nav." + key), _masteryActiveOnly == only, () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    _masteryActiveOnly = only;
                    RefreshProfileSection(id);
                });
                chip.name = id;
                filters.Add(chip);
            }
            Filter("stages", false);
            Filter("available", true);
            card.Add(filters);
            if (active.Count == 0 && nodes.All(n => CharacterMastery.Done(profile, n)))
                card.Add(Caption(LocalizationService.Get("profile.nav.mastered"), 16, Theme.Gold, 0, 6));
            var area = Ui.Row();
            area.style.flexWrap = Wrap.Wrap;
            foreach (var node in nodes)
            {
                if (_masteryActiveOnly && !active.Contains(node)) continue;
                var box = MasteryNodeCard(profile, node, progress, accent);
                var missing = nodes.Where(n => node.Requires.Contains(n.Id) && !CharacterMastery.Done(profile, n))
                    .Select(n => n.Title).ToArray();
                if (missing.Length > 0)
                    box.Add(Caption(string.Format(LocalizationService.Get("profile.nav.requires"),
                        string.Join(", ", missing)), 14, ProfileMuted, 0, 6));
                area.Add(box);
            }
            card.Add(area);
            return card;
        }

        VisualElement MasteryNodeCard(PlayerProfile profile, MasteryNode node, CharacterProgress progress, Color accent)
        {
            bool done = CharacterMastery.Done(profile, node);
            bool open = CharacterMastery.Available(profile, node);
            int current = Mathf.Min(node.Current(progress), node.Target);
            var box = Ui.Column();
            box.style.flexBasis = 360;
            box.style.flexGrow = 1;
            box.style.marginRight = box.style.marginBottom = 8;
            box.style.minHeight = 126;
            box.style.backgroundColor = done ? new Color(accent.r * 0.28f, accent.g * 0.28f, accent.b * 0.28f, 0.98f) : (Color)new Color32(11, 28, 48, 255);
            Ui.Radius(box, 3f);
            Ui.Border(box, done ? 2f : 1f, done ? accent : open ? new Color(1f, 1f, 1f, 0.35f) : Theme.Line);
            Ui.Padding(box, 9f, 11f);
            if (open && !done)
            {
                box.style.borderLeftWidth = 4;
                box.style.borderLeftColor = Theme.Gold;
            }

            var top = Ui.Row();
            top.style.alignItems = Align.Center;
            top.style.flexWrap = Wrap.Wrap;
            var title = Ui.Text(node.Title, 17f, done ? accent : Theme.Text, true);
            title.style.flexGrow = 1f;
            top.Add(title);
            top.Add(Ui.Text(LocalizationService.Get(done ? "mastery.status.done" : open ? "mastery.status.progress" : "mastery.status.locked"), 14f, done ? GameColors.Accent : ProfileMuted, done));
            box.Add(top);
            var goal = Ui.Text(node.Goal, 15f, Theme.Text);
            goal.style.whiteSpace = WhiteSpace.Normal;
            goal.style.marginTop = 3f;
            goal.style.flexGrow = 1f;
            box.Add(goal);

            var barRow = Ui.Row();
            barRow.style.alignItems = Align.Center;
            var bar = Ui.Box();
            bar.style.flexGrow = 1f;
            bar.style.height = 6f;
            bar.style.backgroundColor = GameColors.Background;
            Ui.Radius(bar, 3f);
            var fill = Ui.Box();
            fill.style.height = 6f;
            fill.style.width = Length.Percent(done ? 100f : 100f * current / Mathf.Max(1, node.Target));
            fill.style.backgroundColor = accent;
            Ui.Radius(fill, 3f);
            bar.Add(fill);
            barRow.Add(bar);
            var numbers = Ui.Text(done ? $"{node.Target}/{node.Target}" : $"{current}/{node.Target}", 14f, ProfileMuted, true);
            numbers.style.marginLeft = 6f;
            barRow.Add(numbers);
            box.Add(barRow);
            var reward = Ui.Text(string.Format(LocalizationService.Get("mastery.reward.label"), CharacterMastery.RewardText(node)), 14f, done ? GameColors.Warning : Theme.Text, done);
            reward.style.marginTop = 4f;
            reward.style.whiteSpace = WhiteSpace.Normal;
            box.Add(reward);
            if (!open && !done) box.tooltip = LocalizationService.Get("mastery.require_previous");
            return box;
        }

    }
}
