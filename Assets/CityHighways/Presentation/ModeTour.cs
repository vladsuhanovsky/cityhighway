using System;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // The tour only points to normal controls. BookPractice and ModeAccess own progress.
    internal static class ModeTour
    {
        internal static string Caption => T("Guided tour", "Пользовательский тур");
        internal static string UnlockCaption => T("How to unlock", "Как открыть режим");
        internal static string Stop => T("End tour", "Завершить тур");

        internal static string Instruction(PlayerProfile owner, GameMode mode)
        {
            if (ModeAccess.Open(owner, mode))
                return T("This mode is unlocked. Open New Game to choose a map and players.",
                    "Режим открыт. Перейдите в «Новую игру», чтобы настроить партию.");
            if (ModeAccess.Ready(owner, mode))
                return mode == GameMode.Coop
                    ? T("Win the training match with your team to unlock co-op.",
                        "Выиграйте учебную партию вместе с командой, чтобы открыть кооператив.")
                    : T("Finish the training match to unlock this mode. Any result counts.",
                        "Завершите учебную партию, чтобы открыть режим. Побеждать необязательно.");
            int number = LearningSteps.TaskNumber(owner, mode);
            string goal = mode == GameMode.Magnate ? T("Let’s deliver our first shipment.", "Давайте доставим груз.") :
                mode == GameMode.Coop ? T("Let’s build a route with an ally.", "Построим маршрут вместе с союзником.") :
                T("Let’s connect two districts.", "Давайте соединим два района.");
            return goal + T($" I’ll show you where to click in exercise {number}. Finish both exercises, then play a training match.",
                $" Покажу, куда нажать в задании {number}. Для открытия режима пройдите оба задания и учебную партию.");
        }

        // Re-evaluate after every move, including undo, a failed order and exercise changes.
        internal static string NextAction(BookLesson lesson)
        {
            if (lesson.Complete) return "next";
            if (lesson.Failed) return lesson.CanUndo ? "undo" : "reset";
            if (lesson.Driving) return "finish";
            if (lesson.CanAlly) return "ally";
            if (lesson.ReadyToDispatch) return "dispatch";
            // The lower path works even after the player changes an upper road in Classic.
            return lesson.Road(3) != 1 ? "road-3" : "road-4";
        }

        // A child inside a text button defeats UI Toolkit's intrinsic text sizing.
        // Paint the outline without changing layout or hit testing.
        static void Outline(MeshGenerationContext context)
        {
            var rect = context.visualElement.localBound;
            if (rect.width <= 6 || rect.height <= 6) return;
            var painter = context.painter2D;
            painter.lineWidth = 3;
            painter.strokeColor = Theme.Gold;
            painter.BeginPath();
            painter.MoveTo(new Vector2(2, 2));
            painter.LineTo(new Vector2(rect.width - 2, 2));
            painter.LineTo(new Vector2(rect.width - 2, rect.height - 2));
            painter.LineTo(new Vector2(2, rect.height - 2));
            painter.ClosePath();
            painter.Stroke();
        }

        internal static void Mark(Button button)
        {
            if (button == null) return;
            button.AddToClassList("mode-tour-frame");
            button.generateVisualContent += Outline;
            button.MarkDirtyRepaint();
        }

        static void Unmark(Button button)
        {
            if (button == null) return;
            button.RemoveFromClassList("mode-tour-frame");
            button.generateVisualContent -= Outline;
            button.MarkDirtyRepaint();
        }

        internal static VisualElement Speech(PlayerProfile owner, Label message, bool compact)
        {
            var row = Ui.Row();
            row.name = "mode-tour-mentor";
            row.style.alignItems = Align.Center;
            row.style.flexGrow = row.style.flexShrink = 1;
            row.style.minWidth = 0;
            var look = PixelCitizen.Selected(owner);
            var figure = new CitizenPortrait(compact ? 44 : 72) { name = "mode-tour-citizen" };
            figure.Set(look);
            figure.userData = look;
            row.Add(figure);
            if (!Ui.ReducedMotion && !compact)
            {
                float start = Time.unscaledTime;
                IVisualElementScheduledItem greeting = null;
                greeting = figure.schedule.Execute(() =>
                {
                    float elapsed = Time.unscaledTime - start;
                    if (elapsed < PixelCitizen.GreetingDuration && !Ui.ReducedMotion)
                        figure.Greet(PixelCitizen.Greeting(owner), elapsed);
                    else
                    {
                        figure.Standing = true;
                        figure.Walk(0);
                        greeting.Pause();
                    }
                }).Every(65);
            }

            var bubble = Ui.Column();
            bubble.style.flexGrow = bubble.style.flexShrink = 1;
            bubble.style.minWidth = 0;
            bubble.style.marginLeft = 16;
            bubble.style.marginRight = 10;
            Color paper = new Color32(255, 242, 207, 255);
            bubble.style.backgroundColor = paper;
            Ui.Radius(bubble, 3f);
            Ui.Padding(bubble, compact ? 8 : 14, compact ? 12 : 18);
            // Stepped tail stays attached at any text scale and never absorbs clicks.
            for (int i = 0; i < 3; i++)
            {
                var pixel = new VisualElement { pickingMode = PickingMode.Ignore };
                pixel.style.position = Position.Absolute;
                pixel.style.left = -4 * (i + 1);
                pixel.style.top = Length.Percent(50);
                pixel.style.marginTop = -10 + 4 * i;
                pixel.style.width = 5;
                pixel.style.height = 20 - 8 * i;
                pixel.style.backgroundColor = paper;
                bubble.Add(pixel);
            }
            if (!compact)
            {
                var author = Ui.Text(look.Title, 16, new Color32(141, 65, 12, 255), true);
                author.style.marginBottom = 4;
                bubble.Add(author);
            }
            message.style.color = (Color)new Color32(17, 35, 56, 255);
            message.style.whiteSpace = WhiteSpace.Normal;
            message.enableRichText = false;
            bubble.Add(message);
            row.Add(bubble);
            return row;
        }

        internal static string Prompt(BookLesson lesson, string key, string caption, bool ready)
        {
            if (ready)
                return lesson.Mode == GameMode.Coop
                    ? T("Both exercises done! Win a training match with your team.", "Оба задания готовы! Осталось выиграть учебную партию вместе с командой.")
                    : T("Both exercises done! Finish a training match to unlock this mode.", "Оба задания готовы! Завершите учебную партию, чтобы открыть режим.");
            if (key == "next")
                return T($"Great! Now open exercise {2 - lesson.Scenario}.", $"Отлично! Теперь откройте задание {2 - lesson.Scenario}.");
            if (key == "ally")
                return T("Your road is ready. Pass the turn to your ally to finish the route.",
                    "Ваша дорога готова. Передайте ход союзнику, чтобы он достроил маршрут.");
            if (key == "undo" || key == "reset")
                return T($"The order expired. Click “{caption}” to try again.", $"Заказ просрочен. Нажмите «{caption}», чтобы попробовать снова.");
            if (key == "dispatch")
                return T("The route is ready. Send the truck to deliver the cargo.", "Маршрут готов. Отправьте фуру, чтобы доставить груз.");
            if (key == "finish")
                return T($"The truck is on the way. Wait or click “{caption}”.", $"Фура в пути. Подождите или нажмите «{caption}».");
            int road = key == "road-3" ? 4 : 5;
            if (lesson.Mode == GameMode.Classic && lesson.Road(road - 1) != 0)
                return T($"Click road {road} until it belongs to you. You’ll save on tolls.",
                    $"Нажимайте на участок {road}, пока он не станет вашим. Так вы сэкономите на пошлинах.");
            return T($"Click road {road} below the map to build your part of the route.",
                $"Нажмите на участок {road} под картой, чтобы построить свою часть маршрута.");
        }

        internal sealed class BookGuide
        {
            internal readonly VisualElement Row = Ui.Row();
            readonly Label _message;
            readonly Button _show;
            readonly Button _train;
            Button _target;
            bool _stopped;

            internal BookGuide(Button train, Action stop)
            {
                _train = train;
                Row.name = "mode-tour-book";
                Row.style.alignItems = Align.Center;
                Row.style.flexShrink = 0;
                Row.style.backgroundColor = MenuSkin.Inset;
                Row.style.marginBottom = 6;
                Ui.Padding(Row, 6, 8);
                _message = Ui.Text("", 15, Theme.Gold, true);
                _message.name = "mode-tour-prompt";
                _message.style.flexGrow = 1;
                _message.style.flexShrink = 1;
                _message.style.minWidth = 0;
                _message.style.whiteSpace = WhiteSpace.Normal;
                Row.Add(Speech(Profiles.Active, _message, true));
                _show = MenuSkin.Button(T("Show me", "Показать"), Reveal, ButtonKind.Secondary, 14);
                _show.name = "gamepad-tour-reveal";
                Row.Add(_show);
                var exit = MenuSkin.Button(Stop, () =>
                {
                    if (Row.panel == null || !Row.enabledInHierarchy) return;
                    _stopped = true;
                    Unmark(_target);
                    Ui.Show(Row, false);
                    stop?.Invoke();
                    Reveal();
                }, ButtonKind.Ghost, 14);
                exit.name = "gamepad-tour-stop";
                exit.style.marginLeft = 5;
                Row.Add(exit);
            }

            void Reveal()
            {
                if (_target?.panel == null || !_target.enabledInHierarchy || _target.panel != Row.panel) return;
                _target.Focus();
                _target.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(_target);
            }

            internal void Update(VisualElement root, BookLesson lesson, BookPractice practice)
            {
                if (_stopped) return;
                bool ready = practice.Score(lesson.Mode) == BookPractice.Exercises;
                bool solved = practice.Solved(lesson.Mode, lesson.Scenario);
                string key = solved ? "next" : NextAction(lesson);
                var target = ready ? _train : root.Q<Button>("gamepad-book-lesson-" + key);
                if (target != _target)
                {
                    Unmark(_target);
                    _target = target;
                    Mark(target);
                }
                _message.text = Prompt(lesson, key, target.text, ready);
                _show.tooltip = target.text;
            }
        }
    }

    public sealed partial class MainMenuView
    {
        VisualElement _tutorialIntro, _tourPanel, _tourTabsHost;
        GameMode? _tourMode;
        PlayerProfile _tourOwner;

        void OpenModeTour(GameMode mode)
        {
            _tourMode = mode;
            _tourOwner = Profiles.Active;
            if (_page != Page.Tutorial) ShowPage(Page.Tutorial);
            else RefreshModeTour();
            FocusTour("gamepad-tour-" + ModeTabs.Key(mode));
        }

        void FocusTour(string id)
        {
            var target = _pages[Page.Tutorial].Q<Button>(id);
            int revision = ++_navigationRevision;
            target?.schedule.Execute(() =>
            {
                if (_page != Page.Tutorial || revision != _navigationRevision || _homeDialogOpen ||
                    target.panel == null || !target.enabledInHierarchy) return;
                target.Focus();
                var scroll = target.GetFirstAncestorOfType<ScrollView>();
                if (scroll != null) scroll.scrollOffset = Vector2.zero;
            });
        }

        void RefreshModeTour()
        {
            if (!ReferenceEquals(_tourOwner, Profiles.Active)) _tourMode = null;
            _tourPanel.Clear();
            Ui.Show(_tourPanel, _tourMode.HasValue);
            Ui.Show(_tutorialIntro, !_tourMode.HasValue);
            Ui.Show(_tutorialCards, !_tourMode.HasValue);
            Ui.Show(_tourTabsHost, !_tourMode.HasValue);
            if (!_tourMode.HasValue) return;
            var owner = _tourOwner;
            var mode = _tourMode.Value;
            _lessons.Select(mode);
            var heading = Ui.Row();
            heading.style.alignItems = Align.Center;
            var title = Ui.Text(ModeTour.Caption + T(" · Choose a mode", " · Выберите режим"), 18, Theme.Gold, true);
            title.style.flexGrow = 1;
            title.style.flexShrink = 1;
            title.style.whiteSpace = WhiteSpace.Normal;
            heading.Add(title);
            _tourPanel.Add(heading);
            bool Current() => _page == Page.Tutorial && !_homeDialogOpen && _tourPanel.Contains(heading) &&
                ReferenceEquals(owner, Profiles.Active);
            var close = MenuSkin.Button(ModeTour.Stop, () =>
            {
                if (!Current()) return;
                _tourMode = null;
                RefreshModeTour();
                FocusTour("gamepad-tutorial-tour");
            }, ButtonKind.Ghost, 14);
            close.name = "gamepad-tour-close";
            heading.Add(close);
            var modes = Ui.Row();
            modes.style.flexWrap = Wrap.Wrap;
            foreach (var choice in new[] { GameMode.Magnate, GameMode.Classic, GameMode.Coop })
            {
                var tab = MenuSkin.Button(ModeTabs.Title(choice) + $"  ·  {ModeAccess.Progress(owner, choice)}/3",
                    () => { if (Current()) OpenModeTour(choice); },
                    mode == choice ? ButtonKind.Primary : ButtonKind.Secondary, 15);
                tab.name = "gamepad-tour-" + ModeTabs.Key(choice);
                tab.style.flexBasis = 205;
                tab.style.flexGrow = 1;
                tab.style.marginRight = 5;
                tab.style.marginTop = 6;
                tab.style.whiteSpace = WhiteSpace.Normal;
                tab.style.minHeight = 42;
                modes.Add(tab);
            }
            _tourPanel.Add(modes);
            var steps = LearningSteps.Build(owner, mode);
            steps.style.marginTop = 8;
            _tourPanel.Add(steps);
            var bottom = Ui.Row();
            bottom.style.alignItems = Align.Center;
            bottom.style.flexWrap = Wrap.Wrap;
            bottom.style.marginTop = 8;
            var hint = Ui.Text(ModeTour.Instruction(owner, mode), 15, Theme.Text);
            hint.name = "mode-tour-instruction";
            hint.style.whiteSpace = WhiteSpace.Normal;
            var mentor = ModeTour.Speech(owner, hint, false);
            mentor.style.flexBasis = 420;
            bottom.Add(mentor);
            string caption = ModeAccess.Open(owner, mode) ? T("New Game", "Новая игра") :
                ModeAccess.Ready(owner, mode) ? T("Training goal", "Цель учебной партии") :
                string.Format(LearningSteps.Text("next"), LearningSteps.TaskNumber(owner, mode));
            Button next = null;
            next = MenuSkin.Button(ModeAccess.Ready(owner, mode) ? caption : T("Show me", "Показать"), () =>
            {
                if (!Current()) return;
                if (ModeAccess.Open(owner, mode))
                {
                    _modePicker.Select(mode);
                    ShowPage(Page.NewGame);
                    return;
                }
                if (ModeAccess.Ready(owner, mode)) ShowTrainingGoal(mode, next);
                else ShowPlayerBook(PlayerBookView.LessonPage(mode), true);
            }, ButtonKind.Primary, 16);
            next.name = "gamepad-tour-continue";
            next.tooltip = caption;
            next.style.minHeight = 44;
            next.style.minWidth = 235;
            ModeTour.Mark(next);
            bottom.Add(next);
            _tourPanel.Add(bottom);
        }
    }
}
