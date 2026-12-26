using System;
using System.Collections.Generic;
using System.Linq;
using Category = CityHighways.Presentation.SettingsGroup;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Страница «Настройки»: слева — категории с крупными значками (Экран, Звук, Геймплей, Доступность)
    /// и бегущим индикатором, в центре — переключатели, слайдеры и сегменты, справа — живой предпросмотр
    /// (наклон поля, мини-карта, палитра и свет меню, анимации, масштаб). Сверху — быстрые пресеты,
    /// в журнале — сравнение с моментом входа. Применённые правки можно вернуть по одной или группой.
    /// </summary>
    public sealed class MenuSettingsPage
    {
        static string PanelText(string key) => LocalizationService.Get("menu.settings_panel." + key);
        readonly Dictionary<Category, int> _groups = new Dictionary<Category, int>();
        readonly Dictionary<string, VisualElement> _targets = new Dictionary<string, VisualElement>();
        string _inspected;
        const string ReviewKey = "menu.settings_review.";
        static string ReviewText(string key) => LocalizationService.Get(ReviewKey + key);
        SettingsReview _review;
        List<SettingsReview.Change> _changes;
        Category _returnCategory = Category.Screen;
        Button _pendingBatch;
        string _batchCaption;
        readonly Dictionary<Category, Label> _counts = new Dictionary<Category, Label>();

        readonly CityHighwaysApp _app;
        readonly GameSetup _setup;
        readonly DisplaySettings _display;
        readonly Action _backgroundChanged;
        readonly Action<VisualElement> _showScenery;
        readonly List<Vector2Int> _resolutions;
        readonly Dictionary<Category, (VisualElement item, MenuIcon icon, Label label)> _items = new Dictionary<Category, (VisualElement, MenuIcon, Label)>();
        readonly VisualElement _nav;
        readonly VisualElement _indicator;
        readonly Button _toSearch;
        readonly ScrollView _content;
        readonly Dictionary<Category, Vector2> _scrollPositions = new Dictionary<Category, Vector2>();
        readonly ScrollView _navigation;
        readonly Dictionary<Category, string> _queries = new Dictionary<Category, string>();
        readonly Dictionary<DisplaySettings.Preset, (VisualElement card, Label hint, Label title, VisualElement mark)> _presets =
            new Dictionary<DisplaySettings.Preset, (VisualElement, Label, Label, VisualElement)>();
        readonly VisualElement _previewCard;
        bool _inlinePreview;
        Vector2? _beforePreview;
        bool AtPreview => _inlinePreview && _beforePreview.HasValue &&
            _content.scrollOffset.y + _content.contentViewport.layout.height >= _previewCard.layout.y;
        readonly Action _openBook;
        readonly SettingsPreview _preview;
        internal void PreviewNight(bool night) => _preview.CycleNight = night;
        bool _autoPreview = true;
        readonly Label _previewNote, _compactNote;
        readonly Button _reviewShortcut;
        Category _category = Category.Screen;
        UnityEngine.UIElements.Button _reset;
        bool _resetArmed;
        readonly Button _undo, _redo;
        string _themeDraft = "";
        readonly ChangeHistory _history = new ChangeHistory();

        // Keep only completed edits in memory. An edit after Undo replaces the redo branch.
        internal sealed class ChangeHistory
        {
            const int Limit = 20;
            readonly List<(string json, bool sound, int quality)> _steps = new List<(string, bool, int)>();
            int _index = -1;
            internal bool CanUndo => _index > 0;
            internal bool Matches((string json, bool sound, int quality) step) => _index >= 0 && Current.Equals(step);
            internal bool CanRedo => _index + 1 < _steps.Count;
            internal (string json, bool sound, int quality) Current => _steps[_index];

            internal void Record((string json, bool sound, int quality) step, bool external = false)
            {
                if (Matches(step)) return;
                if (external) _index = -1;
                if (CanRedo) _steps.RemoveRange(_index + 1, _steps.Count - _index - 1);
                _steps.Add(step);
                if (_steps.Count > Limit + 1) _steps.RemoveAt(0);
                _index = _steps.Count - 1;
            }

            internal bool Move(bool redo)
            {
                if (redo ? !CanRedo : !CanUndo) return false;
                _index += redo ? 1 : -1;
                return true;
            }
        }

        public VisualElement Root { get; }

        public MenuSettingsPage(CityHighwaysApp app, GameSetup setup, DisplaySettings display, Action back, Action backgroundChanged, Action openBook = null,
            Action<VisualElement> showScenery = null)
        {
            _app = app;
            _setup = setup;
            _display = display;
            _backgroundChanged = backgroundChanged;
            _showScenery = showScenery;
            _openBook = openBook;
            _resolutions = DisplaySettings.AvailableResolutions();
            Root = Ui.Column();
            Root.name = "settings-page";
            Root.style.flexGrow = 1f;
            Root.style.flexShrink = 1f;
            Root.style.minHeight = 0f;

            var backButton = MenuSkin.Button(LocalizationService.Get("menu.settings.back"), back, ButtonKind.Ghost, 15f);
            var title = Ui.Text(LocalizationService.Get("menu.settings.title"), 29f, Theme.Gold, true);
            var header = MenuSectionHeader.Build(backButton, title, MenuIcon.Glyph.Gear);
            _undo = MenuSkin.Button(LocalizationService.Get("menu.settings.undo"), () => Restore(false), ButtonKind.Secondary, 14);
            _redo = MenuSkin.Button(LocalizationService.Get("menu.settings.redo"), () => Restore(true), ButtonKind.Secondary, 14);
            _undo.name = "gamepad-settings-undo";
            _undo.tooltip = _redo.tooltip = LocalizationService.Get("menu.settings.detail.001");
            _redo.name = "gamepad-settings-redo";
            _undo.style.marginRight = _redo.style.marginRight = 6;
            header.Add(_undo);
            header.Add(_redo);
            _reset = MenuSkin.Button(LocalizationService.Get("menu.settings.reset"), ResetAll, ButtonKind.Ghost, 14f);
            _reset.name = "gamepad-settings-factory";
            foreach (var action in new[] { _undo, _redo, _reset })
            {
                action.style.maxWidth = Length.Percent(100);
                action.style.whiteSpace = WhiteSpace.Normal;
                action.style.height = StyleKeyword.Auto;
                action.style.minHeight = 36;
            }
            header.Add(_reset);
            Root.Add(header);

            // Быстрые пресеты.
            var presets = Ui.Row();
            presets.style.marginBottom = 12f;
            presets.style.alignItems = Align.Stretch;
            presets.style.flexShrink = 0f;
            foreach (DisplaySettings.Preset preset in Enum.GetValues(typeof(DisplaySettings.Preset)))
                presets.Add(PresetCard(preset));
            Root.Add(presets);
            Root.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                bool compact = CompactPresets(evt.newRect.width, evt.newRect.height);
                foreach (var item in _presets.Values)
                {
                    Ui.Show(item.hint, !compact);
                    item.title.style.fontSize = compact ? 13f : 15f;
                    Ui.Padding(item.card, compact ? 6f : 10f, compact ? 8f : 14f);
                }
            });

            var body = Ui.Row();
            body.style.alignItems = Align.FlexStart;
            body.style.flexGrow = 1f;
            body.style.flexShrink = 1f;
            body.style.minHeight = 0f;
            Root.Add(body);

            _nav = Ui.Column();
            var navigation = new ScrollView(ScrollViewMode.Vertical) { name = "settings-navigation-scroll" };
            _navigation = navigation;
            navigation.style.width = InterfaceLayout.SettingsNavigationWidth;
            navigation.style.maxWidth = Length.Percent(32f);
            navigation.style.flexShrink = 0f;
            navigation.style.alignSelf = Align.Stretch;
            navigation.style.minHeight = 0f;
            navigation.style.marginRight = 14f;
            Ui.StyleScroller(navigation);
            _nav.style.flexShrink = 0f;
            _nav.style.backgroundColor = MenuSkin.Surface;
            Ui.Radius(_nav, 3f);
            Ui.Padding(_nav, 8f, 8f);
            navigation.Add(_nav);
            body.Add(navigation);
            AddCategory(Category.Screen, MenuIcon.Glyph.Monitor, LocalizationService.Get("menu.settings.screen"));
            AddCategory(Category.Sound, MenuIcon.Glyph.Speaker, LocalizationService.Get("menu.settings.sound"));
            AddCategory(Category.Gameplay, MenuIcon.Glyph.Gamepad, LocalizationService.Get("menu.settings.gameplay"));
            AddCategory(Category.Controls, MenuIcon.Glyph.Keyboard, LocalizationService.Get("menu.settings.controls"));
            AddCategory(Category.Access, MenuIcon.Glyph.Access, LocalizationService.Get("menu.settings.access"));
            AddCategory(Category.Review, MenuIcon.Glyph.Clock, ReviewText("title"));
            _indicator = Ui.Box();
            _indicator.pickingMode = PickingMode.Ignore;
            _indicator.style.position = Position.Absolute;
            _indicator.style.left = 2f;
            _indicator.style.width = 4f;
            _indicator.style.backgroundColor = GameColors.Accent;
            Ui.Radius(_indicator, 2f);
            Ui.Transitions(_indicator, 0.25f, "top", "height");
            _nav.Add(_indicator);
            _nav.RegisterCallback<GeometryChangedEvent>(_ => MoveIndicator());

            var middleColumn = Ui.Column();
            middleColumn.style.flexGrow = 1;
            middleColumn.style.flexBasis = 0;
            middleColumn.style.minWidth = middleColumn.style.minHeight = 0;
            middleColumn.style.alignSelf = Align.Stretch;
            middleColumn.style.marginRight = 14;
            body.Add(middleColumn);

            // On narrow layouts the full preview moves below the fold. Keep feedback
            // and the way into the review visible while scrolling through controls.
            var feedback = Ui.Row();
            feedback.name = "settings-compact-feedback";
            feedback.style.alignItems = Align.Center;
            feedback.style.flexShrink = 0;
            feedback.style.marginBottom = 5;
            feedback.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(feedback, 4, 8);
            Ui.Radius(feedback, 3);
            _compactNote = Ui.Text("", 12, Theme.Text);
            _compactNote.style.whiteSpace = WhiteSpace.Normal;
            _compactNote.style.flexGrow = _compactNote.style.flexShrink = 1;
            _compactNote.style.minWidth = 0;
            feedback.Add(_compactNote);
            _reviewShortcut = ReviewAction("review-shortcut", ReviewText("title"), () => SwitchCategory(Category.Review));
            _reviewShortcut.style.maxWidth = Length.Percent(46);
            _reviewShortcut.style.marginBottom = _reviewShortcut.style.marginRight = 0;
            _reviewShortcut.style.marginLeft = 8;
            feedback.Add(_reviewShortcut);
            Ui.Show(feedback, false);
            middleColumn.Add(feedback);

            _content = new ScrollView(ScrollViewMode.Vertical);
            _content.name = "settings-category-scroll";
            _content.style.flexGrow = 1f;
            _content.style.flexShrink = 1f;
            _content.style.flexBasis = 0f;
            _content.style.minWidth = 0f;
            _content.style.minHeight = 0f;
            _content.style.alignSelf = Align.Stretch;
            _content.style.backgroundColor = Color.clear;
            Ui.Radius(_content, 3f);

            Ui.StyleScroller(_content);
            middleColumn.Add(_content);
            _toSearch = MenuSkin.Button(PanelText("top"), FocusSearch, ButtonKind.Ghost, 14);
            _toSearch.name = "gamepad-settings-to-search";
            _toSearch.style.whiteSpace = WhiteSpace.Normal;
            _toSearch.style.marginBottom = 6;
            _toSearch.RegisterCallback<FocusInEvent>(_ => _navigation.ScrollTo(_toSearch));
            _nav.Add(_toSearch);

            var previewCard = Ui.Column();
            _previewCard = previewCard;
            previewCard.style.width = InterfaceLayout.SettingsPreviewWidth;
            previewCard.name = "settings-preview-card";
            previewCard.style.maxWidth = Length.Percent(100f);
            previewCard.style.flexShrink = 0f;
            previewCard.style.backgroundColor = MenuSkin.Surface;
            Ui.Radius(previewCard, 3f);
            Ui.Padding(previewCard, 14f, 14f);
            previewCard.Add(Ui.SectionTitle(LocalizationService.Get("menu.settings.preview")));
            _preview = new SettingsPreview(312f, 175.5f);
            var viewports = new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 800), new Vector2Int(2560, 1080) };
            var formats = new Segmented(new[] { LocalizationService.Language == "en" ? "Auto" : "Авто", "16:9", "16:10", "64:27" }, 0, index =>
            {
                _autoPreview = index == 0;
                _preview.SetViewport(_autoPreview ? SelectedViewport() : viewports[index - 1]);
            }, 12f);
            formats.name = "settings-preview-formats";
            formats.tooltip = LocalizationService.Get("menu.settings.preview_format");
            formats.style.marginBottom = 8f;
            previewCard.Add(formats);
            previewCard.Add(_preview);
            _previewNote = Ui.Text("", 12f, MenuSkin.Muted);
            _previewNote.style.whiteSpace = WhiteSpace.Normal;
            _previewNote.style.marginTop = 8f;
            previewCard.Add(_previewNote);

            var goPreview = MenuSkin.Button(LocalizationService.Get("menu.settings.preview"), () =>
            {
                if (!_inlinePreview || !_content.Contains(previewCard)) return;
                ++_scrollRevision;
                if (!AtPreview)
                    _beforePreview = _content.scrollOffset;
                UiGamepadFocus.FocusFirst(formats);
                _content.scrollOffset = new Vector2(0f, Mathf.Min(_content.verticalScroller.highValue, previewCard.layout.y));
                _content.ScrollTo(formats);
            }, ButtonKind.Secondary, 14f);
            goPreview.name = "gamepad-settings-preview-jump";
            goPreview.style.whiteSpace = WhiteSpace.Normal;
            goPreview.RegisterCallback<FocusInEvent>(_ => _navigation.ScrollTo(goPreview));
            _nav.Add(goPreview);
            var goBack = MenuSkin.Button(LocalizationService.Get("menu.settings.preview_return"), ReturnFromPreview, ButtonKind.Ghost, 14f);
            goBack.name = "gamepad-settings-preview-return";
            goBack.style.marginTop = 8f;
            previewCard.Add(goBack);
            Ui.Show(goPreview, false);
            Ui.Show(goBack, false);
            body.Add(previewCard);
            void PlacePreview()
            {
                var size = body.contentRect;
                if (size.width <= 0f || size.height <= 0f) return;
                // Keep the controls usable when the side panels would squeeze them.
                float middle = size.width - Math.Min(InterfaceLayout.SettingsNavigationWidth, size.width * .32f)
                    - InterfaceLayout.SettingsPreviewWidth - 28f;
                bool inline = middle < 420f || size.height < 380f;
                bool tight = navigation.layout.width < 220;
                foreach (var entry in _items.Values)
                {
                    Ui.Padding(entry.item, 0, tight ? 7 : 14);
                    entry.icon.style.marginRight = tight ? 6 : 12;
                    entry.label.style.fontSize = tight ? 14 : 17;
                }
                if (inline == _inlinePreview) return;
                var focus = Root.panel?.focusController?.focusedElement as VisualElement;
                bool onFormat = focus != null && formats.Contains(focus);
                bool onJump = focus == goPreview || focus == goBack;
                _inlinePreview = inline;
                _beforePreview = null;
                Ui.Show(goPreview, inline);
                Ui.Show(goBack, inline);
                _previewCard.RemoveFromHierarchy();
                middleColumn.style.marginRight = inline ? 0f : 14f;
                Ui.Show(feedback, inline);
                if (!inline && focus == _reviewShortcut) _items[_category].item.Focus();
                _previewCard.style.marginTop = inline ? 12f : 0f;
                if (inline) _content.Add(_previewCard);
                else body.Add(_previewCard);
                if (onFormat) focus.Focus();
                else if (onJump) _items[_category].item.Focus();
                MenuViewport.RevealFocus(body);
            }
            body.RegisterCallback<GeometryChangedEvent>(_ => body.schedule.Execute(PlacePreview));

            Open();
        }

        // A new visit starts a fresh comparison. Changing tabs or opening the preview does not.
        internal void Open()
        {
            _inspected = null;
            if (_category == Category.Review) _category = _returnCategory;
            _review = new SettingsReview(_display, _setup.sound, QualitySettings.GetQualityLevel());
            _changes = null;
            _scrollPositions.Remove(Category.Review);
            _scrollPositions.TryGetValue(_category, out var saved);
            Rebuild();
            RestoreOffset(_category, saved);
        }

        internal void RememberPosition()
        {
            if (_inspected != null) return;
            if (AtPreview) _scrollPositions[_category] = _beforePreview.Value;
            else _scrollPositions[_category] = _content.scrollOffset;
        }

        /// <summary>Перечитать настройки (их могли поменять в партии или верхними значками меню) и перерисовать.</summary>
        public void Rebuild()
        {
            RecordSettings(external: true);
            RefreshPresets();
            foreach (var pair in _items)
            {
                bool active = pair.Key == _category;
                pair.Value.item.style.backgroundColor = active ? MenuSkin.Blue : Color.clear;
                pair.Value.icon.SetColor(active ? Theme.Gold : MenuSkin.Muted);
                pair.Value.label.style.color = active ? Theme.Gold : Theme.Text;
            }
            ++_scrollRevision;
            _beforePreview = null;
            _dismissKeyConflict = _cancelKeyConflict = null;
            _content.Clear();
            _targets.Clear();
            var section = MenuSkin.Card(16);
            section.name = "settings-section";
            section.style.flexShrink = 0;
            switch (_category)
            {
                case Category.Screen: ScreenSection(section); break;
                case Category.Sound: SoundSection(section); break;
                case Category.Gameplay: GameplaySection(section); break;
                case Category.Controls: ControlsSection(section); break;
                case Category.Review: ReviewSection(section); break;
                default: AccessSection(section); break;
            }
            if (_category != Category.Review)
            {
                if (_inspected != null && _targets.TryGetValue(_inspected, out var target))
                    ShowInspected(section, target);
                else
                {
                    _inspected = null;
                    AddSettingSearch(section);
                }
                MarkChanges();
            }
            Ui.Show(_toSearch, _category != Category.Review && _inspected == null);
            _content.Add(section);
            if (_inlinePreview) _content.Add(_previewCard);
            Ui.Appear(section);
            UpdatePreview(LocalizationService.Get("menu.settings.detail.001"));
            _nav.schedule.Execute(MoveIndicator).ExecuteLater(20);
        }

        static Button ReviewAction(string id, string caption, Action click, ButtonKind kind = ButtonKind.Secondary)
        {
            var button = MenuSkin.Button(caption, click, kind, 13);
            button.name = "gamepad-settings-" + id;
            button.style.whiteSpace = WhiteSpace.Normal;
            button.style.height = StyleKeyword.Auto;
            button.style.minHeight = 34;
            button.style.maxWidth = Length.Percent(100);
            button.style.marginRight = button.style.marginBottom = 5;
            return button;
        }

        void ReviewSection(VisualElement section)
        {
            section.name = "settings-review";
            section.Add(SectionHead(MenuIcon.Glyph.Clock, ReviewText("title")));
            var back = ReviewAction("review-return",
                string.Format(ReviewText("return"), _items[_returnCategory].label.text),
                () => SwitchCategory(_returnCategory), ButtonKind.Ghost);
            if (_changes.Count == 0)
            {
                var empty = Note(ReviewText("empty"));
                empty.name = "settings-review-empty";
                empty.style.marginBottom = 12;
                section.Add(empty);
                section.Add(back);
                return;
            }

            var intro = Note(ReviewText("intro"));
            intro.style.marginTop = 0;
            intro.style.marginBottom = 10;
            section.Add(intro);
            var toolbar = Ui.Row();
            toolbar.style.flexWrap = Wrap.Wrap;
            toolbar.Add(back);
            if (_changes.Count > 1)
                toolbar.Add(BatchAction("all", ReviewText("all"), _changes));
            section.Add(toolbar);

            var groups = _changes.GroupBy(c => c.Group).ToList();
            var jumps = Ui.Row();
            jumps.style.flexWrap = Wrap.Wrap;
            if (groups.Count > 1) section.Add(jumps);
            foreach (var group in groups)
            {
                var entries = group.ToList();
                string title = _items[group.Key].label.text;
                var heading = Ui.Row();
                heading.style.flexWrap = Wrap.Wrap;
                heading.style.alignItems = Align.Center;
                heading.style.marginTop = 10;
                heading.style.marginBottom = 5;
                var label = Ui.SectionTitle(title + " · " + entries.Count);
                label.style.flexGrow = 1;
                label.style.maxWidth = Length.Percent(100);
                label.style.whiteSpace = WhiteSpace.Normal;
                heading.Add(label);
                if (entries.Count > 1 && groups.Count > 1)
                    heading.Add(BatchAction(group.Key.ToString(), ReviewText("group"), entries));
                section.Add(heading);
                if (groups.Count > 1)
                    jumps.Add(ReviewAction("review-jump-" + group.Key, title,
                        () => FocusReview("revert-" + entries[0].Id), ButtonKind.Ghost));

                foreach (var change in entries)
                {
                    string caption = LocalizationService.Get(change.Caption);
                    var revert = ReviewAction("revert-" + change.Id, ReviewText("one"),
                        () => RevertChanges(new[] { change }));
                    revert.tooltip = string.Format(ReviewText("revert_hint"), caption);
                    var row = Row(caption, null, revert);
                if (CanInspect(change))
                {
                    var show = ReviewAction("show-" + change.Id, PanelText("show"), () =>
                    {
                        if (_category != Category.Review || !_content.Contains(row)) return;
                        SwitchCategory(change.Group, change.Id);
                    }, ButtonKind.Ghost);
                    row.Insert(1, show);
                }
                    row.name = "settings-change-" + change.Id;
                    var text = row[0];
                    void ValueLine(string key, string value, Color color)
                    {
                        var line = Ui.Text(string.Format(ReviewText(key), value), 13, color);
                        line.name = row.name + "-" + key;
                        line.style.whiteSpace = WhiteSpace.Normal;
                        line.style.marginTop = 3;
                        text.Add(line);
                    }
                    ValueLine("before", change.Before, MenuSkin.Muted);
                    ValueLine("after", change.After, Theme.Gold);
                    section.Add(row);
                }
            }
        }

        bool CanInspect(SettingsReview.Change change)
        {
            switch (change.Id)
            {
                case "weather": case "walkReduced": case "pace": case "sidewalk": case "solo": case "guests":
                    return _showScenery != null;
                case "art": return GeneratedArt.Load(GeneratedArt.KeyArt) != null;
                default: return true;
            }
        }

        // Inspect the real control without overwriting the section's search, filter or scroll position.
        void ShowInspected(VisualElement section, VisualElement target)
        {
            string id = _inspected;
            var back = ReviewAction("inspected-back", PanelText("back"), () =>
            {
                if (!_content.Contains(section) || _inspected != id) return;
                ReturnToReview(id);
            }, ButtonKind.Secondary);
            var rows = section.Children().Skip(1).ToList();
            foreach (var row in rows)
                Ui.Show(row, row == target || (id == "keys" && row.ClassListContains("settings-binding")));
            section.Insert(1, back);
            target.schedule.Execute(() =>
            {
                if (_inspected == id && _content.Contains(target))
                {
                    _content.scrollOffset = Vector2.zero;
                    if (!UiGamepadFocus.FocusFirst(target)) back.Focus();
                }
            });
        }

        void MarkChanges()
        {
            foreach (var group in _targets.GroupBy(p => p.Value))
            {
                var row = group.Key;
                var change = _changes.FirstOrDefault(c => group.Any(p => p.Key == c.Id));
                row.style.borderRightWidth = 3;
                row.style.borderRightColor = change == null ? Color.clear : Theme.Gold;
                row.tooltip = change == null ? "" : string.Format(PanelText("before_hint"), change.Before);
            }
        }

        void CancelBatch()
        {
            if (_pendingBatch != null) _pendingBatch.text = _batchCaption;
            _pendingBatch = null;
        }

        Button BatchAction(string id, string caption, List<SettingsReview.Change> changes)
        {
            Button button = null;
            button = ReviewAction("revert-" + id, caption, () =>
            {
                if (_pendingBatch == button)
                {
                    RevertChanges(changes);
                    return;
                }
                CancelBatch();
                _resetArmed = false;
                _reset.text = LocalizationService.Get("menu.settings.reset");
                _batchCaption = caption;
                _pendingBatch = button;
                button.text = string.Format(ReviewText("confirm"), changes.Count);
            });
            button.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (_pendingBatch == button) CancelBatch();
            });
            return button;
        }

        void RevertChanges(IList<SettingsReview.Change> changes)
        {
            if (_category != Category.Review || changes.Count == 0 || !_changes.Contains(changes[0])) return;
            int index = _changes.IndexOf(changes[0]);
            var step = _review.Revert(changes, _display, _setup.sound, QualitySettings.GetQualityLevel());
            ApplyRestored(step);
            RecordSettings();
            Rebuild();
            UpdatePreview(string.Format(ReviewText("restored"), changes.Count));
            FocusReview(_changes.Count == 0 ? "review-return" : "revert-" + _changes[Math.Min(index, _changes.Count - 1)].Id);
        }

        void FocusReview(string id)
        {
            var target = _content.Q<Button>("gamepad-settings-" + id);
            if (target == null) return;
            int revision = ++_scrollRevision;
            target.schedule.Execute(() =>
            {
                if (revision != _scrollRevision || !_content.Contains(target)) return;
                target.Focus();
                _content.ScrollTo(target.parent.name?.StartsWith("settings-change-") == true ? target.parent : target);
            });
        }

        void FocusSearch()
        {
            ++_scrollRevision;
            _beforePreview = null;
            _content.scrollOffset = Vector2.zero;
            _content.Q<TextField>("settings-search-input")?.Focus();
        }

        void AddSettingSearch(VisualElement section)
        {
            var category = _category;
            _queries.TryGetValue(category, out string initial);
            // Keep the first view short, with an explicit option for the full list.
            if (!_groups.TryGetValue(category, out int selected)) selected = 1;
            var rows = new List<(VisualElement row, Label group, string text)>();
            var headings = new List<Label>();
            Label heading = null;
            foreach (var child in section.Children().Skip(1))
            {
                if (child is Label label && child.ClassListContains("settings-subheading"))
                {
                    headings.Add(heading = label);
                    continue;
                }
                var words = new List<string> { heading?.text, heading?.userData as string };
                if (child is TextElement caption) words.Add(caption.text);
                child.Query<Label>().ForEach(item => words.Add(item.text));
                child.Query<Button>().ForEach(item => words.Add(item.text));
                rows.Add((child, heading, string.Join(" ", words)));
            }
            var empty = Note(LocalizationService.Get("menu.settings.search_empty"));
            empty.style.marginBottom = 10;
            empty.style.fontSize = 15;
            var jumps = Ui.Row();
            Button reset = null;
            MenuSearchBar search = null;
            search = new MenuSearchBar("settings-search", LocalizationService.Get("menu.settings.search"), initial, Apply);
            section.Insert(1, search);
            section.Insert(2, empty);
            jumps.style.flexWrap = Wrap.Wrap;
            jumps.style.marginBottom = 6;
            section.Insert(3, jumps);
            void GoToFirstMatch()
            {
                if (!_content.Contains(section)) return;
                ++_scrollRevision;
                foreach (var row in rows)
                {
                    if (row.row.style.display.value == DisplayStyle.None) continue;
                    if (!UiGamepadFocus.FocusFirst(row.row)) continue;
                    _content.ScrollTo(row.row);
                    return;
                }
            }
            // The search covers the entire category. Clearing it restores the prior group.
            void AddFilter(int group, string caption)
            {
                var jump = MenuSkin.Button(caption, () =>
                {
                    if (!_content.Contains(section) || category != _category) return;
                    selected = _groups[category] = group;
                    Apply("");
                }, ButtonKind.Secondary, 14);
                jump.name = "gamepad-settings-jump-" + group;
                jump.style.whiteSpace = WhiteSpace.Normal;
                jump.style.maxWidth = Length.Percent(100);
                jump.style.flexGrow = 1;
                jump.style.marginRight = jump.style.marginBottom = 5;
                jumps.Add(jump);
            }
            if (headings.Count > 1)
            {
                AddFilter(0, PanelText("all"));
                for (int i = 0; i < headings.Count; i++)
                    AddFilter(i + 1, (headings[i].userData as string) ?? headings[i].text);
            }
            if (headings.Count < 2 || selected > headings.Count) selected = 0;
            reset = MenuSkin.Button(PanelText("clear"), () =>
            {
                if (!_content.Contains(section)) return;
                _groups[category] = selected = 0;
                search.ResetQuery();
            }, ButtonKind.Secondary, 14);
            reset.name = "gamepad-settings-search-reset";
            reset.style.alignSelf = Align.FlexStart;
            reset.style.whiteSpace = WhiteSpace.Normal;
            section.Insert(3, reset);
            search.Q<TextField>().RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                GoToFirstMatch();
            }, TrickleDown.TrickleDown);
            Apply(initial);

            void Apply(string query)
            {
                _dismissKeyConflict?.Invoke();
                if (_content.Contains(section))
                {
                    ++_scrollRevision;
                    _beforePreview = null;
                    _content.scrollOffset = Vector2.zero;
                }
                _queries[category] = query ?? "";
                string[] terms = MenuSearchBar.Terms(query);
                bool searching = terms.Length > 0;
                Ui.Show(jumps, jumps.childCount > 0 && !searching);
                for (int i = 0; i < jumps.childCount; i++)
                    MenuSkin.SelectTab((Button)jumps[i], i == selected);
                var groupFilter = searching || selected == 0 ? null : headings[selected - 1];
                foreach (var group in headings) Ui.Show(group, false);
                int hits = 0;
                foreach (var row in rows)
                {
                    bool match = (groupFilter == null || row.group == groupFilter) && MenuSearchBar.Matches(row.text, terms);
                    Ui.Show(row.row, match);
                    if (!match) continue;
                    if (row.group != null && groupFilter == null) Ui.Show(row.group, true);
                    hits++;
                }
                search.Count(hits, rows.Count);
                Ui.Show(empty, hits == 0);
                Ui.Show(reset, hits == 0);
            }
        }

        void AddCategory(Category category, MenuIcon.Glyph glyph, string caption)
        {
            var item = Ui.Row();
            item.name = "gamepad-settings-category-" + category.ToString().ToLowerInvariant();
            item.pickingMode = PickingMode.Position;
            item.style.alignItems = Align.Center;
            item.style.minHeight = 54f;
            item.style.flexShrink = 0f;
            item.style.marginBottom = 4f;
            Ui.Padding(item, 0f, 14f);
            Ui.Radius(item, 3f);
            Ui.Transitions(item, "background-color", "translate");
            var icon = new MenuIcon(glyph, 28f, MenuSkin.Muted);
            icon.style.marginRight = 12f;
            item.Add(icon);
            var label = Ui.Text(caption, 17f, Theme.Text, true);
            label.style.flexShrink = 1f;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexGrow = 1;
            label.style.minWidth = 0;
            item.Add(label);
            var count = Ui.Number("", 13, Theme.Gold, true);
            count.style.minWidth = 23;
            count.style.marginLeft = 4;
            count.style.flexShrink = 0;
            count.style.unityTextAlign = TextAnchor.MiddleCenter;
            count.style.backgroundColor = MenuSkin.Inset;
            Ui.Padding(count, 3, 4);
            Ui.Radius(count, 3);
            _counts.Add(category, count);
            item.Add(count);
            item.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!Ui.ReducedMotion) item.style.translate = new Translate(3f, 0f);
                if (_category != category) item.style.backgroundColor = new Color(1f, 1f, 1f, 0.06f);
                Ui.Hovered?.Invoke();
            });
            item.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                item.style.translate = new Translate(new Length(0f), new Length(0f));
                if (_category != category) item.style.backgroundColor = Color.clear;
            });
            void SelectCategory()
            {
                Ui.ButtonClicked?.Invoke();
                if (_category == category && _inspected == null)
                {
                    ++_scrollRevision;
                    _beforePreview = null;
                    _content.scrollOffset = Vector2.zero;
                    if (_category == Category.Review) FocusReview("review-return");
                    else FocusSearch();
                    return;
                }
                SwitchCategory(category);
            }
            item.RegisterCallback<ClickEvent>(_ => SelectCategory());
            GamepadSelectable.Attach(item, SelectCategory);
            item.RegisterCallback<FocusInEvent>(_ => _navigation.ScrollTo(item));
            _items[category] = (item, icon, label);
            _nav.Add(item);
        }

        internal VisualElement ActiveCategory => _items[_category].item;

        // B / Escape unwinds just the innermost settings task, like its visible return button.
        internal bool BackWithinSettings()
        {
            if (_content.Q("settings-key-conflict") != null)
                _cancelKeyConflict?.Invoke();
            else if (AtPreview)
                ReturnFromPreview();
            else if (_inspected != null)
                ReturnToReview(_inspected);
            else if (_category == Category.Review)
                SwitchCategory(_returnCategory);
            else if (_queries.TryGetValue(_category, out var query) && !string.IsNullOrEmpty(query) &&
                     _content.Q<MenuSearchBar>("settings-search") is MenuSearchBar search)
                search.ResetQuery();
            else return false;
            return true;
        }

        void ReturnFromPreview()
        {
            if (!_inlinePreview) return;
            var offset = _beforePreview ?? Vector2.zero;
            _beforePreview = null;
            ActiveCategory.Focus();
            RestoreOffset(_category, offset);
        }

        void ReturnToReview(string id)
        {
            SwitchCategory(Category.Review);
            FocusReview(_changes.Any(change => change.Id == id) ? "show-" + id : "review-return");
        }

        void SwitchCategory(Category category, string inspect = null)
        {
            RememberPosition();
            if (category == Category.Review && _inspected == null) _returnCategory = _category;
            _inspected = inspect;
            _category = category;
            _scrollPositions.TryGetValue(category, out var savedOffset);
            Rebuild();
            _items[category].item.Focus();
            RestoreOffset(category, inspect == null ? savedOffset : Vector2.zero);
        }

        void MoveIndicator()
        {
            var item = _items[_category].item;
            if (float.IsNaN(item.worldBound.y)) return;
            _indicator.style.top = item.worldBound.y - _nav.worldBound.y + 10f;
            _indicator.style.height = item.worldBound.height - 20f;
        }

        internal static bool CompactPresets(float width, float height) => width < 960f || height < 600f;

        // Only compare options controlled by this preset. Resolution and audio are independent.
        internal static bool MatchesPreset(DisplaySettings current, DisplaySettings.Preset preset)
        {
            var expected = new DisplaySettings();
            expected.ApplyPreset(preset);
            return current.quality == expected.quality && current.city3D == expected.city3D &&
                current.city3DQuality == expected.city3DQuality && current.tiltedBoard == expected.tiltedBoard &&
                current.showMinimap == expected.showMinimap && current.reducedMotion == expected.reducedMotion &&
                (preset != DisplaySettings.Preset.Cinematic ||
                    (current.menuLight == expected.menuLight && Mathf.Approximately(current.tiltDegrees, expected.tiltDegrees)));
        }

        void RefreshPresets()
        {
            foreach (var pair in _presets)
            {
                bool selected = MatchesPreset(_display, pair.Key);
                var item = pair.Value;
                Ui.Show(item.mark, selected);
                item.title.style.color = selected ? Theme.Gold : Theme.Text;
                Ui.Border(item.card, 1f, selected ? Theme.Gold : Theme.Line);
            }
        }

        VisualElement PresetCard(DisplaySettings.Preset preset)
        {
            var card = Ui.Row();
            card.name = "settings-preset-" + preset;
            card.tooltip = DisplaySettings.PresetHint(preset);
            card.pickingMode = PickingMode.Position;
            card.style.minWidth = 0f;
            card.style.flexGrow = 1f;
            card.style.flexBasis = 0f;
            card.style.alignItems = Align.Center;
            card.style.marginRight = preset == DisplaySettings.Preset.Esports ? 0f : 10f;
            card.style.backgroundColor = MenuSkin.Surface;
            Ui.Radius(card, 3f);
            Ui.Border(card, 1f, Theme.Line);
            Ui.Padding(card, 10f, 14f);
            Ui.Transitions(card, "background-color", "translate");
            var glyph = preset == DisplaySettings.Preset.LowEnd ? MenuIcon.Glyph.Monitor
                : preset == DisplaySettings.Preset.Cinematic ? MenuIcon.Glyph.Skyline : MenuIcon.Glyph.Flame;
            var icon = new MenuIcon(glyph, 30f, GameColors.Accent);
            icon.style.marginRight = 12f;
            card.Add(icon);
            var texts = Ui.Column();
            texts.style.flexShrink = 1f;
            texts.style.minWidth = 0;
            var title = Ui.Text(DisplaySettings.PresetTitle(preset), 15f, Theme.Text, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(title);
            var hint = Ui.Text(DisplaySettings.PresetHint(preset), 12f, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(hint);
            card.Add(texts);
            var mark = new MenuIcon(MenuIcon.Glyph.Star, 16, Theme.Gold);
            mark.style.marginLeft = 5;
            mark.style.flexShrink = 0;
            card.Add(mark);
            _presets[preset] = (card, hint, title, mark);
            card.RegisterCallback<FocusInEvent>(_ => UpdatePreview(card.tooltip));
            card.RegisterCallback<PointerEnterEvent>(_ =>
            {
                card.style.backgroundColor = MenuSkin.Hover;
                if (!Ui.ReducedMotion) card.style.translate = new Translate(0f, -2f);
                Ui.Hovered?.Invoke();
            });
            card.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                card.style.backgroundColor = MenuSkin.Surface;
                card.style.translate = new Translate(new Length(0f), new Length(0f));
            });
            void ApplyPreset()
            {
                Ui.ButtonClicked?.Invoke();
                _display.ApplyPreset(preset);
                Save();
                _backgroundChanged?.Invoke();
                Rebuild();
                UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.preset"), DisplaySettings.PresetTitle(preset)));
            }
            card.RegisterCallback<ClickEvent>(_ => ApplyPreset());
            GamepadSelectable.Attach(card, ApplyPreset);
            return card;
        }

        // ================================================================== Разделы

        internal const string SceneryButton = "gamepad-settings-city-preview";

        void AddSceneryButton(VisualElement section)
        {
            if (_showScenery == null) return;
            Button open = null;
            open = MenuSkin.Button(LocalizationService.Get("menu.scenery.preview"), () => _showScenery(open),
                ButtonKind.Secondary, 14);
            open.name = SceneryButton;
            open.style.marginTop = 6;
            open.style.marginBottom = 6;
            open.style.whiteSpace = WhiteSpace.Normal;
            open.style.height = StyleKeyword.Auto;
            open.style.minHeight = 38;
            foreach (var id in new[] { "weather", "walkReduced", "pace", "sidewalk", "solo", "guests" })
                _targets.Add(id, open);
            section.Add(open);
        }

        internal void RefreshSceneryControls()
        {
            RecordSettings();
            var position = _content.scrollOffset;
            Rebuild();
            var origin = _content.Q<Button>(SceneryButton);
            origin?.schedule.Execute(() =>
            {
                if (origin.panel == null || !origin.enabledInHierarchy || origin.resolvedStyle.display == DisplayStyle.None) return;
                _content.scrollOffset = position;
                origin.Focus();
            });
        }

        void ScreenSection(VisualElement s)
        {
            s.Add(SectionHead(MenuIcon.Glyph.Monitor, LocalizationService.Get("menu.settings.screen")));
            s.Add(SubHead(PanelText("display")));
            // First localization slice: language choice is available from Settings too.
            // Rebuild the menu to refresh labels created programmatically by UI Toolkit.
            s.Add(Row(LocalizationService.Get("menu.settings.detail.002"), LocalizationService.Get("menu.settings.detail.003"),
                new Segmented(new[] { "Русский", "English" }, LocalizationService.Language == "en" ? 1 : 0, i =>
                {
                    LocalizationService.SetLanguage(i == 1 ? "en" : "ru");
                    _app.ShowMenu();
                })));

            s.Add(SettingRow("fullscreen", LocalizationService.Get("menu.settings.detail.004"), LocalizationService.Get("menu.settings.detail.005"),
                new Segmented(new[] { LocalizationService.Get("menu.settings.detail.006"), LocalizationService.Get("menu.settings.detail.007") }, _display.fullscreen ? 0 : 1, i =>
                {
                    _display.fullscreen = i == 0;
                    Save();
                })));

            var names = _resolutions.Select(r => $"{r.x} × {r.y}").ToList();
            int current = Mathf.Max(0, _resolutions.FindIndex(r => r.x == _display.width && r.y == _display.height));
            s.Add(SettingRow("resolution", LocalizationService.Get("menu.settings.detail.008"), null, Stepper(names, current, i =>
            {
                _display.width = _resolutions[i].x;
                _display.height = _resolutions[i].y;
                if (_autoPreview) _preview.SetViewport(SelectedViewport());
                Save();
            })));

            var levels = QualitySettings.names;
            if (levels != null && levels.Length > 1)
            {
                int quality = _display.quality >= 0 ? _display.quality : QualitySettings.GetQualityLevel();
                s.Add(SettingRow("quality", LocalizationService.Get("menu.settings.detail.009"), LocalizationService.Get("menu.settings.detail.010"), Stepper(levels.ToList(), quality, i =>
                {
                    _display.quality = i;
                    Save();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.quality"), levels[i]));
                })));
            }

            if (Application.isEditor)
                s.Add(Note(LocalizationService.Get("menu.settings.detail.026")));
            s.Add(SubHead(LocalizationService.Get("menu.settings.detail.011"), PanelText("background")));
            AddSceneryButton(s);
            s.Add(SettingRow("light", LocalizationService.Get("menu.settings.detail.012"), LocalizationService.Get("menu.settings.detail.013"),
                new Segmented(new[] { LocalizationService.Get("menu.settings.detail.014"), LocalizationService.Get("menu.settings.detail.015"), LocalizationService.Get("menu.settings.detail.016") }, _display.menuLight, i =>
                {
                    _display.menuLight = i;
                    Save();
                    _backgroundChanged?.Invoke();
                    UpdatePreview(i == 0 ? LocalizationService.Get("menu.settings.detail.017") : i == 1 ? LocalizationService.Get("menu.settings.detail.018") : LocalizationService.Get("menu.settings.detail.019"));
                })));
            s.Add(SettingRow("palette", LocalizationService.Get("menu.settings.detail.020"), LocalizationService.Get("menu.settings.detail.021"),
                new Segmented(new[] { LocalizationService.Get("menu.palette.0"), LocalizationService.Get("menu.palette.1"), LocalizationService.Get("menu.palette.2") }, _display.menuPalette, i =>
                {
                    _display.menuPalette = i;
                    Save();
                    _backgroundChanged?.Invoke();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.palette"), LocalizationService.Get("menu.palette." + i)));
                })));
            s.Add(SettingRow("festive", LocalizationService.Get("menu.home.festive"), LocalizationService.Get("menu.home.garland"),
                new SwitchToggle(_display.menuFestive, on =>
                {
                    _display.menuFestive = on;
                    Save();
                    _backgroundChanged?.Invoke();
                })));
            if (GeneratedArt.Load(GeneratedArt.KeyArt) != null)
                s.Add(SettingRow("art", LocalizationService.Get("menu.settings.detail.022"), LocalizationService.Get("menu.settings.detail.023"),
                    new SwitchToggle(_display.menuKeyArt, on =>
                    {
                        _display.menuKeyArt = on;
                        Save();
                        _backgroundChanged?.Invoke();
                        UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.024") : LocalizationService.Get("menu.settings.detail.025"));
                    })));
            s.Add(SubHead(LocalizationService.Get("menu.settings.camera_heading"), PanelText("camera")));
            AddCameraSettings(s);
        }

        void SoundSection(VisualElement s)
        {
            s.Add(SectionHead(MenuIcon.Glyph.Speaker, LocalizationService.Get("menu.settings.sound")));
            s.Add(SettingRow("sound", LocalizationService.Get("menu.settings.detail.027"), LocalizationService.Get("menu.settings.detail.028"), new SwitchToggle(_setup.sound, on =>
            {
                _setup.sound = on;
                if (_app != null) _app.Sound.Enabled = on;
                _setup.Save();
                RecordSettings();
                _app?.Music?.Sync(MusicSoundscape.ShouldPlay(_display.musicEnabled, on,
                    _display.musicVolume), _display.musicVolume);
                if (on) _app?.Sound.Play(Sfx.Bell, 0.6f);
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.029") : LocalizationService.Get("menu.settings.detail.030"));
            })));

            // Громкость: слайдер, значок динамика меняется по уровню, число и тестовый звук.
            var volumeRow = Ui.Row();
            volumeRow.name = "settings-volume";
            volumeRow.style.alignItems = Align.Center;
            var speaker = new MenuIcon(MenuIcon.Glyph.Speaker, 28f, GameColors.Accent);
            speaker.style.flexShrink = 0;
            speaker.style.marginRight = 10f;
            volumeRow.Add(speaker);
            var value = Ui.Number("", 18f, Theme.Text, true);
            value.style.width = 56f;
            value.style.flexShrink = 0;
            value.style.unityTextAlign = TextAnchor.MiddleRight;
            void Show(float v)
            {
                value.text = $"{Mathf.RoundToInt(v * 100f)}%";
                speaker.Level = v <= 0.001f ? 0 : v < 0.34f ? 1 : v < 0.67f ? 2 : 3;
            }
            var slider = new ValueSlider(220f, _display.volume, 0.05f, v =>
            {
                _display.volume = v;
                AudioListener.volume = v;
                Show(v);
            }, v =>
            {
                Save();
                _app?.Sound.Play(Sfx.Bell, 0.6f);
                UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.volume_test"), Mathf.RoundToInt(v * 100f)));
            });
            volumeRow.Add(slider);
            volumeRow.Add(value);
            Show(_display.volume);
            s.Add(SettingRow("volume", LocalizationService.Get("menu.settings.detail.031"), LocalizationService.Get("menu.settings.detail.032"), volumeRow));

            // Original loop is independent of SFX and opt-in for migrated saves.
            s.Add(SettingRow("music", LocalizationService.Get("menu.settings.music"),
                LocalizationService.Get("menu.settings.music_hint"),
                new SwitchToggle(_display.musicEnabled, on =>
            {
                _display.musicEnabled = on;
                Save();
                _app?.Music?.Sync(MusicSoundscape.ShouldPlay(on, _setup.sound,
                    _display.musicVolume), _display.musicVolume);
                UpdatePreview(LocalizationService.Get(on
                    ? "menu.settings.music_on" : "menu.settings.music_off"));
            })));

            var musicVolumeRow = Ui.Row();
            musicVolumeRow.name = "settings-music-volume";
            musicVolumeRow.style.alignItems = Align.Center;
            var musicValue = Ui.Number("", 16f, Theme.Text, true);
            musicValue.style.width = 54f;
            musicValue.style.flexShrink = 0;
            musicValue.style.unityTextAlign = TextAnchor.MiddleRight;
            void ShowMusicVolume(float valueNow) =>
                musicValue.text = Mathf.RoundToInt(valueNow * 100f) + "%";
            musicVolumeRow.Add(new ValueSlider(220f, _display.musicVolume, 0.05f, valueNow =>
            {
                _display.musicVolume = MusicSoundscape.SafeVolume(valueNow);
                ShowMusicVolume(_display.musicVolume);
                _app?.Music?.Sync(MusicSoundscape.ShouldPlay(
                    _display.musicEnabled, _setup.sound, _display.musicVolume),
                    _display.musicVolume);
            }, _ =>
            {
                Save();
                UpdatePreview(LocalizationService.Get("menu.settings.music_volume_saved"));
            }));
            musicVolumeRow.Add(musicValue);
            ShowMusicVolume(_display.musicVolume);
            s.Add(SettingRow("music-volume", LocalizationService.Get("menu.settings.music_volume"),
                LocalizationService.Get("menu.settings.music_volume_hint"), musicVolumeRow));

            s.Add(SettingRow("ui-sounds", LocalizationService.Get("menu.settings.detail.033"), LocalizationService.Get("menu.settings.detail.034"), new SwitchToggle(_display.uiSounds, on =>
            {
                _display.uiSounds = on;
                Save();
            })));

            var test = Ui.Row();
            test.style.flexWrap = Wrap.Wrap;
            foreach (var (caption, sfx) in new[] { (LocalizationService.Get("menu.settings.detail.035"), Sfx.Card), (LocalizationService.Get("menu.settings.detail.036"), Sfx.Coin), (LocalizationService.Get("menu.settings.detail.037"), Sfx.Bell), (LocalizationService.Get("menu.settings.detail.038"), Sfx.Fanfare) })
            {
                var button = MenuSkin.Button(caption, () => _app?.Sound.Play(sfx), ButtonKind.Secondary, 13f);
                button.style.marginRight = 6f;
                test.Add(button);
            }
            s.Add(Row(LocalizationService.Get("menu.settings.detail.039"), null, test));
        }

        void GameplaySection(VisualElement s)
        {
            s.Add(SectionHead(MenuIcon.Glyph.Gamepad, LocalizationService.Get("menu.settings.gameplay")));
            s.Add(SettingRow("tilt", LocalizationService.Get("menu.settings.detail.040"), LocalizationService.Get("menu.settings.detail.041"), new SwitchToggle(_display.tiltedBoard, on =>
            {
                _display.tiltedBoard = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.042") : LocalizationService.Get("menu.settings.detail.043"));
            })));
            s.Add(SettingRow("city", LocalizationService.Get("menu.settings.detail.044"), LocalizationService.Get("menu.settings.detail.045"), new SwitchToggle(_display.city3D, on =>
            {
                _display.city3D = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.046") : LocalizationService.Get("menu.settings.detail.047"));
            })));
            int angle = Mathf.Max(0, Array.IndexOf(DisplaySettings.TiltOptions, _display.tiltDegrees));
            s.Add(SettingRow("angle", LocalizationService.Get("menu.settings.detail.048"), LocalizationService.Get("menu.settings.detail.049"),
                new Segmented(new[] { "30°", "38°", "45°" }, angle, i =>
                {
                    _display.tiltDegrees = DisplaySettings.TiltOptions[i];
                    Save();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.camera_angle"), DisplaySettings.TiltOptions[i]));
                })));
            s.Add(SettingRow("city-quality", LocalizationService.Get("menu.settings.detail.050"), LocalizationService.Get("menu.settings.detail.051"),
                new Segmented(DisplaySettings.City3DQualityNames, Mathf.Clamp(_display.city3DQuality, 0, 2), i =>
                {
                    _display.city3DQuality = i;
                    Save();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.city_quality"), DisplaySettings.City3DQualityNames[i].ToLowerInvariant()));
                })));
            s.Add(SettingRow("map", LocalizationService.Get("menu.settings.detail.052"), LocalizationService.Get("menu.settings.detail.053"), new SwitchToggle(_display.showMinimap, on =>
            {
                _display.showMinimap = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.054") : LocalizationService.Get("menu.settings.detail.055"));
            })));
            var tutorial = MenuSkin.Button(LocalizationService.Get("menu.settings.detail.056"), () => { }, ButtonKind.Secondary, 13f);
            tutorial.clicked += () =>
            {
                PlayerPrefs.DeleteKey(GameView.TutorialPrefsKey);
                PlayerPrefs.Save();
                tutorial.text = LocalizationService.Get("menu.settings.detail.057");
                Ui.SetEnabled(tutorial, false);
            };
            s.Add(Row(LocalizationService.Get("menu.settings.detail.058"), LocalizationService.Get("menu.settings.detail.059"), tutorial));
            if (_openBook != null)
            {
                var book = MenuSkin.Button(LocalizationService.Get("menu.settings.open_book"), _openBook, ButtonKind.Secondary, 14f);
                book.name = "gamepad-settings-open-book";
                s.Add(Row(LocalizationService.Get("menu.settings.book_preview"), LocalizationService.Get("menu.settings.book_preview_hint"), book));
            }
            s.Add(Note(LocalizationService.Get("menu.settings.detail.060")));
        }

        void AddCameraSettings(VisualElement s)
        {
            s.Add(CameraRow("speed", LocalizationService.Get("menu.settings.detail.062"), LocalizationService.Get("menu.settings.detail.063"),
                new Segmented(DisplaySettings.SpeedNames, Mathf.Clamp(_display.cameraSpeed, 0, 2), i =>
                {
                    _display.cameraSpeed = i;
                    Save();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.camera_speed"), DisplaySettings.SpeedNames[i].ToLowerInvariant()));
                })));
            s.Add(CameraRow("smooth", LocalizationService.Get("menu.settings.detail.064"), LocalizationService.Get("menu.settings.detail.065"), new SwitchToggle(_display.smoothCamera, on =>
            {
                _display.smoothCamera = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.066") : LocalizationService.Get("menu.settings.detail.067"));
            })));
            s.Add(CameraRow("left-drag", LocalizationService.Get("menu.settings.detail.068"), LocalizationService.Get("menu.settings.detail.069") +
                      LocalizationService.Get("menu.settings.detail.070"), new SwitchToggle(_display.leftDragRotates, on =>
            {
                _display.leftDragRotates = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.071") : LocalizationService.Get("menu.settings.detail.072"));
            })));
            s.Add(CameraRow("invert-tilt", LocalizationService.Get("menu.settings.detail.073"), LocalizationService.Get("menu.settings.detail.074"), new SwitchToggle(_display.invertTilt, on =>
            {
                _display.invertTilt = on;
                Save();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.075") : LocalizationService.Get("menu.settings.detail.076"));
            })));
            s.Add(CameraRow("zoom", LocalizationService.Get("menu.settings.detail.077"), LocalizationService.Get("menu.settings.detail.078"),
                new Segmented(new[] { LocalizationService.Get("menu.settings.detail.079"), LocalizationService.Get("menu.settings.detail.080"), LocalizationService.Get("menu.settings.detail.081") }, Mathf.Clamp(_display.zoomSpeed, 0, 2), i =>
                {
                    _display.zoomSpeed = i;
                    Save();
                    UpdatePreview(LocalizationService.Get("menu.settings.detail.082"));
                })));
        }

        VisualElement CameraRow(string key, string caption, string hint, VisualElement control)
        {
            var row = SettingRow(key, caption, hint, control);
            row.name = "settings-camera-" + key;
            return row;
        }

        void ControlsSection(VisualElement s)
        {
            s.Add(SectionHead(MenuIcon.Glyph.Keyboard, LocalizationService.Get("menu.settings.detail.061")));
            s.Add(SubHead(LocalizationService.Get("menu.settings.detail.083")));
            foreach (var (keys, action) in new[]
            {
                (LocalizationService.Get("menu.settings.detail.084"), _display.leftDragRotates
                    ? LocalizationService.Get("menu.settings.detail.085")
                    : LocalizationService.Get("menu.settings.detail.086")),
                (LocalizationService.Get("menu.settings.detail.087"), _display.leftDragRotates
                    ? LocalizationService.Get("menu.settings.detail.088")
                    : LocalizationService.Get("menu.settings.detail.089")),
                (LocalizationService.Get("menu.settings.detail.090"), LocalizationService.Get("menu.settings.detail.091")),
                (LocalizationService.Get("menu.settings.detail.092"), LocalizationService.Get("menu.settings.detail.093")),
            }) s.Add(KeyRow(keys, action));
            s.Add(SubHead(LocalizationService.Get("menu.settings.detail.094")));
            AddCameraBindings(s);
            foreach (var (keys, action) in new[]
            {
                ("Esc", LocalizationService.Get("menu.settings.detail.098")),
                ("← / →, Enter", LocalizationService.Get("menu.settings.detail.099")),
                ("F3", LocalizationService.Get("menu.settings.detail.100")),
            }) s.Add(KeyRow(keys, action));
        }

        Action _dismissKeyConflict, _cancelKeyConflict;

        void AddCameraBindings(VisualElement section)
        {
            var keys = Enumerable.Range((int)Key.A, (int)Key.Z - (int)Key.A + 1)
                .Select(code => (Key)code).Append(Key.Home).ToArray();
            var labels = keys.Select(key => key.ToString()).ToList();
            var fields = new Dictionary<CameraAction, DropdownField>();
            var conflict = Ui.Column();
            conflict.name = "settings-key-conflict";
            conflict.style.marginTop = 8;
            conflict.style.width = Length.Percent(100);
            conflict.style.flexShrink = 0;
            conflict.style.backgroundColor = MenuSkin.Surface;
            Ui.Padding(conflict, 10, 12);
            Ui.Radius(conflict, 3);
            conflict.style.maxWidth = Length.Percent(100);
            var prompt = Ui.Text("", 15, Theme.Gold, true);
            prompt.style.whiteSpace = WhiteSpace.Normal;
            prompt.style.marginBottom = 5;
            conflict.Add(prompt);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            conflict.Add(actions);
            Action pending = null;
            DropdownField origin = null;
            void Dismiss()
            {
                pending = null;
                conflict.RemoveFromHierarchy();
            }
            _dismissKeyConflict = Dismiss;
            var swap = ReviewAction("key-swap", ReviewText("swap"), () => pending?.Invoke());
            actions.Add(swap);
            _cancelKeyConflict = () =>
            {
                Dismiss();
                origin?.Focus();
            };
            actions.Add(ReviewAction("key-cancel", ReviewText("cancel"), _cancelKeyConflict, ButtonKind.Ghost));

            void SaveKeys()
            {
                Dismiss();
                foreach (var pair in fields)
                    pair.Value.SetValueWithoutNotify(DisplaySettings.CameraKey(_display, pair.Key).ToString());
                _display.Save();
                RecordSettings();
                UpdatePreview(LocalizationService.Get("menu.settings.camera_key.saved"));
            }

            for (int i = 0; i < SettingsReview.Actions.Length; i++)
            {
                var action = (CameraAction)i;
                string caption = SettingsReview.CameraCaption(action);
                var field = new DropdownField(labels, Array.IndexOf(keys, DisplaySettings.CameraKey(_display, action)))
                {
                    name = "camera-key-" + SettingsReview.Actions[i],
                    tooltip = caption
                };
                field.style.width = 132;
                field.style.maxWidth = Length.Percent(100);
                var input = field.Q(className: BaseField<string>.inputUssClassName) ?? field;
                input.style.backgroundColor = MenuSkin.Blue;
                input.style.minHeight = 32;
                input.style.color = Theme.Text;
                input.style.alignItems = Align.Center;
                Ui.Border(input, 1, MenuSkin.Edge);
                Ui.Radius(input, 3);
                Ui.Padding(input, 4, 10);
                var value = input.Q<TextElement>();
                if (value != null)
                {
                    value.style.color = Theme.Text;
                    value.style.fontSize = 15;
                    value.style.unityFontStyleAndWeight = FontStyle.Bold;
                }
                field.RegisterCallback<FocusInEvent>(_ => Ui.Border(input, 1, Theme.Gold));
                field.RegisterCallback<FocusOutEvent>(_ => Ui.Border(input, 1, MenuSkin.Edge));
                fields.Add(action, field);
                var row = Row(caption, null, field);
                Ui.Padding(row, 7, 10);
                row.AddToClassList("settings-binding");
                if (i == 0) _targets.Add("keys", row);
                section.Add(row);
                field.RegisterValueChangedCallback(change =>
                {
                    if (!_content.Contains(field)) return;
                    Dismiss();
                    int index = labels.IndexOf(change.newValue);
                    Key previous = DisplaySettings.CameraKey(_display, action);
                    if (index >= 0 && _display.TryAssignCameraKey(action, keys[index]))
                    {
                        SaveKeys();
                        return;
                    }

                    field.SetValueWithoutNotify(previous.ToString());
                    if (index < 0) return;
                    Key requested = keys[index];
                    int owner = _display.CameraKeyOwner(requested);
                    if (owner < 0) return;
                    var other = (CameraAction)owner;
                    origin = field;
                    prompt.text = string.Format(ReviewText("swap_hint"), caption, requested,
                        SettingsReview.CameraCaption(other), previous);
                    row.Add(conflict);
                    UpdatePreview(LocalizationService.Get("menu.settings.camera_key.conflict"));
                    pending = () =>
                    {
                        if (!_content.Contains(conflict)) return;
                        if (_display.TrySwapCameraKeys(action, previous, other, requested)) SaveKeys();
                        else Dismiss();
                        field.Focus();
                    };
                    swap.schedule.Execute(() =>
                    {
                        if (!_content.Contains(conflict) || origin != field) return;
                        swap.Focus();
                        _content.ScrollTo(conflict);
                    });
                });
            }
            section.Add(ReviewAction("key-reset", LocalizationService.Get("menu.settings.camera_key.reset"), () =>
            {
                _display.ResetCameraKeys();
                SaveKeys();
            }));
        }

        /// <summary>Строка справки: клавиша в рамке и что она делает.</summary>
        static VisualElement KeyRow(string keys, string action)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.paddingTop = 3f;
            row.style.paddingBottom = 3f;
            var key = Ui.Text(keys, 13f, Theme.Text, true);
            row.style.flexWrap = Wrap.Wrap;
            key.style.width = 202;
            key.style.flexShrink = 0;
            key.style.maxWidth = Length.Percent(100);
            key.style.whiteSpace = WhiteSpace.Normal;
            key.style.marginRight = 12f;
            key.style.unityTextAlign = TextAnchor.MiddleCenter;
            key.style.backgroundColor = MenuSkin.Blue;
            Ui.Border(key, 1f, MenuSkin.Edge);
            key.style.borderBottomWidth = 3;
            key.style.borderBottomColor = MenuSkin.Inset;
            Ui.Radius(key, 3f);
            Ui.Padding(key, 4f, 8f);
            row.Add(key);
            var text = Ui.Text(action, 14f, MenuSkin.Muted);
            text.style.flexBasis = 160;
            text.style.flexGrow = 1;
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.flexShrink = 1f;
            row.Add(text);
            return row;
        }

        void AccessSection(VisualElement s)
        {
            s.Add(SectionHead(MenuIcon.Glyph.Access, LocalizationService.Get("menu.settings.access")));
            s.Add(SubHead(PanelText("motion")));
            s.Add(SettingRow("motion", LocalizationService.Get("menu.settings.detail.101"), LocalizationService.Get("menu.settings.detail.102"), new SwitchToggle(_display.reducedMotion, on =>
            {
                _display.reducedMotion = on;
                Save();
                _backgroundChanged?.Invoke();
                UpdatePreview(on ? LocalizationService.Get("menu.settings.detail.103") : LocalizationService.Get("menu.settings.detail.104"));
            })));
            s.Add(SettingRow("traffic", LocalizationService.Get("menu.traffic.title"), LocalizationService.Get("menu.traffic.hint"),
                new Segmented(new[] { LocalizationService.Get("menu.traffic.auto"),
                    LocalizationService.Get("menu.traffic.on"), LocalizationService.Get("menu.traffic.off") },
                    Mathf.Clamp(_display.menuTrafficMode, 0, 2), i =>
                    {
                        _display.menuTrafficMode = i;
                        Save();
                    })));
            s.Add(SettingRow("particles", LocalizationService.Get("menu.weather_motion.title"), LocalizationService.Get("menu.weather_motion.hint"),
                new Segmented(new[] { LocalizationService.Get("menu.traffic.auto"),
                    LocalizationService.Get("menu.traffic.on"), LocalizationService.Get("menu.traffic.off") },
                    DisplaySettings.WeatherMode(_display.menuWeatherMotion), i =>
                    {
                        _display.menuWeatherMotion = i;
                        Save();
                        _backgroundChanged?.Invoke();
                    })));
            AddSceneryButton(s);
            s.Add(SubHead(PanelText("scale")));
            var scales = DisplaySettings.UiScales;
            int index = DisplaySettings.UiScaleIndex(_display.uiScale);
            s.Add(SettingRow("scale", LocalizationService.Get("menu.settings.detail.105"), LocalizationService.Get("menu.settings.detail.106"),
                new Segmented(scales.Select(x => $"{Mathf.RoundToInt(x * 100f)}%").ToList(), index, i =>
                {
                    _display.uiScale = scales[i];
                    Save();
                    UpdatePreview(string.Format(LocalizationService.Get("menu.settings.dynamic.ui_scale"), Mathf.RoundToInt(scales[i] * 100f)));
                })));
            AddComponentScale(s, "minimap", _display.minimapScale, scale => _display.minimapScale = scale);
            AddComponentScale(s, "tooltip", _display.mapTooltipScale, scale => _display.mapTooltipScale = scale);
            s.Add(SettingRow("colors", ReviewText("colors"), ReviewText("colors_hint"),
                new SwitchToggle(_display.accessiblePlayerColors, on =>
                {
                    _display.accessiblePlayerColors = on;
                    Save();
                })));
            s.Add(SettingRow("markers", ReviewText("markers"), ReviewText("markers_hint"),
                new SwitchToggle(_display.showOwnerMarkers, on =>
                {
                    _display.showOwnerMarkers = on;
                    Save();
                })));
            s.Add(Note(LocalizationService.Get("menu.settings.detail.107")));
            AddThemeProfile(s);
        }

        void AddComponentScale(VisualElement section, string component, float value, Action<float> changed)
        {
            var scales = DisplaySettings.UiScales;
            var labels = scales.Select(scale => $"{Mathf.RoundToInt(scale * 100f)}%").ToList();
            section.Add(SettingRow(component == "minimap" ? "map-scale" : "tooltip-scale",
                LocalizationService.Get("menu.settings.scale." + component), null,
                new Segmented(labels, DisplaySettings.UiScaleIndex(value), index =>
                {
                    changed(scales[index]);
                    _display.Save();
                    RecordSettings();
                    UpdatePreview(null);
                })));
        }

        void AddThemeProfile(VisualElement section)
        {
            section.Add(SubHead(LocalizationService.Get("menu.settings.theme.title"), PanelText("theme")));
            var text = new TextField(LocalizationService.Get("menu.settings.theme.json"))
            {
                multiline = true,
                maxLength = InterfaceThemeProfile.MaximumLength + 1
            };
            text.name = "settings-theme-json";
            text.SetValueWithoutNotify(_themeDraft);
            text.RegisterValueChangedCallback(e =>
            {
                if (_content.Contains(text)) _themeDraft = e.newValue ?? "";
            });
            text.style.flexDirection = FlexDirection.Column;
            text.style.alignItems = Align.Stretch;
            text.style.marginBottom = 8;
            text.labelElement.style.color = Theme.Text;
            text.labelElement.style.fontSize = 14;
            text.labelElement.style.marginBottom = 5;
            text.labelElement.style.minWidth = 0;
            text.labelElement.style.width = Length.Percent(100);
            var input = text.Q(className: TextField.inputUssClassName) ?? text;
            input.style.backgroundColor = MenuSkin.Inset;
            input.style.color = Theme.Text;
            input.style.fontSize = 14;
            input.style.minHeight = 74;
            input.style.unityTextAlign = TextAnchor.UpperLeft;
            Ui.Border(input, 1, MenuSkin.Edge);
            Ui.Radius(input, 3);
            Ui.Padding(input, 6, 8);
            GamepadTextEntry.InstallFocusBorder(text, input, MenuSkin.Edge);
            text.style.minHeight = 104f;
            text.style.maxHeight = 134f;
            var editor = Ui.Column();
            editor.Add(text);
            section.Add(editor);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            var copy = MenuSkin.Button(LocalizationService.Get("menu.settings.theme.copy"), () =>
            {
                GUIUtility.systemCopyBuffer = InterfaceThemeProfile.Export(_display);
                UpdatePreview(LocalizationService.Get("menu.settings.theme.copied"));
            }, ButtonKind.Secondary, 13f);
            copy.style.marginRight = 6f;
            actions.Add(copy);
            actions.Add(MenuSkin.Button(LocalizationService.Get("menu.settings.theme.apply"), () =>
            {
                if (!InterfaceThemeProfile.TryApply(text.value, _display))
                {
                    UpdatePreview(LocalizationService.Get("menu.settings.theme.invalid"));
                    return;
                }
                Save();
                _backgroundChanged?.Invoke();
                Rebuild();
                UpdatePreview(LocalizationService.Get("menu.settings.theme.applied"));
            }, ButtonKind.Secondary, 13f));
            editor.Add(actions);
        }

        // ================================================================== Строки и мелочи

        static VisualElement SectionHead(MenuIcon.Glyph glyph, string title)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 12f;
            var icon = new MenuIcon(glyph, 34f, GameColors.Accent);
            icon.style.marginRight = 12f;
            row.Add(icon);
            var heading = Ui.Text(title, 24f, Theme.Text, true);
            heading.style.flexShrink = 1;
            heading.style.whiteSpace = WhiteSpace.Normal;
            row.Add(heading);
            return row;
        }

        static Label SubHead(string text, string shortTitle = null)
        {
            var label = Ui.SectionTitle(text);
            label.userData = shortTitle ?? text;
            label.style.color = Theme.Gold;
            label.style.fontSize = 14;
            label.AddToClassList("settings-subheading");
            label.style.marginTop = 14f;
            return label;
        }

        static Label Note(string text)
        {
            var label = Ui.Text(text, 12f, MenuSkin.Muted);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 12f;
            return label;
        }

        /// <summary>Строка настройки: подпись и пояснение слева, управление справа.</summary>
        VisualElement SettingRow(string id, string caption, string hint, VisualElement control)
        {
            var row = Row(caption, hint, control);
            row.name = "settings-option-" + id;
            _targets.Add(id, row);
            return row;
        }

        static VisualElement Row(string caption, string hint, VisualElement control)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.backgroundColor = MenuSkin.Inset;
            row.style.marginBottom = 5;
            Ui.Padding(row, 9, 10);
            Ui.Radius(row, 3);
            row.style.borderBottomWidth = 1f;
            row.style.borderBottomColor = Theme.Line;
            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1f;
            texts.style.marginRight = 14f;
            texts.style.flexBasis = 190;
            texts.style.marginBottom = 4;
            texts.style.minWidth = 0;
            var title = Ui.Text(caption, 16f, Theme.Text, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(title);
            if (!string.IsNullOrEmpty(hint))
            {
                var label = Ui.Text(hint, 13f, MenuSkin.Muted);
                label.style.whiteSpace = WhiteSpace.Normal;
                texts.Add(label);
            }
            row.Add(texts);
            row.RegisterCallback<FocusInEvent>(_ => row.style.borderLeftColor = Theme.Gold);
            row.RegisterCallback<FocusOutEvent>(_ => row.style.borderLeftColor = Color.clear);
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = Color.clear;
            control.style.maxWidth = Length.Percent(100);
            control.style.flexShrink = 0f;
            row.Add(control);
            return row;
        }

        /// <summary>«‹ значение ›» — для длинных списков (разрешения, уровни качества).</summary>
        static VisualElement Stepper(List<string> values, int index, Action<int> changed)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            var label = Ui.Number("", 15f, Theme.Text, true);
            label.style.width = 150f;
            label.style.flexShrink = 1;
            label.style.minWidth = 0;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            int current = values.Count == 0 ? 0 : Mathf.Clamp(index, 0, values.Count - 1);
            void Show() => label.text = values.Count > 0 ? values[current] : "—";
            var left = ArrowButton(2, () => { current = (current - 1 + values.Count) % values.Count; Show(); Ui.Changed?.Invoke(); changed(current); });
            var right = ArrowButton(0, () => { current = (current + 1) % values.Count; Show(); Ui.Changed?.Invoke(); changed(current); });
            Ui.SetEnabled(left, values.Count > 1);
            Ui.SetEnabled(right, values.Count > 1);
            row.Add(left);
            row.Add(label);
            row.Add(right);
            Show();
            return row;
        }

        /// <summary>Кнопка со стрелкой-шевроном (level 2 — влево, 0 — вправо).</summary>
        static UnityEngine.UIElements.Button ArrowButton(int level, Action onClick)
        {
            var button = MenuSkin.Button("", onClick, ButtonKind.Secondary, 14f);
            button.style.width = 40f;
            button.style.alignItems = Align.Center;
            button.style.justifyContent = Justify.Center;
            Ui.Padding(button, 0f, 0f);
            button.Add(new MenuIcon(MenuIcon.Glyph.Chevron, 18f, Theme.Text) { Level = level });
            return button;
        }

        void RecordSettings(bool external = false)
        {
            int quality = QualitySettings.GetQualityLevel();
            var step = (JsonUtility.ToJson(_display), _setup.sound, quality);
            bool changed = !_history.Matches(step);
            if (external && changed && _changes != null)
                _review = new SettingsReview(_display, _setup.sound, quality);
            _history.Record(step, external);
            CancelBatch();
            if (changed || _changes == null) _changes = _review.Compare(_display, _setup.sound, quality);
            Ui.Show(_reviewShortcut, _changes.Count > 0 && _category != Category.Review);
            _reviewShortcut.text = ReviewText("title") + " · " + _changes.Count;
            foreach (var pair in _counts)
            {
                int count = pair.Key == Category.Review ? _changes.Count : _changes.Count(c => c.Group == pair.Key);
                pair.Value.text = count.ToString();
                Ui.Show(pair.Value, count > 0);
                _items[pair.Key].item.tooltip = count > 0 ? string.Format(ReviewText("count"), count) : "";
            }
            if (_category != Category.Review && !external && _targets.Count > 0) MarkChanges();
            Ui.SetEnabled(_undo, _history.CanUndo);
            Ui.SetEnabled(_redo, _history.CanRedo);
            _resetArmed = false;
            _reset.text = LocalizationService.Get("menu.settings.reset");
        }

        void Restore(bool redo)
        {
            if (!_history.Move(redo)) return;
            var step = _history.Current;
            var offset = _content.scrollOffset;
            JsonUtility.FromJsonOverwrite(step.json, _display);
            ApplyRestored((step.sound, step.quality));
            // Move already selected this history entry, but the cached diff is for its neighbor.
            _changes = null;
            Rebuild();
            UpdatePreview(LocalizationService.Get(redo ? "menu.settings.redone" : "menu.settings.undone"));
            var focus = redo ? _redo : _undo;
            if (!focus.enabledSelf) focus = redo ? _undo : _redo;
            if (focus.enabledSelf) focus.Focus();
            RestoreOffset(_category, offset);
        }

        void ApplyRestored((bool sound, int quality) step)
        {
            if (_display.quality < 0 && step.quality != QualitySettings.GetQualityLevel() &&
                step.quality >= 0 && step.quality < QualitySettings.names.Length)
                QualitySettings.SetQualityLevel(step.quality, true);
            if (_setup.sound != step.sound)
            {
                _setup.sound = step.sound;
                if (_app != null) _app.Sound.Enabled = step.sound;
                _setup.Save();
            }
            _display.Save();
            _display.Apply();
            _app?.Music?.Sync(MusicSoundscape.ShouldPlay(_display.musicEnabled, _setup.sound,
                _display.musicVolume), _display.musicVolume);
            _backgroundChanged?.Invoke();
        }

        int _scrollRevision;
        void RestoreOffset(Category category, Vector2 position)
        {
            int revision = ++_scrollRevision;
            _content.schedule.Execute(() =>
            {
                if (revision == _scrollRevision && _category == category) _content.scrollOffset = position;
            });
        }

        void Save()
        {
            _display.Save();
            _display.Apply();
            RecordSettings();
            RefreshPresets();
        }

        Vector2Int SelectedViewport() => _display.width > 0 && _display.height > 0
            ? new Vector2Int(_display.width, _display.height)
            : new Vector2Int(Screen.width, Screen.height);

        void UpdatePreview(string note)
        {
            if (_autoPreview) _preview.SetViewport(SelectedViewport());
            _preview.Tilted = _display.tiltedBoard;
            _preview.Minimap = _display.showMinimap;
            _preview.ReducedMotion = _display.reducedMotion;
            _preview.Palette = _display.menuPalette;
            _preview.Light = _display.menuLight;
            _preview.UiScale = _display.uiScale;
            _preview.MinimapScale = _display.minimapScale;
            _preview.MapTooltipScale = _display.mapTooltipScale;
            _preview.Quality = _display.quality;
            _preview.Refresh();
            if (note != null) _compactNote.text = _previewNote.text = note;
        }

        /// <summary>Сброс в два нажатия: всё, кроме прогресса и профилей, — к заводским значениям.</summary>
        void ResetAll()
        {
            CancelBatch();
            if (!_resetArmed)
            {
                _resetArmed = true;
                _reset.text = LocalizationService.Get("menu.settings.reset_confirm");
                return;
            }
            _display.CopyFrom(DisplaySettings.Defaults());
            _setup.sound = true;
            if (_app != null) _app.Sound.Enabled = true;
            _setup.Save();
            Save();
            _app?.Music?.Sync(false, _display.musicVolume);
            _backgroundChanged?.Invoke();
            Rebuild();
            UpdatePreview(LocalizationService.Get("menu.settings.detail.108"));
        }
    }
}
