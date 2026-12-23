using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Tab = CityHighways.Presentation.ProfileSection;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Profile overview, wardrobe, collection, achievements and mastery; wallet and style remain accessible from overview.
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
        readonly Button _walletButton;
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

        // Персонаж
        string _slot = "hat";
        WardrobeFilter _wardrobeFilter;
        WardrobeSort _wardrobeSort;
        string _wardrobeSearch = "";
        bool _wardrobePresetsOpen, _wardrobeChangesOpen;
        bool _compareWorn;
        Outfit _tryOn;
        TurntableCharacter _turntable;
        ProfileAvatarPreviewStage _avatarStage;
        string _animateSlot;
        VisualElement _itemInfo;
        VisualElement _ghost;
        CharacterItem _dragItem;
        VisualElement _pressTile;
        Vector2 _pressPosition;
        int _pressPointer = -1;
        bool _dragging, _justDragged;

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
            Root.style.backgroundColor = new Color(GameColors.Background.r, GameColors.Background.g, GameColors.Background.b, 0.94f);
            Ui.Radius(Root, 16f);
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
            AddTab(tabs, Tab.Wardrobe, MenuIcon.Glyph.Palette, LocalizationService.Get("profile.v2.wardrobe"));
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
            _scroll.Add(_content);

            _turntable = new TurntableCharacter(230f);
            _avatarStage = new ProfileAvatarPreviewStage(_turntable);
            Rebuild();
        }

        void Navigate(Tab section)
        {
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
            var button = Btn("", () => Navigate(tab), ButtonKind.Secondary, 14f);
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
                var ink = active ? GameColors.AccentText : Theme.Text;
                pair.Value.button.style.backgroundColor = active ? GameColors.Accent : GameColors.Button;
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
                ++_scrollRevision;
                _restoringTab = false;
                _tabOffsets.Clear();
                _achievementQuery = _walletQuery = "";
                _historyFilter = "all";
                _walletPage = 0;
                _achievementFilter = AchievementFilter.All;
                _sortByReward = false;
                _scroll.scrollOffset = Vector2.zero;
                _tryOn = null;
                _compareWorn = false;
                _wardrobeFilter = WardrobeFilter.All;
                _wardrobeSort = WardrobeSort.Recommended;
                _wardrobeSearch = "";
                _wardrobePresetsOpen = _wardrobeChangesOpen = false;
                _stylePreview.Clear();
                _styleFilter = StyleFilter.All;
                _styleQuery = "";
                _styleCompare = _stylePriceOrder = false;
                _animateSlot = null;
                _spinActive = false;
                _spinItems = null;
                _lastResult = null;
                _spinCrate = null;
            }
            if (_tab != Tab.Collection) FinishSpin(false);
            _walletButton.text = string.Format(LocalizationService.Get("profile.containers.wallet"), profile.wallet);
            _title.text = LocalizationService.Get("menu.profile.012") + profile.name;
            _title.tooltip = _title.text;
            _idChip.text = profile.IsSteam ? $"ID Steam: {profile.steamId}" : "";
            Ui.Show(_idChip, profile.IsSteam);
            _statusLabel.text = _status;
            Ui.Show(_statusLabel, !string.IsNullOrEmpty(_status));
            StyleTabs();
            CancelWardrobeDrag();
            _content.Clear();
            _frames.Clear();
            _pulsing.Clear();
            switch (_tab)
            {
                case Tab.Overview: OverviewTab(profile); break;
                case Tab.Wardrobe: CharacterTab(profile); break;
                case Tab.Achievements: AchievementsTab(profile); break;
                case Tab.Wallet: AddOverviewReturn(); WalletTab(profile); break;
                case Tab.Style: AddOverviewReturn(); StyleTab(profile); break;
                case Tab.Collection: ContainersTab(profile); break;
                case Tab.Mastery: MasteryTab(profile); break;
                default: OverviewTab(profile); break;
            }
            _walletButton.text = string.Format(LocalizationService.Get("profile.containers.wallet"), profile.wallet);
            // В прокрутке блоки не должны сжиматься: иначе заголовки наезжают на содержимое.
            NoShrink(_content);
        }

        /// <summary>Анимации вкладки: поворот персонажа, рамки, «пульс» новых достижений.</summary>
        public void Tick(float dt)
        {
            if (_tab == Tab.Overview && !ReferenceEquals(_visibleConflict, CloudProfiles.ConflictFor(_shownProfile)))
                Rebuild();
            _time += dt;
            if (_tab == Tab.Overview || _tab == Tab.Wardrobe)
            {
                _turntable.Tick(dt);
                // F3 — отладка слоёв: сокеты (точки привязки) и рамки надетых вещей поверх персонажа.
                var keyboard = UnityEngine.InputSystem.Keyboard.current;
                if (_tab == Tab.Wardrobe && keyboard != null && keyboard.f3Key.wasPressedThisFrame)
                {
                    CharacterLayers.ShowDebug = !CharacterLayers.ShowDebug;
                    _turntable.RefreshDebug();
                    _avatarStage.SetDebugFallback(CharacterLayers.ShowDebug);
                }
            }
            if (_tab == Tab.Collection) TickContainers(dt);
            foreach (var frame in _frames) frame.Tick(dt);
            float pulse = 1f + 0.03f * Mathf.Sin(_time * 5f);
            foreach (var element in _pulsing) element.style.scale = new Scale(new Vector3(pulse, pulse, 1f));
        }

        // ================================================================== Персонаж

        void CharacterTab(PlayerProfile profile)
        {
            var row = Ui.Row();
            // Карточки персонажа и гардероба — на всю высоту вкладки (она у всех вкладок одна).
            row.style.alignItems = Align.Stretch;
            row.style.minHeight = ContentHeight - 4f;
            row.style.width = Length.Percent(100f);
            row.style.minWidth = 0f;
            row.name = "profile-wardrobe-layout";
            _content.Add(row);

            var worn = profile.Outfit;
            var shown = _tryOn ?? worn;
            if (_tryOn == null) _compareWorn = false;
            var previewLook = _compareWorn ? worn : shown;

            var left = Card(14f);
            left.style.alignItems = Align.Center;
            left.style.marginRight = 14f;
            left.style.width = InterfaceLayout.ProfileSidebarWidth;
            left.style.minWidth = 258f;
            left.style.flexShrink = 0f;
            left.style.justifyContent = Justify.FlexStart;
            left.name = "profile-wardrobe-preview";
            left.Add(Ui.Text(LocalizationService.Get("menu.profile.005"), 18f, Theme.Text, true));
            var hint = Ui.Text(LocalizationService.Get("menu.profile.013"), 12f, Theme.TextDim);
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            hint.style.marginBottom = 8f;
            left.Add(hint);
            _avatarStage.RemoveFromHierarchy();
            _turntable.Set(previewLook, _compareWorn ? null : _animateSlot);
            _animateSlot = null;
            _avatarStage.Show(ProfileAppearance.FromOutfit(previewLook), CharacterLayers.ShowDebug);
            left.Add(_avatarStage);
            var viewControls = Ui.Row();
            viewControls.style.flexWrap = Wrap.Wrap;
            viewControls.style.justifyContent = Justify.Center;
            var viewButtons = new List<Button>();
            void ViewButton(string label, string key, Action action)
            {
                var button = Btn(label, action, ButtonKind.Secondary, 13f);
                button.tooltip = LocalizationService.Get("profile.wardrobe.view." + key);
                button.style.marginRight = 4f; button.style.marginBottom = 4f;
                viewButtons.Add(button); viewControls.Add(button);
            }
            ViewButton("↶", "left", () => _avatarStage.RotateView(-15f));
            ViewButton("↷", "right", () => _avatarStage.RotateView(15f));
            ViewButton("−", "out", () => _avatarStage.ZoomView(-.1f));
            ViewButton("+", "in", () => _avatarStage.ZoomView(.1f));
            ViewButton("⌂", "reset", _avatarStage.ResetView);
            foreach (int angle in new[] { 0, 90, 180, 270 })
            {
                int fixedAngle = angle;
                ViewButton(fixedAngle + "°", "angle", () => _avatarStage.SetViewAngle(fixedAngle));
            }
            var fallbackNote = Ui.Text(LocalizationService.Get("profile.wardrobe.view.2d"), 11f, Theme.TextDim);
            left.Add(viewControls); left.Add(fallbackNote);
#if UNITY_EDITOR
            _avatarStage.ScenarioControls.RemoveFromHierarchy();
            left.Add(_avatarStage.ScenarioControls);
#endif
            void UpdateViewControls()
            {
                bool threeD = _avatarStage.IsShowing3D;
                foreach (var button in viewButtons) Ui.SetEnabled(button, threeD);
                Ui.Show(fallbackNote, !threeD);
            }
            UpdateViewControls();
            viewControls.schedule.Execute(UpdateViewControls).Every(250);

            if (_tryOn != null)
            {
                var note = Ui.Text(LocalizationService.Get(_compareWorn ? "profile.wardrobe.state.worn" : "menu.profile.014"), 13f, GameColors.Warning, true);
                note.style.marginTop = 8f;
                left.Add(note);
                var changes = ProfileWardrobePolicy.ChangedSlots(worn, shown);
                var compare = Btn(LocalizationService.Get(_compareWorn ? "profile.wardrobe.compare.try" : "profile.wardrobe.compare.worn"),
                    () => { _compareWorn = !_compareWorn; Rebuild(); }, ButtonKind.Secondary, 13f);
                left.Add(compare);
                var summary = Ui.Text(string.Format(LocalizationService.Get("profile.wardrobe.changes"), changes.Length), 12f, Theme.TextDim);
                summary.style.whiteSpace = WhiteSpace.Normal;
                var changeDetails = Ui.Column();
                changeDetails.name = "profile-wardrobe-change-details";
                left.Add(CollapsibleWardrobePanel(summary.text, changeDetails, _wardrobeChangesOpen,
                    open => _wardrobeChangesOpen = open));
                // Review and undo each pending slot without buying, equipping or
                // discarding the rest of the draft.
                string ItemName(Outfit look, string slot) =>
                    CharacterCatalog.Item(look.Get(slot))?.DisplayName ??
                    LocalizationService.Get("profile.wardrobe.item.none");
                foreach (string changed in changes)
                {
                    string slot = changed;
                    var changeRow = Ui.Row();
                    changeRow.style.alignItems = Align.Center;
                    changeRow.style.marginTop = 4f;
                    changeRow.style.flexWrap = Wrap.Wrap;
                    var description = Ui.Text(string.Format(LocalizationService.Get("profile.wardrobe.change.detail"),
                        CharacterCatalog.SlotTitle(slot), ItemName(worn, slot), ItemName(shown, slot)), 12f, Theme.Text);
                    description.style.whiteSpace = WhiteSpace.Normal;
                    description.style.flexGrow = 1f;
                    description.style.flexShrink = 1f;
                    changeRow.Add(description);
                    var restore = Btn(LocalizationService.Get("profile.wardrobe.change.restore"), () =>
                    {
                        if (!ProfileWardrobePolicy.TryRestoreSlot(profile.Outfit, _tryOn, slot, out var restored)) return;
                        _tryOn = ProfileWardrobePolicy.ChangedSlots(profile.Outfit, restored).Length == 0 ? null : restored;
                        _compareWorn = false;
                        _animateSlot = slot;
                        _status = "";
                        Rebuild();
                    }, ButtonKind.Secondary, 12f);
                    restore.tooltip = CharacterCatalog.SlotTitle(slot);
                    restore.style.flexShrink = 0f;
                    changeRow.Add(restore);
                    changeDetails.Add(changeRow);
                }
                bool allowed = ProfileWardrobePolicy.TryPlan(profile, shown, out var toBuy, out long total, out var planError);
                var apply = Btn(toBuy.Length > 0
                    ? string.Format(LocalizationService.Get("profile.wardrobe.buy.outfit"), total)
                    : LocalizationService.Get("menu.profile.016"), () =>
                {
                    if (ProfileWardrobePolicy.TryApply(profile, _tryOn, true, out var error))
                    {
                        Profiles.Save();
                        _tryOn = null; _compareWorn = false;
                        _status = LocalizationService.Get("menu.profile.017");
                    }
                    else _status = LocalizationService.Get(error);
                    Rebuild();
                }, ButtonKind.Primary, 14f);
                apply.style.marginTop = 6f;
                Ui.SetEnabled(apply, allowed);
                apply.style.width = Length.Percent(100f);
                left.Add(apply);
                if (!allowed)
                {
                    var errorLabel = Ui.Text(LocalizationService.Get(planError), 12f, GameColors.Warning);
                    errorLabel.style.whiteSpace = WhiteSpace.Normal;
                    errorLabel.style.width = Length.Percent(100f);
                    left.Add(errorLabel);
                }
                var cancel = Btn(LocalizationService.Get("menu.profile.018"), () =>
                {
                    _tryOn = null;
                    _compareWorn = false;
                    _status = "";
                    Rebuild();
                }, ButtonKind.Ghost, 13f);
                cancel.style.marginTop = 6f;
                left.Add(cancel);
            }
            // Что надето, но не видно (под свитером не видно галстука и т. п.).
            foreach (var slot in CharacterCatalog.Slots)
            {
                var cover = previewLook.HiddenBy(slot);
                if (cover == null) continue;
                var hidden = Ui.Text(string.Format(LocalizationService.Get("profile.wardrobe.item.covered"),
                    CharacterCatalog.Item(previewLook.Get(slot))?.DisplayName ?? CharacterCatalog.SlotTitle(slot),
                    cover.DisplayName), 12f, Theme.TextDim);
                hidden.style.unityTextAlign = TextAnchor.MiddleCenter;
                hidden.style.marginTop = 6f;
                hidden.style.whiteSpace = WhiteSpace.Normal;
                left.Add(hidden);
            }
            row.Add(left);

            var right = Card(14f);
            right.style.flexGrow = 1f;
            right.style.flexShrink = 1f;
            right.style.minWidth = 0f;
            right.name = "profile-wardrobe-catalog";
            string gender = shown.Gender;
            right.Add(Ui.Text(LocalizationService.Get("profile.wardrobe.layout.catalog"), 18f, Theme.Text, true));
            right.Add(GenderSwitch(profile, gender));
            var availableSlots = CharacterCatalog.AvailableSlots(gender).ToArray();
            _slot = ProfileWardrobePolicy.ResolveGroupSlot(availableSlots, null, _slot) ?? "body";
            string selectedGroup = ProfileWardrobePolicy.Group(_slot);
            var groups = Ui.Row();
            groups.style.flexWrap = Wrap.Wrap;
            groups.name = "profile-wardrobe-groups";
            foreach (string group in ProfileWardrobePolicy.AvailableGroups(availableSlots))
            {
                string chosen = group;
                var groupButton = Btn(LocalizationService.Get("profile.wardrobe.group." + chosen), () =>
                {
                    string next = ProfileWardrobePolicy.ResolveGroupSlot(availableSlots, chosen, _slot);
                    if (next != null && next != _slot) { _slot = next; Rebuild(); }
                }, chosen == selectedGroup ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
                groupButton.style.marginRight = 6f;
                groupButton.style.marginBottom = 6f;
                groupButton.style.minHeight = 32f;
                groups.Add(groupButton);
            }
            right.Add(groups);
            var slots = Ui.Row();
            slots.name = "profile-wardrobe-slots";
            slots.style.flexWrap = Wrap.Wrap;
            foreach (string slot in availableSlots.Where(s => ProfileWardrobePolicy.Group(s) == selectedGroup))
            {
                string chosen = slot;
                var progress = ProfileWardrobePolicy.SlotProgress(profile, slot, gender);
                var tab = Btn(string.Format(LocalizationService.Get("profile.wardrobe.slot.progress"),
                    CharacterCatalog.SlotTitle(slot), progress.owned, progress.total), () => { _slot = chosen; Rebuild(); },
                    slot == _slot ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
                tab.style.marginRight = 6f;
                tab.style.marginBottom = 6f;
                tab.style.minHeight = 32f;
                slots.Add(tab);
            }
            right.Add(slots);
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            foreach (WardrobeFilter filter in Enum.GetValues(typeof(WardrobeFilter)))
            {
                var chosen = filter;
                var button = Btn(LocalizationService.Get("profile.wardrobe.filter." + filter.ToString().ToLowerInvariant()),
                    () => { _wardrobeFilter = chosen; Rebuild(); }, filter == _wardrobeFilter ? ButtonKind.Primary : ButtonKind.Secondary, 12f);
                button.style.marginRight = 5f; button.style.marginBottom = 5f;
                filters.Add(button);
            }
            right.Add(filters);
            var resetFilters = Btn(LocalizationService.Get("profile.wardrobe.filters.reset"), () =>
            {
                _wardrobeFilter = WardrobeFilter.All;
                _wardrobeSort = WardrobeSort.Recommended;
                _wardrobeSearch = "";
                Rebuild();
            }, ButtonKind.Secondary, 12f);
            right.Add(resetFilters);

            var searchRow = Ui.Row();
            searchRow.style.alignItems = Align.Center;
            searchRow.style.flexWrap = Wrap.Wrap;
            var search = Field(_wardrobeSearch, ProfileWardrobePolicy.SearchLimit);
            search.label = LocalizationService.Get("profile.wardrobe.search");
            search.style.flexGrow = 1f;
            search.style.flexBasis = 240f;
            search.style.minWidth = 0f;
            search.style.maxWidth = Length.Percent(100f);
            searchRow.Add(search);
            var clearSearch = Btn(LocalizationService.Get("profile.wardrobe.search.clear"), () => search.value = "",
                ButtonKind.Secondary, 12f);
            searchRow.Add(clearSearch);
            right.Add(searchRow);
            var sorts = (WardrobeSort[])Enum.GetValues(typeof(WardrobeSort));
            var sortLabels = sorts.Select(s => LocalizationService.Get("profile.wardrobe.sort." + s.ToString().ToLowerInvariant())).ToList();
            var sortField = new DropdownField(LocalizationService.Get("profile.wardrobe.sort"), sortLabels,
                Mathf.Max(0, Array.IndexOf(sorts, _wardrobeSort)));
            right.Add(sortField);
            var countLabel = Ui.Text("", 12f, Theme.TextDim);
            right.Add(countLabel);
            var grid = Ui.Row();
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.FlexStart;
            grid.style.marginTop = 6f;
            right.Add(grid);
            // Refresh just the tiles, not the avatar stage or search field.
            void RefreshItemGrid()
            {
                CancelWardrobeDrag();
                grid.Clear();
                var matching = ProfileWardrobePolicy.SortItems(
                    CharacterCatalog.ItemsIn(_slot, gender).Where(i =>
                        ProfileWardrobePolicy.Matches(i, profile, _wardrobeFilter) &&
                        ProfileWardrobePolicy.MatchesSearch(i, _wardrobeSearch)),
                    _wardrobeSort, shown.Get(_slot), worn.Get(_slot));
                if (ProfileWardrobePolicy.NormalizeSearch(_wardrobeSearch).Length == 0 &&
                    !CharacterCatalog.IsRequired(_slot) &&
                    (_wardrobeFilter == WardrobeFilter.All || _wardrobeFilter == WardrobeFilter.Owned))
                    grid.Add(ClothingTile(profile, null, worn, shown));
                foreach (var item in matching) grid.Add(ClothingTile(profile, item, worn, shown));
                countLabel.text = string.Format(LocalizationService.Get("profile.wardrobe.search.count"), matching.Length);
                if (grid.childCount == 0)
                    grid.Add(Ui.Text(LocalizationService.Get("profile.wardrobe.empty"), 13f, Theme.TextDim));
                Ui.SetEnabled(clearSearch, !string.IsNullOrEmpty(_wardrobeSearch));
            }
            search.RegisterValueChangedCallback(change =>
            {
                _wardrobeSearch = change.newValue ?? "";
                RefreshItemGrid();
                ShowItemInfo(profile, CharacterCatalog.Item(shown.Get(_slot)), _slot, shown);
            });
            sortField.RegisterValueChangedCallback(change =>
            {
                int index = sortLabels.IndexOf(change.newValue);
                if (index < 0) return;
                _wardrobeSort = sorts[index];
                RefreshItemGrid();
                ShowItemInfo(profile, CharacterCatalog.Item(shown.Get(_slot)), _slot, shown);
            });
            RefreshItemGrid();
            // Описание вещи: по умолчанию — надетой (или примеряемой) в этом слоте, при наведении — той, что под курсором.
            _itemInfo = Ui.Column();
            _itemInfo.style.marginTop = 6f;
            _itemInfo.style.minHeight = 64f;
            _itemInfo.style.backgroundColor = new Color(0f, 0f, 0f, 0.18f);
            Ui.Radius(_itemInfo, 10f);
            Ui.Padding(_itemInfo, 8f, 10f);
            right.Add(_itemInfo);
            ShowItemInfo(profile, CharacterCatalog.Item(shown.Get(_slot)), _slot, shown);
            var legend = Ui.Row();
            legend.style.marginTop = 8f;
            legend.style.flexWrap = Wrap.Wrap;
            foreach (Rarity.Level level in Enum.GetValues(typeof(Rarity.Level)))
            {
                var dot = Ui.Box();
                dot.style.width = 10f;
                dot.style.height = 10f;
                dot.style.marginRight = 5f;
                dot.style.backgroundColor = Rarity.ColorOf(level);
                Ui.Radius(dot, 5f);
                legend.Add(dot);
                var label = Ui.Text(Rarity.Title(level), 12f, Theme.TextDim);
                label.style.marginRight = 14f;
                legend.Add(label);
            }
            right.Add(legend);
            right.Add(CollapsibleWardrobePanel(LocalizationService.Get("profile.wardrobe.preset.title"),
                WardrobePresets(profile, shown), _wardrobePresetsOpen, open => _wardrobePresetsOpen = open));
            row.Add(right);

            // A vertical page already owns scrolling; stack panels rather than
            // introducing an inner scroll view or clipping the catalog.
            bool stacked = false;
            row.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                if (evt.target != row) return;
                float width = evt.newRect.width;
                if (float.IsNaN(width) || float.IsInfinity(width) || width <= 0f) return;
                bool next = ProfileWardrobePolicy.UseStackedLayout(width, InterfaceLayout.ProfileSidebarWidth);
                if (next == stacked) return;
                stacked = next;
                row.style.flexDirection = stacked ? FlexDirection.Column : FlexDirection.Row;
                left.style.marginRight = stacked ? 0f : 14f;
                left.style.marginBottom = stacked ? 10f : 0f;
                left.style.minWidth = stacked ? 0f : 258f;
                if (stacked) left.style.width = Length.Percent(100f);
                else left.style.width = InterfaceLayout.ProfileSidebarWidth;
                right.style.flexGrow = stacked ? 0f : 1f;
                right.style.flexShrink = stacked ? 0f : 1f;
            });
        }

        static VisualElement CollapsibleWardrobePanel(string caption, VisualElement content, bool expanded, Action<bool> changed)
        {
            var panel = Ui.Column();
            panel.style.width = Length.Percent(100f);
            panel.style.marginTop = 8f;
            Button header = null;
            void Update()
            {
                header.text = (expanded ? "▾ " : "▸ ") + caption;
                content.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            }
            header = Btn("", () =>
            {
                expanded = !expanded;
                changed?.Invoke(expanded);
                Update();
            }, ButtonKind.Secondary, 13f);
            header.style.minHeight = 34f;
            header.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(header);
            panel.Add(content);
            Update();
            return panel;
        }

        /// <summary>
        /// Переключатель «Мужчина / Женщина»: у каждого пола своя фигура и свой гардероб. Наряд другого пола
        /// запоминается и возвращается при обратном переключении; купленные вещи остаются за профилем.
        /// </summary>
        VisualElement WardrobePresets(PlayerProfile profile, Outfit shown)
        {
            var box = Card(8f);
            box.style.marginBottom = 8f;
            var hint = Ui.Text(LocalizationService.Get("profile.wardrobe.preset.hint"), 11f, Theme.TextDim);
            hint.style.whiteSpace = WhiteSpace.Normal;
            box.Add(hint);
            string owner = CampaignStorage.Owner(profile);
            string gender = shown.Gender;
            for (int i = 0; i < ProfileWardrobePolicy.PresetCount; i++)
            {
                int index = i;
                bool available = ProfileWardrobePolicy.TryReadPreset(owner, gender, index, out var saved);
                var row = Ui.Row();
                row.style.flexWrap = Wrap.Wrap;
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4f;
                var label = Ui.Text(string.Format(LocalizationService.Get("profile.wardrobe.preset.slot"), index + 1,
                    available ? LocalizationService.Get("profile.wardrobe.preset.saved") :
                        LocalizationService.Get("profile.wardrobe.preset.empty")), 12f, Theme.TextDim);
                label.style.flexGrow = 1f;
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                if (available)
                {
                    var top = CharacterCatalog.Item(saved.Get("top"))?.DisplayName;
                    var bottom = CharacterCatalog.Item(saved.Get("bottom"))?.DisplayName;
                    label.tooltip = string.Join(" / ", new[] { top, bottom }.Where(s => !string.IsNullOrEmpty(s)));
                }
                var preview = Btn(LocalizationService.Get("profile.wardrobe.preset.preview"), () =>
                {
                    if (!ProfileWardrobePolicy.TryReadPreset(CampaignStorage.Owner(profile), profile.Outfit.Gender, index, out var look))
                    {
                        _status = LocalizationService.Get("profile.wardrobe.preset.failed"); Rebuild(); return;
                    }
                    _tryOn = ProfileWardrobePolicy.ChangedSlots(profile.Outfit, look).Length == 0 ? null : look;
                    _compareWorn = false;
                    _animateSlot = null;
                    _status = LocalizationService.Get("profile.wardrobe.preset.loaded");
                    Rebuild();
                }, ButtonKind.Secondary, 12f);
                Ui.SetEnabled(preview, available);
                preview.style.marginRight = 4f;
                row.Add(preview);
                var save = Btn(LocalizationService.Get(available ? "profile.wardrobe.preset.replace" : "profile.wardrobe.preset.save"), () =>
                {
                    var current = _tryOn ?? profile.Outfit;
                    string identity = CampaignStorage.Owner(profile, true);
                    bool ok = ProfileWardrobePolicy.TryStorePreset(identity, current.Gender, index, current);
                    _status = LocalizationService.Get(ok ? "profile.wardrobe.preset.stored" : "profile.wardrobe.preset.failed");
                    Rebuild();
                }, ButtonKind.Secondary, 12f);
                save.style.marginRight = 4f;
                row.Add(save);
                var clear = Btn(LocalizationService.Get("profile.wardrobe.preset.clear"), () =>
                {
                    bool ok = ProfileWardrobePolicy.TryClearPreset(CampaignStorage.Owner(profile), gender, index);
                    _status = LocalizationService.Get(ok ? "profile.wardrobe.preset.cleared" : "profile.wardrobe.preset.failed");
                    Rebuild();
                }, ButtonKind.Ghost, 12f);
                Ui.SetEnabled(clear, available);
                row.Add(clear);
                box.Add(row);
            }
            return box;
        }

        VisualElement GenderSwitch(PlayerProfile profile, string gender)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 10f;
            var caption = Ui.Text(IsEnglish ? "Character:" : "Персонаж:", 14f, Theme.TextDim, true);
            caption.style.marginRight = 10f;
            row.Add(caption);
            foreach (var g in new[] { CharacterCatalog.Male, CharacterCatalog.Female })
            {
                string chosen = g;
                bool active = g == gender;
                var button = Btn((g == CharacterCatalog.Male ? "♂ " : "♀ ") + CharacterCatalog.GenderTitle(g), () =>
                {
                    if (active) return;
                    if (!AppearanceSaved(Profiles.SetGender(profile, chosen))) return;
                    _tryOn = null;
                    _animateSlot = "body";
                    _status = chosen == CharacterCatalog.Female ? LocalizationService.Get("menu.profile.019") : LocalizationService.Get("menu.profile.020");
                    Rebuild();
                }, active ? ButtonKind.Primary : ButtonKind.Secondary, 14f);
                button.style.marginRight = 6f;
                button.style.minWidth = 130f;
                row.Add(button);
            }
            return row;
        }

        bool AppearanceSaved(string error)
        {
            if (error == null) return true;
            _tryOn = null;
            _stylePreview.Clear();
            _styleCompare = false;
            _status = error;
            Rebuild();
            return false;
        }

        /// <summary>
        /// Вещь в гардеробе: изображение самого предмета, название, редкость, цена и кнопка.
        /// Клик — примерить, перетащить на персонажа — надеть (или примерить, если ещё не куплено).
        /// item == null — «ничего» для необязательного слота.
        /// </summary>
        VisualElement ClothingTile(PlayerProfile profile, CharacterItem item, Outfit worn, Outfit shown)
        {
            string id = item?.id ?? "";
            string slot = _slot;
            bool wearing = worn.Get(slot) == id;
            bool trying = _tryOn != null && _tryOn.Get(slot) == id && !wearing;
            bool has = item == null || profile.HasClothing(item);
            var rarity = Rarity.ColorOf(item?.Level ?? Rarity.Level.Common);

            var tile = Ui.Column();
            tile.pickingMode = PickingMode.Position;
            tile.style.width = 124f;
            tile.style.marginRight = 8f;
            tile.style.marginBottom = 8f;
            tile.style.alignItems = Align.Center;
            tile.style.backgroundColor = wearing ? GameColors.ButtonHover : GameColors.Button;
            Ui.Radius(tile, 10f);
            Ui.Padding(tile, 6f, 4f);
            Ui.Border(tile, wearing || trying ? 2f : 1f, wearing ? GameColors.Accent : trying ? GameColors.Warning : new Color(rarity.r, rarity.g, rarity.b, 0.7f));
            tile.style.borderTopWidth = 4f;
            tile.style.borderTopColor = rarity;
            Ui.Transitions(tile, "translate", "background-color");

            tile.Add(new WardrobeItemPreview(item, shown.Tone));
            var name = Ui.Text(item?.DisplayName ?? LocalizationService.Get("profile.wardrobe.item.none"), 12f, Theme.Text, true);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            name.style.marginTop = 4f;
            name.style.height = 34f;
            name.style.width = Length.Percent(100f);
            name.style.whiteSpace = WhiteSpace.Normal;
            tile.Add(name);
            var rarityRow = Ui.Row();
            rarityRow.style.height = 24f;
            rarityRow.style.alignItems = Align.Center;
            rarityRow.style.justifyContent = Justify.Center;
            if (item != null) rarityRow.Add(Rarity.Tag(item.Level));
            tile.Add(rarityRow);
            tile.Add(Ui.Text(LocalizationService.Get(trying ? "profile.wardrobe.state.try" : wearing ? "profile.wardrobe.state.worn" :
                has ? "profile.wardrobe.state.owned" : "profile.wardrobe.state.unowned"), 11f, trying ? GameColors.Warning : Theme.TextDim));

            UnityEngine.UIElements.Button button;
            if (wearing)
            {
                button = Btn(LocalizationService.Get("menu.profile.024"), () => { }, ButtonKind.Ghost, 12f);
                Ui.SetEnabled(button, false);
            }
            else if (has)
                button = Btn(LocalizationService.Get("menu.profile.025"), () => Apply(profile, item, slot, true), ButtonKind.Secondary, 12f);
            else
            {
                button = Btn(string.Format(LocalizationService.Get("profile.wardrobe.buy.item"), item.price), () =>
                {
                    var error = Profiles.BuyClothing(profile, item);
                    _status = error ?? $"Куплено и надето: {item.DisplayName}.";
                    if (error == null)
                    {
                        _tryOn = null;
                        _animateSlot = slot;
                    }
                    Rebuild();
                }, ButtonKind.Primary, 12f);
                Ui.SetEnabled(button, profile.wallet >= item.price);
            }
            button.style.marginTop = 4f;
            button.style.width = Length.Percent(100f);
            tile.Add(button);
            var tryButton = Btn(LocalizationService.Get("profile.wardrobe.item.preview"),
                () => Apply(profile, item, slot, false), ButtonKind.Secondary, 12f);
            tryButton.style.width = Length.Percent(100f);
            tryButton.style.marginTop = 3f;
            Ui.SetEnabled(tryButton, shown.Get(slot) != id);
            tile.Add(tryButton);

            tile.RegisterCallback<PointerEnterEvent>(_ =>
            {
                tile.style.translate = new Translate(new Length(0f), new Length(-3f));
                ShowItemInfo(profile, item, slot, _tryOn ?? profile.Outfit);
            });
            tile.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                tile.style.translate = new Translate(new Length(0f), new Length(0f));
                var shownNow = _tryOn ?? profile.Outfit;
                ShowItemInfo(profile, CharacterCatalog.Item(shownNow.Get(slot)), slot, shownNow);
            });
            // Клик — примерка; перетаскивание — на персонажа.
            tile.RegisterCallback<ClickEvent>(e =>
            {
                if (_justDragged)
                {
                    _justDragged = false;
                    return;
                }
                if (IsWardrobeButtonTarget(e.target as VisualElement, tile)) return;
                Apply(profile, item, slot, false);
            });
            tile.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || IsWardrobeButtonTarget(e.target as VisualElement, tile)) return;
                CancelWardrobeDrag();
                _pressTile = tile;
                _pressPosition = e.position;
                _pressPointer = e.pointerId;
                _dragItem = item;
            });
            tile.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_pressTile != tile || e.pointerId != _pressPointer) return;
                if (!_dragging && ((Vector2)e.position - _pressPosition).magnitude > 8f) StartDrag(tile, item, e.pointerId);
                if (_dragging) MoveGhost(e.position);
            });
            tile.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_pressTile != tile || e.pointerId != _pressPointer) return;
                _pressTile = null;
                _pressPointer = -1;
                if (!_dragging) { _dragItem = null; return; }
                var droppedItem = _dragItem;
                _dragItem = null;
                _dragging = false;
                _justDragged = true;
                Root.schedule.Execute(() => _justDragged = false).StartingIn(120);
                if (tile.HasPointerCapture(e.pointerId)) tile.ReleasePointer(e.pointerId);
                _ghost?.RemoveFromHierarchy();
                _ghost = null;
                Ui.Border(_avatarStage, 0f, Color.clear);
                if (_avatarStage.worldBound.Contains(e.position)) Apply(profile, droppedItem, slot, true);
            });
            tile.RegisterCallback<PointerCaptureOutEvent>(_ => { if (_pressTile == tile) CancelWardrobeDrag(); });
            tile.RegisterCallback<PointerCancelEvent>(_ => { if (_pressTile == tile) CancelWardrobeDrag(); });
            tile.RegisterCallback<DetachFromPanelEvent>(_ => { if (_pressTile == tile) CancelWardrobeDrag(); });
            return tile;
        }

        /// <summary>
        /// Описание вещи под гардеробом: название, редкость, цена или «есть», описание из catalog.json и конфликты —
        /// что эта вещь скрывает и не скрыта ли она сама другой надетой вещью.
        /// </summary>
        void ShowItemInfo(PlayerProfile profile, CharacterItem item, string slot, Outfit shown)
        {
            if (_itemInfo == null) return;
            _itemInfo.Clear();
            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            string title = item?.DisplayName ?? LocalizationService.Get("profile.wardrobe.item.none");
            var name = Ui.Text(title, 14f, Theme.Text, true);
            name.style.marginRight = 8f;
            head.Add(name);
            if (item != null)
            {
                var tag = Rarity.Tag(item.Level);
                tag.style.marginRight = 8f;
                head.Add(tag);
                bool has = profile.HasClothing(item);
                head.Add(Ui.Text(has ? (shown.Get(slot) == item.id ? LocalizationService.Get("menu.profile.026") : LocalizationService.Get("menu.profile.027")) :
                    string.Format(LocalizationService.Get("profile.wardrobe.item.price"), item.price), 12f,
                    has ? Theme.TextDim : GameColors.Accent, !has));
            }
            _itemInfo.Add(head);

            string text = item == null
                ? LocalizationService.Get("menu.profile.028")
                : string.IsNullOrEmpty(item.DisplayDescription) ? CharacterCatalog.SlotTitle(slot) : item.DisplayDescription;
            var description = Ui.Text(text, 12f, Theme.TextDim);
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.marginTop = 4f;
            _itemInfo.Add(description);

            if (item?.hides != null && item.hides.Length > 0)
            {
                var names = item.hides.Select(h => CharacterCatalog.Item(h)?.DisplayName ?? CharacterCatalog.SlotTitle(h).ToLowerInvariant());
                var line = Ui.Text(LocalizationService.Get("menu.profile.029") + string.Join(", ", names) + LocalizationService.Get("menu.profile.030"), 12f, GameColors.Warning);
                line.style.whiteSpace = WhiteSpace.Normal;
                line.style.marginTop = 4f;
                _itemInfo.Add(line);
            }
            if (ProfileWardrobePolicy.TryPreviewSlot(shown, slot, item?.id, out var candidate))
            {
                void AddCoverageLine(string key, string value, Color color)
                {
                    var line = Ui.Text(string.Format(LocalizationService.Get(key), value), 12f, color);
                    line.style.marginTop = 4f;
                    line.style.whiteSpace = WhiteSpace.Normal;
                    _itemInfo.Add(line);
                }
                if (item != null && candidate.HiddenBy(slot) is CharacterItem cover)
                    AddCoverageLine("profile.wardrobe.item.hiddenby", cover.DisplayName, GameColors.Warning);
                foreach (bool hidden in new[] { true, false })
                {
                    var changed = ProfileWardrobePolicy.CoverageChangedSlots(shown, candidate, hidden);
                    if (changed.Length == 0) continue;
                    string names = string.Join(", ", changed.Select(s =>
                        CharacterCatalog.Item(candidate.Get(s))?.DisplayName ?? CharacterCatalog.SlotTitle(s)));
                    AddCoverageLine(hidden ? "profile.wardrobe.item.willhide" : "profile.wardrobe.item.willreveal",
                        names, hidden ? GameColors.Warning : Theme.TextDim);
                }
            }
        }

        static bool IsWardrobeButtonTarget(VisualElement target, VisualElement tile)
        {
            for (var element = target; element != null && element != tile; element = element.parent)
                if (element is Button) return true;
            return false;
        }

        void CancelWardrobeDrag()
        {
            var pressed = _pressTile;
            int pointer = _pressPointer;
            bool hadGhost = _dragging || _ghost != null;
            _pressTile = null;
            _pressPointer = -1;
            _dragItem = null;
            _dragging = false;
            if (pressed != null && pointer >= 0 && pressed.HasPointerCapture(pointer))
                pressed.ReleasePointer(pointer);
            _ghost?.RemoveFromHierarchy();
            _ghost = null;
            if (hadGhost && _avatarStage != null) Ui.Border(_avatarStage, 0f, Color.clear);
        }

        const float GhostSize = 96f;

        void StartDrag(VisualElement tile, CharacterItem item, int pointer)
        {
            _dragging = true;
            tile.CapturePointer(pointer);
            _ghost = Ui.Box();
            _ghost.style.position = Position.Absolute;
            _ghost.pickingMode = PickingMode.Ignore;
            _ghost.style.width = GhostSize;
            _ghost.style.height = GhostSize;
            _ghost.style.opacity = 0.9f;
            _ghost.style.backgroundColor = new Color(0f, 0f, 0f, 0.25f);
            _ghost.style.overflow = Overflow.Hidden;
            Ui.Radius(_ghost, 10f);
            var texture = CharacterCatalog.Texture(item, (_tryOn ?? Profiles.Active.Outfit).Tone);
            if (texture != null)
            {
                // Вещь крупно — по её рамке на холсте, а не весь холст 512×768, где шляпа — точка наверху.
                var bounds = CharacterLayers.Bounds(item);
                float zoom = (GhostSize - 12f) / Mathf.Max(bounds.width * CharacterLayers.CanvasWidth, bounds.height * CharacterLayers.CanvasHeight);
                float canvasW = CharacterLayers.CanvasWidth * zoom, canvasH = CharacterLayers.CanvasHeight * zoom;
                var image = new VisualElement { pickingMode = PickingMode.Ignore };
                image.style.position = Position.Absolute;
                image.style.width = canvasW;
                image.style.height = canvasH;
                image.style.left = GhostSize / 2f - bounds.center.x * canvasW;
                image.style.top = GhostSize / 2f - bounds.center.y * canvasH;
                image.style.backgroundImage = new StyleBackground(texture);
                image.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
                _ghost.Add(image);
            }
            Root.Add(_ghost);
            // Подсказка, куда бросать.
            _avatarStage.style.borderTopWidth = 0f;
            Ui.Border(_avatarStage, 2f, new Color(GameColors.Accent.r, GameColors.Accent.g, GameColors.Accent.b, 0.8f));
            Ui.Radius(_avatarStage, 12f);
        }

        void MoveGhost(Vector2 position)
        {
            if (_ghost == null) return;
            var local = Root.WorldToLocal(position);
            _ghost.style.left = local.x - GhostSize / 2f;
            _ghost.style.top = local.y - GhostSize / 2f;
        }

        /// <summary>Надеть (если вещь есть) или примерить (если ещё не куплена); wear=false — всегда примерка.</summary>
        void Apply(PlayerProfile profile, CharacterItem item, string slot, bool wear)
        {
            string id = item?.id ?? "";
            bool has = item == null || profile.HasClothing(item);
            var worn = profile.Outfit;
            if (wear && has)
            {
                if (!AppearanceSaved(Profiles.Wear(profile, slot, id))) return;
                if (_tryOn != null) _tryOn = _tryOn.With(slot, id);
                if (_tryOn != null && _tryOn.Serialize() == profile.Outfit.Serialize()) _tryOn = null;
                _status = item == null ? LocalizationService.Get("menu.profile.031") : $"Надето: {item.DisplayName}.";
            }
            else
            {
                if (worn.Get(slot) == id && _tryOn == null) return;
                if (!ProfileWardrobePolicy.TryPreviewSlot(_tryOn ?? worn, slot, id, out var preview)) return;
                _tryOn = preview.Serialize() == worn.Serialize() ? null : preview;
                _status = item == null ? "" : has ? $"Примерка: {item.DisplayName}" : $"Примерка: {item.DisplayName} — купить за {item.price}";
            }
            _compareWorn = false;
            _animateSlot = slot;
            Rebuild();
        }

        // ================================================================== Достижения

        void AchievementsTab(PlayerProfile profile)
        {
            int done = Achievements.All.Count(a => Achievements.Unlocked(profile, a));
            int rewardTaken = Achievements.All.Where(a => Achievements.Unlocked(profile, a)).Sum(a => a.Reward);

            var top = Ui.Row();
            top.style.alignItems = Align.Stretch;
            top.style.marginBottom = 12f;
            var summary = Card(14f);
            summary.style.width = 300f;
            summary.style.marginRight = 12f;
            summary.Add(Ui.Text((IsEnglish ? $"Unlocked {done} of {Achievements.All.Count}" : $"Открыто {done} из {Achievements.All.Count}"), 20f, Theme.Text, true));
            var bar = new ProgressBar(260f, 8f, GameColors.Accent);
            bar.Set(done / (float)Mathf.Max(1, Achievements.All.Count));
            bar.style.marginTop = 8f;
            summary.Add(bar);
            summary.Add(Caption((IsEnglish ? $"Rewards earned: {rewardTaken} influence" : $"Получено наград: {rewardTaken} влияния"), 13f, Theme.TextDim, 0f, 6f));
            top.Add(summary);

            var task = Achievements.Today;
            bool todayDone = profile.dailyDone == Achievements.DateKey(DateTime.Now);
            var daily = Card(14f);
            daily.style.flexGrow = 1f;
            Ui.Border(daily, 2f, todayDone ? Theme.Line : GameColors.Accent);
            daily.Add(Ui.Text(LocalizationService.Get("menu.profile.032"), 13f, GameColors.Accent, true));
            daily.Add(Ui.Text(task.Title, 17f, Theme.Text, true));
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
            var query = Field(_achievementQuery, 96);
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
                var grid = Ui.Row();
                grid.style.flexWrap = Wrap.Wrap;
                var cards = new List<(VisualElement card, string text, bool earned)>();
                string group = AchievementCategoryLabel(category);
                foreach (var achievement in items)
                {
                    var card = AchievementCard(profile, achievement, out bool fresh);
                    grid.Add(card);
                    cards.Add((card, $"{group} {achievement.Title} {achievement.Description}", Achievements.Unlocked(profile, achievement)));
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
                        Ui.Show(item.card, show);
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
            goals.Where(a => a.Cumulative && a.Target > 0 && !Achievements.Unlocked(profile, a))
                .OrderByDescending(a => Fraction(profile, a)).ThenByDescending(a => a.Reward).FirstOrDefault();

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
            card.style.width = 260f;
            card.style.marginRight = 10f;
            card.style.marginBottom = 10f;
            card.style.backgroundColor = unlocked ? GameColors.Button : GameColors.PanelBackground;
            Ui.Radius(card, 10f);
            Ui.Padding(card, 10f, 12f);
            Ui.Border(card, unlocked ? 2f : 1f, unlocked ? GameColors.Accent : Theme.Line);
            if (celebrate)
            {
                var frame = new AnimatedFrame(10f);
                frame.SetColor(GameColors.Accent);
                card.Add(frame);
                _frames.Add(frame);
                _pulsing.Add(card);
            }

            var head = Ui.Row();
            var name = Ui.Text(achievement.Title, 15f, unlocked ? GameColors.Accent : Theme.Text, true);
            name.style.flexGrow = 1f;
            name.style.flexShrink = 1f;
            head.Add(name);
            if (celebrate)
            {
                var tag = Ui.Text(LocalizationService.Get("menu.profile.040"), 10f, GameColors.AccentText, true);
                tag.style.backgroundColor = GameColors.Warning;
                Ui.Radius(tag, 6f);
                Ui.Padding(tag, 2f, 6f);
                tag.style.marginRight = 6f;
                head.Add(tag);
            }
            head.Add(Ui.Number($"+{achievement.Reward}", 13f, unlocked ? Theme.TextDim : GameColors.Accent, true));
            card.Add(head);
            card.Add(Caption(achievement.Description, 12f, Theme.TextDim, 0f, 2f));

            int target = achievement.Cumulative ? achievement.Target : 1;
            int progress = unlocked ? target : achievement.Cumulative ? Achievements.ProgressOf(profile, achievement) : 0;
            var progressRow = Ui.Row();
            progressRow.style.marginTop = 8f;
            var bar = new ProgressBar(180f, 6f, unlocked ? GameColors.Success : GameColors.Accent);
            bar.Set(progress / (float)Mathf.Max(1, target));
            progressRow.Add(bar);
            var count = Ui.Number($"{progress}/{target}", 12f, unlocked ? GameColors.Success : Theme.TextDim, true);
            count.style.marginLeft = 8f;
            progressRow.Add(count);
            card.Add(progressRow);
            if (unlocked) card.Add(Caption(LocalizationService.Get("menu.profile.041"), 11f, GameColors.Success, 0f, 4f));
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

        static string SourceTitle(string source)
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
            var portrait = new CharacterView(44f, true);
            portrait.Set(profile.Outfit);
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
            cell.style.backgroundColor = equipped ? GameColors.ButtonHover : GameColors.Button;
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
                button = Btn(LocalizationService.Get("menu.profile.072"), () => Navigate(Tab.Mastery), ButtonKind.Secondary, 13f);
                button.tooltip = LocalizationService.Get("menu.profile.073");
            }
            else if (item.Exclusive)
            {
                // В продаже не бывает: только из контейнеров.
                button = Btn(LocalizationService.Get("menu.profile.074"), () => Navigate(Tab.Collection), ButtonKind.Secondary, 13f);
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

        void ConflictCard(PlayerProfile local, PlayerProfile cloud)
        {
            bool en = LocalizationService.Language == "en";
            string reviewed = JsonUtility.ToJson(local);
            var card = Card(14f);
            card.style.marginBottom = 12f;
            card.Add(Ui.Text(en ? "Choose your profile" : "Выберите версию профиля", 19f, Theme.Gold, true));
            var note = Ui.Text(en ? "Cloud uploads are paused. Both copies will be backed up on this device."
                : "Отправка в облако приостановлена. Обе копии будут сохранены на этом устройстве.", 14f, Theme.Text);
            note.style.whiteSpace = WhiteSpace.Normal;
            card.Add(note);
            var choices = Ui.Row();
            var confirm = Ui.Column();
            void Option(PlayerProfile profile, bool remote)
            {
                var column = Ui.Column();
                column.style.flexGrow = 1;
                column.style.flexBasis = 0;
                column.style.marginRight = 8f;
                column.style.marginTop = 10f;
                string title = remote ? (en ? "Steam cloud" : "Облако Steam") : (en ? "This device" : "Это устройство");
                column.Add(Ui.Text(title, 16f, Theme.Text, true));
                column.Add(Ui.Text(en
                    ? $"Games {profile.games}   Wins {profile.wins}\nInfluence {profile.wallet}   Achievements {profile.achievements.Count}"
                    : $"Партий {profile.games}   Побед {profile.wins}\nВлияние {profile.wallet}   Достижений {profile.achievements.Count}",
                    14f, Theme.Text));
                column.Add(Btn(remote ? (en ? "Use cloud copy" : "Взять из облака") :
                    (en ? "Keep local copy" : "Оставить местную"), () =>
                {
                    confirm.Clear();
                    string warning = remote ? (en ? "Replace progress on this device?" : "Заменить прогресс на этом устройстве?")
                        : (en ? "Replace cloud progress on next sync?" : "Заменить облачный прогресс при синхронизации?");
                    confirm.Add(Ui.Text(warning, 15f, Theme.Gold, true));
                    var buttons = Ui.Row();
                    buttons.Add(Btn(en ? "Confirm" : "Подтвердить", () =>
                    {
                        bool saved = CloudProfiles.Resolve(local, cloud, remote, reviewed);
                        _status = saved ? (en ? "Profile saved. Sync scheduled." : "Профиль сохранён. Синхронизация запланирована.")
                            : (en ? "Could not apply selection. Review the copies again." : "Не удалось применить выбор. Сравните копии ещё раз.");
                        Rebuild();
                    }, ButtonKind.Primary, 14f));
                    buttons.Add(Btn(en ? "Cancel" : "Отмена", () => confirm.Clear(), ButtonKind.Ghost, 14f));
                    confirm.Add(buttons);
                }, ButtonKind.Secondary, 14f));
                choices.Add(column);
            }
            Option(local, false);
            Option(cloud, true);
            card.Add(choices);
            card.Add(confirm);
            _content.Add(card);
        }

        void OverviewTab(PlayerProfile profile)
        {
            _visibleConflict = CloudProfiles.ConflictFor(profile);
            if (_visibleConflict != null) ConflictCard(profile, _visibleConflict);
            var row = Ui.Row();
            row.style.alignItems = Align.Stretch;
            row.style.marginBottom = 12f;
            var left = Card(14f);
            left.style.width = InterfaceLayout.ProfileSidebarWidth;
            left.style.flexShrink = 0f;
            left.style.marginRight = 12f;
            left.style.alignItems = Align.Center;
            _avatarStage.RemoveFromHierarchy();
            _turntable.Set(profile.Outfit, null);
            _avatarStage.Show(ProfileAppearance.FromOutfit(profile.Outfit), false);
            left.Add(_avatarStage);
            left.Add(Btn(LocalizationService.Get("profile.v2.edit_outfit"), () => Navigate(Tab.Wardrobe), ButtonKind.Primary, 14f));
            row.Add(left);

            var right = Ui.Column();
            right.style.flexGrow = 1f;
            right.style.flexBasis = 0f;
            right.style.minWidth = 0f;
            var identity = Card(16f);
            int level = ProfileLevel.Of(ProfileLevel.Xp(profile), out int into, out int need);
            identity.Add(Ui.Text(string.Format(LocalizationService.Get("profile.v2.level"), level), 16f, ProfileLevel.TierColor(level), true));
            identity.Add(Ui.Text(profile.name, 28f, Theme.Text, true));
            string rank = ProfileLevel.Rank(level);
            identity.Add(Ui.Text(IsEnglish && rank == "Инженер" ? "Engineer" : LocalizationService.TranslateLegacy(rank), 16f, GameColors.Accent, true));
            var progress = new ProgressBar(260f, 8f, GameColors.Accent);
            progress.Set(into / (float)Mathf.Max(1, need));
            identity.Add(progress);
            identity.Add(Caption(string.Format(LocalizationService.Get("profile.v2.xp"), into, need), 13f, Theme.TextDim, 0f, 5f));
            right.Add(identity);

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

            var showcase = Card(14f);
            showcase.Add(Ui.Text(LocalizationService.Get("profile.v2.unlocked"), 16f, Theme.Text, true));
            if (unlocked.Count == 0)
                showcase.Add(Caption(LocalizationService.Get("profile.v2.no_achievements"), 13f, Theme.TextDim, 0f, 4f));
            else
                foreach (var achievement in unlocked.Take(4))
                    showcase.Add(Caption(achievement.Title, 14f, GameColors.Accent, 0f, 4f));
            showcase.Add(Btn(LocalizationService.Get("menu.profile.006"), () => Navigate(Tab.Achievements), ButtonKind.Secondary, 14f));
            right.Add(showcase);

            var goal = NextGoal(profile, Achievements.All);
            if (goal != null)
            {
                var target = Card(12f);
                target.Add(Ui.Text(LocalizationService.Get("profile.goal.next"), 14, Theme.Gold, true));
                var label = Ui.Text(goal.Title, 16, Theme.Text, true);
                label.style.whiteSpace = WhiteSpace.Normal;
                target.Add(label);
                target.Add(Caption(goal.Description, 13f, Theme.TextDim, 0f, 4f));
                var meter = new ProgressBar(180f, 6f, GameColors.Accent);
                meter.Set(Mathf.Clamp01(Fraction(profile, goal)));
                target.Add(meter);
                var jump = Btn($"{Achievements.ProgressOf(profile, goal)} / {goal.Target}   ·   +{goal.Reward}   ›", () =>
                {
                    _achievementFilter = AchievementFilter.Active;
                    _achievementQuery = goal.Title;
                    _tabOffsets[Tab.Achievements] = 0;
                    Navigate(Tab.Achievements);
                }, ButtonKind.Secondary, 14f);
                jump.name = "gamepad-profile-next-goal";
                jump.tooltip = goal.Title;
                target.Add(jump);
                right.Add(target);
            }
            row.Add(right);
            _content.Add(row);

            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.marginBottom = 10f;
            var style = Btn(LocalizationService.Get("menu.profile.008"), () => Navigate(Tab.Style), ButtonKind.Secondary, 14f);
            style.style.marginRight = 8f;
            actions.Add(style);
            if (_showStats != null)
                actions.Add(Btn(LocalizationService.Get("profile.v2.full_stats"), _showStats, ButtonKind.Secondary, 14f));
            _content.Add(actions);
            CompanyCard(profile);
            ProfilesCard(profile);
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
            var primary = new DropdownField(LocalizationService.Get("profile.company.primary"), labels, colors.IndexOf(current.Primary));
            var secondary = new DropdownField(LocalizationService.Get("profile.company.secondary"), new List<string>(labels), colors.IndexOf(current.Secondary));
            card.Add(primary);
            card.Add(secondary);
            var emblems = new List<string> { "" };
            emblems.AddRange(Profiles.Catalog.Where(i => i.Kind == ShopKind.Emblem &&
                (i.Price <= 0 || (profile.owned != null && profile.owned.Contains(i.Id)))).Select(i => i.Id));
            var emblem = new DropdownField(LocalizationService.Get("profile.company.emblem"),
                emblems.Select(id => string.IsNullOrEmpty(id) ? LocalizationService.Get("profile.company.none") : Profiles.Item(id).DisplayName).ToList(),
                Mathf.Max(0, emblems.IndexOf(current.Emblem)));
            card.Add(emblem);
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
            card.Add(swatches);
            string At(List<string> values, int index, string fallback) => index >= 0 && index < values.Count ? values[index] : fallback;
            CompanyIdentity Draft() => CompanyIdentity.Create(profile, name.value,
                At(emblems, emblem.index, ""), At(colors, primary.index, "navy"), At(colors, secondary.index, "orange"));
            void Preview()
            {
                var value = Draft();
                paint.style.backgroundColor = CompanyIdentity.Paint(value.Primary);
                stripe.style.backgroundColor = CompanyIdentity.Paint(value.Secondary);
                badge.Set(value.Emblem, CompanyIdentity.Paint(value.Secondary));
            }
            primary.RegisterValueChangedCallback(_ => Preview());
            secondary.RegisterValueChangedCallback(_ => Preview());
            emblem.RegisterValueChangedCallback(_ => Preview());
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

        /// <summary>Аватар, имя, список профилей этого компьютера, создание, удаление, «играть под этим именем».</summary>
        void ProfilesCard(PlayerProfile profile)
        {
            var card = Card(14f);
            card.style.marginBottom = 12f;
            card.Add(Ui.Text(LocalizationService.Get("menu.profile.087"), 16f, Theme.Text, true));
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

            var avatarRow = Ui.Row();
            avatarRow.style.alignItems = Align.Center;
            avatarRow.style.marginTop = 8f;
            var avatar = new AvatarView(84f);
            avatar.Set(profile);
            avatar.style.marginRight = 16f;
            avatarRow.Add(avatar);
            var avatarSide = Ui.Column();
            avatarSide.style.flexGrow = 1f;
            if (!profile.IsSteam)
            {
                var renameRow = Ui.Row();
                var renameField = Field(profile.name, 16);
                renameField.style.width = 280f;
                renameRow.Add(renameField);
                var rename = Btn(LocalizationService.Get("menu.profile.088"), () =>
                {
                    string oldName = profile.name;
                    var error = Profiles.Rename(profile, renameField.value);
                    if (error == null)
                    {
                        // Если этим именем звали игрока в «Новой игре», переименуем и его.
                        foreach (var slot in _setup.players)
                            if (!slot.isBot && string.Equals(slot.name, oldName, StringComparison.OrdinalIgnoreCase)) slot.name = profile.name;
                        _setup.Save();
                        _setupChanged?.Invoke();
                    }
                    _status = error ?? $"Имя изменено: «{profile.name}».";
                    Rebuild();
                }, ButtonKind.Secondary, 14f);
                rename.style.marginLeft = 10f;
                renameRow.Add(rename);
                avatarSide.Add(renameRow);
            }
            else avatarSide.Add(Ui.Text(profile.name, 20f, Theme.Text, true));
            avatarSide.Add(Caption(profile.IsSteam
                ? LocalizationService.Get("menu.profile.089")
                : LocalizationService.Get("menu.profile.090"), 12f, Theme.TextDim, 0f, 4f));
            var avatarButtons = Ui.Row();
            avatarButtons.style.marginTop = 8f;
            if (FilePicker.Supported)
            {
                avatarButtons.Add(Btn(LocalizationService.Get("menu.profile.091"), () =>
                {
                    string path = FilePicker.PickImage();
                    if (path == null) return;
                    _status = Profiles.ImportAvatar(profile, path) ?? LocalizationService.Get("menu.profile.092");
                    Rebuild();
                }, ButtonKind.Primary, 14f));
            }
            else
            {
                var pathField = Field("", 260);
                pathField.style.width = 340f;
                avatarButtons.Add(pathField);
                var load = Btn(LocalizationService.Get("menu.profile.093"), () =>
                {
                    _status = Profiles.ImportAvatar(profile, pathField.value) ?? LocalizationService.Get("menu.profile.092");
                    Rebuild();
                }, ButtonKind.Primary, 14f);
                load.style.marginLeft = 8f;
                avatarButtons.Add(load);
            }
            if (!string.IsNullOrEmpty(profile.avatar))
            {
                var removeAvatar = Btn(profile.IsSteam ? LocalizationService.Get("menu.profile.094") : LocalizationService.Get("menu.profile.095"), () =>
                {
                    Profiles.RemoveAvatar(profile);
                    _status = LocalizationService.Get("menu.profile.096");
                    Rebuild();
                }, ButtonKind.Ghost, 14f);
                removeAvatar.style.marginLeft = 10f;
                avatarButtons.Add(removeAvatar);
            }
            avatarSide.Add(avatarButtons);
            avatarRow.Add(avatarSide);
            card.Add(avatarRow);
            // Аватар Steam мог ещё не догрузиться — заглянем ещё раз.
            if (profile.IsSteam && Profiles.AvatarOf(profile) == null)
                avatar.schedule.Execute(() => avatar.Set(profile)).Every(500).Until(() => Profiles.AvatarOf(profile) != null);

            var createRow = Ui.Row();
            createRow.style.marginTop = 6f;
            var play = Btn(LocalizationService.Get("menu.profile.102"), () =>
            {
                var first = _setup.players.FirstOrDefault(p => !p.isBot);
                if (first != null) first.name = profile.name;
                _setup.Save();
                _setupChanged?.Invoke();
                _status = $"В «Новой игре» первый игрок теперь «{profile.name}».";
                Rebuild();
            }, ButtonKind.Secondary, 14f);
            play.style.marginLeft = 10f;
            createRow.Add(play);
            card.Add(createRow);
            card.Add(Caption(LocalizationService.Get("menu.profile.104"),
                12f, Theme.TextDim, 0f, 8f));
            _content.Add(card);
        }

        // ================================================================== Мелочи

        /// <summary>Кнопка в палитре профиля: главная — оранжевая с тёмным текстом, обычная — сине-серая, «призрак» — прозрачная.</summary>
        static UnityEngine.UIElements.Button Btn(string text, Action onClick, ButtonKind kind = ButtonKind.Primary, float fontSize = 16f)
        {
            switch (kind)
            {
                case ButtonKind.Primary: return Ui.Button(text, onClick, GameColors.Accent, GameColors.AccentHover, GameColors.AccentText, fontSize);
                case ButtonKind.Secondary: return Ui.Button(text, onClick, GameColors.Button, GameColors.ButtonHover, Theme.Text, fontSize);
                default: return Ui.Button(text, onClick, kind, fontSize);
            }
        }

        /// <summary>Карточка в палитре профиля.</summary>
        static VisualElement Card(float padding = 14f)
        {
            var card = Ui.Card(padding);
            card.style.backgroundColor = GameColors.PanelBackground;
            return card;
        }

        /// <summary>Кнопка-фильтр: активная — оранжевая, остальные — сине-серые.</summary>
        static UnityEngine.UIElements.Button Chip(string text, bool active, Action onClick)
        {
            var chip = Btn(text, onClick, active ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
            chip.style.minHeight = 32f;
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
        static TextField Field(string value, int maxLength)
        {
            var field = new TextField { value = value, maxLength = maxLength };
            field.style.fontSize = 16f;
            field.style.color = Theme.Text;
            Ui.Margin(field, 0f);
            var input = field.Q(className: TextField.inputUssClassName) ?? field;
            input.style.backgroundColor = GameColors.Background;
            input.style.color = Theme.Text;
            input.style.minHeight = 36f;
            Ui.Radius(input, 8f);
            Ui.Border(input, 1f, Theme.TextDim);
            Ui.Padding(input, 6f, 10f);
            GamepadTextEntry.InstallFocusBorder(field, input, Theme.TextDim);
            return field;
        }

        static Label Caption(string text, float size, Color color, float marginRight, float marginTop = 0f)
        {
            var label = Ui.Text(text, size, color);
            label.style.marginRight = marginRight;
            label.style.marginTop = marginTop;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }
    }
}
