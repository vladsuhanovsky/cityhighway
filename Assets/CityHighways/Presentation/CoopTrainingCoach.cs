using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>A non-modal, state-driven lesson, used only in the dedicated cooperative practice match.</summary>
    public sealed class CoopTrainingCoach
    {
        public readonly VisualElement Panel;
        readonly Game _game;
        readonly VisualElement _body;
        readonly Label _counter, _title, _text, _progress;
        readonly Button _begin, _toggle;
        bool _introduced, _collapsed;

        // Acknowledging a tip is not equivalent to winning. Do not write statistics or rewards here.
        public static bool RecordCompletion(PlayerProfile profile, bool won)
        {
            if (profile == null || !won || profile.coopTrainingCompleted) return false;
            profile.coopTrainingCompleted = true;
            return true;
        }

        public static int StageFor(bool introduced, GamePhase phase, int humanRoads, int ordersDone)
        {
            if (phase == GamePhase.GameOver) return -1;
            if (!introduced) return 0;
            if (phase == GamePhase.SetupContracts) return 1;
            if (ordersDone > 0) return 4;
            return humanRoads > 0 ? 3 : 2;
        }

        public CoopTrainingCoach(Game game)
        {
            _game = game;
            Panel = Ui.Card(12f);
            Panel.name = "coop-training-coach";
            Panel.pickingMode = PickingMode.Position;
            Panel.style.position = Position.Absolute;
            Panel.style.left = 14f;
            Panel.style.top = 58f;
            Panel.style.width = 342f;
            Panel.style.maxWidth = Length.Percent(42f);
            Panel.style.backgroundColor = Theme.Panel;
            Ui.Border(Panel, 1f, Theme.Gold);
            _counter = Ui.Text("", 12f, Theme.Gold, true);
            Panel.Add(_counter);
            _body = Ui.Column();
            _title = Ui.Text("", 18f, Theme.Gold, true);
            _body.Add(_title);
            _text = Ui.Text("", 14f, Theme.Text);
            _text.style.whiteSpace = WhiteSpace.Normal;
            _text.style.marginTop = 6f;
            _body.Add(_text);
            _progress = Ui.Text("", 13f, Theme.TextDim);
            _progress.style.whiteSpace = WhiteSpace.Normal;
            _progress.style.marginTop = 8f;
            _body.Add(_progress);
            _begin = Ui.Button(LocalizationService.Get("game.coop_training.begin"), () =>
            {
                _introduced = true;
                Update();
            }, ButtonKind.Primary, 14f);
            _begin.name = "gamepad-coop-training-begin";
            _begin.style.marginTop = 6f;
            _body.Add(_begin);
            Panel.Add(_body);
            _toggle = Ui.Button(LocalizationService.Get("game.coop_training.hide"), () =>
            {
                _collapsed = !_collapsed;
                Update();
            }, ButtonKind.Ghost, 13f);
            _toggle.name = "gamepad-coop-training-toggle";
            Panel.Add(_toggle);
            Update();
        }

        static (string title, string body) TextFor(int stage)
        {
            switch (stage)
            {
                case 0: return (LocalizationService.Get("game.coop_training.welcome.title"), LocalizationService.Get("game.coop_training.welcome.body"));
                case 1: return (LocalizationService.Get("game.coop_training.contract.title"), LocalizationService.Get("game.coop_training.contract.body"));
                case 2: return (LocalizationService.Get("game.coop_training.road.title"), LocalizationService.Get("game.coop_training.road.body"));
                case 3: return (LocalizationService.Get("game.coop_training.order.title"), LocalizationService.Get("game.coop_training.order.body"));
                default: return (LocalizationService.Get("game.coop_training.finish.title"), LocalizationService.Get("game.coop_training.finish.body"));
            }
        }

        public void Update()
        {
            if (_game == null || !_game.IsCooperative || _game.Players.Count == 0)
            {
                Ui.Show(Panel, false);
                return;
            }
            int stage = StageFor(_introduced, _game.Phase, _game.Players[0].Roads.Count, _game.OrdersDone);
            Ui.Show(Panel, stage >= 0);
            if (stage < 0) return;
            Ui.Show(_body, !_collapsed);
            Ui.Show(_begin, stage == 0);
            _counter.text = string.Format(LocalizationService.Get("game.coop_training.step"), stage + 1, 5);
            _toggle.text = _collapsed ? LocalizationService.Get("game.coop_training.show") : LocalizationService.Get("game.coop_training.hide");
            var text = TextFor(stage);
            _title.text = text.title;
            _text.text = text.body;
            _progress.text = string.Format(LocalizationService.Get("game.coop_training.progress"), _game.OrdersDone, _game.OrdersTarget, _game.Crisis, _game.CrisisMax);
            _begin.text = LocalizationService.Get("game.coop_training.begin");
        }
    }
}
