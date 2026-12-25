using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Вкладка профиля «Контейнеры»: три вида контейнеров за влияние, у каждого — шансы редкостей. Вещь выдаётся
    /// сразу при открытии (Containers.Open), а лента-рулетка только показывает, что выпало: карточки едут влево
    /// и замедляются, выигрыш останавливается под золотой чертой. Ниже — итог с кнопкой «Надеть» и коллекция.
    /// </summary>
    public sealed partial class MenuProfilePage
    {
        const float SpinCard = 112f, SpinGap = 8f, SpinStep = SpinCard + SpinGap;
        const int SpinCount = 44, SpinWinner = 38;

        List<LootItem> _spinItems;
        ContainerResult _lastResult;
        bool _spinActive;
        float _spinTime, _spinDuration, _spinJitter;
        int _spinTicked = -1;
        VisualElement _spinWindow, _spinStrip;
        VisualElement _spinCrate;

        void ContainersTab(PlayerProfile profile)
        {
            ProfileSections(profile, true, "cases", "inventory", "exhibition", "garage");
            if (_collectionPane == 2) { _content.Add(ExhibitionCard(profile)); return; }
            if (_collectionPane == 3) { _content.Add(GarageCard(profile)); return; }
            if (_collectionPane == 1)
            {
                _content.Add(CollectionCard(profile));
                RewardGrid(profile, null);
                return;
            }
            if (_casePreview != null)
            {
                RewardGrid(profile, _casePreview);
                return;
            }
            if (_spinActive && _spinItems != null) _content.Add(SpinWindow(profile));
            if (!_spinActive && _lastResult != null) _content.Add(ResultCard(profile, _lastResult));
            var intro = Card(12f);
            intro.style.flexDirection = FlexDirection.Row;
            intro.style.alignItems = Align.Center;
            intro.style.marginBottom = 12f;
            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            texts.Add(Ui.Text(LocalizationService.Get("profile.containers.header"), 18f, Theme.Text, true));
            texts.Add(Caption(LocalizationService.Get("profile.containers.intro"), 12f, Theme.TextDim, 12f, 4f));
            intro.Add(texts);
            var numbers = Ui.Column();
            numbers.style.alignItems = Align.FlexEnd;

            numbers.Add(Caption(string.Format(LocalizationService.Get("profile.containers.opened"), profile.containersOpened), 12f, Theme.TextDim, 0f, 4f));
            intro.Add(numbers);
            _content.Add(intro);

            var row = new ProfileGrid("collection-cases", 3);
            row.style.marginBottom = 4f;
            _spinCrate = null;
            var pool = Containers.Pool(profile);
            foreach (var kind in Containers.Kinds) row.AddCard(ContainerCard(profile, kind, pool));
            _content.Add(row);
            if (!_spinActive) _content.Add(CityTeamShelf(profile, pool));

        }

        string _pendingReward;

        // Open a comparison, never a purchase. Resolve the target again on the active profile.
        void FindCaseReward(PlayerProfile profile, string id)
        {
            if (_spinActive || Profiles.Active != profile || _shownProfile != profile) return;
            var target = Containers.Pool(profile).FirstOrDefault(x => x.Id == id);
            if (target == null || Containers.Owns(profile, target)) return;
            _pendingReward = id;
            _inventoryQuery = target.DisplayName;
            _inventoryTier = -1;
            _inventoryState = InventoryState.Missing;
            _collectionPane = 1;
            _casePreview = null;
            _tabOffsets[ProfileSection.Collection] = 0;
            if (_tab == ProfileSection.Collection) RefreshProfileSection("gamepad-profile-section-inventory");
            else Navigate(ProfileSection.Collection);
        }

        VisualElement CityTeamShelf(PlayerProfile profile, List<LootItem> pool)
        {
            var card = Card(12);
            var team = pool.Where(x => x.Citizen?.CaseOnly == true).ToArray();
            int have = team.Count(x => Containers.Owns(profile, x));
            card.Add(Ui.Text(string.Format(CaseText("team"), have, team.Length), 17, Theme.Gold, true));
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            card.Add(row);
            foreach (var item in team)
            {
                bool owned = Containers.Owns(profile, item);
                var tile = Btn("", () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    if (owned) OpenCitizenGallery(item.Citizen);
                    else FindCaseReward(profile, item.Id);
                }, ButtonKind.Secondary, 14);
                tile.name = "gamepad-case-team-" + item.Citizen.Id;
                tile.style.flexBasis = 146;
                tile.style.flexGrow = 1;
                tile.style.height = 142;
                tile.style.marginRight = tile.style.marginTop = 6;
                tile.style.flexDirection = FlexDirection.Column;
                tile.style.alignItems = Align.Center;
                var portrait = new CitizenPortrait(44);
                portrait.Set(item.Citizen.Saved(profile));
                tile.Add(portrait);
                var name = Ui.Text(item.DisplayName, 14, Theme.Text, true);
                name.pickingMode = PickingMode.Ignore;
                tile.Add(name);
                var hint = Ui.Text(owned ? "✓ " + CaseText("owned") : CaseText("sources"), 13,
                    owned ? GameColors.Success : Theme.Gold);
                hint.pickingMode = PickingMode.Ignore;
                tile.Add(hint);
                tile.style.borderTopColor = Rarity.ColorOf(item.Level);
                tile.style.borderTopWidth = 3;
                row.Add(tile);
            }
            return card;
        }

        static string CaseText(string key) => LocalizationService.Get("profile.case." + key);

        internal enum InventoryState { All, Owned, Missing, Equipped }
        InventoryState _inventoryState;
        int _inventoryTier = -1;
        string _inventoryQuery = "";

        internal static bool InventoryMatches(InventoryState state, bool owned, bool equipped) =>
            state == InventoryState.All || (state == InventoryState.Owned && owned) ||
            (state == InventoryState.Missing && !owned) || (state == InventoryState.Equipped && owned && equipped);

        void InspectCase(ContainerKind kind, int tier = -1)
        {
            if (_spinActive) return;
            var odds = Containers.EffectiveOdds(Containers.Pool(Profiles.Active), kind);
            if (!odds.Any(x => x > 0)) return;
            _casePreview = kind;
            _collectionPane = 0;
            _caseTier = tier >= 0 && tier < odds.Length && odds[tier] > 0
                ? tier : System.Array.FindIndex(odds, weight => weight > 0);
            _status = "";
            RefreshProfileSection("gamepad-case-tier-" + _caseTier);
        }

        void RewardGrid(PlayerProfile profile, ContainerKind kind)
        {
            var pool = Containers.Pool(profile);
            var card = Card(14);
            _content.Add(card);
            bool Current() => _content.Contains(card) && Profiles.Active == profile && _casePreview == kind;
            var weights = kind == null ? null : Containers.EffectiveOdds(pool, kind);
            if (kind != null)
            {
                var head = Ui.Row();
                head.style.flexWrap = Wrap.Wrap;
                head.style.alignItems = Align.Center;
                var back = Btn(CaseText("back"), () =>
                {
                    if (!Current()) return;
                    _casePreview = null;
                    RefreshProfileSection("gamepad-case-" + kind.Id);
                }, ButtonKind.Ghost, 14);
                back.name = "gamepad-case-back";
                head.Add(back);
                var title = Ui.Text(kind.DisplayName, 20, Theme.Gold, true);
                title.style.flexGrow = 1;
                title.style.marginLeft = 8;
                head.Add(title);
                var buy = Btn(string.Format(LocalizationService.Get("profile.containers.open"), kind.Price), () =>
                {
                    if (!Current()) return;
                    OpenContainer(profile, kind);
                });
                buy.name = "gamepad-case-buy";
                Ui.SetEnabled(buy, profile.wallet >= kind.Price);
                head.Add(buy);
                card.Add(head);
                card.Add(Caption(CaseText("rules"), 14, ProfileMuted, 0, 8));
                card.Add(RefundHint(profile, kind, pool, weights));
                if (profile.wallet < kind.Price)
                    card.Add(Caption(string.Format(LocalizationService.Get("profile.containers.insufficient"),
                        kind.Price - profile.wallet), 14, Theme.Gold, 0, 5));
            }
            var sources = Ui.Column();
            MenuSearchBar search = null;
            var rows = new List<(VisualElement cell, string text)>();
            var empty = Ui.Column();
            void Filter(string query)
            {
                if (!Current()) return;
                _inventoryQuery = query;
                var terms = MenuSearchBar.Terms(query);
                int hits = 0;
                foreach (var row in rows)
                {
                    bool show = MenuSearchBar.Matches(row.text, terms);
                    Ui.Show(row.cell, show);
                    if (show) hits++;
                }
                sources.Clear();
                search.Count(hits, pool.Count);
                Ui.Show(empty, hits == 0);
            }
            if (kind == null)
            {
                search = new MenuSearchBar("inventory-search", CaseText("search"), _inventoryQuery, Filter);
                card.Add(search);
                var states = Ui.Row();
                states.style.flexWrap = Wrap.Wrap;
                void State(InventoryState state, string label)
                {
                    string id = "gamepad-inventory-state-" + state;
                    var button = Chip(label, _inventoryState == state, () =>
                    {
                        if (!Current() || _inventoryState == state) return;
                        _inventoryState = state;
                        RefreshProfileSection(id);
                    });
                    button.name = id;
                    states.Add(button);
                }
                State(InventoryState.All, CaseText("all"));
                State(InventoryState.Owned, CaseText("owned"));
                State(InventoryState.Missing, CaseText("missing"));
                State(InventoryState.Equipped, LocalizationService.Get("profile.containers.equipped"));
                card.Add(states);
            }
            int selectedTier = kind == null ? _inventoryTier : _caseTier;
            var tiers = Ui.Row();
            tiers.style.flexWrap = Wrap.Wrap;
            tiers.style.marginTop = 12;
            for (int i = kind == null ? -1 : 0; i < 4; i++)
            {
                if (kind != null && weights[i] <= 0) continue;
                int index = i;
                string id = "gamepad-case-tier-" + i;
                string label = i < 0 ? CaseText("any_tier") :
                    LocalizationService.GetOrFallback("rarity.plural." + i, Containers.RarityNames[i]);
                if (kind != null) label += "  " + weights[i] + "%";
                var tier = Chip(label, selectedTier == i, () =>
                {
                    if (!Current()) return;
                    if (kind == null) _inventoryTier = index;
                    else _caseTier = index;
                    RefreshProfileSection(id);
                });
                tier.name = id;
                tiers.Add(tier);
            }
            card.Add(tiers);
            if (kind == null)
            {
                empty.Add(Caption(LocalizationService.Get("menu.stats.no_results"), 14, ProfileMuted, 0, 8));
                empty.Add(Btn(CaseText("reset"), () =>
                {
                    if (!Current()) return;
                    _inventoryTier = -1;
                    _inventoryState = InventoryState.All;
                    _inventoryQuery = "";
                    RefreshProfileSection("inventory-search-input");
                }, ButtonKind.Secondary, 14));
                card.Add(empty);
                card.Add(sources);
            }
            void ShowSources(LootItem target)
            {
                if (!Current()) return;
                sources.Clear();
                int tier = (int)target.Level;
                var eligible = Containers.Candidates(profile, pool, tier);
                sources.Add(Ui.Text(target.DisplayName, 17, Theme.Gold, true));
                sources.Add(Caption(CaseText("source_hint"), 14, ProfileMuted, 0, 4));
                var options = Ui.Row();
                options.style.flexWrap = Wrap.Wrap;
                sources.Add(options);
                var choices = Containers.Kinds.Select(c => (kind: c,
                    chance: Containers.DropPercent(Containers.EffectiveOdds(pool, c), target, eligible)));
                foreach (var (option, chance) in choices.OrderByDescending(c => c.chance))
                {
                    if (chance <= 0) continue;
                    var inspect = Btn(string.Format(CaseText("offer"), option.DisplayName, chance, option.Price), () =>
                    {
                        if (Current() && sources.Contains(options)) InspectCase(option, tier);
                    }, ButtonKind.Secondary, 14);
                    inspect.name = "gamepad-inventory-source-" + option.Id;
                    inspect.style.marginRight = 6;
                    options.Add(inspect);
                }
                sources.schedule.Execute(() =>
                {
                    if (!Current() || !sources.Contains(options)) return;
                    _scroll.ScrollTo(sources);
                    options.Q<Button>()?.Focus();
                }).ExecuteLater(1);
            }
            var candidates = kind == null ? null : Containers.Candidates(profile, pool, _caseTier);

            var items = pool.Where(x => selectedTier < 0 || (int)x.Level == selectedTier).OrderBy(x => Containers.Owns(profile, x))
                .ThenBy(x => x.DisplayName).ToList();
            var grid = Ui.Row();
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginTop = 8;
            foreach (var item in items)
            {
                bool owned = Containers.Owns(profile, item);
                bool equipped = owned && Containers.IsEquipped(profile, item);
                if (kind == null && !InventoryMatches(_inventoryState, owned, equipped)) continue;
                var cell = Ui.Column();
                cell.style.width = 146;
                cell.style.marginRight = cell.style.marginBottom = 8;
                cell.Add(LootCard(profile, item, 144));
                string info = owned ? CaseText("owned") : item.KindTitle;
                if (kind != null && candidates.Contains(item))
                {
                    double chance = Containers.DropPercent(weights, item, candidates);
                    info = string.Format(CaseText("chance"), chance.ToString("0.##"));
                    if (owned) info += "  ·  +" + kind.DuplicateRefund;
                }
                var detail = Caption(info, 14, owned ? Theme.Gold : ProfileMuted, 0, 4);
                detail.style.unityTextAlign = TextAnchor.MiddleCenter;
                cell.Add(detail);
                if (kind == null && owned)
                {
                    var use = Btn(LocalizationService.Get(equipped ? "profile.containers.equipped" :
                        "profile.containers.equip"), () =>
                    {
                        if (!Current() || !AppearanceSaved(Containers.Equip(profile, item))) return;
                        if (item.Citizen != null || item.Gear != null) CitizenChanged?.Invoke(PixelCitizen.Selected(profile));
                        _setupChanged?.Invoke();
                        Rebuild();
                    }, ButtonKind.Secondary, 14);
                    use.name = "gamepad-inventory-" + item.Id;
                    Ui.SetEnabled(use, !equipped);
                    cell.Add(use);
                }
                else if (kind == null)
                {
                    var find = Btn(CaseText("sources"), () => ShowSources(item), ButtonKind.Secondary, 14);
                    find.name = "gamepad-inventory-find-" + item.Id;
                    cell.Add(find);
                }
                if (kind == null)
                {
                    int rarity = (int)item.Level;
                    string label = LocalizationService.GetOrFallback("rarity.plural." + rarity, Containers.RarityNames[rarity]);
                    rows.Add((cell, $"{item.DisplayName} {item.KindTitle} {label}"));
                }
                grid.Add(cell);
            }
            card.Add(grid);
            if (kind == null)
            {
                Filter(_inventoryQuery);
                if (_pendingReward != null)
                {
                    var target = items.FirstOrDefault(x => x.Id == _pendingReward);
                    _pendingReward = null;
                    if (target != null && !Containers.Owns(profile, target)) ShowSources(target);
                }
            }
        }

        static VisualElement CaseIcon(ContainerKind kind)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            art.style.width = 120;
            art.style.height = 88;
            var mesh = new ColorMesh();
            art.generateVisualContent += ctx =>
            {
                mesh.Clear();
                DrawCase(mesh, kind.Id);
                mesh.Flush(ctx);
            };
            return art;
        }

        internal static void DrawCase(ColorMesh mesh, string id)
        {
            const int edge = 0x091426, silver = 0xD0EBFC, yellow = 0xFFCE49;
            void B(int x, int y, int w, int h, int color) =>
                mesh.Rect(new Rect(x * 4, y * 4, w * 4, h * 4),
                    new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255));
            B(2, 19, 26, 2, edge);
            if (id == "box_foreman")
            {
                B(10, 2, 10, 5, edge); B(11, 3, 8, 2, 0x8FAFC2);
                B(3, 5, 24, 15, edge); B(4, 6, 22, 5, 0xFF9730);
                B(5, 6, 20, 1, 0xFFDB72); B(4, 12, 22, 7, 0xBC4931);
                B(4, 12, 22, 2, 0xE96032);
                for (int x = 6; x <= 22; x += 16)
                {
                    B(x, 9, 3, 6, edge); B(x + 1, 10, 1, 4, silver);
                }
                B(11, 13, 8, 4, edge); B(12, 14, 6, 2, yellow);
                B(14, 14, 2, 2, edge);
            }
            else if (id == "box_mayor")
            {
                B(5, 2, 20, 18, edge); B(6, 3, 18, 15, 0x478AC4);
                B(6, 3, 18, 1, silver); B(7, 5, 16, 12, 0x183A65);
                B(8, 6, 14, 10, 0x28629A);
                B(11, 9, 8, 4, edge); B(13, 7, 4, 8, edge);
                B(12, 10, 6, 2, silver); B(14, 8, 2, 6, silver);
                B(14, 10, 2, 2, yellow);
                B(21, 6, 3, 3, silver); B(21, 13, 3, 3, silver);
            }
            else
            {
                B(3, 6, 24, 14, edge); B(5, 4, 20, 3, edge);
                B(4, 7, 22, 4, yellow); B(6, 5, 18, 3, 0xFFE992);
                B(4, 12, 22, 7, 0xA94C22); B(5, 12, 20, 5, 0xF09D26);
                B(6, 6, 2, 13, 0xFFE67E); B(22, 6, 2, 13, 0xFFE67E);
                B(11, 10, 8, 5, edge); B(13, 9, 4, 7, edge);
                B(12, 11, 6, 3, 0x5C50BB); B(14, 10, 2, 5, 0xB68AFF);
                B(14, 11, 2, 1, silver);
                B(24, 3, 5, 1, yellow); B(26, 1, 1, 5, yellow);
                B(2, 2, 3, 1, silver); B(3, 1, 1, 3, silver);
            }
        }

        static Label RefundHint(PlayerProfile profile, ContainerKind kind, List<LootItem> pool, int[] weights)
        {
            int repeat = Containers.DuplicatePercent(profile, pool, weights);
            var hint = Ui.Text(string.Format(CaseText("refund_hint"), kind.DuplicateRefund, repeat), 14,
                repeat == 100 ? Theme.Gold : ProfileMuted, true);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = 6;
            return hint;
        }

        VisualElement ContainerCard(PlayerProfile profile, ContainerKind kind, List<LootItem> pool)
        {
            var card = Card(14f);
            card.name = "collection-case-" + kind.Id;
            card.AddToClassList("collection-case");
            card.style.alignItems = Align.Center;
            card.style.borderTopWidth = 4f;
            card.style.borderTopColor = kind.Color;
            var crate = CaseIcon(kind);
            if (_spinActive && _lastResult != null && _lastResult.Container == kind) _spinCrate = crate;
            card.Add(crate);
            var name = Ui.Text(kind.DisplayName, 18f, Theme.Text, true);
            name.style.marginTop = 6f;
            card.Add(name);
            var description = Caption(kind.DisplayDescription, 12f, Theme.TextDim, 0f, 2f);
            description.style.unityTextAlign = TextAnchor.MiddleCenter;
            description.style.alignSelf = Align.Stretch;
            description.style.minHeight = 38;
            card.Add(description);

            // Шансы — открыто, по редкостям.
            var odds = Ui.Column();
            odds.style.alignSelf = Align.Stretch;
            odds.style.marginTop = 8f;
            var weights = Containers.EffectiveOdds(pool, kind);
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0) continue;
                var color = Rarity.ColorOf((Rarity.Level)i);
                var line = Ui.Row();
                line.style.alignItems = Align.Center;
                line.style.marginTop = 2f;
                var dot = Ui.Box();
                dot.style.width = 9f;
                dot.style.height = 9f;
                dot.style.backgroundColor = color;
                Ui.Radius(dot, 4.5f);
                dot.style.marginRight = 6f;
                line.Add(dot);
                var label = Ui.Text(LocalizationService.GetOrFallback("rarity.plural." + i, Containers.RarityNames[i]), 14f, Theme.Text);
                label.style.flexGrow = 1f;
                line.Add(label);
                line.Add(Ui.Text($"{weights[i]}%", 14f, color, true));
                odds.Add(line);
            }
            card.Add(odds);
            card.Add(RefundHint(profile, kind, pool, weights));

            odds.style.flexGrow = 1;
            var open = Btn(CaseText("inspect") + "  ·  " + kind.Price, () =>
            {
                if (_content.Contains(card) && Profiles.Active == profile) InspectCase(kind);
            }, ButtonKind.Secondary, 14f);
            open.name = "gamepad-case-" + kind.Id;
            open.style.marginTop = 10f;
            open.style.alignSelf = Align.Stretch;
            Ui.SetEnabled(open, !_spinActive);
            // Reserve the same line whether this box is affordable or not.
            var balance = Caption(profile.wallet < kind.Price
                ? string.Format(LocalizationService.Get("profile.containers.insufficient"), kind.Price - profile.wallet)
                : "", 14, Theme.Gold, 0, 5);
            balance.style.minHeight = 20;
            balance.style.alignSelf = Align.Stretch;
            balance.style.unityTextAlign = TextAnchor.MiddleCenter;
            card.Add(balance);
            open.style.height = StyleKeyword.Auto;
            open.style.whiteSpace = WhiteSpace.Normal;
            card.Add(open);
            return card;
        }

        void OpenContainer(PlayerProfile profile, ContainerKind kind)
        {
            if (_spinActive || Profiles.Active != profile || _casePreview != kind || _tab != ProfileSection.Collection) return;
            var error = Containers.Open(profile, kind, out var result);
            if (error != null)
            {
                _status = error;
                Rebuild();
                return;
            }
            _casePreview = null;
            _scroll.scrollOffset = Vector2.zero;
            // Лента: случайные вещи по шансам этого контейнера, выигрыш — на своём месте ближе к концу.
            var random = new System.Random();
            var pool = Containers.Pool(profile);
            _spinItems = new List<LootItem>();
            for (int i = 0; i < SpinCount; i++) _spinItems.Add(i == SpinWinner ? result.Item : Containers.RollAny(pool, kind, random));
            _lastResult = result;
            _spinActive = true;
            _spinTime = 0f;
            _spinTicked = -1;
            _spinJitter = (float)(random.NextDouble() - 0.5) * SpinCard * 0.7f;
            bool calm = DisplaySettings.Active != null && DisplaySettings.Active.reducedMotion;
            _spinDuration = 3.5f;
            if (calm) FinishSpin(false);
            if (!calm) _status = kind.DisplayName + "…";
            _setupChanged?.Invoke();
            Rebuild();
        }

        VisualElement SpinWindow(PlayerProfile profile)
        {
            var window = new VisualElement();
            window.style.height = SpinCard + 44f;
            window.style.overflow = Overflow.Hidden;
            window.style.backgroundColor = GameColors.Background;
            window.style.marginBottom = 12f;
            Ui.Radius(window, 12f);
            Ui.Border(window, 1f, Theme.Line);
            var strip = Ui.Row();
            strip.style.position = Position.Absolute;
            strip.style.left = 0f;
            strip.style.top = 12f;
            foreach (var item in _spinItems)
            {
                var card = LootCard(profile, item, SpinCard);
                card.style.marginRight = SpinGap;
                strip.Add(card);
            }
            window.Add(strip);
            // Черта по центру и затемнение краёв.
            foreach (bool left in new[] { true, false })
            {
                var fade = new VisualElement { pickingMode = PickingMode.Ignore };
                fade.style.position = Position.Absolute;
                fade.style.top = 0f;
                fade.style.bottom = 0f;
                fade.style.width = 90f;
                if (left) fade.style.left = 0f; else fade.style.right = 0f;
                fade.style.backgroundColor = new Color(GameColors.Background.r, GameColors.Background.g, GameColors.Background.b, 0.55f);
                window.Add(fade);
            }
            var marker = new VisualElement { pickingMode = PickingMode.Ignore };
            marker.style.position = Position.Absolute;
            marker.style.top = 4f;
            marker.style.bottom = 4f;
            marker.style.width = 4f;
            marker.style.left = Length.Percent(50f);
            marker.style.translate = new Translate(new Length(-2f), new Length(0f));
            marker.style.backgroundColor = GameColors.Accent;
            Ui.Radius(marker, 2f);
            window.Add(marker);
            _spinWindow = window;
            _spinStrip = strip;
            window.RegisterCallback<GeometryChangedEvent>(_ => ApplySpin());
            return window;
        }

        /// <summary>Сдвиг ленты для текущего времени; щелчок звука, когда под чертой новая карточка.</summary>
        void ApplySpin()
        {
            if (_spinWindow == null || _spinStrip == null) return;
            float width = _spinWindow.layout.width;
            if (float.IsNaN(width) || width < 50f) return;
            float t = _spinActive ? Mathf.Clamp01(_spinTime / Mathf.Max(0.01f, _spinDuration)) : 1f;
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            float final = width / 2f - (SpinWinner * SpinStep + SpinCard / 2f + _spinJitter);
            float offset = final * ease;
            _spinStrip.style.translate = new Translate(new Length(offset), new Length(0f));
            int under = Mathf.FloorToInt((width / 2f - offset) / SpinStep);
            if (_spinActive && under != _spinTicked)
            {
                if (_spinTicked >= 0) MenuButton.Hovered?.Invoke();
                _spinTicked = under;
            }
        }

        void TickContainers(float dt)
        {
            if (!_spinActive) return;
            _spinTime += dt;
            ApplySpin();
            // Контейнер, который открываем, подрагивает, пока крутится лента.
            if (_spinCrate != null)
            {
                float shake = Mathf.Sin(_spinTime * 38f) * 4f * (1f - Mathf.Clamp01(_spinTime / _spinDuration));
                _spinCrate.style.rotate = new Rotate(Angle.Degrees(shake));
            }
            if (_spinTime >= _spinDuration) FinishSpin(true);
        }

        void FinishSpin(bool rebuild)
        {
            if (!_spinActive) return;
            _spinActive = false;
            if (_lastResult != null)
                _status = "";
            Ui.ButtonClicked?.Invoke();
            if (rebuild) Rebuild();
        }

        VisualElement ResultCard(PlayerProfile profile, ContainerResult result)
        {
            var item = result.Item;
            var color = Rarity.ColorOf(item.Level);
            var card = Card(16f);
            card.style.flexDirection = FlexDirection.Row;
            card.style.alignItems = Align.Center;
            card.style.marginBottom = 12f;
            Ui.Border(card, 2f, color);
            var big = LootCard(profile, item, 150f);
            big.style.marginRight = 16f;
            if (!Ui.ReducedMotion) _pulsing.Add(big);
            card.Add(big);

            var side = Ui.Column();
            side.style.minWidth = 0;
            side.style.flexGrow = 1f;
            side.style.flexShrink = 1f;
            side.Add(Ui.Text(LocalizationService.Get(result.Duplicate ? "profile.containers.duplicate" : "profile.containers.received"), 14f, Theme.TextDim, true));
            side.Add(Ui.Text(item.DisplayName, 24f, color, true));
            var tags = Ui.Row();
            tags.style.flexWrap = Wrap.Wrap;
            tags.style.marginTop = 4f;
            tags.style.alignItems = Align.Center;
            tags.Add(Rarity.Tag(item.Level));
            var kindLabel = Ui.Text(item.KindTitle, 12f, Theme.TextDim);
            kindLabel.style.marginLeft = 8f;
            tags.Add(kindLabel);
            if (item.Exclusive)
            {
                var exclusive = Ui.Text(LocalizationService.Get("profile.containers.exclusive_upper"), 10f, GameColors.Warning, true);
                exclusive.style.marginLeft = 8f;
                tags.Add(exclusive);
            }
            side.Add(tags);
            if (result.Duplicate)
                side.Add(Caption(string.Format(LocalizationService.Get("profile.containers.refund"), result.Refund), 13f, GameColors.Accent, 0f, 6f));

            var buttons = Ui.Row();
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.marginTop = 10f;
            if (Containers.Owns(profile, item))
            {
                bool worn = Containers.IsEquipped(profile, item);
                var wear = Btn(LocalizationService.Get(worn ? "profile.containers.equipped" : "profile.containers.equip"), () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile || !AppearanceSaved(Containers.Equip(profile, item))) return;
                    if (item.Citizen != null || item.Gear != null) CitizenChanged?.Invoke(PixelCitizen.Selected(profile));
                    _status = item.DisplayName;
                    _setupChanged?.Invoke();
                    Rebuild();
                }, ButtonKind.Secondary, 14f);
                Ui.SetEnabled(wear, !worn);
                wear.style.marginRight = 8f;
                buttons.Add(wear);
            }
            if (item.Citizen != null && Containers.Owns(profile, item))
            {
                var customize = Btn(CitizenText("customize"), () =>
                {
                    if (_content.Contains(card) && Profiles.Active == profile) OpenCitizenGallery(item.Citizen, customize: true);
                }, ButtonKind.Secondary, 14);
                customize.style.marginRight = 8;
                buttons.Add(customize);
            }
            var again = Btn(CaseText("inspect"), () =>
            {
                if (_content.Contains(card) && Profiles.Active == profile) InspectCase(result.Container);
            }, ButtonKind.Secondary, 14);
            buttons.Add(again);
            side.Add(buttons);
            card.Add(side);
            return card;
        }

        /// <summary>Сколько собрано по редкостям и из эксклюзивов.</summary>
        VisualElement CollectionCard(PlayerProfile profile)
        {
            var pool = Containers.Pool(profile);
            var card = Card(16f);
            card.Add(Ui.Text(LocalizationService.Get("profile.containers.collection"), 16f, Theme.Text, true));
            card.Add(Caption(LocalizationService.Get("profile.containers.collection_detail"), 12f, Theme.TextDim, 0f, 2f));
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = 8f;
            void Counter(string caption, Color color, int have, int total)
            {
                var box = Ui.Column();
                box.style.width = 150f;
                box.style.marginRight = 10f;
                box.style.marginBottom = 6f;
                box.Add(Ui.Text(caption, 14f, color, true));
                box.Add(Ui.Text(string.Format(LocalizationService.Get("profile.containers.out_of"), have, total), 16f, Theme.Text, true));
                var bar = Ui.Box();
                bar.style.height = 6f;
                bar.style.marginTop = 4f;
                bar.style.backgroundColor = GameColors.Background;
                Ui.Radius(bar, 3f);
                var fill = Ui.Box();
                fill.style.height = 6f;
                fill.style.width = Length.Percent(total > 0 ? 100f * have / total : 0f);
                fill.style.backgroundColor = color;
                Ui.Radius(fill, 3f);
                bar.Add(fill);
                box.Add(bar);
                row.Add(box);
            }
            for (int i = 0; i < 4; i++)
            {
                var items = pool.Where(x => (int)x.Level == i).ToList();
                if (items.Count == 0) continue;
                Counter(LocalizationService.GetOrFallback("rarity.plural." + i, Containers.RarityNames[i]), Rarity.ColorOf((Rarity.Level)i), items.Count(x => Containers.Owns(profile, x)), items.Count);
            }
            var exclusives = pool.Where(x => x.Exclusive).ToList();
            Counter(LocalizationService.Get("profile.containers.exclusive"), GameColors.Warning, exclusives.Count(x => Containers.Owns(profile, x)), exclusives.Count);
            card.Add(row);
            return card;
        }

        /// <summary>Карточка вещи: полоса редкости сверху, картинка (персонаж в этой вещи, эмблема, титул или рамка), имя.</summary>
        VisualElement LootCard(PlayerProfile profile, LootItem item, float width)
        {
            var color = Rarity.ColorOf(item.Level);
            var card = Ui.Column();
            card.pickingMode = PickingMode.Ignore;
            card.style.width = width;
            card.style.height = width;
            card.style.flexShrink = 0f;
            card.style.alignItems = Align.Center;
            card.style.justifyContent = Justify.SpaceBetween;
            card.style.backgroundColor = ProfileBlue;
            Ui.Radius(card, 3f);
            Ui.Padding(card, 6f, 4f);
            Ui.Border(card, 1f, new Color(color.r, color.g, color.b, 0.7f));
            card.style.borderTopWidth = 5f;
            card.style.borderTopColor = color;

            var art = Ui.Column();
            art.style.flexGrow = 1f;
            art.style.justifyContent = Justify.Center;
            art.style.alignItems = Align.Center;
            if (item.Citizen != null)
            {
                var figure = new CitizenPortrait(width * .43f);
                figure.Set(item.Citizen.Saved(profile));
                art.Add(figure);
            }
            else if (item.Gear != null)
            {
                var preview = new CitizenPortrait(width * .43f);
                preview.Set(PixelCitizen.Selected(profile).WithAccessory(item.Gear));
                art.Add(preview);
            }
            else if (item.Style.Kind == ShopKind.Emblem)
            {
                var badge = new ProfileBadge(width * 0.36f);
                badge.Set(item.Id, GameColors.Warning);
                art.Add(badge);
            }
            else if (item.Style.Kind == ShopKind.Title)
            {
                var title = Ui.Text(item.DisplayName, Mathf.Max(11f, width * 0.11f), GameColors.Warning, true);
                title.style.whiteSpace = WhiteSpace.Normal;
                title.style.unityTextAlign = TextAnchor.MiddleCenter;
                art.Add(title);
            }
            else
            {
                var swatch = Ui.Box();
                swatch.style.width = width * 0.78f;
                swatch.style.height = width * 0.24f;
                swatch.style.backgroundColor = GameColors.Background;
                Ui.Radius(swatch, 8f);
                Ui.Border(swatch, 3f, Profiles.FrameColor(item.Id));
                art.Add(swatch);
            }
            card.Add(art);
            var name = Ui.Text(item.DisplayName, width >= 140f ? 13f : 11f, Theme.Text, true);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.whiteSpace = WhiteSpace.Normal;
            card.Add(name);
            return card;
        }
    }
}
