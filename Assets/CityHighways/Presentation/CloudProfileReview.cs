using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;
using SyncState = CityHighways.Presentation.CloudProfiles.SyncState;

namespace CityHighways.Presentation
{
    internal sealed class CloudProfileReview : VisualElement
    {
        const int PerPage = 4;
        readonly CloudProfiles.Review _review;
        readonly Action<bool> _apply;
        readonly VisualElement _body = Ui.Column();
        readonly List<Button> _tabs = new List<Button>();
        readonly VisualElement _pages = Ui.Row();
        readonly VisualElement _actions = Ui.Row();
        int _tab, _page;

        internal CloudProfileReview(CloudProfiles.Review review, Action<bool> apply)
        {
            _review = review;
            _apply = apply;
            name = "profile-cloud-review";
            var panel = MenuSkin.Card(14);
            panel.style.marginBottom = 12;
            panel.style.borderLeftWidth = 4;
            panel.style.borderLeftColor = Theme.Gold;
            Add(panel);
            panel.Add(Line(T("Two versions of your profile", "Две версии профиля"), Theme.Gold, 19, true));
            panel.Add(Line(T("Sync paused. Choose one version. Influence and items cannot be combined.",
                "Синхронизация приостановлена. Выберите одну версию. Влияние и предметы не суммируются."), Theme.Text));
            var tabs = Row();
            panel.Add(tabs);
            foreach (string title in new[] { T("Progress", "Прогресс"), T("Characters", "Персонажи"), T("Items", "Предметы"), T("Achievements", "Достижения") })
            {
                int index = _tabs.Count;
                var tab = Control("tab-" + index, title, () =>
                {
                    _tab = index;
                    _page = 0;
                    Render();
                });
                _tabs.Add(tab);
                tabs.Add(tab);
            }
            panel.Add(_body);
            panel.Add(_pages);
            _actions.style.flexWrap = Wrap.Wrap;
            panel.Add(_actions);
            Render();
        }

        static Label Line(string text, Color color, int size = 14, bool bold = false)
        {
            var label = Ui.Text(text, size, color, bold);
            label.enableRichText = false;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.minWidth = 0;
            label.style.marginBottom = 4;
            return label;
        }

        static VisualElement Row()
        {
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Stretch;
            return row;
        }

        Button Control(string key, string title, Action run, ButtonKind kind = ButtonKind.Secondary)
        {
            var button = MenuSkin.Button(title, null, kind, 15);
            button.name = "gamepad-cloud-" + key;
            button.clicked += () => { if (panel != null && Contains(button) && button.enabledInHierarchy) run(); };
            button.style.flexGrow = 1;
            button.style.flexBasis = 145;
            button.style.whiteSpace = WhiteSpace.Normal;
            button.style.marginRight = 5;
            button.style.marginTop = 4;
            return button;
        }

        static HashSet<string> Set(List<string> ids) => new HashSet<string>(
            (ids ?? new List<string>()).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);

        // Differences are per unlock, not a subtraction of totals. Equal totals
        // can still hide different characters, achievements or purchases.
        internal static List<string> Exclusive(PlayerProfile here, PlayerProfile other, int tab)
        {
            if (tab == 1) return PixelCitizen.All.Where(c => c.Available(here) && !c.Available(other)).Select(c => c.Title).ToList();
            var unique = Set(tab == 2 ? here.owned : here.achievements);
            unique.ExceptWith(Set(tab == 2 ? other.owned : other.achievements));
            var labels = new List<string>();
            if (tab == 2)
            {
                foreach (var citizen in PixelCitizen.All) unique.Remove(citizen.Ownership);
                foreach (var key in PixelCitizen.CaseGear)
                    if (unique.Remove(PixelCitizen.GearId(key))) labels.Add(LocalizationService.Get("citizen.gear." + key));
                foreach (var item in Profiles.Catalog)
                    if (unique.Remove(item.Id)) labels.Add(item.DisplayName);
            }
            else
                foreach (var achievement in Achievements.All)
                    if (unique.Remove(achievement.Id)) labels.Add(achievement.Title);
            // Never render unknown identifiers or other server-supplied strings.
            for (int i = 0; i < unique.Count; i++)
                labels.Add(tab == 2 ? T("Other item", "Другой предмет") : T("Other achievement", "Другое достижение"));
            return labels;
        }

        void Render()
        {
            for (int i = 0; i < _tabs.Count; i++) MenuSkin.SelectTab(_tabs[i], i == _tab);
            _body.Clear();
            _pages.Clear();
            _actions.Clear();
            var local = _review.DevicePreview;
            var remote = _review.CloudPreview;
            var columns = Row();
            columns.style.marginTop = 8;
            _body.Add(columns);
            int largest = 0;
            void Side(PlayerProfile profile, PlayerProfile other, bool cloud)
            {
                var cell = MenuSkin.Card(11);
                cell.name = cloud ? "cloud-copy" : "device-copy";
                cell.style.flexBasis = 282;
                cell.style.flexGrow = 1;
                cell.style.minWidth = 0;
                cell.style.marginRight = 5;
                cell.style.marginBottom = 5;
                cell.style.backgroundColor = MenuSkin.Inset;
                var accent = cloud ? Theme.Gold : GameColors.Success;
                cell.style.borderTopColor = accent;
                cell.style.borderTopWidth = 3;
                var identity = Ui.Row();
                identity.style.alignItems = Align.Center;
                identity.style.marginBottom = 8;
                var character = PixelCitizen.Selected(profile);
                var portrait = new CitizenPortrait(48, true);
                portrait.Set(character);
                portrait.style.marginRight = 10;
                identity.Add(portrait);
                var text = Ui.Column();
                text.style.minWidth = 0;
                text.style.flexShrink = 1;
                text.Add(Line(cloud ? T("Cloud copy", "Облачная копия") : T("This device", "Это устройство"), accent, 16, true));
                text.Add(Line(character.Title + " · " + T("Level ", "Уровень ") + PixelCitizen.Rank(profile), Theme.Text));
                identity.Add(text);
                cell.Add(identity);
                if (_tab == 0)
                {
                    void Metric(string title, int value, int comparison)
                    {
                        var row = Ui.Row();
                        var label = Line(title, MenuSkin.Muted);
                        label.style.flexGrow = 1;
                        row.Add(label);
                        row.Add(Line(value.ToString(), value == comparison ? Theme.Text : Theme.Gold, 15, true));
                        cell.Add(row);
                    }
                    Metric(T("Matches", "Партии"), profile.games, other.games);
                    Metric(T("Wins", "Победы"), profile.wins, other.wins);
                    Metric(T("Influence", "Влияние"), profile.wallet, other.wallet);
                    Metric(T("Characters", "Персонажи"), PixelCitizen.All.Count(c => c.Available(profile)), PixelCitizen.All.Count(c => c.Available(other)));
                    Metric(T("Cases opened", "Открыто кейсов"), profile.containersOpened, other.containersOpened);
                    Metric(T("Achievements", "Достижения"), Set(profile.achievements).Count, Set(other.achievements).Count);
                    Metric(T("Mastery goals", "Цели мастерства"), Set(profile.masteryDone).Count, Set(other.masteryDone).Count);
                    Metric(T("Daily tasks", "Задания дня"), profile.dailyTotal, other.dailyTotal);
                }
                else
                {
                    var items = Exclusive(profile, other, _tab);
                    largest = Math.Max(largest, items.Count);
                    cell.Add(Line(T("Only here · ", "Только здесь · ") + items.Count, Theme.Gold, 15, true));
                    if (items.Count <= _page * PerPage)
                        cell.Add(Line(items.Count == 0 ? T("No exclusive unlocks", "Уникальных наград нет")
                            : T("End of list", "Конец списка"), MenuSkin.Muted));
                    foreach (var title in items.Skip(_page * PerPage).Take(PerPage))
                        cell.Add(Line("• " + title, Theme.Text, 15));
                }
                columns.Add(cell);
            }
            Side(local, remote, false);
            Side(remote, local, true);
            int total = (largest + PerPage - 1) / PerPage;
            if (total > 1)
            {
                void Move(int step)
                {
                    _page = Mathf.Clamp(_page + step, 0, total - 1);
                    Render();
                    _pages.Q<Button>("gamepad-cloud-" + (_page == 0 || (_page < total - 1 && step > 0) ? "next" : "prev")).Focus();
                }
                var prev = Control("prev", T("Previous", "Назад"), () => Move(-1));
                var next = Control("next", T("Next", "Далее"), () => Move(1));
                Ui.SetEnabled(prev, _page > 0);
                Ui.SetEnabled(next, _page + 1 < total);
                _pages.Add(prev);
                var counter = Line($"{_page + 1} / {total}", Theme.Text, 15, true);
                counter.style.marginLeft = 10;
                counter.style.marginRight = 15;
                counter.style.marginTop = 4;
                counter.style.marginBottom = 0;
                counter.style.alignSelf = Align.Center;
                _pages.Add(counter);
                _pages.Add(next);
            }
            _actions.Add(Control("device", T("Keep local copy", "Оставить локальную копию"), () => Confirm(false)));
            _actions.Add(Control("remote", T("Use cloud copy", "Взять из облака"), () => Confirm(true)));
        }

        void Confirm(bool cloud)
        {
            _body.Clear();
            _pages.Clear();
            _actions.Clear();
            var chosen = cloud ? _review.CloudPreview : _review.DevicePreview;
            var replaced = cloud ? _review.DevicePreview : _review.CloudPreview;
            var note = MenuSkin.Card(12);
            note.name = "cloud-confirmation";
            note.style.backgroundColor = MenuSkin.Inset;
            note.style.marginTop = 8;
            note.Add(Line(cloud ? T("Replace progress on this device?", "Заменить прогресс на устройстве?")
                : T("Replace cloud progress on the next sync?", "Заменить облачный прогресс при синхронизации?"), Theme.Gold, 17, true));
            note.Add(Line(T($"Influence {replaced.wallet} → {chosen.wallet} · Matches {replaced.games} → {chosen.games}",
                $"Влияние {replaced.wallet} → {chosen.wallet} · Партии {replaced.games} → {chosen.games}"), Theme.Text, 16, true));
            int people = Exclusive(replaced, chosen, 1).Count;
            int items = Exclusive(replaced, chosen, 2).Count;
            int awards = Exclusive(replaced, chosen, 3).Count;
            if (people + items + awards > 0)
                note.Add(Line(T($"Missing from the selected version · Characters {people} · Items {items} · Achievements {awards}",
                    $"В выбранной версии отсутствуют · Персонажи {people} · Предметы {items} · Достижения {awards}"), Theme.Gold));
            note.Add(Line(T("Both versions will be backed up on this device first. Your nickname, campaign and training access are kept.",
                "Игра создаст резервную копию обеих версий на устройстве. Никнейм, кампания и доступ к открытым режимам сохранятся."), Theme.Text));
            _body.Add(note);
            bool sent = false;
            var confirm = Control("apply", T("Confirm selection", "Подтвердить выбор"), () =>
            {
                if (sent) return;
                sent = true;
                _apply(cloud);
            }, ButtonKind.Primary);
            _actions.Add(confirm);
            void Cancel()
            {
                if (!_body.Contains(note)) return;
                Render();
                _actions.Q<Button>(cloud ? "gamepad-cloud-remote" : "gamepad-cloud-device").Focus();
            }
            var cancel = Control("cancel", T("Back to comparison", "Вернуться к сравнению"), Cancel, ButtonKind.Ghost);
            Ui.MarkBack(cancel, Cancel);
            _actions.Add(cancel);
            cancel.Focus();
        }

        internal static string Outcome(CloudProfiles.ChoiceResult result)
        {
            switch (result)
            {
                case CloudProfiles.ChoiceResult.Saved: return T("Profile saved on this device. Sync scheduled.", "Профиль сохранён на устройстве. Синхронизация запланирована.");
                case CloudProfiles.ChoiceResult.Busy: return T("Sync in progress. Try again shortly.", "Идёт синхронизация. Повторите выбор позже.");
                case CloudProfiles.ChoiceResult.BackupFailed: return T("Backup failed. Nothing replaced. Check disk space and permissions.",
                    "Не удалось создать резервную копию. Данные не заменены. Проверьте свободное место и доступ к файлам.");
                case CloudProfiles.ChoiceResult.SaveFailed: return T("Both copies were backed up, but saving failed. Your previous profile is still active.",
                    "Резервная копия создана, но запись не удалась. Прежний профиль остался активным.");
                default: return T("Account or progress changed. Compare the current versions again.",
                    "Аккаунт или прогресс изменился. Сравните актуальные версии ещё раз.");
            }
        }

        internal static string StatusText(SyncState state, int seconds)
        {
            switch (state)
            {
                case SyncState.Connecting: return T("Checking Steam account…", "Проверяем аккаунт Steam…");
                case SyncState.Sending: return T("Syncing profile…", "Синхронизация профиля…");
                case SyncState.Pending: return T("Waiting to sync", "Ожидает синхронизации");
                case SyncState.Current: return T("Profile synced", "Профиль синхронизирован");
                case SyncState.Conflict: return T("Sync paused", "Синхронизация приостановлена");
                case SyncState.Retry: return T($"Sync failed · Retrying in {seconds} s", $"Ошибка синхронизации · Повтор через {seconds} с");
                default: return T("Offline · Check your Steam account", "Нет связи · Проверьте вход в Steam");
            }
        }

        internal static VisualElement StatusBar(PlayerProfile profile)
        {
            var bar = MenuSkin.Card(8);
            bar.name = "profile-cloud-status";
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginBottom = 8;
            var caption = Line("", Theme.Text, 14, true);
            caption.style.flexGrow = 1;
            caption.style.flexShrink = 1;
            caption.style.marginBottom = 0;
            bar.Add(caption);
            var send = MenuSkin.Button(T("Sync now", "Синхронизировать"), () =>
            {
                if (bar.panel != null) CloudProfiles.SendPending(profile);
            }, ButtonKind.Secondary, 14);
            send.name = "gamepad-cloud-sync";
            bar.Add(send);
            (SyncState state, int seconds)? previous = null;
            void Update()
            {
                var status = CloudProfiles.Status(profile);
                if (previous.HasValue && previous.Value.Equals(status)) return;
                previous = status;
                caption.text = "Steam · " + StatusText(status.state, status.seconds);
                caption.style.color = status.state == SyncState.Current ? GameColors.Success :
                    status.state == SyncState.Offline || status.state == SyncState.Retry ? Theme.Gold : Theme.Text;
                Ui.Show(send, status.state == SyncState.Pending);
            }
            Update();
            bar.schedule.Execute(Update).Every(500);
            return bar;
        }
    }
}
