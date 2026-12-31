using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;
using static CityHighways.Presentation.CampaignText;
using SyncState = CityHighways.Presentation.CloudProfiles.SyncState;
using CheckState = CityHighways.Presentation.CloudProfiles.CheckState;

namespace CityHighways.Presentation
{
    internal sealed class CloudProfileReview : VisualElement
    {
        const int PerPage = 4;
        const int MasteryTab = 4, ModesTab = 5, WalletTab = 6;
        static readonly GameMode[] Modes = { GameMode.Magnate, GameMode.Classic, GameMode.Coop };
        static readonly CharacterKind[] Roles = MasteryBranch.All.SelectMany(branch => branch.Roles).ToArray();
        readonly CloudProfiles.Review _review;
        readonly Action<bool> _apply;
        readonly VisualElement _body = Ui.Column();
        readonly List<Button> _tabs = new List<Button>();
        readonly VisualElement _pages = Ui.Row();
        readonly VisualElement _actions = Ui.Row();
        int _tab, _page;
        readonly Label _checkHint;
        readonly Button _check;
        CheckState? _state;
        internal int SelectedTab => _tab;

        internal CloudProfileReview(CloudProfiles.Review review, Action<bool> apply,
            Func<CheckState> check = null, int initialTab = 0)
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
            if (check != null)
            {
                var bar = Row();
                bar.style.marginBottom = 6;
                _checkHint = Line("", MenuSkin.Muted);
                _checkHint.name = "cloud-check-hint";
                _checkHint.style.flexBasis = 285;
                _checkHint.style.flexShrink = 1;
                _checkHint.style.flexGrow = 2;
                _checkHint.style.marginRight = 6;
                bar.Add(_checkHint);
                _check = Control("check", T("Check cloud", "Проверить облако"), () =>
                {
                    if (_state == CheckState.Checking) return;
                    // A confirmation always belongs to the reviewed pair.
                    // Starting another read must discard the previous confirmation.
                    if (_body.Q("cloud-confirmation") != null) Render();
                    ShowCheck(check());
                });
                _check.style.flexBasis = 180;
                bar.Add(_check);
                panel.Add(bar);
                ShowCheck(CheckState.Idle);
            }
            var tabs = Row();
            panel.Add(tabs);
            foreach (string title in new[] { T("Progress", "Прогресс"), T("Characters", "Персонажи"),
                T("Items", "Предметы"), T("Achievements", "Достижения"), T("Mastery", "Мастерство"), T("Modes", "Режимы"),
                T("Wallet", "Кошелёк") })
            {
                int index = _tabs.Count;
                var tab = Control("tab-" + index, title, () =>
                {
                    _tab = index;
                    _page = 0;
                    Render();
                });
                tab.style.flexBasis = 118;
                Ui.Padding(tab, 7, 4);
                _tabs.Add(tab);
                tabs.Add(tab);
            }
            panel.Add(_body);
            panel.Add(_pages);
            _actions.style.flexWrap = Wrap.Wrap;
            panel.Add(_actions);
            _tab = Mathf.Clamp(initialTab, 0, _tabs.Count - 1);
            Render();
        }

        internal void ShowCheck(CheckState state)
        {
            if (_check == null || state == _state) return;
            _state = state;
            bool busy = state == CheckState.Checking;
            Ui.SetEnabled(_check, !busy);
            Ui.SetEnabled(_actions, !busy);
            _checkHint.text = state switch
            {
                CheckState.Checking => T("Checking the saved cloud copy…", "Проверяем облачную копию…"),
                CheckState.Current => T("Checked. The cloud copy is unchanged.", "Проверено. Облачная копия не изменилась."),
                CheckState.Updated => T("The comparison has changed. Review it before choosing.",
                    "Данные обновились. Сравните копии ещё раз перед выбором."),
                CheckState.TimedOut => T("No response in time. The previous comparison is still shown.",
                    "Время ожидания истекло. Показаны прежние данные."),
                CheckState.Unsupported => T("The server does not support this check yet. The previous comparison is still shown.",
                    "Сервер пока не поддерживает проверку. Показаны прежние данные."),
                CheckState.Failed => T("Could not check the cloud copy. The previous comparison is still shown.",
                    "Не удалось проверить облачную копию. Показаны прежние данные."),
                _ => T("Check for changes from another device without uploading progress.",
                    "Проверьте изменения с другого устройства без отправки своего прогресса.")
            };
            _checkHint.style.color = state == CheckState.Current ? GameColors.Success :
                state == CheckState.Idle || busy ? MenuSkin.Muted : Theme.Gold;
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

        // Compare sets. Equal counts can describe different deliveries on two devices.
        internal static int UniqueReceipts(PlayerProfile here, PlayerProfile other)
        {
            if (here.appliedActions == null || here.appliedActions.Count == 0) return 0;
            var ids = new HashSet<long>(here.appliedActions.Where(id => id > 0));
            if (other.appliedActions != null) ids.ExceptWith(other.appliedActions);
            return ids.Count;
        }

        static HashSet<string> Set(List<string> ids) => new HashSet<string>(
            (ids ?? new List<string>()).Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);

        // Differences are per unlock, not a subtraction of totals. Equal totals
        // can still hide different characters, achievements or purchases.
        internal static List<string> Exclusive(PlayerProfile here, PlayerProfile other, int tab)
        {
            if (tab == 1) return PixelCitizen.All.Where(c => c.Available(here) && !c.Available(other)).Select(c => c.Title).ToList();
            if (tab == MasteryTab) return MasteryGoals(here, other, out _);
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

        static List<string> MasteryGoals(PlayerProfile here, PlayerProfile other, out int unknown)
        {
            var goals = Set(here.masteryDone);
            goals.ExceptWith(Set(other.masteryDone));
            var names = new List<string>();
            foreach (var role in Roles)
                foreach (var node in CharacterMastery.Tree(role))
                    if (goals.Remove(node.Id)) names.Add(CharacterLocalization.Title(role) + " · " + node.Title);
            unknown = goals.Count;
            for (int i = 0; i < unknown; i++) names.Add(T("Other mastery goal", "Другая цель мастерства"));
            return names;
        }

        // Compare the prepared outcomes, including the local training progress
        // retained by the cloud choice. Two one-task results can differ by task.
        internal static List<string> MissingSteps(PlayerProfile from, PlayerProfile to)
        {
            var steps = new List<string>();
            foreach (var mode in Modes)
            {
                string name = ModeTabs.Title(mode);
                if (ModeAccess.Open(from, mode) && !ModeAccess.Open(to, mode))
                {
                    steps.Add(name + T(" · mode access", " · доступ к режиму"));
                    continue;
                }
                for (int i = 0; i < BookPractice.Exercises; i++)
                    if (ModeAccess.Solved(from, mode, i) && !ModeAccess.Solved(to, mode, i))
                        steps.Add(name + " · " + LearningSteps.Text(i == 0 ? "task1" : "task2"));
            }
            return steps;
        }

        static void ModeRows(VisualElement cell, PlayerProfile profile)
        {
            foreach (var mode in Modes)
            {
                bool open = ModeAccess.Open(profile, mode);
                var title = Line(ModeTabs.Title(mode) + (open ? T(" · Open", " · Открыт") : T(" · Locked", " · Закрыт")),
                    open ? GameColors.Success : Theme.Text, 15, true);
                title.name = "cloud-mode-" + ModeTabs.Key(mode);
                title.style.marginTop = 6;
                cell.Add(title);
                cell.Add(LearningSteps.Build(profile, mode));
            }
        }

        // CharacterMastery.Progress creates missing records. Browsing a choice
        // must never modify either preview or the profiles under review.
        static CharacterProgress Stats(PlayerProfile profile, CharacterKind role) =>
            profile.characterProgress?.FirstOrDefault(p => p != null && p.kind == role.ToString());

        internal static bool RoleDiffers(PlayerProfile profile, PlayerProfile other, CharacterKind role)
        {
            var a = Stats(profile, role);
            var b = Stats(other, role);
            return (a?.games ?? 0) != (b?.games ?? 0) || (a?.wins ?? 0) != (b?.wins ?? 0) ||
                (a?.metric ?? 0) != (b?.metric ?? 0) || CharacterMastery.Tree(role).Any(node =>
                    CharacterMastery.Done(profile, node) != CharacterMastery.Done(other, node));
        }

        static void RoleRow(VisualElement cell, PlayerProfile profile, PlayerProfile other, CharacterKind role)
        {
            var stats = Stats(profile, role);
            var row = Ui.Column();
            row.name = "cloud-role-" + role;
            row.style.marginTop = 6;
            row.Add(Line(CharacterLocalization.Title(role) + $" · {CharacterMastery.DoneCount(profile, role)}/{CharacterMastery.StagesPerRole}",
                Theme.Text, 15, true));
            string games = T($"Matches {stats?.games ?? 0} · Wins {stats?.wins ?? 0}",
                $"Партии {stats?.games ?? 0} · Победы {stats?.wins ?? 0}");
            row.Add(Line(games + " · " + CharacterMastery.Metric(role).label + " " + (stats?.metric ?? 0), MenuSkin.Muted));
            var goals = CharacterMastery.Tree(role).Where(node => CharacterMastery.Done(profile, node) &&
                !CharacterMastery.Done(other, node)).Select(node => node.Title).ToArray();
            if (goals.Length > 0) row.Add(Line(T("Only here · ", "Только здесь · ") + string.Join(", ", goals), Theme.Gold));
            cell.Add(row);
        }

        // Two purchases in the same minute can have identical fields. Match
        // occurrences one for one, keeping unmatched entries in newest-first order.
        internal static List<WalletEntry> WalletOnly(PlayerProfile here, PlayerProfile other)
        {
            static (string, string, int, string) Key(WalletEntry entry) =>
                (entry.time ?? "", entry.source ?? "", entry.amount, entry.note ?? "");
            var remaining = new Dictionary<(string, string, int, string), int>();
            foreach (var entry in other.history ?? new List<WalletEntry>())
            {
                if (entry == null) continue;
                var key = Key(entry);
                remaining.TryGetValue(key, out int count);
                remaining[key] = count + 1;
            }
            var result = new List<WalletEntry>();
            foreach (var entry in here.history ?? new List<WalletEntry>())
            {
                if (entry == null) continue;
                var key = Key(entry);
                if (remaining.TryGetValue(key, out int count) && count > 0) remaining[key] = count - 1;
                else result.Add(entry);
            }
            result.Reverse();
            return result;
        }

        static void WalletRows(VisualElement cell, PlayerProfile profile, List<WalletEntry> entries, int page)
        {
            var balance = Line(T($"Balance · {profile.wallet}", $"Баланс · {profile.wallet}"), Theme.Gold, 16, true);
            balance.name = "cloud-wallet-balance";
            cell.Add(balance);
            cell.Add(Line(T($"Lifetime earnings · {profile.earnedTotal}", $"Заработано всего · {profile.earnedTotal}"), Theme.Text));
            var count = Line(T($"Only in this history · {entries.Count}", $"Только в этой истории · {entries.Count}"),
                Theme.Text, 15, true);
            count.name = "cloud-wallet-count";
            cell.Add(count);
            if (entries.Count == 0)
            {
                cell.Add(Line(T("No unique entries", "Нет отличающихся операций"), MenuSkin.Muted));
                return;
            }
            if (page * PerPage >= entries.Count)
            {
                cell.Add(Line(T("End of list", "Конец списка"), MenuSkin.Muted));
                return;
            }
            foreach (var entry in entries.Skip(page * PerPage).Take(PerPage))
            {
                string source = MenuProfilePage.SourceTitle(entry.source);
                string date = DateTime.TryParseExact(entry.time, "yyyy-MM-dd HH:mm",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var time)
                    ? time.ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                    : T("Date unknown", "Дата неизвестна");
                var amount = Line($"{entry.amount:+0;-0;0} · {source}", entry.amount > 0 ? GameColors.Success : Theme.Gold, 15, true);
                amount.name = "cloud-wallet-entry";
                amount.style.marginTop = 5;
                cell.Add(amount);
                cell.Add(Line(date, MenuSkin.Muted));
            }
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
            int perPage = _tab == MasteryTab ? 2 : PerPage;
            var differences = _tab == MasteryTab ? Roles.Where(role => RoleDiffers(local, remote, role)).ToArray() : null;
            if (_tab == WalletTab)
                _body.Insert(0, Line(T("Each copy keeps up to 400 recent transactions. Only differences are shown, newest first. The selected balance is kept.",
                    "В каждой копии хранится до 400 последних операций. Показаны только различия, сначала новые. Сохранится баланс выбранной копии."), MenuSkin.Muted));
            if (_tab == ModesTab)
                _body.Insert(0, Line(T("These are the results of each choice. Completed tasks on this device are kept in both.",
                    "Показан результат каждого выбора. Задания, выполненные на устройстве, сохранятся в обоих случаях."), MenuSkin.Muted));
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
                if (_tab == 0 || _tab == WalletTab)
                {
                    int receipts = UniqueReceipts(profile, other);
                    if (receipts > 0)
                    {
                        var hint = Line(T($"Action receipts only in this copy · {receipts}",
                            $"Квитанции только в этой копии · {receipts}"), Theme.Gold, 14, true);
                        hint.name = "cloud-receipts";
                        cell.Add(hint);
                    }
                }
                if (_tab == 0)
                {
                    void Metric(string title, int value, int comparison, bool differentSet = false)
                    {
                        var row = Ui.Row();
                        var label = Line(title, MenuSkin.Muted);
                        label.style.flexGrow = 1;
                        row.Add(label);
                        // Equal counts can conceal different sets.
                        bool differs = value != comparison || differentSet;
                        row.Add(Line(value.ToString(), differs ? Theme.Gold : Theme.Text, 15, true));
                        cell.Add(row);
                    }
                    Metric(T("Matches", "Партии"), profile.games, other.games);
                    Metric(T("Wins", "Победы"), profile.wins, other.wins);
                    Metric(T("Influence", "Влияние"), profile.wallet, other.wallet);
                    Metric(T("Characters", "Персонажи"), PixelCitizen.All.Count(c => c.Available(profile)), PixelCitizen.All.Count(c => c.Available(other)),
                        PixelCitizen.All.Any(c => c.Available(profile) != c.Available(other)));
                    Metric(T("Cases opened", "Открыто кейсов"), profile.containersOpened, other.containersOpened);
                    Metric(T("Modes open", "Открыто режимов"), Modes.Count(m => ModeAccess.Open(profile, m)),
                        Modes.Count(m => ModeAccess.Open(other, m)));
                    Metric(T("Achievements", "Достижения"), Set(profile.achievements).Count, Set(other.achievements).Count,
                        !Set(profile.achievements).SetEquals(Set(other.achievements)));
                    Metric(T("Mastery goals", "Цели мастерства"), Set(profile.masteryDone).Count, Set(other.masteryDone).Count,
                        !Set(profile.masteryDone).SetEquals(Set(other.masteryDone)));
                    Metric(T("Daily tasks", "Задания дня"), profile.dailyTotal, other.dailyTotal);
                }
                else if (_tab == WalletTab)
                {
                    var entries = WalletOnly(profile, other);
                    largest = Math.Max(largest, entries.Count);
                    WalletRows(cell, profile, entries, _page);
                }
                else if (_tab == ModesTab) ModeRows(cell, profile);
                else if (_tab == MasteryTab)
                {
                    largest = differences.Length;
                    var exclusive = MasteryGoals(profile, other, out int unknown);
                    cell.Add(Line(T("Unique goals · ", "Уникальные цели · ") + exclusive.Count, Theme.Gold, 15, true));
                    if (largest == 0 && exclusive.Count == 0)
                        cell.Add(Line(T("Role progress matches", "Прогресс ролей совпадает"), MenuSkin.Muted));
                    foreach (var role in differences.Skip(_page * perPage).Take(perPage))
                        RoleRow(cell, profile, other, role);
                    if (unknown > 0)
                        cell.Add(Line(T($"Other mastery goals · {unknown}", $"Другие цели мастерства · {unknown}"), MenuSkin.Muted));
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
            int total = (largest + perPage - 1) / perPage;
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
                prev.style.flexBasis = next.style.flexBasis = 0;
                prev.style.minWidth = next.style.minWidth = 0;
                Ui.Padding(prev, 7, 3);
                Ui.Padding(next, 7, 3);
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
            int omitted = UniqueReceipts(replaced, chosen);
            if (omitted > 0)
            {
                var warning = Line(T(
                    $"Action receipts missing from this choice · {omitted}. Check the balance and items on both devices. A missing receipt does not mean the reward was lost.",
                    $"В выбранной копии нет части квитанций · {omitted}. Сверьте баланс и предметы на обоих устройствах. Отсутствие квитанции само по себе не означает потерю награды."),
                    Theme.Gold, 15, true);
                warning.name = "cloud-receipt-warning";
                note.Add(warning);
            }
            int transactions = WalletOnly(replaced, chosen).Count;
            if (transactions > 0)
            {
                var history = Line(T($"Entries absent from the chosen wallet history · {transactions}",
                    $"Операций, которых не будет в выбранной истории · {transactions}"), Theme.Gold);
                history.name = "cloud-wallet-warning";
                note.Add(history);
            }
            int people = Exclusive(replaced, chosen, 1).Count;
            int items = Exclusive(replaced, chosen, 2).Count;
            int awards = Exclusive(replaced, chosen, 3).Count;
            if (people + items + awards > 0)
                note.Add(Line(T($"Missing from the selected version · Characters {people} · Items {items} · Achievements {awards}",
                    $"В выбранной версии отсутствуют · Персонажи {people} · Предметы {items} · Достижения {awards}"), Theme.Gold));
            int goals = Exclusive(replaced, chosen, MasteryTab).Count;
            if (goals > 0)
                note.Add(Line(T($"Mastery goals missing from this choice · {goals}",
                    $"Отсутствующие цели мастерства · {goals}"), Theme.Gold, 15, true));
            var missing = MissingSteps(replaced, chosen);
            if (missing.Count > 0)
            {
                var warning = Line(T("Training progress missing from this choice", "В выбранной версии не будет"), Theme.Gold, 15, true);
                warning.name = "cloud-training-warning";
                note.Add(warning);
                foreach (string step in missing) note.Add(Line("• " + step, Theme.Gold));
            }
            note.Add(Line(T("Both versions will be backed up and checked first. Your nickname, campaign and modes already open on this device are kept.",
                "Игра сохранит и проверит обе копии. Никнейм, кампания и режимы, уже открытые на этом устройстве, сохранятся."), Theme.Text));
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
                case CloudProfiles.ChoiceResult.BackupFailed: return T("Could not save or verify the backup. Nothing replaced. Check disk space and permissions.",
                    "Не удалось сохранить или проверить резервную копию. Данные не заменены. Проверьте место и доступ к файлам.");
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

        internal static string RetryHint(CloudProfiles.Issue issue)
        {
            switch (issue)
            {
                case CloudProfiles.Issue.Storage:
                    return T("Could not save the profile. Check free space and write permissions.",
                        "Не удалось записать профиль. Проверьте свободное место и доступ к файлам.");
                case CloudProfiles.Issue.Account:
                    return T("Check that Steam is running with the correct account.",
                        "Проверьте, что Steam запущен и выбран нужный аккаунт.");
                case CloudProfiles.Issue.Invalid:
                    return T("Unexpected server response. Your profile was not replaced.",
                        "Ошибка в ответе сервера. Ваш профиль остался без изменений.");
                case CloudProfiles.Issue.Update:
                    return T("Update the game to continue syncing.", "Для синхронизации обновите игру.");
                case CloudProfiles.Issue.Timeout:
                    return T("Response timed out. The game will retry automatically.",
                        "Время ожидания истекло. Игра повторит запрос автоматически.");
                default:
                    return T("The server is unavailable or the connection was interrupted. Sync will retry automatically.",
                        "Сервер недоступен или связь прервалась. Игра повторит синхронизацию автоматически.");
            }
        }

        internal static VisualElement StatusBar(PlayerProfile profile)
        {
            var bar = new SyncBar(() => CloudProfiles.SendPending(profile));
            void Update()
            {
                var status = CloudProfiles.Status(profile);
                bar.ShowStatus(status.state, status.seconds, CloudProfiles.LastIssue,
                    CloudProfiles.LastSuccess, profile.appliedActions?.Count ?? 0);
            }
            Update();
            bar.schedule.Execute(Update).Every(500);
            return bar;
        }

        internal sealed class SyncBar : VisualElement
        {
            readonly Label _caption, _detail;
            readonly Button _send;
            (SyncState, int, CloudProfiles.Issue, string, int)? _previous;

            internal SyncBar(Action send)
            {
                name = "profile-cloud-status";
                style.flexDirection = FlexDirection.Row;
                style.alignItems = Align.Center;
                style.flexWrap = Wrap.Wrap;
                style.flexShrink = 0;
                style.marginBottom = 8;
                style.backgroundColor = MenuSkin.Inset;
                style.borderLeftWidth = 4;
                style.paddingLeft = style.paddingRight = 10;
                style.paddingTop = style.paddingBottom = 7;

                var lines = Ui.Column();
                lines.style.flexGrow = 1;
                lines.style.flexShrink = 1;
                lines.style.flexBasis = 258;
                lines.style.minWidth = 0;
                _caption = Line("", Theme.Text, 15, true);
                _caption.name = "cloud-sync-caption";
                _caption.style.marginBottom = 0;
                lines.Add(_caption);
                _detail = Line("", MenuSkin.Muted, 14);
                _detail.name = "cloud-sync-detail";
                _detail.style.marginTop = 3;
                _detail.style.marginBottom = 0;
                lines.Add(_detail);
                Add(lines);

                _send = MenuSkin.Button(T("Sync now", "Синхронизировать"), () =>
                {
                    if (panel != null && _previous?.Item1 == SyncState.Pending) send();
                }, ButtonKind.Secondary, 14);
                _send.name = "gamepad-cloud-sync";
                _send.style.marginTop = 3;
                Add(_send);
            }

            internal void ShowStatus(SyncState state, int seconds, CloudProfiles.Issue issue, string success, int pending)
            {
                var current = (state, seconds, issue, success, pending);
                if (_previous.HasValue && _previous.Value.Equals(current)) return;
                _previous = current;
                bool busy = state == SyncState.Connecting || state == SyncState.Sending;
                string detail = "";
                if (state == SyncState.Retry)
                {
                    detail = RetryHint(issue);
                    if (!string.IsNullOrEmpty(success) && (issue == CloudProfiles.Issue.Network ||
                        issue == CloudProfiles.Issue.Timeout))
                        detail += T($" Last successful sync at {success}.",
                            $" Последняя успешная синхронизация в {success}.");
                }
                else if (state == SyncState.Pending)
                    detail = T("Local changes will sync automatically.", "Локальные изменения отправятся автоматически.");
                else if (busy)
                    detail = state == SyncState.Connecting
                        ? T("Step 1 of 2 · Steam sign-in", "Этап 1 из 2 · Вход через Steam")
                        : T("Step 2 of 2 · Waiting for the server", "Этап 2 из 2 · Ждём ответ сервера");
                else if (state == SyncState.Current && !string.IsNullOrEmpty(success))
                    detail = T($"Last sync at {success}", $"Последняя синхронизация в {success}");
                if (pending > 0 && state != SyncState.Offline && state != SyncState.Conflict)
                    detail = (detail.Length > 0 ? detail.TrimEnd('.') + " · " : "") +
                        T($"Actions awaiting confirmation · {pending}", $"Действий без подтверждения · {pending}");

                _caption.text = "Steam · " + StatusText(state, seconds) +
                    (busy && seconds > 0 ? T($" · up to {seconds} s", $" · до {seconds} с") : "");
                _caption.style.color = state == SyncState.Current ? GameColors.Success :
                    state == SyncState.Offline || state == SyncState.Retry ? Theme.Gold : Theme.Text;
                style.borderLeftColor = busy || state == SyncState.Pending ? new Color(.26f, .68f, 1f) :
                    _caption.style.color.value;
                _detail.text = detail;
                Ui.Show(_detail, detail.Length > 0);
                Ui.Show(_send, state == SyncState.Pending);
            }
        }
    }
}
