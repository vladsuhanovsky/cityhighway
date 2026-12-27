using System;
using System.IO;
using System.Collections.Generic;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public sealed partial class MainMenuView
    {
        VisualElement _campaignBody;
        ScrollView _campaignScroll;
        string _campaignScrollOwner;

        internal enum MissionFilter { All, Playable, Improve, Locked }
        MissionFilter _missionFilter;
        string _missionQuery = "";
        bool _dailyExpanded, _campaignDaily;
        string _campaignStudyMission;
        string _campaignStudyOwner;

        internal static bool MatchesMission(MissionFilter filter, CampaignMenuPolicy.MissionState state,
            int medal, string description, string[] terms)
        {
            bool completed = state == CampaignMenuPolicy.MissionState.Completed;
            bool available = state == CampaignMenuPolicy.MissionState.Available;
            switch (filter)
            {
                case MissionFilter.Playable: if (!available && !completed) return false; break;
                case MissionFilter.Improve: if (!completed || medal >= 3) return false; break;
                case MissionFilter.Locked: if (completed || available) return false; break;
                case MissionFilter.All: break;
                default: return false;
            }
            return MenuSearchBar.Matches(description, terms);
        }

        internal static (int played, int bestIndex, long total) WeekSummary(int?[] scores)
        {
            int played = 0, best = -1;
            long total = 0;
            for (int i = 0; i < (scores?.Length ?? 0); i++)
            {
                if (!scores[i].HasValue) continue;
                if (best < 0 || scores[i].Value > scores[best].Value) best = i;
                total += scores[i].Value;
                played++;
            }
            return (played, best, total);
        }

        static string CampaignString(string key) => LocalizationService.Get("menu.campaign." + key);

        VisualElement BuildCampaign()
        {
            var page = Ui.Column();
            page.style.flexGrow = 1f;
            page.style.minHeight = 0f;
            page.Add(PageTitle(CampaignText.Title, () => ShowPage(Page.NewGame), MenuIcon.Glyph.Flag));
            _campaignBody = Ui.Column();
            _campaignBody.style.flexGrow = 1f;
            _campaignBody.style.flexShrink = 1f;
            _campaignBody.style.minHeight = 0f;
            page.Add(_campaignBody);
            return page;
        }

        static Label CampaignLabel(string text, int size, Color color, bool bold = false)
        {
            var label = Ui.Text(text, size, color, bold);
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        internal static VisualElement CampaignProgress(int completed, int[] medals)
        {
            var progress = Ui.Row();
            progress.name = "campaign-progress";
            progress.style.marginTop = 6;
            for (int i = 0; i < CampaignCatalog.All.Count; i++)
            {
                var mission = CampaignCatalog.All[i];
                var segment = Ui.Box();
                segment.name = "campaign-progress-" + mission.Id;
                segment.style.flexGrow = 1;
                segment.style.flexBasis = 0;
                segment.style.height = 7;
                if (i > 0) segment.style.marginLeft = mission.Coop != CampaignCatalog.All[i - 1].Coop ? 12 : 3;
                segment.style.backgroundColor = i < completed ? GameColors.Success : i == completed ? Theme.Gold : MenuSkin.Edge;
                segment.tooltip = CampaignText.MissionTitle(mission) + " · " +
                    (i < completed && medals != null && i < medals.Length ? CampaignText.MedalName(medals[i]) : CampaignText.StateTitle(CampaignMenuPolicy.State(mission.Id, completed)));
                progress.Add(segment);
            }
            return progress;
        }

        void RefreshCampaign()
        {
            if (_campaignBody == null) return;
            var profile = Profiles.Active;
            string owner = CampaignStorage.Owner(profile, true);
            float offset = owner != null && owner == _campaignScrollOwner && _campaignScroll != null
                ? _campaignScroll.scrollOffset.y : 0f;
            if (owner == null || owner != _campaignScrollOwner)
            {
                _missionQuery = "";
                _missionFilter = MissionFilter.All;
                _dailyExpanded = _campaignDaily = false;
                _campaignStudyMission = _campaignStudyOwner = null;
            }
            _campaignBody.Clear();
            _campaignScrollOwner = owner;
            _campaignScroll = null;
            if (!CampaignStorage.TryRead(owner, out int completed, out var medals))
            {
                _campaignBody.Add(CampaignLabel(CampaignText.T("Campaign progress could not be read. Check profile storage.", "Не удалось прочитать прогресс кампании. Проверьте сохранения профиля."), 16, Theme.Danger));
                var retry = MenuSkin.Button(CampaignString("retry"), RefreshCampaign, ButtonKind.Secondary, 15);
                retry.name = "gamepad-campaign-retry";
                _campaignBody.Add(retry);
                return;
            }
            var header = MenuSkin.Card(10f);
            header.style.flexShrink = 0;
            header.style.marginBottom = 8f;
            var identity = CampaignLabel(profile.name, 16, Theme.Text, true);
            identity.enableRichText = false;
            identity.style.flexShrink = 1;
            identity.style.minWidth = 0;
            identity.style.whiteSpace = WhiteSpace.NoWrap;
            identity.style.overflow = Overflow.Hidden;
            identity.style.textOverflow = TextOverflow.Ellipsis;
            identity.tooltip = profile.name;
            var summary = Ui.Row();
            summary.style.alignItems = Align.Center;
            summary.style.justifyContent = Justify.SpaceBetween;
            summary.Add(identity);
            var count = CampaignLabel(string.Format(CampaignString("progress"), completed, CampaignCatalog.All.Count), 15, Theme.Gold, true);
            count.style.flexShrink = 0;
            count.style.marginLeft = 10;
            summary.Add(count);
            header.Add(summary);
            header.Add(CampaignProgress(completed, medals));
            if (completed > 0)
            {
                var awards = Ui.Row();
                awards.name = "campaign-medals";
                awards.style.flexWrap = Wrap.Wrap;
                awards.style.marginTop = 6f;
                for (int tier = 3; tier >= 1; tier--)
                {
                    Color tint = tier == 3 ? Theme.Gold : tier == 2 ? new Color(.8f, .86f, .96f) : new Color(.95f, .64f, .38f);
                    var medal = Ui.Row();
                    medal.style.alignItems = Align.Center;
                    medal.style.marginRight = 16f;
                    medal.Add(new MenuIcon(MenuIcon.Glyph.Trophy, 18f, tint));
                    medal.Add(CampaignLabel($"  {CampaignText.MedalName(tier)} × {CampaignMenuPolicy.MedalCount(medals, completed, tier)}", 14, tint, true));
                    awards.Add(medal);
                }
                summary.Insert(1, awards);
                awards.style.marginTop = 0;
                awards.style.flexShrink = 1;
            }
            var shortcuts = Ui.Row();
            shortcuts.name = "campaign-shortcuts";
            shortcuts.style.flexWrap = Wrap.Wrap;
            shortcuts.style.marginTop = 6f;
            header.Add(shortcuts);
            _campaignBody.Add(header);

            string path = CampaignStorage.CheckpointPath(owner);
            bool slotExists = CampaignMenuPolicy.SlotExists(path);


            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.name = "campaign-mission-scroll";
            scroll.style.flexGrow = 1f;
            scroll.style.maxHeight = Length.Percent(100f);
            scroll.style.flexShrink = 1f;
            scroll.style.minHeight = 80f;
            Ui.StyleScroller(scroll);
            _campaignBody.Add(scroll);
            _campaignScroll = scroll;
            var missions = Ui.Column();
            missions.name = "campaign-missions";
            missions.style.flexShrink = 0;
            scroll.Add(missions);
            var dailyCard = DailyCard(scroll, owner, profile);
            scroll.Add(dailyCard);
            Button missionTab = null, dailyTab = null;
            float missionOffset = 0, dailyOffset = 0;
            void SelectPanel(bool daily, bool restore = true)
            {
                if (_campaignScroll != scroll) return;
                if (_campaignDaily) dailyOffset = scroll.scrollOffset.y;
                else missionOffset = scroll.scrollOffset.y;
                _campaignDaily = daily;
                Ui.Show(dailyCard, daily);
                Ui.Show(missions, !daily);
                void Mark(Button tab, bool active)
                {
                    tab.style.borderBottomWidth = 3;
                    tab.style.borderBottomColor = active ? Theme.Gold : MenuSkin.Edge;
                    tab.style.color = active ? Theme.Gold : Theme.Text;
                }
                Mark(missionTab, !daily);
                Mark(dailyTab, daily);
                if (restore) scroll.schedule.Execute(() =>
                {
                    if (_campaignScroll == scroll && _campaignDaily == daily)
                        scroll.scrollOffset = new Vector2(0, daily ? dailyOffset : missionOffset);
                });
            }
            Button Tab(string id, string label, bool daily)
            {
                var tab = MenuSkin.Button(label, () =>
                {
                    if (scroll != _campaignScroll || _homeDialogOpen || _page != Page.Campaign) return;
                    SelectPanel(daily);
                    if (!daily && _keyboardNavigation) missions.Q<TextField>()?.Focus();
                }, ButtonKind.Secondary, 15);
                tab.name = "campaign-jump-" + id;
                tab.style.marginRight = 6;
                tab.style.marginBottom = 3;
                shortcuts.Add(tab);
                return tab;
            }
            missionTab = Tab("search", CampaignString("missions"), false);
            dailyTab = Tab("daily", CampaignText.T("Daily match", "Партия дня"), true);
            SelectPanel(_campaignDaily, false);
            Action clearFilters = null;
            void Jump(string id, string label, VisualElement target, VisualElement focus)
            {
                var shortcut = MenuSkin.Button(label, () =>
                {
                    if (scroll != _campaignScroll || target.panel == null || _homeDialogOpen) return;
                    SelectPanel(false, false);
                    if (target.style.display.value == DisplayStyle.None) clearFilters?.Invoke();
                    scroll.schedule.Execute(() =>
                    {
                        if (scroll != _campaignScroll || !scroll.Contains(target) || _homeDialogOpen) return;
                        scroll.ScrollTo(target);
                        focus?.Focus();
                    });
                }, ButtonKind.Secondary, 14f);
                shortcut.name = "campaign-jump-" + id;
                shortcut.style.marginRight = 6f;
                shortcut.style.marginBottom = 3f;
                shortcuts.Add(shortcut);
            }

            if (slotExists)
            {
                var checkpoint = CampaignCheckpointCard(owner, completed, path);
                missions.Add(checkpoint);
                Jump("save", CampaignText.T("Saved mission", "Сохранение"), checkpoint,
                    checkpoint.Q<Button>("gamepad-campaign-resume") ?? checkpoint.Q<Button>("gamepad-campaign-recover"));
            }
            var results = new List<(VisualElement card, Button action,
                CampaignMenuPolicy.MissionState state, int medal, string text, bool coop)>();
            var chapterHeads = new Label[2];
            var filters = CampaignFilters(scroll, missions, results, chapterHeads);
            clearFilters = filters.reset;
            VisualElement grid = null;

            bool improvementLink = false;
            for (int i = 0; i < CampaignCatalog.All.Count; i++)
            {
                var mission = CampaignCatalog.All[i];
                bool chapterStart = i == 0 || mission.Coop != CampaignCatalog.All[i - 1].Coop;
                if (chapterStart)
                {
                    var chapter = Ui.SectionTitle(!mission.Coop ? CampaignText.T("I · Competitive missions", "I · Соревновательные миссии")
                        : CampaignText.T("II · Cooperative missions", "II · Кооперативные миссии"));
                    var tally = CampaignMenuPolicy.ChapterProgress(mission.Coop, completed, medals);
                    chapter.text += $"   ·   {tally.finished}/{tally.total}   ·   {CampaignText.MedalName(3)} × {tally.gold}";
                    chapter.style.whiteSpace = WhiteSpace.Normal;
                    chapter.style.marginTop = 3;
                    chapter.style.marginBottom = 5;
                    chapter.style.color = Theme.Gold;
                    chapter.style.backgroundColor = MenuSkin.Inset;
                    Ui.Padding(chapter, 5, 10);
                    chapterHeads[mission.Coop ? 1 : 0] = chapter;
                    missions.Add(chapter);
                    grid = Ui.Row();
                    grid.name = mission.Coop ? "campaign-coop-grid" : "campaign-classic-grid";
                    grid.style.flexWrap = Wrap.Wrap;
                    grid.style.alignItems = Align.Stretch;
                    grid.style.flexShrink = 0;
                    missions.Add(grid);
                }
                var state = CampaignMenuPolicy.State(mission.Id, completed);
                var card = MenuSkin.Card(9);
                card.name = "campaign-card-" + mission.Id;
                card.style.flexBasis = 560;
                card.style.flexGrow = 1;
                card.style.flexShrink = 1;
                card.style.minWidth = 0;
                card.style.marginRight = 5;
                card.style.marginLeft = 2;
                card.style.backgroundColor = MenuSkin.Surface;
                bool available = state == CampaignMenuPolicy.MissionState.Available;
                bool finished = state == CampaignMenuPolicy.MissionState.Completed;
                bool needsStudy = !ModeAccess.Open(profile, mission.Coop ? GameMode.Coop : GameMode.Classic);
                var accent = available ? Theme.Gold : finished ? GameColors.Success : MenuSkin.Edge;
                card.style.borderLeftWidth = 4;
                card.style.borderLeftColor = accent;
                card.style.marginBottom = 6;
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                var icon = new MenuIcon(available ? MenuIcon.Glyph.Flag :
                    state == CampaignMenuPolicy.MissionState.Completed ? MenuIcon.Glyph.Trophy : MenuIcon.Glyph.Book,
                    26f, state == CampaignMenuPolicy.MissionState.Locked ? Theme.TextDim : Theme.Gold);
                icon.style.marginRight = 12f;
                icon.style.flexShrink = 0f;
                row.Add(icon);
                var content = Ui.Column();
                content.style.flexGrow = 1f;
                content.style.flexShrink = 1f;
                content.style.minWidth = 0f;
                string status = CampaignText.StateTitle(state);
                if (finished) status += " · " + CampaignText.MedalName(medals[i]);
                else if (available && needsStudy) status = CampaignText.T("Training required", "Нужно обучение");
                var title = CampaignLabel($"{i + 1:00} · {CampaignText.MissionTitle(mission)}", 17,
                    available ? Theme.Gold : Theme.Text, true);
                content.Add(title);
                content.Add(CampaignLabel(CampaignText.MissionDetails(mission), 14, MenuSkin.Muted));
                content.Add(CampaignLabel(CampaignText.Goal(mission), 14, Theme.Text));
                row.Add(content);
                var actions = Ui.Column();
                actions.style.width = 146;
                actions.style.maxWidth = Length.Percent(40);
                actions.style.flexShrink = 0;
                actions.style.marginLeft = 6;
                var badge = CampaignLabel(status, 13, available || finished ? accent : MenuSkin.Muted, true);
                badge.style.unityTextAlign = TextAnchor.MiddleCenter;
                badge.style.marginBottom = 4;
                actions.Add(badge);
                // Inspect even locked missions, but never start them.
                var button = MenuSkin.Button(CampaignText.T("Briefing", "Брифинг"), () =>
                {
                    if (scroll == _campaignScroll) ShowCampaignBriefing(mission, owner);
                }, available ? ButtonKind.Primary : ButtonKind.Secondary, 14f);
                button.name = "gamepad-campaign-briefing-" + mission.Id;
                button.style.minHeight = 34;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.tooltip = CampaignText.MissionTitle(mission) + " · " + CampaignText.Goal(mission);
                actions.Add(button);
                row.Add(actions);
                card.Add(row);
                grid.Add(card);
                int medal = i < completed ? medals[i] : 0;
                string description = $"{i + 1:00} {mission.Ru} {mission.En} {CampaignText.MissionDetails(mission)} " +
                    $"{CampaignText.Goal(mission)} {CampaignText.StateTitle(state)} {CampaignText.MedalName(medal)}";
                results.Add((card, button, state, medal, description, mission.Coop));
                if (!improvementLink && i < completed && medals[i] < 3)
                {
                    improvementLink = true;
                    Jump("improve", CampaignText.T("Improve medal", "Улучшить медаль"), card, button);
                }
                if (chapterStart)
                    Jump(mission.Id, mission.Coop ? CampaignText.T("II · Co-op", "II · Кооператив")
                        : CampaignText.T("I · Competitive", "I · Соревнование"), card, button);
                if (available)
                    Jump("current", CampaignText.T($"Current mission · {i + 1}", $"Текущая миссия · {i + 1}"), card, button);
            }
            filters.apply();
            if (offset > 0) scroll.schedule.Execute(() =>
            {
                if (scroll == _campaignScroll && !_homeDialogOpen) scroll.scrollOffset = new Vector2(0, offset);
            });
        }

        (Action apply, Action reset) CampaignFilters(ScrollView scroll, VisualElement missions,
            List<(VisualElement card, Button action, CampaignMenuPolicy.MissionState state, int medal, string text, bool coop)> results,
            Label[] chapterHeads)
        {
            var filters = MenuSkin.Card(8f);
            filters.name = "campaign-filters";
            filters.style.marginBottom = 8f;
            filters.style.flexShrink = 0;
            missions.Add(filters);
            var choices = new List<(Button button, MissionFilter filter, string label)>();
            var empty = CampaignLabel(CampaignString("empty"), 15, MenuSkin.Muted);
            empty.name = "campaign-empty";
            Button reset = null;
            MenuSearchBar search = null;
            search = new MenuSearchBar("campaign-search", CampaignString("search"), _missionQuery, query =>
            {
                if (scroll != _campaignScroll) return;
                _missionQuery = query;
                ApplyFilters();
            });
            filters.Add(search);
            var options = Ui.Row();
            options.style.flexWrap = Wrap.Wrap;
            filters.Add(options);
            void Filter(MissionFilter value, string key)
            {
                var choice = MenuSkin.Button(CampaignString(key), () =>
                {
                    if (scroll != _campaignScroll) return;
                    _missionFilter = value;
                    ApplyFilters();
                }, ButtonKind.Secondary, 14f);
                choice.name = "gamepad-campaign-filter-" + key;
                choice.style.flexGrow = 1;
                choice.style.marginRight = 5;
                choice.style.marginBottom = 4;
                choices.Add((choice, value, CampaignString(key)));
                options.Add(choice);
            }
            Filter(MissionFilter.All, "all");
            Filter(MissionFilter.Playable, "unlocked");
            Filter(MissionFilter.Improve, "improve");
            Filter(MissionFilter.Locked, "locked");
            var input = search.Q<TextField>();
            Action clearFilters = () =>
            {
                _missionFilter = MissionFilter.All;
                _missionQuery = "";
                if (input.value != "") input.value = "";
                ApplyFilters();
            };
            reset = MenuSkin.Button(CampaignString("reset"), () =>
            {
                if (scroll != _campaignScroll) return;
                clearFilters();
                input.Focus();
            }, ButtonKind.Ghost, 14);
            reset.name = "gamepad-campaign-reset";
            options.Add(reset);
            filters.Add(empty);
            input.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (scroll != _campaignScroll || (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)) return;
                evt.StopPropagation();
                foreach (var result in results)
                {
                    if (result.card.style.display.value == DisplayStyle.None) continue;
                    result.action.Focus();
                    scroll.ScrollTo(result.card);
                    return;
                }
                reset.Focus();
            }, TrickleDown.TrickleDown);

            void ApplyFilters()
            {
                var terms = MenuSearchBar.Terms(_missionQuery);
                int classic = 0, coop = 0;
                foreach (var result in results)
                {
                    bool show = MatchesMission(_missionFilter, result.state, result.medal, result.text, terms);
                    Ui.Show(result.card, show);
                    if (!show) continue;
                    if (result.coop) coop++; else classic++;
                }
                if (chapterHeads[0] != null) Ui.Show(chapterHeads[0], classic > 0);
                if (chapterHeads[1] != null) Ui.Show(chapterHeads[1], coop > 0);
                foreach (var (choice, value, label) in choices)
                {
                    bool selected = value == _missionFilter;
                    choice.text = selected ? "✓ " + label : label;
                    choice.style.color = selected ? Theme.Gold : Theme.Text;
                    choice.style.borderBottomWidth = 3;
                    choice.style.borderBottomColor = selected ? Theme.Gold : MenuSkin.Edge;
                }
                search.Count(classic + coop, results.Count);
                Ui.Show(empty, classic + coop == 0);
                Ui.SetEnabled(reset, _missionFilter != MissionFilter.All || _missionQuery.Length > 0);
            }

            return (ApplyFilters, clearFilters);
        }

        VisualElement DailyCard(ScrollView scroll, string owner, PlayerProfile profile)
        {
            var daily = new DailyMatch(DateTimeOffset.UtcNow, owner);
            var dailyCard = MenuSkin.Card(12f);
            dailyCard.style.marginBottom = 10;
            dailyCard.style.flexShrink = 0;
            dailyCard.name = "daily-match";
            string city = Array.Find(GameSetup.Maps, m => m.Path == daily.MapPath).DisplayTitle;
            dailyCard.Add(CampaignLabel(CampaignText.T($"Daily match · {city} · {daily.Day} UTC",
                $"Партия дня · {city} · {daily.Day} UTC"), 17, Theme.Gold, true));
            bool readable = daily.Read(out var best);
            string score = !readable ? CampaignText.T("Score unavailable", "Рекорд недоступен") :
                best.HasValue ? CampaignText.T($"Personal best: {best}", $"Личный рекорд: {best}") :
                CampaignText.T("No attempts yet", "Попыток пока нет");
            var preview = new CityDiagram { name = "campaign-daily-city" };
            preview.ShowCity(daily.MapPath, _previewMaps);
            dailyCard.Add(preview);
            dailyCard.Add(CampaignLabel(CampaignText.T(
                $"Beat two bots on the same deal. Unlimited retries. Local score only. {score}",
                $"Обыграйте двух ботов на одной раздаче. Попытки без ограничений. Только местный зачёт. {score}"), 14, Theme.TextDim));
            var dailyActions = Ui.Row();
            dailyActions.style.flexWrap = Wrap.Wrap;
            dailyActions.style.marginTop = 6f;
            bool classicOpen = ModeAccess.Open(profile, GameMode.Classic);
            if (!classicOpen)
            {
                dailyCard.Add(CampaignLabel(CampaignText.T(
                    "Unlock Competitive to play today's deal or practice previous days.",
                    "Для партии дня и прошлых раздач откройте «Соревнование»."), 16, Theme.Gold, true));
                dailyCard.Add(LearningSteps.Build(profile, GameMode.Classic));
            }
            var playDaily = MenuSkin.Button(classicOpen ? CampaignText.T("Play daily match", "Сыграть партию дня")
                : ModeAccess.Step(profile, GameMode.Classic), () =>
            {
                if (_campaignScroll != scroll || _page != Page.Campaign || _homeDialogOpen || !_campaignDaily) return;
                if (CampaignStorage.Owner(Profiles.Active) != owner ||
                    new DailyMatch(DateTimeOffset.UtcNow, owner).Day != daily.Day)
                {
                    RefreshCampaign();
                    return;
                }
                if (!ModeAccess.Open(Profiles.Active, GameMode.Classic))
                {
                    StudyFromCampaign(GameMode.Classic, owner);
                    return;
                }
                _app.StartGame(daily.Create(Profiles.Active.name, _setup.sound));
            }, ButtonKind.Primary, 16f);
            playDaily.name = "gamepad-daily-play";
            playDaily.style.flexGrow = 1;
            playDaily.style.whiteSpace = WhiteSpace.Normal;
            playDaily.style.marginRight = 6f;
            dailyActions.Add(playDaily);
            var history = Ui.Column();
            history.style.flexShrink = 0;
            history.style.marginTop = 8;
            Button toggle = null;
            void ShowWeek(bool expanded)
            {
                if (_campaignScroll != scroll) return;
                _dailyExpanded = expanded;
                history.Clear();
                toggle.text = CampaignString(expanded ? "hide_week" : "show_week");
                if (!expanded) return;
                if (CampaignStorage.Owner(Profiles.Active) != owner) { RefreshCampaign(); return; }
                history.Add(CampaignLabel(CampaignText.T("Practice past deals without changing your records.",
                    "Прошлые раздачи можно переиграть без изменения рекордов."), 13, Theme.TextDim));
                var scores = daily.Week();
                var pointsByDay = Array.ConvertAll(scores, s => s.readable ? s.score : null);
                var week = WeekSummary(pointsByDay);
                if (week.played > 0)
                {
                    var bestDay = scores[week.bestIndex].match;
                    var summaryLine = string.Format(CampaignString("week_summary"), week.played,
                        scores.Length, week.total / (double)week.played, bestDay.Day, pointsByDay[week.bestIndex]);
                    var caption = CampaignLabel(summaryLine, 14, Theme.Gold, true);
                    caption.name = "daily-summary";
                    history.Add(caption);
                }
                else if (Array.TrueForAll(scores, s => s.readable))
                    history.Add(CampaignLabel(CampaignString("no_scores"), 14, MenuSkin.Muted));
                var days = WeekRow();
                history.Add(days);
                for (int i = 0; i < scores.Length; i++)
                {
                    var (match, ok, points) = scores[i];
                    var map = Array.Find(GameSetup.Maps, m => m.Path == match.MapPath);
                    string value = !ok ? CampaignText.T("Read error", "Ошибка чтения") :
                        points?.ToString() ?? CampaignText.T("No score", "Нет результата");
                    Button practice = null;
                    if (i > 0)
                    {
                        practice = MenuSkin.Button(CampaignText.T("Practice", "Тренировка"), () =>
                        {
                            if (_campaignScroll != scroll || _page != Page.Campaign || _homeDialogOpen || !_campaignDaily) return;
                            var current = Profiles.Active;
                            var now = DateTimeOffset.UtcNow;
                            var archive = match.Archive(now, CampaignStorage.Owner(current));
                            if (archive == null || new DailyMatch(now, owner).Day != daily.Day)
                            {
                                RefreshCampaign();
                                return;
                            }
                            if (!ModeAccess.Open(current, GameMode.Classic))
                            {
                                StudyFromCampaign(GameMode.Classic, owner);
                                return;
                            }
                            _app.StartGame(archive.Create(current.name, _setup.sound));
                        }, ButtonKind.Secondary, 13f);
                        practice.name = "daily-practice-" + match.Day;
                        Ui.SetEnabled(practice, classicOpen);
                    }
                    days.Add(WeekTile(i, match.Day, map.DisplayTitle, value, i == week.bestIndex, practice));
                }
            }
            toggle = MenuSkin.Button("", () => ShowWeek(!_dailyExpanded), ButtonKind.Ghost, 14f);
            toggle.name = "daily-history";
            dailyActions.Add(toggle);
            dailyCard.Add(dailyActions);
            ShowWeek(_dailyExpanded);
            dailyCard.Add(history);
            return dailyCard;
        }

        internal static VisualElement WeekRow()
        {
            var days = Ui.Row();
            days.name = "daily-days";
            days.style.flexWrap = Wrap.Wrap;
            days.style.alignItems = Align.Stretch;
            days.style.marginTop = 8;
            days.style.flexShrink = 0;
            return days;
        }

        internal static VisualElement WeekTile(int index, string day, string city, string value, bool best, Button practice)
        {
            // Let the labels determine the tile height. A growing result label in a
            // wrapped ScrollView can push the action outside its own row.
            var tile = MenuSkin.Card(10);
            tile.name = "daily-day-" + index;
            tile.style.backgroundColor = MenuSkin.Inset;
            tile.style.flexBasis = 174;
            tile.style.flexGrow = 1;
            tile.style.flexShrink = 1;
            tile.style.marginRight = 5;
            tile.style.marginBottom = 6;
            tile.style.borderTopWidth = 3;
            tile.style.borderTopColor = best ? Theme.Gold : index == 0 ? GameColors.Success : MenuSkin.Edge;
            var date = Ui.Row();
            date.style.alignItems = Align.Center;
            date.style.justifyContent = Justify.SpaceBetween;
            date.style.minHeight = 21;
            date.Add(CampaignLabel(day, 14, MenuSkin.Muted, true));
            if (best) date.Add(new MenuIcon(MenuIcon.Glyph.Trophy, 18, Theme.Gold));
            tile.Add(date);
            var title = CampaignLabel(city, 17, index == 0 ? Theme.Gold : Theme.Text, true);
            title.style.marginTop = 4;
            tile.Add(title);
            var result = CampaignLabel(value, 15, best ? Theme.Gold : MenuSkin.Muted, true);
            result.name = "daily-score-" + index;
            result.style.marginTop = 4;
            result.style.marginBottom = 10;
            tile.Add(result);
            VisualElement action = practice;
            if (action == null)
            {
                var today = CampaignLabel(CampaignText.T("Today · UTC", "Сегодня · UTC"), 14, Theme.Gold, true);
                today.style.unityTextAlign = TextAnchor.MiddleCenter;
                action = today;
            }
            action.style.minHeight = 38;
            action.style.flexShrink = 0;
            action.style.whiteSpace = WhiteSpace.Normal;
            tile.Add(action);
            return tile;
        }

        VisualElement CampaignCheckpointCard(string owner, int completed, string path)
        {
            var checkpoint = SaveSystem.LoadCampaign(owner);
            var mission = CampaignCatalog.Find(checkpoint?.setup?.campaignMission);
            bool resumable = CampaignCheckpointReview.Supported(checkpoint, owner, CampaignStorage.Owner(Profiles.Active), completed);
            var card = MenuSkin.Card(10f);
            card.name = "campaign-checkpoint-card";
            card.style.marginBottom = 8f;
            card.Add(CampaignLabel(resumable ? CampaignText.T("Saved mission: ", "Сохранённая миссия: ") + CampaignText.MissionTitle(mission) +
                "  ·  " + CampaignCheckpointReview.TimeLine(checkpoint)
                : CampaignText.T("Campaign checkpoint unavailable. Recover or explicitly discard it before starting a mission.",
                    "Сохранение кампании недоступно. Восстановите или явно удалите его перед запуском миссии."), 14, resumable ? Theme.Text : Theme.Danger, true));
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            if (resumable)
            {
                var mode = mission.Coop ? GameMode.Coop : GameMode.Classic;
                bool canPlay = ModeAccess.Open(Profiles.Active, mode);
                if (!canPlay) card.Add(LearningSteps.Build(Profiles.Active, mode));
                var resume = MenuSkin.Button(canPlay ? CampaignText.T("Continue", "Продолжить") :
                    ModeAccess.Step(Profiles.Active, mode), () =>
                {
                    if (_page != Page.Campaign || _homeDialogOpen || !_campaignBody.Contains(card)) return;
                    if (!CampaignStorage.TryRead(owner, out int current)) { RefreshCampaign(); return; }
                    var fresh = SaveSystem.LoadCampaign(owner);
                    if (!CampaignCheckpointReview.Supported(fresh, owner, CampaignStorage.Owner(Profiles.Active), current) ||
                        fresh.matchId != checkpoint.matchId || fresh.game.turnNumber != checkpoint.game.turnNumber ||
                        fresh.setup.campaignMission != mission.Id || ModeAccess.Open(Profiles.Active, mode) != canPlay)
                    {
                        RefreshCampaign();
                        return;
                    }
                    if (canPlay) _app.ContinueGame(fresh);
                    else StudyFromCampaign(mode, owner);
                }, ButtonKind.Primary, 14f);
                resume.name = "gamepad-campaign-resume";
                row.Add(resume);
            }
            var review = MenuSkin.Button(File.Exists(SaveFileStorage.BackupPath(path))
                ? CampaignText.T("Compare saves", "Сравнить копии")
                : CampaignText.T("Checkpoint details", "Подробности"),
                () => ConfirmCampaignSlotAction(owner, true), ButtonKind.Secondary, 14f);
            review.name = "gamepad-campaign-recover";
            review.style.marginLeft = 6f;
            row.Add(review);
            var discard = MenuSkin.Button(CampaignText.T("Discard checkpoint", "Удалить сохранение"),
                () => ConfirmCampaignSlotAction(owner, false), ButtonKind.Ghost, 13f);
            discard.name = "gamepad-campaign-discard";
            discard.style.marginLeft = 6f;
            row.Add(discard);
            card.Add(row);
            return card;
        }

        void StudyFromCampaign(GameMode mode, string owner, string missionId = null)
        {
            if (_page != Page.Campaign || owner != CampaignStorage.Owner(Profiles.Active)) return;
            if (_homeDialogOpen) CloseHomeDialog(false);
            if (ModeAccess.Ready(Profiles.Active, mode))
            {
                TrainOrStudy(mode);
                return;
            }
            _campaignStudyOwner = owner;
            _campaignStudyMission = missionId;
            ShowPlayerBook(PlayerBookView.LessonPage(mode));
        }

        void ReturnToCampaign(bool restore)
        {
            string owner = _campaignStudyOwner;
            string missionId = _campaignStudyMission;
            _campaignStudyOwner = _campaignStudyMission = null;
            if (!restore || _page != Page.Campaign) return;
            RefreshCampaign();
            if (owner == null || owner != CampaignStorage.Owner(Profiles.Active)) return;
            if (missionId != null) ShowCampaignBriefing(CampaignCatalog.Find(missionId), owner);
        }

        bool CampaignDialogActive(VisualElement card) =>
            _page == Page.Campaign && _homeDialogOpen && card != null && card.parent == _overlay;

        void ReloadCampaign(bool showCheckpoint = false)
        {
            if (_page != Page.Campaign) return;
            CloseHomeDialog(false);
            if (showCheckpoint) _campaignDaily = false;
            RefreshCampaign();
            var scroll = _campaignScroll;
            _campaignBody.schedule.Execute(() =>
            {
                if (_page != Page.Campaign || _homeDialogOpen || scroll != _campaignScroll) return;
                var checkpoint = _campaignBody.Q("campaign-checkpoint-card");
                if (showCheckpoint && checkpoint != null && scroll != null)
                {
                    scroll.ScrollTo(checkpoint);
                    // Never put focus on deletion when the file is unreadable.
                    var action = checkpoint.Q<Button>("gamepad-campaign-resume") ??
                        checkpoint.Q<Button>("gamepad-campaign-recover") ?? _campaignBody.Q<Button>("campaign-jump-save");
                    action?.Focus();
                    return;
                }
                var target = _campaignBody.Q<Button>("campaign-jump-save") ??
                    _campaignBody.Q<Button>("campaign-jump-current") ?? _campaignBody.Q<Button>();
                target?.Focus();
            });
        }

        VisualElement CampaignModal(string title)
        {
            _overlay.Clear();
            var card = MenuSkin.Card(18f);
            card.pickingMode = PickingMode.Position;
            card.style.width = 760f;
            card.style.minHeight = 0f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.maxHeight = Length.Percent(88f);
            card.style.backgroundColor = MenuSkin.Surface;
            var heading = CampaignLabel(title, 21, Theme.Gold, true);
            heading.style.marginBottom = 10f;
            card.Add(heading);
            _overlay.Add(card);
            Ui.Show(_overlay, true);
            return card;
        }

        public void OpenResultBriefing(string id, string owner)
        {
            var mission = CampaignCatalog.Find(id);
            if (mission != null && CampaignStorage.ValidOwner(owner) && owner == CampaignStorage.Owner(Profiles.Active))
                ShowCampaignBriefing(mission, owner);
        }

        void ShowCampaignBriefing(CampaignMission mission, string owner, string focusName = null)
        {
            if (_page != Page.Campaign || mission == null) return;
            if (owner != CampaignStorage.Owner(Profiles.Active)) { ReloadCampaign(); return; }
            int index = CampaignCatalog.Index(mission.Id);
            if (index < 0) return;
            if (!_homeDialogOpen)
            {
                var origin = _campaignBody.Q<Button>("gamepad-campaign-briefing-" + mission.Id);
                if (!BeginMenuDialog(origin, Page.Campaign)) return;
            }
            else if (_overlay.Q("campaign-briefing") == null) return;

            var card = CampaignModal($"{index + 1:00} · {CampaignText.MissionTitle(mission)}");
            card.name = "campaign-briefing";
            var pages = Ui.Row();
            pages.style.alignItems = Align.Center;
            pages.style.marginBottom = 6;
            pages.style.flexShrink = 0;
            Button Link(int step, string key)
            {
                int next = index + step;
                bool valid = next >= 0 && next < CampaignCatalog.All.Count;
                string id = "gamepad-campaign-" + key;
                var link = MenuSkin.Button(CampaignString(key), () =>
                {
                    if (valid && CampaignDialogActive(card))
                        ShowCampaignBriefing(CampaignCatalog.All[next], owner, id);
                }, ButtonKind.Secondary, 14f);
                link.name = id;
                link.style.flexGrow = 1;
                link.style.flexBasis = 0;
                link.style.whiteSpace = WhiteSpace.Normal;
                if (valid) link.tooltip = CampaignText.MissionTitle(CampaignCatalog.All[next]);
                Ui.SetEnabled(link, valid);
                return link;
            }
            pages.Add(Link(-1, "previous"));
            var position = CampaignLabel($"{index + 1} / {CampaignCatalog.All.Count}", 15, Theme.Gold, true);
            Ui.Padding(position, 0, 12);
            pages.Add(position);
            pages.Add(Link(1, "next"));
            card.Add(pages);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1f;
            scroll.style.minHeight = 0f;
            Ui.StyleScroller(scroll);
            scroll.name = "campaign-briefing-scroll";
            scroll.Add(CampaignLabel(CampaignText.MissionDetails(mission), 14, MenuSkin.Muted));
            var map = new CityDiagram { name = "campaign-city-diagram" };
            map.ShowCity(mission.Map, _previewMaps);
            scroll.Add(map);
            scroll.Add(CampaignLabel(CampaignText.Briefing(mission), 16, Theme.Text));
            var goalPanel = MenuSkin.Card(10);
            goalPanel.style.marginTop = 8;
            goalPanel.style.backgroundColor = MenuSkin.Inset;
            goalPanel.style.borderLeftWidth = 4;
            goalPanel.style.borderLeftColor = Theme.Gold;
            goalPanel.Add(Ui.SectionTitle(CampaignText.T("Mandatory goal", "Обязательная цель")));
            var goal = CampaignLabel(CampaignText.Goal(mission), 17, Theme.Gold, true);
            goal.name = "campaign-briefing-goal";
            goalPanel.Add(goal);
            scroll.Add(goalPanel);
            bool readable = CampaignStorage.TryRead(owner, out int completed, out var medals);
            scroll.Add(CampaignMissionPanel.Briefing(mission, readable && index < completed ? medals[index] : 0));
            scroll.Add(Ui.SectionTitle(CampaignText.T("Starting conditions", "Стартовые условия")));
            scroll.Add(CampaignLabel(CampaignText.StartingRules(mission), 14, Theme.Text));
            card.Add(scroll);
            bool slot = readable && CampaignMenuPolicy.SlotExists(CampaignStorage.CheckpointPath(owner));
            bool launch = readable && CampaignMenuPolicy.CanLaunch(mission.Id, completed, slot, owner, CampaignStorage.Owner(Profiles.Active));
            var state = CampaignMenuPolicy.State(mission.Id, completed);
            var mode = mission.Coop ? GameMode.Coop : GameMode.Classic;
            var nextAction = readable ? CampaignMenuPolicy.NextAction(mission, completed, slot, owner,
                CampaignStorage.Owner(Profiles.Active), Profiles.Active) : CampaignMenuPolicy.BriefingAction.Unavailable;
            launch &= nextAction == CampaignMenuPolicy.BriefingAction.Launch;
            bool study = nextAction == CampaignMenuPolicy.BriefingAction.Exercises ||
                nextAction == CampaignMenuPolicy.BriefingAction.Training;
            string note = !readable ? CampaignText.T("Progress unavailable.", "Прогресс недоступен.")
                : slot ? CampaignText.T("Resolve the current checkpoint first.", "Сначала продолжите или удалите текущее сохранение.")
                : state == CampaignMenuPolicy.MissionState.Locked ? CampaignText.T("Complete the previous missions first.", "Сначала завершите предыдущие миссии.")
                : study ? CampaignText.T($"Unlock {ModeTabs.Title(mode)} for this mission.",
                    $"Для этой миссии откройте режим «{ModeTabs.Title(mode)}».") : CampaignText.StateTitle(state);
            var status = CampaignLabel(note, 15, study || slot ? Theme.Gold : MenuSkin.Muted, true);
            status.style.marginTop = status.style.marginBottom = 6;
            card.Add(status);
            if (study)
            {
                card.Add(LearningSteps.Build(Profiles.Active, mode));
                var learn = MenuSkin.Button(ModeAccess.Step(Profiles.Active, mode), () =>
                {
                    if (!CampaignDialogActive(card)) return;
                    if (!CampaignStorage.TryRead(owner, out int now) ||
                        CampaignMenuPolicy.NextAction(mission, now,
                            CampaignMenuPolicy.SlotExists(CampaignStorage.CheckpointPath(owner)), owner,
                            CampaignStorage.Owner(Profiles.Active), Profiles.Active) != nextAction)
                    {
                        ReloadCampaign();
                        return;
                    }
                    StudyFromCampaign(mode, owner, mission.Id);
                }, ButtonKind.Primary, 16);
                learn.name = "gamepad-campaign-learn";
                learn.style.whiteSpace = WhiteSpace.Normal;
                learn.style.marginTop = 6;
                card.Add(learn);
            }
            if (slot)
            {
                var checkpoint = MenuSkin.Button(CampaignString("to_save"), () =>
                {
                    if (!CampaignDialogActive(card)) return;
                    ReloadCampaign(true);
                }, ButtonKind.Secondary, 14f);
                checkpoint.name = "gamepad-campaign-to-save";
                card.Add(checkpoint);
            }
            if (readable && !slot && state == CampaignMenuPolicy.MissionState.Locked &&
                completed >= 0 && completed < CampaignCatalog.All.Count)
            {
                var currentMission = CampaignCatalog.All[completed];
                string nextTitle = CampaignText.MissionTitle(currentMission);
                var jump = MenuSkin.Button(CampaignText.T($"Current mission · {nextTitle}", $"Текущая миссия · {nextTitle}"),
                    () => { if (CampaignDialogActive(card)) ShowCampaignBriefing(currentMission, owner); }, ButtonKind.Secondary, 14f);
                jump.name = "gamepad-campaign-current-briefing";
                jump.style.whiteSpace = WhiteSpace.Normal;
                card.Add(jump);
            }
            var start = MenuSkin.Button(state == CampaignMenuPolicy.MissionState.Completed ? CampaignText.T("Replay mission", "Повторить миссию")
                : CampaignText.T("Start mission", "Начать миссию"), () =>
            {
                if (!CampaignDialogActive(card)) return;
                if (!CampaignStorage.TryRead(owner, out int current) ||
                    !CampaignMenuPolicy.CanLaunch(mission.Id, current, CampaignMenuPolicy.SlotExists(CampaignStorage.CheckpointPath(owner)),
                        owner, CampaignStorage.Owner(Profiles.Active)))
                {
                    ReloadCampaign();
                    return;
                }
                if (!ModeAccess.Open(Profiles.Active, mode))
                {
                    ShowCampaignBriefing(mission, owner);
                    return;
                }
                _app.StartGame(mission.CreateSetup(Profiles.Active.name, owner, _setup.sound));
            }, ButtonKind.Primary, 16f);
            start.name = "gamepad-campaign-start";
            Ui.SetEnabled(start, launch);
            Ui.Show(start, launch);
            card.Add(start);
            void Back() { if (CampaignDialogActive(card)) CloseHomeDialog(true); }
            var close = MenuSkin.Button(CampaignText.T("Back", "Назад"), Back, ButtonKind.Ghost, 14f);
            close.name = "gamepad-campaign-briefing-back";
            close.style.marginTop = 6;
            Ui.MarkBack(close, Back);
            card.Add(close);
            var focus = focusName == null ? null : card.Q<Button>(focusName);
            if (focus == null || !focus.enabledSelf)
                focus = focusName != null ? close : launch ? start : card.Q<Button>("gamepad-campaign-learn")
                    ?? card.Q<Button>("gamepad-campaign-to-save")
                    ?? card.Q<Button>("gamepad-campaign-current-briefing") ?? close;
            card.schedule.Execute(() => { if (CampaignDialogActive(card)) focus.Focus(); });
        }

        void ConfirmCampaignSlotAction(string owner, bool recover)
        {
            var origin = _campaignBody.Q<Button>(recover ? "gamepad-campaign-recover" : "gamepad-campaign-discard");
            if (origin == null || owner != CampaignStorage.Owner(Profiles.Active) ||
                !BeginMenuDialog(origin, Page.Campaign)) return;
            var card = CampaignModal(recover ? CampaignText.T("Mission checkpoints", "Сохранения миссии")
                : CampaignText.T("Delete campaign checkpoint?", "Удалить сохранение кампании?"));
            card.name = "campaign-slot-review";
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.minHeight = 0;
            scroll.style.flexShrink = 1;
            Ui.StyleScroller(scroll);
            card.Add(scroll);
            SaveFileStorage.CampaignSlot slot = null;
            SaveFileStorage.Recovery preview = null;
            bool hasBackup = false;
            try
            {
                string path = CampaignStorage.CheckpointPath(owner);
                if (!CampaignStorage.TryRead(owner, out int completed))
                    throw new InvalidDataException("Progress unavailable.");
                var captured = new SaveFileStorage.CampaignSlot(path, owner);
                var current = CampaignCheckpointReview.Read(path, owner, completed);
                string backupPath = SaveFileStorage.BackupPath(path);
                hasBackup = File.Exists(backupPath);
                var backup = CampaignCheckpointReview.Read(backupPath, owner, completed);
                var copies = Ui.Row();
                copies.style.flexWrap = Wrap.Wrap;
                copies.style.alignItems = Align.Stretch;
                copies.style.flexShrink = 0;
                copies.Add(current.Card(false));
                if (hasBackup) copies.Add(backup.Card(true));
                scroll.Add(copies);
                string difference = CampaignCheckpointReview.Difference(current, backup);
                if (recover && difference != null)
                    scroll.Add(CampaignLabel(difference, 15, Theme.Gold, true));
                if (!captured.Current(CampaignStorage.Owner(Profiles.Active)))
                    throw new InvalidDataException("Checkpoint changed.");
                slot = captured;
                if (!recover)
                    scroll.Add(CampaignLabel(CampaignText.T(
                        "The mission checkpoint and any backup will be deleted. Completed missions and medals are kept.",
                        "Текущее сохранение и резервная копия будут удалены. Пройденные миссии и медали сохранятся."), 15, Theme.Gold, true));
                else if (backup.Available)
                {
                    var request = new SaveFileStorage.Recovery(path, owner);
                    if (!slot.Current(CampaignStorage.Owner(Profiles.Active)))
                        throw new InvalidDataException("Checkpoint changed.");
                    scroll.Add(CampaignLabel(CampaignText.T(
                        "Restore replaces the current checkpoint with the backup. The original file is archived first.",
                        "Восстановление заменит текущее сохранение резервной копией. Исходный файл останется в архиве."), 14, Theme.TextDim));
                    preview = request;
                }
            }
            catch (Exception ex)
            {
                slot = null;
                Debug.LogWarning("Campaign review: " + ex.Message);
                scroll.Add(CampaignLabel(CampaignText.T("Cannot verify saves. Reopen this window to try again.",
                    "Не удалось проверить сохранения. Откройте окно повторно."), 15, Theme.Danger));
            }
            var actions = Ui.Row();
            actions.style.marginTop = 10;
            actions.style.flexShrink = 0;
            card.Add(actions);
            var confirm = MenuSkin.Button(recover ? CampaignText.T("Restore backup", "Восстановить копию") : CampaignText.T("Delete", "Удалить"), () =>
            {
                try
                {
                    if (!CampaignDialogActive(card)) return;
                    if (owner != CampaignStorage.Owner(Profiles.Active) || !CampaignStorage.ValidOwner(owner))
                        throw new InvalidOperationException("Campaign profile changed.");
                    if (slot == null || !slot.Current(owner)) throw new InvalidDataException("Checkpoint changed.");
                    if (recover)
                    {
                        if (!CampaignStorage.TryRead(owner, out int completed)) throw new InvalidDataException("Progress unavailable.");
                        preview.ApplyCampaign(CampaignStorage.Owner(Profiles.Active), completed);
                    }
                    else slot.Discard(CampaignStorage.Owner(Profiles.Active));
                    ReloadCampaign(recover);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Campaign slot: " + ex.Message);
                    var error = CampaignModal(CampaignText.T("Campaign operation failed", "Операция с кампанией не выполнена"));
                    error.Add(CampaignLabel(CampaignText.T("The checkpoint may have changed. Check storage and the active profile, then review the files again.", "Сохранение могло измениться. Проверьте доступ к файлам и профиль, затем заново сравните копии."), 15, Theme.Danger));
                    var close = MenuSkin.Button(CampaignText.T("Close", "Закрыть"),
                        () => { if (CampaignDialogActive(error)) ReloadCampaign(); }, ButtonKind.Secondary, 14f);
                    error.Add(close);
                    error.schedule.Execute(() => { if (CampaignDialogActive(error)) close.Focus(); });
                }
            }, ButtonKind.Secondary, 14f);
            confirm.name = "gamepad-campaign-confirm";
            confirm.SetEnabled(slot != null && (!recover || preview != null));
            confirm.style.flexGrow = 1;
            if (!recover || hasBackup) actions.Add(confirm);
            void Cancel()
            {
                if (CampaignDialogActive(card)) CloseHomeDialog(true);
            }
            var cancel = MenuSkin.Button(recover ? CampaignText.T("Back", "Назад") : CampaignText.T("Cancel", "Отмена"),
                Cancel, ButtonKind.Ghost, 14f);
            Ui.MarkBack(cancel, Cancel);
            cancel.style.flexGrow = 1;
            cancel.style.marginLeft = 5;
            actions.Add(cancel);
            cancel.name = "gamepad-campaign-cancel";
            card.schedule.Execute(() => { if (CampaignDialogActive(card)) cancel.Focus(); });
        }
    }
}
