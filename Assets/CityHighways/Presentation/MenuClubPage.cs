using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Страница «Клубы и друзья».
    /// - **Мой клуб**: логотип, название и тег, код приглашения, цель недели с полосой прогресса и вкладом каждого
    ///   участника, заработанные логотипы (владелец выбирает герб), рекорды участников с повторами.
    /// - **Найти клуб**: открытые клубы, поиск, вступление по коду; **создать клуб** — название, тег, стартовый логотип.
    /// - **Рекорды друзей**: лучшие результаты друзей Steam на каждой карте — повтор и «Бросить вызов» (рейд).
    /// Всё облачное (Steam + сервер). Без Steam — объяснение и рекорды других профилей этого компьютера.
    /// </summary>
    public sealed class MenuClubPage
    {
        static bool En => LocalizationService.Language == "en";
        enum Tab { Club, Friends, Local, Reports }
        enum RecordOrder { Map, Points, Recent }

        internal Action<GameMode> ShowModeTour;
        readonly Action _openStats;
        readonly Button _refresh;
        readonly Func<IReadOnlyList<Replays.Entry>> _localEntries;
        readonly Action<Ghost, Action<ReplayFile>, Action<string>> _loadReplay;
        bool _mineOnly;
        int _localPage;
        RecordOrder _order;
        readonly RecordFilters _localRules = new RecordFilters();
        readonly RecordFilters _friendRules = new RecordFilters();
        readonly RecordFilters _clubRules = new RecordFilters();
        readonly RecordStandings.Memory _localComparisons = new RecordStandings.Memory();
        readonly RecordStandings.Memory _friendComparisons = new RecordStandings.Memory();
        readonly RecordStandings.Memory _clubComparisons = new RecordStandings.Memory();
        RecordStandings.Memory Comparisons => _tab == Tab.Local ? _localComparisons :
            _tab == Tab.Club ? _clubComparisons : _friendComparisons;
        string _comparisonClub;
        PlayerProfile _comparisonProfile;
        string _clubRecordQuery = "";
        RecordFilters Rules => _tab == Tab.Local ? _localRules : _tab == Tab.Club ? _clubRules : _friendRules;

        readonly CityHighwaysApp _app;
        readonly VisualElement _body;
        readonly ScrollView _scroll;
        readonly float[] _offsets = new float[4];
        readonly Label _status;
        ReportQueueView.Navigation _reportNav = new ReportQueueView.Navigation();
        static string ReportsTitle => En ? "Uploads" : "Отправка";
        Tab _tab = Tab.Club;
        bool _searching, _withSpace;
        SocialDirectory.Order _directoryOrder;
        int _needed = 1;
        string _searchProblem, _foundQuery;
        Action _renderDirectory;
        const int Capacity = 30;

        internal static bool HasVacancy(int members) => members >= 0 && members < Capacity;

        internal static int ClubFree(SocialCloud.ClubBrief club) =>
            club != null && !string.IsNullOrWhiteSpace(club.id) && HasVacancy(club.members)
                ? Capacity - club.members : 0;

        internal static SocialCloud.ClubBrief[] DirectoryEntries(IEnumerable<SocialCloud.ClubBrief> clubs,
            SocialDirectory.Order order, bool freeOnly, int needed)
        {
            needed = Math.Max(1, Math.Min(Capacity, needed));
            return SocialDirectory.Sort(clubs.Where(c => c != null && (!freeOnly || ClubFree(c) >= needed)),
                order, ClubFree, c => c.members >= 0 && c.members <= Capacity ? c.members : -1,
                c => c.name ?? "").ToArray();
        }

        bool Current(VisualElement origin) => _body.Contains(origin) &&
            SocialCloud.BelongsToCurrentSession(_viewSteamAccount, _viewSteamGeneration);
        int _searchRevision;
        string _query = "";
        string _recordMode => Rules.Mode;
        bool _winningRecords => Rules.Wins;
        int _recordRequest;
        string _friendQuery = "";
        string _localQuery = "";
        SocialCloud.ClubBrief[] _found;
        string _viewSteamAccount;
        int _viewSteamGeneration = -1;
        string _newLogo = ClubLogo.Starters[0];
        string _newName = "", _newTag = "", _code = "";
        bool _newOpen = true;
        readonly List<Button> _tabButtons = new List<Button>();

        public VisualElement Root { get; }

        public MenuClubPage(CityHighwaysApp app, Action back, Action openStats = null)
            : this(app, back, openStats, () => Replays.Entries) { }

        internal MenuClubPage(CityHighwaysApp app, Action back, Action openStats,
            Func<IReadOnlyList<Replays.Entry>> localEntries,
            Action<Ghost, Action<ReplayFile>, Action<string>> loadReplay = null)
        {
            _app = app;
            _openStats = openStats;
            _localEntries = localEntries;
            _loadReplay = loadReplay ?? ((ghost, done, failed) => ghost.LoadReplay(done, failed));
            Root = Ui.Column();

            var backButton = MenuSkin.Button(LocalizationService.Get("menu.clubs.001"), back, ButtonKind.Ghost, 15f);
            Ui.MarkBack(Root, back);
            var title = Ui.Text(LocalizationService.Get("menu.clubs.002"), 29f, Theme.Gold, true);
            var header = MenuSectionHeader.Build(backButton, title, MenuIcon.Glyph.Flag);
            var refresh = MenuSkin.Button(LocalizationService.Get("menu.clubs.003"), () =>
            {
                SetStatus(LocalizationService.Get("menu.clubs.004"), MenuSkin.Muted);
                SocialCloud.RefreshClub();
                SocialCloud.RefreshFriends();
                if (_tab == Tab.Club && _renderDirectory != null) Search();
            }, ButtonKind.Secondary, 13f);
            _refresh = refresh;
            _refresh.name = "gamepad-clubs-refresh";
            header.Add(refresh);
            Root.Add(header);

            var tabs = Ui.Row();
            tabs.style.flexWrap = Wrap.Wrap;
            tabs.style.marginBottom = 12f;
            AddTab(tabs, LocalizationService.Get("menu.clubs.005"), Tab.Club);
            AddTab(tabs, LocalizationService.Get("menu.clubs.006"), Tab.Friends);
            AddTab(tabs, LocalizationService.Get("menu.clubs.local"), Tab.Local);
            AddTab(tabs, ReportsTitle, Tab.Reports);
            Root.Add(tabs);

            _status = Ui.Text("", 13f, MenuSkin.Muted);
            _status.enableRichText = false;
            _status.style.marginBottom = 8f;
            _status.style.whiteSpace = WhiteSpace.Normal;
            Root.Add(_status);

            _scroll = MainMenuView.AddMenuViewport(Root, "clubs-scroll");
            _body = Ui.Column();
            _scroll.Add(_body);

            // Облако обновилось — перерисовать, пока страница на экране (подписка снимается, когда меню закрыто).
            Action onChanged = null;
            onChanged = () =>
            {
                if (Root.panel == null)
                {
                    SocialCloud.Changed -= onChanged;
                    return;
                }
                // Polling can refresh the club while the player is typing a code or a name.
                var focused = Root.panel.focusController.focusedElement as VisualElement;
                var field = focused as TextField ?? focused?.GetFirstAncestorOfType<TextField>();
                string key = field != null && _body.Contains(field) ? field.name : null;
                int cursor = field?.cursorIndex ?? 0;
                int anchor = field?.selectIndex ?? 0;
                int generation = _viewSteamGeneration;
                string account = _viewSteamAccount;
                string uploadControl = _tab == Tab.Reports && focused is Button && _body.Contains(focused)
                    ? focused.name : null;
                var profile = Profiles.Active;
                var club = _comparisonClub;
                string recordControl = _tab != Tab.Reports && focused is Button && _body.Contains(focused) &&
                    focused.name?.StartsWith("gamepad-record-", StringComparison.Ordinal) == true ? focused.name : null;
                Rebuild();
                if (recordControl != null && generation == _viewSteamGeneration && account == _viewSteamAccount &&
                    ReferenceEquals(profile, Profiles.Active) && (_tab != Tab.Club || club == _comparisonClub) &&
                    Root.enabledInHierarchy && Root.resolvedStyle.display != DisplayStyle.None)
                {
                    // A positional pick button can now refer to a different person.
                    int pick = recordControl.LastIndexOf("-pick-", StringComparison.Ordinal);
                    if (pick >= 0) recordControl = recordControl.Substring(0, pick) + "-rival";
                    var button = _body.Q<Button>(recordControl);
                    if (button != null && button.enabledInHierarchy) button.Focus();
                    else _tabButtons[(int)_tab].Focus();
                }
                if (!string.IsNullOrEmpty(uploadControl) && generation == _viewSteamGeneration &&
                    account == _viewSteamAccount && _tab == Tab.Reports)
                {
                    var button = _body.Q<Button>(uploadControl);
                    if (!UiGamepadFocus.IsEligible(button, _body) && _reportNav.Expanded != null)
                        button = _body.Q<Button>("gamepad-reports-details-" + _reportNav.Expanded);
                    if (!UiGamepadFocus.IsEligible(button, _body))
                        button = _body.Q<Button>("gamepad-reports-all") ?? _tabButtons[(int)Tab.Reports];
                    button.Focus();
                }
                if (string.IsNullOrEmpty(key) || generation != _viewSteamGeneration || account != _viewSteamAccount) return;
                var replacement = _body.Q<TextField>(key);
                if (replacement == null) return;
                replacement.Focus();
                int length = replacement.value?.Length ?? 0;
                replacement.SelectRange(Mathf.Clamp(cursor, 0, length), Mathf.Clamp(anchor, 0, length));
            };
            SocialCloud.Changed += onChanged;
            Rebuild();
        }

        void AddTab(VisualElement row, string caption, Tab tab)
        {
            var button = MenuSkin.Button(caption, () => SwitchTab(tab), ButtonKind.Secondary, 15f);
            button.style.marginRight = 8f;
            button.name = "gamepad-clubs-tab-" + tab;
            button.style.flexBasis = 170;
            button.style.flexGrow = 1;
            button.style.minHeight = 42;
            button.userData = tab;
            _tabButtons.Add(button);
            row.Add(button);
        }

        void SwitchTab(Tab tab)
        {
            if (_tab == tab) return;
            _offsets[(int)_tab] = _scroll.scrollOffset.y;
            CancelPendingRecord();
            SetStatus("", MenuSkin.Muted);
            _tab = tab;
            Rebuild();
            _tabButtons[(int)tab].Focus();
            var owner = _viewSteamAccount;
            int generation = _viewSteamGeneration;
            _scroll.schedule.Execute(() =>
            {
                if (_tab == tab && _body.panel != null && owner == _viewSteamAccount && generation == _viewSteamGeneration)
                    _scroll.scrollOffset = new Vector2(0f, _offsets[(int)tab]);
            });
        }

        /// <summary>В строке состояния — временная подсказка («Загружаем…»), которую можно стереть при перерисовке.</summary>
        bool _statusTransient;

        void SetStatus(string text, Color color)
        {
            _status.text = text ?? "";
            Ui.Show(_status, !string.IsNullOrEmpty(text));
            _status.style.color = color;
            _statusTransient = color == MenuSkin.Muted;
        }

        void Fail(string error) => SetStatus(error, Theme.Danger);

        public void Rebuild()
        {
            string owner = SocialCloud.CurrentSteamAccount;
            int generation = SocialCloud.CurrentAccountGeneration;
            string club = SocialCloud.Club?.club?.id;
            if (club != _comparisonClub)
            {
                _clubComparisons.Clear();
                _comparisonClub = club;
                _clubRecordQuery = "";
                _clubRules.Reset();
            }
            if (_viewSteamGeneration != generation || _viewSteamAccount != owner ||
                !ReferenceEquals(_comparisonProfile, Profiles.Active))
            {
                // Search results and invite codes are private to the session
                // that fetched them. A -> B -> A must reset these too.
                _comparisonProfile = Profiles.Active;
                _localComparisons.Clear();
                _friendComparisons.Clear();
                _clubComparisons.Clear();
                _viewSteamAccount = owner;
                _viewSteamGeneration = generation;
                unchecked { _searchRevision++; }
                _found = null;
                _searchProblem = _foundQuery = null;
                _withSpace = false;
                _directoryOrder = SocialDirectory.Order.Name;
                _needed = 1;
                _friendQuery = _localQuery = "";
                _clubRecordQuery = "";
                _localRules.Reset();
                _friendRules.Reset();
                _clubRules.Reset();
                _mineOnly = false;
                _order = RecordOrder.Map;
                _localPage = 0;
                _recordRequest++;
                _searching = false;
                _query = "";
                _code = "";
                _newName = "";
                _newTag = "";
                _newLogo = ClubLogo.Starters[0];
                _newOpen = true;
                _reportNav = new ReportQueueView.Navigation();
                Array.Clear(_offsets, 0, _offsets.Length);
                _scroll.scrollOffset = Vector2.zero;
                SetStatus("", MenuSkin.Muted);
            }
            int pending = SocialCloud.PendingReportsForCurrentAccount;
            _tabButtons[(int)Tab.Reports].text = ReportsTitle + (pending == 0 ? "" : " · " + pending);
            foreach (var button in _tabButtons)
                MenuSkin.SelectTab(button, (Tab)button.userData == _tab);
            Ui.Show(_refresh, _tab != Tab.Local && _tab != Tab.Reports && SocialCloud.Available);
            _renderDirectory = null;
            _body.Clear();
            if (_tab == Tab.Reports)
            {
                _body.Add(new ReportQueueView(SocialCloud.CurrentReports(), _reportNav, () => SwitchTab(Tab.Local),
                    retryNow: item => _tab == Tab.Reports && Root.panel != null &&
                        SocialCloud.RetryReport(item, generation)));
                return;
            }
            if (_tab == Tab.Local)
            {
                BuildLocalRecords();
                return;
            }
            if (!SocialCloud.Available)
            {
                if (_statusTransient) SetStatus("", MenuSkin.Muted);
                _body.Add(SocialDirectory.Notice("clubs-offline", SocialCloud.Unavailable,
                    LocalizationService.Get("menu.clubs.007") + LocalizationService.Get("menu.clubs.008"),
                    LocalizationService.Get("menu.clubs.open_local"), () => SwitchTab(Tab.Local)));
                return;
            }
            if (_tab == Tab.Club) BuildClub();
            else BuildFriends();
        }

        static VisualElement Card()
        {
            var card = MenuSkin.Card(18f);
            card.style.backgroundColor = MenuSkin.Surface;
            card.style.marginBottom = 12f;
            Ui.Radius(card, 3f);
            return card;
        }

        // ================================================================== Мой клуб

        void BuildClub()
        {
            var state = SocialCloud.Club;
            if (state == null)
            {
                // Клуб подтягивается сам (SocialCloud.Tick); здесь только показываем, что идёт загрузка или что мешает.
                if (string.IsNullOrEmpty(SocialCloud.Problem)) SetStatus(LocalizationService.Get("menu.clubs.009"), MenuSkin.Muted);
                else
                {
                    Fail(LocalizationService.Get("menu.clubs.010") + SocialCloud.Problem + LocalizationService.Get("menu.clubs.011"));
                    var retry = MenuSkin.Button(LocalizationService.Get("menu.online.retry"), () =>
                    {
                        SetStatus(LocalizationService.Get("menu.clubs.009"), MenuSkin.Muted);
                        SocialCloud.RefreshClub();
                    }, ButtonKind.Secondary, 14);
                    retry.name = "gamepad-club-retry";
                    _body.Add(retry);
                }
                return;
            }
            if (!state.HasClub)
            {
                BuildNoClub();
                return;
            }
            if (_statusTransient) SetStatus("", MenuSkin.Muted);
            var club = state.club;
            _code = "";
            if (_searching || _found != null || _searchProblem != null)
            {
                unchecked { _searchRevision++; }
                _searching = false;
                _found = null;
                _searchProblem = _foundQuery = null;
            }

            // Шапка клуба.
            var head = Card();
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            var logo = new ClubLogo(club.logo, 84f);
            logo.style.marginRight = 18f;
            row.Add(logo);
            var titles = Ui.Column();
            titles.style.flexGrow = 1f;
            row.style.flexWrap = Wrap.Wrap;
            titles.style.flexBasis = 280;
            titles.style.flexShrink = 1;
            var clubName = Ui.Text($"{club.name}  [{club.tag}]", 24f, Theme.Gold, true);
            clubName.enableRichText = false;
            clubName.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(clubName);
            var summary = Ui.Text((En ? $"Members: {state.members?.Length ?? 0} of 30 · weekly goals completed: {state.weeksDone}" : $"Участников: {state.members?.Length ?? 0} из 30 · целей недели выполнено: {state.weeksDone}") +
                               (club.open ? LocalizationService.Get("menu.clubs.012") : LocalizationService.Get("menu.clubs.013")), 13f, MenuSkin.Muted);
            summary.style.whiteSpace = WhiteSpace.Normal;
            titles.Add(summary);
            string inviteCode = club.code;
            if (!string.IsNullOrWhiteSpace(inviteCode))
            {
                titles.Add(MenuInvitation.Display("club-invite", inviteCode, "gamepad-club-copy",
                    LocalizationService.Get("menu.clubs.014"), () =>
                    {
                        if (!Current(head) || SocialCloud.Club?.club?.id != club.id ||
                            SocialCloud.Club?.club?.code != inviteCode) return false;
                        GUIUtility.systemCopyBuffer = inviteCode;
                        SetStatus(LocalizationService.Get("menu.clubs.015"), Theme.Success);
                        return true;
                    }));
            }
            row.Add(titles);
            var buttons = Ui.Column();
            if (club.owner)
            {
                var open = MenuSkin.Button(club.open ? LocalizationService.Get("menu.clubs.016") : LocalizationService.Get("menu.clubs.017"), () => { if (Current(head) && SocialCloud.Club?.club?.id == club.id) SocialCloud.SetClubOpen(!club.open, Fail); }, ButtonKind.Ghost, 13f);
                open.style.marginBottom = 6f;
                buttons.Add(open);
            }
            var leave = MenuSkin.Button(LocalizationService.Get("menu.clubs.018"), null, ButtonKind.Ghost, 14);
            leave.name = "gamepad-club-leave";
            var confirmation = Ui.Row();
            confirmation.style.flexWrap = Wrap.Wrap;
            var cancel = MenuSkin.Button(LocalizationService.Get("menu.invite.cancel"), () =>
            {
                Ui.Show(confirmation, false);
                Ui.Show(leave, true);
                leave.Focus();
            }, ButtonKind.Secondary, 14);
            var confirm = MenuSkin.Button(LocalizationService.Get("menu.clubs.confirm_leave"), () =>
            {
                if (!Current(head) || SocialCloud.Club?.club?.id != club.id) return;
                Ui.Show(confirmation, false);
                Ui.Show(leave, true);
                leave.Focus();
                SocialCloud.LeaveClub(Fail);
            }, ButtonKind.Primary, 14);
            cancel.name = "gamepad-club-stay";
            confirm.name = "gamepad-club-confirm-leave";
            confirmation.Add(cancel);
            confirmation.Add(confirm);
            Ui.Show(confirmation, false);
            leave.clicked += () =>
            {
                Ui.Show(leave, false);
                Ui.Show(confirmation, true);
                cancel.Focus();
            };
            buttons.Add(leave);
            buttons.Add(confirmation);
            row.Add(buttons);
            head.Add(row);
            _body.Add(head);

            // Цель недели.
            var week = state.week;
            if (week != null && !string.IsNullOrEmpty(week.kind))
            {
                var goal = Card();
                var goalHead = Ui.Row();
                goalHead.style.alignItems = Align.Center;
                var flag = new MenuIcon(MenuIcon.Glyph.Flag, 22f, week.completed ? Theme.Success : Theme.Gold);
                flag.style.marginRight = 10f;
                goalHead.Add(flag);
                var goalTitle = Ui.Text(LocalizationService.Get("menu.clubs.019") + SocialCloud.GoalTitle(week.kind, week.target), 18f, Theme.Text, true);
                goalTitle.style.flexGrow = 1f;
                goalHead.Add(goalTitle);
                goalHead.Add(Ui.Text(EndsIn(week.endsAt), 13f, MenuSkin.Muted));
                goal.Add(goalHead);
                var hint = Ui.Text(SocialCloud.GoalHint(week.kind) + LocalizationService.Get("menu.clubs.020"),
                    12f, MenuSkin.Muted);
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.marginTop = 4f;
                goal.Add(hint);
                goal.Add(ProgressBar(week.progress, week.target, week.completed ? Theme.Success : Theme.Gold));
                var numbers = Ui.Text(week.completed
                    ? (En ? $"Completed: {week.progress} of {week.target} {SocialCloud.GoalUnit(week.kind, week.target)} — logo unlocked!" : $"Выполнено: {week.progress} из {week.target} {SocialCloud.GoalUnit(week.kind, week.target)} — логотип получен!")
                    : $"{week.progress} из {week.target} {SocialCloud.GoalUnit(week.kind, week.target)}", 14f, week.completed ? Theme.Success : Theme.Text, true);
                numbers.style.marginTop = 4f;
                goal.Add(numbers);

                // Вклад участников.
                var members = (state.members ?? new SocialCloud.MemberInfo[0]).OrderByDescending(m => m.amount).ToList();
                int top = Math.Max(1, members.Count > 0 ? members.Max(m => m.amount) : 1);
                var list = Ui.Column();
                list.style.marginTop = 12f;
                foreach (var member in members)
                {
                    var line = Ui.Row();
                    line.style.alignItems = Align.Center;
                    line.style.marginBottom = 4f;
                    var name = Ui.Text(member.name + (member.role == "owner" ? " ♛" : "") + (member.me ? LocalizationService.Get("menu.clubs.021") : ""), 14f, member.me ? Theme.Gold : Theme.Text, member.me);
                    name.enableRichText = false;
                name.style.flexShrink = 1;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                name.tooltip = name.text;
                name.style.width = 220f;
                    line.Add(name);
                    var bar = Ui.Box();
                    bar.style.flexGrow = 1f;
                    bar.style.height = 10f;
                    bar.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
                    Ui.Radius(bar, 5f);
                    var fill = Ui.Box();
                    fill.style.height = 10f;
                    fill.style.width = Length.Percent(100f * member.amount / top);
                    fill.style.backgroundColor = member.me ? Theme.Gold : new Color(0.55f, 0.70f, 0.95f);
                    Ui.Radius(fill, 5f);
                    bar.Add(fill);
                    line.Add(bar);
                    var amount = Ui.Number((En ? $"{member.amount} · games {member.games}" : $"{member.amount} · партий {member.games}"), 12f, MenuSkin.Muted);
                    amount.style.width = 140f;
                    amount.style.unityTextAlign = TextAnchor.MiddleRight;
                    line.Add(amount);
                    list.Add(line);
                }
                goal.Add(list);
                _body.Add(goal);
            }

            // Логотипы клуба.
            var logos = Card();
            logos.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.022")));
            var logoRow = Ui.Row();
            logoRow.style.flexWrap = Wrap.Wrap;
            foreach (var item in state.logos ?? new SocialCloud.LogoInfo[0])
            {
                var cell = Ui.Column();
                cell.style.alignItems = Align.Center;
                cell.style.width = 110f;
                cell.style.marginRight = 8f;
                cell.style.marginBottom = 8f;
                Ui.Padding(cell, 8f, 6f);
                Ui.Radius(cell, 3f);
                bool active = item.logo == club.logo;
                cell.style.backgroundColor = active ? new Color(1f, 0.8f, 0.3f, 0.14f) : MenuSkin.Inset;
                cell.Add(new ClubLogo(item.logo, 56f));
                var caption = Ui.Text(string.IsNullOrEmpty(item.week) ? LocalizationService.Get("menu.clubs.023") : $"{ClubLogo.TierTitle(item.logo)} · {item.week}", 11f, MenuSkin.Muted);
                caption.style.marginTop = 4f;
                caption.style.unityTextAlign = TextAnchor.MiddleCenter;
                caption.style.whiteSpace = WhiteSpace.Normal;
                cell.Add(caption);
                if (active) cell.Add(Ui.Text(LocalizationService.Get("menu.clubs.024"), 11f, Theme.Gold, true));
                else if (club.owner)
                {
                    string logoId = item.logo;
                    var use = MenuSkin.Button(LocalizationService.Get("menu.clubs.025"), () => { if (Current(logos) && SocialCloud.Club?.club?.id == club.id) SocialCloud.SetClubLogo(logoId, Fail); }, ButtonKind.Ghost, 11f);
                    use.style.marginTop = 2f;
                    cell.Add(use);
                }
                logoRow.Add(cell);
            }
            logos.Add(logoRow);
            var logoHint = Ui.Text(LocalizationService.Get("menu.clubs.026") +
                                   LocalizationService.Get("menu.clubs.027"), 12f, MenuSkin.Muted);
            logoHint.style.whiteSpace = WhiteSpace.Normal;
            logos.Add(logoHint);
            _body.Add(logos);

            // Рекорды участников — повторы партий клубных товарищей.
            if (state.records != null && state.records.Length > 0)
            {
                var records = Card();
                records.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.028")));
                _body.Add(records);
                BuildCloudRecords(records, state.records, true);
            }
            else _clubComparisons.Clear();
        }

        void BuildNoClub()
        {
            if (_statusTransient) SetStatus("", MenuSkin.Muted);
            var intro = Card();
            intro.Add(Ui.Text(LocalizationService.Get("menu.clubs.029"), 20f, Theme.Text, true));
            var hint = Ui.Text(LocalizationService.Get("menu.clubs.030") +
                               LocalizationService.Get("menu.clubs.031") +
                               LocalizationService.Get("menu.clubs.032"), 13f, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = 4f;
            intro.Add(hint);
            _body.Add(intro);

            // Вступить по коду.
            var join = Card();
            join.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.033")));
            var joinRow = Ui.Row();
            joinRow.style.flexWrap = Wrap.Wrap;
            joinRow.style.alignItems = Align.Center;
            var codeField = Field(_code, MenuInvitation.DraftLimit, LocalizationService.Get("menu.clubs.034"));
            codeField.style.width = 220f;
            codeField.name = "clubs-join-code";
            codeField.style.maxWidth = Length.Percent(100);
            joinRow.Add(codeField);
            joinRow.Add(MenuInvitation.Paste(codeField, false, Fail, MenuInvitation.ClubLimit));
            void JoinByCode()
            {
                if (!Current(join) || _tab != Tab.Club) return;
                if (string.IsNullOrWhiteSpace(_code)) { Fail(LocalizationService.Get("menu.clubs.036")); return; }
                if (!MenuInvitation.TryValue(_code, MenuInvitation.ClubLimit, false, out var invite))
                {
                    Fail(LocalizationService.Get("menu.invite.invalid_code"));
                    codeField.Focus();
                    return;
                }
                SetStatus(LocalizationService.Get("menu.clubs.037"), MenuSkin.Muted);
                SocialCloud.JoinClub(invite, null, Fail);
            }
            var joinButton = MenuSkin.Button(LocalizationService.Get("menu.clubs.035"), JoinByCode, ButtonKind.Primary, 14f);
            joinButton.name = "clubs-join";
            var validation = MenuInvitation.Bind(codeField, joinButton, MenuInvitation.ClubLimit, false, JoinByCode);
            codeField.RegisterValueChangedCallback(e =>
            {
                if (Current(join)) _code = e.newValue;
            });
            joinButton.style.marginLeft = 10f;
            joinRow.Add(joinButton);
            join.Add(joinRow);
            join.Add(validation);
            _body.Add(join);

            // Открытые клубы.
            var find = Card();
            find.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.038")));
            var searchRow = Ui.Row();
            searchRow.style.flexWrap = Wrap.Wrap;
            searchRow.style.alignItems = Align.Center;
            searchRow.style.marginBottom = 8f;
            var search = Field(_query, 32, LocalizationService.Get("menu.clubs.039"));
            search.name = "clubs-find-name";
            search.style.width = 320f;
            search.style.maxWidth = Length.Percent(100f);
            search.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                Search();
            }, TrickleDown.TrickleDown);
            search.RegisterValueChangedCallback(e => { if (Current(find)) _query = e.newValue; });
            searchRow.Add(search);
            var searchButton = MenuSkin.Button(LocalizationService.Get("menu.clubs.040"), Search, ButtonKind.Secondary, 14f);
            searchButton.style.marginLeft = 10f;
            searchRow.Add(searchButton);
            var clear = MenuSkin.Button(LocalizationService.Get("menu.clubs.clear"), () =>
            {
                search.value = "";
                _query = "";
                Search();
            }, ButtonKind.Ghost, 14f);
            clear.name = "clubs-clear-search";
            searchRow.Add(clear);
            find.Add(searchRow);
            var results = Ui.Column();
            var vacancies = MenuSkin.Button("", null, ButtonKind.Secondary, 14);
            vacancies.name = "gamepad-clubs-available";
            searchRow.Add(vacancies);
            var order = MenuSkin.Button(SocialDirectory.SortTitle(_directoryOrder), null, ButtonKind.Secondary, 14);
            order.name = "gamepad-clubs-order";
            order.style.whiteSpace = WhiteSpace.Normal;
            searchRow.Add(order);
            var space = Ui.Row();
            space.style.marginBottom = 6;
            space.style.flexWrap = Wrap.Wrap;
            var less = MenuSkin.Button("−", null, ButtonKind.Secondary, 16);
            var more = MenuSkin.Button("+", null, ButtonKind.Secondary, 16);
            less.name = "gamepad-clubs-less";
            more.name = "gamepad-clubs-more";
            var required = Ui.Text("", 14, Theme.Text, true);
            required.name = "clubs-minimum";
            required.style.flexGrow = 1;
            required.style.unityTextAlign = TextAnchor.MiddleCenter;
            space.Add(less);
            space.Add(required);
            space.Add(more);
            find.Add(space);
            vacancies.clicked += () =>
            {
                if (!Current(find)) return;
                _withSpace = !_withSpace;
                RenderDirectory();
            };
            order.clicked += () =>
            {
                if (!Current(find)) return;
                _directoryOrder = SocialDirectory.Next(_directoryOrder);
                RenderDirectory();
            };
            void Adjust(int delta)
            {
                if (!Current(find)) return;
                _needed = Math.Max(1, Math.Min(Capacity, _needed + delta));
                RenderDirectory();
                if (!less.enabledSelf) more.Focus();
                else if (!more.enabledSelf) less.Focus();
            }
            less.clicked += () => Adjust(-1);
            more.clicked += () => Adjust(1);
            void ResetDirectory()
            {
                if (!Current(find)) return;
                _withSpace = false;
                _needed = 1;
                _query = "";
                search.SetValueWithoutNotify("");
                _directoryOrder = SocialDirectory.Order.Name;
                search.Focus();
                if (!string.IsNullOrEmpty(_foundQuery) || _searchProblem != null) Search();
                else RenderDirectory();
            }
            find.Add(results);
            _body.Add(find);
            _renderDirectory = RenderDirectory;
            if (_found == null && !_searching && _searchProblem == null) Search();
            else RenderDirectory();

            void RenderDirectory()
            {
                if (!_body.Contains(find)) return;
                results.Clear();
                order.text = SocialDirectory.SortTitle(_directoryOrder);
                Ui.Show(space, _withSpace);
                Ui.SetEnabled(less, _needed > 1);
                Ui.SetEnabled(more, _needed < Capacity);
                required.text = string.Format(LocalizationService.Get("menu.online.seats"), _needed);
                vacancies.text = (_withSpace ? "✓ " : "") + LocalizationService.Get("menu.clubs.vacancies");
                void Message(string value, Color color)
                {
                    var note = Ui.Text(value, 14, color);
                    note.enableRichText = false;
                    note.style.whiteSpace = WhiteSpace.Normal;
                    note.style.marginBottom = 6;
                    results.Add(note);
                }
                if (_searching)
                {
                    Message(LocalizationService.Get("menu.clubs.041"), MenuSkin.Muted);
                    return;
                }
                if (!string.IsNullOrEmpty(_searchProblem))
                {
                    Message(_searchProblem, Theme.Danger);
                    var retry = MenuSkin.Button(LocalizationService.Get("menu.online.retry"), Search,
                        ButtonKind.Secondary, 14);
                    retry.name = "gamepad-clubs-retry-search";
                    results.Add(retry);
                    if (_found != null) Message(LocalizationService.Get("menu.clubs.previous"), Theme.Gold);
                }
                if (_found == null) return;
                bool stale = !string.IsNullOrEmpty(_searchProblem);
                var clubs = DirectoryEntries(_found, _directoryOrder, _withSpace, _needed);
                if (clubs.Length == 0)
                {
                    bool filtered = _withSpace || !string.IsNullOrEmpty(_foundQuery);
                    results.Add(SocialDirectory.Notice("clubs-empty", SocialDirectory.Text("no_clubs"),
                        LocalizationService.Get(_withSpace && _found.Length != 0 ? "menu.clubs.no_vacancies" : "menu.clubs.042"),
                        filtered ? SocialDirectory.Text("clear") : LocalizationService.Get("menu.online.009"),
                        filtered ? (Action)ResetDirectory : Search));
                    return;
                }
                string title = string.IsNullOrEmpty(_foundQuery) ? LocalizationService.Get("menu.clubs.038") : _foundQuery;
                Message($"{title}   ·   {clubs.Length}/{_found.Length}", MenuSkin.Muted);
                if (stale) Message(SocialDirectory.Text("stale_clubs"), Theme.Gold);
                var rows = Ui.Column();
                results.Add(rows);
                var pager = new MenuPager("gamepad-clubs-page", 6, (start, end) =>
                {
                    rows.Clear();
                    for (int i = start; i < end; i++) rows.Add(DirectoryRow(clubs[i], stale, i));
                });
                results.Add(pager);
                pager.Show(clubs.Length);
            }

            // Создать клуб.
            var create = Card();
            create.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.043")));
            var fields = Ui.Row();
            fields.style.flexWrap = Wrap.Wrap;
            fields.style.alignItems = Align.Center;
            var nameField = Field(_newName, 32, LocalizationService.Get("menu.clubs.044"));
            nameField.name = "clubs-create-name";
            nameField.style.width = 360f;
            nameField.style.maxWidth = Length.Percent(100);
            nameField.RegisterValueChangedCallback(e => { if (Current(create)) _newName = e.newValue; });
            fields.Add(nameField);
            var tagField = Field(_newTag, 4, LocalizationService.Get("menu.clubs.045"));
            tagField.name = "clubs-create-tag";
            tagField.style.width = 110f;
            tagField.style.marginLeft = 10f;
            tagField.RegisterValueChangedCallback(e => { if (Current(create)) _newTag = e.newValue.ToUpperInvariant(); });
            fields.Add(tagField);
            var openButton = MenuSkin.Button(_newOpen ? LocalizationService.Get("menu.clubs.046") : LocalizationService.Get("menu.clubs.047"), () => { _newOpen = !_newOpen; Rebuild(); }, ButtonKind.Ghost, 13f);
            openButton.style.marginLeft = 10f;
            fields.Add(openButton);
            create.Add(fields);
            var logosRow = Ui.Row();
            logosRow.style.marginTop = 10f;
            logosRow.style.flexWrap = Wrap.Wrap;
            foreach (var starter in ClubLogo.Starters)
            {
                string logoId = starter;
                var cell = Ui.Box();
                cell.pickingMode = PickingMode.Position;
                Ui.Padding(cell, 6f, 6f);
                Ui.Radius(cell, 3f);
                cell.style.marginRight = 6f;
                cell.style.backgroundColor = logoId == _newLogo ? new Color(1f, 0.8f, 0.3f, 0.22f) : MenuSkin.Inset;
                cell.Add(new ClubLogo(logoId, 48f));
                cell.name = "club-logo-" + logoId;
                void ChooseLogo()
                {
                    Ui.ButtonClicked?.Invoke();
                    _newLogo = logoId;
                    Rebuild();
                    _body.Q<VisualElement>(cell.name)?.Focus();
                }
                cell.RegisterCallback<ClickEvent>(_ => ChooseLogo());
                GamepadSelectable.Attach(cell, ChooseLogo, () => _scroll.ScrollTo(cell));
                logosRow.Add(cell);
            }
            create.Add(logosRow);
            var createButton = MenuSkin.Button(LocalizationService.Get("menu.clubs.043"), () =>
            {
                if (!Current(create)) return;
                if ((_newName ?? "").Trim().Length < 3) { Fail(LocalizationService.Get("menu.clubs.048")); return; }
                if ((_newTag ?? "").Trim().Length < 2) { Fail(LocalizationService.Get("menu.clubs.049")); return; }
                SetStatus(LocalizationService.Get("menu.clubs.050"), MenuSkin.Muted);
                SocialCloud.CreateClub(_newName.Trim(), _newTag.Trim(), _newLogo, _newOpen, Fail);
            }, ButtonKind.Primary, 16f);
            createButton.style.marginTop = 12f;
            createButton.style.alignSelf = Align.FlexStart;
            createButton.style.minWidth = 220f;
            create.Add(createButton);
            _body.Add(create);
        }

        VisualElement DirectoryRow(SocialCloud.ClubBrief club, bool stale, int index)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 6;
            row.style.backgroundColor = MenuSkin.Inset;
            Ui.Radius(row, 3);
            Ui.Padding(row, 6, 10);
            var logo = new ClubLogo(club.logo, 38);
            logo.style.marginRight = 10;
            row.Add(logo);
            var name = Ui.Text($"{club.name}  [{club.tag}]", 15, Theme.Text, true);
            name.enableRichText = false;
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.whiteSpace = WhiteSpace.Normal;
            var details = Ui.Column();
            details.style.flexBasis = 188;
            details.style.flexGrow = 1;
            details.style.flexShrink = 1;
            details.Add(name);
            SocialDirectory.Occupancy(details, club.members, Capacity);
            row.Add(details);
            bool available = !stale && ClubFree(club) > 0;
            string count = club.members >= 0 && club.members <= Capacity ? $"{club.members}/{Capacity}" : "—";
            row.Add(Ui.Text(count, 14, MenuSkin.Muted));
            var enter = MenuSkin.Button(LocalizationService.Get(available ? "menu.clubs.035" :
                stale || club.members != Capacity ? "menu.online.unavailable" : "menu.online.full"), () =>
            {
                if (!available || !Current(row) || _tab != Tab.Club || SocialCloud.Club?.HasClub != false) return;
                SetStatus(LocalizationService.Get("menu.clubs.037"), MenuSkin.Muted);
                SocialCloud.JoinClub(null, club.id, Fail);
            }, ButtonKind.Secondary, 14);
            enter.name = "gamepad-clubs-enter-" + index;
            Ui.SetEnabled(enter, available);
            enter.style.marginLeft = 10;
            row.Add(enter);
            return row;
        }

        void Search()
        {
            if (_renderDirectory == null || !SocialCloud.BelongsToCurrentSession(_viewSteamAccount, _viewSteamGeneration)) return;
            // A later query must win even when the previous HTTP request
            // completes after it. Reject results from old Steam sessions.
            unchecked { _searchRevision++; }
            int requestId = _searchRevision;
            string owner = SocialCloud.CurrentSteamAccount;
            int generation = SocialCloud.CurrentAccountGeneration;
            string query = (_query ?? "").Trim();
            _searching = true;
            _searchProblem = null;
            _renderDirectory();
            SocialCloud.ListClubs(query, clubs =>
            {
                if (requestId != _searchRevision ||
                    !SocialCloud.BelongsToCurrentSession(owner, generation)) return;
                _searching = false;
                _found = clubs ?? Array.Empty<SocialCloud.ClubBrief>();
                _foundQuery = query;
                _renderDirectory?.Invoke();
            }, error =>
            {
                if (requestId != _searchRevision ||
                    !SocialCloud.BelongsToCurrentSession(owner, generation)) return;
                _searching = false;
                // Do not discard the last completed list or replace the active input on error.
                _searchProblem = string.IsNullOrWhiteSpace(error) ? LocalizationService.Get("menu.clubs.search_failed") : error;
                _renderDirectory?.Invoke();
            });
        }

        // ================================================================== Рекорды друзей

        internal static bool MatchesRecordMode(string selected, string mode) =>
            string.IsNullOrEmpty(selected) || selected == mode;

        internal void CancelPendingRecord()
        {
            _recordRequest++;
            if (_statusTransient) SetStatus("", MenuSkin.Muted);
        }

        internal static bool LocalRecord(string source) => source == "local" || source == "self";

        void RecordModes(VisualElement parent, IEnumerable<string> paths, bool legacy)
        {
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginBottom = 8;
            void Change(string id, Action apply)
            {
                if (!_body.Contains(row) || (_tab != Tab.Local && !Current(row))) return;
                CancelPendingRecord();
                Comparisons.Clear();
                apply();
                Rules.Visible = 6;
                if (_tab == Tab.Local) _localPage = 0;
                Rebuild();
                _body.Q<Button>(id)?.Focus();
            }
            void Mode(string value, string key)
            {
                string id = "gamepad-record-mode-" + (value == "" ? "all" : value);
                var button = MenuSkin.Button(LocalizationService.Get(key), () =>
                {
                    if (_recordMode != value) Change(id, () => Rules.SelectMode(value));
                }, _recordMode == value ? ButtonKind.Primary : ButtonKind.Secondary, 14);
                button.name = id;
                button.style.flexGrow = 1;
                button.style.marginRight = 5;
                row.Add(button);
            }
            Mode("", "menu.clubs.all_modes");
            Mode("classic", "menu.clubs.055");
            Mode("coop", "menu.clubs.054");
            var wins = MenuSkin.Button((_winningRecords ? "✓ " : "") + SocialDirectory.Text("wins"), () =>
            {
                Change("gamepad-record-wins", () => Rules.Wins = !Rules.Wins);
            }, _winningRecords ? ButtonKind.Primary : ButtonKind.Secondary, 14);
            wins.name = "gamepad-record-wins";
            wins.style.marginRight = 5;
            row.Add(wins);
            var clear = MenuSkin.Button(SocialDirectory.Text("clear"), () =>
            {
                if (_body.Contains(row)) ResetRecords();
            }, ButtonKind.Ghost, 14);
            clear.name = "gamepad-record-reset";
            row.Add(clear);
            parent.Add(row);
            parent.Add(Rules.Controls(paths, legacy, Change));
        }

        void ResetRecords()
        {
            if (_tab == Tab.Local)
            {
                _localQuery = "";
                _mineOnly = false;
                _order = RecordOrder.Map;
                _localPage = 0;
            }
            else if (_tab == Tab.Club) _clubRecordQuery = "";
            else _friendQuery = "";
            CancelPendingRecord();
            Comparisons.Clear();
            Rules.Reset();
            Rebuild();
            _body.Q<Button>("gamepad-record-mode-all")?.Focus();
        }

        void BuildFriends()
        {
            if (_statusTransient) SetStatus("", MenuSkin.Muted);
            var card = Card();
            card.Add(Ui.SectionTitle(LocalizationService.Get("menu.clubs.051")));
            var records = SocialCloud.FriendRecords;
            _body.Add(card);
            if (records.Count == 0)
            {
                _friendComparisons.Clear();
                card.Add(SocialDirectory.Notice("friends-empty", SocialDirectory.Text("no_friends"),
                    LocalizationService.Get("menu.clubs.052") + LocalizationService.Get("menu.clubs.053"),
                    LocalizationService.Get("menu.clubs.003"), () =>
                    {
                        if (Current(card)) SocialCloud.RefreshFriends();
                    }));
            }
            else BuildCloudRecords(card, records, false);
        }

        internal void BuildCloudRecords(VisualElement card, IReadOnlyList<SocialCloud.RecordInfo> records, bool club)
        {
            var rules = Rules;
            var comparisons = RecordStandings.Cloud(records, rules.Wins, club, _viewSteamAccount);
            var memory = club ? _clubComparisons : _friendComparisons;
            memory.Refresh(comparisons.Values);
            string prefix = club ? "club-record" : "friend-record";
            RecordModes(card, records.Where(r => r != null).Select(r => r.mapPath),
                records.Any(r => r?.ruleCode == 0));
            var results = Ui.Column();
            string initial = club ? _clubRecordQuery : _friendQuery;
            MenuSearchBar search = null;
            search = new MenuSearchBar(prefix + "-search", LocalizationService.Get("menu.clubs.find_record"), initial, Render);
            card.Add(search);
            card.Add(results);
            Render(initial);

            void Render(string query)
            {
                if (!_body.Contains(card)) return;
                if (query != (club ? _clubRecordQuery : _friendQuery))
                {
                    CancelPendingRecord();
                    memory.Clear();
                    rules.Visible = 6;
                }
                if (club) _clubRecordQuery = query;
                else _friendQuery = query;
                var terms = MenuSearchBar.Terms(query);
                var filtered = records.Where(r => r != null && MatchesRecordMode(_recordMode, r.mode) &&
                    rules.Matches(r) && (!_winningRecords || r.won) &&
                    MenuSearchBar.Matches($"{r.name} {RecordTitle(r)} {r.date} {r.score}", terms)).ToList();
                search.Count(filtered.Count, records.Count);
                results.Clear();
                if (filtered.Count == 0)
                {
                    results.Add(SocialDirectory.Notice("friends-filtered", SocialDirectory.Text("no_records"),
                        SocialDirectory.Text("adjust"), SocialDirectory.Text("clear"), () =>
                        {
                            if (_body.Contains(card)) ResetRecords();
                        }));
                    return;
                }
                // Apply the display limit across all groups, even with one player per map.
                var ordered = filtered.GroupBy(r => (r.mode, r.mapPath, r.ruleCode))
                    .OrderBy(g => RecordTitle(g.First())).ThenBy(g => g.Key.mapPath, StringComparer.Ordinal)
                    .SelectMany(g => g.OrderByDescending(r => r.score).ThenBy(r => r.id)).ToList();
                // A score change can move an expanded card below "Show more".
                int lastOpen = ordered.FindLastIndex(r => comparisons.TryGetValue(r, out var table) &&
                    memory.Get(table) != null);
                if (lastOpen >= rules.Visible) rules.Visible = (lastOpen / 6 + 1) * 6;
                var list = Ui.Column();
                list.name = prefix + "-results";
                results.Add(list);
                int shown = 0;
                var more = MenuSkin.Button(LocalizationService.Get("menu.clubs.show_more"), null, ButtonKind.Ghost, 14);
                more.name = "gamepad-" + prefix + "-more";
                more.clicked += () =>
                {
                    if (!_body.Contains(more)) return;
                    rules.Visible = shown + 6;
                    Append();
                };
                results.Add(more);
                Append();

                void Append()
                {
                    int end = Math.Min(rules.Visible, ordered.Count);
                    while (shown < end)
                    {
                        var record = ordered[shown++];
                        var ghost = RecordStandings.CloudGhost(record, club, _viewSteamAccount);
                        comparisons.TryGetValue(record, out var comparison);
                        list.Add(GhostRow(ghost, RecordTitle(record), comparison));
                    }
                    Ui.Show(more, shown < ordered.Count);
                }
            }
        }

        /// <summary>Рекорды всех профилей этого компьютера (по сохранённым повторам).</summary>
        void BuildLocalRecords()
        {
            string me = Profiles.Active?.name ?? "";
            var source = _localEntries();
            var all = RecordFilters.LocalLeaders(source, false);
            var entries = _winningRecords ? RecordFilters.LocalLeaders(source, true) : all;
            var comparisons = RecordStandings.Local(entries, me);
            _localComparisons.Refresh(comparisons.Values);
            var overview = Card();
            overview.name = "local-overview";
            var heading = Ui.Row();
            heading.style.alignItems = Align.Center;
            heading.style.flexWrap = Wrap.Wrap;
            var icon = new MenuIcon(MenuIcon.Glyph.Trophy, 26, Theme.Gold);
            icon.style.marginRight = 10;
            heading.Add(icon);
            var title = Ui.Text(LocalizationService.Get("menu.clubs.056"), 19, Theme.Gold, true);
            title.style.flexGrow = 1;
            title.style.whiteSpace = WhiteSpace.Normal;
            heading.Add(title);
            if (_openStats != null)
            {
                var stats = MenuSkin.Button(LocalizationService.Get("menu.stats.002"), _openStats, ButtonKind.Secondary, 15);
                stats.name = "gamepad-local-stats";
                heading.Add(stats);
            }
            overview.Add(heading);
            var hint = Ui.Text(LocalizationService.Get(all.Count == 0 ? "menu.clubs.local_empty" :
                "menu.clubs.local_intro"), 14, MenuSkin.Muted);
            hint.style.whiteSpace = WhiteSpace.Normal;
            hint.style.marginTop = 6;
            overview.Add(hint);
            _body.Add(overview);
            if (all.Count == 0) return;

            RecordModes(_body, all.Select(e => e.mapPath), false);
            var card = Card();
            var bar = Ui.Row();
            bar.style.flexWrap = Wrap.Wrap;
            bar.style.alignItems = Align.Center;
            bar.style.marginBottom = 8;
            var totals = Ui.Text("", 15, Theme.Text, true);
            totals.name = "local-totals";
            totals.style.flexGrow = 1;
            totals.style.whiteSpace = WhiteSpace.Normal;
            bar.Add(totals);
            var mine = MenuSkin.Button((_mineOnly ? "✓ " : "") + LocalizationService.Get("menu.clubs.mine"), () =>
            {
                if (!_body.Contains(card)) return;
                _localComparisons.Clear();
                _mineOnly = !_mineOnly;
                _localPage = 0;
                Rebuild();
                _body.Q<Button>("gamepad-local-mine")?.Focus();
            }, _mineOnly ? ButtonKind.Primary : ButtonKind.Secondary, 14);
            mine.name = "gamepad-local-mine";
            mine.style.marginRight = 8;
            bar.Add(mine);
            void SortButton(RecordOrder order, string key)
            {
                string id = "gamepad-local-sort-" + order;
                var sort = MenuSkin.Button(LocalizationService.Get(key), () =>
                {
                    if (!_body.Contains(card) || _order == order) return;
                    _localComparisons.Clear();
                    _order = order;
                    _localPage = 0;
                    Rebuild();
                    _body.Q<Button>(id)?.Focus();
                }, ButtonKind.Secondary, 14);
                sort.name = id;
                sort.style.marginLeft = 4;
                MenuSkin.SelectTab(sort, order == _order);
                bar.Add(sort);
            }
            SortButton(RecordOrder.Map, "menu.clubs.order_map");
            SortButton(RecordOrder.Points, "menu.clubs.order_points");
            SortButton(RecordOrder.Recent, "menu.clubs.order_recent");
            card.Add(bar);

            var localRows = new List<(Replays.Entry entry, string text, bool self, string title)>();
            var empty = SocialDirectory.Notice("local-filtered", SocialDirectory.Text("no_records"),
                SocialDirectory.Text("adjust"), SocialDirectory.Text("clear"), ResetRecords);
            var matches = new List<(Replays.Entry entry, bool self, string title)>();
            var page = Ui.Column();
            page.name = "local-results";
            const int pageSize = 6;
            var pager = new MenuPager("gamepad-local-page", pageSize, (start, end) =>
            {
                if (_localPage != start / pageSize) _localComparisons.Clear();
                _localPage = start / pageSize;
                page.Clear();
                for (int i = start; i < end; i++)
                {
                    var item = matches[i];
                    comparisons.TryGetValue(item.entry, out var comparison);
                    var row = GhostRow(Ghost.FromEntry(item.entry, item.self), item.title, comparison);
                    row.name = "local-record-" + i;
                    page.Add(row);
                }
            });
            MenuSearchBar search = null;
            search = new MenuSearchBar("local-record-search", LocalizationService.Get("menu.clubs.find_record"), _localQuery, Filter);
            card.Add(search);
            var ordered = _order == RecordOrder.Recent ? entries.OrderByDescending(e => e.date, StringComparer.Ordinal) :
                _order == RecordOrder.Points ? entries.OrderByDescending(e => e.authorScore) :
                entries.OrderBy(e => RecordFilters.City(e.mapPath, e.map)).ThenByDescending(e => e.authorScore);
            foreach (var entry in ordered.ThenBy(e => e.id, StringComparer.Ordinal).Take(Replays.Keep))
            {
                bool self = string.Equals(entry.author, me, StringComparison.OrdinalIgnoreCase);
                string mode = entry.mode == "coop"
                    ? LocalizationService.Get("menu.clubs.054") + " · " + CoopDifficultyText.Title(entry.coopDifficulty)
                    : LocalizationService.Get("menu.clubs.055");
                string scenario = ScenarioMenuLocalization.Title((ScenarioKind)entry.ScenarioId);
                string description = $"{RecordFilters.BoardTitle(entry.mapPath, entry.map)} · {mode} · {scenario}";
                localRows.Add((entry, $"{entry.author} {description} {entry.authorScore} {entry.date}", self, description));
            }
            card.Add(page);
            card.Add(pager);
            card.Add(empty);
            _body.Add(card);
            Filter(_localQuery);
            void Filter(string query)
            {
                if (!_body.Contains(card)) return;
                if (_localQuery != query)
                {
                    _localComparisons.Clear();
                    _localPage = 0;
                }
                _localQuery = query;
                var terms = MenuSearchBar.Terms(query);
                matches.Clear();
                foreach (var item in localRows)
                    if ((!_mineOnly || item.self) && MatchesRecordMode(_recordMode, item.entry.mode) &&
                        Rules.Matches(item.entry) && MenuSearchBar.Matches(item.text, terms))
                        matches.Add((item.entry, item.self, item.title));
                totals.text = string.Format(LocalizationService.Get("menu.clubs.local_totals"), matches.Count,
                    matches.Select(m => m.entry.author).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                    matches.Select(m => m.entry.mapPath).Distinct().Count());
                search.Count(matches.Count, all.Count);
                int anchor = matches.FindIndex(item => comparisons.TryGetValue(item.entry, out var table) &&
                    _localComparisons.Get(table) != null);
                if (anchor >= 0) _localPage = anchor / pageSize;
                pager.Show(matches.Count, _localPage);
                Ui.Show(empty, matches.Count == 0);
            }
        }

        static string RecordTitle(SocialCloud.RecordInfo record)
        {
            string mode = LocalizationService.Get(record.mode == "coop" ? "menu.clubs.054" : "menu.clubs.055");
            string rules = LocalizationService.Language == "en" ? "Legacy record" : "Архивный рекорд";
            if (SocialReplayMatch.TryRules(record, out int scenario, out int difficulty))
            {
                rules = ScenarioMenuLocalization.Title((ScenarioKind)scenario);
                if (record.mode == "coop") rules += " · " + CoopDifficultyText.Title(difficulty);
            }
            return $"{RecordFilters.BoardTitle(record.mapPath, record.mapName)} · {mode} · {rules}";
        }

        VisualElement GhostRow(Ghost ghost, string where, RecordStandings comparison, string prefix = "")
        {
            var row = Ui.Row();
            row.style.borderLeftWidth = 4;
            row.style.borderLeftColor = ghost.Won ? GameColors.Success : MenuSkin.Edge;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 6f;
            row.style.backgroundColor = MenuSkin.Inset;
            Ui.Radius(row, 3f);
            Ui.Padding(row, 6f, 12f);
            var texts = Ui.Column();
            texts.style.flexGrow = 1f;
            texts.style.flexShrink = 1;
            texts.style.minWidth = 0;
            string player = ghost.Source == "self" ? LocalizationService.Get("menu.clubs.057") : ghost.Name;
            string points = En ? "pts" : "очк.";
            var result = Ui.Text($"{player} — {ghost.Score} {points}{(ghost.Won ? LocalizationService.Get("menu.clubs.058") : "")}", 15f, Theme.Text, true);
            var details = Ui.Text(where + (string.IsNullOrEmpty(ghost.Date) ? "" : " · " + ShortDate(ghost.Date)), 14f, MenuSkin.Muted);
            result.name = "record-player";
            details.name = "record-details";
            result.enableRichText = details.enableRichText = false;
            result.style.whiteSpace = details.style.whiteSpace = WhiteSpace.Normal;
            texts.Add(result);
            texts.Add(details);
            row.Add(texts);
            row.style.flexWrap = Wrap.Wrap;
            texts.style.flexBasis = 230;
            var watch = MenuSkin.Button(LocalizationService.Get("menu.clubs.059"), null, ButtonKind.Secondary, 14);
            string recordKey = prefix + (ghost.RecordId > 0 ? "cloud-" + ghost.RecordId : "local-" + ghost.ReplayId);
            watch.name = "gamepad-record-watch-" + recordKey;
            watch.style.marginLeft = 8f;
            row.Add(watch);
            // Add restored panels only once all primary actions are present.
            void AddComparison() => comparison?.Attach(row, recordKey, Comparisons,
                () => ghost.RecordId > 0 ? Current(row) : _body.Contains(row),
                (rival, caption) => GhostRow(rival, caption, null, recordKey + "-vs-"));
            // Viewing an old replay does not require mode access. Do not
            // offer training or start a download for an impossible raid.
            Button raid = null;
            var mode = ghost.IsCoop ? GameMode.Coop : GameMode.Classic;
            bool locked = !ModeAccess.Open(Profiles.Active, mode);
            bool loading = false;
            int request = 0;
            // Collapsing the comparison or choosing a different opponent
            // must not open the old replay when a late response arrives.
            if (prefix.Length > 0)
                row.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    if (loading && request == _recordRequest) CancelPendingRecord();
                });
            void Load(bool challenge)
            {
                bool local = ghost.RecordId == 0 && LocalRecord(ghost.Source);
                if (loading || !_body.Contains(row) || (!local && !Current(row))) return;
                if (challenge && raid == null) return;
                if (challenge && !ModeAccess.Open(Profiles.Active, mode))
                {
                    CancelPendingRecord();
                    ShowModeTour?.Invoke(mode);
                    return;
                }
                var owner = Profiles.Active;
                int ticket = ++_recordRequest;
                request = ticket;
                int generation = _viewSteamGeneration;
                string account = _viewSteamAccount;
                var tab = _tab;
                loading = true;
                Ui.SetEnabled(watch, false);
                if (raid != null) Ui.SetEnabled(raid, false);
                SetStatus(LocalizationService.Get(challenge ? "menu.clubs.063" : "menu.clubs.060"), MenuSkin.Muted);
                bool Complete()
                {
                    loading = false;
                    Ui.SetEnabled(watch, true);
                    if (raid != null) Ui.SetEnabled(raid, true);
                    return ticket == _recordRequest && _tab == tab && Root.panel != null &&
                        (prefix.Length == 0 || _body.Contains(row)) &&
                        ReferenceEquals(owner, Profiles.Active) &&
                        Root.resolvedStyle.display != DisplayStyle.None &&
                        (local || SocialCloud.BelongsToCurrentSession(account, generation));
                }
                _loadReplay(ghost, replay =>
                {
                    if (!Complete()) return;
                    SetStatus("", MenuSkin.Muted);
                    if (challenge)
                    {
                        var issue = RecordRaid.Check(ghost);
                        if (issue != RecordRaid.Issue.None) { Fail(RecordRaid.Message(issue)); return; }
                        _app.StartRaid(ghost);
                    }
                    else _app.ShowRecordReplay(ghost, watch);
                }, error =>
                {
                    if (!Complete()) return;
                    Fail(error);
                    if (_body.Contains(row)) (challenge ? raid : watch).Focus();
                });
            }
            watch.clicked += () => Load(false);
            if (!RecordRaid.SupportsMap(ghost.MapPath))
            {
                watch.text = En ? "Watch replay" : "Смотреть повтор";
                watch.tooltip = RecordRaid.Message(RecordRaid.Issue.Map);
                watch.style.whiteSpace = WhiteSpace.Normal;
                AddComparison();
                return row;
            }
            raid = MenuSkin.Button(ghost.Source == "self" ? LocalizationService.Get("menu.clubs.061") :
                LocalizationService.Get("menu.clubs.062"), null, ButtonKind.Primary, 14);
            raid.name = "gamepad-record-raid-" + recordKey;
            if (locked) raid.text = ModeTour.UnlockCaption;
            raid.clicked += () => Load(true);
            raid.style.marginLeft = 8f;
            raid.style.minWidth = 175;
            raid.tooltip = locked ? ModeAccess.Step(Profiles.Active, mode) : En ? "Raid: play the same map, deck and opponents as the record holder, taking their seat." : "Рейд: та же карта, та же колода и те же соперники, что в партии рекордсмена. Вы садитесь на его место.";
            row.Add(raid);
            AddComparison();
            return row;
        }

        // ================================================================== Мелочи

        static VisualElement ProgressBar(int value, int target, Color color)
        {
            var bar = Ui.Box();
            bar.style.height = 16f;
            bar.style.marginTop = 10f;
            bar.style.backgroundColor = new Color(1f, 1f, 1f, 0.08f);
            Ui.Radius(bar, 3f);
            var fill = Ui.Box();
            fill.style.height = 16f;
            fill.style.width = Length.Percent(Mathf.Clamp01(target > 0 ? value / (float)target : 0f) * 100f);
            fill.style.backgroundColor = color;
            Ui.Radius(fill, 3f);
            bar.Add(fill);
            return bar;
        }

        static TextField Field(string value, int maxLength, string placeholder)
        {
            var field = new TextField { value = value ?? "", maxLength = maxLength };
            field.textEdition.placeholder = placeholder;
            field.style.height = 38f;
            field.style.fontSize = 15f;
            var input = field.Q(className: TextField.inputUssClassName) ?? field;
            input.style.backgroundColor = MenuSkin.Inset;
            input.style.color = Theme.Text;
            Ui.Radius(input, 3f);
            Ui.Border(input, 1f, Theme.Line);
            Ui.Padding(input, 4f, 10f);
            return field;
        }

        static string EndsIn(string iso)
        {
            if (!DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var end)) return "";
            var left = end.ToUniversalTime() - DateTime.UtcNow;
            if (left.TotalHours < 1) return LocalizationService.Get("menu.clubs.064");
            if (left.TotalDays < 1) return En ? $"{(int)left.TotalHours}h left this week" : $"до конца недели {(int)left.TotalHours} ч";
            return En ? $"{(int)left.TotalDays}d {left.Hours}h left this week" : $"до конца недели {(int)left.TotalDays} дн. {left.Hours} ч";
        }

        static string ShortDate(string date) =>
            DateTime.TryParse(date, out var d) ? d.ToString("dd.MM.yyyy") : date ?? "";
    }
}
