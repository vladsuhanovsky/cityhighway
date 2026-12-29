using System;
using System.Collections.Generic;
using System.Linq;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    public enum BotLevel
    {
        /// <summary>Строит сеть под контракты и умеет пользоваться платным проездом.</summary>
        Smart,
        /// <summary>Случайные разрешённые ходы — для разминки.</summary>
        Random
    }

    /// <summary>Участник партии: имя, человек или бот, уровень бота.</summary>
    [Serializable]
    public class PlayerSlot
    {
        public string name = "Игрок";
        public bool isBot;
        public BotLevel botLevel = BotLevel.Smart;
        /// <summary>Персонаж: -2 — выбор из двух в начале партии, -1 — случайный, иначе CharacterKind как int (0 — без персонажа).</summary>
        public int character = DraftCharacter;

        public const int RandomCharacter = -1;
        public const int DraftCharacter = -2;

        public PlayerSlot() { }

        public PlayerSlot(string name, bool isBot, BotLevel botLevel = BotLevel.Smart)
        {
            this.name = name;
            this.isBot = isBot;
            this.botLevel = botLevel;
        }

        // Stable serialized value; missing field in older JSON resolves to Balanced (0).
        public ClassicBotPersonality classicPersonality = ClassicBotPersonality.Balanced;

        public ClassicBotPersonality EffectiveClassicPersonality =>
            Enum.IsDefined(typeof(ClassicBotPersonality), classicPersonality)
                ? classicPersonality : ClassicBotPersonality.Balanced;

        public IBot CreateBot(int seed, bool allowClassicPersonality = false)
        {
            if (botLevel == BotLevel.Random)
                return ClassicBotFactory.Create(seed, ClassicBotDifficulty.Training);
            if (allowClassicPersonality && isBot && botLevel == BotLevel.Smart &&
                EffectiveClassicPersonality != ClassicBotPersonality.Balanced)
                return ClassicBotFactory.CreateExperimental(seed, EffectiveClassicPersonality);
            return ClassicBotFactory.Create(seed, ClassicBotDifficulty.Standard);
        }
    }

    /// <summary>Shared stable cycle and localization keys for optional classic bot styles.</summary>
    public static class ClassicBotPersonalityText
    {
        public static ClassicBotPersonality Next(ClassicBotPersonality value)
        {
            switch (value)
            {
                case ClassicBotPersonality.Balanced: return ClassicBotPersonality.CompactNetworks;
                case ClassicBotPersonality.CompactNetworks: return ClassicBotPersonality.OwnRoads;
                case ClassicBotPersonality.OwnRoads: return ClassicBotPersonality.ReserveBuilder;
                case ClassicBotPersonality.ReserveBuilder: return ClassicBotPersonality.Expansionist;
                case ClassicBotPersonality.Expansionist: return ClassicBotPersonality.RiskAverse;
                default: return ClassicBotPersonality.Balanced;
            }
        }

        public static string Key(ClassicBotPersonality value)
        {
            switch (value)
            {
                case ClassicBotPersonality.CompactNetworks: return "menu.new_game.bot_style.compact";
                case ClassicBotPersonality.OwnRoads: return "menu.new_game.bot_style.own_roads";
                case ClassicBotPersonality.ReserveBuilder: return "menu.new_game.bot_style.reserve";
                case ClassicBotPersonality.Expansionist: return "menu.new_game.bot_style.expansion";
                case ClassicBotPersonality.RiskAverse: return "menu.new_game.bot_style.risk_averse";
                default: return "menu.new_game.bot_style.balanced";
            }
        }

        public static string Title(ClassicBotPersonality value) => LocalizationService.Get(Key(value));
        public static string Label(ClassicBotPersonality value) =>
            string.Format(LocalizationService.Get("menu.new_game.bot_style.label"), Title(value));
        public static string Hint(ClassicBotPersonality value) =>
            LocalizationService.Get(Key(value) + ".hint");
    }

    /// <summary>Настройки партии из главного меню. Запоминаются между запусками (PlayerPrefs).</summary>
    [Serializable]
    public class GameSetup
    {
        const string PrefsKey = "CityHighways.Setup.v1";

        public List<PlayerSlot> players = new List<PlayerSlot>();
        /// <summary>0 — по числу игроков (как в правилах), иначе у всех ровно столько участков.</summary>
        public int roadPieces;
        public bool hideCardsBetweenTurns = true;
        /// <summary>Таймер хода человека в секундах; 0 — без таймера. Время вышло — ход доигрывает бот.</summary>
        public int turnSeconds;

        public static readonly int[] TurnTimerOptions = { 0, 60, 90, 120, 180 };
        public bool sound = true;
        public string mapResourcePath = "CityHighways/Maps/moscow";
        /// <summary>Сценарий партии (ScenarioKind как int).</summary>
        public int scenario;
        /// <summary>Кооператив «Город против всех»: все компании — одна команда против города.</summary>
        public bool cooperative;
        public int coopDifficulty;
        // Campaign checkpoints persist these fields; ordinary menu preferences do not use them.
        public string campaignMission = "";
        public string campaignOwner = "";
        public bool IsCampaign => !string.IsNullOrEmpty(campaignMission);

        /// <summary>Personality is an optional local competitive style, not a difficulty tier.</summary>
        public bool AllowsClassicBotPersonality(bool online = false) =>
            !online && !magnate && !cooperative && !practice && !tutorial && !IsCampaign;

        public bool ShowsClassicBotPersonality(PlayerSlot slot, bool online = false) =>
            AllowsClassicBotPersonality(online) && slot != null && slot.isBot && slot.botLevel == BotLevel.Smart;

        public IBot CreateBotForSeat(int index, int seed, bool online = false) =>
            players[index].CreateBot(seed, ShowsClassicBotPersonality(players[index], online));
        /// <summary>«Логистический магнат» — основной режим: город генерируется заново, компании возят грузы.</summary>
        public bool magnate = true;
        /// <summary>Сложность магната (MagnateDifficulty как int): 0 лёгкая, 1 обычная, 2 сложная, 3 эксперт.</summary>
        public int magnateDifficulty = 1;
        /// <summary>Обучение магната пройдено или пропущено — больше не показывать само.</summary>
        public bool magnateTutorialDone;
        /// <summary>Слои карты магната (битовая маска MagnateView.Layer): названия станций, грузы, фуры, свободные дороги, фокус.</summary>
        public int magnateLayers = 109;
        /// <summary>Слои карты соревнования и кооператива (битовая маска GameView.MapLayer): подписи, свободные дороги, машины, люди, фокус.</summary>
        public int classicLayers = 31;

        /// <summary>Тренировочная партия из раздела «Обучение»: её настройки не сохраняются поверх настроек игрока.</summary>
        // Session-only opt-in. Never stored in ordinary new-game preferences.
        [NonSerialized] public bool magnateEconomyPreview;
        public bool IsMagnateEconomyPreview => magnate && practice && magnateEconomyPreview &&
            !tutorial && !forceMagnateTutorial && !magnateTutorialMap && !cooperative && !IsCampaign;

        public static GameSetup CreateMagnateEconomyPreview(GameSetup source)
        {
            if (source == null || !source.magnate || source.cooperative || source.IsCampaign ||
                source.tutorial || source.practice || source.forceMagnateTutorial || source.magnateTutorialMap)
                return null;
            // Keep menu settings and player slots independent of the test match.
            var setup = JsonUtility.FromJson<GameSetup>(JsonUtility.ToJson(source));
            setup.practice = true;
            setup.magnateEconomyPreview = true;
            return setup;
        }

        public MagnateConfig CreateMagnateConfig()
        {
            var config = MagnateConfig.For((MagnateDifficulty)Mathf.Clamp(magnateDifficulty, 0, 3));
            bool coach = !IsMagnateEconomyPreview && (forceMagnateTutorial ||
                (!magnateTutorialDone && players.Any(p => !p.isBot)));
            config.RandomFirstPlayer = players.Any(p => p.isBot) && !coach;
            config.OpeningBuildRound = !coach && !magnateTutorialMap;
            if (!config.OpeningBuildRound) config.Rounds = MagnateConfig.StandardRounds;
            if (magnateTutorialMap)
            {
                config.Rounds = TutorialMagnateRounds;
                config.TrucksPerPlayer = TutorialMagnateTrucks;
            }
            if (IsMagnateEconomyPreview)
            {
                config.TrafficPolicy = MagnateTrafficPolicy.PriorityAdmission;
                config.ProductionChains = true;
                config.ProductionBacklog = true;
                config.SpecializedProduction = true;
                config.DynamicCityDemand = true;
            }
            return config;
        }

        [NonSerialized] public bool practice;
        [NonSerialized] public DailyMatch daily;
        [NonSerialized] public bool coopTraining;
        [NonSerialized] internal PlayerProfile trainingOwner;
        internal GameMode Mode => magnate ? GameMode.Magnate : cooperative ? GameMode.Coop : GameMode.Classic;
        public GameMode? TrainingMode
        {
            get
            {
                if (IsCampaign || daily != null || magnateEconomyPreview) return null;
                if (tutorial && !magnate && !cooperative) return GameMode.Classic;
                if (IsCoopTraining) return GameMode.Coop;
                if (practice && magnate && magnateTutorialMap && !cooperative) return GameMode.Magnate;
                return null;
            }
        }

        // Apply only the lesson's mode to a freshly loaded ordinary setup.
        public void SelectMode(GameMode mode)
        {
            magnate = mode == GameMode.Magnate;
            cooperative = mode == GameMode.Coop;
        }

        public bool IsCoopTraining => practice && cooperative && !magnate && coopTraining;
        /// <summary>Показать обучение магната в этой партии, даже если оно уже пройдено.</summary>
        [NonSerialized] public bool forceMagnateTutorial;
        /// <summary>Обучение магната — на маленькой учебной карте (CityGenerator.GenerateTutorial), партия короче.</summary>
        [NonSerialized] public bool magnateTutorialMap;

        /// <summary>Карта для меню: путь в Resources, название и одна строка описания.</summary>
        public sealed class MapChoice
        {
            public string Path;
            public string Title;
            public string Hint;
            public string EnglishTitle;
            public string EnglishHint;
            public string DisplayTitle => LocalizationService.Language == "en" ? EnglishTitle : Title;
            public string DisplayHint => LocalizationService.Language == "en" ? EnglishHint : Hint;
        }

        public static readonly MapChoice[] Maps =
        {
            new MapChoice { Path = "CityHighways/Maps/moscow", Title = "Москва",
                Hint = "Большой город: 66 мест, Москва-река через всю карту и три района на окраинах.", EnglishTitle = "Moscow", EnglishHint = "A large city with 66 locations, the Moskva River and three outlying districts." },
            new MapChoice { Path = "CityHighways/Maps/amsterdam", Title = "Амстердам",
                Hint = "Компактный город каналов: залив Эй отрезает Норд, Амстел подходит к центру.", EnglishTitle = "Amsterdam", EnglishHint = "A compact canal city: the IJ bay separates Noord, and the Amstel runs toward the centre." },
            new MapChoice { Path = "CityHighways/Maps/chongqing", Title = "Чунцин",
                Hint = "Город мостов и гор: центр зажат между Янцзы и Цзялинцзян, к любому берегу — по мосту.", EnglishTitle = "Chongqing", EnglishHint = "A city of bridges and hills between the Yangtze and Jialing rivers." },
        };

        // Only migrate the preferences for a future game. Saved games and replay
        // commands must keep the original map id, coordinates and road ids.
        internal const string RetiredBerlin = "CityHighways/Maps/berlin";
        internal const string RetiredParis = "CityHighways/Maps/paris";

        internal static bool Retired(string path) =>
            string.Equals(path, RetiredBerlin, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, RetiredParis, StringComparison.OrdinalIgnoreCase);

        internal static string NewGameMap(string path) => Retired(path) ? Maps[0].Path : path;

        // Display saved identities directly, even when the map cannot be selected anymore.
        internal static string HistoricalMapTitle(string path)
        {
            if (string.Equals(path, RetiredBerlin, StringComparison.OrdinalIgnoreCase))
                return CampaignText.T("Berlin", "Берлин");
            if (string.Equals(path, RetiredParis, StringComparison.OrdinalIgnoreCase))
                return CampaignText.T("Paris", "Париж");
            return Array.Find(Maps, m => string.Equals(m.Path, path, StringComparison.OrdinalIgnoreCase))?.DisplayTitle;
        }

        public static MapChoice MapOf(string path) =>
            Array.Find(Maps, m => string.Equals(m.Path, NewGameMap(path), StringComparison.OrdinalIgnoreCase)) ?? Maps[0];
        /// <summary>Обучающая партия: не сохраняется (ни настройки, ни партия) и не пишется в статистику.</summary>
        [NonSerialized] public bool tutorial;

        public const string TutorialMap = "CityHighways/Maps/tutorial";
        /// <summary>Участков у каждого в обучении: карта маленькая, партия — минут на десять.</summary>
        public const int TutorialPieces = 14;

        /// <summary>Настройки обучающей партии: вы против умного бота-наставника на карте центра.</summary>
        public static GameSetup CreateTutorial(string playerName, bool sound)
        {
            var setup = new GameSetup
            {
                tutorial = true,
                magnate = false,
                sound = sound,
                hideCardsBetweenTurns = false,
                turnSeconds = 0,
                roadPieces = TutorialPieces,
                mapResourcePath = TutorialMap
            };
            setup.players.Add(new PlayerSlot(string.IsNullOrWhiteSpace(playerName) ? "Вы" : playerName, false) { character = 0 });
            setup.players.Add(new PlayerSlot("Наставник", true, BotLevel.Smart) { character = 0 });
            return setup;
        }

        /// <summary>
        /// Правила обучения: без событий, удачи, аукциона, взяток, сделок и улучшений — только дороги, контракты,
        /// проезд, влияние и финал. Остальное объясняется в конце и в «Правилах».
        /// </summary>
        public static GameConfig TutorialConfig() => new GameConfig
        {
            RoadPiecesOverride = TutorialPieces,
            EventsEnabled = false,
            LuckEnabled = false,
            AuctionEnabled = false,
            BribesEnabled = false,
            TradesEnabled = false,
            UpgradeEnabled = false,
            PassesEnabled = false,
            FinalWarningPieces = 5
        };

        /// <summary>Настройки партии: участки из меню, правила выбранного сценария и режим (кооператив).</summary>
        public GameConfig CreateConfig()
        {
            if (IsCoopTraining) return CoopTrainingConfig();
            var config = Scenarios.Apply(new GameConfig { RoadPiecesOverride = roadPieces },
                scenario >= 0 && scenario < Scenarios.All.Count ? (ScenarioKind)scenario : ScenarioKind.Standard);
            return cooperative ? CooperativeDifficulty.Apply(config, CooperativeDifficulty.Normalize(coopDifficulty)) : config;
        }

        public static readonly string[] DefaultNames = { "Аня", "Борис", "Вера", "Глеб", "Даша" };

        /// <summary>Обучение магната: учебная карта, вы и один бот, лёгкая сложность, наставник с первого раунда.</summary>
        public static GameSetup CreateMagnatePractice(GameSetup stored, string playerName)
        {
            var setup = new GameSetup
            {
                magnate = true, practice = true, forceMagnateTutorial = true, magnateTutorialMap = true, magnateDifficulty = 0,
                sound = stored?.sound ?? true, magnateLayers = stored?.magnateLayers ?? 109, magnateTutorialDone = stored?.magnateTutorialDone ?? false
            };
            setup.players.Add(new PlayerSlot(string.IsNullOrWhiteSpace(playerName) ? "Вы" : playerName, false) { character = 0 });
            setup.players.Add(new PlayerSlot("Борис", true));
            return setup;
        }

        /// <summary>Учебная партия магната: 8 раундов и по 2 фуры — короче и спокойнее обычной.</summary>
        public const int TutorialMagnateRounds = 8, TutorialMagnateTrucks = 2;

        /// <summary>Тренировочный кооператив: вы и два умных бота-союзника на карте Москвы, обычные правила, без персонажей.</summary>
        public static GameSetup CreateCoopPractice(GameSetup stored, string playerName)
        {
            var setup = new GameSetup
            {
                magnate = false, cooperative = true, practice = true, scenario = 0, roadPieces = 0, turnSeconds = 0,
                hideCardsBetweenTurns = false, sound = stored?.sound ?? true, mapResourcePath = "CityHighways/Maps/moscow"
            };
            setup.players.Add(new PlayerSlot(string.IsNullOrWhiteSpace(playerName) ? "Вы" : playerName, false) { character = 0 });
            setup.players.Add(new PlayerSlot("Борис", true) { character = 0 });
            setup.players.Add(new PlayerSlot("Даша", true) { character = 0 });
            return setup;
        }

        public const string CoopTrainingMap = "CityHighways/Maps/coop_training";
        public const int CoopTrainingSeed = 2027;

        /// <summary>Separate short cooperative lesson; ordinary and existing practice settings stay unchanged.</summary>
        public static GameSetup CreateCoopTraining(GameSetup stored, string playerName)
        {
            var setup = CreateCoopPractice(stored, playerName);
            setup.coopTraining = true;
            setup.coopDifficulty = (int)CoopDifficultyKind.Easy;
            setup.mapResourcePath = CoopTrainingMap;
            return setup;
        }

        public static GameConfig CoopTrainingConfig()
        {
            var config = CooperativeDifficulty.Apply(TutorialConfig(), CoopDifficultyKind.Easy);
            config.StartingHandSize = 6;
            config.RoadPiecesOverride = 16;
            config.InitialContractsDealt = 1;
            config.InitialContractsMinKeep = 1;
            config.CoopOrdersToWinByPlayers = new[] { 0, 0, 3, 3, 3, 3 };
            config.CoopOrderRoundsBase = 8;
            config.CoopStartStagger = 3;
            config.CoopCrisisEveryRounds = 4;
            return config;
        }

        /// <summary>Single source of truth for the three onboarding routes.</summary>
        public static GameSetup CreateTraining(GameMode mode, GameSetup stored, string playerName)
        {
            switch (mode)
            {
                case GameMode.Classic: return CreateTutorial(playerName, stored?.sound ?? true);
                case GameMode.Coop: return CreateCoopTraining(stored, playerName);
                case GameMode.Magnate: return CreateMagnatePractice(stored, playerName);
                default: throw new ArgumentOutOfRangeException(nameof(mode));
            }
        }

        public static GameSetup CreateDefault()
        {
            var setup = new GameSetup();
            setup.players.Add(new PlayerSlot("Аня", false));
            setup.players.Add(new PlayerSlot("Борис", true));
            return setup;
        }

        public static GameSetup Load()
        {
            try
            {
                var json = PlayerPrefs.GetString(PrefsKey, "");
                if (!string.IsNullOrEmpty(json))
                {
                    var setup = JsonUtility.FromJson<GameSetup>(json);
                    if (setup != null && setup.players != null && setup.players.Count >= 2)
                    {
                        setup.mapResourcePath = NewGameMap(setup.mapResourcePath);
                        return setup;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Не удалось прочитать настройки, беру стандартные: " + e.Message);
            }
            return CreateDefault();
        }

        public void Save()
        {
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Персонажи для партии: выбранные остаются, «случайным» раздаются разные персонажи
        /// из тех, что никто не выбрал (если таких не хватает — любые), а «выбор из двух» передаётся
        /// в партию пометкой Characters.Draft — персонажей предложит сама игра.
        /// </summary>
        public List<CharacterKind> ResolveCharacters(System.Random rng)
        {
            var chosen = new HashSet<CharacterKind>();
            foreach (var slot in players)
                if (slot.character > 0) chosen.Add((CharacterKind)slot.character);
            var free = new List<CharacterKind>();
            foreach (var kind in Characters.All)
                if (!chosen.Contains(kind)) free.Add(kind);

            var result = new List<CharacterKind>();
            foreach (var slot in players)
            {
                if (slot.character == PlayerSlot.DraftCharacter)
                {
                    result.Add(Characters.Draft);
                    continue;
                }
                if (slot.character != PlayerSlot.RandomCharacter)
                {
                    result.Add((CharacterKind)Mathf.Clamp(slot.character, 0, (int)CharacterKind.Bridger));
                    continue;
                }
                var pool = free.Count > 0 ? free : new List<CharacterKind>(Characters.All);
                var pick = pool[rng.Next(pool.Count)];
                free.Remove(pick);
                result.Add(pick);
            }
            return result;
        }

        public List<string> PlayerNames()
        {
            var names = new List<string>();
            for (int i = 0; i < players.Count; i++)
            {
                var name = (players[i].name ?? "").Trim();
                if (name.Length == 0) name = "Игрок " + (i + 1);
                if (name.Length > 16) name = name.Substring(0, 16);
                names.Add(name);
            }
            return names;
        }
    }
}
