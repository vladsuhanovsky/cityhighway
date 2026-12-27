using System;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    internal sealed class ReplayChapters
    {
        internal readonly VisualElement Root = Ui.Column();
        readonly ReplayReview _review;
        readonly Label _status;
        readonly Button _previous, _current, _next;
        readonly VisualElement _row;
        int _round;
        readonly VisualElement _rail = new VisualElement { name = "replay-track", pickingMode = PickingMode.Ignore };
        readonly VisualElement _played = new VisualElement { pickingMode = PickingMode.Ignore };
        readonly VisualElement _cursor = new VisualElement { name = "replay-cursor", pickingMode = PickingMode.Ignore };
        bool _marked;

        internal ReplayChapters(ReplayReview review, Action<int> seek)
        {
            _review = review;
            Root.style.flexShrink = 0;
            Root.style.marginBottom = 10;
            _status = Ui.Text("", 13, MenuSkin.Muted, false);
            _status.name = "replay-review-status";
            _status.style.whiteSpace = WhiteSpace.Normal;
            Root.Add(_status);
            _row = Ui.Row();
            _row.style.marginTop = 5;
            Root.Add(_row);

            Button Jump(string id, string label, int delta)
            {
                var button = MenuSkin.Button(label, () =>
                {
                    int target = review.StartOf(_round + delta);
                    if (review.Done && target >= 0) seek(target);
                }, ButtonKind.Ghost, 14);
                button.name = "gamepad-replay-round-" + id;
                button.style.minHeight = 34;
                button.style.minWidth = 36;
                _row.Add(button);
                return button;
            }
            _previous = Jump("prev", "‹", -1);
            _current = Jump("start", "", 0);
            _current.style.flexGrow = 1;
            _current.style.marginLeft = _current.style.marginRight = 4;
            _next = Jump("next", "›", 1);
        }

        // Keep native Slider keyboard/controller navigation.
        // The game can run without a default runtime theme for the built-in tracker.
        internal void AttachTrack(Slider slider)
        {
            slider.style.height = 34;
            var surface = new VisualElement { name = "replay-scrub" };
            Ui.Fill(surface);
            surface.style.justifyContent = Justify.Center;
            surface.style.paddingLeft = surface.style.paddingRight = 7;
            surface.style.backgroundColor = Theme.Panel;
            Ui.Border(surface, 2, Theme.Panel);
            slider.RegisterCallback<FocusInEvent>(_ => Ui.Border(surface, 2, Theme.Gold));
            slider.RegisterCallback<FocusOutEvent>(_ => Ui.Border(surface, 2, Theme.Panel));
            _rail.style.height = 8;
            _rail.style.backgroundColor = Theme.Line;
            _played.style.height = 8;
            _played.style.backgroundColor = Theme.Gold;
            _cursor.style.position = Position.Absolute;
            _cursor.style.top = -6;
            _cursor.style.marginLeft = -5;
            _cursor.style.width = 10;
            _cursor.style.height = 20;
            _cursor.style.backgroundColor = Theme.Text;
            _rail.Add(_played);
            _rail.Add(_cursor);
            surface.Add(_rail);
            slider.Add(surface);

            void Scrub(float x)
            {
                var bounds = _rail.worldBound;
                if (bounds.width <= 0 || !slider.enabledInHierarchy) return;
                float fraction = UnityEngine.Mathf.InverseLerp(bounds.xMin, bounds.xMax, x);
                slider.value = UnityEngine.Mathf.Round(fraction * _review.Total);
            }

            surface.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || !e.isPrimary || !slider.enabledInHierarchy) return;
                slider.Focus();
                surface.CapturePointer(e.pointerId);
                Scrub(e.position.x);
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!surface.HasPointerCapture(e.pointerId)) return;
                Scrub(e.position.x);
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!surface.HasPointerCapture(e.pointerId)) return;
                surface.ReleasePointer(e.pointerId);
                e.StopPropagation();
            });
            surface.RegisterCallback<PointerCancelEvent>(e =>
            {
                if (surface.HasPointerCapture(e.pointerId)) surface.ReleasePointer(e.pointerId);
            });
        }

        void UpdateTrack(int position)
        {
            float Percent(int value) => 100f * value / Math.Max(1, _review.Total);
            _played.style.width = _cursor.style.left = Length.Percent(Percent(position));
            if (!_review.Done || _marked) return;
            _marked = true;
            // Keep the number of ticks bounded even for a very long recording.
            int step = Math.Max(1, (_review.Count + 47) / 48);
            for (int round = 1; round <= _review.Count; round += step)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.style.position = Position.Absolute;
                tick.style.left = Length.Percent(Percent(_review.StartOf(round)));
                tick.style.top = -2;
                tick.style.width = 2;
                tick.style.height = 12;
                tick.style.backgroundColor = MenuSkin.Muted;
                _rail.Insert(_rail.childCount - 1, tick);
            }
        }

        internal void Refresh(int position)
        {
            UpdateTrack(position);
            _status.text = _review.Status;
            bool available = _review.Done && _review.Count > 0;
            Ui.Show(_row, available);
            if (!available) return;
            _round = _review.RoundAt(position);
            _current.text = _round == 0 ? T("Setup", "Подготовка") :
                T($"Round {_round} / {_review.Count}", $"Круг {_round} / {_review.Count}");
            _current.tooltip = T("Start of this round", "К началу круга");
            _previous.tooltip = T("Previous round", "Предыдущий круг");
            _next.tooltip = T("Next round", "Следующий круг");
            _previous.SetEnabled(_round > 1);
            _current.SetEnabled(_round > 0 && position != _review.StartOf(_round));
            _next.SetEnabled(_round < _review.Count);
        }
    }
}
