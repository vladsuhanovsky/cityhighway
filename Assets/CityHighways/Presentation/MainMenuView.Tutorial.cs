using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Страница «Обучение»: три режима — три карточки.
    /// - Логистический магнат: учебная карта (маленький город), вы и бот на лёгкой сложности, наставник ведёт по первому раунду.
    /// - Соревнование: прежнее обучение с наставником на учебной карте (TutorialCoach).
    /// - Кооператив: знакомство из пяти шагов (окно поверх меню), затем тренировочная партия с двумя ботами-союзниками.
    /// У каждой карточки — отметка «пройдено» и кнопка «Правила режима», открывающая правила на нужной вкладке.
    /// </summary>
    public sealed partial class MainMenuView
    {
        const string CoopBriefingKey = "CityHighways.CoopBriefing.v1";

        VisualElement _tutorialCards;
        Label _tutorialProgress;
        Button _nextLesson;
        int _coopStep;
        PlayerProfile _briefingProfile;

        internal static GameMode? NextLesson(bool magnate, bool classic, bool coop)
        {
            if (!magnate) return GameMode.Magnate;
            if (!classic) return GameMode.Classic;
            if (!coop) return GameMode.Coop;
            return null;
        }

        bool MagnateTutorialDone => ModeAccess.Open(Profiles.Active, GameMode.Magnate);
        bool ClassicTrainingDone => ModeAccess.Open(Profiles.Active, GameMode.Classic);
        bool CoopTrainingDone => ModeAccess.Open(Profiles.Active, GameMode.Coop);
        bool AnyTutorialDone => ClassicTrainingDone || MagnateTutorialDone || CoopTrainingDone;

        TutorialDeck _lessons;

        // The three full cards need 304 units each plus two gutters. Keep the same instances
        // across width changes so the active action can keep keyboard or controller focus.
        internal sealed class TutorialDeck
        {
            readonly VisualElement _cards;
            internal readonly VisualElement Tabs = Ui.Column();
            internal GameMode Selected { get; private set; } = GameMode.Magnate;
            internal bool Compact { get; private set; }
            bool _magnate, _classic, _coop;

            internal TutorialDeck(VisualElement cards)
            {
                _cards = cards;
                Tabs.name = "tutorial-mode-tabs";
                Tabs.style.flexShrink = 0;
                Ui.Show(Tabs, false);
                cards.RegisterCallback<GeometryChangedEvent>(evt => Resize(evt.newRect.width));
            }

            internal void Resize(float width)
            {
                if (!(width > 0) || Compact == (width < 304 * 3 + 14 * 2)) return;
                var focused = Tabs.panel?.focusController?.focusedElement as VisualElement;
                bool onTab = focused != null && Tabs.Contains(focused);
                Compact = !Compact;
                Layout();
                if (onTab && !Compact)
                {
                    var mode = Selected;
                    _cards.schedule.Execute(() =>
                    {
                        if (!Compact && mode == Selected) _cards.Q<Button>("tutorial-start-" + mode)?.Focus();
                    });
                }
                MenuViewport.RevealFocus(_cards);
            }

            internal void Update(bool magnate, bool classic, bool coop, bool reset)
            {
                _magnate = magnate;
                _classic = classic;
                _coop = coop;
                if (reset) Selected = NextLesson(magnate, classic, coop) ?? GameMode.Magnate;
                Layout();
            }

            internal void Select(GameMode mode)
            {
                if (Selected == mode) return;
                Selected = mode;
                if (Compact) Layout();
            }

            string Status(GameMode mode)
            {
                bool done = mode == GameMode.Magnate ? _magnate : mode == GameMode.Classic ? _classic : _coop;
                return LocalizationService.Get(done ? "menu.tutorial.020" : "menu.tutorial.021");
            }

            void Layout()
            {
                Tabs.Clear();
                Ui.Show(Tabs, Compact);
                if (Compact) Tabs.Add(ModeTabs.Build(Selected, Select, Status));
                foreach (var card in _cards.Children())
                {
                    if (!(card.userData is GameMode mode)) continue;
                    Ui.Show(card, !Compact || mode == Selected);
                    card.style.marginRight = Compact || mode == GameMode.Coop ? 0f : 14f;
                }
            }
        }

        VisualElement BuildTutorial()
        {
            var page = Ui.Column();
            var back = MenuSkin.Button(LocalizationService.Get("menu.rules.001"), () => ShowPage(Page.Home), ButtonKind.Ghost, 15f);
            var header = MenuSectionHeader.Build(back, Ui.Text(LocalizationService.Get("menu.tutorial.001"), 29f, Theme.Gold, true), MenuIcon.Glyph.Cap);
            _tutorialProgress = Ui.Text("", 17f, Theme.Text, true);
            _tutorialProgress.name = "tutorial-progress";
            header.Add(_tutorialProgress);
            page.Add(header);
            var content = AddMenuViewport(page, "tutorial-scroll");
            var guide = MenuSkin.Card(12);
            guide.style.marginBottom = 12;
            content.Add(guide);
            var intro = Ui.Text(LocalizationService.Get("menu.tutorial.002"), 15f, MenuSkin.Muted);
            intro.style.whiteSpace = WhiteSpace.Normal;
            intro.style.marginBottom = 16f;
            guide.Add(intro);
            var book = MenuSkin.Button(LocalizationService.Get("menu.player_book.open"), () => ShowPlayerBook(0), ButtonKind.Secondary, 15f);
            book.name = "gamepad-player-book-open";
            book.style.whiteSpace = WhiteSpace.Normal;
            book.style.marginBottom = 12f;
            var shortcuts = Ui.Row();
            shortcuts.style.flexWrap = Wrap.Wrap;
            book.style.flexGrow = 1;
            book.style.marginRight = 8;
            shortcuts.Add(book);
            _nextLesson = MenuSkin.Button("", null, ButtonKind.Primary, 15);
            _nextLesson.name = "gamepad-tutorial-next";
            _nextLesson.style.marginBottom = 12;
            _nextLesson.style.flexGrow = 1;
            _nextLesson.style.whiteSpace = WhiteSpace.Normal;
            _nextLesson.clicked += () =>
            {
                var mode = NextLesson(MagnateTutorialDone, ClassicTrainingDone, CoopTrainingDone);
                if (!mode.HasValue) return;
                _lessons.Select(mode.Value);
                var target = _tutorialCards.Q<Button>("tutorial-start-" + mode.Value);
                if (target == null) return;
                target.schedule.Execute(() =>
                {
                    if (_page != Page.Tutorial || _lessons.Selected != mode.Value || _homeDialogOpen || !content.Contains(target)) return;
                    target.Focus();
                    content.ScrollTo(target);
                });
            };
            shortcuts.Add(_nextLesson);
            guide.Add(shortcuts);
            _tutorialCards = Ui.Row();
            _tutorialCards.style.alignItems = Align.Stretch;
            _tutorialCards.style.flexWrap = Wrap.Wrap;
            _tutorialCards.style.flexShrink = 0f;
            _lessons = new TutorialDeck(_tutorialCards);
            content.Add(_lessons.Tabs);
            content.Add(_tutorialCards);
            RefreshTutorial();
            return page;
        }

        GameMode? _tutorialRulesMode;

        void RefreshTutorial()
        {
            if (_tutorialCards == null) return;
            _tutorialCards.Clear();
            bool magnate = MagnateTutorialDone, classic = ClassicTrainingDone, coop = CoopTrainingDone;
            int done = (magnate ? 1 : 0) + (classic ? 1 : 0) + (coop ? 1 : 0);
            _tutorialProgress.text = string.Format(LocalizationService.Get("menu.tutorial.progress"), done);
            _tutorialProgress.style.color = done == 3 ? GameColors.Success : Theme.Text;
            var next = NextLesson(magnate, classic, coop);
            Ui.Show(_nextLesson, next.HasValue);
            if (next.HasValue) _nextLesson.text = string.Format(LocalizationService.Get("menu.tutorial.next_lesson"), ModeTabs.Title(next.Value));
            bool reset = _briefingProfile != Profiles.Active;
            if (reset)
            {
                _briefingProfile = Profiles.Active;
                _coopStep = 0;
            }

            _tutorialCards.Add(TutorialCard(GameMode.Magnate, magnate,
                string.Format(LocalizationService.Get("menu.tutorial.dynamic.magnate"), GameSetup.TutorialMagnateRounds),
                new[] { LocalizationService.Get("menu.tutorial.003"), LocalizationService.Get("menu.tutorial.004"), LocalizationService.Get("menu.tutorial.005"), LocalizationService.Get("menu.tutorial.006") },
                LocalizationService.Get("menu.tutorial.007"), () => _app.StartTraining(GameMode.Magnate),
                LocalizationService.Language == "en" ? "Magnate 2.0 · interactive lesson" : "Магнат 2.0 · интерактивный урок", ShowMagnateEconomyLesson));

            _tutorialCards.Add(TutorialCard(GameMode.Classic, classic,
                LocalizationService.Get("menu.tutorial.008"),
                new[] { LocalizationService.Get("menu.tutorial.009"), LocalizationService.Get("menu.tutorial.010"), LocalizationService.Get("menu.tutorial.011"), LocalizationService.Get("menu.tutorial.012") },
                LocalizationService.Get("menu.tutorial.007"), _app.StartTutorial, null, null));

            _tutorialCards.Add(TutorialCard(GameMode.Coop, coop,
                LocalizationService.Get("menu.tutorial.013"),
                new[] { LocalizationService.Get("menu.tutorial.014"), LocalizationService.Get("menu.tutorial.015"), LocalizationService.Get("menu.tutorial.016"), LocalizationService.Get("menu.tutorial.017") },
                _coopStep == 0 ? LocalizationService.Get("menu.tutorial.018") :
                    string.Format(LocalizationService.Get("menu.tutorial.resume_step"), _coopStep + 1), OpenCoopBriefing,
                LocalizationService.Get("menu.tutorial.019"), StartCoopPractice));
            _lessons.Update(magnate, classic, coop, reset);
        }

        VisualElement TutorialCard(GameMode mode, bool done, string text, string[] learn, string primary, Action onPrimary, string secondary, Action onSecondary)
        {
            var card = MenuSkin.Card(18f);
            card.name = "tutorial-card-" + ModeTabs.Key(mode);
            card.userData = mode;
            card.RegisterCallback<FocusInEvent>(_ => _lessons.Select(mode));
            card.style.flexGrow = 1f;
            card.style.flexBasis = 304f;
            card.style.maxWidth = Length.Percent(100f);
            card.style.marginBottom = 12f;
            card.style.marginRight = mode == GameMode.Coop ? 0f : 14f;
            card.style.backgroundColor = MenuSkin.Surface;
            Ui.Radius(card, 3f);
            Ui.Border(card, 1f, done ? new Color(GameColors.Success.r, GameColors.Success.g, GameColors.Success.b, 0.6f) : Theme.Line);
            card.style.borderTopWidth = 4;
            card.style.borderTopColor = done ? GameColors.Success : Theme.Gold;

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            var icon = new MenuIcon(ModeTabs.Glyph(mode), 34f, Theme.Gold);
            icon.style.marginRight = 12f;
            head.Add(icon);
            var titles = Ui.Column();
            titles.style.flexShrink = 1f;
            var title = Ui.Text(ModeTabs.Title(mode), 20f, Theme.Gold, true);
            title.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(title);
            titles.Add(Ui.Text(done ? LocalizationService.Get("menu.access.open") : LocalizationService.Get("menu.access.closed"), 12f, done ? GameColors.Success : MenuSkin.Muted, true));
            head.Add(titles);
            card.Add(head);

            var tagline = Ui.Text(ModeTabs.Tagline(mode), 13f, MenuSkin.Muted);
            tagline.style.whiteSpace = WhiteSpace.Normal;
            tagline.style.marginTop = 10f;
            card.Add(tagline);
            var about = Ui.Text(text, 14f, Theme.Text);
            about.style.whiteSpace = WhiteSpace.Normal;
            about.style.marginTop = 8f;
            card.Add(about);

            var caption = Ui.Text(LocalizationService.Get("menu.tutorial.022"), 14f, Theme.Gold, true);
            caption.style.marginTop = 12f;
            card.Add(caption);
            foreach (var item in learn)
            {
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4f;
                var star = new MenuIcon(MenuIcon.Glyph.Star, 12f, Theme.Gold);
                star.style.marginRight = 8f;
                row.Add(star);
                var label = Ui.Text(item, 13f, Theme.Text);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.flexShrink = 1f;
                row.Add(label);
                card.Add(row);
            }

            var spacer = Ui.Box();
            spacer.style.flexGrow = 1f;
            spacer.style.minHeight = 14f;
            card.Add(spacer);
            bool needsBook = !ModeAccess.Ready(Profiles.Active, mode);
            if (needsBook)
            {
                primary = ModeAccess.Step(Profiles.Active, mode);
                onPrimary = () => ShowPlayerBook(PlayerBookView.LessonPage(mode));
            }
            var start = MenuSkin.Button(done ? primary.Replace(LocalizationService.Get("menu.tutorial.023"), LocalizationService.Get("menu.tutorial.024")) : primary, onPrimary, ButtonKind.Primary, 15f);
            start.name = "tutorial-start-" + mode;
            start.style.whiteSpace = WhiteSpace.Normal;
            start.style.minHeight = 42;
            start.style.marginTop = 6f;
            card.Add(start);
            if (secondary != null && (!needsBook || mode != GameMode.Coop))
            {
                var more = MenuSkin.Button(secondary, onSecondary, ButtonKind.Secondary, 14f);
                more.name = "tutorial-extra-" + mode;
                more.style.whiteSpace = WhiteSpace.Normal;
                more.style.marginTop = 6f;
                card.Add(more);
            }
            var lesson = MenuSkin.Button(LocalizationService.Get("game.practice.tutorial"),
                () => ShowPlayerBook(PlayerBookView.LessonPage(mode)), ButtonKind.Secondary, 14f);
            lesson.name = "tutorial-book-" + mode;
            lesson.tooltip = LocalizationService.Get("game.practice.tutorial_tip");
            lesson.style.minHeight = 38;
            lesson.style.marginTop = 6f;
            lesson.style.whiteSpace = WhiteSpace.Normal;
            Ui.Show(lesson, !needsBook);
            card.Add(lesson);
            var rules = MenuSkin.Button(LocalizationService.Get("menu.tutorial.025"), () => OpenRules(mode, Page.Tutorial), ButtonKind.Ghost, 13f);
            rules.name = "tutorial-rules-" + mode;
            rules.style.whiteSpace = WhiteSpace.Normal;
            rules.style.marginTop = 6f;
            card.Add(rules);
            return card;
        }

        /// <summary>Открыть правила (на вкладке режима, если он задан); «Назад» вернёт на страницу from.</summary>
        void OpenRules(GameMode? mode, Page from)
        {
            _tutorialRulesMode = from == Page.Tutorial ? mode : null;
            if (_tutorialRulesMode.HasValue) _lessons.Select(_tutorialRulesMode.Value);
            _rulesReturn = from;
            if (mode.HasValue) _rules.SetMode(mode.Value);
            ShowPage(Page.Rules);
        }

        void ShowMagnateEconomyLesson()
        {
            if (!BeginMenuDialog(_tutorialCards.Q<Button>("tutorial-extra-" + GameMode.Magnate), Page.Tutorial)) return;
            bool en = LocalizationService.Language == "en";
            _overlay.Clear();
            var card = MenuSkin.Card(18f);
            card.name = "magnate-economy-training";
            card.pickingMode = PickingMode.Position;
            card.style.width = 820f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.height = Length.Percent(86f);
            card.style.backgroundColor = MenuSkin.Surface;
            var header = Ui.Row();
            header.style.justifyContent = Justify.SpaceBetween;
            header.Add(Ui.Text(en ? "Magnate 2.0 · practice lesson" : "Магнат 2.0 · учебные примеры", 20f, Theme.Gold, true));
            var close = MenuSkin.Button(en ? "Close" : "Закрыть", () => CloseHomeDialog(true), ButtonKind.Ghost, 14f);
            close.name = "gamepad-magnate-lesson-close";
            header.Add(close);
            card.Add(header);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1f;
            scroll.style.minHeight = 0f;
            Ui.StyleScroller(scroll);
            scroll.Add(MagnateEconomyLesson.BuildAll(MagnateEconomyLesson.PreviewConfig()));
            card.Add(scroll);
            _overlay.Add(card);
            Ui.Show(_overlay, true);
            close.schedule.Execute(() => close.Focus());
        }

        void StartCoopPractice()
        {
            if (_homeDialogOpen) CloseHomeDialog(false);
            _app.StartTraining(GameMode.Coop);
        }

        // ================================================================== Знакомство с кооперативом

        static List<(MenuIcon.Glyph glyph, string title, string text)> CoopSteps()
        {
            var c = new GameConfig().MakeCooperative();
            return new List<(MenuIcon.Glyph, string, string)>
            {
                (MenuIcon.Glyph.Skyline, LocalizationService.Get("menu.tutorial.026"),
                    LocalizationService.Get("menu.tutorial.027")),
                (MenuIcon.Glyph.Road, LocalizationService.Get("menu.tutorial.028"),
                    LocalizationService.Get("menu.tutorial.029") +
                    LocalizationService.Get("menu.tutorial.030")),
                (MenuIcon.Glyph.Document, LocalizationService.Get("menu.tutorial.031"),
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.orders_start"), c.CoopOpenOrdersFor(2), c.CoopOpenOrdersFor(4)) +
                    LocalizationService.Get("menu.tutorial.dynamic.orders_middle") +
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.orders_end"), c.CoopOrderRoundsFor(10, 2), c.CoopCrisisPerFailedOrder)),
                (MenuIcon.Glyph.Flame, LocalizationService.Get("menu.tutorial.032"),
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.crisis_start"), c.CoopCrisisStart, c.CoopCrisisEveryRounds) +
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.crisis_end"), c.CoopCrisisPerBadEvent, c.CoopCrisisReliefPerOrder)),
                (MenuIcon.Glyph.Trophy, LocalizationService.Get("menu.tutorial.033"),
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.victory_start"), c.CoopOrdersToWin(2), c.CoopOrdersToWin(3), c.CoopOrdersToWin(4)) +
                    string.Format(LocalizationService.Get("menu.tutorial.dynamic.victory_end"), c.CoopCrisisMax)),
            };
        }

        void OpenCoopBriefing()
        {
            if (!BeginMenuDialog(_tutorialCards.Q<Button>("tutorial-start-" + GameMode.Coop), Page.Tutorial)) return;
            ShowCoopBriefing(_coopStep);
        }

        void ShowCoopBriefing(int index)
        {
            var steps = CoopSteps();
            index = Mathf.Clamp(index, 0, steps.Count - 1);
            _coopStep = index == steps.Count - 1 ? 0 : index;
            if (_dialogOrigin is Button opener)
                opener.text = _coopStep > 0 ? string.Format(LocalizationService.Get("menu.tutorial.resume_step"), _coopStep + 1)
                    : LocalizationService.Get("menu.tutorial.018");
            var (glyph, title, text) = steps[index];
            _overlay.Clear();
            var box = MenuSkin.Card(24f);
            box.pickingMode = PickingMode.Position;
            box.name = "coop-briefing";
            box.style.width = 660f;
            box.style.maxWidth = Length.Percent(94);
            box.style.maxHeight = Length.Percent(88);
            box.style.backgroundColor = MenuSkin.Surface;
            Ui.Shadow(box, 10f, 20f, 0.6f);

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            head.style.justifyContent = Justify.SpaceBetween;
            head.Add(Ui.Text(LocalizationService.Get("menu.tutorial.034"), 13f, MenuSkin.Muted, true));
            head.Add(Ui.Text($"{index + 1} / {steps.Count}", 13f, MenuSkin.Muted, true));
            box.Add(head);

            var body = Ui.Row();
            body.style.alignItems = Align.Center;
            body.style.marginTop = 14f;
            var icon = new MenuIcon(glyph, 56f, Theme.Gold);
            icon.style.marginRight = 18f;
            icon.style.flexShrink = 0f;
            body.Add(icon);
            var texts = Ui.Column();
            texts.style.flexShrink = 1f;
            var heading = Ui.Text(title, 22f, Theme.Gold, true);
            heading.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(heading);
            var label = Ui.Text(text, 15f, Theme.Text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 6f;
            texts.Add(label);
            body.Add(texts);
            var reader = new ScrollView(ScrollViewMode.Vertical);
            reader.style.minHeight = 0;
            reader.style.flexShrink = 1;
            Ui.StyleScroller(reader);
            reader.Add(body);
            box.Add(reader);

            var stepsRow = Ui.Row();
            stepsRow.style.flexWrap = Wrap.Wrap;
            stepsRow.style.justifyContent = Justify.Center;
            stepsRow.style.marginTop = 12;
            Button active = null;
            for (int i = 0; i < steps.Count; i++)
            {
                int target = i;
                var step = MenuSkin.Button((i + 1).ToString(), () => ShowCoopBriefing(target),
                    i == index ? ButtonKind.Primary : ButtonKind.Secondary, 14);
                step.tooltip = steps[i].title;
                step.name = "gamepad-briefing-step-" + i;
                step.style.marginRight = 5;
                stepsRow.Add(step);
                if (i == index) active = step;
            }
            box.Add(stepsRow);

            var buttons = Ui.Row();
            buttons.style.marginTop = 18f;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.justifyContent = Justify.SpaceBetween;
            var left = Ui.Row();
            if (index > 0) left.Add(MenuSkin.Button(LocalizationService.Get("menu.tutorial.035"), () => ShowCoopBriefing(index - 1), ButtonKind.Ghost, 14f));
            left.Add(MenuSkin.Button(LocalizationService.Get("menu.tutorial.036"), () => CloseHomeDialog(true), ButtonKind.Ghost, 14f));
            buttons.Add(left);
            var right = Ui.Row();
            right.style.flexWrap = Wrap.Wrap;
            if (index < steps.Count - 1)
                right.Add(MenuSkin.Button(LocalizationService.Get("menu.tutorial.037"), () => ShowCoopBriefing(index + 1), ButtonKind.Primary, 15f));
            else
            {
                PlayerPrefs.SetInt(CoopBriefingKey, 1);
                PlayerPrefs.Save();
                var rules = MenuSkin.Button(LocalizationService.Get("menu.tutorial.038"), () => { CloseHomeDialog(false); OpenRules(GameMode.Coop, Page.Tutorial); }, ButtonKind.Secondary, 14f);
                rules.style.marginRight = 8f;
                right.Add(rules);
                right.Add(MenuSkin.Button(LocalizationService.Get("menu.tutorial.019"), StartCoopPractice, ButtonKind.Primary, 15f));
            }
            buttons.Add(right);
            box.Add(buttons);
            _overlay.Add(box);
            Ui.Show(_overlay, true);
            Ui.Appear(box);
            box.schedule.Execute(() =>
            {
                if (_overlay.Contains(box)) (index < steps.Count - 1 ? right.Q<Button>() : active)?.Focus();
            });
        }
    }
}
