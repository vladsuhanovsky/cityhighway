using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Tab = CityHighways.Presentation.ProfileSection;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Profile overview, citizens, collection, achievements and mastery; wallet and style remain accessible from overview.
    /// Профиль привязан к имени игрока: игрок с таким именем в «Новой игре» получает его оформление и пополняет кошелёк.
    /// </summary>
    public sealed partial class MenuProfilePage
    {
        static bool IsEnglish => LocalizationService.Language == "en";
        enum AchievementFilter { All, Active, Done }
        internal enum StyleFilter { All, Owned, Affordable, Rewards, Equipped }

        readonly GameSetup _setup;
        readonly Action _back;
        readonly Action _setupChanged;
        readonly Action _showStats;
        internal Func<ProfileJournal> ReadJournal;
        internal Action<GameMode> OpenPersonalHistory;
        bool _showExperience;
        readonly Button _walletButton;
        int _shownBalance;
        bool _refreshPrices;
        PlayerProfile _shownProfile;
        readonly Label _title;
        readonly Dictionary<Tab, (VisualElement button, MenuIcon icon, Label label)> _tabButtons = new Dictionary<Tab, (VisualElement, MenuIcon, Label)>();
        readonly ScrollView _scroll;
        readonly Dictionary<Tab, float> _tabOffsets = new Dictionary<Tab, float>();
        int _scrollRevision;
        bool _restoringTab;
        static float ContentHeight => InterfaceLayout.ProfileContentHeight;
        readonly VisualElement _content;
        readonly Label _statusLabel;
        readonly UnityEngine.UIElements.Button _idChip;
        Tab _tab = Tab.Overview;
        string _status = "";

        string _citizenQuery = "";

        // Достижения
        string _achievementQuery = "";
        AchievementFilter _achievementFilter = AchievementFilter.All;
        bool _sortByReward;
        readonly HashSet<string> _celebrating = new HashSet<string>();

        // Кошелёк
        string _historyFilter = "all", _walletQuery = "";
        int _walletPage;

        // Стиль
        StyleFilter _styleFilter = StyleFilter.All;
        readonly Dictionary<ShopKind, ShopItem> _stylePreview = new Dictionary<ShopKind, ShopItem>();
        string _styleQuery = "";
        bool _styleCompare;
        bool _stylePriceOrder;

        // Анимации текущей вкладки
        readonly List<AnimatedFrame> _frames = new List<AnimatedFrame>();
        readonly List<VisualElement> _pulsing = new List<VisualElement>();
        float _time;

        public VisualElement Root { get; }

        static readonly Color ProfileSurface = new Color32(20, 39, 62, 250);
        static readonly Color ProfileBlue = new Color32(34, 73, 113, 255);
        static readonly Color ProfileHover = new Color32(45, 99, 150, 255);
        static readonly Color ProfileRed = new Color32(204, 37, 64, 255);
        static readonly Color ProfileMuted = new Color32(186, 208, 228, 255);
        int _overviewPane, _collectionPane;
        bool _customize;
        ContainerKind _casePreview;
        int _caseTier;

        void ProfileSections(PlayerProfile profile, bool collection, params string[] labels)
        {
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 8;
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                bool selected = (collection ? _collectionPane : _overviewPane) == index;
                string id = "gamepad-profile-section-" + labels[i];
                var button = Chip(LocalizationService.Get("profile.nav." + labels[i]), selected, () =>
                {
                    if (!_content.Contains(row) || Profiles.Active != profile || selected) return;
                    if (collection)
                    {
                        if (_spinActive) FinishSpin(false);
                        _collectionPane = index;
                        _casePreview = null;
                    }
                    else _overviewPane = index;
                    _status = "";
                    RefreshProfileSection(id);
                });
                button.name = id;
                button.style.flexGrow = 1;
                row.Add(button);
            }
            _content.Add(row);
        }

        void RefreshProfileSection(string id)
        {
            Rebuild();
            _scroll.scrollOffset = Vector2.zero;
            var button = _content.Q<VisualElement>(id);
            button?.schedule.Execute(() =>
            {
                if (button.panel != null && _content.Contains(button)) button.Focus();
            });
        }

        public MenuProfilePage(GameSetup setup, Action back, Action setupChanged, Action showStats = null)
        {
            _setup = setup;
            _back = back;
            _setupChanged = setupChanged;
            _showStats = showStats;
            // Своя подложка страницы в палитре профиля (GameColors) поверх приглушённого города.
            Root = Ui.Column();
            Root.style.minHeight = 0f;
            Root.style.flexShrink = 1f;
            Root.style.backgroundColor = (Color)new Color32(10, 23, 43, 246);
            Ui.Radius(Root, 5f);
            Ui.Border(Root, 2, new Color32(53, 89, 128, 255));
            Ui.Padding(Root, 16f, 18f);

            var backButton = Btn(LocalizationService.Get("menu.profile.001"), () => _back(), ButtonKind.Ghost, 15f);
            _title = Ui.Text(LocalizationService.Get("menu.profile.002"), 29f, Theme.Gold, true);
            var header = MenuSectionHeader.Build(backButton, _title, MenuIcon.Glyph.Person);
            // ID игрока — тот же, что у профиля в Steam (по нему профиль хранится на сервере).
            _idChip = Ui.Button("", () =>
            {
                var id = Profiles.Active.PlatformId;
                if (id.Length == 0) return;
                GUIUtility.systemCopyBuffer = Profiles.Active.steamId;
                _status = LocalizationService.Get("menu.profile.003");
                Rebuild();
            }, GameColors.Button, GameColors.ButtonHover, Theme.TextDim, 12f);
            _idChip.style.marginLeft = 14f;
            _idChip.style.minHeight = 28f;
            Ui.Padding(_idChip, 3f, 10f);
            _idChip.tooltip = LocalizationService.Get("menu.profile.004");
            header.Add(_idChip);
            _idChip.style.marginRight = 10f;
            _walletButton = Btn("", () => Navigate(Tab.Wallet), ButtonKind.Secondary, 14f);
            _walletButton.name = "profile-wallet";
            header.Add(_walletButton);
            Root.Add(header);
            _statusLabel = Ui.Text("", 14f, GameColors.Accent);
            _statusLabel.style.whiteSpace = WhiteSpace.Normal;
            Root.Add(_statusLabel);

            // Вкладки вместо длинной прокрутки.
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            tabs.style.flexShrink = 0f;
            tabs.style.marginBottom = 8f;
            AddTab(tabs, Tab.Overview, MenuIcon.Glyph.Person, LocalizationService.Get("profile.v2.overview"));
            AddTab(tabs, Tab.Wardrobe, MenuIcon.Glyph.Palette, LocalizationService.Get("citizen.gallery"));
            AddTab(tabs, Tab.Collection, MenuIcon.Glyph.Box, LocalizationService.Get("profile.v2.collection"));
            AddTab(tabs, Tab.Achievements, MenuIcon.Glyph.Trophy, LocalizationService.Get("menu.profile.006"));
            AddTab(tabs, Tab.Mastery, MenuIcon.Glyph.Cap, LocalizationService.Get("menu.profile.010"));
            Root.Add(tabs);

            _scroll = new ScrollView(ScrollViewMode.Vertical);
            // Высота у всех вкладок одна (как у «Достижений» и «Кошелька»): страница не прыгает при переключении,
            // короткие вкладки просто оставляют место снизу, длинные прокручиваются.
            _scroll.style.height = ContentHeight;
            _scroll.style.maxHeight = ContentHeight;
            _scroll.style.minHeight = 0f;
            _scroll.style.flexShrink = 1f;
            Ui.StyleScroller(_scroll);
            Root.Add(_scroll);
            _content = Ui.Column();
            _content.style.flexShrink = 0;
            _content.style.minWidth = 0;
            _scroll.Add(_content);

            Rebuild();
        }

        void Navigate(Tab section)
        {
            _confirmCitizen = null;
            if (section == Tab.Wardrobe)
            {
                _previewCitizen = null;
                if (section == _tab) Rebuild();
            }
            if (section == _tab)
            {
                ++_scrollRevision;
                _restoringTab = false;
                _scroll.scrollOffset = Vector2.zero;
                return;
            }
            if (!_restoringTab) _tabOffsets[_tab] = _scroll.scrollOffset.y;
            _tab = section;
            _status = "";
            Rebuild();
            _tabOffsets.TryGetValue(section, out float y);
            int revision = ++_scrollRevision;
            _restoringTab = true;
            _scroll.schedule.Execute(() =>
            {
                if (revision != _scrollRevision) return;
                _restoringTab = false;
                _scroll.scrollOffset = new Vector2(0, Mathf.Clamp(y, 0, Mathf.Max(0, _scroll.verticalScroller.highValue)));
            });
        }

        void AddTab(VisualElement row, Tab tab, MenuIcon.Glyph glyph, string caption)
        {
            var button = Btn("", () =>
            {
                if (tab == Tab.Achievements && _tab != tab)
                {
                    _achievementQuery = "";
                    _achievementFilter = AchievementFilter.All;
                }
                Navigate(tab);
            }, ButtonKind.Secondary, 14f);
            button.name = "profile-tab-" + tab.ToString().ToLowerInvariant();
            button.tooltip = caption;
            button.style.flexDirection = FlexDirection.Row;
            button.style.alignItems = Align.Center;
            button.style.justifyContent = Justify.Center;
            button.style.flexGrow = 1f;
            button.style.flexBasis = 154f;
            button.style.marginBottom = 4f;
            button.style.minWidth = 0f;
            button.style.marginRight = tab == Tab.Mastery ? 0f : 6f;
            button.style.minHeight = 44f;
            Ui.Padding(button, 4f, 6f);
            var icon = new MenuIcon(glyph, 18f, Theme.Text);
            icon.pickingMode = PickingMode.Ignore;
            icon.style.flexShrink = 0f;
            icon.style.marginRight = 5f;
            button.Add(icon);
            var label = Ui.Text(caption, 14f, Theme.Text, true);
            label.pickingMode = PickingMode.Ignore;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 1f;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.Add(label);
            button.RegisterCallback<PointerEnterEvent>(_ => { if (ProfileNavigation.Primary(_tab) == tab) StyleTabs(); });
            button.RegisterCallback<FocusInEvent>(_ => { if (ProfileNavigation.Primary(_tab) == tab) StyleTabs(); });
            button.RegisterCallback<PointerLeaveEvent>(_ => StyleTabs());
            button.RegisterCallback<FocusOutEvent>(_ => StyleTabs());
            _tabButtons[tab] = (button, icon, label);
            row.Add(button);
        }

        void StyleTabs()
        {
            foreach (var pair in _tabButtons)
            {
                bool active = pair.Key == ProfileNavigation.Primary(_tab);
                var ink = Theme.Text;
                pair.Value.button.style.backgroundColor = active ? ProfileRed : ProfileBlue;
                pair.Value.button.style.borderBottomColor = active ? Theme.Gold : Theme.Line;
                pair.Value.button.style.borderBottomWidth = 3;
                pair.Value.icon.SetColor(ink);
                pair.Value.label.style.color = ink;
            }
        }

        public void Rebuild()
        {
            // Ушли с вкладки посреди открытия — вещь уже выдана, рулетку просто досматривать не нужно.
            var profile = Profiles.Active;
            if (_shownProfile != profile)
            {
                _shownProfile = profile;
                _showExperience = false;
                _previewCitizen = _confirmCitizen = null;
                _citizenFilter = 0;
                _portraitStill = _portraitLeft = _comparePortraits = false;
                _stageLight = 0;
                _showStreet = _followOutfit = false;
                _districtClock = _districtFrame = 0;
                _weather = "clear";
                _streetClock = _streetFrame = 0;
                _showPresets = _showGreetings = _showProgress = _missingOnly = _showLooks = false;
                _progressTrack = CitizenTrack.Levels;
                _pendingGreeting = _previewGreeting = null;
                ++_scrollRevision;
                _restoringTab = false;
                _tabOffsets.Clear();
                _achievementQuery = _walletQuery = "";
                _historyFilter = "all";
                _walletPage = 0;
                _achievementFilter = AchievementFilter.All;
                _sortByReward = false;
                _scroll.scrollOffset = Vector2.zero;
                _citizenQuery = "";
                _stylePreview.Clear();
                _styleFilter = StyleFilter.All;
                _styleQuery = "";
                _styleCompare = _stylePriceOrder = false;
                _spinActive = false;
                _spinItems = null;
                _lastResult = null;
                _overviewPane = _collectionPane = 0;
                _casePreview = null;
                _pendingReward = null;
                _inventoryQuery = "";
                _inventoryTier = -1;
                _inventoryState = InventoryState.All;
                _customize = _masteryActiveOnly = _masteryRoles = false;
                _masteryKind = CityHighways.Core.CharacterKind.None;
                _spinCrate = null;
            }
            if (_tab != Tab.Collection) FinishSpin(false);
            _title.text = LocalizationService.Get("menu.profile.012") + profile.name;
            _title.tooltip = _title.text;
            _title.enableRichText = false;
            _title.style.overflow = Overflow.Hidden;
            _title.style.textOverflow = TextOverflow.Ellipsis;
            _title.style.whiteSpace = WhiteSpace.NoWrap;
            _title.style.minWidth = 0;
            _title.style.flexShrink = 1;
            _idChip.text = profile.IsSteam ? $"ID Steam: {profile.steamId}" : "";
            Ui.Show(_idChip, profile.IsSteam);
            _statusLabel.text = _status;
            Ui.Show(_statusLabel, !string.IsNullOrEmpty(_status));
            StyleTabs();
            _walkingPreview = _comparisonPreview = null;
            _streetPreview = _districtArt = null;
            _comparison = null;
            _content.Clear();
            _frames.Clear();
            _pulsing.Clear();
            switch (_tab)
            {
                case Tab.Overview: OverviewTab(profile); break;
                case Tab.Wardrobe: CitizenGallery(profile); break;
                case Tab.Achievements: AchievementsTab(profile); break;
                case Tab.Wallet: AddOverviewReturn(); WalletTab(profile); break;
                case Tab.Style: AddOverviewReturn(); StyleTab(profile); break;
                case Tab.Collection: ContainersTab(profile); break;
                case Tab.Mastery: MasteryTab(profile); break;
                default: OverviewTab(profile); break;
            }
            UpdateBalance(profile);
            _refreshPrices = false;
            // В прокрутке блоки не должны сжиматься: иначе заголовки наезжают на содержимое.
            NoShrink(_content);
        }

        void UpdateBalance(PlayerProfile profile)
        {
            _shownBalance = profile.wallet;
            _walletButton.text = string.Format(LocalizationService.Get("profile.containers.wallet"), _shownBalance);
        }

        /// <summary>Анимации вкладки: прогулка персонажа, рамки, «пульс» новых достижений.</summary>
        public void Tick(float dt)
        {
            // A cloud credit can arrive while a name or search field is being edited.
            if (_shownProfile != null && _shownBalance != _shownProfile.wallet)
            {
                UpdateBalance(_shownProfile);
                _refreshPrices = _tab == Tab.Wallet || _tab == Tab.Collection ||
                    _tab == Tab.Wardrobe || _tab == Tab.Style;
            }
            if (_refreshPrices && !_spinActive)
            {
                var focus = Root.panel?.focusController?.focusedElement as VisualElement;
                if (focus == null || !Root.Contains(focus) ||
                    (!(focus is TextField) && focus.GetFirstAncestorOfType<TextField>() == null))
                    Rebuild();
            }
            if (_tab == Tab.Overview && !ReferenceEquals(_visibleConflict, CloudProfiles.ConflictFor(_shownProfile)))
            {
                int tab = _comparison?.SelectedTab ?? 0;
                bool updated = _comparison != null && CloudProfiles.LastCheck == CloudProfiles.CheckState.Updated;
                _nextComparisonTab = updated ? tab : 0;
                Rebuild();
                if (_visibleConflict != null) _scroll.scrollOffset = Vector2.zero;
                if (updated) _comparison?.Q<Button>("gamepad-cloud-tab-" + tab)?.Focus();
            }
            _comparison?.ShowCheck(CloudProfiles.LastCheck);
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            _time += dt;
            TickStreet(dt);
            TickDistrict(dt);
            if (_previewGreeting != null && _time - _greetingStart < PixelCitizen.GreetingDuration &&
                _tab == Tab.Wardrobe && !Ui.ReducedMotion)
            {
                _walkingPreview?.Greet(_previewGreeting, _time - _greetingStart);
                _comparisonPreview?.Greet(_previewGreeting, _time - _greetingStart);
            }
            else
            {
                _previewGreeting = null;
                _walkingPreview?.Walk(_time);
                _comparisonPreview?.Walk(_time);
            }
            if (_tab == Tab.Collection) TickContainers(dt);
            foreach (var frame in _frames) frame.Tick(dt);
            float pulse = 1f + 0.03f * Mathf.Sin(_time * 5f);
            foreach (var element in _pulsing) element.style.scale = new Scale(new Vector3(pulse, pulse, 1f));
        }

        // ================================================================== Персонаж

        MenuSearchBar CitizenSearch(Action<string> update)
        {
            var search = new MenuSearchBar("citizen-search", CitizenText("search"), _citizenQuery, update);
            search.style.maxWidth = Length.Percent(100f);
            search.style.marginTop = 8;
            return search;
        }

        bool AppearanceSaved(string error)
        {
            if (error == null) return true;
            _stylePreview.Clear();
            _styleCompare = false;
            _status = error;
            Rebuild();
            return false;
        }

        // Give wrapped text a real width before Yoga measures the height of each line.
        // Equal-width cells stretch within that line, even with missing actions or a short last row.
        internal sealed class ProfileGrid : VisualElement
        {
            readonly int _limit;
            int _columns;
            internal static int Columns(float width, int limit) =>
                Math.Max(1, Math.Min(limit, (int)(width / 268f)));

            internal ProfileGrid(string id, int limit)
            {
                _limit = limit;
                name = id;
                style.flexDirection = FlexDirection.Row;
                style.flexWrap = Wrap.Wrap;
                style.alignItems = Align.Stretch;
                style.alignContent = Align.FlexStart;
                style.flexShrink = 0;
                style.minWidth = 0;
                RegisterCallback<GeometryChangedEvent>(e =>
                {
                    int columns = Columns(e.newRect.width, _limit);
                    if (columns == _columns) return;
                    _columns = columns;
                    foreach (var cell in Children()) SizeCell(cell);
                });
            }

            void SizeCell(VisualElement cell)
            {
                // Leave a subpixel allowance so that the last third never wraps on rounding.
                cell.style.width = Length.Percent(99.99f / Math.Max(1, _columns));
            }

            internal VisualElement AddCard(VisualElement card)
            {
                var cell = Ui.Column();
                cell.style.flexShrink = 0;
                cell.style.minWidth = 0;
                cell.style.paddingRight = 10;
                cell.style.paddingBottom = 10;
                card.style.flexGrow = 1;
                card.style.minWidth = 0;
                card.style.flexShrink = 0;
                cell.Add(card);
                SizeCell(cell);
                Add(cell);
                return cell;
            }
        }

        void AchievementsTab(PlayerProfile profile)
        {
            int done = Achievements.All.Count(a => Achievements.Unlocked(profile, a));
            int rewardTaken = Achievements.All.Where(a => Achievements.Unlocked(profile, a)).Sum(a => a.Reward);

            var top = Ui.Row();
            top.style.alignItems = Align.Stretch;
            top.style.marginBottom = 12f;
            var summary = Card(14f);
            top.style.flexWrap = Wrap.Wrap;
            summary.style.flexBasis = 300;
            summary.style.marginBottom = 6;
            summary.style.marginRight = 12f;
            summary.Add(Ui.Text((IsEnglish ? $"Unlocked {done} of {Achievements.All.Count}" : $"Открыто {done} из {Achievements.All.Count}"), 20f, Theme.Text, true));
            var bar = new ProgressBar(260f, 8f, GameColors.Accent);
            bar.style.maxWidth = Length.Percent(100);
            bar.Set(done / (float)Mathf.Max(1, Achievements.All.Count));
            bar.style.marginTop = 8f;
            summary.Add(bar);
            summary.Add(Caption((IsEnglish ? $"Rewards earned: {rewardTaken} influence" : $"Получено наград: {rewardTaken} влияния"), 13f, Theme.TextDim, 0f, 6f));
            top.Add(summary);

            var task = Achievements.Today;
            bool todayDone = profile.dailyDone == Achievements.DateKey(DateTime.Now);
            var daily = Card(14f);
            daily.style.flexGrow = 1f;
            daily.style.flexBasis = 300;
            daily.style.marginBottom = 6;
            Ui.Border(daily, 2f, todayDone ? Theme.Line : GameColors.Accent);
            daily.Add(Ui.Text(LocalizationService.Get("menu.profile.032"), 13f, GameColors.Accent, true));
            var challenge = Ui.Text(task.Title, 17f, Theme.Text, true);
            challenge.style.whiteSpace = WhiteSpace.Normal;
            daily.Add(challenge);
            daily.Add(Caption(todayDone ? LocalizationService.Get("menu.profile.033") : (IsEnglish ? $"Reward: +{Achievements.DailyReward} influence · completed: {profile.dailyTotal}" : $"Награда: +{Achievements.DailyReward} влияния · выполнено всего: {profile.dailyTotal}"),
                13f, todayDone ? GameColors.Success : Theme.TextDim, 0f, 4f));
            top.Add(daily);
            _content.Add(top);

            // Фильтры и сортировка.
            var controls = Ui.Row();
            controls.style.marginBottom = 10f;
            controls.Add(Chip(LocalizationService.Get("menu.profile.034"), _achievementFilter == AchievementFilter.All, () => { _achievementFilter = AchievementFilter.All; Rebuild(); }));
            controls.Add(Chip(LocalizationService.Get("menu.profile.035"), _achievementFilter == AchievementFilter.Active, () => { _achievementFilter = AchievementFilter.Active; Rebuild(); }));
            controls.Add(Chip(LocalizationService.Get("menu.profile.036"), _achievementFilter == AchievementFilter.Done, () => { _achievementFilter = AchievementFilter.Done; Rebuild(); }));
            var space = Ui.Box();
            space.style.flexGrow = 1f;
            controls.Add(space);
            controls.Add(Caption(LocalizationService.Get("menu.profile.037"), 13f, Theme.TextDim, 8f));
            controls.Add(Chip(LocalizationService.Get("menu.profile.038"), !_sortByReward, () => { _sortByReward = false; Rebuild(); }));
            controls.Add(Chip(LocalizationService.Get("menu.profile.039"), _sortByReward, () => { _sortByReward = true; Rebuild(); }));
            _content.Add(controls);

            controls.style.flexWrap = Wrap.Wrap;
            var tools = Ui.Row();
            tools.style.alignItems = Align.Center;
            tools.style.marginBottom = 8f;
            tools.style.flexWrap = Wrap.Wrap;
            var query = Field(_achievementQuery, 96);
            query.style.flexBasis = 275;
            query.name = "achievement-search";
            query.label = LocalizationService.Get("profile.goal.search");
            query.style.flexGrow = 1;
            query.style.minWidth = 0;
            tools.Add(query);
            var count = Ui.Text("", 13, Theme.TextDim);
            count.style.marginLeft = count.style.marginRight = 10;
            tools.Add(count);
            var clear = Btn(LocalizationService.Get("menu.stats.clear"), () => query.value = "", ButtonKind.Secondary, 13f);
            tools.Add(clear);
            _content.Add(tools);
            var sections = new List<Action>();
            int visible = 0, total = 0;
            bool anyNew = false;
            foreach (var category in Achievements.Categories)
            {
                var items = Achievements.All.Where(a => Achievements.CategoryOf(a) == category).Where(a =>
                {
                    bool unlocked = Achievements.Unlocked(profile, a);
                    return _achievementFilter == AchievementFilter.All || (_achievementFilter == AchievementFilter.Done) == unlocked;
                }).ToList();
                if (items.Count == 0) continue;
                items = _sortByReward
                    ? items.OrderByDescending(a => a.Reward).ToList()
                    : items.OrderByDescending(a => Fraction(profile, a)).ThenByDescending(a => a.Reward).ToList();
                int openedHere = items.Count(a => Achievements.Unlocked(profile, a));
                var title = Ui.SectionTitle(string.Format(LocalizationService.Get("profile.achievement.category_format"), AchievementCategoryLabel(category), openedHere, items.Count));
                title.style.marginTop = 4f;
                _content.Add(title);
                var grid = new ProfileGrid("achievement-grid", 4);
                var cards = new List<(VisualElement cell, string text, bool earned)>();
                string group = AchievementCategoryLabel(category);
                foreach (var achievement in items)
                {
                    var card = AchievementCard(profile, achievement, out bool fresh);
                    var cell = grid.AddCard(card);
                    cards.Add((cell, $"{group} {achievement.Title} {achievement.Description}", Achievements.Unlocked(profile, achievement)));
                    anyNew |= fresh;
                }
                _content.Add(grid);
                total += cards.Count;
                sections.Add(() =>
                {
                    int matches = 0, earned = 0;
                    foreach (var item in cards)
                    {
                        bool show = MatchesGoal(item.text, _achievementQuery);
                        Ui.Show(item.cell, show);
                        if (!show) continue;
                        matches++;
                        if (item.earned) earned++;
                    }
                    visible += matches;
                    Ui.Show(title, matches > 0);
                    Ui.Show(grid, matches > 0);
                    title.text = string.Format(LocalizationService.Get("profile.achievement.category_format"), group, earned, matches);
                });
            }
            var empty = Ui.Text(LocalizationService.Get("menu.stats.no_results"), 14, Theme.TextDim);
            _content.Add(empty);
            void FilterGoals()
            {
                visible = 0;
                foreach (var update in sections) update();
                count.text = $"{visible} / {total}";
                Ui.Show(empty, visible == 0);
                Ui.SetEnabled(clear, _achievementQuery.Length > 0);
            }
            query.RegisterValueChangedCallback(e =>
            {
                if (!_content.Contains(query) || Profiles.Active != profile) return;
                _scroll.scrollOffset = Vector2.zero;
                _achievementQuery = e.newValue ?? "";
                FilterGoals();
            });
            FilterGoals();
            if (anyNew) Profiles.Save();
        }

        static string AchievementCategoryLabel(string category)
        {
            switch (category)
            {
                case "Контракты": return LocalizationService.Get("profile.achievement.category.contracts");
                case "Стройка": return LocalizationService.Get("profile.achievement.category.construction");
                case "Победы": return LocalizationService.Get("profile.achievement.category.victories");
                case "Проезд и политика": return LocalizationService.Get("profile.achievement.category.tolls");
                case "Логистика": return LocalizationService.Get("profile.achievement.category.logistics");
                case "Коллекции": return LocalizationService.Get("profile.achievement.category.collections");
                default: return category;
            }
        }

        internal static bool MatchesGoal(string text, string query) =>
            (text ?? "").IndexOf((query ?? "").Trim(), StringComparison.OrdinalIgnoreCase) >= 0;

        internal static Achievement NextGoal(PlayerProfile profile, IEnumerable<Achievement> goals) =>
            goals.Where(a => (a.Id == profile.pinnedAchievement || (a.Cumulative && a.Target > 0)) &&
                              !Achievements.Unlocked(profile, a))
                .OrderByDescending(a => a.Id == profile.pinnedAchievement)
                .ThenByDescending(a => Fraction(profile, a)).ThenByDescending(a => a.Reward).FirstOrDefault();

        void OpenGoal(Achievement goal)
        {
            _achievementFilter = AchievementFilter.Active;
            _achievementQuery = goal.Title;
            _tabOffsets[Tab.Achievements] = 0;
            Navigate(Tab.Achievements);
        }

        void GoalButton(VisualElement parent, PlayerProfile profile, Achievement achievement)
        {
            bool pinned = profile.pinnedAchievement == achievement.Id;
            string id = "gamepad-goal-pin-" + achievement.Id;
            var pin = Btn(LocalizationService.Get(pinned ? "profile.goal.unpin" : "profile.goal.pin"), () =>
            {
                if (!_content.Contains(parent) || Profiles.Active != profile || _shownProfile != profile) return;
                if (!Profiles.SetAchievementGoal(profile, pinned ? null : achievement.Id))
                {
                    _status = LocalizationService.Get("profile.goal.failed");
                    Rebuild();
                    return;
                }
                _status = "";
                var offset = _scroll.scrollOffset;
                Rebuild();
                var button = _content.Q<Button>(id);
                button?.schedule.Execute(() =>
                {
                    if (button.panel == null || !_content.Contains(button)) return;
                    _scroll.scrollOffset = offset;
                    button.Focus();
                    _scroll.ScrollTo(button);
                });
            }, pinned ? ButtonKind.Primary : ButtonKind.Secondary, 14);
            pin.name = id;
            pin.style.height = StyleKeyword.Auto;
            pin.style.minHeight = 38;
            pin.style.marginTop = 8;
            pin.style.whiteSpace = WhiteSpace.Normal;
            parent.Add(pin);
        }

        static float Fraction(PlayerProfile profile, Achievement achievement)
        {
            if (Achievements.Unlocked(profile, achievement)) return 1f;
            return achievement.Cumulative ? Achievements.ProgressOf(profile, achievement) / (float)Mathf.Max(1, achievement.Target) : 0f;
        }

        /// <summary>
        /// Карточка достижения: название, описание, полоска прогресса и награда. Только что открытое (ещё не видели)
        /// подсвечено бегущей золотой рамкой, «пульсирует» и помечено «НОВОЕ».
        /// </summary>
        VisualElement AchievementCard(PlayerProfile profile, Achievement achievement, out bool fresh)
        {
            bool unlocked = Achievements.Unlocked(profile, achievement);
            string seenMark = "seen:" + achievement.Id;
            fresh = unlocked && !profile.HasMark(seenMark);
            if (fresh)
            {
                profile.AddMark(seenMark);
                _celebrating.Add(achievement.Id);
            }
            bool celebrate = _celebrating.Contains(achievement.Id);

            var card = Ui.Column();
            card.name = "achievement-" + achievement.Id;
            card.AddToClassList("achievement-card");
            card.style.minHeight = 152;
            card.style.backgroundColor = unlocked ? ProfileBlue : ProfileSurface;
            Ui.Radius(card, 4f);
            Ui.Padding(card, 12f, 14f);
            Ui.Border(card, unlocked ? 2f : 1f, unlocked ? GameColors.Accent : Theme.Line);
            if (celebrate && !Ui.ReducedMotion)
            {
                var frame = new AnimatedFrame(4f);
                frame.SetColor(GameColors.Accent);
                card.Add(frame);
                _frames.Add(frame);
            }

            var head = Ui.Row();
            var name = Ui.Text(achievement.Title, 15f, unlocked ? GameColors.Accent : Theme.Text, true);
            name.style.flexGrow = 1f;
            name.style.flexShrink = 1f;
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.minWidth = 0;
            head.Add(name);
            if (celebrate)
            {
                var tag = Ui.Text(LocalizationService.Get("menu.profile.040"), 10f, GameColors.AccentText, true);
                tag.style.backgroundColor = GameColors.Warning;
                Ui.Radius(tag, 6f);
                Ui.Padding(tag, 2f, 6f);
                tag.style.marginRight = 6f;
                if (!Ui.ReducedMotion) _pulsing.Add(tag);
                head.Add(tag);
            }
            var reward = Ui.Number($"+{achievement.Reward}", 13f, unlocked ? Theme.TextDim : GameColors.Accent, true);
            reward.style.flexShrink = 0;
            reward.style.marginLeft = 4;
            head.Add(reward);
            card.Add(head);
            card.Add(Caption(achievement.Description, 12f, Theme.TextDim, 0f, 2f));

            int target = achievement.Cumulative ? achievement.Target : 1;
            int progress = unlocked ? target : achievement.Cumulative ? Achievements.ProgressOf(profile, achievement) : 0;
            var progressRow = Ui.Row();
            progressRow.style.marginTop = 8f;
            var bar = new ProgressBar(140f, 6f, unlocked ? GameColors.Success : GameColors.Accent);
            bar.style.flexShrink = 1;
            bar.style.minWidth = 0;
            bar.style.flexGrow = 1;
            bar.Set(progress / (float)Mathf.Max(1, target));
            progressRow.Add(bar);
            var count = Ui.Number($"{progress}/{target}", 12f, unlocked ? GameColors.Success : Theme.TextDim, true);
            count.style.marginLeft = 8f;
            progressRow.Add(count);
            card.Add(progressRow);
            if (unlocked) card.Add(Caption(LocalizationService.Get("menu.profile.041"), 11f, GameColors.Success, 0f, 4f));
            else
            {
                var exhibit = ProfileExhibition.All.FirstOrDefault(e => e.Achievement == achievement.Id);
                if (exhibit != null)
                    card.Add(Caption(string.Format(LocalizationService.Get("profile.goal.exhibit"),
                        LocalizationService.Get("profile.exhibit.item." + exhibit.Id)), 14, Theme.Gold, 0, 5));
                var space = Ui.Box();
                space.style.flexGrow = 1;
                card.Add(space);
                GoalButton(card, profile, achievement);
            }
            return card;
        }

        // ================================================================== Кошелёк

        internal static bool MatchesWallet(WalletEntry entry, string filter, string[] terms, string source, string note)
        {
            if (entry == null) return false;
            bool included = filter == "all" || (filter == "income" && entry.amount > 0) ||
                (filter == "spent" && entry.amount < 0) || entry.source == filter;
            return included && MenuSearchBar.Matches($"{entry.time} {source} {note} {entry.amount}", terms);
        }

        internal static string SourceTitle(string source)
        {
            switch (source)
            {
                case "game": return LocalizationService.Get("menu.profile.042");
                case "achievement": return LocalizationService.Get("menu.profile.006");
                case "daily": return LocalizationService.Get("menu.profile.043");
                case "shop": return LocalizationService.Get("menu.profile.044");
                case "clothing": return LocalizationService.Get("menu.profile.045");
                case "container": return LocalizationService.Get("menu.profile.009");
                case "admin": return LocalizationService.Get("menu.profile.046");
                case "mastery": return LocalizationService.Get("menu.profile.010");
                default: return LocalizationService.Get("menu.profile.047");
            }
        }

        /// <summary>
        /// Old wallet records store Russian free-text notes. Translate only when rendering:
        /// never rewrite historical profile JSON or IDs.
        /// </summary>
        static string WalletNote(WalletEntry entry)
        {
            string note = entry.note ?? "";
            if (LocalizationService.Language != "en" || note.Length == 0) return note;
            switch (note)
            {
                case "Остаток влияния с партии": return LocalizationService.Get("profile.history.game");
                case "Остаток влияния с партии · победа": return LocalizationService.Get("profile.history.game_win");
                case "Остаток влияния с партии магната": return LocalizationService.Get("profile.history.magnate");
                case "Остаток влияния с партии магната · победа": return LocalizationService.Get("profile.history.magnate_win");
            }
            if (entry.source == "achievement")
            {
                var achievement = Achievements.All.FirstOrDefault(a => a.OriginalTitle == note || a.Title == note);
                if (achievement != null) return achievement.Title;
            }
            if (entry.source == "daily")
            {
                var task = Achievements.DailyTasks.FirstOrDefault(a => a.OriginalTitle == note || a.Title == note);
                if (task != null) return task.Title;
            }
            if (entry.source == "shop" || entry.source == "container")
            {
                var item = Profiles.Catalog.FirstOrDefault(a => a.Name == note || a.DisplayName == note);
                if (item != null) return item.DisplayName;
                var container = Containers.Kinds.FirstOrDefault(a => a.Name == note || a.DisplayName == note);
                if (container != null) return container.DisplayName;
            }
            if (entry.source == "clothing")
            {
                foreach (var slot in CharacterCatalog.Slots)
                {
                    var item = CharacterCatalog.ItemsIn(slot).FirstOrDefault(a => a.name == note || a.DisplayName == note);
                    if (item != null) return item.DisplayName;
                }
            }
            if (entry.source == "mastery" && note.StartsWith("Мастерство · ", StringComparison.Ordinal))
            {
                foreach (var character in CityHighways.Core.Characters.All)
                {
                    var prefix = "Мастерство · " + CityHighways.Core.Characters.Title(character) + " · ";
                    if (!note.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var suffix = note.Substring(prefix.Length);
                    var names = new[] { "Знакомство", "Ученик", "Подмастерье", "Победитель", "Мастер" };
                    for (int i = 0; i < names.Length; i++)
                        if (suffix == names[i])
                            return string.Format(LocalizationService.Get("profile.history.mastery"),
                                CharacterLocalization.Title(character), LocalizationService.Get("mastery.node." + (i + 1) + ".title"));
                }
            }
            return note;
        }

        void WalletTab(PlayerProfile profile)
        {
            var history = profile.history?.Where(h => h != null).ToList() ?? new List<WalletEntry>();
            int income = history.Where(h => h.amount > 0).Sum(h => h.amount);
            int spent = -history.Where(h => h.amount < 0).Sum(h => h.amount);

            var top = Ui.Row();
            top.style.alignItems = Align.Stretch;
            top.style.marginBottom = 12f;

            var balance = Card(16f);
            balance.style.flexGrow = 1f;
            balance.style.flexBasis = 0f;
            balance.style.marginRight = 12f;
            balance.Add(Ui.Text(LocalizationService.Get("menu.profile.048"), 13f, Theme.TextDim, true));
            var amount = Ui.Number($"{profile.wallet}", 44f, GameColors.Accent, true);
            balance.Add(amount);
            balance.Add(Caption(LocalizationService.Get("menu.profile.049"), 13f, Theme.TextDim, 0f, 0f));
            balance.Add(Caption((IsEnglish ? $"Total earned: {profile.earnedTotal} · history: income {income}, spending {spent}" : $"Заработано всего: {profile.earnedTotal} · по истории: доход {income}, траты {spent}"), 13f, Theme.Text, 0f, 8f));
            top.Add(balance);

            // Прогноз уровня: сколько опыта осталось и примерно сколько партий.
            int xp = ProfileLevel.Xp(profile);
            int level = ProfileLevel.Of(xp, out int into, out int need);
            var forecast = Card(16f);
            forecast.style.flexGrow = 1f;
            forecast.style.flexBasis = 0f;
            forecast.Add(Ui.Text(LocalizationService.Get("menu.profile.050"), 13f, Theme.TextDim, true));
            var levelRow = Ui.Row();
            levelRow.Add(Ui.Number($"Lvl {level}", 30f, ProfileLevel.TierColor(level), true));
            var rank = Ui.Text((IsEnglish && ProfileLevel.Rank(level) == "Инженер" ? "Engineer" : ProfileLevel.Rank(level)), 15f, Theme.Text, true);
            rank.style.marginLeft = 10f;
            levelRow.Add(rank);
            forecast.Add(levelRow);
            var levelBar = new ProgressBar(320f, 8f, GameColors.Success);
            levelBar.Set(into / (float)Mathf.Max(1, need));
            levelBar.style.marginTop = 6f;
            forecast.Add(levelBar);
            int left = need - into;
            float perGame = profile.games > 0 ? xp / (float)profile.games : ProfileLevel.XpPerGame;
            int games = Mathf.Max(1, Mathf.CeilToInt(left / Mathf.Max(1f, perGame)));
            forecast.Add(Caption((IsEnglish ? $"Level {level + 1}: {left} XP remaining — about {games} games (average {perGame:0} XP per game)." : $"До уровня {level + 1}: {left} опыта — примерно {games} {Plural(games, "партия", LocalizationService.Get("menu.profile.051"), LocalizationService.Get("menu.profile.052"))} (в среднем {perGame:0} опыта за партию)."),
                13f, Theme.Text, 0f, 6f));
            forecast.Add(Caption((IsEnglish ? $"XP: {ProfileLevel.XpPerGame} per game, +{ProfileLevel.XpPerWin} per win, +{ProfileLevel.XpPerAchievement} per achievement, +{ProfileLevel.XpPerDaily} per daily challenge." : $"Опыт: {ProfileLevel.XpPerGame} за партию, +{ProfileLevel.XpPerWin} за победу, +{ProfileLevel.XpPerAchievement} за достижение, +{ProfileLevel.XpPerDaily} за задание дня."),
                11f, Theme.TextDim, 0f, 4f));
            top.Add(forecast);
            _content.Add(top);

            // График по дням: последние 14 дней.
            var chartCard = Card(16f);
            chartCard.style.marginBottom = 12f;
            chartCard.Add(Ui.Text(LocalizationService.Get("menu.profile.053"), 16f, Theme.Text, true));
            var chartLegend = Caption(LocalizationService.Get("menu.profile.054"), 12f, Theme.TextDim, 0f, 2f);
            chartCard.Add(chartLegend);
            var chart = new EarningsChart(150f);
            chart.style.marginTop = 8f;
            var today = DateTime.Now.Date;
            var days = new List<(string, int, int)>();
            for (int i = 13; i >= 0; i--)
            {
                var day = today.AddDays(-i);
                string key = day.ToString("yyyy-MM-dd");
                var entries = history.Where(h => h.Day == key).ToList();
                days.Add((day.ToString("dd.MM"), entries.Where(h => h.amount > 0).Sum(h => h.amount), -entries.Where(h => h.amount < 0).Sum(h => h.amount)));
            }
            chart.SetDays(days);
            chartCard.Add(chart);
            _content.Add(chartCard);

            var bottom = Ui.Row();
            bottom.style.alignItems = Align.FlexStart;

            bottom.style.flexWrap = Wrap.Wrap;
            // Источники: откуда пришло и куда ушло.
            var sources = Card(16f);
            sources.style.width = 340f;
            sources.style.maxWidth = Length.Percent(100);
            sources.style.marginRight = 12f;
            sources.Add(Ui.Text(LocalizationService.Get("menu.profile.055"), 16f, Theme.Text, true));
            int maxSource = 1;
            var groups = history.GroupBy(h => h.source).Select(g => (source: g.Key, sum: g.Sum(h => h.amount))).ToList();
            foreach (var g in groups) maxSource = Mathf.Max(maxSource, Mathf.Abs(g.sum));
            var sourceKeys = new[] { "game", "achievement", "daily", "shop", "clothing", "container", "mastery" }
                .Concat(groups.Select(g => g.source).Where(key => !string.IsNullOrEmpty(key))).Distinct().ToList();
            foreach (var source in sourceKeys)
            {
                int sum = groups.Where(g => g.source == source).Sum(g => g.sum);
                var line = Ui.Row();
                line.style.marginTop = 8f;
                var caption = Ui.Text(SourceTitle(source), 13f, Theme.Text);
                caption.style.width = 110f;
                line.Add(caption);
                var sourceBar = new ProgressBar(140f, 8f, sum >= 0 ? GameColors.Success : GameColors.Danger);
                sourceBar.Set(Mathf.Abs(sum) / (float)maxSource);
                line.Add(sourceBar);
                var value = Ui.Number(sum > 0 ? $"+{sum}" : sum.ToString(), 13f, sum >= 0 ? GameColors.Success : GameColors.Danger, true);
                value.style.marginLeft = 8f;
                line.Add(value);
                sources.Add(line);
            }
            bottom.Add(sources);

            // История с фильтром.
            var list = Card(16f);
            list.style.flexGrow = 1f;
            list.style.flexShrink = 1f;
            list.style.flexBasis = 440;
            list.style.minWidth = 0;
            list.style.maxWidth = Length.Percent(100);
            list.Add(Ui.SectionTitle(LocalizationService.Get("menu.profile.056")));
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            list.Add(controls);
            var categories = new List<(string key, Button button, string caption)>();
            var indexed = history.AsEnumerable().Reverse().Select(entry =>
                (entry, title: SourceTitle(entry.source), note: WalletNote(entry))).ToList();
            var matches = new List<(WalletEntry entry, string title, string note)>();
            var totals = Caption("", 14, Theme.Text, 0, 6);
            var rows = Ui.Column();
            var pager = new MenuPager("wallet-pages", 12, (start, end) =>
            {
                _walletPage = start / 12;
                rows.Clear();
                for (int i = start; i < end; i++)
                {
                    var item = matches[i];
                    var line = Ui.Row();
                    line.style.alignItems = Align.Center;
                    line.style.marginTop = 6;
                    line.style.backgroundColor = GameColors.Background;
                    Ui.Radius(line, 8);
                    Ui.Padding(line, 6, 10);
                    var details = Ui.Column();
                    details.style.flexGrow = details.style.flexShrink = 1;
                    details.style.minWidth = 0;
                    var title = Ui.Text($"{item.entry.time} · {item.title}", 12, Theme.TextDim, true);
                    title.style.whiteSpace = WhiteSpace.Normal;
                    title.enableRichText = false;
                    details.Add(title);
                    if (!string.IsNullOrWhiteSpace(item.note))
                    {
                        var note = Ui.Text(item.note, 13, Theme.Text);
                        note.style.whiteSpace = WhiteSpace.Normal;
                        note.enableRichText = false;
                        details.Add(note);
                    }
                    line.Add(details);
                    int value = item.entry.amount;
                    var amountLabel = Ui.Number(value > 0 ? $"+{value}" : value.ToString(), 15,
                        value > 0 ? GameColors.Success : value < 0 ? GameColors.Danger : Theme.TextDim, true);
                    amountLabel.style.flexShrink = 0;
                    amountLabel.style.marginLeft = 8;
                    line.Add(amountLabel);
                    rows.Add(line);
                }
            });
            MenuSearchBar search = null;
            search = new MenuSearchBar("wallet-search", LocalizationService.Get("profile.wallet.find"), _walletQuery,
                query => { _walletQuery = query; ApplyLedger(0); });
            list.Add(search);
            list.Add(totals);
            list.Add(pager);
            list.Add(rows);
            void ApplyLedger(int page)
            {
                var terms = MenuSearchBar.Terms(_walletQuery);
                matches.Clear();
                long earned = 0, paid = 0;
                foreach (var item in indexed)
                {
                    if (!MatchesWallet(item.entry, _historyFilter, terms, item.title, item.note)) continue;
                    matches.Add(item);
                    if (item.entry.amount > 0) earned += item.entry.amount;
                    else paid -= item.entry.amount;
                }
                foreach (var chip in categories)
                {
                    bool active = chip.key == _historyFilter;
                    chip.button.text = (active ? "✓ " : "") + chip.caption;
                    chip.button.style.color = active ? Theme.Gold : Theme.Text;
                }
                totals.text = matches.Count == 0 ? LocalizationService.Get(history.Count == 0 ? "menu.profile.059" : "menu.profile.060")
                    : string.Format(LocalizationService.Get("profile.wallet.selection"), earned, paid, earned - paid);
                search.Count(matches.Count, indexed.Count);
                pager.Show(matches.Count, page);
            }
            void Category(string key, string caption)
            {
                var chip = Chip(caption, false, () => { _historyFilter = key; ApplyLedger(0); });
                chip.style.marginBottom = 6;
                categories.Add((key, chip, caption));
                controls.Add(chip);
            }
            Category("all", LocalizationService.Get("menu.profile.034"));
            Category("income", LocalizationService.Get("menu.profile.057"));
            Category("spent", LocalizationService.Get("menu.profile.058"));
            foreach (string key in sourceKeys)
                if (groups.Any(g => g.source == key)) Category(key, SourceTitle(key));
            if (!categories.Any(c => c.key == _historyFilter)) _historyFilter = "all";
            ApplyLedger(_walletPage);
            bottom.Add(list);
            _content.Add(bottom);
        }

        static string Plural(int n, string one, string few, string many)
        {
            int last = n % 10, lastTwo = n % 100;
            if (last == 1 && lastTwo != 11) return one;
            if (last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14)) return few;
            return many;
        }

        // ================================================================== Стиль: эмблемы, титулы, рамки

        internal static bool MatchesStyle(PlayerProfile profile, ShopItem item, StyleFilter filter)
        {
            bool owned = profile.Owns(item.Id);
            switch (filter)
            {
                case StyleFilter.Owned: return owned;
                case StyleFilter.Affordable: return !owned && !item.Exclusive && !item.Mastery && item.Price >= 0 && item.Price <= profile.wallet;
                case StyleFilter.Rewards: return item.Exclusive || item.Mastery;
                case StyleFilter.Equipped: return profile.Equipped(item.Kind) == item.Id;
                default: return true;
            }
        }

        internal static void ToggleStyle(Dictionary<ShopKind, ShopItem> choices, ShopItem item)
        {
            if (choices.TryGetValue(item.Kind, out var current) && current.Id == item.Id)
                choices.Remove(item.Kind);
            else choices[item.Kind] = item;
        }

        internal static long StyleCost(PlayerProfile profile, IEnumerable<ShopItem> choices) =>
            choices.Where(i => !profile.Owns(i.Id) && !i.Exclusive && !i.Mastery && i.Price > 0).Sum(i => (long)i.Price);

        void RefreshStyle(string target)
        {
            Rebuild();
            int revision = _scrollRevision;
            _scroll.schedule.Execute(() =>
            {
                if (_tab != Tab.Style || revision != _scrollRevision) return;
                var button = _content.Q<Button>(target) ?? _content.Q<Button>("style-filter-All");
                if (button == null) return;
                button.Focus();
                _scroll.ScrollTo(button);
            });
        }

        void StyleTab(PlayerProfile profile)
        {
            // Живое превью: так вас видят за столом — с выбранным (или примеряемым) оформлением.
            if (_stylePreview.Count == 0) _styleCompare = false;
            string Shown(ShopKind kind) => !_styleCompare && _stylePreview.TryGetValue(kind, out var item)
                ? item.Id : profile.Equipped(kind);
            string emblem = Shown(ShopKind.Emblem);
            string title = Shown(ShopKind.Title);
            string frameId = Shown(ShopKind.Frame);

            var previewCard = Card(16f);
            previewCard.style.marginBottom = 12f;
            previewCard.style.flexDirection = FlexDirection.Row;
            previewCard.style.flexWrap = Wrap.Wrap;
            previewCard.style.alignItems = Align.Center;
            var side = Ui.Column();
            side.style.width = 260f;
            side.Add(Ui.Text(LocalizationService.Get("menu.profile.061"), 16f, Theme.Text, true));
            side.style.maxWidth = Length.Percent(100);
            if (_stylePreview.Count == 0)
                side.Add(Caption(LocalizationService.Get("menu.profile.062"), 12f, Theme.TextDim, 0f, 4f));
            else
            {
                foreach (var choice in _stylePreview.Values.OrderBy(i => i.Kind))
                {
                    string state = profile.Owns(choice.Id) ? "owned" : choice.Mastery ? "mastery" : choice.Exclusive ? "collection" : "price";
                    string detail = string.Format(LocalizationService.Get("profile.style." + state), choice.Price);
                    side.Add(Caption($"{choice.DisplayName} · {detail}", 13, Theme.Text, 0, 3));
                }
                long cost = StyleCost(profile, _stylePreview.Values);
                if (cost > 0)
                    side.Add(Caption(string.Format(LocalizationService.Get("profile.style.total"), cost, Math.Max(0L, cost - profile.wallet)),
                        13, Theme.Gold, 0, 4));
                var compare = Btn(LocalizationService.Get(_styleCompare ? "profile.style.show_preview" : "menu.profile.063"), () =>
                {
                    _styleCompare = !_styleCompare;
                    RefreshStyle("style-compare");
                }, ButtonKind.Secondary, 13);
                compare.name = "style-compare";
                compare.style.marginTop = 6;
                side.Add(compare);
                var reset = Btn(LocalizationService.Get("profile.style.reset"), () =>
                {
                    _stylePreview.Clear();
                    RefreshStyle("style-filter-All");
                }, ButtonKind.Ghost, 13);
                side.Add(reset);
            }
            previewCard.Add(side);

            var stage = Ui.Column();
            stage.style.flexGrow = 1f;
            stage.style.flexBasis = 360f;
            stage.style.maxWidth = Length.Percent(100);
            stage.style.alignItems = Align.Center;
            var row = Ui.Column();
            row.style.width = 380f;
            row.style.maxWidth = Length.Percent(100);
            row.style.backgroundColor = GameColors.Background;
            Ui.Radius(row, 10f);
            Ui.Padding(row, 12f, 14f);
            var frame = new AnimatedFrame(10f);
            frame.SetColor(Profiles.FrameColor(frameId));
            _frames.Add(frame);
            row.Add(frame);
            var line = Ui.Row();
            var portrait = new CitizenPortrait(44f, true);
            portrait.Set(PixelCitizen.Selected(profile));
            portrait.style.marginRight = 10f;
            portrait.style.backgroundColor = GameColors.Background;
            Ui.Radius(portrait, 10f);
            line.Add(portrait);
            var badge = new ProfileBadge(22f);
            var frameColor = Profiles.FrameColor(frameId);
            badge.Set(emblem, frameColor.a > 0f ? frameColor : GameColors.Warning);
            badge.style.marginRight = 8f;
            line.Add(badge);
            var names = Ui.Column();
            names.style.minWidth = 0;
            names.style.flexShrink = 1;
            var playerName = Ui.Text(profile.name, 20f, Theme.Text, true);
            playerName.enableRichText = false;
            playerName.style.overflow = Overflow.Hidden;
            playerName.style.whiteSpace = WhiteSpace.NoWrap;
            playerName.style.textOverflow = TextOverflow.Ellipsis;
            names.Add(playerName);
            var titleText = Profiles.TitleText(title);
            if (titleText.Length > 0) names.Add(Ui.Text(titleText, 13f, GameColors.Warning, true));
            line.Add(names);
            row.Add(line);
            stage.Add(row);
            previewCard.Add(stage);
            _content.Add(previewCard);

            var filters = Ui.Row();
            filters.style.marginBottom = 10f;
            filters.style.flexWrap = Wrap.Wrap;
            void AddFilter(StyleFilter filter, string key)
            {
                string id = "style-filter-" + filter;
                var chip = Chip((_styleFilter == filter ? "✓ " : "") + LocalizationService.Get(key), _styleFilter == filter,
                    () => { _styleFilter = filter; RefreshStyle(id); });
                chip.name = id;
                chip.style.marginBottom = 5;
                filters.Add(chip);
            }
            AddFilter(StyleFilter.All, "menu.profile.034");
            AddFilter(StyleFilter.Owned, "menu.profile.064");
            AddFilter(StyleFilter.Affordable, "menu.profile.065");
            AddFilter(StyleFilter.Rewards, "profile.style.rewards");
            AddFilter(StyleFilter.Equipped, "profile.style.worn");
            var sort = Chip(LocalizationService.Get(_stylePriceOrder ? "profile.style.by_price" : "profile.style.by_name"),
                false, () => { _stylePriceOrder = !_stylePriceOrder; RefreshStyle("style-sort"); });
            sort.name = "style-sort";
            filters.Add(sort);
            _content.Add(filters);
            var sections = new List<Func<string[], int>>();
            int total = 0;
            var empty = Caption(LocalizationService.Get("menu.stats.no_results"), 14, Theme.TextDim, 0, 6);
            MenuSearchBar search = null;
            search = new MenuSearchBar("style-search", LocalizationService.Get("profile.style.search"), _styleQuery, Filter);
            _content.Add(search);
            _content.Add(empty);
            foreach (var kind in new[] { ShopKind.Emblem, ShopKind.Title, ShopKind.Frame })
            {
                string caption = LocalizationService.Get(kind == ShopKind.Emblem ? "menu.profile.066" :
                    kind == ShopKind.Title ? "menu.profile.067" : "menu.profile.068");
                var items = Profiles.Catalog.Where(i => i.Kind == kind && MatchesStyle(profile, i, _styleFilter))
                    .OrderBy(i => _stylePriceOrder ? (i.Exclusive ? int.MaxValue : i.Price) : 0)
                    .ThenBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
                total += items.Count;
                var heading = Ui.SectionTitle(caption);
                _content.Add(heading);
                var grid = Ui.Row();
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.marginBottom = 8;
                var cells = new List<(VisualElement cell, string text)>();
                foreach (var item in items)
                {
                    var cell = StyleCell(profile, item);
                    grid.Add(cell);
                    cells.Add((cell, $"{caption} {item.DisplayName} {item.Name}"));
                }
                _content.Add(grid);
                sections.Add(terms =>
                {
                    int count = 0;
                    foreach (var pair in cells)
                    {
                        bool visible = MenuSearchBar.Matches(pair.text, terms);
                        Ui.Show(pair.cell, visible);
                        if (visible) count++;
                    }
                    heading.text = $"{caption} · {count}";
                    Ui.Show(heading, count > 0);
                    Ui.Show(grid, count > 0);
                    return count;
                });
            }
            void Filter(string query)
            {
                _styleQuery = query;
                var terms = MenuSearchBar.Terms(query);
                int hits = sections.Sum(section => section(terms));
                search.Count(hits, total);
                Ui.Show(empty, hits == 0);
            }
            Filter(_styleQuery);
        }

        VisualElement StyleCell(PlayerProfile profile, ShopItem item)
        {
            bool owned = profile.Owns(item.Id);
            bool equipped = profile.Equipped(item.Kind) == item.Id;
            bool previewing = _stylePreview.TryGetValue(item.Kind, out var chosen) && chosen.Id == item.Id;
            var rarity = Rarity.ColorOf(Rarity.Of(item.Price));

            var cell = Ui.Column();
            cell.pickingMode = PickingMode.Position;
            cell.style.width = 176f;
            cell.style.marginRight = 10f;
            cell.style.marginBottom = 10f;
            cell.style.alignItems = Align.Center;
            cell.style.backgroundColor = equipped ? ProfileHover : ProfileSurface;
            Ui.Radius(cell, 10f);
            Ui.Padding(cell, 10f, 8f);
            Ui.Border(cell, previewing || equipped ? 2f : 1f, previewing ? GameColors.Warning : equipped ? GameColors.Accent : new Color(rarity.r, rarity.g, rarity.b, 0.7f));
            cell.style.borderTopWidth = 4f;
            cell.style.borderTopColor = rarity;
            Ui.Transitions(cell, "translate");

            if (item.Kind == ShopKind.Emblem)
            {
                var badge = new ProfileBadge(30f);
                badge.Set(item.Id, GameColors.Warning);
                cell.Add(badge);
            }
            else if (item.Kind == ShopKind.Frame)
            {
                // Рамка — сразу в движении, как за столом.
                var swatch = Ui.Box();
                swatch.style.width = 120f;
                swatch.style.height = 30f;
                swatch.style.backgroundColor = GameColors.Background;
                Ui.Radius(swatch, 8f);
                var animated = new AnimatedFrame(8f);
                animated.SetColor(Profiles.FrameColor(item.Id));
                swatch.Add(animated);
                _frames.Add(animated);
                cell.Add(swatch);
            }
            var name = Ui.Text(item.DisplayName, 14f, item.Kind == ShopKind.Title ? GameColors.Warning : Theme.Text, true);
            name.style.marginTop = 6f;
            name.style.whiteSpace = WhiteSpace.Normal;
            name.style.minHeight = 38;
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            cell.Add(name);
            var tag = Rarity.Tag(item.Price);
            tag.style.marginTop = 4f;
            cell.Add(tag);

            string previewId = "style-preview-" + item.Id;
            void Preview()
            {
                ToggleStyle(_stylePreview, item);
                _styleCompare = false;
                RefreshStyle(_stylePreview.Count > 0 ? "style-compare" : previewId);
            }
            var tryOn = Btn(LocalizationService.Get(previewing ? "profile.style.undo" : "profile.style.try"), Preview, ButtonKind.Ghost, 12);
            tryOn.name = previewId;
            tryOn.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            cell.Add(tryOn);
            UnityEngine.UIElements.Button button;
            if (equipped)
                button = Btn(LocalizationService.Get("menu.profile.071"), () => { if (!AppearanceSaved(Profiles.EquipStyle(profile, item.Kind, ""))) return; _status = ""; _stylePreview.Remove(item.Kind); RefreshStyle(previewId); }, ButtonKind.Ghost, 13f);
            else if (owned)
                button = Btn(LocalizationService.Get("menu.profile.025"), () => { if (!AppearanceSaved(Profiles.EquipStyle(profile, item.Kind, item.Id))) return; _stylePreview.Remove(item.Kind); _status = string.Format(LocalizationService.Get("profile.style.equipped"), item.DisplayName); RefreshStyle(previewId); }, ButtonKind.Secondary, 13f);
            else if (item.Mastery)
            {
                // Награда древа мастерства: ни купить, ни выиграть в контейнере.
                button = Btn(LocalizationService.Get("menu.profile.072"), () =>
                {
                    if (Profiles.Active != profile || _tab != Tab.Style) return;
                    _masteryKind = CityHighways.Core.Characters.All.FirstOrDefault(k => CharacterMastery.TitleItem(k) == item.Id);
                    _masteryRoles = _masteryKind != CityHighways.Core.CharacterKind.None;
                    _masteryActiveOnly = false;
                    _tabOffsets[Tab.Mastery] = 0;
                    Navigate(Tab.Mastery);
                }, ButtonKind.Secondary, 13f);
                button.tooltip = LocalizationService.Get("menu.profile.073");
            }
            else if (item.Exclusive)
            {
                // В продаже не бывает: только из контейнеров.
                button = Btn(LocalizationService.Get("menu.profile.074"), () => { if (_tab == Tab.Style) FindCaseReward(profile, item.Id); }, ButtonKind.Secondary, 13f);
                button.tooltip = LocalizationService.Get("menu.profile.075");
            }
            else
            {
                button = Btn(string.Format(LocalizationService.Get("profile.style.buy"), item.Price), () =>
                {
                    var error = Profiles.Buy(profile, item);
                    _status = error ?? string.Format(LocalizationService.Get("profile.style.bought"), item.DisplayName);
                    if (error == null) _stylePreview.Remove(item.Kind);
                    RefreshStyle(previewId);
                }, ButtonKind.Primary, 13f);
                Ui.SetEnabled(button, profile.wallet >= item.Price);
            }
            button.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            button.style.marginTop = 6f;
            cell.Add(button);

            cell.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!Ui.ReducedMotion) cell.style.translate = new Translate(new Length(0f), new Length(-3f));
            });
            cell.RegisterCallback<PointerLeaveEvent>(_ => cell.style.translate = new Translate(new Length(0f), new Length(0f)));
            // Клик по клетке — предпросмотр в живом превью (до покупки).
            cell.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is UnityEngine.UIElements.Button) return;
                Preview();
            });
            return cell;
        }

        // ================================================================== Стата и профили

        void AddOverviewReturn()
        {
            var button = Btn(LocalizationService.Get("profile.v2.return_overview"), () => Navigate(Tab.Overview), ButtonKind.Ghost, 14f);
            button.style.alignSelf = Align.FlexStart;
            button.style.marginBottom = 8f;
            _content.Add(button);
        }

        PlayerProfile _visibleConflict;
        CloudProfileReview _comparison;
        int _nextComparisonTab;

        void ConflictCard(PlayerProfile local, PlayerProfile cloud)
        {
            var review = new CloudProfiles.Review(local, cloud);
            CloudProfileReview panel = null;
            panel = new CloudProfileReview(review, remote =>
            {
                if (!_content.Contains(panel) || _tab != Tab.Overview || _shownProfile != local) return;
                var result = CloudProfiles.Resolve(review, remote);
                _status = CloudProfileReview.Outcome(result);
                if (result == CloudProfiles.ChoiceResult.Saved)
                {
                    CitizenChanged?.Invoke(PixelCitizen.Selected(Profiles.Active));
                    GreetingChanged?.Invoke(PixelCitizen.Greeting(Profiles.Active));
                }
                Rebuild();
                _scroll.scrollOffset = Vector2.zero;
            }, () =>
            {
                if (_content.Contains(panel) && _tab == Tab.Overview && _shownProfile == local)
                    CloudProfiles.RefreshReview(review);
                return CloudProfiles.LastCheck;
            }, _nextComparisonTab);
            _nextComparisonTab = 0;
            _comparison = panel;
            panel.ShowCheck(CloudProfiles.LastCheck);
            _content.Add(panel);
        }

        internal readonly struct Experience
        {
            internal readonly int Games, Wins, Achievements, Dailies, Total, Level, Into, Needed;
            internal int Remaining => Needed - Into;

            internal Experience(PlayerProfile profile)
            {
                Games = (profile?.games ?? 0) * ProfileLevel.XpPerGame;
                Wins = (profile?.wins ?? 0) * ProfileLevel.XpPerWin;
                Achievements = (profile?.achievements?.Count ?? 0) * ProfileLevel.XpPerAchievement;
                Dailies = (profile?.dailyTotal ?? 0) * ProfileLevel.XpPerDaily;
                Total = ProfileLevel.Xp(profile);
                Level = ProfileLevel.Of(Total, out Into, out Needed);
            }
        }

        static Label ProgressText(string value, int size, Color color, bool bold = false)
        {
            var label = Ui.Text(value, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 1;
            return label;
        }

        internal static VisualElement ExperiencePanel(PlayerProfile profile, bool expanded, Action<bool> remember)
        {
            var xp = new Experience(profile);
            var panel = Ui.Column();
            panel.name = "profile-experience";
            panel.style.marginTop = 6;
            var target = ProgressText(StatsView.Progress("remaining", xp.Level + 1, xp.Remaining), 15, Theme.Gold, true);
            target.name = "profile-next-level";
            panel.Add(target);
            var facts = Ui.Column();
            facts.name = "profile-xp-sources";
            facts.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(facts, 8, 10);
            Ui.Radius(facts, 3);
            void Source(string key, int rate, int value)
            {
                var row = Ui.Row();
                row.style.flexWrap = Wrap.Wrap;
                row.style.marginBottom = 3;
                var text = ProgressText(StatsView.Progress(key, rate), 14, Theme.Text);
                text.style.flexGrow = 1;
                text.style.flexBasis = 182;
                row.Add(text);
                var amount = Ui.Number("+" + value, 15, value > 0 ? Theme.Gold : MenuSkin.Muted, true);
                amount.name = "profile-xp-" + key;
                row.Add(amount);
                facts.Add(row);
            }
            Source("games", ProfileLevel.XpPerGame, xp.Games);
            Source("wins", ProfileLevel.XpPerWin, xp.Wins);
            Source("goals", ProfileLevel.XpPerAchievement, xp.Achievements);
            Source("days", ProfileLevel.XpPerDaily, xp.Dailies);
            facts.Add(ProgressText(StatsView.Progress("total", xp.Total), 15, Theme.Gold, true));
            var toggle = Btn("", null, ButtonKind.Ghost, 14);
            toggle.name = "gamepad-profile-xp";
            toggle.style.whiteSpace = WhiteSpace.Normal;
            toggle.style.marginTop = 4;
            panel.Add(toggle);
            panel.Add(facts);
            void Show(bool value)
            {
                expanded = value;
                toggle.text = StatsView.Progress(value ? "collapse" : "expand");
                Ui.Show(facts, value);
            }
            toggle.clicked += () =>
            {
                Show(!expanded);
                remember?.Invoke(expanded);
            };
            Show(expanded);
            return panel;
        }

        internal static string JournalButtonName(GameMode mode) => "gamepad-profile-log-" + ModeTabs.Key(mode);

        internal static VisualElement JournalPanel(ProfileJournal journal, Action<GameMode> open)
        {
            var panel = Card(12);
            panel.name = "profile-personal-log";
            panel.style.marginBottom = 10;
            panel.Add(ProgressText(StatsView.Progress("journal"), 16, Theme.Gold, true));
            panel.Add(ProgressText(StatsView.Progress(journal.Count == 0 ? "empty" : "scope"), 13, MenuSkin.Muted));
            if (journal.Count == 0) return panel;
            var modes = Ui.Row();
            modes.style.flexWrap = Wrap.Wrap;
            modes.style.alignItems = Align.Stretch;
            modes.style.marginTop = 7;
            panel.Add(modes);
            foreach (var mode in new[] { GameMode.Magnate, GameMode.Classic, GameMode.Coop })
            {
                var stats = journal.For(mode);
                var tile = Ui.Column();
                tile.name = "profile-log-" + ModeTabs.Key(mode);
                tile.style.flexGrow = 1;
                tile.style.flexBasis = 212;
                tile.style.minWidth = 0;
                tile.style.maxWidth = Length.Percent(100);
                tile.style.marginRight = tile.style.marginBottom = 5;
                tile.style.backgroundColor = MenuSkin.Inset;
                Ui.Padding(tile, 10, 10);
                Ui.Radius(tile, 3);
                modes.Add(tile);
                var header = Ui.Row();
                var icon = new MenuIcon(ModeTabs.Glyph(mode), 20, Theme.Gold);
                icon.style.marginRight = 6;
                header.Add(icon);
                header.Add(ProgressText(ModeTabs.Title(mode), 16, Theme.Text, true));
                tile.Add(header);
                if (stats.Played == 0)
                {
                    tile.Add(ProgressText(StatsView.Progress("no_mode"), 14, MenuSkin.Muted));
                    continue;
                }
                var totals = ProgressText(StatsView.Progress("played", stats.Played, stats.Wins), 15, Theme.Text, true);
                totals.style.marginTop = 6;
                tile.Add(totals);
                tile.Add(ProgressText(StatsView.Progress(mode == GameMode.Magnate ? "cargo" : "contracts", stats.Completed),
                    14, MenuSkin.Muted));
                tile.Add(ProgressText(StatsView.Progress("best", stats.High, stats.Average), 14, Theme.Gold));
                var last = ProgressText(StatsView.Progress("last", StatsView.ShortDate(stats.LastDate)), 13, MenuSkin.Muted);
                last.style.flexGrow = 1;
                tile.Add(last);
                var button = Btn(StatsView.Progress("open"), () => open(mode), ButtonKind.Secondary, 14);
                button.name = JournalButtonName(mode);
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.marginTop = 8;
                tile.Add(button);
            }
            return panel;
        }

        void OverviewTab(PlayerProfile profile)
        {
            _visibleConflict = CloudProfiles.ConflictFor(profile);
            if (_visibleConflict != null) ConflictCard(profile, _visibleConflict);
            else if (profile.IsSteam) _content.Add(CloudProfileReview.StatusBar(profile));
            ProfileSections(profile, false, "account", "company");
            if (_overviewPane == 1) { CompanyCard(profile); return; }
            var row = Ui.Row();
            row.style.alignItems = Align.Stretch;
            row.style.marginBottom = 12f;
            var left = Card(14f);
            left.style.width = InterfaceLayout.ProfileSidebarWidth;
            left.style.flexShrink = 0f;
            left.style.marginRight = 12f;
            left.style.alignItems = Align.Center;
            var selected = PixelCitizen.Selected(profile);
            left.Add(Ui.Text(LocalizationService.Get("citizen.active"), 13, Theme.TextDim, true));
            var stage = CitizenStage(selected, 126);
            stage.name = "profile-active-hero";
            left.Add(stage);
            left.Add(Ui.Text(selected.Title, 23, Theme.Gold, true));
            var outfitCaption = Caption(CitizenText("color." + selected.ColorKey) +
                (selected.AccessoryKey == "none" ? "" : " · " + selected.AccessoryTitle), 13, Theme.TextDim, 0, 4);
            outfitCaption.style.whiteSpace = WhiteSpace.Normal;
            left.Add(outfitCaption);
            var summary = Caption(CollectionProgress(profile), 14, Theme.Text, 0, 6);
            summary.style.marginBottom = 10;
            left.Add(summary);
            var choose = Btn(LocalizationService.Get("citizen.choose"), () => Navigate(Tab.Wardrobe), ButtonKind.Primary, 15);
            choose.name = "gamepad-profile-citizens";
            left.Add(choose);
            var citizenGoal = PixelCitizen.Goal(profile);
            if (citizenGoal != null)
            {
                var pinned = Btn(citizenGoal.GoalLabel(profile), () =>
                {
                    if (Profiles.Active == profile && citizenGoal == PixelCitizen.Goal(profile)) OpenCitizenGallery(citizenGoal);
                }, ButtonKind.Secondary, 13);
                pinned.name = "gamepad-profile-goal";
                pinned.style.marginTop = 10;
                pinned.style.maxWidth = Length.Percent(100);
                pinned.style.whiteSpace = WhiteSpace.Normal;
                pinned.style.height = StyleKeyword.Auto;
                pinned.style.minHeight = 42;
                left.Add(pinned);
                var meter = new ProgressBar(152f, 6f, citizenGoal.GoalReady(profile) ? GameColors.Success : Theme.Gold);
                meter.Set(citizenGoal.GoalProgress(profile) / (float)Mathf.Max(1, citizenGoal.GoalCost));
                if (!citizenGoal.CaseOnly) left.Add(meter);
            }
            var tracks = Ui.Column();
            tracks.style.alignSelf = Align.Stretch;
            tracks.style.marginTop = 6;
            left.Add(tracks);
            foreach (var group in new[] { CitizenTrack.Levels, CitizenTrack.Shop, CitizenTrack.Cases })
            {
                var entries = ProgressTrack(profile, group, false);
                int have = entries.Count(c => c.Available(profile));
                string caption = CitizenText(TrackKey(group)) + $"  {have}/{entries.Length}";
                var track = Btn(caption, () =>
                {
                    if (_content.Contains(row) && Profiles.Active == profile) OpenProgress(group);
                }, ButtonKind.Ghost, 14);
                track.name = group == CitizenTrack.Levels ? "gamepad-profile-track" : "gamepad-profile-track-" + TrackKey(group);
                track.style.whiteSpace = WhiteSpace.Normal;
                track.style.marginBottom = 3;
                tracks.Add(track);
            }
            var next = ProgressTrack(profile, false).FirstOrDefault(c => !c.Available(profile));
            if (next != null && next != citizenGoal)
            {
                var preview = Btn(StatsView.Progress("unlock", next.Title, next.Level, next.RemainingXp(profile)), () =>
                {
                    if (_content.Contains(row) && Profiles.Active == profile) OpenCitizenGallery(next);
                }, ButtonKind.Secondary, 14);
                preview.name = "gamepad-profile-next-citizen";
                preview.style.marginTop = 6;
                preview.style.maxWidth = Length.Percent(100);
                preview.style.whiteSpace = WhiteSpace.Normal;
                preview.style.height = StyleKeyword.Auto;
                preview.style.minHeight = 48;
                left.Add(preview);
            }
            row.Add(left);

            var right = Ui.Column();
            right.style.flexGrow = 1f;
            right.style.flexBasis = 0f;
            right.style.minWidth = 0f;
            var identity = Card(16f);
            int level = ProfileLevel.Of(ProfileLevel.Xp(profile), out int into, out int need);
            identity.Add(Ui.Text(string.Format(LocalizationService.Get("profile.v2.level"), level), 16f, ProfileLevel.TierColor(level), true));
            NicknameEditor(identity, profile);
            string rank = ProfileLevel.Rank(level);
            identity.Add(Ui.Text(IsEnglish && rank == "Инженер" ? "Engineer" : LocalizationService.TranslateLegacy(rank), 16f, GameColors.Accent, true));
            var progress = new ProgressBar(260f, 8f, GameColors.Accent);
            progress.style.maxWidth = Length.Percent(100);
            progress.Set(into / (float)Mathf.Max(1, need));
            identity.Add(progress);
            identity.Add(Caption(string.Format(LocalizationService.Get("profile.v2.xp"), into, need), 13f, Theme.TextDim, 0f, 5f));
            identity.Add(ExperiencePanel(profile, _showExperience, value =>
            {
                if (_content.Contains(identity) && Profiles.Active == profile) _showExperience = value;
            }));
            right.Add(identity);
            var diagnostics = StageDiagnosticsCard();
            if (diagnostics != null) right.Add(diagnostics);
            if (GuestProfiles.Eligible(profile) && !Profiles.ReadFailed)
                right.Add(GuestCard(profile));

            var tiles = Ui.Row();
            tiles.style.flexWrap = Wrap.Wrap;
            tiles.style.marginTop = 10f;
            void Tile(string key, string value, Color color)
            {
                var tile = Card(12f);
                tile.style.flexGrow = 1f;
                tile.style.flexBasis = 112f;
                tile.style.marginRight = 6f;
                tile.style.marginBottom = 6f;
                tile.Add(Ui.Text(LocalizationService.Get(key), 12f, Theme.TextDim, true));
                tile.Add(Ui.Number(value, 26f, color, true));
                tiles.Add(tile);
            }
            Tile("menu.profile.077", profile.games.ToString(), Theme.Text);
            Tile("menu.profile.078", profile.wins.ToString(), GameColors.Success);
            var unlocked = Achievements.All.Where(a => Achievements.Unlocked(profile, a)).ToList();
            Tile("menu.profile.083", unlocked.Count + "/" + Achievements.All.Count, GameColors.Accent);
            right.Add(tiles);

            var district = Btn(LocalizationService.Get("mastery.district.map") + "   ·   " +
                string.Format(LocalizationService.Get("mastery.district.total"),
                    MasteryBranch.All.Sum(b => b.Count(profile)), MasteryBranch.All.Sum(b => b.Capacity)), () =>
            {
                if (Profiles.Active != profile || !_content.Contains(row)) return;
                _masteryRoles = false;
                _tabOffsets[Tab.Mastery] = 0;
                Navigate(Tab.Mastery);
            }, ButtonKind.Secondary, 14);
            district.name = "gamepad-profile-district";
            district.style.marginBottom = 8;
            district.style.whiteSpace = WhiteSpace.Normal;
            right.Add(district);

            if (unlocked.Count > 0)
            {
                var showcase = Card(14f);
                showcase.style.marginBottom = 8;
                showcase.Add(Ui.Text(LocalizationService.Get("profile.v2.unlocked"), 16f, Theme.Text, true));
                foreach (var achievement in unlocked.Take(2))
                    showcase.Add(Caption(achievement.Title, 14f, Theme.Gold, 0f, 4f));
                right.Add(showcase);
            }

            var goal = NextGoal(profile, Achievements.All);
            if (goal != null)
            {
                var target = Card(12f);
                bool pinned = goal.Id == profile.pinnedAchievement;
                target.Add(Ui.Text(LocalizationService.Get(pinned ? "profile.goal.pinned" : "profile.goal.next"), 14, Theme.Gold, true));
                var label = Ui.Text(goal.Title, 16, Theme.Text, true);
                label.style.whiteSpace = WhiteSpace.Normal;
                target.Add(label);
                target.Add(Caption(goal.Description, 13f, Theme.TextDim, 0f, 4f));
                var meter = new ProgressBar(180f, 6f, GameColors.Accent);
                meter.Set(Mathf.Clamp01(Fraction(profile, goal)));
                target.Add(meter);
                var jump = Btn($"{Achievements.ProgressOf(profile, goal)} / {(goal.Cumulative ? goal.Target : 1)}   ·   +{goal.Reward}   ›", () =>
                {
                    if (Profiles.Active == profile && _content.Contains(target)) OpenGoal(goal);
                }, ButtonKind.Secondary, 14f);
                jump.name = "gamepad-profile-next-goal";
                jump.tooltip = goal.Title;
                target.Add(jump);
                right.Add(target);
            }
            row.Add(right);
            row.name = "profile-overview-columns";
            MenuViewport.Columns(row, left, right, InterfaceLayout.ProfileSidebarWidth, 520f, 12f);
            _content.Add(row);

            if (ReadJournal != null && OpenPersonalHistory != null)
            {
                var journal = ReadJournal();
                _content.Add(JournalPanel(journal, mode =>
                {
                    if (!_content.Contains(row) || Profiles.Active != profile || journal.Owner != Profiles.Book.playerId) return;
                    OpenPersonalHistory(mode);
                }));
            }

            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginBottom = 10f;
            var style = Btn(LocalizationService.Get("menu.profile.008"), () => Navigate(Tab.Style), ButtonKind.Secondary, 14f);
            style.style.marginRight = 8f;
            actions.Add(style);
            if (_showStats != null)
            {
                var full = Btn(LocalizationService.Get("profile.v2.full_stats"), _showStats, ButtonKind.Secondary, 14f);
                full.name = "gamepad-profile-full-stats";
                actions.Add(full);
            }
            _content.Add(actions);

        }

        void CompanyCard(PlayerProfile profile)
        {
            var current = CompanyIdentity.Read(Profiles.Book, profile);
            var card = Card(14f);
            card.name = "profile-company";
            card.style.marginBottom = 12f;
            card.Add(Ui.Text(LocalizationService.Get("profile.company.title"), 18f, Theme.Text, true));
            card.Add(Caption(LocalizationService.Get("profile.company.hint"), 13f, Theme.TextDim, 0f, 4f));
            var name = Field(current.Name, CompanyIdentity.MaxNameLength);
            name.name = "profile-company-name";
            name.textEdition.placeholder = LocalizationService.Get("profile.company.name");
            card.Add(name);
            var colors = CompanyIdentity.ColorIds.ToList();
            var labels = colors.Select(c => LocalizationService.Get("profile.company.color." + c)).ToList();
            int primary = Mathf.Max(0, colors.IndexOf(current.Primary));
            int secondary = Mathf.Max(0, colors.IndexOf(current.Secondary));
            var emblems = new List<string> { "" };
            emblems.AddRange(Profiles.Catalog.Where(i => i.Kind == ShopKind.Emblem &&
                (i.Price <= 0 || (profile.owned != null && profile.owned.Contains(i.Id)))).Select(i => i.Id));
            int emblem = Mathf.Max(0, emblems.IndexOf(current.Emblem));
            void Choices(string key, List<string> ids, List<string> captions, int selected, Action<int> change)
            {
                card.Add(Caption(LocalizationService.Get("profile.company." + key), 15f, ProfileMuted, 0, 10));
                var row = Ui.Row();
                row.style.flexWrap = Wrap.Wrap;
                row.style.marginTop = 5;
                card.Add(row);
                var buttons = new List<UnityEngine.UIElements.Button>();
                void Mark()
                {
                    for (int j = 0; j < buttons.Count; j++)
                    {
                        bool active = j == selected;
                        Ui.Border(buttons[j], 2, active ? Theme.Gold : ProfileBlue);
                        buttons[j].text = (active ? "✓ " : "") + captions[j];
                        buttons[j].style.color = active ? Theme.Gold : Theme.Text;
                    }
                }
                for (int i = 0; i < ids.Count; i++)
                {
                    int choice = i;
                    var button = Chip(captions[i], false, () =>
                    {
                        if (!_content.Contains(card) || Profiles.Active != profile) return;
                        selected = choice;
                        change(choice);
                        Mark();
                    });
                    button.name = "gamepad-company-" + key + "-" + ids[i];
                    button.style.flexBasis = key == "emblem" ? 178 : 135;
                    button.style.flexGrow = 1;
                    button.style.minHeight = 42;
                    button.style.whiteSpace = WhiteSpace.Normal;
                    if (ids[i].Length > 0)
                    {
                        VisualElement sample;
                        if (key == "emblem")
                        {
                            var icon = new ProfileBadge(22);
                            icon.Set(ids[i], Theme.Gold);
                            sample = icon;
                        }
                        else
                        {
                            sample = Ui.Box();
                            sample.style.width = 18;
                            sample.style.height = 18;
                            sample.style.backgroundColor = CompanyIdentity.Paint(ids[i]);
                            Ui.Border(sample, 1, ProfileMuted);
                        }
                        sample.pickingMode = PickingMode.Ignore;
                        sample.style.position = Position.Absolute;
                        sample.style.left = 8;
                        sample.style.top = key == "emblem" ? 8 : 10;
                        button.style.paddingRight = 5;
                        button.style.paddingLeft = 34;
                        button.Add(sample);
                    }
                    buttons.Add(button);
                    row.Add(button);
                }
                Mark();
            }
            var swatches = Ui.Row();
            swatches.style.alignItems = Align.Center;
            swatches.style.marginTop = 8f;
            var paint = Ui.Box();
            paint.style.width = 124f;
            paint.style.height = 48f;
            paint.style.justifyContent = Justify.Center;
            paint.style.alignItems = Align.Center;
            Ui.Radius(paint, 8f);
            var badge = new ProfileBadge(30f);
            paint.Add(badge);
            var stripe = Ui.Box();
            stripe.style.height = 8f;
            stripe.style.position = Position.Absolute;
            stripe.style.bottom = 0f;
            stripe.style.left = 0f;
            stripe.style.right = 0f;
            paint.Add(stripe);
            swatches.Add(paint);
            Choices("primary", colors, labels, primary, i => { primary = i; Preview(); });
            Choices("secondary", colors, labels, secondary, i => { secondary = i; Preview(); });
            Choices("emblem", emblems, emblems.Select(id => string.IsNullOrEmpty(id)
                ? LocalizationService.Get("profile.company.none") : Profiles.Item(id).DisplayName).ToList(),
                emblem, i => { emblem = i; Preview(); });
            card.Add(swatches);
            string At(List<string> values, int index, string fallback) => index >= 0 && index < values.Count ? values[index] : fallback;
            CompanyIdentity Draft() => CompanyIdentity.Create(profile, name.value,
                At(emblems, emblem, ""), At(colors, primary, "navy"), At(colors, secondary, "orange"));
            void Preview()
            {
                var value = Draft();
                paint.style.backgroundColor = CompanyIdentity.Paint(value.Primary);
                stripe.style.backgroundColor = CompanyIdentity.Paint(value.Secondary);
                badge.Set(value.Emblem, CompanyIdentity.Paint(value.Secondary));
            }
            Preview();
            card.Add(Btn(LocalizationService.Get("profile.company.save"), () =>
            {
                if (Profiles.Active != profile) return;
                var book = Profiles.Book;
                bool saved = ProfileCosmeticSave.TryCommit(book, profile, () =>
                {
                    CompanyIdentity.Store(book, profile, Draft());
                    return true;
                }, Profiles.TrySaveLocal);
                _status = LocalizationService.Get(saved ? "profile.company.saved" : "profile.company.failed");
                Rebuild();
            }, ButtonKind.Secondary, 14f));
            _content.Add(card);
        }

        VisualElement GuestCard(PlayerProfile profile)
        {
            var card = Card(14f);
            card.name = "guest-profile";
            bool en = IsEnglish;
            bool shared = GuestProfiles.Enabled(profile);
            card.Add(Ui.Text(en ? "Local profile · No Steam" : "Локальный профиль · Без Steam", 16, Theme.Gold, true));
            var note = Caption(en
                ? "Share your nickname, influence, matches, wins and game version with ViaTopia support. Your save stays on this device. Turning sharing off stops updates but keeps the last report."
                : "Можно отправлять команде ViaTopia ник, влияние, число партий и побед, версию игры. Сохранение останется на устройстве. После отключения последняя сводка останется на сервере.", 14, Theme.TextDim, 0, 5);
            note.style.whiteSpace = WhiteSpace.Normal;
            card.Add(note);
            var status = Caption("", 14, Theme.Text, 0, 6);
            status.style.whiteSpace = WhiteSpace.Normal;
            card.Add(status);
            var confirmed = Caption("", 13, Theme.TextDim, 0, 4);
            confirmed.name = "guest-last-confirmed";
            confirmed.style.whiteSpace = WhiteSpace.Normal;
            card.Add(confirmed);
            var comparison = Caption("", 14, Theme.Text, 0, 6);
            comparison.name = "guest-comparison";
            comparison.enableRichText = false;
            comparison.style.whiteSpace = WhiteSpace.Normal;
            card.Add(comparison);
            GuestProfiles.Comparison reviewed = null;
            string local = null;
            string Stats(string nickname, int wallet, int games, int wins) => en
                ? $"{nickname} · Influence {wallet} · Matches {games} · Wins {wins}"
                : $"{nickname} · Влияние {wallet} · Партий {games} · Побед {wins}";
            string LocalStats() => Stats(profile.name, profile.wallet, profile.games, profile.wins);
            var resolution = Ui.Row();
            resolution.style.flexWrap = Wrap.Wrap;
            resolution.style.marginTop = 6;
            bool IsCurrent() => _content.Contains(card) && Profiles.Active == profile && GuestProfiles.Enabled(profile);
            Action redraw = null;
            var retry = Btn(en ? "Retry now" : "Повторить сейчас", () =>
            {
                if (IsCurrent() && GuestProfiles.SendNow(profile)) redraw?.Invoke();
            }, ButtonKind.Secondary, 14);
            retry.name = "gamepad-guest-retry";
            var check = Btn(en ? "Check now" : "Сверить сейчас", () =>
            {
                if (!IsCurrent()) return;
                GuestProfiles.CheckNow(profile);
                redraw?.Invoke();
            }, ButtonKind.Secondary, 14);
            check.name = "gamepad-guest-check";
            var replace = Btn(en ? "Compare summaries" : "Сравнить сводки", () =>
            {
                if (!IsCurrent()) return;
                GuestProfiles.Compare(profile);
                redraw?.Invoke();
            }, ButtonKind.Secondary, 14);
            replace.name = "gamepad-guest-review";
            var confirm = Btn(en ? "Confirm upload" : "Подтвердить отправку", () =>
            {
                if (reviewed == null || !IsCurrent()) return;
                if (local == LocalStats()) GuestProfiles.Replace(profile, reviewed);
                else GuestProfiles.DismissComparison();
                reviewed = null;
                redraw?.Invoke();
            }, ButtonKind.Primary, 14);
            confirm.name = "gamepad-guest-confirm";
            var cancel = Btn(en ? "Cancel" : "Отмена", () =>
            {
                if (IsCurrent()) GuestProfiles.DismissComparison();
                reviewed = null;
                redraw?.Invoke();
            }, ButtonKind.Secondary, 14);
            cancel.name = "gamepad-guest-cancel";
            resolution.Add(check);
            resolution.Add(retry);
            resolution.Add(replace);
            resolution.Add(confirm);
            resolution.Add(cancel);
            card.Add(resolution);
            void UpdateStatus()
            {
                var state = shared ? GuestProfiles.Status : GuestProfiles.State.Off;
                bool conflict = state == GuestProfiles.State.Conflict;
                bool again = state == GuestProfiles.State.Retry || state == GuestProfiles.State.Unavailable;
                bool loading = conflict && GuestProfiles.Reviewing;
                reviewed = conflict ? GuestProfiles.Preview : null;
                Ui.Show(comparison, reviewed != null);
                if (reviewed != null)
                {
                    local = LocalStats();
                    var remote = reviewed.Missing ? (en ? "No summary" : "Сводки нет")
                        : Stats(reviewed.name, reviewed.wallet, reviewed.games, reviewed.wins);
                    comparison.text = en ? $"Device   {local}\nServer   {remote}"
                        : $"Устройство   {local}\nСервер   {remote}";
                }
                bool current = state == GuestProfiles.State.Current;
                var last = GuestProfiles.LastConfirmedUtc;
                Ui.Show(confirmed, shared && last.HasValue);
                if (shared && last.HasValue)
                {
                    var time = last.Value.ToLocalTime().ToString("dd.MM HH:mm:ss");
                    confirmed.text = GuestProfiles.LastWasCheck
                        ? (en ? $"Last read-only check · {time}" : $"Последняя сверка без записи · {time}")
                        : (en ? $"Last upload confirmed · {time}" : $"Последняя отправка подтверждена · {time}");
                }
                Ui.Show(resolution, conflict || again || current);
                Ui.Show(check, current);
                Ui.Show(retry, again);
                Ui.Show(replace, conflict && !loading && reviewed == null);
                Ui.Show(confirm, reviewed != null);
                Ui.Show(cancel, loading || reviewed != null);
                status.style.color = conflict || again ? Theme.Gold : Theme.Text;
                status.text = state switch
                {
                    GuestProfiles.State.Off => en ? "Sharing is off" : "Отправка выключена",
                    GuestProfiles.State.Current => en ? "Summary up to date" : "Сводка актуальна",
                    GuestProfiles.State.Checking => en ? "Checking server summary…" : "Сверяем сводку без записи…",
                    GuestProfiles.State.Sending => en ? "Sending…" : "Отправка…",
                    GuestProfiles.State.Conflict when loading => en ? "Reading server summary…" : "Загружаем сводку с сервера…",
                    GuestProfiles.State.Conflict when GuestProfiles.ReviewFailed => en
                        ? "Could not compare. Uploads remain paused. Try again."
                        : "Не удалось сравнить. Отправка приостановлена. Попробуйте ещё раз.",
                    GuestProfiles.State.Conflict when reviewed != null && reviewed.Missing => en
                        ? "Create a new server summary using the data on this device?"
                        : "Создать сводку на сервере по данным этого устройства?",
                    GuestProfiles.State.Conflict => reviewed != null
                        ? (en ? "Update the server summary with these local stats? Your save stays on this device."
                              : "Обновить сводку на сервере данными этого устройства? Локальное сохранение не изменится.")
                        : (en ? "The server summary has changed. Uploads are paused until you choose."
                              : "Сводка на сервере изменилась. Отправка приостановлена до вашего решения."),
                    GuestProfiles.State.Unavailable => en ? "Service unavailable" : "Служба недоступна",
                    GuestProfiles.State.Retry => en ? $"Retrying in {GuestProfiles.RetrySeconds} s"
                        : $"Повторная попытка через {GuestProfiles.RetrySeconds} с",
                    _ => en ? "Waiting to send" : "Ожидает отправки"
                };
            }
            redraw = UpdateStatus;
            UpdateStatus();
            if (shared) card.schedule.Execute(UpdateStatus).Every(1000);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginTop = 6;
            var toggle = Btn(shared ? (en ? "Stop sharing" : "Отключить отправку") :
                (en ? "Share summary" : "Отправлять сводку"), () =>
            {
                if (!_content.Contains(card) || Profiles.Active != profile) return;
                if (GuestProfiles.SetEnabled(profile, !shared)) Rebuild();
                else status.text = en ? "Could not save your choice" : "Не удалось сохранить выбор";
            }, ButtonKind.Secondary, 14);
            toggle.name = "gamepad-guest-share";
            actions.Add(toggle);
            if (shared)
            {
                var copy = Btn(en ? "Copy support ID" : "Скопировать ID", () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    string id = GuestProfiles.Id(profile);
                    if (string.IsNullOrEmpty(id)) return;
                    GUIUtility.systemCopyBuffer = id;
                    _statusLabel.text = en ? "Support ID copied" : "ID для поддержки скопирован";
                    Ui.Show(_statusLabel, true);
                }, ButtonKind.Secondary, 14);
                copy.name = "gamepad-guest-copy";
                actions.Add(copy);
            }
            card.Add(actions);
            return card;
        }

        void NicknameEditor(VisualElement card, PlayerProfile profile)
        {
            if (Profiles.RestoredFromBackup)
                card.Add(Ui.Text(IsEnglish ? "Profile restored from backup. Check your recent progress."
                    : "Профиль восстановлен из резервной копии. Проверьте последние изменения.", 14f, Theme.Gold, true));
            if (Profiles.BackupFailed)
                card.Add(Ui.Text(IsEnglish ? "Profile saved, but backup failed. Check free disk space."
                    : "Профиль сохранён, но копию создать не удалось. Проверьте свободное место.", 14f, Theme.Gold, true));
            if (Profiles.ReadFailed)
                card.Add(Ui.Text(IsEnglish ? "Could not load your profile. Saving is disabled for this session."
                    : "Не удалось загрузить профиль. Сохранение профиля отключено до перезапуска.", 14f, Theme.Gold, true));
            card.Add(Ui.Text(IsEnglish ? "Only the first human player earns progress in local games. Other players are guests."
                : "В локальной партии прогресс получает первый игрок-человек. Остальные играют как гости.", 14f, Theme.TextDim));

            var row = Ui.Row();
            row.style.marginTop = 8;
            row.style.marginBottom = 8;
            row.style.flexWrap = Wrap.Wrap;
            var field = Field(profile.name, 16);
            field.name = "account-nickname";
            field.style.width = 260;
            field.style.maxWidth = Length.Percent(100);
            row.Add(field);
            var rename = Btn(LocalizationService.Get("menu.profile.088"), () =>
            {
                if (!_content.Contains(card) || Profiles.Active != profile) return;
                _status = Profiles.SetNickname(profile, field.value, _setup);
                if (_status != null)
                {
                    _statusLabel.text = _status;
                    Ui.Show(_statusLabel, true);
                    field.Focus();
                    return;
                }
                _setupChanged?.Invoke();
                _status = IsEnglish ? "Nickname saved" : "Никнейм сохранён";
                Rebuild();
            }, ButtonKind.Secondary, 15);
            rename.name = "gamepad-save-nickname";
            row.Add(rename);
            card.Add(row);
        }

        /// <summary>Кнопка в палитре профиля: главная — оранжевая с тёмным текстом, обычная — сине-серая, «призрак» — прозрачная.</summary>
        static UnityEngine.UIElements.Button Btn(string text, Action onClick, ButtonKind kind = ButtonKind.Primary, float fontSize = 16f)
        {
            float size = Mathf.Max(14, fontSize);
            var button = kind == ButtonKind.Primary
                ? Ui.Button(text, onClick, ProfileRed, new Color32(240, 56, 76, 255), Theme.Text, size)
                : kind == ButtonKind.Secondary
                    ? Ui.Button(text, onClick, ProfileBlue, ProfileHover, Theme.Text, size)
                    : Ui.Button(text, onClick, kind, size);
            Ui.Radius(button, 3);
            button.style.minHeight = 36;
            button.style.borderBottomWidth = 3;
            button.style.borderBottomColor = (Color)new Color32(8, 23, 45, 190);
            return button;
        }

        /// <summary>Карточка в палитре профиля.</summary>
        static VisualElement Card(float padding = 14f)
        {
            var card = Ui.Card(padding);
            card.style.backgroundColor = ProfileSurface;
            Ui.Radius(card, 4);
            Ui.Border(card, 1, new Color32(53, 82, 116, 255));
            return card;
        }

        /// <summary>Фильтры профиля.</summary>
        static UnityEngine.UIElements.Button Chip(string text, bool active, Action onClick)
        {
            var chip = Btn(text, onClick, active ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
            chip.style.minHeight = 35f;
            chip.style.marginBottom = 5;
            if (active) chip.style.borderBottomColor = Theme.Gold;
            chip.style.marginRight = 6f;
            Ui.Padding(chip, 4f, 12f);
            return chip;
        }

        /// <summary>В колонках детям запрещаем сжиматься по высоте; в строках не трогаем (там текст должен переноситься).</summary>
        static void NoShrink(VisualElement element)
        {
            bool row = element.style.flexDirection.keyword == StyleKeyword.Undefined
                       && element.style.flexDirection.value == FlexDirection.Row;
            foreach (var child in element.Children())
            {
                if (!row) child.style.flexShrink = 0f;
                NoShrink(child);
            }
        }

        /// <summary>Поле ввода в стиле меню: заметный фон, рамка и светлый текст.</summary>
        internal static TextField Field(string value, int maxLength)
        {
            var field = new TextField { value = value, maxLength = maxLength };
            field.style.fontSize = 16f;
            field.style.color = Theme.Text;
            Ui.Margin(field, 0f);
            var input = field.Q(className: TextField.inputUssClassName) ?? field;
            input.style.backgroundColor = (Color)new Color32(9, 24, 43, 255);
            input.style.color = Theme.Text;
            input.style.minHeight = 36f;
            Ui.Radius(input, 3f);
            Ui.Border(input, 1f, Theme.TextDim);
            Ui.Padding(input, 6f, 10f);
            GamepadTextEntry.InstallFocusBorder(field, input, Theme.TextDim);
            return field;
        }

        static Label Caption(string text, float size, Color color, float marginRight, float marginTop = 0f)
        {
            var label = Ui.Text(text, Mathf.Max(size, 14f), color == Theme.TextDim ? ProfileMuted : color);
            label.style.marginRight = marginRight;
            label.style.marginTop = marginTop;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }
    }
}
