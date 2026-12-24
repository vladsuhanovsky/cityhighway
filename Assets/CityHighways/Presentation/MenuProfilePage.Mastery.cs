using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Прогресс ролей и условия открытия наград.</summary>
    public sealed partial class MenuProfilePage
    {
        CharacterKind _masteryKind = CharacterKind.None;

        bool _masteryActiveOnly;

        void MasteryTab(PlayerProfile profile)
        {
            // Если условия выполнены, а узел ещё не открыт (например, профиль со старой версии) — открыть сейчас.
            var fresh = new List<string>();
            foreach (var kind in Characters.All)
                foreach (var node in CharacterMastery.Unlock(profile, kind))
                    fresh.Add($"{CharacterLocalization.Title(kind)} — {node.Title}");
            if (fresh.Count > 0)
            {
                Profiles.Save();
                _status = string.Format(LocalizationService.Get("mastery.unlocked"), string.Join(", ", fresh));
                _statusLabel.text = _status;
                Ui.Show(_statusLabel, true);
                _setupChanged?.Invoke();
            }
            if (_masteryKind == CharacterKind.None)
            {
                // По умолчанию — персонаж, которым играли больше всего.
                _masteryKind = Characters.All.OrderByDescending(k => CharacterMastery.Progress(profile, k).games).First();
            }

            var intro = Card(14f);
            intro.style.marginBottom = 12f;
            intro.Add(Ui.Text(LocalizationService.Get("mastery.header"), 18f, Theme.Text, true));

            var chips = Ui.Row();
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginTop = 10f;
            foreach (var kind in Characters.All) chips.Add(MasteryChip(profile, kind));
            intro.Add(chips);
            _content.Add(intro);

            _content.Add(MasteryTreeCard(profile, _masteryKind));
        }

        static Color AccentOf(CharacterKind kind) => Avatar3DCatalog.For(kind)?.accent ?? GameColors.Accent;

        VisualElement MasteryChip(PlayerProfile profile, CharacterKind kind)
        {
            var accent = AccentOf(kind);
            bool selected = kind == _masteryKind;
            int done = CharacterMastery.DoneCount(profile, kind);
            var chip = Ui.Row();
            chip.pickingMode = PickingMode.Position;
            chip.style.alignItems = Align.Center;
            chip.style.flexBasis = 242;
            chip.style.flexGrow = 1;
            chip.style.minHeight = 58;
            chip.name = "gamepad-mastery-" + kind;
            chip.style.marginRight = 8f;
            chip.style.marginBottom = 8f;
            chip.style.backgroundColor = selected ? ProfileBlue : (Color)new Color32(11, 28, 48, 255);
            Ui.Radius(chip, 3f);
            Ui.Border(chip, selected ? 2f : 1f, selected ? accent : Theme.Line);
            Ui.Padding(chip, 6f, 8f);
            var icon = new CharacterIcon(32f, kind, selected ? accent : Theme.TextDim);
            icon.pickingMode = PickingMode.Ignore;
            icon.style.marginRight = 8f;
            chip.Add(icon);
            var texts = Ui.Column();
            texts.pickingMode = PickingMode.Ignore;
            texts.style.flexGrow = 1f;
            var name = Ui.Text(CharacterLocalization.Title(kind), 15f, selected ? Theme.Gold : Theme.Text, true);
            name.pickingMode = PickingMode.Ignore;
            texts.Add(name);
            var bar = Ui.Box();
            bar.pickingMode = PickingMode.Ignore;
            bar.style.height = 5f;
            bar.style.marginTop = 4f;
            bar.style.backgroundColor = GameColors.Background;
            Ui.Radius(bar, 2.5f);
            var fill = Ui.Box();
            fill.pickingMode = PickingMode.Ignore;
            fill.style.height = 5f;
            fill.style.width = Length.Percent(100f * done / 5f);
            fill.style.backgroundColor = accent;
            Ui.Radius(fill, 2.5f);
            bar.Add(fill);
            texts.Add(bar);
            chip.Add(texts);
            var count = Ui.Text($"{done}/5", 12f, done == 5 ? GameColors.Warning : Theme.TextDim, true);
            count.pickingMode = PickingMode.Ignore;
            count.style.marginLeft = 6f;
            chip.Add(count);
            void SelectRole()
            {
                if (_masteryKind == kind || Profiles.Active != profile || !_content.Contains(chip)) return;
                Ui.ButtonClicked?.Invoke();
                _masteryKind = kind;
                RefreshProfileSection(chip.name);
            }
            chip.RegisterCallback<ClickEvent>(_ => SelectRole());
            GamepadSelectable.Attach(chip, SelectRole);
            return chip;
        }

        VisualElement MasteryTreeCard(PlayerProfile profile, CharacterKind kind)
        {
            var accent = AccentOf(kind);
            var progress = CharacterMastery.Progress(profile, kind);
            var metric = CharacterMastery.Metric(kind);
            var card = Card(16f);
            card.style.borderTopWidth = 4f;
            card.style.borderTopColor = accent;

            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            var icon = new CharacterIcon(52f, kind, accent);
            icon.style.marginRight = 12f;
            head.Add(icon);
            var titles = Ui.Column();
            titles.style.flexGrow = 1f;
            titles.style.flexShrink = 1f;
            titles.Add(Ui.Text(CharacterLocalization.Title(kind), 22f, Theme.Text, true));
            var ability = Caption(CharacterLocalization.Ability(kind, new GameConfig()), 12f, Theme.TextDim, 0f, 2f);
            ability.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(ability);
            head.Add(titles);
            foreach (var (value, label) in new[] { (progress.games, LocalizationService.Get("mastery.stat.games")), (progress.wins, LocalizationService.Get("mastery.stat.wins")), (progress.metric, metric.label) })
            {
                var stat = Ui.Column();
                stat.style.alignItems = Align.Center;
                stat.style.marginLeft = 18f;
                stat.Add(Ui.Text(value.ToString(), 22f, accent, true));
                stat.Add(Ui.Text(label, 14f, ProfileMuted));
                head.Add(stat);
            }
            card.Add(head);

            var nodes = CharacterMastery.Tree(kind);
            var active = nodes.Where(n => CharacterMastery.Available(profile, n) && !CharacterMastery.Done(profile, n)).ToList();
            var filters = Ui.Row();
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginTop = 14;
            void Filter(string key, bool only)
            {
                string id = "gamepad-mastery-" + key;
                var chip = Chip(LocalizationService.Get("profile.nav." + key), _masteryActiveOnly == only, () =>
                {
                    if (!_content.Contains(card) || Profiles.Active != profile) return;
                    _masteryActiveOnly = only;
                    RefreshProfileSection(id);
                });
                chip.name = id;
                filters.Add(chip);
            }
            Filter("stages", false);
            Filter("available", true);
            card.Add(filters);
            if (active.Count == 0 && nodes.All(n => CharacterMastery.Done(profile, n)))
                card.Add(Caption(LocalizationService.Get("profile.nav.mastered"), 16, Theme.Gold, 0, 6));
            var area = Ui.Row();
            area.style.flexWrap = Wrap.Wrap;
            foreach (var node in nodes)
            {
                if (_masteryActiveOnly && !active.Contains(node)) continue;
                var box = MasteryNodeCard(profile, node, progress, accent);
                var missing = nodes.Where(n => node.Requires.Contains(n.Id) && !CharacterMastery.Done(profile, n))
                    .Select(n => n.Title).ToArray();
                if (missing.Length > 0)
                    box.Add(Caption(string.Format(LocalizationService.Get("profile.nav.requires"),
                        string.Join(", ", missing)), 14, ProfileMuted, 0, 6));
                area.Add(box);
            }
            card.Add(area);
            return card;
        }

        VisualElement MasteryNodeCard(PlayerProfile profile, MasteryNode node, CharacterProgress progress, Color accent)
        {
            bool done = CharacterMastery.Done(profile, node);
            bool open = CharacterMastery.Available(profile, node);
            int current = Mathf.Min(node.Current(progress), node.Target);
            var box = Ui.Column();
            box.style.flexBasis = 360;
            box.style.flexGrow = 1;
            box.style.marginRight = box.style.marginBottom = 8;
            box.style.minHeight = 126;
            box.style.backgroundColor = done ? new Color(accent.r * 0.28f, accent.g * 0.28f, accent.b * 0.28f, 0.98f) : (Color)new Color32(11, 28, 48, 255);
            Ui.Radius(box, 3f);
            Ui.Border(box, done ? 2f : 1f, done ? accent : open ? new Color(1f, 1f, 1f, 0.35f) : Theme.Line);
            Ui.Padding(box, 9f, 11f);
            if (open && !done)
            {
                box.style.borderLeftWidth = 4;
                box.style.borderLeftColor = Theme.Gold;
            }

            var top = Ui.Row();
            top.style.alignItems = Align.Center;
            top.style.flexWrap = Wrap.Wrap;
            var title = Ui.Text(node.Title, 17f, done ? accent : Theme.Text, true);
            title.style.flexGrow = 1f;
            top.Add(title);
            top.Add(Ui.Text(LocalizationService.Get(done ? "mastery.status.done" : open ? "mastery.status.progress" : "mastery.status.locked"), 14f, done ? GameColors.Accent : ProfileMuted, done));
            box.Add(top);
            var goal = Ui.Text(node.Goal, 15f, Theme.Text);
            goal.style.whiteSpace = WhiteSpace.Normal;
            goal.style.marginTop = 3f;
            goal.style.flexGrow = 1f;
            box.Add(goal);

            var barRow = Ui.Row();
            barRow.style.alignItems = Align.Center;
            var bar = Ui.Box();
            bar.style.flexGrow = 1f;
            bar.style.height = 6f;
            bar.style.backgroundColor = GameColors.Background;
            Ui.Radius(bar, 3f);
            var fill = Ui.Box();
            fill.style.height = 6f;
            fill.style.width = Length.Percent(done ? 100f : 100f * current / Mathf.Max(1, node.Target));
            fill.style.backgroundColor = accent;
            Ui.Radius(fill, 3f);
            bar.Add(fill);
            barRow.Add(bar);
            var numbers = Ui.Text(done ? $"{node.Target}/{node.Target}" : $"{current}/{node.Target}", 14f, ProfileMuted, true);
            numbers.style.marginLeft = 6f;
            barRow.Add(numbers);
            box.Add(barRow);
            var reward = Ui.Text(string.Format(LocalizationService.Get("mastery.reward.label"), CharacterMastery.RewardText(node)), 14f, done ? GameColors.Warning : Theme.Text, done);
            reward.style.marginTop = 4f;
            reward.style.whiteSpace = WhiteSpace.Normal;
            box.Add(reward);
            if (!open && !done) box.tooltip = LocalizationService.Get("mastery.require_previous");
            return box;
        }

    }
}
