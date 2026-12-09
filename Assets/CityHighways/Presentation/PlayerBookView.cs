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
            profile != null && profile.playerBookVersion < Version;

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

        public static VisualElement Build(int index, Action<int> navigate, Action dismiss, Action<GameMode> start)
        {
            index = ClampPage(index);
            var pageText = PageText(index);
            var card = Ui.Card(22f);
            card.name = "player-book";
            card.style.width = 740f;
            card.style.maxWidth = Length.Percent(92f);
            card.style.maxHeight = Length.Percent(90f);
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
            var rule = Ui.Box();
            rule.style.height = 1f;
            rule.style.marginTop = 10f;
            rule.style.backgroundColor = Theme.Gold;
            card.Add(rule);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.name = "player-book-scroll";
            scroll.style.flexShrink = 1f;
            scroll.style.minHeight = 0f;
            scroll.style.marginTop = 16f;
            scroll.style.marginBottom = 12f;
            var body = Ui.Column();
            body.style.paddingLeft = 8f;
            body.style.paddingRight = 8f;
            var icon = new MenuIcon(index == 1 ? MenuIcon.Glyph.Trophy :
                index == 2 ? MenuIcon.Glyph.Skyline : index == 3 ? MenuIcon.Glyph.Road :
                index == 4 ? MenuIcon.Glyph.Cap : MenuIcon.Glyph.Document, 54f, Theme.Gold);
            icon.style.alignSelf = Align.Center;
            body.Add(icon);
            var title = Ui.Text(pageText.title, 25f, Theme.Gold, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            title.style.marginTop = 12f;
            body.Add(title);
            var text = Ui.Text(pageText.body, 16f, Theme.Text);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.marginTop = 10f;
            text.style.marginBottom = 14f;
            body.Add(text);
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
            var markers = Ui.Row();
            markers.style.justifyContent = Justify.Center;
            markers.style.marginTop = 10f;
            markers.pickingMode = PickingMode.Ignore;
            for (int i = 0; i < PageCount; i++)
            {
                var dot = Ui.Box();
                dot.style.width = i == index ? 18f : 7f;
                dot.style.height = 7f;
                dot.style.marginLeft = 4f;
                dot.style.marginRight = 4f;
                dot.style.backgroundColor = i == index ? Theme.Gold : Theme.Line;
                Ui.Radius(dot, 4f);
                markers.Add(dot);
            }
            card.Add(markers);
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

    /// <summary>Actual menu overlay, shared with the lifecycle smoke tests.</summary>
    public sealed class PlayerBookModal
    {
        readonly VisualElement _root;
        readonly List<VisualElement> _disabled = new List<VisualElement>();
        readonly Action _dismiss;
        readonly Action<GameMode> _start;
        public VisualElement Overlay { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public bool IsOpen => Overlay != null;

        public PlayerBookModal(VisualElement root, Action dismiss, Action<GameMode> start)
        {
            _root = root;
            _dismiss = dismiss;
            _start = start;
        }

        public bool TryOpenFirstRun(PlayerProfile profile)
        {
            if (IsOpen || !PlayerBookView.NeedsIntroduction(profile)) return false;
            Open(profile);
            return true;
        }

        public void Open(PlayerProfile profile)
        {
            if (IsOpen || profile == null) return;
            Profile = profile;
            Overlay = new VisualElement { name = "player-book-overlay", pickingMode = PickingMode.Position };
            Ui.Fill(Overlay);
            Overlay.style.backgroundColor = Theme.Shade;
            Overlay.style.alignItems = Align.Center;
            Overlay.style.justifyContent = Justify.Center;
            _disabled.Clear();
            foreach (var child in _root.Children())
                if (child.enabledSelf)
                {
                    child.SetEnabled(false);
                    _disabled.Add(child);
                }
            _root.Add(Overlay);
            ShowPage(0);
        }

        void ShowPage(int page)
        {
            if (!IsOpen) return;
            var overlay = Overlay;
            overlay.Clear();
            overlay.Add(PlayerBookView.Build(page, ShowPage, _dismiss, _start));
            overlay.schedule.Execute(() =>
            {
                if (Overlay != overlay) return;
                // Prefer progressing through the book, then selecting a lesson, instead of focusing Skip.
                string target = page < PlayerBookView.PageCount - 1
                    ? "gamepad-player-book-next" : "gamepad-player-book-start-classic";
                if (!UiGamepadFocus.RestoreNamedFocus(overlay, target))
                    UiGamepadFocus.FocusFirst(overlay);
            });
        }

        public void Close()
        {
            if (!IsOpen) return;
            Overlay.RemoveFromHierarchy();
            Overlay = null;
            Profile = null;
            foreach (var child in _disabled) child.SetEnabled(true);
            _disabled.Clear();
        }
    }

    public sealed partial class MainMenuView
    {
        PlayerBookModal _playerBook;
        VisualElement _playerBookOverlay => _playerBook?.Overlay;

        PlayerBookModal BookModal => _playerBook ?? (_playerBook =
            new PlayerBookModal(Root, () => ClosePlayerBook(true), StartPlayerBookTraining));

        void MaybeShowPlayerBook()
        {
            if (_page != Page.Home || _overlay == null || _playerBookOverlay != null ||
                _overlay.style.display.value != DisplayStyle.None) return;
            BookModal.TryOpenFirstRun(Profiles.Active);
        }

        void ShowPlayerBook(int page)
        {
            // Manual opening always starts at the welcome page.
            BookModal.Open(Profiles.Active);
        }

        void ClosePlayerBook(bool acknowledge)
        {
            if (_playerBookOverlay == null) return;
            if (acknowledge && ReferenceEquals(_playerBook.Profile, Profiles.Active))
                PlayerBookView.TryAcknowledge(_playerBook.Profile, Profiles.TrySaveLocal);
            _playerBook.Close();
            if (_gamepadActive) UiGamepadFocus.FocusFirst(Root);
        }

        void StartPlayerBookTraining(GameMode mode)
        {
            if (_playerBookOverlay == null) return;
            if (!ReferenceEquals(_playerBook.Profile, Profiles.Active))
            {
                ClosePlayerBook(false);
                MaybeShowPlayerBook();
                return;
            }
            ClosePlayerBook(true);
            _app.StartTraining(mode);
        }
    }
}
