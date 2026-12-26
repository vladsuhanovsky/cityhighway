using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    internal static class CampaignMissionPanel
    {
        internal sealed class Progress
        {
            public readonly List<(int seat, int done, int remaining)> Companies =
                new List<(int seat, int done, int remaining)>();
            public int Completed { get; }
            public int Remaining { get; }
            public int Earned { get; }
            public bool Final { get; }

            public Progress(CampaignMission mission, Game game)
            {
                Final = game.Phase == GamePhase.GameOver && game.Result != null;
                // Competitive goals and medals belong to the human seat alone.
                // Live checks include already paid routes. Final counts use the actual ranking.
                foreach (var player in game.Players)
                {
                    if (!mission.Coop && player.Index != 0) continue;
                    int done, remaining;
                    if (Final)
                    {
                        var score = game.Result.Ranking.Single(s => s.PlayerIndex == player.Index);
                        done = score.CompletedContracts;
                        remaining = score.FailedContracts;
                    }
                    else
                    {
                        done = player.Contracts.Count(c => game.CheckContract(player.Index, c).Completed);
                        remaining = player.Contracts.Count - done;
                    }
                    Completed += done;
                    Remaining += remaining;
                    Companies.Add((player.Index, done, remaining));
                }
                Earned = Final ? mission.Medal(game) : 0;
            }
        }

        static Label Line(string text, int size, Color color, bool bold = false)
        {
            var label = Ui.Text(text, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 1;
            label.style.minWidth = 0;
            label.style.marginBottom = 3;
            return label;
        }

        static VisualElement Card(Color accent)
        {
            var box = MenuSkin.Card(10);
            box.style.backgroundColor = MenuSkin.Inset;
            box.style.borderLeftWidth = 3;
            box.style.borderLeftColor = accent;
            box.style.marginTop = 6;
            box.style.flexShrink = 0;
            return box;
        }

        static void Meter(VisualElement parent, int current, int target, Color color)
        {
            if (target <= 0) return;
            var track = Ui.Box();
            track.style.height = 6;
            track.style.backgroundColor = MenuSkin.Edge;
            track.style.marginTop = 3;
            track.style.marginBottom = 4;
            var fill = Ui.Box();
            fill.style.height = 6;
            fill.style.width = Length.Percent(Mathf.Clamp01((float)current / target) * 100);
            fill.style.backgroundColor = color;
            track.Add(fill);
            parent.Add(track);
        }

        static Color Tint(int tier) => tier == 3 ? Theme.Gold :
            tier == 2 ? new Color(.8f, .86f, .96f) : new Color(.95f, .64f, .38f);

        static VisualElement Medals(CampaignMission mission, Progress progress, int best)
        {
            int seats = mission.Coop ? mission.Seats : 1;
            var box = Ui.Column();
            box.name = "campaign-medal-steps";
            box.style.flexShrink = 0;
            box.style.marginTop = 6;
            box.Add(Line(mission.Coop ? T("Team contracts", "Контракты команды") :
                T("Your contracts", "Ваши контракты"), 15, Theme.Text, true));
            if (progress != null)
            {
                string open = progress.Final ? T("Failed", "Провалено") : T("In progress", "В работе");
                box.Add(Line(T($"Completed {progress.Completed} · {open} {progress.Remaining}",
                    $"Выполнено {progress.Completed} · {open} {progress.Remaining}"), 14, MenuSkin.Muted));
            }
            var tiers = Ui.Row();
            tiers.style.flexWrap = Wrap.Wrap;
            tiers.style.alignItems = Align.Stretch;
            for (int tier = 1; tier <= 3; tier++)
            {
                int target = (tier - 1) * seats;
                var card = Card(Tint(tier));
                card.name = "campaign-medal-tier-" + tier;
                card.style.flexBasis = 145;
                card.style.flexGrow = 1;
                card.style.flexShrink = 1;
                card.style.marginRight = 4;
                var title = Ui.Row();
                var icon = new MenuIcon(MenuIcon.Glyph.Trophy, 18f, Tint(tier));
                icon.style.marginRight = 6;
                title.Add(icon);
                title.Add(Line(MedalName(tier), 15, Tint(tier), true));
                card.Add(title);
                string requirement = tier == 1 ? T("Clear the mission", "Пройти миссию") :
                    progress == null ? T($"Contracts ≥ {target}", $"Контрактов ≥ {target}") :
                    T($"Completed {progress.Completed}/{target}", $"Выполнено {progress.Completed}/{target}");
                card.Add(Line(requirement, 13, Theme.Text));
                if (tier > 1 && progress != null)
                    Meter(card, progress.Completed, target, Tint(tier));
                if (tier == 3) card.Add(Line(T("No failed contracts", "Без провалов"), 13, Theme.Text));
                if (tier == best)
                    card.Add(Line(progress == null ? T("Personal best", "Личный рекорд") :
                        T("Earned", "Получено"), 13, GameColors.Success, true));
                tiers.Add(card);
            }
            box.Add(tiers);
            if (progress == null || !progress.Final)
            {
                string text = T("Medals require mission success.", "Для медали нужно пройти миссию.");
                if (progress != null && progress.Remaining > 0)
                    text += T(" Finish every accepted contract for gold.", " Для золота завершите все взятые контракты.");
                var hint = Line(text, 13, Theme.TextDim);
                hint.style.marginTop = 5;
                box.Add(hint);
            }
            return box;
        }

        internal static VisualElement Briefing(CampaignMission mission, int best) =>
            Medals(mission, null, best);

        static VisualElement Goals(CampaignMission mission, Game game)
        {
            var box = Card(Theme.Gold);
            box.name = "campaign-required";
            box.Add(Line(T("Mission objective", "Обязательная цель"), 14, MenuSkin.Muted, true));
            box.Add(Line(LiveGoal(mission, game), 17, Theme.Gold, true));
            if (mission.Coop)
            {
                box.Add(Line(T($"City orders {game.OrdersDone}/{game.OrdersTarget}",
                    $"Заказы города {game.OrdersDone}/{game.OrdersTarget}"), 15, Theme.Text));
                Meter(box, game.OrdersDone, game.OrdersTarget, GameColors.Success);
                var forecast = game.NextCrisis;
                var risk = forecast.AtLimit ? Theme.Danger : Theme.Gold;
                box.Add(Line(T($"Crisis {game.Crisis}/{game.CrisisMax} · Orders due {forecast.Due}",
                    $"Кризис {game.Crisis}/{game.CrisisMax} · Истекает заказов {forecast.Due}"), 15, risk, true));
                Meter(box, game.Crisis, game.CrisisMax, risk);
                var estimate = Line(forecast.Due == 0
                    ? T($"Next round · Crisis {forecast.Projected} before new events or deliveries.",
                        $"К началу следующего круга · Кризис {forecast.Projected} без учёта новых событий и доставок.")
                    : T($"If all due orders expire, crisis reaches {forecast.Projected} next round, before new events.",
                        $"Если просрочить все ближайшие заказы, к началу следующего круга кризис составит {forecast.Projected} без учёта новых событий."),
                    14, Theme.TextDim);
                estimate.name = "campaign-crisis-forecast";
                box.Add(estimate);
                if (mission.Goal == CampaignGoal.TeamCrisis && game.Crisis > mission.Target)
                    box.Add(Line(T($"Reduce crisis by at least {game.Crisis - mission.Target} before victory.",
                        $"До победы снизьте кризис минимум на {game.Crisis - mission.Target}."), 14, Theme.Gold, true));
            }
            else if (mission.Goal != CampaignGoal.Win)
            {
                int current = mission.CurrentAmount(game);
                Meter(box, current, mission.Target, GameColors.Success);
                box.Add(Line(current >= mission.Target ? T("Target met. You still need to win.",
                    "Порог достигнут. Для прохождения нужна победа.") :
                    T($"Still needed for the objective · {mission.Target - current}",
                        $"Осталось до цели · {mission.Target - current}"), 14, Theme.Text));
            }
            var note = Line(CampaignText.Briefing(mission), 14, MenuSkin.Muted);
            note.style.marginTop = 6;
            box.Add(note);
            return box;
        }

        static VisualElement Contributions(Game game, Progress progress)
        {
            var rows = Ui.Column();
            rows.style.flexShrink = 0;
            foreach (var (seat, done, remaining) in progress.Companies)
            {
                var player = game.Players[seat];
                var row = Card(Palette.PlayerColor(seat));
                row.name = "campaign-contribution-" + seat;
                row.Add(Line(player.Name, 15, Theme.Text, true));
                var open = progress.Final ? T("Failed", "Провалено") : T("In progress", "В работе");
                row.Add(Line(T($"Completed {done} · {open} {remaining}", $"Выполнено {done} · {open} {remaining}"), 14, Theme.Text));
                int pieces = player.Roads.Sum(r => r.Length);
                int bridges = player.Roads.Count(r => r.IsBridge);
                row.Add(Line(T($"Road pieces {pieces} · Bridges {bridges}",
                    $"Участки дорог {pieces} · Мосты {bridges}"), 13, Theme.TextDim));
                if (!progress.Final && seat == 0)
                    foreach (var contract in player.Contracts)
                    {
                        bool connected = game.CheckContract(seat, contract).Completed;
                        var status = connected ? T("Completed", "Выполнен") : T("In progress", "В работе");
                        row.Add(Line(status + " · " + GameTooltipText.ContractTitle(game.Map, contract),
                            13, connected ? GameColors.Success : Theme.Gold));
                    }
                rows.Add(row);
            }
            return rows;
        }

        internal static VisualElement Live(CampaignMission mission, Game game, Action close, out Action refresh)
        {
            var root = Ui.Column();
            root.style.flexShrink = 1;
            root.style.minHeight = 0;
            root.Add(Line(MissionTitle(mission) + " · " + MissionDetails(mission), 16, Theme.Gold, true));
            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            tabs.style.flexShrink = 0;
            root.Add(tabs);
            var scroll = new ScrollView(ScrollViewMode.Vertical) { name = "campaign-live-scroll" };
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            root.Add(scroll);
            int selected = 0;
            var choices = new List<Button>();
            void Render()
            {
                var offset = scroll.scrollOffset;
                scroll.Clear();
                if (selected == 0) scroll.Add(Goals(mission, game));
                else
                {
                    var progress = new Progress(mission, game);
                    scroll.Add(selected == 1 ? Medals(mission, progress, 0) : Contributions(game, progress));
                }
                scroll.scrollOffset = offset;
            }
            void Tab(string key, string caption)
            {
                int index = choices.Count;
                var tab = MenuSkin.Button(caption, () =>
                {
                    if (index == selected) return;
                    selected = index;
                    for (int i = 0; i < choices.Count; ++i) MenuSkin.SelectTab(choices[i], i == selected);
                    scroll.scrollOffset = Vector2.zero;
                    Render();
                }, ButtonKind.Secondary, 14f);
                tab.name = "gamepad-mission-" + key;
                tab.style.flexGrow = 1;
                tab.style.flexBasis = 110;
                tab.style.marginRight = 4;
                tab.style.marginTop = 4;
                MenuSkin.SelectTab(tab, index == selected);
                choices.Add(tab);
                tabs.Add(tab);
            }
            Tab("goals", T("Objectives", "Цели"));
            Tab("medals", T("Medals", "Медали"));
            Tab("company", mission.Coop ? T("Team", "Команда") : T("Contracts", "Контракты"));
            var back = MenuSkin.Button(T("Back to the match", "Вернуться к партии"), close, ButtonKind.Primary, 15);
            back.name = "gamepad-mission-back";
            back.style.marginTop = 8;
            back.style.flexShrink = 0;
            Ui.MarkBack(back, close);
            root.Add(back);
            refresh = Render;
            Render();
            return root;
        }

        internal static VisualElement Results(CampaignMission mission, Game game, bool saved)
        {
            var outcome = mission.Evaluate(game);
            var progress = new Progress(mission, game);
            var tint = !outcome.Passed || !saved ? Theme.Danger : GameColors.Success;
            var box = Card(tint);
            box.name = "campaign-result-summary";
            string title = MissionTitle(mission) + " · " + Result(outcome.Passed, saved);
            if (progress.Earned > 0) title += " · " + MedalName(progress.Earned);
            box.Add(Line(title, 16, tint, true));
            box.Add(Line(Debrief(mission, outcome), 14, Theme.Text));
            if (outcome.Passed) box.Add(Line(MedalFeedback(mission, game), 14, Theme.Gold));
            var details = Ui.Column();
            var toggle = MenuSkin.Button("", null, ButtonKind.Secondary, 14);
            toggle.name = "gamepad-mission-details";
            toggle.style.marginTop = 4;
            bool expanded = false;
            void Update()
            {
                if (expanded && details.childCount == 0)
                {
                    details.Add(Medals(mission, progress, progress.Earned));
                    details.Add(Contributions(game, progress));
                }
                toggle.text = expanded ? T("Hide details", "Свернуть подробности") :
                    mission.Coop ? T("Medals and team contributions  ›", "Медали и вклад команды  ›") :
                    T("Medals and contracts  ›", "Медали и контракты  ›");
                Ui.Show(details, expanded);
            }
            toggle.clicked += () => { expanded = !expanded; Update(); };
            Update();
            box.Add(toggle);
            box.Add(details);
            return box;
        }
    }
}
