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

        bool MagnateTutorialDone => GameSetup.Load().magnateTutorialDone;
        bool CoopTrainingDone => Profiles.Active?.coopTrainingCompleted == true;
        bool AnyTutorialDone => TutorialCoach.IsDone || MagnateTutorialDone || CoopTrainingDone;

        VisualElement BuildTutorial()
        {
            var page = Ui.Column();
            var back = Ui.Button(LocalizationService.Get("menu.rules.001"), () => ShowPage(Page.Home), ButtonKind.Ghost, 15f);
            var header = MenuSectionHeader.Build(back, Ui.Text(LocalizationService.Get("menu.tutorial.001"), 29f, Theme.Gold, true), MenuIcon.Glyph.Cap);
            _tutorialProgress = Ui.Text("", 17f, Theme.Text, true);
            _tutorialProgress.name = "tutorial-progress";
            header.Add(_tutorialProgress);
            page.Add(header);
            var content = AddMenuViewport(page, "tutorial-scroll");
            var intro = Ui.Text(LocalizationService.Get("menu.tutorial.002"), 15f, Theme.TextDim);
            intro.style.whiteSpace = WhiteSpace.Normal;
            intro.style.marginBottom = 16f;
            content.Add(intro);
            var book = Ui.Button(LocalizationService.Get("menu.player_book.open"), () => ShowPlayerBook(0), ButtonKind.Secondary, 15f);
            book.name = "gamepad-player-book-open";
            book.style.whiteSpace = WhiteSpace.Normal;
            book.style.marginBottom = 12f;
            content.Add(book);
            _tutorialCards = Ui.Row();
            _tutorialCards.style.alignItems = Align.Stretch;
            _tutorialCards.style.flexWrap = Wrap.Wrap;
            _tutorialCards.style.flexShrink = 0f;
            content.Add(_tutorialCards);
            RefreshTutorial();
            return page;
        }

        GameMode? _tutorialRulesMode;

        void RefreshTutorial()
        {
            if (_tutorialCards == null) return;
            _tutorialCards.Clear();
            bool magnate = MagnateTutorialDone, classic = TutorialCoach.IsDone, coop = CoopTrainingDone;
            int done = (magnate ? 1 : 0) + (classic ? 1 : 0) + (coop ? 1 : 0);
            _tutorialProgress.text = string.Format(LocalizationService.Get("menu.tutorial.progress"), done);
            _tutorialProgress.style.color = done == 3 ? GameColors.Success : Theme.Text;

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
                LocalizationService.Get("menu.tutorial.018"), () => ShowCoopBriefing(0),
                LocalizationService.Get("menu.tutorial.019"), StartCoopPractice));
        }

        VisualElement TutorialCard(GameMode mode, bool done, string text, string[] learn, string primary, Action onPrimary, string secondary, Action onSecondary)
        {
            var card = Ui.Card(18f);
            card.style.flexGrow = 1f;
            card.style.flexBasis = 304f;
            card.style.maxWidth = Length.Percent(100f);
            card.style.marginBottom = 12f;
            card.style.marginRight = mode == GameMode.Coop ? 0f : 14f;
            card.style.backgroundColor = Theme.Panel;
            Ui.Radius(card, 14f);
            Ui.Border(card, 1f, done ? new Color(GameColors.Success.r, GameColors.Success.g, GameColors.Success.b, 0.6f) : Theme.Line);
            Ui.Shadow(card, 10f);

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
            titles.Add(Ui.Text(done ? LocalizationService.Get("menu.tutorial.020") : LocalizationService.Get("menu.tutorial.021"), 12f, done ? GameColors.Success : Theme.TextDim, true));
            head.Add(titles);
            card.Add(head);

            var tagline = Ui.Text(ModeTabs.Tagline(mode), 13f, Theme.TextDim);
            tagline.style.whiteSpace = WhiteSpace.Normal;
            tagline.style.marginTop = 10f;
            card.Add(tagline);
            var about = Ui.Text(text, 14f, Theme.Text);
            about.style.whiteSpace = WhiteSpace.Normal;
            about.style.marginTop = 8f;
            card.Add(about);

            var caption = Ui.Text(LocalizationService.Get("menu.tutorial.022"), 12f, Theme.TextDim, true);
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
            var start = Ui.Button(done ? primary.Replace(LocalizationService.Get("menu.tutorial.023"), LocalizationService.Get("menu.tutorial.024")) : primary, onPrimary, ButtonKind.Primary, 15f);
            start.style.whiteSpace = WhiteSpace.Normal;
            start.style.marginTop = 6f;
            card.Add(start);
            if (secondary != null)
            {
                var more = Ui.Button(secondary, onSecondary, ButtonKind.Secondary, 14f);
                more.style.whiteSpace = WhiteSpace.Normal;
                more.style.marginTop = 6f;
                card.Add(more);
            }
            var lesson = Ui.Button(LocalizationService.Get("menu.player_book.example"),
                () => ShowPlayerBook(PlayerBookView.LessonPage(mode)), ButtonKind.Secondary, 14f);
            lesson.name = "tutorial-book-" + mode;
            lesson.style.marginTop = 6f;
            lesson.style.whiteSpace = WhiteSpace.Normal;
            card.Add(lesson);
            var rules = Ui.Button(LocalizationService.Get("menu.tutorial.025"), () => OpenRules(mode, Page.Tutorial), ButtonKind.Ghost, 13f);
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
            _rulesReturn = from;
            if (mode.HasValue) _rules.SetMode(mode.Value);
            ShowPage(Page.Rules);
        }

        void ShowMagnateEconomyLesson()
        {
            bool en = LocalizationService.Language == "en";
            _overlay.Clear();
            var card = Ui.Card(18f);
            card.name = "magnate-economy-training";
            card.pickingMode = PickingMode.Position;
            card.style.width = 820f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.height = Length.Percent(86f);
            card.style.backgroundColor = Theme.Panel;
            var header = Ui.Row();
            header.style.justifyContent = Justify.SpaceBetween;
            header.Add(Ui.Text(en ? "Magnate 2.0 · practice lesson" : "Магнат 2.0 · учебные примеры", 20f, Theme.Gold, true));
            var close = Ui.Button(en ? "Close" : "Закрыть", () => Ui.Show(_overlay, false), ButtonKind.Ghost, 14f);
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
        }

        void StartCoopPractice()
        {
            Ui.Show(_overlay, false);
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

        void ShowCoopBriefing(int index)
        {
            var steps = CoopSteps();
            index = Mathf.Clamp(index, 0, steps.Count - 1);
            var (glyph, title, text) = steps[index];
            _overlay.Clear();
            var box = Ui.Card(24f);
            box.pickingMode = PickingMode.Position;
            box.style.width = 620f;
            box.style.backgroundColor = Theme.Panel;
            Ui.Shadow(box, 10f, 20f, 0.6f);

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            head.style.justifyContent = Justify.SpaceBetween;
            head.Add(Ui.Text(LocalizationService.Get("menu.tutorial.034"), 13f, Theme.TextDim, true));
            head.Add(Ui.Text($"{index + 1} / {steps.Count}", 13f, Theme.TextDim, true));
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
            texts.Add(Ui.Text(title, 24f, Theme.Gold, true));
            var label = Ui.Text(text, 15f, Theme.Text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 6f;
            texts.Add(label);
            body.Add(texts);
            box.Add(body);

            // Точки шагов.
            var dots = Ui.Row();
            dots.style.justifyContent = Justify.Center;
            dots.style.marginTop = 18f;
            for (int i = 0; i < steps.Count; i++)
            {
                var dot = Ui.Box();
                dot.style.width = i == index ? 22f : 8f;
                dot.style.height = 8f;
                dot.style.marginLeft = 3f;
                dot.style.marginRight = 3f;
                dot.style.backgroundColor = i == index ? Theme.Gold : new Color(1f, 1f, 1f, 0.2f);
                Ui.Radius(dot, 4f);
                dots.Add(dot);
            }
            box.Add(dots);

            var buttons = Ui.Row();
            buttons.style.marginTop = 18f;
            buttons.style.justifyContent = Justify.SpaceBetween;
            var left = Ui.Row();
            if (index > 0) left.Add(Ui.Button(LocalizationService.Get("menu.tutorial.035"), () => ShowCoopBriefing(index - 1), ButtonKind.Ghost, 14f));
            left.Add(Ui.Button(LocalizationService.Get("menu.tutorial.036"), () => { Ui.Show(_overlay, false); RefreshTutorial(); }, ButtonKind.Ghost, 14f));
            buttons.Add(left);
            var right = Ui.Row();
            if (index < steps.Count - 1)
                right.Add(Ui.Button(LocalizationService.Get("menu.tutorial.037"), () => ShowCoopBriefing(index + 1), ButtonKind.Primary, 15f));
            else
            {
                PlayerPrefs.SetInt(CoopBriefingKey, 1);
                PlayerPrefs.Save();
                var rules = Ui.Button(LocalizationService.Get("menu.tutorial.038"), () => { Ui.Show(_overlay, false); OpenRules(GameMode.Coop, Page.Tutorial); }, ButtonKind.Secondary, 14f);
                rules.style.marginRight = 8f;
                right.Add(rules);
                right.Add(Ui.Button(LocalizationService.Get("menu.tutorial.019"), StartCoopPractice, ButtonKind.Primary, 15f));
            }
            buttons.Add(right);
            box.Add(buttons);
            _overlay.Add(box);
            Ui.Show(_overlay, true);
            Ui.Appear(box);
        }
    }
}
