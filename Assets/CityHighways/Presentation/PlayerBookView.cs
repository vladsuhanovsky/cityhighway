using System;
using System.Collections.Generic;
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
        {
            index = ClampPage(index);
            var pageText = PageText(index);
            var card = Ui.Card(22f);
            card.name = "player-book";
            card.style.width = 1120f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.height = Length.Percent(88f);
            card.style.maxHeight = Length.Percent(94f);
            card.style.backgroundColor = Theme.Panel;
            Ui.Border(card, 2f, Theme.Gold);
            card.style.borderLeftWidth = 8f;
            Ui.Radius(card, 12f);

            var header = Ui.Row();
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.Add(Ui.Text(LocalizationService.Get("menu.player_book.heading"), 15f, Theme.Gold, true));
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
                var tab = Ui.Button(caption, () => { if (chapter != index) navigate(chapter); },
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
            if (index >= 1 && index <= 3)
                body.Add(BookLessonView.Build(index == 1 ? GameMode.Classic : index == 2 ? GameMode.Coop : GameMode.Magnate));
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
            var back = Ui.Button(LocalizationService.Get("menu.player_book.back"), () => navigate(index - 1), ButtonKind.Secondary, 14f);
            back.name = "gamepad-player-book-back";
            back.SetEnabled(index > 0);
            footer.Add(back);
            var skip = Ui.Button(index == PageCount - 1 ? LocalizationService.Get("menu.player_book.close") : LocalizationService.Get("menu.player_book.later"), dismiss, ButtonKind.Ghost, 14f);
            skip.name = "gamepad-player-book-close";
            footer.Add(skip);
            var next = Ui.Button(LocalizationService.Get("menu.player_book.next"), () => navigate(index + 1), ButtonKind.Primary, 14f);
            next.name = "gamepad-player-book-next";
            Ui.Show(next, index < PageCount - 1);
            footer.Add(next);
            card.Add(footer);
            return card;
        }

        static void AddTraining(VisualElement body, GameMode mode, string key, string caption, Action<GameMode> start)
        {
            var button = Ui.Button(caption, () => start(mode), ButtonKind.Primary, 15f);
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
            CurrentPage = 0;
            ShowPage(page);
        }

        void ShowPage(int page)
        {
            if (!IsOpen) return;
            bool backwards = page < CurrentPage;
            CurrentPage = PlayerBookView.ClampPage(page);
            var overlay = Screen;
            overlay.Clear();
            var card = PlayerBookView.Build(CurrentPage, ShowPage, _dismiss, _start);
            overlay.Add(card);
            overlay.schedule.Execute(() =>
            {
                if (Screen != overlay || card.parent != overlay) return;
                // Prefer progressing through the book, then selecting a lesson, instead of focusing Skip.
                string target = backwards && CurrentPage > 0 ? "gamepad-player-book-back"
                    : CurrentPage < PlayerBookView.PageCount - 1
                    ? "gamepad-player-book-next" : "gamepad-player-book-start-classic";
                if (!UiGamepadFocus.RestoreNamedFocus(overlay, target))
                    UiGamepadFocus.FocusFirst(overlay);
            });
        }

        public void Close()
        {
            if (!IsOpen) return;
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
