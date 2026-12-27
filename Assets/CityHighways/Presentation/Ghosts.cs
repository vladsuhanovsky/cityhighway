using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Призрак — чужой (или свой) лучший результат на карте в режиме: «Твой друг Влад набрал 97 очков на карте
    /// «Москва». Сможешь побить его рекорд?». С повтором его партии можно сыграть рейд: та же карта, то же зерно
    /// колоды, те же соперники и компании — партия начинается точь-в-точь как у него, дальше всё решают ваши ходы.
    /// </summary>
    public sealed class Ghost
    {
        public string Name = "";
        public int Score;
        public bool Won;
        public int Seats;
        public string Mode = "classic";
        public string MapPath = "";
        public string MapName = "";
        /// <summary>"friend" — друг Steam, "club" — клубный товарищ, "local" — другой профиль на этом компьютере, "self" — свой рекорд.</summary>
        public string Source = "local";
        public string Date = "";
        /// <summary>Облачный рекорд (друг, клуб); 0 — местный.</summary>
        public long RecordId;
        public int RuleCode;
        /// <summary>Местный повтор (Replays).</summary>
        public string ReplayId;
        /// <summary>Повтор, загруженный для рейда.</summary>
        public ReplayFile Replay;
        bool _replayLoading;
        /// <summary>Cloud replay must not be reused after a Steam session switch.</summary>
        public string SteamOwner;
        public int SteamGeneration;
        /// <summary>Счёт призрака (дороги + цели + удача) к началу каждого круга — для сравнения по ходу рейда.</summary>
        public int[] ScoreByRound;

        public bool IsCoop => Mode == "coop";
        public string ModeTitle => LocalizationService.Language == "en"
            ? (IsCoop ? "in co-op" : "in competitive mode")
            : (IsCoop ? "в кооперативе" : "в соревновании");

        /// <summary>Как назвать автора в баннере.</summary>
        public string Who
        {
            get
            {
                if (LocalizationService.Language == "en")
                {
                    switch (Source)
                    {
                        case "friend": return $"Your friend {Name}";
                        case "club": return $"Club member {Name}";
                        case "self": return "Your personal best —";
                        default: return $"{Name} (on this computer)";
                    }
                }
                switch (Source)
                {
                    case "friend": return $"Твой друг {Name}";
                    case "club": return $"Клубный товарищ {Name}";
                    case "self": return "Ваш личный рекорд —";
                    default: return $"{Name} (на этом компьютере)";
                }
            }
        }

        public string Challenge => LocalizationService.Language == "en"
            ? (Source == "self"
                ? $"Your personal best on {CityMapText.Name(MapName)} {ModeTitle} is {Score} pts. Can you beat it?"
                : $"{Who} scored {Score} pts on {CityMapText.Name(MapName)} {ModeTitle}. Can you beat their record?")
            : Source == "self"
                ? $"Ваш личный рекорд на карте «{MapName}» {ModeTitle} — {Score} очк. Сможете побить его?"
                : $"{Who} набрал {Score} очк. на карте «{MapName}» {ModeTitle}. Сможешь побить его рекорд?";

        public static Ghost FromRecord(SocialCloud.RecordInfo record, string source) => new Ghost
        {
            Name = record.name,
            Score = record.score,
            Won = record.won,
            Seats = record.seats,
            Mode = record.mode,
            RuleCode = record.ruleCode,
            MapPath = record.mapPath,
            MapName = record.mapName,
            Source = source,
            Date = record.date,
            RecordId = record.id,
            SteamOwner = SocialCloud.CurrentSteamAccount,
            SteamGeneration = SocialCloud.CurrentAccountGeneration
        };

        public static Ghost FromEntry(Replays.Entry entry, bool self) => new Ghost
        {
            Name = entry.author,
            Score = entry.authorScore,
            Won = entry.won,
            Mode = entry.mode,
            MapPath = entry.mapPath,
            MapName = entry.map,
            Source = self ? "self" : "local",
            Date = entry.date,
            RuleCode = entry.ScenarioId < 0 ? 0 : 1 + entry.ScenarioId * 3 +
                (entry.mode == "coop" ? entry.coopDifficulty : 0),
            ReplayId = entry.id
        };

        internal bool SessionCurrent =>
            (RecordId == 0 && Source != "friend" && Source != "club") ||
            SocialCloud.BelongsToCurrentSession(SteamOwner, SteamGeneration);

        internal bool MatchesRecord(ReplayFile file)
        {
            if (file == null || Mode != file.mode || MapPath != file.mapPath || Score != file.authorScore ||
                Won != file.won || (Seats > 0 && file.players?.Length != Seats)) return false;
            if (RecordId == 0 && (ReplayId != file.id || Name != file.author)) return false;
            if (RuleCode == 0) return true;
            var config = file.start?.config;
            return config != null && SocialReplayMatch.SameRules(
                new SocialCloud.RecordInfo { mode = Mode, ruleCode = RuleCode }, config.Scenario, config.CoopDifficulty);
        }

        /// <summary>Загрузить повтор призрака (местный — с диска, облачный — с сервера).</summary>
        public void LoadReplay(Action<ReplayFile> done, Action<string> failed)
        {
            if ((RecordId > 0 || Source == "friend" || Source == "club") &&
                !SocialCloud.BelongsToCurrentSession(SteamOwner, SteamGeneration))
            {
                failed?.Invoke(LocalizationService.Language == "en"
                    ? "This replay belongs to a previous Steam session."
                    : "Этот повтор относится к предыдущему Steam-сеансу.");
                return;
            }

            if (Replay != null)
            {
                if (!MatchesRecord(Replay)) failed?.Invoke(RecordRaid.Message(RecordRaid.Issue.Record));
                else done?.Invoke(Replay);
                return;
            }
            if (!string.IsNullOrEmpty(ReplayId))
            {
                var file = Replays.Read(ReplayId);
                if (file != null && !MatchesRecord(file))
                    failed?.Invoke(RecordRaid.Message(RecordRaid.Issue.Record));
                else if (file != null)
                {
                    Replay = file;
                    done?.Invoke(file);
                }
                else failed?.Invoke(LocalizationService.Language == "en" ? "This match replay was not saved." : "Повтор этой партии не сохранился.");
                return;
            }
            if (RecordId > 0)
            {
                // One raid activation per ghost, even when the player clicks
                // the banner repeatedly before the HTTP request completes.
                if (_replayLoading) return;
                _replayLoading = true;
                SocialCloud.FetchReplay(new SocialCloud.RecordInfo
                {
                    id = RecordId,
                    name = Name,
                    mode = Mode,
                    ruleCode = RuleCode,
                    mapPath = MapPath,
                    mapName = MapName,
                    score = Score,
                    won = Won,
                    seats = Seats
                }, replay =>
                {
                    _replayLoading = false;
                    if (!SocialCloud.BelongsToCurrentSession(SteamOwner, SteamGeneration))
                    {
                        failed?.Invoke(LocalizationService.Language == "en"
                            ? "Steam account changed; raid cancelled."
                            : "Steam-аккаунт изменился, рейд отменён.");
                        return;
                    }
                    replay.source = Source == "friend" ? "friend" : "club";
                    Replay = replay;
                    done?.Invoke(replay);
                }, error =>
                {
                    _replayLoading = false;
                    failed?.Invoke(error);
                });
                return;
            }
            failed?.Invoke(LocalizationService.Language == "en" ? "No replay is available for this record." : "У этого рекорда нет повтора.");
        }

        /// <summary>Посчитать счёт призрака по кругам, проиграв его партию (быстро: только действия, без интерфейса).</summary>
        public void BuildTimeline(CityMap map)
        {
            ScoreByRound = null;
            var replay = Replay;
            if (replay?.start?.players == null || replay.start.config == null || map == null ||
                replay.authorSeat < 0 || replay.authorSeat >= replay.start.players.Length ||
                replay.history == null || replay.history.Length == 0) return;
            try
            {
                var start = replay.start;
                var characters = (start.characters ?? new int[start.players.Length]).Select(c => (CharacterKind)c).ToList();
                var game = new Game(map, start.players, start.config, start.seed, characters);
                int players = game.Players.Count;
                var scores = new List<int> { 0 };
                int AuthorScore() => game.Players[replay.authorSeat].RoadPoints + game.Players[replay.authorSeat].GoalPoints + game.Players[replay.authorSeat].LuckPoints;
                foreach (var command in replay.history ?? new GameCommand[0])
                {
                    // Never publish a plausible-looking partial timeline from an incompatible replay.
                    if (!game.Execute(command).Success) return;
                    if (game.Phase == GamePhase.SetupContracts) continue;
                    int round = (game.TurnNumber - 1) / Math.Max(1, players) + 1;
                    while (scores.Count <= round) scores.Add(AuthorScore());
                    scores[round] = AuthorScore();
                }
                if (scores.Count > 1) ScoreByRound = scores.ToArray();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось посчитать ход партии призрака: " + e.Message);
            }
        }
    }

    /// <summary>Где искать призраков: друзья Steam, клуб, другие профили этого компьютера, свой рекорд.</summary>
    public static class Ghosts
    {
        /// <summary>Все призраки на карте в режиме — лучший результат каждого автора, от большего счёта к меньшему.</summary>
        public static List<Ghost> For(string mode, string mapPath, int coopDifficulty = 0, int scenario = 0)
        {
            // Ensure any social caches from an old Steam account are cleared
            // before reading them into the new game's ghost selection.
            _ = SocialCloud.CurrentSteamAccount;
            var list = new List<Ghost>();
            if (string.IsNullOrEmpty(mapPath)) return list;
            string me = Profiles.Active?.name ?? "";
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool Eligible(SocialCloud.RecordInfo record) =>
                record != null && record.mode == mode && record.mapPath == mapPath &&
                SocialReplayMatch.SameRules(record, scenario, coopDifficulty);
            foreach (var record in SocialCloud.FriendRecords.Where(Eligible).OrderByDescending(r => r.score))
                if (seen.Add("f:" + record.playerId)) list.Add(Ghost.FromRecord(record, "friend"));

            var club = SocialCloud.Club;
            if (club != null && club.HasClub && club.records != null)
            {
                string account = SocialCloud.CurrentSteamAccount;
                foreach (var record in club.records.Where(Eligible).OrderByDescending(r => r.score))
                {
                    if (RecordFilters.IsMine(record, account)) continue;
                    if (seen.Add("f:" + record.playerId)) list.Add(Ghost.FromRecord(record, "club"));
                }
            }

            // Другие профили на этом компьютере (горячий стул) — по сохранённым повторам.
            foreach (var best in ReplayRetention.Leaders(Replays.Entries.Where(e => !string.IsNullOrEmpty(e.author) &&
                         ReplayRetention.Matches(e, mode, mapPath, coopDifficulty, scenario))))
            {
                bool self = string.Equals(best.author, me, StringComparison.OrdinalIgnoreCase);
                if (self) continue;
                if (seen.Add("l:" + best.author)) list.Add(Ghost.FromEntry(best, false));
            }

            list = list.OrderByDescending(g => g.Score).ToList();
            // Свой рекорд — в конце: им можно бросить вызов самому себе, если других нет.
            var own = Replays.Best(me, mode, mapPath, coopDifficulty, scenario);
            if (own != null) list.Add(Ghost.FromEntry(own, true));
            return list;
        }

        /// <summary>Главный призрак для баннера: лучший чужой результат, иначе свой рекорд.</summary>
        public static Ghost Best(string mode, string mapPath) => For(mode, mapPath).FirstOrDefault();
    }
}
