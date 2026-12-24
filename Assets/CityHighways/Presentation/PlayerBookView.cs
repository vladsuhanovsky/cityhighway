using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Versioned, local first-run acknowledgement; reading is not training completion.</summary>
    public static class PlayerBookView
    {
        public const int Version = 1;
        public const int PageCount = 5;

        public static bool NeedsIntroduction(PlayerProfile profile) =>
            profile != null && profile.playerBookVersion < Version && !profile.coopTrainingCompleted;

        public static bool NeedsFirstRun(PlayerProfile profile, bool legacyTrainingDone) =>
            !legacyTrainingDone && NeedsIntroduction(profile);

        public static void Acknowledge(PlayerProfile profile)
        {
            if (NeedsIntroduction(profile)) profile.playerBookVersion = Version;
        }

        public static bool TryAcknowledge(PlayerProfile profile, Func<bool> persist)
        {
            if (profile == null) return false;
            if (!NeedsIntroduction(profile)) return true;
            int previous = profile.playerBookVersion;
            Acknowledge(profile);
            bool saved = false;
            try { saved = persist != null && persist(); }
            finally { if (!saved) profile.playerBookVersion = previous; }
            return saved;
        }

        public static int ClampPage(int index) => Mathf.Clamp(index, 0, PageCount - 1);

        // Keep every translation reference explicit so the catalog audit can verify all pages.
        static (string title, string body) PageText(int index)
        {
            switch (index)
            {
                case 0: return (LocalizationService.Get("menu.player_book.welcome.title"), LocalizationService.Get("menu.player_book.welcome.body"));
                case 1: return (LocalizationService.Get("menu.player_book.classic.title"), LocalizationService.Get("menu.player_book.classic.body"));
                case 2: return (LocalizationService.Get("menu.player_book.coop.title"), LocalizationService.Get("menu.player_book.coop.body"));
                case 3: return (LocalizationService.Get("menu.player_book.magnate.title"), LocalizationService.Get("menu.player_book.magnate.body"));
                default: return (LocalizationService.Get("menu.player_book.training.title"), LocalizationService.Get("menu.player_book.training.body"));
            }
        }

        internal static int LessonPage(GameMode mode) =>
            mode == GameMode.Classic ? 1 : mode == GameMode.Coop ? 2 : 3;

        internal static GameMode? ChapterMode(int page)
        {
            switch (page)
            {
                case 1: return GameMode.Classic;
                case 2: return GameMode.Coop;
                case 3: return GameMode.Magnate;
                default: return null;
            }
        }

        static string ChapterLabel(int page)
        {
            switch (page)
            {
                case 0: return LocalizationService.Get("menu.player_book.intro");
                case 1: return LocalizationService.Get("menu.new_game.mode_competitive");
                case 2: return LocalizationService.Get("menu.new_game.mode_coop");
                case 3: return LocalizationService.Get("menu.new_game.mode_magnate");
                default: return LocalizationService.Get("menu.player_book.practice");
            }
        }

        public static VisualElement Build(int index, Action<int> navigate, Action dismiss, Action<GameMode> start)
            => Build(index, navigate, dismiss, start, null);

        internal static VisualElement Build(int index, Action<int> navigate, Action dismiss, Action<GameMode> start,
            Action<GameMode> openRules)
        {
            index = ClampPage(index);
            var pageText = PageText(index);
            var card = MenuSkin.Card(18f);
            card.name = "player-book";
            card.style.width = 1120f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.height = Length.Percent(88f);
            card.style.maxHeight = Length.Percent(94f);
            card.style.backgroundColor = MenuSkin.Surface;
            Ui.Border(card, 2f, Theme.Gold);
            card.style.borderLeftWidth = 8f;
            Ui.Radius(card, 3f);

            var header = Ui.Row();
            header.style.flexShrink = 0f;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.Add(Ui.Text(LocalizationService.Get("menu.player_book.heading"), 15f, Theme.Gold, true));
            var mode = ChapterMode(index);
            if (mode.HasValue && openRules != null)
            {
                var rules = MenuSkin.Button(LocalizationService.Get("menu.tutorial.025"),
                    () => openRules(mode.Value), ButtonKind.Secondary, 14f);
                rules.name = "gamepad-player-book-rules";
                rules.tooltip = ModeTabs.Title(mode.Value);
                header.Add(rules);
            }
            header.Add(Ui.Text($"{index + 1} / {PageCount}", 13f, Theme.TextDim));
            card.Add(header);
            var chapters = Ui.Row();
            chapters.name = "player-book-chapters";
            chapters.style.flexShrink = 0;
            chapters.style.marginTop = 10;
            chapters.style.flexWrap = Wrap.Wrap;
            for (int i = 0; i < PageCount; i++)
            {
                int chapter = i;
                bool active = chapter == index;
                string caption = $"{chapter + 1}  {ChapterLabel(chapter)}";
                var tab = MenuSkin.Button(caption, () => { if (chapter != index) navigate(chapter); },
                    active ? ButtonKind.Primary : ButtonKind.Secondary, 14f);
                tab.name = "player-book-chapter-" + chapter;
                tab.tooltip = PageText(chapter).title;
                tab.style.flexGrow = 1;
                tab.style.flexBasis = 154f;
                tab.style.marginRight = 4;
                tab.style.marginBottom = 4;
                Ui.Padding(tab, 4, 6);
                if (active)
                {
                    tab.style.borderBottomColor = Theme.Gold;
                    tab.style.borderBottomWidth = 3;
                }
                chapters.Add(tab);
            }
            card.Add(chapters);
            var rule = Ui.Box();
            rule.style.height = 1f;
            rule.style.marginTop = 10f;
            rule.style.backgroundColor = Theme.Gold;
            card.Add(rule);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.name = "player-book-scroll";
            scroll.style.flexGrow = 1f;
            scroll.style.flexShrink = 1f;
            Ui.StyleScroller(scroll);
            scroll.style.minHeight = 0f;
            scroll.style.marginTop = 16f;
            scroll.style.marginBottom = 12f;
            Button footerJump = null;
            var body = Ui.Column();
            body.style.paddingLeft = 8f;
            body.style.paddingRight = 8f;
            var icon = new MenuIcon(index == 1 ? MenuIcon.Glyph.Trophy :
                index == 2 ? MenuIcon.Glyph.Skyline : index == 3 ? MenuIcon.Glyph.Road :
                index == 4 ? MenuIcon.Glyph.Cap : MenuIcon.Glyph.Document, index >= 1 && index <= 3 ? 38f : 54f, Theme.Gold);
            icon.style.alignSelf = Align.Center;
            body.Add(icon);
            var title = Ui.Text(pageText.title, 32f, Theme.Gold, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginTop = 12f;
            body.Add(title);
            var text = Ui.Text(pageText.body, 19f, Theme.Text);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.marginTop = 10f;
            text.style.marginBottom = 14f;
            body.Add(text);
            if (mode.HasValue)
            {
                var lesson = BookLessonView.Build(mode.Value);
                var jump = MenuSkin.Button(LocalizationService.Get("menu.player_book.example"), () =>
                {
                    if (!scroll.Contains(lesson) || scroll.panel == null) return;
                    scroll.ScrollTo(lesson);
                    UiGamepadFocus.FocusFirst(lesson);
                }, ButtonKind.Secondary, 14);
                jump.name = "gamepad-book-jump-example";
                jump.style.marginRight = 5;
                footerJump = jump;
                body.Add(lesson);
            }
            if (index == PageCount - 1)
            {
                AddTraining(body, GameMode.Classic, "classic", LocalizationService.Get("menu.player_book.start_classic"), start);
                AddTraining(body, GameMode.Coop, "coop", LocalizationService.Get("menu.player_book.start_coop"), start);
                AddTraining(body, GameMode.Magnate, "magnate", LocalizationService.Get("menu.player_book.start_magnate"), start);
            }
            scroll.Add(body);
            card.Add(scroll);

            var footer = Ui.Row();
            footer.style.flexWrap = Wrap.Wrap;
            footer.style.justifyContent = Justify.SpaceBetween;
            footer.style.flexShrink = 0f;
            var back = MenuSkin.Button(LocalizationService.Get("menu.player_book.back"), () => navigate(index - 1), ButtonKind.Secondary, 14f);
            back.name = "gamepad-player-book-back";
            back.SetEnabled(index > 0);
            footer.Add(back);
            if (footerJump != null) footer.Add(footerJump);
            var skip = MenuSkin.Button(index == PageCount - 1 ? LocalizationService.Get("menu.player_book.close") : LocalizationService.Get("menu.player_book.later"), dismiss, ButtonKind.Ghost, 14f);
            skip.name = "gamepad-player-book-close";
            footer.Add(skip);
            var next = MenuSkin.Button(LocalizationService.Get("menu.player_book.next"), () => navigate(index + 1), ButtonKind.Primary, 14f);
            next.name = "gamepad-player-book-next";
            Ui.Show(next, index < PageCount - 1);
            footer.Add(next);
            card.Add(footer);
            return card;
        }

        static void AddTraining(VisualElement body, GameMode mode, string key, string caption, Action<GameMode> start)
        {
            var button = MenuSkin.Button(caption, () => start(mode), ButtonKind.Primary, 15f);
            button.name = "gamepad-player-book-start-" + key;
            button.style.marginTop = 6f;
            body.Add(button);
        }
    }

    /// <summary>Defer only within this app instance. Persist only an explicit finish.</summary>
    public sealed class PlayerBookSession
    {
        PlayerProfile _deferred;

        public bool ShouldOffer(PlayerProfile profile, bool legacyDone) =>
            !ReferenceEquals(profile, _deferred) && PlayerBookView.NeedsFirstRun(profile, legacyDone);

        public void Dismiss(PlayerProfile opened, PlayerProfile active, int page, Func<bool> persist)
        {
            if (opened == null || !ReferenceEquals(opened, active)) return;
            _deferred = opened;
            if (page == PlayerBookView.PageCount - 1)
                PlayerBookView.TryAcknowledge(opened, persist);
        }
    }

    /// <summary>Lazy full-screen onboarding page. No main-menu artwork or controls remain visible.</summary>
    public sealed class PlayerBookPage
    {
        readonly VisualElement _root;
        readonly List<(VisualElement element, StyleEnum<DisplayStyle> display, bool enabled)> _previous =
            new List<(VisualElement, StyleEnum<DisplayStyle>, bool)>();
        readonly Action _dismiss;
        readonly Action<GameMode> _start;
        public VisualElement Screen { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public int CurrentPage { get; private set; }
        public bool IsOpen => Screen != null;
        readonly Vector2[] _positions = new Vector2[PlayerBookView.PageCount];
        RulesView _reference;
        VisualElement _chapter;
        Vector2 _beforeRules;

        public PlayerBookPage(VisualElement root, Action dismiss, Action<GameMode> start)
        {
            _root = root;
            _dismiss = dismiss;
            _start = start;
        }

        public bool TryOpenFirstRun(PlayerProfile profile, bool legacyTrainingDone = false)
        {
            if (IsOpen || !PlayerBookView.NeedsFirstRun(profile, legacyTrainingDone)) return false;
            Open(profile);
            return true;
        }

        public void Open(PlayerProfile profile, int page = 0)
        {
            if (IsOpen || profile == null) return;
            Profile = profile;
            Screen = new VisualElement { name = "player-book-page", pickingMode = PickingMode.Position };
            Ui.Fill(Screen);
            Screen.style.backgroundColor = Theme.Background;
            Screen.style.alignItems = Align.Center;
            Screen.style.justifyContent = Justify.Center;
            _previous.Clear();
            foreach (var child in _root.Children())
            {
                _previous.Add((child, child.style.display, child.enabledSelf));
                child.SetEnabled(false);
                Ui.Show(child, false);
            }
            _root.Add(Screen);
            Array.Clear(_positions, 0, _positions.Length);
            Screen.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (_reference != null || evt.altKey || evt.ctrlKey || evt.shiftKey || evt.commandKey) return;
                int step = evt.keyCode == KeyCode.PageDown ? 1 : evt.keyCode == KeyCode.PageUp ? -1 : 0;
                if (step == 0) return;
                evt.StopPropagation();
                int next = PlayerBookView.ClampPage(CurrentPage + step);
                if (next != CurrentPage) ShowPage(next);
            }, TrickleDown.TrickleDown);
            CurrentPage = 0;
            ShowPage(page);
        }

        void ShowPage(int page)
        {
            if (!IsOpen || _reference != null) return;
            if (_chapter != null) _positions[CurrentPage] = _chapter.Q<ScrollView>("player-book-scroll").scrollOffset;
            bool backwards = page < CurrentPage;
            CurrentPage = PlayerBookView.ClampPage(page);
            var overlay = Screen;
            overlay.Clear();
            VisualElement card = null;
            bool Current() => Screen == overlay && card == _chapter && _reference == null;
            card = PlayerBookView.Build(CurrentPage,
                target => { if (Current()) ShowPage(target); },
                () => { if (Current()) _dismiss(); },
                mode => { if (Current()) _start(mode); },
                mode => { if (Current()) OpenReference(mode); });
            _chapter = card;
            overlay.Add(card);
            overlay.schedule.Execute(() =>
            {
                if (!Current() || card.parent != overlay) return;
                var reader = card.Q<ScrollView>("player-book-scroll");
                reader.scrollOffset = _positions[CurrentPage];
                // Prefer progressing through the book, then selecting a lesson, instead of focusing Skip.
                string target = backwards && CurrentPage > 0 ? "gamepad-player-book-back"
                    : CurrentPage < PlayerBookView.PageCount - 1
                    ? "gamepad-player-book-next" : "gamepad-player-book-start-classic";
                if (!UiGamepadFocus.RestoreNamedFocus(overlay, target))
                    UiGamepadFocus.FocusFirst(overlay);
            });
        }

        void OpenReference(GameMode mode)
        {
            if (!IsOpen || _reference != null || mode != PlayerBookView.ChapterMode(CurrentPage)) return;
            var chapter = _chapter;
            _beforeRules = chapter.Q<ScrollView>("player-book-scroll").scrollOffset;
            RulesView opened = null;
            opened = new RulesView(new GameConfig(), () =>
            {
                if (_reference == opened) ReturnToChapter();
            }, mode);
            _reference = opened;
            // Keep the live lesson attached so a trip to the glossary preserves its state.
            Ui.Show(chapter, false);
            chapter.SetEnabled(false);
            var reader = opened.Root;
            reader.style.width = 1120f;
            reader.style.maxWidth = Length.Percent(94);
            reader.style.height = Length.Percent(88);
            Screen.Add(reader);
            reader.schedule.Execute(() => { if (_reference == opened) UiGamepadFocus.FocusFirst(reader); });
        }

        public bool BackFromReference()
        {
            if (_reference == null) return false;
            if (!_reference.BackWithinReader()) ReturnToChapter();
            return true;
        }

        void ReturnToChapter()
        {
            _reference.Root.RemoveFromHierarchy();
            _reference = null;
            var chapter = _chapter;
            chapter.SetEnabled(true);
            Ui.Show(chapter, true);
            chapter.schedule.Execute(() =>
            {
                if (_chapter != chapter || _reference != null) return;
                chapter.Q<ScrollView>("player-book-scroll").scrollOffset = _beforeRules;
                chapter.Q<Button>("gamepad-player-book-rules")?.Focus();
            });
        }

        public void Close()
        {
            if (!IsOpen) return;
            _reference = null;
            _chapter = null;
            Screen.RemoveFromHierarchy();
            Screen = null;
            Profile = null;
            foreach (var item in _previous)
            {
                item.element.style.display = item.display;
                item.element.SetEnabled(item.enabled);
            }
            _previous.Clear();
        }
    }

    public sealed partial class MainMenuView
    {
        PlayerBookPage _playerBook;
        Page _bookReturn;
        VisualElement _bookOrigin;
        VisualElement _playerBookScreen => _playerBook?.Screen;

        PlayerBookPage BookPage => _playerBook ?? (_playerBook =
            new PlayerBookPage(Root, () => ClosePlayerBook(true), StartPlayerBookTraining));

        void MaybeShowPlayerBook()
        {
            if (_page != Page.Home || _overlay == null || _playerBookScreen != null ||
                _overlay.style.display.value != DisplayStyle.None) return;
            // Legacy Classic/Magnate completion was stored at device level; honor it for returning players.
            if (!_app.BookSession.ShouldOffer(Profiles.Active, TutorialCoach.IsDone || MagnateTutorialDone)) return;
            _bookReturn = _page;
            if (BookPage.TryOpenFirstRun(Profiles.Active))
            {
                _page = Page.Book;
            }
        }

        void ShowPlayerBook(int page)
        {
            // The tutorial can open a specific lesson. Settings opens the introduction.
            if (_playerBookScreen != null) return;
            _bookReturn = _page;
            _bookOrigin = Root.panel?.focusController?.focusedElement as VisualElement;
            BookPage.Open(Profiles.Active, page);
            if (BookPage.IsOpen) _page = Page.Book;
        }

        void ClosePlayerBook(bool acknowledge)
        {
            if (_playerBookScreen == null) return;
            if (acknowledge)
                _app.BookSession.Dismiss(_playerBook.Profile, Profiles.Active, _playerBook.CurrentPage, Profiles.TrySaveLocal);
            _playerBook.Close();
            _page = _bookReturn;
            var origin = _bookOrigin;
            _bookOrigin = null;
            if (acknowledge && (_gamepadActive || _keyboardNavigation))
            {
                Page destination = _page;
                Root.schedule.Execute(() =>
                {
                    if (_page != destination || _playerBookScreen != null || _homeDialogOpen || _bellOpen || _settingsPopupOpen) return;
                    if (UiGamepadFocus.IsEligible(origin, Root))
                    {
                        origin.Focus();
                        origin.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(origin);
                    }
                    else UiGamepadFocus.EnsureFocus(Root);
                });
            }
        }

        void StartPlayerBookTraining(GameMode mode)
        {
            if (_playerBookScreen == null) return;
            if (!ReferenceEquals(_playerBook.Profile, Profiles.Active))
            {
                ClosePlayerBook(false);
                return;
            }
            ClosePlayerBook(true);
            _app.StartTraining(mode);
        }
    }
}
