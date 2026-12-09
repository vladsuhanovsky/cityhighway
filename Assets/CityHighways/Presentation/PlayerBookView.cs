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
            card.style.width = 680f;
            card.style.maxWidth = Length.Percent(92f);
            card.style.maxHeight = Length.Percent(90f);
            card.style.backgroundColor = Theme.Panel;
            Ui.Border(card, 2f, Theme.Gold);
            Ui.Radius(card, 12f);

            var header = Ui.Row();
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.Add(Ui.Text(LocalizationService.Get("menu.player_book.heading"), 15f, Theme.Gold, true));
            header.Add(Ui.Text($"{index + 1} / {PageCount}", 13f, Theme.TextDim));
            card.Add(header);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1f;
            scroll.style.marginTop = 16f;
            scroll.style.marginBottom = 12f;
            var body = Ui.Column();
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

    public sealed partial class MainMenuView
    {
        VisualElement _playerBookOverlay;
        PlayerProfile _playerBookProfile;
        readonly List<VisualElement> _playerBookDisabled = new List<VisualElement>();

        void MaybeShowPlayerBook()
        {
            if (_page != Page.Home || _overlay == null || _playerBookOverlay != null ||
                _overlay.style.display.value != DisplayStyle.None ||
                !PlayerBookView.NeedsIntroduction(Profiles.Active)) return;
            ShowPlayerBook(0);
        }

        void ShowPlayerBook(int page)
        {
            if (_playerBookOverlay == null)
            {
                _playerBookProfile = Profiles.Active;
                _playerBookOverlay = new VisualElement { name = "player-book-overlay", pickingMode = PickingMode.Position };
                Ui.Fill(_playerBookOverlay);
                _playerBookOverlay.style.backgroundColor = Theme.Shade;
                _playerBookOverlay.style.alignItems = Align.Center;
                _playerBookOverlay.style.justifyContent = Justify.Center;
                // Disable underlying navigation, not just pointer hits. Restore only elements we changed.
                _playerBookDisabled.Clear();
                foreach (var child in Root.Children())
                    if (child.enabledSelf)
                    {
                        child.SetEnabled(false);
                        _playerBookDisabled.Add(child);
                    }
                Root.Add(_playerBookOverlay);
            }
            _playerBookOverlay.Clear();
            _playerBookOverlay.Add(PlayerBookView.Build(page, ShowPlayerBook, () => ClosePlayerBook(true), StartPlayerBookTraining));
            var overlay = _playerBookOverlay;
            overlay.schedule.Execute(() =>
            {
                if (_playerBookOverlay == overlay) UiGamepadFocus.FocusFirst(overlay);
            });
        }

        void ClosePlayerBook(bool acknowledge)
        {
            if (_playerBookOverlay == null) return;
            if (acknowledge && PlayerBookView.NeedsIntroduction(_playerBookProfile))
            {
                PlayerBookView.Acknowledge(_playerBookProfile);
                // Do not sync onboarding to cloud or mutate achievements. A disk failure is logged by Profiles.
                Profiles.TrySaveLocal();
            }
            _playerBookOverlay.RemoveFromHierarchy();
            _playerBookOverlay = null;
            _playerBookProfile = null;
            foreach (var child in _playerBookDisabled) child.SetEnabled(true);
            _playerBookDisabled.Clear();
            if (_gamepadActive) UiGamepadFocus.FocusFirst(Root);
        }

        void StartPlayerBookTraining(GameMode mode)
        {
            if (_playerBookOverlay == null) return;
            if (!ReferenceEquals(_playerBookProfile, Profiles.Active))
            {
                ClosePlayerBook(false);
                MaybeShowPlayerBook();
                return;
            }
            ClosePlayerBook(true);
            switch (mode)
            {
                case GameMode.Classic: _app.StartTutorial(); break;
                case GameMode.Coop: StartCoopPractice(); break;
                case GameMode.Magnate:
                    _app.StartGame(GameSetup.CreateMagnatePractice(GameSetup.Load(), Profiles.Active?.name));
                    break;
            }
        }
    }
}
