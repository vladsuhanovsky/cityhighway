using System;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Two independent exercise flags and the training result belong to the same mode.</summary>
    internal static class LearningSteps
    {
        internal static string Text(string key) => LocalizationService.Get("menu.learning." + key);
        internal static int TaskNumber(PlayerProfile profile, GameMode mode) =>
            ModeAccess.Solved(profile, mode, 0) ? 2 : 1;

        internal static VisualElement Build(PlayerProfile profile, GameMode mode)
        {
            var row = Ui.Row();
            row.name = "learning-steps-" + ModeTabs.Key(mode);
            row.style.alignItems = Align.Stretch;
            row.style.flexShrink = 0;
            int current = ModeAccess.Ready(profile, mode) ? 2 : TaskNumber(profile, mode) - 1;
            for (int i = 0; i < 3; i++)
            {
                bool complete = i == 2 ? ModeAccess.Open(profile, mode) : ModeAccess.Solved(profile, mode, i);
                var color = complete ? GameColors.Success : i == current ? Theme.Gold : MenuSkin.Muted;
                string step = Text(i == 0 ? "task1" : i == 1 ? "task2" : mode == GameMode.Coop ? "victory" : "match");
                var label = Ui.Text((complete ? "✓ " : "") + step, 14, color, true);
                label.name = "learning-step-" + i;
                label.style.flexBasis = 0;
                label.style.flexGrow = 1;
                label.style.minWidth = 0;
                label.style.marginRight = i < 2 ? 5 : 0;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.backgroundColor = MenuSkin.Inset;
                label.style.borderBottomWidth = 3;
                label.style.borderBottomColor = complete || i == current ? color : MenuSkin.Edge;
                Ui.Padding(label, 8, 2);
                row.Add(label);
            }
            return row;
        }
    }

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
        Label _tutorialProgress, _tutorialGuide;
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
            var guide = _tutorialIntro = MenuSkin.Card(12);
            guide.style.marginBottom = 12;
            content.Add(guide);
            var intro = _tutorialGuide = Ui.Text("", 16f, MenuSkin.Muted);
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
            var tour = MenuSkin.Button(ModeTour.Caption, () =>
            {
                if (_page == Page.Tutorial && !_homeDialogOpen)
                    OpenModeTour(ModeAccess.Recommended(Profiles.Active) ?? _lessons.Selected);
            }, ButtonKind.Secondary, 15);
            tour.name = "gamepad-tutorial-tour";
            tour.style.marginRight = 8;
            tour.style.marginBottom = 12;
            tour.style.flexGrow = 1;
            shortcuts.Add(tour);
            _nextLesson = MenuSkin.Button("", null, ButtonKind.Primary, 15);
            _nextLesson.name = "gamepad-tutorial-next";
            _nextLesson.style.marginBottom = 12;
            _nextLesson.style.flexGrow = 1;
            _nextLesson.style.whiteSpace = WhiteSpace.Normal;
            _nextLesson.clicked += () =>
            {
                if (_page != Page.Tutorial || _homeDialogOpen) return;
                var mode = ModeAccess.Recommended(Profiles.Active);
                if (!mode.HasValue) return;
                _lessons.Select(mode.Value);
                if (!ModeAccess.Ready(Profiles.Active, mode.Value))
                {
                    ShowPlayerBook(PlayerBookView.LessonPage(mode.Value));
                    return;
                }
                // The shortcut must never launch a match without a separate press.
                var target = _tutorialCards.Q<Button>("tutorial-start-" + mode.Value);
                target?.schedule.Execute(() =>
                {
                    if (_page != Page.Tutorial || _lessons.Selected != mode.Value || _homeDialogOpen || !content.Contains(target)) return;
                    target.Focus();
                    content.ScrollTo(target);
                    ShowTrainingGoal(mode.Value, target);
                });
            };
            shortcuts.Add(_nextLesson);
            guide.Add(shortcuts);
            _tourPanel = MenuSkin.Card(14);
            _tourPanel.name = "mode-tour";
            _tourPanel.style.marginBottom = 12;
            _tourPanel.style.borderLeftWidth = 4;
            _tourPanel.style.borderLeftColor = Theme.Gold;
            content.Add(_tourPanel);
            _tutorialCards = Ui.Row();
            _tutorialCards.style.alignItems = Align.Stretch;
            _tutorialCards.style.flexWrap = Wrap.Wrap;
            _tutorialCards.style.flexShrink = 0f;
            _lessons = new TutorialDeck(_tutorialCards);
            _tourTabsHost = Ui.Column();
            _tourTabsHost.style.flexShrink = 0;
            _tourTabsHost.Add(_lessons.Tabs);
            content.Add(_tourTabsHost);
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
            _tutorialGuide.text = LearningSteps.Text(done == 3 ? "complete" : "help");
            var next = ModeAccess.Recommended(Profiles.Active);
            Ui.Show(_nextLesson, next.HasValue);
            if (next.HasValue)
            {
                string title = ModeTabs.Title(next.Value);
                _nextLesson.text = ModeAccess.Ready(Profiles.Active, next.Value)
                    ? string.Format(LearningSteps.Text("play"), title)
                    : string.Format(LearningSteps.Text("continue"), title, LearningSteps.TaskNumber(Profiles.Active, next.Value));
            }
            bool reset = _briefingProfile != Profiles.Active;
            if (reset)
            {
                _briefingProfile = Profiles.Active;
                _coopStep = 0;
            }

            _tutorialCards.Add(TutorialCard(GameMode.Magnate, magnate,
                string.Format(LocalizationService.Get("menu.tutorial.dynamic.magnate"), GameSetup.TutorialMagnateRounds),
                new[] { LocalizationService.Get("menu.tutorial.003"), LocalizationService.Get("menu.tutorial.004"), LocalizationService.Get("menu.tutorial.005"), LocalizationService.Get("menu.tutorial.006") },
                LearningSteps.Text("bonus"), ShowMagnateEconomyLesson));

            _tutorialCards.Add(TutorialCard(GameMode.Classic, classic,
                LocalizationService.Get("menu.tutorial.008"),
                new[] { LocalizationService.Get("menu.tutorial.009"), LocalizationService.Get("menu.tutorial.010"), LocalizationService.Get("menu.tutorial.011"), LocalizationService.Get("menu.tutorial.012") },
                null, null));

            _tutorialCards.Add(TutorialCard(GameMode.Coop, coop,
                LocalizationService.Get("menu.tutorial.013"),
                new[] { LocalizationService.Get("menu.tutorial.014"), LocalizationService.Get("menu.tutorial.015"), LocalizationService.Get("menu.tutorial.016"), LocalizationService.Get("menu.tutorial.017") },
                _coopStep == 0 ? LearningSteps.Text("brief") :
                    string.Format(LocalizationService.Get("menu.tutorial.resume_step"), _coopStep + 1), OpenCoopBriefing));
            _lessons.Update(magnate, classic, coop, reset);
            if (reset && next.HasValue) _lessons.Select(next.Value);
            RefreshModeTour();
        }

        void ShowTrainingGoal(GameMode mode, Button origin)
        {
            var owner = Profiles.Active;
            if (!ModeAccess.Ready(owner, mode) || !BeginMenuDialog(origin, Page.Tutorial)) return;
            var panel = MenuSkin.Card(20);
            panel.name = "training-goal";
            panel.pickingMode = PickingMode.Position;
            panel.style.width = 600;
            panel.style.maxWidth = Length.Percent(94);
            panel.style.maxHeight = Length.Percent(92);
            panel.style.borderTopWidth = 4;
            panel.style.borderTopColor = Theme.Gold;
            var body = new ScrollView(ScrollViewMode.Vertical);
            body.style.flexShrink = 1;
            body.style.minHeight = 0;
            Ui.StyleScroller(body);
            panel.Add(body);
            void Line(string message, int size, Color ink)
            {
                var label = Ui.Text(message, size, ink, size > 16);
                label.style.whiteSpace = WhiteSpace.Normal;
                label.style.marginBottom = 12;
                body.Add(label);
            }
            Line(string.Format(LearningSteps.Text("play"), ModeTabs.Title(mode)), 21, Theme.Gold);
            var progress = LearningSteps.Build(owner, mode);
            progress.style.marginBottom = 14;
            body.Add(progress);
            string goal = LearningSteps.Text("goal_" + ModeTabs.Key(mode));
            string load = LearningSteps.Text("load_" + ModeTabs.Key(mode));
            if (mode == GameMode.Coop)
            {
                var config = GameSetup.CoopTrainingConfig();
                int team = GameSetup.CreateTraining(mode, _setup, owner.name).players.Count;
                goal = string.Format(goal, config.CoopOrdersToWin(team), config.CoopCrisisMax);
                load = string.Format(load, team, config.StartingHandSize);
            }
            else if (mode == GameMode.Magnate)
                load = string.Format(load, GameSetup.TutorialMagnateRounds, GameSetup.TutorialMagnateTrucks);
            else load = string.Format(load, GameSetup.TutorialPieces);
            Line(load, 15, MenuSkin.Muted);
            if (_tourMode == mode)
                body.Add(ModeTour.Speech(owner, Ui.Text(goal, 16, Theme.Text, true), true));
            else Line(goal, 17, Theme.Text);
            var actions = Ui.Row();
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.flexShrink = 0;
            var back = MenuSkin.Button(LocalizationService.Get("menu.rules.001"), () => CloseHomeDialog(true), ButtonKind.Ghost, 15);
            back.name = "gamepad-training-goal-back";
            back.style.marginRight = 8;
            actions.Add(back);
            var launch = MenuSkin.Button(LocalizationService.Get("menu.access.train"), () =>
            {
                if (!_overlay.Contains(panel) || _page != Page.Tutorial) return;
                CloseHomeDialog(false);
                if (ReferenceEquals(owner, Profiles.Active)) TrainOrStudy(mode);
                else RefreshTutorial();
            }, ButtonKind.Primary, 16);
            launch.name = "gamepad-training-goal-start";
            if (_tourMode == mode) ModeTour.Mark(launch);
            launch.style.flexGrow = 1;
            launch.style.whiteSpace = WhiteSpace.Normal;
            actions.Add(launch);
            panel.Add(actions);
            _overlay.Add(panel);
            Ui.Show(_overlay, true);
            launch.schedule.Execute(() => { if (_overlay.Contains(panel)) launch.Focus(); });
        }

        void TrainOrStudy(GameMode mode)
        {
            if (!ModeAccess.Ready(Profiles.Active, mode)) ShowPlayerBook(PlayerBookView.LessonPage(mode));
            else _app.StartTraining(mode);
        }

        VisualElement TutorialCard(GameMode mode, bool done, string text, string[] learn, string secondary, Action onSecondary)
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
            bool needsBook = !ModeAccess.Ready(Profiles.Active, mode);
            string status = done ? LocalizationService.Get("menu.access.open")
                : needsBook ? string.Format(LearningSteps.Text("step"), ModeAccess.Progress(Profiles.Active, mode) + 1)
                : LearningSteps.Text("ready");
            titles.Add(Ui.Text(status, 14f, done ? GameColors.Success : MenuSkin.Muted, true));
            head.Add(titles);
            card.Add(head);
            var steps = LearningSteps.Build(Profiles.Active, mode);
            steps.style.marginTop = 14;
            card.Add(steps);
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
            string primary = needsBook ? string.Format(LearningSteps.Text("next"), LearningSteps.TaskNumber(Profiles.Active, mode))
                : done ? LearningSteps.Text("replay") : LocalizationService.Get(mode == GameMode.Coop ? "menu.access.win" : "menu.access.train");
            var start = MenuSkin.Button(primary, () => TrainOrStudy(mode), ButtonKind.Primary, 16f);
            start.name = "tutorial-start-" + mode;
            start.style.whiteSpace = WhiteSpace.Normal;
            start.style.minHeight = 46;
            card.Add(start);

            var links = Ui.Row();
            links.style.marginTop = 8;
            void Link(string name, string label, Action open)
            {
                var button = MenuSkin.Button(label, open, ButtonKind.Secondary, 14);
                button.name = name;
                button.style.flexBasis = 0;
                button.style.flexGrow = 1;
                button.style.minWidth = 0;
                button.style.minHeight = 48;
                button.style.paddingLeft = button.style.paddingRight = 5;
                button.style.whiteSpace = WhiteSpace.Normal;
                if (links.childCount > 0) button.style.marginLeft = 5;
                links.Add(button);
            }
            if (secondary != null) Link("tutorial-extra-" + mode, secondary, onSecondary);
            if (!needsBook) Link("tutorial-book-" + mode, LearningSteps.Text("tasks"), () => ShowPlayerBook(PlayerBookView.LessonPage(mode)));
            Link("tutorial-rules-" + mode, LearningSteps.Text("rules"), () => OpenRules(mode, Page.Tutorial));
            card.Add(links);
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
            TrainOrStudy(GameMode.Coop);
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
            if (!BeginMenuDialog(_tutorialCards.Q<Button>("tutorial-extra-" + GameMode.Coop), Page.Tutorial)) return;
            ShowCoopBriefing(_coopStep);
        }

        void ShowCoopBriefing(int index)
        {
            var steps = CoopSteps();
            index = Mathf.Clamp(index, 0, steps.Count - 1);
            _coopStep = index == steps.Count - 1 ? 0 : index;
            if (_dialogOrigin is Button opener)
                opener.text = _coopStep > 0 ? string.Format(LocalizationService.Get("menu.tutorial.resume_step"), _coopStep + 1)
                    : LearningSteps.Text("brief");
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
                right.Add(MenuSkin.Button(ModeAccess.Ready(Profiles.Active, GameMode.Coop)
                    ? LocalizationService.Get("menu.tutorial.019") : ModeAccess.Step(Profiles.Active, GameMode.Coop),
                    StartCoopPractice, ButtonKind.Primary, 15f));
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
