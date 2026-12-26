using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Страница «Счётчик партий» — дашборд: карточка игрока с сериями, график очков за 10 партий, кольцо побед,
    /// тепловая карта дорог, сравнение с соперниками, история партий (цветная полоска, трофеи, фильтры,
    /// обзор партии по клику), игроки и персонажи с аватарами. Данные — cityhighways_stats.jsonl (StatsLog).
    /// </summary>
    public static class MenuStatsPage
    {
        public static VisualElement Build(Action back, Action show, Action rebuild) => new StatsView(back, rebuild).Root;
    }

    // The journal is local. Account totals can include matches from other devices.
    internal sealed class ProfileJournal
    {
        internal sealed class Results
        {
            internal int Played { get; private set; }
            internal int Wins { get; private set; }
            internal int High { get; private set; }
            internal long Score { get; private set; }
            internal long Completed { get; private set; }
            internal string LastDate { get; private set; }
            internal double Average => Played == 0 ? 0 : Score / (double)Played;
            internal bool Add(GameStat game, PlayerStat row)
            {
                bool record = Played == 0 || row.total > High;
                if (record) High = row.total;
                Played++;
                if (row.winner) Wins++;
                Score += row.total;
                Completed += Math.Max(0, ModeTabs.Of(game) == GameMode.Magnate ? row.delivered : row.completedContracts);
                LastDate = game.date;
                return record;
            }
        }

        readonly Results[] _modes = { new Results(), new Results(), new Results() };
        internal Results For(GameMode mode) => _modes[(int)mode];
        internal readonly string Owner;
        internal int Count { get; private set; }

        internal ProfileJournal(IEnumerable<GameStat> games, string playerId)
        {
            Owner = playerId;
            if (string.IsNullOrWhiteSpace(playerId) || games == null) return;
            string key = "id:" + playerId;
            foreach (var game in games)
            {
                var row = Player(game, key);
                if (row == null) continue;
                For(ModeTabs.Of(game)).Add(game, row);
                Count++;
            }
        }

        internal static PlayerStat Player(GameStat game, string key)
        {
            if (game?.results == null || string.IsNullOrEmpty(key)) return null;
            foreach (var row in game.results)
                if (row?.kind == "human" && string.Equals(StatsLog.Identity(row), key, StringComparison.OrdinalIgnoreCase))
                    return row;
            return null;
        }

        // Calculate records in journal order, before applying date or text filters.
        internal static HashSet<GameStat> Records(IEnumerable<GameStat> games, string key)
        {
            var records = new HashSet<GameStat>();
            var modes = new[] { new Results(), new Results(), new Results() };
            foreach (var game in games)
            {
                var row = Player(game, key);
                if (row != null && modes[(int)ModeTabs.Of(game)].Add(game, row)) records.Add(game);
            }
            return records;
        }
    }

    sealed class StatsView
    {
        static bool En => LocalizationService.Language == "en";
        // Names stored inside map assets remain in their original language; localize only UI display.
        static string PlaceLabel(string name)
        {
            if (!En || string.IsNullOrEmpty(name)) return name;
            switch (name)
            {
                case "Москва": return "Moscow";
                case "Амстердам": return "Amsterdam";
                case "Чунцин": return "Chongqing";
                case "Париж": return "Paris";
                case "Берлин": return "Berlin";
                case "Центр": return "Centre";
                case "Восток": return "East";
                case "Запад": return "West";
                case "Север": return "North";
                case "Юг": return "South";
                case "Музейный квартал": return "Museum Quarter";
                case "Юго-Запад": return "Southwest";
                case "Замоскворечье": return "Zamoskvorechye";
            }
            const string ru = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
            string[] latin = { "a", "b", "v", "g", "d", "e", "yo", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "kh", "ts", "ch", "sh", "shch", "", "y", "", "e", "yu", "ya" };
            var result = new System.Text.StringBuilder();
            foreach (char c in name)
            {
                int index = ru.IndexOf(char.ToLowerInvariant(c));
                if (index < 0) { result.Append(c); continue; }
                string part = latin[index];
                result.Append(char.IsUpper(c) && part.Length > 0
                    ? char.ToUpperInvariant(part[0]) + part.Substring(1) : part);
            }
            return result.ToString();
        }

        static string DisplayScenario(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            foreach (ScenarioKind scenario in Enum.GetValues(typeof(ScenarioKind)))
                if (name == Scenarios.Title(scenario))
                    return ScenarioMenuLocalization.Title(scenario);
            return name;
        }

        [Flags]
        internal enum HistoryFilter { All = 0, Wins = 1, Online = 2, Week = 4, Replay = 8, Personal = 16, Losses = 32, Records = 64, Month = 128 }

        internal static HistoryFilter ToggleHistory(HistoryFilter current, HistoryFilter flag)
        {
            if (flag == HistoryFilter.All) return HistoryFilter.All;
            if (flag == HistoryFilter.Wins) current &= ~HistoryFilter.Losses;
            if (flag == HistoryFilter.Losses) current &= ~HistoryFilter.Wins;
            if (flag == HistoryFilter.Week) current &= ~HistoryFilter.Month;
            if (flag == HistoryFilter.Month) current &= ~HistoryFilter.Week;
            return current ^ flag;
        }

        internal static bool MatchesResult(HistoryFilter filter, PlayerStat row, bool record)
        {
            if ((filter & HistoryFilter.Losses) != 0 && (row == null || row.winner)) return false;
            if ((filter & HistoryFilter.Records) != 0 && (!record || row == null)) return false;
            return true;
        }

        internal static string Progress(string key) => LocalizationService.Get("profile.progress." + key);
        internal static string Progress(string key, params object[] values) => string.Format(Progress(key), values);

        internal static bool IncludesGame(HistoryFilter filter, GameStat game, bool won, bool replay, DateTime now)
        {
            if (game == null || ((filter & HistoryFilter.Wins) != 0 && !won) ||
                ((filter & HistoryFilter.Online) != 0 && !game.online) ||
                ((filter & HistoryFilter.Replay) != 0 && !replay)) return false;
            int days = (filter & HistoryFilter.Week) != 0 ? 7 : (filter & HistoryFilter.Month) != 0 ? 30 : 0;
            return days == 0 || (ParseDate(game.date) is DateTime d && d >= now.AddDays(-days) && d <= now);
        }

        readonly Action _rebuild;
        /// <summary>Все партии журнала и партии выбранного режима (по ним строится весь дашборд).</summary>
        readonly List<GameStat> _all;
        List<GameStat> _games;
        readonly VisualElement _body, _tabs;
        List<string> _humans;
        /// <summary>Выбранная вкладка режима — запоминается, пока игра открыта.</summary>
        static GameMode s_lastMode = GameMode.Magnate;
        GameMode _mode;
        string _player;
        readonly Dictionary<string, string> _labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string PlayerLabel(string key) => key != null && _labels.TryGetValue(key, out var label) ? label : "—";

        static string DisplayPlayer(PlayerStat row, string ownerKey)
        {
            if (row.kind != "human") return LocalizationService.Get(row.kind == "random" ? "menu.stats.095" : "menu.stats.096");
            if (string.Equals(Key(row), ownerKey, StringComparison.OrdinalIgnoreCase)) return Profiles.Active.name;
            if (row.guest) return row.name + (En ? " · Guest " : " · Гость ") + (row.seat + 1);
            return row.name + (En ? " · Archive" : " · Архив");
        }
        HistoryFilter _filter = HistoryFilter.All;
        string _historyQuery = "";
        bool _pieByCharacter;
        enum Pane { Overview, History, Compare }
        Pane _pane;
        int _window = 5;
        int _historyPage;
        readonly Dictionary<GameMode, (string player, HistoryFilter filter, string query, int page)> _historyByMode =
            new Dictionary<GameMode, (string, HistoryFilter, string, int)>();
        List<GameStat> _selection;
        VisualElement _overlay, _historyFocus;
        readonly ScrollView _history;
        readonly VisualElement _header;
        static readonly Dictionary<string, CityMap> Maps = new Dictionary<string, CityMap>();

        public VisualElement Root { get; }

        ProfileJournal _journal;
        internal ProfileJournal Journal
        {
            get
            {
                string id = Profiles.Book.playerId;
                if (_journal == null || _journal.Owner != id) _journal = new ProfileJournal(_all, id);
                return _journal;
            }
        }

        public StatsView(Action back, Action rebuild, GameMode? personalMode = null)
            : this(back, rebuild, personalMode, StatsLog.LoadAll()) { }

        internal StatsView(Action back, Action rebuild, GameMode? personalMode, List<GameStat> games)
        {
            _rebuild = rebuild;
            _all = games;
            _mode = personalMode ?? s_lastMode;
            if (personalMode.HasValue)
            {
                _pane = Pane.History;
                _filter = HistoryFilter.Personal;
            }
            Root = Ui.Column();
            Root.style.minHeight = 0f;
            Root.style.flexShrink = 1f;

            var backButton = MenuSkin.Button(LocalizationService.Get("menu.stats.001"), back, ButtonKind.Ghost, 15f);
            var title = Ui.Text(LocalizationService.Get("menu.stats.002"), 29f, Theme.Gold, true);
            var header = MenuSectionHeader.Build(backButton, title, MenuIcon.Glyph.Chart);
            _header = header;
            if (_all.Count > 0) header.Add(ResetButton());
            Root.Add(header);

            // Вкладки режимов: у каждого режима — своя статистика.
            _tabs = Ui.Column();
            Root.Add(_tabs);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            _history = scroll;
            scroll.name = "stats-main-scroll";
            scroll.style.height = InterfaceLayout.StatsHistoryHeight;
            scroll.style.minHeight = 0f;
            scroll.style.flexShrink = 1f;
            Ui.StyleScroller(scroll);
            Root.Add(scroll);
            _body = Ui.Column();
            scroll.Add(_body);
            ApplyMode();
            Rebuild();
        }

        /// <summary>Партии и игроки выбранного режима; игрок по умолчанию — активный профиль.</summary>
        void ApplyMode()
        {
            _games = _all.Where(g => ModeTabs.Of(g) == _mode).ToList();
            string ownerKey = "id:" + Profiles.EnsurePlayerId(Profiles.Book);
            _labels.Clear();
            var groups = _games.SelectMany(g => g.results).GroupBy(Key, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var group in groups) _labels[group.Key] = DisplayPlayer(group.Last(), ownerKey);
            _humans = groups.Where(g => g.First().kind == "human")
                .OrderByDescending(g => string.Equals(g.Key, ownerKey, StringComparison.OrdinalIgnoreCase)).ThenByDescending(g => g.Count())
                .Select(g => g.Key).ToList();
            // A profile shortcut can outlive a journal reset. Never substitute a guest.
            if ((_filter & HistoryFilter.Personal) != 0 && _player == null && !_humans.Contains(ownerKey, StringComparer.OrdinalIgnoreCase))
            {
                _labels[ownerKey] = Profiles.Active.name;
                _humans.Insert(0, ownerKey);
            }
            _player = _humans.FirstOrDefault(n => string.Equals(n, _player, StringComparison.OrdinalIgnoreCase))
                ?? _humans.FirstOrDefault();
        }

        string ModeNote(GameMode mode)
        {
            int count = _all.Count(g => ModeTabs.Of(g) == mode);
            return count == 0 ? LocalizationService.Get("menu.stats.003") : $"{count} {Plural(count, LocalizationService.Get("menu.stats.004"), LocalizationService.Get("menu.stats.005"), LocalizationService.Get("menu.stats.006"))}";
        }

        VisualElement EmptyCard()
        {
            var empty = MenuSkin.Card(30f);
            empty.style.backgroundColor = MenuSkin.Surface;
            empty.style.alignItems = Align.Center;
            empty.Add(new MenuIcon(ModeTabs.Glyph(_mode), 48f, Theme.Gold));
            empty.Add(Ui.Text((En ? $"No games played in {ModeTabs.Title(_mode)} mode yet" : $"В режиме «{ModeTabs.Title(_mode)}» ещё ни одной партии"), 22f, Theme.Text, true));
            string hint = _mode == GameMode.Magnate
                ? LocalizationService.Get("menu.stats.007")
                : _mode == GameMode.Coop
                ? LocalizationService.Get("menu.stats.008")
                : LocalizationService.Get("menu.stats.009");
            var label = Ui.Text(hint, 14f, MenuSkin.Muted);
            label.style.marginTop = 8f;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            empty.Add(label);
            return empty;
        }

        internal const int PlayersPerPage = 6;
        internal static int PlayerPageStart(int selected, int count) =>
            Mathf.Clamp(selected, 0, Mathf.Max(0, count - 1)) / PlayersPerPage * PlayersPerPage;

        VisualElement PlayerChooser()
        {
            var chooser = Ui.Column();
            chooser.style.marginBottom = 10f;
            var controls = Ui.Row();
            controls.style.alignItems = Align.Center;
            var title = Ui.Text(LocalizationService.Get("menu.stats.010"), 14f, MenuSkin.Muted, true);
            title.style.flexGrow = 1f;
            controls.Add(title);
            var chips = Ui.Row();
            chips.style.flexWrap = Wrap.Wrap;
            int start = PlayerPageStart(_humans.IndexOf(_player), _humans.Count);
            var prev = MenuSkin.Button("‹", null, ButtonKind.Secondary, 17f);
            var next = MenuSkin.Button("›", null, ButtonKind.Secondary, 17f);
            var range = Ui.Text("", 14f, Theme.Gold, true);
            range.style.marginLeft = range.style.marginRight = 10f;
            prev.tooltip = LocalizationService.Get("menu.stats.players_prev");
            next.tooltip = LocalizationService.Get("menu.stats.players_next");
            if (_humans.Count > PlayersPerPage)
            {
                controls.Add(prev);
                controls.Add(range);
                controls.Add(next);
            }
            chooser.Add(controls);
            chooser.Add(chips);
            void Show(int index)
            {
                start = PlayerPageStart(index, _humans.Count);
                int end = Math.Min(start + PlayersPerPage, _humans.Count);
                range.text = $"{start + 1}–{end} / {_humans.Count}";
                prev.SetEnabled(start > 0);
                next.SetEnabled(end < _humans.Count);
                chips.Clear();
                for (int i = start; i < end; i++)
                {
                    string chosen = _humans[i];
                    bool active = string.Equals(chosen, _player, StringComparison.OrdinalIgnoreCase);
                    var chip = MenuSkin.Button(PlayerLabel(chosen), () =>
                    {
                        if (chosen == _player) return;
                        _player = chosen;
                        _historyPage = 0;
                        Rebuild();
                        _body.Q("stats-selected-player")?.Focus();
                    }, active ? ButtonKind.Primary : ButtonKind.Secondary, 13f);
                    if (active) chip.name = "stats-selected-player";
                    chip.style.marginRight = 8f;
                    chip.style.minHeight = 32f;
                    chip.style.maxWidth = 250f;
                    chip.style.whiteSpace = WhiteSpace.NoWrap;
                    chip.style.overflow = Overflow.Hidden;
                    chip.style.textOverflow = TextOverflow.Ellipsis;
                    chip.enableRichText = false;
                    chip.tooltip = PlayerLabel(chosen);
                    chips.Add(chip);
                }
            }
            prev.clicked += () => { Show(start - PlayersPerPage); if (!prev.enabledSelf) next.Focus(); };
            next.clicked += () => { Show(start + PlayersPerPage); if (!next.enabledSelf) prev.Focus(); };
            Show(start);
            return chooser;
        }

        void Rebuild()
        {
            _tabs.Clear();
            _tabs.Add(ModeTabs.Build(_mode, mode =>
            {
                if (_mode == mode) return;
                _historyByMode[_mode] = (_player, _filter, _historyQuery, _historyPage);
                _history.scrollOffset = Vector2.zero;
                _mode = s_lastMode = mode;
                _historyByMode.TryGetValue(mode, out var saved);
                _player = saved.player;
                _filter = saved.filter;
                _historyQuery = saved.query ?? "";
                _historyPage = saved.page;
                _pieByCharacter = false;
                ApplyMode();
                Rebuild();
            }, ModeNote));
            _body.Clear();
            _selection = null;
            if (_games.Count == 0)
            {
                _body.Add(EmptyCard());
                Ui.Appear(_body);
                return;
            }
            bool magnate = _mode == GameMode.Magnate;
            var navigation = Ui.Row();
            navigation.style.flexWrap = Wrap.Wrap;
            navigation.style.marginBottom = 8;
            void Tab(Pane pane, string key)
            {
                string id = "gamepad-stats-" + key;
                var tab = Chip(LocalizationService.Get("menu.stats." + key), _pane == pane, () =>
                {
                    if (!_tabs.Contains(navigation) || _pane == pane) return;
                    _pane = pane;
                    _history.scrollOffset = Vector2.zero;
                    Rebuild();
                    _tabs.Q(id)?.Focus();
                });
                tab.name = id;
                tab.style.minHeight = 40;
                tab.style.fontSize = 15;
                tab.style.flexBasis = 154;
                tab.style.flexGrow = 1;
                navigation.Add(tab);
            }
            Tab(Pane.Overview, "overview");
            Tab(Pane.History, "history");
            Tab(Pane.Compare, "compare");
            _tabs.Add(navigation);
            if (_humans.Count > 1) _body.Add(PlayerChooser());
            if (_player != null && !string.Equals(_player, "id:" + Profiles.Book.playerId, StringComparison.OrdinalIgnoreCase))
            {
                var note = Caption(Progress("archive", PlayerLabel(_player)), 14, MenuSkin.Muted, 4);
                note.name = "stats-archive-note";
                note.enableRichText = false;
                note.style.marginBottom = 8;
                _body.Add(note);
            }

            if (_pane == Pane.History) _body.Add(History());
            else
            {
                var mine = MyGames();
                if (_pane == Pane.Overview)
                {
                    if (mine.Count > 0) _body.Add(RecentCard(mine));
                    _body.Add(Cards(PlayerCard(mine), ScoreCard(mine), PieCard(mine)));
                    _body.Add(magnate ? MagnateCard(mine) : HeatCard(mine));
                }
                else
                {
                    _body.Add(TotalsRow());
                    var comparison = Ui.Row();
                    comparison.style.flexWrap = Wrap.Wrap;
                    comparison.style.alignItems = Align.FlexStart;
                    comparison.style.marginBottom = 12;
                    var scores = CompareCard(mine);
                    scores.style.flexBasis = 500;
                    scores.style.maxWidth = Length.Percent(100);
                    scores.style.marginRight = 10;
                    comparison.Add(scores);
                    if (!magnate)
                    {
                        var characters = CharactersBlock();
                        characters.style.width = InterfaceLayout.StatsCharactersWidth;
                        characters.style.maxWidth = Length.Percent(100);
                        comparison.Add(characters);
                        comparison.name = "stats-comparison-columns";
                        MenuViewport.Columns(comparison, characters, scores, InterfaceLayout.StatsCharactersWidth, 500f, 10f);
                    }
                    _body.Add(comparison);
                    _body.Add(Players());
                }
            }
            Ui.Appear(_body);
        }

        static VisualElement Cards(params VisualElement[] cards)
        {
            var row = Ui.Row();
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Stretch;
            foreach (var card in cards)
            {
                card.style.flexBasis = 284;
                card.style.flexGrow = 1;
                card.style.maxWidth = Length.Percent(100);
                card.style.marginBottom = 12;
                row.Add(card);
            }
            return row;
        }

        internal static (int wins, double average, int count) Recent(
            List<(GameStat game, PlayerStat me)> mine, int size, int skip)
        {
            int end = Math.Max(0, mine.Count - Math.Max(0, skip));
            int start = Math.Max(0, end - Math.Max(0, size));
            int wins = 0;
            long score = 0;
            for (int i = start; i < end; i++)
            {
                if (mine[i].me.winner) wins++;
                score += mine[i].me.total;
            }
            return (wins, end == start ? 0d : score / (double)(end - start), end - start);
        }

        VisualElement RecentCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.recent"));
            card.style.marginBottom = 12;
            var controls = Ui.Row();
            controls.style.flexWrap = Wrap.Wrap;
            controls.style.alignItems = Align.Center;
            foreach (int size in new[] { 5, 10 })
            {
                string id = "gamepad-stats-window-" + size;
                var button = Chip(size.ToString(), _window == size, () =>
                {
                    if (!_body.Contains(card) || _window == size) return;
                    _window = size;
                    Rebuild();
                    _body.Q(id)?.Focus();
                });
                button.name = id;
                controls.Add(button);
            }
            var latest = Recent(mine, _window, 0);
            var prior = Recent(mine, _window, _window);
            var totals = Ui.Text(string.Format(LocalizationService.Get("menu.stats.recent_values"),
                latest.wins, latest.count, latest.average), 16, Theme.Gold, true);
            totals.style.marginLeft = 12;
            totals.style.whiteSpace = WhiteSpace.Normal;
            controls.Add(totals);
            card.Add(controls);
            string delta = prior.count == _window
                ? string.Format(LocalizationService.Get("menu.stats.changes"), _window,
                    latest.wins - prior.wins, latest.average - prior.average)
                : string.Format(LocalizationService.Get("menu.stats.more"), _window, 2 * _window - mine.Count);
            card.Add(Caption(delta, 13, MenuSkin.Muted, 5));
            var strip = Ui.Row();
            strip.style.flexWrap = Wrap.Wrap;
            _selection = mine.Skip(mine.Count - latest.count).Reverse().Select(entry => entry.game).ToList();
            for (int i = mine.Count - 1; i >= mine.Count - latest.count; i--)
            {
                var (game, me) = mine[i];
                var button = MenuSkin.Button((me.winner ? "✓ " : "× ") + me.total, null, ButtonKind.Secondary, 14);
                button.clicked += () => { if (_body.Contains(card)) OpenSummary(game, button); };
                button.name = "gamepad-stats-recent-" + i;
                button.tooltip = ShortDate(game.date) + " · " + PlaceLabel(game.map);
                button.style.borderBottomWidth = 3;
                button.style.borderBottomColor = me.winner ? GameColors.Success : GameColors.Danger;
                button.style.flexGrow = 1;
                button.style.minWidth = 90;
                button.style.minHeight = 42;
                button.style.marginTop = button.style.marginRight = 5;
                strip.Add(button);
            }
            card.Add(strip);
            return card;
        }

        /// <summary>Партии выбранного игрока: (партия, его строка), от старых к новым.</summary>
        List<(GameStat game, PlayerStat me)> MyGames() =>
            _games.Select(g => (game: g, me: Mine(g)))
                .Where(x => x.me != null).ToList();

        // ================================================================== Дашборд

        static VisualElement Widget(string title, float width = 0f)
        {
            var card = MenuSkin.Card(16f);
            card.style.maxWidth = Length.Percent(100);
            if (width > 0f) card.style.width = width;
            else
            {
                card.style.flexGrow = 1f;
                card.style.flexShrink = 0f;
            }
            card.Add(Ui.SectionTitle(title));
            return card;
        }

        VisualElement PlayerCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.011"), 300f);
            card.style.marginRight = 12f;
            var name = Ui.Text(PlayerLabel(_player), 22f, Theme.Text, true);
            name.enableRichText = false;
            name.style.whiteSpace = WhiteSpace.NoWrap;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            name.tooltip = name.text;
            card.Add(name);
            int wins = mine.Count(x => x.me.winner);
            int percent = mine.Count > 0 ? Mathf.RoundToInt(100f * wins / mine.Count) : 0;
            card.Add(Caption((En ? $"Games: {mine.Count} · wins: {wins} ({percent}%)" : $"Партий: {mine.Count} · побед: {wins} ({percent}%)"), 14f, MenuSkin.Muted, 2f));

            // Серии: текущая (победы или поражения подряд) и лучшая серия побед.
            int current = 0;
            bool currentWins = mine.Count > 0 && mine[mine.Count - 1].me.winner;
            for (int i = mine.Count - 1; i >= 0 && mine[i].me.winner == currentWins; i--) current++;
            int best = 0, run = 0;
            foreach (var x in mine)
            {
                run = x.me.winner ? run + 1 : 0;
                best = Mathf.Max(best, run);
            }
            var streak = Ui.Row();
            streak.style.alignItems = Align.Center;
            streak.style.marginTop = 14f;
            streak.style.backgroundColor = currentWins ? new Color(0.95f, 0.45f, 0.15f, 0.16f) : new Color(0.35f, 0.65f, 0.95f, 0.16f);
            Ui.Radius(streak, 3f);
            Ui.Padding(streak, 10f, 12f);
            var icon = new MenuIcon(currentWins ? MenuIcon.Glyph.Flame : MenuIcon.Glyph.Snow, 34f,
                currentWins ? new Color(1f, 0.55f, 0.20f) : new Color(0.55f, 0.80f, 1f));
            icon.style.marginRight = 12f;
            streak.Add(icon);
            var texts = Ui.Column();
            if (mine.Count == 0) texts.Add(Ui.Text(LocalizationService.Get("menu.stats.012"), 16f, Theme.Text, true));
            else if (currentWins)
            {
                texts.Add(Ui.Text((En ? $"Winning streak: {current}" : $"Серия побед: {current}"), 18f, new Color(1f, 0.65f, 0.30f), true));
                texts.Add(Ui.Text(current >= 3 ? LocalizationService.Get("menu.stats.013") : LocalizationService.Get("menu.stats.014"), 12f, MenuSkin.Muted));
            }
            else
            {
                texts.Add(Ui.Text((En ? $"Losing streak: {current} losses" : $"Холодная серия: {current} {Plural(current, "поражение", LocalizationService.Get("menu.stats.015"), LocalizationService.Get("menu.stats.016"))}"), 16f, new Color(0.60f, 0.82f, 1f), true));
                texts.Add(Ui.Text(LocalizationService.Get("menu.stats.017"), 12f, MenuSkin.Muted));
            }
            streak.Add(texts);
            card.Add(streak);
            card.Add(Caption((En ? $"Best winning streak: {best}" : $"Лучшая серия побед: {best}"), 13f, Theme.Text, 10f));
            if (mine.Count > 0)
            {
                card.Add(Caption((En ? $"Best score: {mine.Max(x => x.me.total)} · average: {mine.Average(x => x.me.total):0}" : $"Лучший счёт: {mine.Max(x => x.me.total)} · средний: {mine.Average(x => x.me.total):0}"), 13f, Theme.Text, 4f));
                int achievements = mine.Sum(x => x.me.achievements?.Length ?? 0);
                if (achievements > 0) card.Add(Caption((En ? $"Achievements earned in games: {achievements}" : $"Достижений за партии: {achievements}"), 13f, Theme.Gold, 4f));
            }
            return card;
        }

        VisualElement ScoreCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.018"));
            card.style.marginRight = 12f;
            var last = mine.Skip(Mathf.Max(0, mine.Count - 10)).ToList();
            if (last.Count == 0)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.019"), 13f, MenuSkin.Muted, 4f));
                return card;
            }
            var chart = new ScoreLineChart(170f);
            chart.SetPoints(last.Select(x => (ShortDate(x.game.date), x.me.total, x.me.winner)));
            card.Add(chart);
            if (last.Count >= 4)
            {
                int half = last.Count / 2;
                float early = (float)last.Take(half).Average(x => x.me.total);
                float late = (float)last.Skip(half).Average(x => x.me.total);
                float delta = late - early;
                card.Add(Caption(Mathf.Abs(delta) < 2f ? LocalizationService.Get("menu.stats.020")
                    : delta > 0 ? (En ? $"Improving: recent games average {delta:0} points higher than earlier games." : $"Растёте: последние партии в среднем на {delta:0} очк. выше прежних.")
                    : (En ? $"Declining: recent games average {-delta:0} points lower than earlier games." : $"Спад: последние партии в среднем на {-delta:0} очк. ниже прежних."),
                    13f, Mathf.Abs(delta) < 2f ? MenuSkin.Muted : delta > 0 ? GameColors.Success : GameColors.Danger, 6f));
            }
            card.Add(Caption(LocalizationService.Get("menu.stats.021"), 11f, MenuSkin.Muted, 4f));
            return card;
        }

        VisualElement PieCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(_pieByCharacter ? LocalizationService.Get("menu.stats.022") : LocalizationService.Get("menu.stats.023"), 300f);
            card.style.alignItems = Align.Center;
            if (_mode != GameMode.Magnate)
            {
                var toggle = Ui.Row();
                toggle.style.marginBottom = 8f;
                toggle.Add(Chip(LocalizationService.Get("menu.stats.024"), !_pieByCharacter, () => { _pieByCharacter = false; Rebuild(); }));
                toggle.Add(Chip(LocalizationService.Get("menu.stats.025"), _pieByCharacter, () => { _pieByCharacter = true; Rebuild(); }));
                card.Add(toggle);
            }
            else _pieByCharacter = false;
            var donut = new DonutChart(150f);
            card.Add(donut);
            var legend = Ui.Column();
            legend.style.marginTop = 8f;
            legend.style.alignSelf = Align.Stretch;
            int wins = mine.Count(x => x.me.winner);
            if (!_pieByCharacter)
            {
                donut.Set(new[] { ((float)wins, GameColors.Success), ((float)(mine.Count - wins), GameColors.Danger) },
                    mine.Count > 0 ? $"{Mathf.RoundToInt(100f * wins / mine.Count)}%" : "—", LocalizationService.Get("menu.stats.026"));
                legend.Add(LegendLine(GameColors.Success, LocalizationService.Get("menu.stats.027"), wins.ToString()));
                legend.Add(LegendLine(GameColors.Danger, LocalizationService.Get("menu.stats.028"), (mine.Count - wins).ToString()));
            }
            else
            {
                var byCharacter = mine.Where(x => x.me.winner && !string.IsNullOrEmpty(x.me.character))
                    .GroupBy(x => x.me.character).Select(g => (name: g.Key, count: g.Count())).OrderByDescending(x => x.count).ToList();
                var slices = new List<(float, Color)>();
                for (int i = 0; i < byCharacter.Count; i++)
                {
                    var color = Palette.PlayerColor(i);
                    slices.Add((byCharacter[i].count, color));
                    legend.Add(LegendLine(color, byCharacter[i].name, byCharacter[i].count.ToString()));
                }
                donut.Set(slices, wins.ToString(), LocalizationService.Get("menu.stats.026"));
                if (byCharacter.Count == 0) legend.Add(Caption(LocalizationService.Get("menu.stats.029"), 12f, MenuSkin.Muted, 0f));
            }
            card.Add(legend);
            return card;
        }

        static VisualElement LegendLine(Color color, string name, string value)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.marginTop = 3f;
            var dot = Ui.Box();
            dot.style.width = 10f;
            dot.style.height = 10f;
            dot.style.marginRight = 8f;
            dot.style.backgroundColor = color;
            Ui.Radius(dot, 5f);
            row.Add(dot);
            var label = Ui.Text(name, 13f, Theme.Text);
            label.style.flexGrow = 1f;
            row.Add(label);
            row.Add(Ui.Number(value, 13f, Theme.Text, true));
            return row;
        }

        // Game history stores original labels. Never cache language-dependent strings
        // or use translated UI text as a stored-data key.
        static readonly string[] ReputationOrder = { "Новичок", "Любитель", "Профи", "Мастер", "Легенда" };
        static readonly string[] DifficultyOrder = { "Лёгкая", "Обычная", "Сложная", "Эксперт" };

        static string RankLabel(int index) => LocalizationService.Get("menu.stats." + (30 + index).ToString("000"));
        static string DifficultyLabel(int index) => LocalizationService.Get("menu.stats." + (35 + index).ToString("000"));

        static int RankIndex(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < ReputationOrder.Length; i++)
                if (name == ReputationOrder[i] || name == RankLabel(i) ||
                    name == (i == 0 ? "Novice" : i == 1 ? "Amateur" : i == 2 ? "Pro" : i == 3 ? "Master" : "Legend") ||
                    (i == 0 && name == "Beginner") || (i == 4 && name == "Legendary"))
                    return i;
            return -1;
        }

        static int DifficultyIndex(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            for (int i = 0; i < DifficultyOrder.Length; i++)
                if (name == DifficultyOrder[i] || name == DifficultyLabel(i) ||
                    name == (i == 0 ? "Easy" : i == 1 ? "Normal" : i == 2 ? "Hard" : "Expert")) return i;
            return -1;
        }

        static string DisplayRank(string name)
        {
            int index = RankIndex(name);
            return index >= 0 ? RankLabel(index) : name;
        }

        static string DisplayDifficulty(string name)
        {
            int index = DifficultyIndex(name);
            return index >= 0 ? DifficultyLabel(index) : name;
        }

        /// <summary>Магнат: средние за партию (доставки, заказы мэрии, пробки, проезд, хабы, потери), лучшая репутация, победы по сложности.</summary>
        VisualElement MagnateCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.039"));
            card.style.marginRight = 12f;
            if (mine.Count == 0)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.040"), 13f, MenuSkin.Muted, 4f));
                return card;
            }
            var grid = Ui.Row();
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginTop = 4f;
            void Stat(string caption, string value, string note, Color color)
            {
                var tile = Ui.Column();
                tile.style.width = 154f;
                tile.style.marginRight = 6f;
                tile.style.marginBottom = 6f;
                tile.style.backgroundColor = MenuSkin.Inset;
                Ui.Radius(tile, 3f);
                Ui.Padding(tile, 8f, 10f);
                tile.Add(Ui.Text(caption, 11f, MenuSkin.Muted));
                tile.Add(Ui.Number(value, 20f, color, true));
                if (note != null) tile.Add(Ui.Text(note, 10f, MenuSkin.Muted));
                grid.Add(tile);
            }
            float Avg(Func<PlayerStat, int> f) => (float)mine.Average(x => f(x.me));
            Stat(LocalizationService.Get("menu.stats.041"), $"{Avg(r => r.delivered):0.#}", (En ? $"total {mine.Sum(x => x.me.delivered)}" : $"всего {mine.Sum(x => x.me.delivered)}"), Theme.Text);
            Stat(LocalizationService.Get("menu.stats.042"), $"{Avg(r => r.mayorOrders):0.#}", (En ? $"total {mine.Sum(x => x.me.mayorOrders)}" : $"всего {mine.Sum(x => x.me.mayorOrders)}"), Theme.Gold);
            Stat(LocalizationService.Get("menu.stats.043"), $"{Avg(r => r.jams):0.#}", null, Avg(r => r.jams) > 3f ? GameColors.Danger : Theme.Text);
            Stat(LocalizationService.Get("menu.stats.044"), $"{Avg(r => r.tollsEarned - r.tollsPaid):+0.#;−0.#;0}", $"+{mine.Sum(x => x.me.tollsEarned)} / −{mine.Sum(x => x.me.tollsPaid)}", Theme.Text);
            Stat(LocalizationService.Get("menu.stats.045"), $"{Avg(r => r.hubFees):0.#}", LocalizationService.Get("menu.stats.046"), Theme.Text);
            Stat(LocalizationService.Get("menu.stats.047"), $"{mine.Sum(x => x.me.perishableOnTime)}", (En ? $"lost cargo: {mine.Sum(x => x.me.losses)}" : $"потерь грузов: {mine.Sum(x => x.me.losses)}"), GameColors.Success);
            card.Add(grid);

            int bestRank = mine.Select(x => RankIndex(x.me.reputation)).DefaultIfEmpty(-1).Max();
            if (bestRank >= 0)
                card.Add(Caption((En ? $"Best reputation: {RankLabel(bestRank)} {new string('★', bestRank + 1)}" : $"Лучшая репутация: {RankLabel(bestRank)} {new string('★', bestRank + 1)}"), 14f, Theme.Gold, 6f));

            var byDifficulty = Ui.Column();
            byDifficulty.style.marginTop = 8f;
            byDifficulty.Add(Ui.Text(LocalizationService.Get("menu.stats.048"), 12f, MenuSkin.Muted, true));
            for (int difficultyIndex = 0; difficultyIndex < DifficultyOrder.Length; difficultyIndex++)
            {
                var games = mine.Where(x => DifficultyIndex(x.game.difficulty) == difficultyIndex).ToList();
                if (games.Count == 0) continue;
                int wins = games.Count(x => x.me.winner);
                int percent = Mathf.RoundToInt(100f * wins / games.Count);
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginTop = 4f;
                var name = Ui.Text(DifficultyLabel(difficultyIndex), 13f, Theme.Text);
                name.style.width = 90f;
                row.Add(name);
                row.Add(WinBar(percent, En ? $"{wins} of {games.Count} ({percent}%)" : $"{wins} из {games.Count} ({percent}%)"));
                byDifficulty.Add(row);
            }
            card.Add(byDifficulty);
            return card;
        }

        VisualElement HeatCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.049"));
            card.style.marginRight = 12f;
            // Карта — последней партии с записанными дорогами.
            var withRoads = mine.Where(x => x.me.roads != null && x.me.roads.Length > 0).ToList();
            if (withRoads.Count == 0)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.050"), 13f, MenuSkin.Muted, 4f));
                return card;
            }
            string path = withRoads.Last().game.mapPath;
            if (string.IsNullOrEmpty(path)) path = "CityHighways/Maps/moscow";
            var map = MapFor(path);
            if (map == null)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.051"), 13f, MenuSkin.Muted, 4f));
                return card;
            }
            var counts = new Dictionary<string, int>();
            int games = 0;
            foreach (var x in withRoads.Where(x => (string.IsNullOrEmpty(x.game.mapPath) ? "CityHighways/Maps/moscow" : x.game.mapPath) == path))
            {
                games++;
                foreach (var id in x.me.roads) counts[id] = (counts.TryGetValue(id, out var n) ? n : 0) + 1;
            }
            var heat = new RoadHeatMap(488f, 250f);
            heat.Set(map, counts);
            card.Add(heat);
            var legend = Ui.Row();
            legend.style.alignItems = Align.Center;
            legend.style.marginTop = 8f;
            legend.Add(Ui.Text(LocalizationService.Get("menu.stats.052"), 11f, MenuSkin.Muted));
            for (int i = 0; i <= 8; i++)
            {
                var swatch = Ui.Box();
                swatch.style.width = 18f;
                swatch.style.height = 8f;
                swatch.style.marginLeft = 2f;
                swatch.style.backgroundColor = RoadHeatMap.Heat(i / 8f);
                legend.Add(swatch);
            }
            var often = Ui.Text(LocalizationService.Get("menu.stats.053"), 11f, MenuSkin.Muted);
            often.style.marginLeft = 6f;
            legend.Add(often);
            var space = Ui.Box();
            space.style.flexGrow = 1f;
            legend.Add(space);
            legend.Add(Ui.Text((En ? $"{PlaceLabel(map.Name)} · games: {games}" : $"{map.Name} · партий: {games}"), 11f, MenuSkin.Muted));
            card.Add(legend);
            // Любимые районы — по концам самых частых дорог.
            var districts = counts.OrderByDescending(p => p.Value).Take(12)
                .SelectMany(p => { var road = map.Roads.FirstOrDefault(r => r.Id == p.Key); return road == null ? new string[0] : new[] { road.A, road.B }; })
                .Select(id => map.Locations.FirstOrDefault(l => l.Id == id)?.DistrictId).Where(d => d != null)
                .GroupBy(d => d).OrderByDescending(g => g.Count()).Take(3)
                .Select(g => PlaceLabel(map.Districts.FirstOrDefault(d => d.Id == g.Key)?.Name)).Where(n => n != null).ToList();
            if (districts.Count > 0) card.Add(Caption(LocalizationService.Get("menu.stats.054") + string.Join(", ", districts), 13f, Theme.Text, 6f));
            return card;
        }

        static CityMap MapFor(string path)
        {
            if (Maps.TryGetValue(path, out var map)) return map;
            try { map = CityHighwaysApp.LoadMap(path); }
            catch { map = null; }
            Maps[path] = map;
            return map;
        }

        VisualElement CompareCard(List<(GameStat game, PlayerStat me)> mine)
        {
            var card = Widget(LocalizationService.Get("menu.stats.055"));
            if (mine.Count == 0)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.056"), 13f, MenuSkin.Muted, 4f));
                return card;
            }
            float myAverage = (float)mine.Average(x => x.me.total);
            var others = _games.SelectMany(g => g.results)
                .Where(r => !(r.kind == "human" && string.Equals(Key(r), _player, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(Key, StringComparer.OrdinalIgnoreCase).Select(g => (name: PlayerLabel(g.Key), average: (float)g.Average(r => r.total), games: g.Count()))
                .Where(x => x.games > 0).OrderByDescending(x => x.games).ToList();
            if (others.Count > 0)
            {
                int below = others.Count(x => x.average < myAverage);
                int percent = Mathf.RoundToInt(100f * below / others.Count);
                var head = Ui.Row();
                head.style.alignItems = Align.Center;
                var big = Ui.Number($"{percent}%", 40f, percent >= 50 ? GameColors.Success : Theme.Gold, true);
                big.style.marginRight = 12f;
                head.Add(big);
                head.Add(Caption((En ? $"Your average score is higher than {percent}% of recorded opponents ({below} of {others.Count})." : $"Вы набираете в среднем больше, чем {percent}% соперников из журнала ({below} из {others.Count})."), 14f, Theme.Text, 0f));
                card.Add(head);
            }
            // Соперники, с которыми чаще всего играли: на сколько ваш средний счёт выше или ниже.
            foreach (var other in others.Take(6))
            {
                float points = myAverage - other.average;
                bool relative = other.average > 0;
                float delta = relative ? points / other.average * 100f : points;
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginTop = 8f;
                var name = Ui.Text(other.name, 14f, Theme.Text, true);
                name.enableRichText = false;
                name.style.width = 150f;
                name.style.flexShrink = 1;
                name.style.minWidth = 84f;
                name.tooltip = other.name;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(name);
                // Полоска: середина — равенство, вправо — вы сильнее, влево — слабее.
                var track = Ui.Box();
                track.style.flexBasis = 0;
                track.style.flexGrow = 1;
                track.style.flexShrink = 1;
                track.style.minWidth = 42f;
                track.style.height = 8f;
                track.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
                Ui.Radius(track, 4f);
                var fill = Ui.Box();
                fill.style.position = Position.Absolute;
                fill.style.top = 0f;
                fill.style.bottom = 0f;
                float part = Mathf.Clamp(Mathf.Abs(delta) / 60f, 0.03f, 0.5f) * 100f;
                fill.style.left = Length.Percent(delta >= 0f ? 50f : 50f - part);
                fill.style.width = Length.Percent(part);
                fill.style.backgroundColor = delta >= 0f ? GameColors.Success : GameColors.Danger;
                Ui.Radius(fill, 4f);
                track.Add(fill);
                var middle = Ui.Box();
                middle.style.position = Position.Absolute;
                middle.style.left = Length.Percent(50);
                middle.style.marginLeft = -1;
                middle.style.width = 2f;
                middle.style.top = -2f;
                middle.style.bottom = -2f;
                middle.style.backgroundColor = MenuSkin.Muted;
                track.Add(middle);
                row.Add(track);
                string difference = !relative ? (En ? $"{points:+0.#;-0.#;0} pts" : $"{points:+0.#;-0.#;0} очк.")
                    : Mathf.Abs(delta) < 1f ? LocalizationService.Get("menu.stats.057")
                    : delta > 0 ? (En ? $"you lead by {delta:0}%" : $"вы выше на {delta:0}%")
                    : (En ? $"you trail by {-delta:0}%" : $"вы ниже на {-delta:0}%");
                var text = Ui.Text(difference, 13f, delta >= 0 ? GameColors.Success : GameColors.Danger, true);
                text.style.marginLeft = 10f;
                text.style.width = 150;
                text.style.flexShrink = 1;
                text.style.minWidth = 80f;
                text.style.whiteSpace = WhiteSpace.Normal;
                row.Add(text);
                card.Add(row);
            }
            card.Add(Caption(LocalizationService.Get("menu.stats.058"), 11f, MenuSkin.Muted, 10f));
            return card;
        }

        VisualElement TotalsRow()
        {
            var row = Ui.Row();
            row.style.marginBottom = 12f;
            row.style.flexWrap = Wrap.Wrap;
            int seconds = _games.Sum(g => g.seconds);
            var best = _games.SelectMany(g => g.results.Select(r => (game: g, result: r))).OrderByDescending(x => x.result.total).First();
            void Tile(MenuIcon.Glyph glyph, string caption, string value, string note = null)
            {
                var tile = Ui.Row();
                tile.style.flexGrow = 1f;
                tile.style.flexBasis = 200f;
                tile.style.marginBottom = 6f;
                tile.style.alignItems = Align.Center;
                tile.style.marginRight = 10f;
                tile.style.backgroundColor = MenuSkin.Surface;
                Ui.Radius(tile, 3f);
                Ui.Padding(tile, 12f, 14f);
                var icon = new MenuIcon(glyph, 26f, Theme.Gold);
                icon.style.marginRight = 12f;
                tile.Add(icon);
                var texts = Ui.Column();
                texts.Add(Ui.Text(caption, 12f, MenuSkin.Muted));
                texts.Add(Ui.Number(value, 22f, Theme.Text, true));
                if (note != null) texts.Add(Ui.Text(note, 11f, MenuSkin.Muted));
                tile.Add(texts);
                row.Add(tile);
            }
            Tile(MenuIcon.Glyph.Gamepad, LocalizationService.Get("menu.stats.059"), _games.Count.ToString(), _games.Any(g => g.online) ? (En ? $"online: {_games.Count(g => g.online)}" : $"сетевых: {_games.Count(g => g.online)}") : null);
            Tile(MenuIcon.Glyph.Clock, LocalizationService.Get("menu.stats.060"), Duration(seconds), (En ? $"average {Duration(seconds / Math.Max(1, _games.Count))}" : $"в среднем {Duration(seconds / Math.Max(1, _games.Count))}"));
            Tile(MenuIcon.Glyph.Trophy, LocalizationService.Get("menu.stats.061"), best.result.total.ToString(), $"{best.result.name}, {ShortDate(best.game.date)}");
            return row;
        }

        // ================================================================== История

        internal const int HistoryPageSize = 15;

        // Журнал записан от старых партий к новым. Сначала применяем фильтр.
        internal static List<GameStat> HistoryMatches(List<GameStat> games, Func<GameStat, bool> matches)
        {
            var result = new List<GameStat>();
            for (int i = games.Count - 1; i >= 0; i--)
                if (matches(games[i])) result.Add(games[i]);
            return result;
        }

        internal static int HistoryStart(int page, int count) =>
            Mathf.Clamp(page, 0, Mathf.Max(0, count - 1) / HistoryPageSize) * HistoryPageSize;

        internal static bool MatchesQuery(GameStat game, string query)
        {
            if (game == null) return false;
            if (string.IsNullOrWhiteSpace(query)) return true;
            var terms = MenuSearchBar.Terms(query);
            var fields = new List<string> { game.map, PlaceLabel(game.map), game.date, ShortDate(game.date),
                game.scenario, game.difficulty, game.ghost };
            if (game.results != null)
                foreach (var player in game.results) fields.Add(player?.name);
            return MenuSearchBar.Matches(string.Join(" ", fields), terms);
        }

        VisualElement History()
        {
            var card = MenuSkin.Card(16f);
            var head = Ui.Row();
            head.style.flexWrap = Wrap.Wrap;
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 8f;
            var title = Ui.SectionTitle(LocalizationService.Get("menu.stats.062"));
            title.style.flexGrow = 1f;
            title.style.marginBottom = 0f;
            head.Add(title);
            var replayable = new HashSet<GameStat>(_games.Where(g => Replays.Exists(g.replay)));
            var filters = new List<(HistoryFilter flag, Button button, string caption)>();
            card.Add(head);
            var summary = Caption("", 14f, MenuSkin.Muted, 4f);
            summary.name = "stats-selection-summary";
            summary.style.whiteSpace = WhiteSpace.Normal;
            card.Add(summary);
            var recordsNote = Caption(Progress("record_note"), 13, MenuSkin.Muted, 4);
            recordsNote.name = "stats-record-note";
            card.Add(recordsNote);
            GameStat top = null;
            var inspect = MenuSkin.Button("", null, ButtonKind.Secondary, 14);
            inspect.name = "gamepad-history-top";
            inspect.enableRichText = false;
            inspect.style.whiteSpace = WhiteSpace.Normal;
            inspect.style.marginTop = 5;
            inspect.clicked += () =>
            {
                if (top != null && _body.Contains(card) && _overlay == null) OpenSummary(top, inspect);
            };
            card.Add(inspect);
            var bestRow = Ui.Row();
            bestRow.style.alignItems = Align.Center;
            bestRow.style.marginBottom = 4f;
            var bestText = Ui.Text("", 13f, Theme.Gold, true);
            bestText.style.flexGrow = 1;
            bestText.style.flexShrink = 1;
            bestText.style.whiteSpace = WhiteSpace.Normal;
            bestText.enableRichText = false;
            bestRow.Add(bestText);
            GameStat best = null;
            var watch = MenuSkin.Button(LocalizationService.Get("menu.stats.067"), () =>
            {
                if (best != null && Replays.Exists(best.replay)) Replays.Open(best.replay);
            }, ButtonKind.Secondary, 13f);
            watch.style.flexShrink = 0;
            bestRow.Add(watch);
            card.Add(bestRow);
            var records = ProfileJournal.Records(_games, _player);
            var filtered = HistoryMatches(_games, _ => true);
            var searchRow = Ui.Row();
            searchRow.style.marginBottom = 8;
            var search = new TextField { name = "stats-history-search", value = _historyQuery, maxLength = 80 };
            search.textEdition.placeholder = LocalizationService.Get("menu.stats.search");
            search.style.flexGrow = 1;
            search.style.minWidth = 0;
            search.style.height = 36;
            search.style.fontSize = 15;
            var input = search.Q(className: TextField.inputUssClassName) ?? search;
            input.style.backgroundColor = MenuSkin.Inset;
            input.style.color = Theme.Text;
            Ui.Radius(input, 3f);
            Ui.Padding(input, 4, 10);
            searchRow.Add(search);
            var clear = MenuSkin.Button(LocalizationService.Get("menu.stats.clear"), () =>
            {
                search.value = "";
                search.Focus();
            }, ButtonKind.Secondary, 14f);
            clear.name = "stats-history-clear";
            clear.style.marginLeft = 8;
            searchRow.Add(clear);
            card.Add(searchRow);
            var reset = MenuSkin.Button(Progress("reset"), null, ButtonKind.Ghost, 14f);
            reset.name = "gamepad-history-reset";
            reset.style.whiteSpace = WhiteSpace.Normal;
            reset.style.marginTop = 4;
            card.Add(reset);
            var empty = Caption("", 14f, MenuSkin.Muted, 4f);
            card.Add(empty);
            var list = new List<GameStat>();
            _selection = list;
            var rows = Ui.Row();
            rows.name = "stats-history-results";
            rows.style.flexWrap = Wrap.Wrap;
            rows.style.alignItems = Align.Stretch;
            rows.style.flexShrink = 0;
            int page = 0;
            var range = Ui.Text("", 14f, Theme.Text, true);
            range.style.unityTextAlign = TextAnchor.MiddleCenter;
            range.style.flexGrow = 1f;
            var newer = MenuSkin.Button(LocalizationService.Get("menu.stats.newer"), null, ButtonKind.Secondary, 14f);
            var older = MenuSkin.Button(LocalizationService.Get("menu.stats.older"), null, ButtonKind.Secondary, 14f);
            void ShowPage(int requested)
            {
                int start = HistoryStart(requested, list.Count);
                int end = Math.Min(start + HistoryPageSize, list.Count);
                page = _historyPage = start / HistoryPageSize;
                rows.Clear();
                for (int i = start; i < end; i++) rows.Add(HistoryRow(list[i]));
                range.text = list.Count == 0 ? "" : $"{start + 1}–{end} / {list.Count}";
                newer.SetEnabled(start > 0);
                older.SetEnabled(end < list.Count);
            }
            var pager = Ui.Row();
            pager.name = "stats-history-pager";
            newer.name = "gamepad-history-newer";
            older.name = "gamepad-history-older";
            range.name = "stats-history-range";
            pager.style.alignItems = Align.Center;
            pager.Add(newer);
            pager.Add(range);
            pager.Add(older);
            card.Add(pager);
            newer.clicked += () =>
            {
                ShowPage(page - 1);
                if (page == 0) older.Focus();
            };
            older.clicked += () =>
            {
                ShowPage(page + 1);
                if ((page + 1) * HistoryPageSize >= list.Count) newer.Focus();
            };
            card.Add(rows);
            void ApplyQuery(bool restorePage = false)
            {
                list.Clear();
                var now = DateTime.Now;
                int played = 0, wins = 0;
                long seconds = 0;
                long points = 0;
                int recordCount = 0;
                top = null;
                int topPoints = int.MinValue;
                best = null;
                int high = int.MinValue;
                foreach (var game in filtered)
                {
                    var mine = Mine(game);
                    bool canReplay = replayable.Contains(game);
                    if ((_filter & HistoryFilter.Personal) != 0 && mine == null) continue;
                    if (!MatchesResult(_filter, mine, records.Contains(game))) continue;
                    if (!IncludesGame(_filter, game, mine?.winner == true, canReplay, now)) continue;
                    if (MatchesQuery(game, _historyQuery)) list.Add(game);
                    else continue;
                    seconds += Math.Max(0, game.seconds);
                    if (mine == null) continue;
                    played++;
                    points += mine.total;
                    if (top == null || mine.total > topPoints)
                    {
                        top = game;
                        topPoints = mine.total;
                    }
                    if (records.Contains(game)) recordCount++;
                    if (mine.winner) wins++;
                    if (canReplay && mine.total > high) { high = mine.total; best = game; }
                }
                foreach (var item in filters)
                {
                    bool active = item.flag == HistoryFilter.All ? _filter == HistoryFilter.All : (_filter & item.flag) != 0;
                    item.button.text = (active ? "✓ " : "") + item.caption;
                    item.button.style.color = active ? Theme.Gold : Theme.Text;
                }
                summary.text = string.Format(LocalizationService.Get("menu.stats.selection_summary"),
                    list.Count, Duration((int)Math.Min(int.MaxValue, seconds)), wins, played);
                if (played > 0)
                    summary.text += "\n" + Progress("selection", points / (double)played, recordCount);
                Ui.Show(inspect, top != null);
                if (top != null) inspect.text = Progress("inspect", topPoints, ShortDate(top.date));
                Ui.Show(recordsNote, (_filter & HistoryFilter.Records) != 0);
                Ui.Show(reset, _filter != HistoryFilter.All || _historyQuery.Length > 0);
                Ui.Show(summary, list.Count > 0);
                Ui.Show(bestRow, best != null);
                if (best != null)
                    bestText.text = string.Format(LocalizationService.Get("menu.stats.best_replay"), high, PlaceLabel(best.map), ShortDate(best.date));
                empty.text = LocalizationService.Get(_filter != HistoryFilter.All || !string.IsNullOrWhiteSpace(_historyQuery)
                    ? "menu.stats.no_results" : "menu.stats.069");
                Ui.Show(empty, list.Count == 0);
                Ui.Show(pager, list.Count > 0);
                Ui.Show(newer, list.Count > HistoryPageSize);
                Ui.Show(older, list.Count > HistoryPageSize);
                if (restorePage) ShowPage(_historyPage);
                else ShowPage(0);
            }
            IVisualElementScheduledItem pending = null;
            void AddFilter(HistoryFilter flag, string key)
            {
                string caption = LocalizationService.Get(key);
                var button = Chip(caption, false, () =>
                {
                    pending?.Pause();
                    _filter = ToggleHistory(_filter, flag);
                    ApplyQuery();
                });
                button.name = "gamepad-history-filter-" + flag;
                filters.Add((flag, button, caption));
                head.Add(button);
            }
            AddFilter(HistoryFilter.All, "menu.stats.063");
            if (_humans.Count > 0)
                AddFilter(HistoryFilter.Personal, "menu.stats.personal");
            AddFilter(HistoryFilter.Wins, "menu.stats.064");
            AddFilter(HistoryFilter.Losses, "profile.progress.losses");
            AddFilter(HistoryFilter.Records, "profile.progress.records");
            AddFilter(HistoryFilter.Online, "menu.stats.065");
            AddFilter(HistoryFilter.Week, "menu.stats.066");
            AddFilter(HistoryFilter.Month, "profile.progress.month");
            if (replayable.Count > 0) AddFilter(HistoryFilter.Replay, "menu.stats.has_replay");
            else _filter &= ~HistoryFilter.Replay;
            reset.clicked += () =>
            {
                pending?.Pause();
                _historyQuery = "";
                _filter = HistoryFilter.All;
                search.SetValueWithoutNotify("");
                Ui.SetEnabled(clear, false);
                ApplyQuery();
                filters[0].button.Focus();
            };
            search.RegisterValueChangedCallback(evt =>
            {
                _historyQuery = evt.newValue ?? "";
                _historyPage = 0;
                pending?.Pause();
                Ui.SetEnabled(clear, _historyQuery.Length > 0);
                if (_historyQuery.Length == 0) ApplyQuery();
                else
                {
                    pending = search.schedule.Execute(() => { if (_body.Contains(card)) ApplyQuery(); });
                    pending.ExecuteLater(140);
                }
            });
            Ui.SetEnabled(clear, _historyQuery.Length > 0);
            ApplyQuery(true);
            card.Add(Caption(LocalizationService.Get("menu.stats.070") +
                             LocalizationService.Get("menu.stats.071"), 11f, MenuSkin.Muted, 8f));
            return card;
        }

        PlayerStat Mine(GameStat game) => ProfileJournal.Player(game, _player);

        VisualElement HistoryRow(GameStat game)
        {
            var me = Mine(game);
            var ordered = game.results.OrderByDescending(r => r.total).ThenByDescending(r => r.winner).ToList();
            var winner = ordered.FirstOrDefault(r => r.winner) ?? ordered[0];
            var stripe = me == null ? MenuSkin.Muted : me.winner ? GameColors.Success : GameColors.Danger;

            var row = Ui.Row();
            row.name = "stats-history-match";
            row.style.flexBasis = 392;
            row.style.minWidth = 0;
            row.style.flexGrow = row.style.flexShrink = 1;
            row.style.marginRight = 6;
            row.pickingMode = PickingMode.Position;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 6f;
            row.style.backgroundColor = MenuSkin.Inset;
            Ui.Radius(row, 3f);
            Ui.Padding(row, 8f, 12f);
            row.style.borderLeftWidth = 6f;
            row.style.borderLeftColor = stripe;
            Ui.Transitions(row, "background-color", "translate");

            var result = Ui.Column();
            result.style.flexBasis = 0;
            result.style.flexGrow = result.style.flexShrink = 1;
            result.style.minWidth = 0;
            var summary = Ui.Row();
            summary.style.alignItems = Align.Center;
            summary.style.justifyContent = Justify.SpaceBetween;
            result.Add(summary);
            void Truncate(Label label)
            {
                label.enableRichText = false;
                label.style.whiteSpace = WhiteSpace.NoWrap;
                label.style.minWidth = 0;
                label.style.flexShrink = 1;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                label.tooltip = label.text;
            }
            var tags = new List<string>();
            if (!string.IsNullOrWhiteSpace(game.map)) tags.Add(PlaceLabel(game.map));
            if (game.seconds > 0) tags.Add(Duration(game.seconds));
            if (game.online) tags.Add(LocalizationService.Get("menu.stats.072"));
            if (!string.IsNullOrEmpty(game.difficulty)) tags.Add(DisplayDifficulty(game.difficulty));
            if (!string.IsNullOrEmpty(game.scenario) && game.scenario != Scenarios.Title(ScenarioKind.Standard)) tags.Add(DisplayScenario(game.scenario));
            Label outcomeLabel;
            if (game.coop)
            {
                bool won = game.results.Any(r => r.winner);
                string outcome = LocalizationService.Get(won ? "menu.stats.team_win" : "menu.stats.team_loss");
                outcomeLabel = Ui.Text(outcome + " · " + game.results.Sum(r => (long)r.total), 16,
                    won ? GameColors.Success : GameColors.Danger, true);
            }
            else if (me != null)
            {
                int place = ordered.IndexOf(me) + 1;
                outcomeLabel = Ui.Text(En ? (me.winner ? $"Victory · {me.total} pts" : $"Place {place} of {game.results.Length} · {me.total} pts")
                    : (me.winner ? $"Победа · {me.total} очк." : $"{place}-е место из {game.results.Length} · {me.total} очк."),
                    16, me.winner ? GameColors.Success : Theme.Text, true);
            }
            else
            {
                outcomeLabel = Ui.Text(En ? $"{winner.name} won · {winner.total} pts" : $"Победил {winner.name} · {winner.total} очк.", 16, Theme.Text, true);
            }
            Truncate(outcomeLabel);
            summary.Add(outcomeLabel);
            var date = Ui.Text(ShortDate(game.date), 13, MenuSkin.Muted, true);
            date.style.marginLeft = 5;
            date.style.flexShrink = 0;
            summary.Add(date);
            var placeAndTime = Ui.Text(string.Join(" · ", tags), 14, Theme.Gold);
            Truncate(placeAndTime);
            result.Add(placeAndTime);
            var others = Ui.Text(string.Join("   ·   ", ordered.Select(r => $"{r.name} {r.total}")), 13, MenuSkin.Muted);
            Truncate(others);
            result.Add(others);
            row.Add(result);
            if (me?.achievements != null && me.achievements.Length > 0)
                row.Add(new MenuIcon(MenuIcon.Glyph.Trophy, 20, Theme.Gold));

            if (!string.IsNullOrEmpty(winner.character) && CharacterOf(winner.character) is CharacterKind kind)
            {
                var icon = new CharacterIcon(30f, kind, Palette.PlayerColor(0));
                icon.style.marginLeft = 8f;
                row.Add(icon);
            }
            if (Replays.Exists(game.replay))
            {
                var play = new MenuIcon(MenuIcon.Glyph.Play, 16f, Theme.Gold);
                play.style.marginLeft = 10f;
                play.tooltip = LocalizationService.Get("menu.stats.073");
                row.Add(play);
            }
            var arrow = new MenuIcon(MenuIcon.Glyph.Chevron, 16f, MenuSkin.Muted);
            arrow.style.marginLeft = 10f;
            row.Add(arrow);

            row.RegisterCallback<PointerEnterEvent>(_ =>
            {
                row.style.backgroundColor = MenuSkin.Hover;
                row.style.translate = new Translate(new Length(3f), new Length(0f));
                Ui.Hovered?.Invoke();
            });
            row.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                row.style.backgroundColor = MenuSkin.Inset;
                row.style.translate = new Translate(new Length(0f), new Length(0f));
            });
            void Inspect()
            {
                Ui.ButtonClicked?.Invoke();
                OpenSummary(game, row);
            }
            row.RegisterCallback<FocusInEvent>(_ => _history.ScrollTo(row));
            row.RegisterCallback<ClickEvent>(_ => Inspect());
            GamepadSelectable.Attach(row, Inspect,
                () => row.style.backgroundColor = MenuSkin.Hover,
                () => row.style.backgroundColor = MenuSkin.Inset);
            return row;
        }

        // ================================================================== Обзор партии

        void OpenSummary(GameStat game, VisualElement origin)
        {
            if (_overlay != null || !_body.Contains(origin)) return;
            // Keep the filtered order even if a pending search runs behind the dialog.
            var sequence = _selection?.ToArray() ?? new[] { game };
            _historyFocus = origin;
            ShowSummary(game, sequence, Array.IndexOf(sequence, game));
        }

        void ShowSummary(GameStat game, GameStat[] sequence, int index, string focus = null)
        {
            _overlay?.RemoveFromHierarchy();
            _header.SetEnabled(false);
            _tabs.SetEnabled(false);
            _history.SetEnabled(false);
            _overlay = Ui.Box();
            _overlay.name = "stats-match-summary";
            _overlay.pickingMode = PickingMode.Position;
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = -20f;
            _overlay.style.top = -20f;
            _overlay.style.right = -20f;
            _overlay.style.bottom = -20f;
            _overlay.style.backgroundColor = Theme.Shade;
            _overlay.style.alignItems = Align.Center;
            _overlay.style.justifyContent = Justify.Center;
            var overlay = _overlay;
            overlay.RegisterCallback<ClickEvent>(e => { if (e.target == overlay && overlay == _overlay) CloseSummary(); });

            var window = MenuSkin.Card(20f);
            window.pickingMode = PickingMode.Position;
            window.style.width = 820f;
            window.style.maxWidth = Length.Percent(96f);
            window.style.maxHeight = Length.Percent(94f);
            window.style.backgroundColor = MenuSkin.Surface;
            Ui.Shadow(window, 16f);
            var head = Ui.Row();
            head.style.alignItems = Align.Center;
            var icon = new MenuIcon(MenuIcon.Glyph.Flag, 22f, Theme.Gold);
            icon.style.marginRight = 10f;
            head.Add(icon);
            var title = Ui.Text((En ? $"Game {ShortDate(game.date)}" : $"Партия {ShortDate(game.date)}"), 22f, Theme.Gold, true);
            title.style.flexGrow = 1f;
            head.Add(title);
            if (Replays.Exists(game.replay))
            {
                var watch = MenuSkin.Button(LocalizationService.Get("menu.stats.067"), () =>
                {
                    CloseSummary();
                    Replays.Open(game.replay);
                }, ButtonKind.Primary, 14f);
                watch.style.marginRight = 8f;
                head.Add(watch);
            }
            var close = MenuSkin.Button(LocalizationService.Get("menu.stats.074"), CloseSummary, ButtonKind.Ghost, 14f);
            close.name = "gamepad-stats-close-summary";
            Ui.MarkBack(close, CloseSummary);
            head.Add(close);
            head.style.flexShrink = 0f;
            head.style.flexWrap = Wrap.Wrap;
            window.Add(head);
            var details = new ScrollView(ScrollViewMode.Vertical);
            details.name = "stats-match-details";
            details.style.flexShrink = 1f;
            details.style.minHeight = 0f;
            Ui.StyleScroller(details);
            window.Add(details);
            var facts = new List<string>();
            if (!string.IsNullOrEmpty(game.map)) facts.Add(PlaceLabel(game.map));
            if (!string.IsNullOrEmpty(game.scenario)) facts.Add(DisplayScenario(game.scenario));
            bool magnateGame = ModeTabs.Of(game) == GameMode.Magnate;
            if (!string.IsNullOrEmpty(game.difficulty)) facts.Add((En ? $"difficulty: {DisplayDifficulty(game.difficulty)}" : $"сложность «{DisplayDifficulty(game.difficulty)}»"));
            if (game.turns > 0) facts.Add(En ? (magnateGame ? $"{game.turns} rounds" : $"{game.turns} turns") : (magnateGame ? $"{game.turns} раундов" : $"{game.turns} ходов"));
            if (game.seconds > 0) facts.Add(Duration(game.seconds));
            if (game.online) facts.Add(LocalizationService.Get("menu.stats.075"));
            if (game.coop) facts.Add(LocalizationService.Get("menu.stats.076"));
            details.Add(Caption(string.Join(" · ", facts), 13f, MenuSkin.Muted, 2f));

            var ordered = game.results.OrderByDescending(r => r.total).ThenByDescending(r => r.winner).ToList();
            var winner = ordered.FirstOrDefault(r => r.winner) ?? ordered[0];
            var hero = Ui.Row();
            hero.style.alignItems = Align.Center;
            hero.style.marginTop = 12f;
            bool teamWon = game.results.Any(r => r.winner);
            var outcomeColor = game.coop && !teamWon ? GameColors.Danger : GameColors.Success;
            hero.style.backgroundColor = new Color(outcomeColor.r, outcomeColor.g, outcomeColor.b, .15f);
            Ui.Radius(hero, 3f);
            Ui.Padding(hero, 10f, 14f);
            var trophy = new MenuIcon(game.coop && !teamWon ? MenuIcon.Glyph.Flag : MenuIcon.Glyph.Trophy,
                34, game.coop && !teamWon ? GameColors.Danger : Theme.Gold);
            trophy.style.marginRight = 12f;
            hero.Add(trophy);
            var heroTexts = Ui.Column();
            heroTexts.style.minWidth = 0;
            var headline = Ui.Text(game.coop
                ? (teamWon ? (En ? $"The team saved the city — {game.results.Sum(r => (long)r.total)} total points" : $"Команда спасла город — {game.results.Sum(r => (long)r.total)} очк. на всех") : LocalizationService.Get("menu.stats.077"))
                : (En ? $"{winner.name} won — {winner.total} pts" : $"Победил {winner.name} — {winner.total} очк."), 18f, Theme.Text, true);
            headline.enableRichText = false;
            headline.style.whiteSpace = WhiteSpace.Normal;
            heroTexts.style.flexShrink = 1;
            heroTexts.Add(headline);
            if (ordered.Count > 1 && !game.coop)
            {
                long margin = (long)winner.total - ordered.First(r => r != winner).total;
                string lead = margin > 0 ? (En ? $"Lead over second place · {margin} pts" : $"Отрыв от второго места · {margin} очк.") : "";
                var note = Caption(string.Join(" · ", new[] { lead, winner.character }.Where(v => !string.IsNullOrEmpty(v))), 14, MenuSkin.Muted, 2);
                note.enableRichText = false;
                if (note.text.Length > 0) heroTexts.Add(note);
            }
            hero.Add(heroTexts);
            details.Add(hero);

            // Итог по категориям: у каждого игрока строка цветных столбиков.
            var categories = magnateGame ? new (string title, Func<PlayerStat, int> value, Color color)[]
            {
                (LocalizationService.Get("menu.stats.078"), r => r.delivered, new Color(0.45f, 0.70f, 1f)),
                (LocalizationService.Get("menu.stats.079"), r => r.mayorOrders, Theme.Gold),
                (LocalizationService.Get("menu.stats.080"), r => r.tollsEarned - r.tollsPaid, new Color(0.75f, 0.60f, 0.98f)),
                (LocalizationService.Get("menu.stats.081"), r => r.hubFees, GameColors.Success),
                (LocalizationService.Get("menu.stats.082"), r => -r.jams, new Color(0.95f, 0.75f, 0.30f)),
                (LocalizationService.Get("menu.stats.083"), r => -r.losses, new Color(0.55f, 0.80f, 0.85f))
            } : new (string title, Func<PlayerStat, int> value, Color color)[]
            {
                (LocalizationService.Get("menu.stats.084"), r => r.roadPoints, new Color(0.45f, 0.70f, 1f)),
                (LocalizationService.Get("menu.stats.085"), r => r.contractPoints, Theme.Gold),
                (LocalizationService.Get("menu.stats.080"), r => r.tollsEarned - r.tollsPaid - r.jamFees, new Color(0.75f, 0.60f, 0.98f)),
                (LocalizationService.Get("menu.stats.086"), r => r.goalPoints, GameColors.Success),
                (LocalizationService.Get("menu.stats.087"), r => r.luckPoints, new Color(0.95f, 0.75f, 0.30f)),
                (LocalizationService.Get("menu.stats.088"), r => r.characterPoints, new Color(0.55f, 0.80f, 0.85f))
            };
            var table = Ui.Column();
            table.style.marginTop = 12f;
            var headRow = Ui.Row();
            var spacer = Ui.Box();
            spacer.style.width = 170f;
            headRow.Add(spacer);
            foreach (var c in categories)
            {
                var cell = Ui.Text(c.title, 11f, MenuSkin.Muted, true);
                cell.style.width = 92f;
                headRow.Add(cell);
            }
            var totalHead = Ui.Text(LocalizationService.Get("menu.stats.089"), 11f, MenuSkin.Muted, true);
            totalHead.style.width = 60f;
            headRow.Add(totalHead);
            table.Add(headRow);
            int maxAbs = Mathf.Max(1, ordered.SelectMany(r => categories.Select(c => Mathf.Abs(c.value(r)))).Max());
            foreach (var r in ordered)
            {
                var line = Ui.Row();
                line.style.alignItems = Align.Center;
                line.style.marginTop = 6f;
                var name = Ui.Text((r.winner && !game.coop ? "1. " : "") + r.name, 14f, r.winner ? Theme.Gold : Theme.Text, true);
                name.enableRichText = false;
                name.tooltip = r.name;
                name.style.width = 170f;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                line.Add(name);
                foreach (var c in categories)
                {
                    int value = c.value(r);
                    var cell = Ui.Row();
                    cell.style.width = 92f;
                    cell.style.alignItems = Align.Center;
                    var bar = Ui.Box();
                    bar.style.height = 8f;
                    bar.style.width = Mathf.Max(2f, 46f * Mathf.Abs(value) / maxAbs);
                    bar.style.backgroundColor = value >= 0 ? c.color : GameColors.Danger;
                    Ui.Radius(bar, 4f);
                    cell.Add(bar);
                    var number = Ui.Number(value > 0 ? $"+{value}" : value.ToString(), 12f, value >= 0 ? Theme.Text : GameColors.Danger);
                    number.style.marginLeft = 4f;
                    cell.Add(number);
                    line.Add(cell);
                }
                line.Add(Ui.Number(r.total.ToString(), 15f, Theme.Gold, true));
                table.Add(line);
            }
            var columns = new ScrollView(ScrollViewMode.Horizontal);
            columns.style.flexShrink = 0f;
            columns.style.minWidth = 0f;
            table.style.minWidth = 170f + categories.Length * 92f + 60f;
            columns.Add(table);
            details.Add(columns);

            // Ключевые моменты — из записанных чисел партии.
            var moments = new List<string>();
            if (magnateGame)
            {
                var courier = game.results.OrderByDescending(r => r.delivered).First();
                if (courier.delivered > 0) moments.Add((En ? $"Most deliveries: {courier.name} ({courier.delivered})." : $"Больше всех доставок у {courier.name}: {courier.delivered}."));
                var mayor = game.results.OrderByDescending(r => r.mayorOrders).First();
                if (mayor.mayorOrders > 0) moments.Add((En ? $"Most city orders: {mayor.name} ({mayor.mayorOrders})." : $"Заказы мэрии первым выполнял {mayor.name}: {mayor.mayorOrders}."));
                var famous = game.results.OrderByDescending(r => RankIndex(r.reputation)).First();
                if (!string.IsNullOrEmpty(famous.reputation)) moments.Add((En ? $"Best reputation: {famous.name} ({DisplayRank(famous.reputation)})." : $"Лучшая репутация — у {famous.name}: {DisplayRank(famous.reputation)}."));
                var stuck = game.results.Where(r => r.jams > 0).OrderByDescending(r => r.jams).FirstOrDefault();
                if (stuck != null) moments.Add((En ? $"Most traffic jams: {stuck.name} ({stuck.jams})." : $"Чаще всех стоял в пробках {stuck.name}: {stuck.jams} {Plural(stuck.jams, LocalizationService.Get("menu.stats.091"), LocalizationService.Get("menu.stats.090"), LocalizationService.Get("menu.stats.091"))}."));
            }
            var tollKing = game.results.OrderByDescending(r => r.tollsEarned).First();
            if (tollKing.tollsEarned > 0) moments.Add((En ? $"Most tolls earned: {tollKing.name} (+{tollKing.tollsEarned})." : $"Больше всех за проезд получил {tollKing.name}: +{tollKing.tollsEarned}."));
            var network = game.results.OrderByDescending(r => r.networkDistricts).First();
            if (network.networkDistricts > 0) moments.Add((En ? $"Largest network: {network.name} ({network.networkDistricts} districts)." : $"Самая большая сеть — у {network.name}: {network.networkDistricts} {Plural(network.networkDistricts, "район", LocalizationService.Get("menu.stats.092"), LocalizationService.Get("menu.stats.093"))}."));
            var contracts = game.results.OrderByDescending(r => r.completedContracts).First();
            if (contracts.completedContracts > 0) moments.Add((En ? $"Most contracts completed: {contracts.name} ({contracts.completedContracts})." : $"Больше всех контрактов выполнил {contracts.name}: {contracts.completedContracts}."));
            var failed = game.results.Where(r => r.failedContracts > 0).OrderByDescending(r => r.failedContracts).FirstOrDefault();
            if (failed != null) moments.Add((En ? $"Most failed contracts: {failed.name} ({failed.failedContracts})." : $"Провалено контрактов у {failed.name}: {failed.failedContracts}."));
            var jam = game.results.Where(r => r.jamFees > 0).OrderByDescending(r => r.jamFees).FirstOrDefault();
            if (jam != null) moments.Add((En ? $"Most points lost to jams: {jam.name} (−{jam.jamFees})." : $"В пробках больше всех потерял {jam.name}: −{jam.jamFees}."));
            foreach (var r in game.results.Where(r => r.achievements != null && r.achievements.Length > 0))
                moments.Add((En ? $"{r.name} unlocked achievements: {string.Join(", ", r.achievements)}." : $"{r.name} открыл достижени{(r.achievements.Length == 1 ? "е" : "я")}: {string.Join(", ", r.achievements)}."));
            if (moments.Count > 0)
            {
                var momentsTitle = Ui.SectionTitle(LocalizationService.Get("menu.stats.094"));
                momentsTitle.style.marginTop = 14f;
                details.Add(momentsTitle);
                foreach (var moment in moments)
                {
                    var line = Ui.Row();
                    line.style.marginTop = 3f;
                    var dot = new MenuIcon(MenuIcon.Glyph.Star, 12f, Theme.Gold);
                    dot.style.marginRight = 8f;
                    dot.style.marginTop = 2f;
                    line.Add(dot);
                    var description = Caption(moment, 13f, Theme.Text, 0f);
                    description.enableRichText = false;
                    line.Add(description);
                    details.Add(line);
                }
            }
            if (index >= 0 && sequence.Length > 1)
            {
                var links = Ui.Row();
                links.name = "stats-match-navigation";
                links.style.flexShrink = 0;
                links.style.marginTop = 12;
                links.style.alignItems = Align.Center;
                void Link(int offset, string key)
                {
                    int next = index + offset;
                    string id = "gamepad-stats-match-" + key;
                    var button = MenuSkin.Button(LocalizationService.Get("menu.stats." + key), () =>
                    {
                        if (_overlay != overlay || next < 0 || next >= sequence.Length) return;
                        ShowSummary(sequence[next], sequence, next, id);
                    }, ButtonKind.Secondary, 15);
                    button.name = id;
                    button.style.flexBasis = 0;
                    button.style.flexGrow = 1;
                    button.SetEnabled(next >= 0 && next < sequence.Length);
                    links.Add(button);
                }
                Link(-1, "newer");
                var position = Ui.Text($"{index + 1} / {sequence.Length}", 16, Theme.Gold, true);
                position.name = "stats-match-position";
                Ui.Padding(position, 0, 12);
                links.Add(position);
                Link(1, "older");
                window.Add(links);
            }
            overlay.Add(window);
            Root.Add(overlay);
            var preferred = focus == null ? close : window.Q<Button>(focus);
            if (preferred == null || !preferred.enabledSelf)
                preferred = window.Q<Button>(index == 0 ? "gamepad-stats-match-older" : "gamepad-stats-match-newer");
            (preferred ?? close).Focus();
            Ui.Appear(window);
        }

        void CloseSummary()
        {
            if (_overlay == null) return;
            _overlay.RemoveFromHierarchy();
            _overlay = null;
            _header.SetEnabled(true);
            _tabs.SetEnabled(true);
            _history.SetEnabled(true);
            if (_historyFocus == null || !_body.Contains(_historyFocus))
                _historyFocus = _body.Q<TextField>("stats-history-search");
            _historyFocus?.Focus();
            _historyFocus = null;
        }

        // ================================================================== Таблицы

        static string Key(PlayerStat r) => StatsLog.Identity(r);

        VisualElement Players()
        {
            var card = Block(LocalizationService.Get("menu.stats.097"));
            var rows = _games.SelectMany(g => g.results).GroupBy(Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => new
                {
                    Identity = group.Key,
                    Name = PlayerLabel(group.Key),
                    Human = group.Any(r => r.kind == "human"),
                    Games = group.Count(),
                    Wins = group.Count(r => r.winner),
                    Average = group.Average(r => r.total),
                    Best = group.Max(r => r.total),
                    Contracts = group.Sum(r => r.completedContracts),
                    Failed = group.Sum(r => r.failedContracts),
                    Delivered = group.Sum(r => r.delivered),
                    Orders = group.Sum(r => r.mayorOrders)
                })
                .OrderByDescending(x => x.Human).ThenByDescending(x => x.Games).ToList();
            bool magnate = _mode == GameMode.Magnate;
            float[] widths = { 320f, 110f, 190f, 145f, 135f, 180f };
            var scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.style.minWidth = 0;
            scroll.style.flexShrink = 0;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Auto;
            card.Add(scroll);
            scroll.Add(TableRow(new[] { LocalizationService.Get("menu.stats.011"), LocalizationService.Get("menu.stats.098"), (En ? "Wins" : "Побед"), LocalizationService.Get("menu.stats.099"), LocalizationService.Get("menu.stats.100"), magnate ? LocalizationService.Get("menu.stats.101") : LocalizationService.Get("menu.stats.085") }, widths, MenuSkin.Muted, true));
            foreach (var r in rows)
            {
                int percent = Mathf.RoundToInt(100f * r.Wins / Math.Max(1, r.Games));
                string last = magnate ? $"{r.Delivered} / {r.Orders}" : $"{r.Contracts} / −{r.Failed}";
                var row = TableRow(new[] { r.Name, r.Games.ToString(), "", Mathf.RoundToInt((float)r.Average).ToString(), r.Best.ToString(), last },
                    widths, r.Human ? Theme.Text : MenuSkin.Muted, false);
                // Колонка «Побед» — с полоской процента.
                var winCell = row[2];
                winCell.Clear();
                winCell.Add(WinBar(percent, $"{r.Wins} ({percent}%)"));
                if (string.Equals(r.Identity, _player, StringComparison.OrdinalIgnoreCase)) row.style.backgroundColor = new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, 0.10f);
                scroll.Add(row);
            }
            return card;
        }

        VisualElement CharactersBlock()
        {
            var card = Block(LocalizationService.Get("menu.stats.025"));
            var rows = _games.SelectMany(g => g.results).Where(r => !string.IsNullOrEmpty(r.character)).GroupBy(r => r.character)
                .Select(group => new { Name = group.Key, Games = group.Count(), Wins = group.Count(r => r.winner), Average = group.Average(r => r.total) })
                .OrderByDescending(x => (float)x.Wins / Math.Max(1, x.Games)).ThenByDescending(x => x.Games).ToList();
            if (rows.Count == 0)
            {
                card.Add(Caption(LocalizationService.Get("menu.stats.102"), 13f, MenuSkin.Muted, 0f));
                return card;
            }
            int index = 0;
            foreach (var r in rows)
            {
                int percent = Mathf.RoundToInt(100f * r.Wins / Math.Max(1, r.Games));
                var row = Ui.Row();
                row.style.alignItems = Align.Center;
                row.style.marginTop = 6f;
                row.style.paddingBottom = 6f;
                row.style.borderBottomWidth = 1f;
                row.style.borderBottomColor = Theme.Line;
                var kind = CharacterOf(r.Name);
                var avatar = new CharacterIcon(40f, kind ?? CharacterKind.None, Palette.PlayerColor(index));
                avatar.style.marginRight = 10f;
                row.Add(avatar);
                var texts = Ui.Column();
                texts.style.flexGrow = 1f;
                texts.Add(Ui.Text(r.Name, 14f, Theme.Text, true));
                texts.Add(Ui.Text((En ? $"{r.Games} games · average score {r.Average:0}" : $"{r.Games} {Plural(r.Games, LocalizationService.Get("menu.stats.004"), LocalizationService.Get("menu.stats.005"), LocalizationService.Get("menu.stats.006"))} · средний счёт {r.Average:0}"), 11f, MenuSkin.Muted));
                var bar = new ProgressBar(180f, 6f, percent >= 50 ? GameColors.Success : Theme.Gold);
                bar.Set(percent / 100f);
                bar.style.marginTop = 4f;
                texts.Add(bar);
                row.Add(texts);
                var rate = Ui.Column();
                rate.style.alignItems = Align.FlexEnd;
                rate.Add(Ui.Number($"{percent}%", 18f, percent >= 50 ? GameColors.Success : Theme.Text, true));
                rate.Add(Ui.Text(LocalizationService.Get("menu.stats.026"), 10f, MenuSkin.Muted));
                row.Add(rate);
                card.Add(row);
                index++;
            }
            card.Add(Caption(LocalizationService.Get("menu.stats.103"), 11f, MenuSkin.Muted, 6f));
            return card;
        }

        static VisualElement WinBar(int percent, string text)
        {
            var cell = Ui.Row();
            cell.style.alignItems = Align.Center;
            var bar = new ProgressBar(46f, 6f, percent >= 50 ? GameColors.Success : Theme.Gold);
            bar.Set(percent / 100f);
            bar.style.marginRight = 6f;
            cell.Add(bar);
            cell.Add(Ui.Text(text, 13f, Theme.Text));
            return cell;
        }

        // ================================================================== Мелочи

        static CharacterKind? CharacterOf(string title)
        {
            foreach (var kind in Characters.All)
                if (Characters.Title(kind) == title) return kind;
            return null;
        }

        static DateTime? ParseDate(string date) =>
            DateTime.TryParseExact(date ?? "", "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTime?)null;

        internal static string ShortDate(string date) => ParseDate(date) is DateTime d ? d.ToString("dd.MM HH:mm") : date ?? "";

        static UnityEngine.UIElements.Button Chip(string text, bool active, Action onClick)
        {
            var chip = MenuSkin.Button(text, onClick, active ? ButtonKind.Primary : ButtonKind.Secondary, 12f);
            chip.style.minHeight = 30f;
            chip.style.marginLeft = 6f;
            Ui.Padding(chip, 3f, 10f);
            return chip;
        }

        static Label Caption(string text, float size, Color color, float marginTop)
        {
            var label = Ui.Text(text, size, color);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = marginTop;
            label.style.flexShrink = 1f;
            return label;
        }

        static VisualElement Block(string title)
        {
            var card = MenuSkin.Card(18f);
            card.Add(Ui.SectionTitle(title));
            return card;
        }

        static VisualElement TableRow(string[] cells, float[] widths, Color color, bool header)
        {
            var row = Ui.Row();
            row.style.alignItems = Align.Center;
            row.style.paddingTop = 5f;
            row.style.paddingBottom = 5f;
            if (!header)
            {
                row.style.borderTopWidth = 1f;
                row.style.borderTopColor = Theme.Line;
            }
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = Ui.Row();
                cell.style.width = widths[i];
                cell.style.paddingRight = 12f;
                cell.style.flexShrink = 0;
                var label = Ui.Text(cells[i], header ? 12f : 14f, color, header);
                label.enableRichText = false;
                label.tooltip = cells[i];
                label.style.flexShrink = 1;
                label.style.whiteSpace = WhiteSpace.NoWrap;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                cell.Add(label);
                row.Add(cell);
            }
            return row;
        }

        static string Duration(int seconds)
        {
            if (seconds <= 0) return "—";
            int minutes = seconds / 60;
            return En
                ? (minutes >= 60 ? $"{minutes / 60}h {minutes % 60}m" : $"{Math.Max(1, minutes)}m")
                : (minutes >= 60 ? $"{minutes / 60} ч {minutes % 60} мин" : $"{Math.Max(1, minutes)} мин");
        }

        static string Plural(int n, string one, string few, string many)
        {
            if (En) return n == 1 ? one : many;
            int last = n % 10, lastTwo = n % 100;
            if (last == 1 && lastTwo != 11) return one;
            if (last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14)) return few;
            return many;
        }

        /// <summary>Сброс в два нажатия: первое просит подтверждения.</summary>
        UnityEngine.UIElements.Button ResetButton()
        {
            bool armed = false;
            UnityEngine.UIElements.Button button = null;
            button = MenuSkin.Button(LocalizationService.Get("menu.stats.104"), () =>
            {
                if (!armed)
                {
                    armed = true;
                    button.text = LocalizationService.Get("menu.stats.105");
                    return;
                }
                StatsLog.Clear();
                _rebuild();
            }, ButtonKind.Ghost, 14f);
            return button;
        }
    }
}
