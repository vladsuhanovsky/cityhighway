using System;
using System.IO;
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

        void RefreshCampaign()
        {
            if (_campaignBody == null) return;
            var profile = Profiles.Active;
            string owner = CampaignStorage.Owner(profile, true);
            float offset = owner != null && owner == _campaignScrollOwner && _campaignScroll != null
                ? _campaignScroll.scrollOffset.y : 0f;
            _campaignBody.Clear();
            _campaignScrollOwner = owner;
            _campaignScroll = null;
            if (!CampaignStorage.TryRead(owner, out int completed, out var medals))
            {
                _campaignBody.Add(CampaignLabel(CampaignText.T("Campaign progress could not be read. Check profile storage.", "Не удалось прочитать прогресс кампании. Проверьте сохранения профиля."), 16, Theme.Danger));
                return;
            }
            var header = Ui.Card(12f);
            header.style.marginBottom = 8f;
            header.Add(CampaignLabel(CampaignText.T($"{profile.name} · {completed}/{CampaignCatalog.All.Count} missions complete", $"{profile.name} · пройдено {completed}/{CampaignCatalog.All.Count} миссий"), 17, Theme.Gold, true));
            var progress = new UnityEngine.UIElements.ProgressBar { lowValue = 0, highValue = CampaignCatalog.All.Count, value = completed, title = $"{completed}/{CampaignCatalog.All.Count}" };
            progress.name = "campaign-progress";
            progress.style.height = 18f;
            progress.style.marginTop = 5f;
            header.Add(progress);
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
                header.Add(awards);
            }
            header.Add(CampaignLabel(CampaignText.T("Fixed starting conditions · separate campaign progress", "Фиксированные стартовые условия · отдельный прогресс кампании"), 12, Theme.TextDim));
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
            void Jump(string id, string label, VisualElement target, VisualElement focus)
            {
                var shortcut = Ui.Button(label, () =>
                {
                    if (scroll != _campaignScroll || target.panel == null) return;
                    scroll.ScrollTo(target);
                    focus?.Focus();
                }, ButtonKind.Secondary, 14f);
                shortcut.name = "campaign-jump-" + id;
                shortcut.style.marginRight = 6f;
                shortcut.style.marginBottom = 3f;
                shortcuts.Add(shortcut);
            }

            if (slotExists)
            {
                var checkpoint = CampaignCheckpointCard(owner, completed, path);
                scroll.Add(checkpoint);
                Jump("save", CampaignText.T("Saved mission", "Сохранение"), checkpoint, checkpoint.Q<Button>());
            }
            var daily = new DailyMatch(DateTimeOffset.UtcNow, owner);
            var dailyCard = Ui.Card(12f);
            dailyCard.name = "daily-match";
            string city = Array.Find(GameSetup.Maps, m => m.Path == daily.MapPath).DisplayTitle;
            dailyCard.Add(CampaignLabel(CampaignText.T($"Daily match · {city} · {daily.Day} UTC",
                $"Партия дня · {city} · {daily.Day} UTC"), 17, Theme.Gold, true));
            bool readable = daily.Read(out var best);
            string score = !readable ? CampaignText.T("Score unavailable", "Рекорд недоступен") :
                best.HasValue ? CampaignText.T($"Personal best: {best}", $"Личный рекорд: {best}") :
                CampaignText.T("No attempts yet", "Попыток пока нет");
            dailyCard.Add(CampaignLabel(CampaignText.T(
                $"Beat two bots on the same deal. Unlimited retries. Local score only. {score}",
                $"Обыграйте двух ботов на одной раздаче. Попытки без ограничений. Только местный зачёт. {score}"), 14, Theme.TextDim));
            dailyCard.Add(Ui.Button(CampaignText.T("Play daily match", "Сыграть партию дня"), () =>
            {
                if (CampaignStorage.Owner(Profiles.Active) != owner ||
                    new DailyMatch(DateTimeOffset.UtcNow, owner).Day != daily.Day)
                {
                    RefreshCampaign();
                    return;
                }
                _app.StartGame(daily.Create(profile.name, _setup.sound));
            }, ButtonKind.Secondary, 15f));
            var history = Ui.Column();
            var toggle = Ui.Button(CampaignText.T("Last 7 days", "Последние 7 дней"), () =>
            {
                if (history.childCount > 0) { history.Clear(); return; }
                if (CampaignStorage.Owner(Profiles.Active) != owner) { RefreshCampaign(); return; }
                history.Add(CampaignLabel(CampaignText.T("Practice past deals without changing your records.",
                    "Прошлые раздачи можно переиграть без изменения рекордов."), 13, Theme.TextDim));
                var scores = daily.Week();
                for (int i = 0; i < scores.Length; i++)
                {
                    var (match, ok, points) = scores[i];
                    var map = Array.Find(GameSetup.Maps, m => m.Path == match.MapPath);
                    string value = !ok ? CampaignText.T("Read error", "Ошибка чтения") :
                        points?.ToString() ?? CampaignText.T("No score", "Нет результата");
                    var row = Ui.Row();
                    row.style.alignItems = Align.Center;
                    var label = CampaignLabel($"{match.Day}  ·  {map.DisplayTitle}  ·  {value}", 14,
                        i == 0 ? Theme.Gold : Theme.Text);
                    label.style.flexGrow = 1f;
                    label.style.flexShrink = 1f;
                    row.Add(label);
                    if (i > 0)
                    {
                        var practice = Ui.Button(CampaignText.T("Practice", "Тренировка"), () =>
                        {
                            var current = Profiles.Active;
                            var now = DateTimeOffset.UtcNow;
                            var archive = match.Archive(now, CampaignStorage.Owner(current));
                            if (archive == null || new DailyMatch(now, owner).Day != daily.Day)
                            {
                                RefreshCampaign();
                                return;
                            }
                            _app.StartGame(archive.Create(current.name, _setup.sound));
                        }, ButtonKind.Secondary, 13f);
                        practice.name = "daily-practice-" + match.Day;
                        row.Add(practice);
                    }
                    history.Add(row);
                }
            }, ButtonKind.Ghost, 14f);
            toggle.name = "daily-history";
            dailyCard.Add(toggle);
            dailyCard.Add(history);
            scroll.Add(dailyCard);
            Jump("daily", CampaignText.T("Daily match", "Партия дня"), dailyCard, dailyCard.Q<Button>());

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
                    chapter.style.marginTop = 8f;
                    scroll.Add(chapter);
                }
                var state = CampaignMenuPolicy.State(mission.Id, completed);
                var card = Ui.Card(12f);
                card.name = "campaign-card-" + mission.Id;
                bool available = state == CampaignMenuPolicy.MissionState.Available;
                if (available)
                {
                    card.style.backgroundColor = Theme.Panel;
                    Ui.Border(card, 2f, Theme.Gold);
                }
                card.style.marginBottom = 8f;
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
                var statusColor = state == CampaignMenuPolicy.MissionState.Completed ? Theme.Gold
                    : state == CampaignMenuPolicy.MissionState.Available ? Theme.Text : Theme.TextDim;
                content.Add(CampaignLabel($"{i + 1:00} · {CampaignText.MissionTitle(mission)}", 17, statusColor, true));
                content.Add(CampaignLabel(CampaignText.StateTitle(state) + (i < completed ? " · " + CampaignText.MedalName(medals[i]) : "") + " · " + CampaignText.MissionDetails(mission), 13, statusColor));
                content.Add(CampaignLabel(CampaignText.Goal(mission), 13, Theme.TextDim));
                row.Add(content);
                // Inspect even locked missions, but never start them.
                var button = Ui.Button(CampaignText.T("Briefing", "Брифинг"), () => ShowCampaignBriefing(mission, owner), ButtonKind.Secondary, 14f);
                button.name = "gamepad-campaign-briefing-" + mission.Id;
                button.style.width = 124f;
                button.style.flexShrink = 0f;
                button.style.marginLeft = 10f;
                row.Add(button);
                card.Add(row);
                scroll.Add(card);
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
            if (offset > 0) scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(0, offset));
        }

        VisualElement CampaignCheckpointCard(string owner, int completed, string path)
        {
            var checkpoint = SaveSystem.LoadCampaign(owner);
            var mission = CampaignCatalog.Find(checkpoint?.setup?.campaignMission);
            bool resumable = CampaignMenuPolicy.CanResume(checkpoint, owner, CampaignStorage.Owner(Profiles.Active), completed);
            var card = Ui.Card(10f);
            card.name = "campaign-checkpoint-card";
            card.style.marginBottom = 8f;
            card.Add(CampaignLabel(resumable ? CampaignText.T("Saved mission: ", "Сохранённая миссия: ") + CampaignText.MissionTitle(mission)
                : CampaignText.T("Campaign checkpoint unavailable. Recover or explicitly discard it before starting a mission.",
                    "Сохранение кампании недоступно. Восстановите или явно удалите его перед запуском миссии."), 14, resumable ? Theme.Text : Theme.Danger, true));
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            if (resumable)
            {
                var resume = Ui.Button(CampaignText.T("Continue", "Продолжить"), () =>
                {
                    if (!CampaignStorage.TryRead(owner, out int current)) return;
                    var fresh = SaveSystem.LoadCampaign(owner);
                    if (CampaignMenuPolicy.CanResume(fresh, owner, CampaignStorage.Owner(Profiles.Active), current))
                        _app.ContinueGame(fresh);
                    else RefreshCampaign();
                }, ButtonKind.Primary, 14f);
                resume.name = "gamepad-campaign-resume";
                row.Add(resume);
            }
            if (File.Exists(SaveFileStorage.BackupPath(path)))
            {
                var recover = Ui.Button(CampaignText.T("Recover backup", "Восстановить копию"),
                    () => ConfirmCampaignSlotAction(owner, true), ButtonKind.Secondary, 13f);
                recover.name = "gamepad-campaign-recover";
                recover.style.marginLeft = 6f;
                row.Add(recover);
            }
            var discard = Ui.Button(CampaignText.T("Discard checkpoint", "Удалить сохранение"),
                () => ConfirmCampaignSlotAction(owner, false), ButtonKind.Ghost, 13f);
            discard.name = "gamepad-campaign-discard";
            discard.style.marginLeft = 6f;
            row.Add(discard);
            card.Add(row);
            return card;
        }

        VisualElement CampaignModal(string title)
        {
            _overlay.Clear();
            var card = Ui.Card(18f);
            card.pickingMode = PickingMode.Position;
            card.style.width = 590f;
            card.style.maxWidth = Length.Percent(94f);
            card.style.maxHeight = Length.Percent(88f);
            card.style.backgroundColor = Theme.Panel;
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

        void ShowCampaignBriefing(CampaignMission mission, string owner)
        {
            var card = CampaignModal(CampaignText.MissionTitle(mission));
            card.name = "campaign-briefing";
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexShrink = 1f;
            scroll.style.minHeight = 0f;
            Ui.StyleScroller(scroll);
            scroll.Add(CampaignLabel(CampaignText.MissionDetails(mission), 14, Theme.TextDim));
            scroll.Add(CampaignLabel(CampaignText.Briefing(mission), 16, Theme.Text));
            scroll.Add(Ui.SectionTitle(CampaignText.T("Mandatory goal", "Обязательная цель")));
            var goal = CampaignLabel(CampaignText.Goal(mission), 16, Theme.Gold, true);
            goal.name = "campaign-briefing-goal";
            scroll.Add(goal);
            bool readable = CampaignStorage.TryRead(owner, out int completed, out var medals);
            scroll.Add(Ui.SectionTitle(CampaignText.T("Optional medals", "Дополнительные медали")));
            int index = CampaignCatalog.Index(mission.Id);
            if (readable && index >= 0 && index < completed)
                scroll.Add(CampaignLabel(CampaignText.T("Personal best · ", "Лучший результат · ") +
                    CampaignText.MedalName(medals[index]), 14, Theme.Gold, true));
            scroll.Add(CampaignLabel(CampaignText.MedalRules(mission), 14, Theme.TextDim));
            scroll.Add(Ui.SectionTitle(CampaignText.T("Starting conditions", "Стартовые условия")));
            scroll.Add(CampaignLabel(CampaignText.StartingRules(mission), 14, Theme.Text));
            card.Add(scroll);
            bool slot = readable && CampaignMenuPolicy.SlotExists(CampaignStorage.CheckpointPath(owner));
            bool launch = readable && CampaignMenuPolicy.CanLaunch(mission.Id, completed, slot, owner, CampaignStorage.Owner(Profiles.Active));
            var state = CampaignMenuPolicy.State(mission.Id, completed);
            string note = !readable ? CampaignText.T("Progress unavailable.", "Прогресс недоступен.")
                : slot ? CampaignText.T("Resolve the current checkpoint first.", "Сначала продолжите или удалите текущее сохранение.")
                : state == CampaignMenuPolicy.MissionState.Locked ? CampaignText.T("Complete the previous missions first.", "Сначала завершите предыдущие миссии.")
                : CampaignText.StateTitle(state);
            card.Add(CampaignLabel(note, 13, Theme.TextDim));
            if (readable && !slot && state == CampaignMenuPolicy.MissionState.Locked &&
                completed >= 0 && completed < CampaignCatalog.All.Count)
            {
                var currentMission = CampaignCatalog.All[completed];
                string nextTitle = CampaignText.MissionTitle(currentMission);
                var jump = Ui.Button(CampaignText.T($"Current mission · {nextTitle}", $"Текущая миссия · {nextTitle}"),
                    () => ShowCampaignBriefing(currentMission, owner), ButtonKind.Secondary, 14f);
                jump.name = "gamepad-campaign-current-briefing";
                jump.style.whiteSpace = WhiteSpace.Normal;
                card.Add(jump);
            }
            var start = Ui.Button(state == CampaignMenuPolicy.MissionState.Completed ? CampaignText.T("Replay mission", "Повторить миссию")
                : CampaignText.T("Start mission", "Начать миссию"), () =>
            {
                if (!CampaignStorage.TryRead(owner, out int current) ||
                    !CampaignMenuPolicy.CanLaunch(mission.Id, current, CampaignMenuPolicy.SlotExists(CampaignStorage.CheckpointPath(owner)),
                        owner, CampaignStorage.Owner(Profiles.Active)))
                {
                    Ui.Show(_overlay, false);
                    RefreshCampaign();
                    return;
                }
                _app.StartGame(mission.CreateSetup(Profiles.Active.name, owner, _setup.sound));
            }, ButtonKind.Primary, 16f);
            start.name = "gamepad-campaign-start";
            Ui.SetEnabled(start, launch);
            card.Add(start);
            var close = Ui.Button(CampaignText.T("Back", "Назад"), () => Ui.Show(_overlay, false), ButtonKind.Ghost, 14f);
            close.name = "gamepad-campaign-briefing-back";
            Ui.MarkBack(close, () => Ui.Show(_overlay, false));
            card.Add(close);
            var focus = launch ? start : card.Q<Button>("gamepad-campaign-current-briefing") ?? close;
            focus.schedule.Execute(() => focus.Focus());
        }

        void ConfirmCampaignSlotAction(string owner, bool recover)
        {
            var card = CampaignModal(recover ? CampaignText.T("Restore previous checkpoint?", "Восстановить предыдущую копию?")
                : CampaignText.T("Delete campaign checkpoint?", "Удалить сохранение кампании?"));
            card.Add(CampaignLabel(recover
                ? CampaignText.T("The current file is archived. Recent progress in the active mission may be lost.", "Текущий файл будет архивирован. Последние действия в активной миссии могут быть потеряны.")
                : CampaignText.T("The active mission and its backup will be deleted. Completed missions are retained.", "Активная миссия и её резервная копия будут удалены. Пройденные миссии сохранятся."), 15, Theme.Text));
            SaveFileStorage.Recovery preview = null;
            if (recover)
            {
                try
                {
                    if (!CampaignStorage.ValidOwner(owner) || owner != CampaignStorage.Owner(Profiles.Active) ||
                        !CampaignStorage.TryRead(owner, out int completed))
                        throw new InvalidDataException("Progress unavailable.");
                    var request = new SaveFileStorage.Recovery(CampaignStorage.CheckpointPath(owner), owner);
                    if (!CampaignMenuPolicy.CanResume(request.Preview, owner, owner, completed))
                        throw new InvalidDataException("Invalid mission.");
                    var mission = CampaignCatalog.Find(request.Preview.setup.campaignMission);
                    card.Add(CampaignLabel(CampaignText.MissionTitle(mission) + " · " +
                        CampaignText.T("Turn ", "Ход ") + request.Preview.game.turnNumber, 16, Theme.Gold, true));
                    preview = request;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Campaign backup: " + ex.Message);
                    card.Add(CampaignLabel(CampaignText.T("Backup unavailable for this profile.", "Копия недоступна для этого профиля."), 15, Theme.Danger));
                }
            }
            var confirm = Ui.Button(recover ? CampaignText.T("Restore", "Восстановить") : CampaignText.T("Delete", "Удалить"), () =>
            {
                try
                {
                    if (owner != CampaignStorage.Owner(Profiles.Active) || !CampaignStorage.ValidOwner(owner))
                        throw new InvalidOperationException("Campaign profile changed.");
                    string path = CampaignStorage.CheckpointPath(owner);
                    if (recover)
                    {
                        if (!CampaignStorage.TryRead(owner, out int completed)) throw new InvalidDataException("Progress unavailable.");
                        preview.ApplyCampaign(CampaignStorage.Owner(Profiles.Active), completed);
                    }
                    else SaveFileStorage.Delete(path);
                    Cancel();
                    RefreshCampaign();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Campaign slot: " + ex.Message);
                    var error = CampaignModal(CampaignText.T("Campaign operation failed", "Операция с кампанией не выполнена"));
                    error.Add(CampaignLabel(CampaignText.T("Check storage and active profile. Do not start a new mission until the slot is resolved.", "Проверьте хранилище и активный профиль. Не запускайте новую миссию, пока не решена проблема сохранения."), 15, Theme.Danger));
                    error.Add(Ui.Button(CampaignText.T("Close", "Закрыть"), () => { Ui.Show(_overlay, false); RefreshCampaign(); }, ButtonKind.Secondary, 14f));
                }
            }, ButtonKind.Secondary, 14f);
            confirm.name = "gamepad-campaign-confirm";
            confirm.SetEnabled(!recover || preview != null);
            card.Add(confirm);
            void Cancel()
            {
                Ui.Show(_overlay, false);
                _overlay.Clear();
            }
            var cancel = Ui.Button(CampaignText.T("Cancel", "Отмена"), Cancel, ButtonKind.Ghost, 14f);
            Ui.MarkBack(cancel, Cancel);
            card.Add(cancel);
            cancel.Focus();
        }
    }
}
