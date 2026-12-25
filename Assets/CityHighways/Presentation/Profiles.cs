using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Net;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Профиль игрока на этом компьютере: кошелёк влияния, статистика и купленное оформление.</summary>
    [Serializable]
    public class PlayerProfile
    {
        public string name = "Игрок";
        /// <summary>Влияние в кошельке: остаток с конца партий минус покупки.</summary>
        public int wallet;
        public string pixelCitizen = "";
        public bool cityTeamMigrated;
        public List<string> citizenPresets = new List<string>();
        public string citizenGreeting;
        public string citizenGoal;
        public string pinnedAchievement;
        public List<string> favoriteCitizens = new List<string>();
        public List<string> citizenPaints = new List<string>();
        public int earnedTotal;
        public int games;
        public int wins;
        public List<string> owned = new List<string>();
        /// <summary>Надетые предметы по видам; пусто — ничего.</summary>
        public string emblem = "";
        public string title = "";
        public string frame = "";
        /// <summary>Своя картинка аватара (файл в папке avatars); пусто — нет.</summary>
        public string avatar = "";
        /// <summary>Профиль привязан к аккаунту Steam: ник и аватар берутся оттуда.</summary>
        public string steamId = "";
        // Stable local campaign identity, independent of profile renames.
        public string campaignId = "";
        // Local onboarding acknowledgement, independent of achievements and tutorial completion.
        public int playerBookVersion;
        public bool coopTrainingCompleted;
        // Local to this profile, independent of wallet, statistics and device-wide coach tips.
        public int modeLessons;
        public int modeTraining;

        public bool IsSteam => !string.IsNullOrEmpty(steamId);

        /// <summary>
        /// Идентификатор игрока — тот же, что у его профиля в магазине: «steam:&lt;SteamID64&gt;» (позже «epic:…»).
        /// Под ним профиль хранится на сервере. Пусто — локальный профиль без магазина.
        /// </summary>
        public string PlatformId => IsSteam ? "steam:" + steamId : "";
        /// <summary>Открытые достижения (Id), отметки для накопительных («победа в сценарии…»), задание дня.</summary>
        public List<string> achievements = new List<string>();
        public List<string> marks = new List<string>();
        /// <summary>День (yyyy-MM-dd), за который задание дня уже засчитано; сколько всего выполнено.</summary>
        public string dailyDone = "";
        public int dailyTotal;
        /// <summary>Сколько контейнеров открыто (раздел «Контейнеры» профиля).</summary>
        public int containersOpened;
        /// <summary>Облако: номера применённых действий администратора (ждут подтверждения сервера), бан и его причина.</summary>
        public List<long> appliedActions = new List<long>();
        public string cloudRevision = "";
        public string pendingCloudRevision = "";
        public bool cloudBanned;
        public string cloudBanReason = "";
        /// <summary>Мастерство персонажей: счётчики по каждому и открытые узлы древа (CharacterMastery).</summary>
        public List<CharacterProgress> characterProgress = new List<CharacterProgress>();
        public List<string> masteryDone = new List<string>();

        public bool HasMark(string mark) => marks != null && marks.Contains(mark);
        public void AddMark(string mark)
        {
            if (marks == null) marks = new List<string>();
            if (!marks.Contains(mark)) marks.Add(mark);
        }
        /// <summary>Наряд персонажа строкой Outfit («body=…;hat=…»); пусто — наряд по умолчанию.</summary>
        public string outfit = "";
        /// <summary>Наряд другого пола: запоминается при переключении «Мужчина / Женщина» и возвращается обратно.</summary>
        public string outfitAlt = "";

        public Outfit Outfit => Outfit.Parse(outfit);

        /// <summary>История кошелька: доходы и траты (последние 400 записей). Ведётся с версии 30 — раньше заработанное есть только в итоге.</summary>
        public List<WalletEntry> history = new List<WalletEntry>();

        /// <summary>Вещь персонажа есть: бесплатная (цена 0) или куплена.</summary>
        public bool HasClothing(CharacterItem item) => item != null && (item.price <= 0 || owned.Contains(item.id));

        public bool Owns(string id) => owned.Contains(id);

        public string Equipped(ShopKind kind) => kind == ShopKind.Emblem ? emblem : kind == ShopKind.Title ? title : frame;

        public void Equip(ShopKind kind, string id)
        {
            if (kind == ShopKind.Emblem) emblem = id;
            else if (kind == ShopKind.Title) title = id;
            else frame = id;
        }

        public PlayerLook Look => new PlayerLook(emblem, title, frame, Outfit.Serialize());
    }

    /// <summary>Строка истории кошелька.</summary>
    [Serializable]
    public class WalletEntry
    {
        /// <summary>Когда: «yyyy-MM-dd HH:mm».</summary>
        public string time;
        /// <summary>Сколько влияния: плюс — доход, минус — трата.</summary>
        public int amount;
        /// <summary>Откуда: game (остаток с партии), achievement, daily, shop (оформление), clothing (одежда).</summary>
        public string source;
        public string note;

        public string Day => time != null && time.Length >= 10 ? time.Substring(0, 10) : "";
    }

    [Serializable]
    public class ProfileBook
    {
        public List<PlayerProfile> profiles = new List<PlayerProfile>();
        public string active = "";
        public string playerId = ""; // Local statistics identity, never included in the cloud payload.
        public List<string> paidMatches = new List<string>();
        public List<PlayerProfile> archivedProfiles = new List<PlayerProfile>();
        public List<CompanyIdentityRecord> companies = new List<CompanyIdentityRecord>();
    }

    public enum ShopKind { Emblem, Title, Frame }

    /// <summary>Предмет оформления: эмблема у имени, титул под именем или рамка строки игрока.</summary>
    public sealed class ShopItem
    {
        public string Id { get; }
        public ShopKind Kind { get; }
        public string Name { get; }
        public string DisplayName => LocalizationService.GetOrFallback("shop." + Id + ".name", Name);
        public int Price { get; }
        /// <summary>Только из контейнеров: в «Стиле» не продаётся. Цена — ценность (редкость и возврат за дубликат).</summary>
        public bool Exclusive { get; }
        /// <summary>Только за мастерство персонажа (древо в профиле): не продаётся и из контейнеров не выпадает.</summary>
        public bool Mastery { get; }

        public ShopItem(string id, ShopKind kind, string name, int price, bool exclusive = false, bool mastery = false)
        {
            Id = id;
            Kind = kind;
            Name = name;
            Price = price;
            Exclusive = exclusive || mastery;
            Mastery = mastery;
        }
    }

    /// <summary>Как выглядит игрок за столом (по его профилю). Пустые поля — без украшений.</summary>
    public readonly struct PlayerLook
    {
        public readonly string Emblem;
        public readonly string Title;
        public readonly string Frame;
        /// <summary>Наряд персонажа (строка Outfit); пусто — по умолчанию.</summary>
        public readonly string Outfit;

        public PlayerLook(string emblem, string title, string frame, string outfit = "")
        {
            Emblem = emblem ?? "";
            Title = title ?? "";
            Frame = frame ?? "";
            Outfit = outfit ?? "";
        }

        public static readonly PlayerLook None = new PlayerLook("", "", "");
    }

    /// <summary>Профили и магазин оформления. Хранятся в JSON рядом со статистикой партий.</summary>
    public static class Profiles
    {
        public static string FilePath => Path.Combine(Application.persistentDataPath, "cityhighways_profiles.json");

        public static readonly ShopItem[] Catalog =
        {
            new ShopItem("emblem_star", ShopKind.Emblem, "Звезда", 15),
            new ShopItem("emblem_diamond", ShopKind.Emblem, "Ромб", 15),
            new ShopItem("emblem_gear", ShopKind.Emblem, "Шестерня", 20),
            new ShopItem("emblem_flag", ShopKind.Emblem, "Флажок", 20),
            new ShopItem("emblem_bolt", ShopKind.Emblem, "Молния", 25),
            new ShopItem("emblem_crown", ShopKind.Emblem, "Корона", 40),

            new ShopItem("title_foreman", ShopKind.Title, "Прораб года", 10),
            new ShopItem("title_friend", ShopKind.Title, "Друг мэрии", 15),
            new ShopItem("title_bridges", ShopKind.Title, "Мостостроитель", 15),
            new ShopItem("title_asphalt", ShopKind.Title, "Король асфальта", 20),
            new ShopItem("title_honest", ShopKind.Title, "Неподкупный", 25),
            new ShopItem("title_cardinal", ShopKind.Title, "Серый кардинал", 30),

            new ShopItem("frame_steel", ShopKind.Frame, "Стальная рамка", 20),
            new ShopItem("frame_neon", ShopKind.Frame, "Неоновая рамка", 30),
            new ShopItem("frame_gold", ShopKind.Frame, "Золотая рамка", 35),

            // Только из контейнеров.
            new ShopItem("emblem_truck", ShopKind.Emblem, "Фура", 28, true),
            new ShopItem("emblem_cup", ShopKind.Emblem, "Кубок", 45, true),
            new ShopItem("title_logist", ShopKind.Title, "Логист от бога", 18, true),
            new ShopItem("title_highway", ShopKind.Title, "Хозяин трассы", 28, true),
            new ShopItem("title_mayor", ShopKind.Title, "Почти мэр", 45, true),
            new ShopItem("frame_violet", ShopKind.Frame, "Фиолетовая рамка", 18, true),
            new ShopItem("frame_ruby", ShopKind.Frame, "Рубиновая рамка", 28, true),
            new ShopItem("frame_platinum", ShopKind.Frame, "Платиновая рамка", 45, true),

            // Только за мастерство персонажей (ветка «Подмастерье»).
            new ShopItem("title_m_lucky", ShopKind.Title, "Баловень судьбы", 30, mastery: true),
            new ShopItem("title_m_foreman", ShopKind.Title, "Бригадир года", 30, mastery: true),
            new ShopItem("title_m_insurer", ShopKind.Title, "Без рисков", 30, mastery: true),
            new ShopItem("title_m_tollman", ShopKind.Title, "Король шлагбаумов", 30, mastery: true),
            new ShopItem("title_m_official", ShopKind.Title, "Свой человек в мэрии", 30, mastery: true),
            new ShopItem("title_m_bridger", ShopKind.Title, "Мастер мостов", 30, mastery: true)
        };

        public static ShopItem Item(string id) => Catalog.FirstOrDefault(i => i.Id == id);

        public static string TitleText(string id) => Item(id)?.DisplayName ?? "";

        public static Color FrameColor(string id)
        {
            switch (id)
            {
                case "frame_gold": return new Color(0.98f, 0.78f, 0.25f);
                case "frame_neon": return new Color(0.30f, 0.95f, 0.90f);
                case "frame_steel": return new Color(0.70f, 0.76f, 0.84f);
                case "frame_violet": return new Color(0.66f, 0.42f, 0.98f);
                case "frame_ruby": return new Color(0.92f, 0.20f, 0.32f);
                case "frame_platinum": return new Color(0.88f, 0.94f, 1.00f);
                default: return Color.clear;
            }
        }

        static ProfileBook _book;
        static bool _readFailed;
        static bool _backupBeforeSave;
        public static bool RestoredFromBackup { get; private set; }
        public static bool BackupFailed { get; private set; }
        public static bool ReadFailed => _readFailed;

        public static void SelectPrimary(ProfileBook book)
        {
            if (book?.profiles == null || book.profiles.Any(p => p == null || string.IsNullOrWhiteSpace(p.name)))
                throw new InvalidDataException("Invalid profile list");
            if (book.profiles.Count == 0) return;
            var primary = book.profiles.FirstOrDefault(p => p.name == book.active)
                ?? book.profiles.FirstOrDefault(p => Key(p.name) == Key(book.active)) ?? book.profiles[0];
            if (book.archivedProfiles == null) book.archivedProfiles = new List<PlayerProfile>();
            foreach (var other in book.profiles)
                if (other != primary) book.archivedProfiles.Add(other);
            book.profiles.Clear();
            book.profiles.Add(primary);
            book.active = primary.name;
            EnsurePlayerId(book);
            if (primary.owned == null) primary.owned = new List<string>();
            MigrateCityTeam(primary);
        }

        // Snapshot the previous level unlocks once. Purchased citizens already use the same IDs.
        internal static void MigrateCityTeam(PlayerProfile profile)
        {
            if (profile == null || profile.cityTeamMigrated) return;
            if (profile.owned == null) profile.owned = new List<string>();
            int rank = PixelCitizen.Rank(profile);
            void Keep(string id, int previousLevel)
            {
                string key = PixelCitizen.Find(id).Ownership;
                if (rank >= previousLevel && !profile.owned.Contains(key)) profile.owned.Add(key);
            }
            Keep("mechanic", 4);
            Keep("dispatcher", 11);
            // The old free accessories can be in either an applied look or a saved slot.
            void KeepGear(List<string> tokens)
            {
                if (tokens == null) return;
                foreach (string token in tokens)
                {
                    if (string.IsNullOrEmpty(token)) continue;
                    int slash = token.IndexOf('/');
                    if (slash < 1 || PixelCitizen.Find(token.Substring(0, slash)) == null) continue;
                    foreach (var key in PixelCitizen.CaseGear)
                    {
                        string id = PixelCitizen.GearId(key);
                        if (token.EndsWith("+" + key, StringComparison.Ordinal) && !profile.owned.Contains(id))
                            profile.owned.Add(id);
                    }
                }
            }
            KeepGear(profile.citizenPaints);
            KeepGear(profile.citizenPresets);
            profile.cityTeamMigrated = true;
        }

        public static int ProgressSeat(GameSetup setup, int? onlineSeat = null)
        {
            if (onlineSeat.HasValue) return onlineSeat.Value;
            return setup?.players?.FindIndex(p => p != null && !p.isBot) ?? -1;
        }

        // Training still uses the owner's appearance, but only regular matches pay rewards.
        internal static int RewardSeat(GameSetup setup, int? onlineSeat = null)
        {
            if (setup == null || setup.tutorial || setup.practice || setup.IsCampaign) return -1;
            return ProgressSeat(setup, onlineSeat);
        }

        public static ProfileBook Book
        {
            get
            {
                if (_book == null) _book = Load();
                return _book;
            }
        }

        // Keep the original bytes, including fields unknown to this version.
        internal static string BackUpLegacyBook(string path)
        {
            string folder = Path.Combine(Path.GetDirectoryName(path), "profile-backups");
            Directory.CreateDirectory(folder);
            string backup = Path.Combine(folder, "before-single-" + Guid.NewGuid().ToString("N") + ".json");
            File.Copy(path, backup, false);
            return backup;
        }

        static ProfileBook Load()
        {
            try
            {
                var book = ProfileBackups.Load(FilePath, out bool restored);
                RestoredFromBackup = restored;
                _backupBeforeSave = book?.profiles != null && book.profiles.Count > 1;
                SelectPrimary(book);
                return book;
            }
            catch (Exception e)
            {
                _readFailed = true;
                Debug.LogWarning("City Highways: ошибка загрузки, запись профиля отключена. " + e.Message);
                return new ProfileBook();
            }
        }

        /// <summary>Сохранить на диск и (для профиля Steam) отправить на сервер чуть позже.</summary>
        public static void Save()
        {
            if (TrySaveLocal()) CloudProfiles.MarkDirty();
        }

        /// <summary>Только на диск (после изменений, пришедших с сервера).</summary>
        public static void SaveLocal() => TrySaveLocal();

        // Cloud acknowledgements must not be sent before the corresponding
        // local progress and receipt have been persisted successfully.
        public static bool TrySaveLocal() => WriteBook(false);

        static bool WriteBook(bool match)
        {
            try
            {
                var book = Book;
                if (_readFailed) return false;
                string json = JsonUtility.ToJson(book, true);
                if (_backupBeforeSave)
                {
                    BackUpLegacyBook(FilePath);
                    _backupBeforeSave = false;
                }
                if (match) MatchJournal.Stage(FilePath, json);
                ReplayStorageIO.WriteAtomic(FilePath, json);
                MatchJournal.Clear(FilePath);
                try
                {
                    ProfileBackups.Capture(FilePath, json);
                    BackupFailed = false;
                }
                catch (Exception backupError)
                {
                    // The primary write has committed. Do not roll back a purchase in memory.
                    BackupFailed = true;
                    Debug.LogWarning("City Highways: резервная копия не создана. " + backupError.Message);
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("City Highways: профили не сохранились. " + e.Message);
                return false;
            }
        }

        internal static bool RetryMatch()
        {
            if (!WriteBook(true)) return false;
            CloudProfiles.MarkDirty();
            return true;
        }

        internal static bool Paid(ProfileBook book, string id)
        {
            var receipts = book?.paidMatches;
            if (string.IsNullOrWhiteSpace(id) || receipts == null) return false;
            if (receipts.Contains(id)) return true;
            // Keep opaque legacy keys exact. GUID formatting can change on import.
            if (!Guid.TryParse(id, out var match)) return false;
            foreach (string receipt in receipts)
                if (Guid.TryParse(receipt, out var paid) && paid == match) return true;
            return false;
        }

        static bool FinishMatch(List<Credit> credits, string id)
        {
            if (credits.Count == 0) return true;
            if (Book.paidMatches == null) Book.paidMatches = new List<string>();
            Book.paidMatches.Add(id);
            return RetryMatch();
        }

        static string Key(string name) => (name ?? "").Trim().ToLowerInvariant();

        public static PlayerProfile Find(string name) =>
            string.IsNullOrWhiteSpace(name) ? null : Book.profiles.FirstOrDefault(p => Key(p.name) == Key(name));

        internal static string EnsurePlayerId(ProfileBook book)
        {
            if (!Guid.TryParseExact(book.playerId, "N", out var id) || id == Guid.Empty)
                book.playerId = Guid.NewGuid().ToString("N");
            return book.playerId;
        }

        static PlayerProfile CreatePrimary(string name)
        {
            var profile = new PlayerProfile { name = name, cityTeamMigrated = true };
            Book.profiles.Add(profile);
            Book.active = name;
            EnsurePlayerId(Book);
            return profile;
        }

        /// <summary>Активный профиль (для сетевой игры и как имя первого игрока); создаётся при первом обращении.</summary>
        public static PlayerProfile Active
        {
            get
            {
                var profile = Find(Book.active) ?? Book.profiles.FirstOrDefault();
                if (profile == null)
                {
                    profile = CreatePrimary("Игрок");
                    Save();
                }
                Book.active = profile.name;
                return profile;
            }
        }

        public static string Rename(PlayerProfile profile, string newName)
        {
            if (profile.IsSteam) return "Имя профиля Steam берётся из Steam.";
            newName = (newName ?? "").Trim();
            if (newName.Length == 0) return "Имя не может быть пустым.";
            if (newName.Length > 16) newName = newName.Substring(0, 16);
            var other = Find(newName);
            if (other != null && other != profile) return "Профиль с таким именем уже есть.";
            bool active = Key(Book.active) == Key(profile.name);
            string oldCompanyKey = CompanyIdentity.OwnerKey(profile);
            profile.name = newName;
            CompanyIdentity.Move(Book, oldCompanyKey, CompanyIdentity.OwnerKey(profile));
            if (active) Book.active = newName;
            Save();
            return null;
        }

        public static string AvatarFolder => Path.Combine(Application.persistentDataPath, "avatars");
        const int AvatarSize = 256;
        static readonly Dictionary<string, Texture2D> AvatarCache = new Dictionary<string, Texture2D>();

        /// <summary>Картинка аватара: своя загруженная, иначе из Steam (для профиля Steam), иначе null.</summary>
        public static Texture2D AvatarOf(PlayerProfile profile)
        {
            if (profile == null) return null;
            if (!string.IsNullOrEmpty(profile.avatar))
            {
                if (AvatarCache.TryGetValue(profile.avatar, out var cached) && cached != null) return cached;
                string path = Path.Combine(AvatarFolder, profile.avatar);
                if (File.Exists(path))
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (texture.LoadImage(File.ReadAllBytes(path)))
                    {
                        texture.wrapMode = TextureWrapMode.Clamp;
                        AvatarCache[profile.avatar] = texture;
                        return texture;
                    }
                }
            }
            var steam = NetPlatforms.Steam;
            if (profile.IsSteam && steam != null && steam.Available && profile.steamId == steam.SteamId) return steam.Avatar;
            return null;
        }

        /// <summary>
        /// Загрузить картинку (PNG/JPG) на аватар: обрезается по центру до квадрата, уменьшается до 256×256
        /// и сохраняется в папку профилей. Возвращает текст ошибки или null.
        /// </summary>
        public static string ImportAvatar(PlayerProfile profile, string sourcePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return "Файл не найден.";
                if (new FileInfo(sourcePath).Length > 20 * 1024 * 1024) return "Файл больше 20 МБ.";
                var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!source.LoadImage(File.ReadAllBytes(sourcePath))) return "Это не PNG и не JPG.";

                int side = Mathf.Min(source.width, source.height);
                int x0 = (source.width - side) / 2, y0 = (source.height - side) / 2;
                int size = Mathf.Min(AvatarSize, side);
                var result = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x0 + (x + 0.5f) * side / size) / source.width;
                    float v = (y0 + (y + 0.5f) * side / size) / source.height;
                    pixels[y * size + x] = source.GetPixelBilinear(u, v);
                }
                result.SetPixels(pixels);
                result.Apply();
                UnityEngine.Object.Destroy(source);

                Directory.CreateDirectory(AvatarFolder);
                string file = $"avatar_{Guid.NewGuid():N}.png";
                File.WriteAllBytes(Path.Combine(AvatarFolder, file), result.EncodeToPNG());
                RemoveAvatarFile(profile);
                profile.avatar = file;
                result.wrapMode = TextureWrapMode.Clamp;
                AvatarCache[file] = result;
                Save();
                return null;
            }
            catch (Exception e)
            {
                return "Не удалось загрузить картинку: " + e.Message;
            }
        }

        public static void RemoveAvatar(PlayerProfile profile)
        {
            RemoveAvatarFile(profile);
            profile.avatar = "";
            Save();
        }

        static void RemoveAvatarFile(PlayerProfile profile)
        {
            if (string.IsNullOrEmpty(profile.avatar)) return;
            AvatarCache.Remove(profile.avatar);
            try
            {
                string path = Path.Combine(AvatarFolder, profile.avatar);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
                // старый файл останется — не страшно
            }
        }

        // ================================================================== Steam

        // Never reassign existing progress by matching a Steam display name.
        public static void SyncSteam()
        {
            var steam = NetPlatforms.Steam;
            if (steam == null || !steam.Available || string.IsNullOrEmpty(steam.SteamId)) return;
            var profile = Book.profiles.FirstOrDefault();
            if (_readFailed || (profile != null && profile.steamId != steam.SteamId)) return;
            string persona = string.IsNullOrWhiteSpace(steam.PersonaName) ? "Игрок Steam" : steam.PersonaName.Trim();
            if (profile == null) profile = CreatePrimary(persona);
            profile.steamId = steam.SteamId;
            profile.name = Book.active = persona;
            Save();
        }

        public static PlayerLook LookFor(string name) => Find(name)?.Look ?? PlayerLook.None;

        /// <summary>Записать доход или трату в историю кошелька (сохраняет вызывающий).</summary>
        public static void Record(PlayerProfile profile, int amount, string source, string note)
        {
            if (profile == null || amount == 0) return;
            if (profile.history == null) profile.history = new List<WalletEntry>();
            profile.history.Add(new WalletEntry { time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), amount = amount, source = source, note = note });
            if (profile.history.Count > 400) profile.history.RemoveRange(0, profile.history.Count - 400);
        }

        // Stage collection edits so a failed write also restores a full, capped history.
        internal static string Purchase(PlayerProfile profile, Action apply, Func<bool> persist = null) =>
            CommitChange(profile, apply, persist, true);

        static string CommitChange(PlayerProfile profile, Action apply, Func<bool> persist, bool purchase = false)
        {
            var owned = profile.owned;
            var history = profile.history;
            int wallet = profile.wallet, opened = profile.containersOpened;
            string emblem = profile.emblem, title = profile.title, frame = profile.frame, outfit = profile.outfit;
            string alternate = profile.outfitAlt, citizen = profile.pixelCitizen;
            var presets = profile.citizenPresets;
            string greeting = profile.citizenGreeting;
            string goal = profile.citizenGoal;
            var favorites = profile.favoriteCitizens;
            var paints = profile.citizenPaints;
            bool committed = false;
            try
            {
                if (purchase)
                {
                    profile.owned = new List<string>(owned);
                    profile.history = history == null ? new List<WalletEntry>() : new List<WalletEntry>(history);
                }
                apply();
                committed = persist == null ? TrySaveLocal() : persist();
            }
            finally
            {
                if (!committed)
                {
                    profile.owned = owned;
                    profile.history = history;
                    profile.wallet = wallet;
                    profile.containersOpened = opened;
                    profile.emblem = emblem;
                    profile.title = title;
                    profile.frame = frame;
                    profile.outfit = outfit;
                    profile.outfitAlt = alternate;
                    profile.pixelCitizen = citizen;
                    profile.citizenPresets = presets;
                    profile.citizenGreeting = greeting;
                    profile.citizenGoal = goal;
                    profile.favoriteCitizens = favorites;
                    profile.citizenPaints = paints;
                }
            }
            if (!committed && !purchase) return LocalizationService.Language == "en"
                ? "Could not save your appearance. Previous look restored."
                : "Не удалось сохранить внешний вид. Возвращён прежний образ.";
            if (!committed) return LocalizationService.Language == "en"
                ? "Could not save the purchase. No influence was spent."
                : "Не удалось сохранить покупку. Влияние не списано.";
            if (persist == null) CloudProfiles.MarkDirty();
            return null;
        }

        // Slots are independent of the last equipped palette. Check the previous value
        // again after the overwrite dialog in case another save replaced it.
        internal static string SaveCitizenPreset(PlayerProfile profile, int slot, PixelCitizen expected,
            PixelCitizen next, Func<bool> persist = null)
        {
            if (profile == null || profile.cloudBanned || slot < 0 || slot >= PixelCitizen.PresetCount ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null)))
                return LocalizationService.Get("citizen.unavailable");
            if (PixelCitizen.Preset(profile, slot) != expected)
                return LocalizationService.Get("citizen.preset_changed");
            if (next != null && (!next.Available(profile) || !next.GearAvailable(profile))) return LocalizationService.Get("citizen.locked");
            if (next == expected) return null;
            return CommitChange(profile, () =>
            {
                var copy = new List<string>(PixelCitizen.PresetCount);
                for (int i = 0; i < PixelCitizen.PresetCount; i++)
                {
                    if (i == slot) copy.Add(next == null ? "" : next.Id + "/" + next.StyleKey);
                    else copy.Add(profile.citizenPresets != null && i < profile.citizenPresets.Count
                        ? profile.citizenPresets[i] ?? "" : "");
                }
                profile.citizenPresets = copy;
            }, persist);
        }

        internal static string WearCitizenPreset(PlayerProfile profile, int slot, PixelCitizen expected,
            Func<bool> persist = null)
        {
            if (expected == null || PixelCitizen.Preset(profile, slot) != expected)
                return LocalizationService.Get("citizen.preset_changed");
            return ChooseCitizen(profile, expected.Id, false, persist, expected.ColorKey, expected.AccessoryKey);
        }

        internal static string SetGreeting(PlayerProfile profile, string key, Func<bool> persist = null)
        {
            if (profile == null || profile.cloudBanned || Array.IndexOf(PixelCitizen.Greetings, key) < 0 ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null)))
                return LocalizationService.Get("citizen.unavailable");
            if (profile.citizenGreeting == key) return null;
            return CommitChange(profile, () => profile.citizenGreeting = key, persist);
        }

        internal static bool SetAchievementGoal(PlayerProfile profile, string id, Func<bool> persist = null)
        {
            if (profile == null || profile.cloudBanned ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null))) return false;
            if (id != null && !Achievements.All.Any(a => a.Id == id && !Achievements.Unlocked(profile, a))) return false;
            string previous = profile.pinnedAchievement;
            if (id == previous) return true;
            bool saved = false;
            try
            {
                profile.pinnedAchievement = id;
                saved = persist == null ? TrySaveLocal() : persist();
            }
            finally
            {
                if (!saved) profile.pinnedAchievement = previous;
            }
            if (saved && persist == null) CloudProfiles.MarkDirty();
            return saved;
        }

        internal static string SetCitizenGoal(PlayerProfile profile, string id, Func<bool> persist = null)
        {
            if (profile == null || profile.cloudBanned ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null)))
                return LocalizationService.Get("citizen.unavailable");
            if (id != null)
            {
                var item = PixelCitizen.Find(id);
                if (item == null || item.Available(profile)) return LocalizationService.Get("citizen.unavailable");
            }
            if (profile.citizenGoal == id) return null;
            return CommitChange(profile, () => profile.citizenGoal = id, persist);
        }

        // A bookmark may also be a wishlist entry. It never grants ownership.
        internal static string SetCitizenFavorite(PlayerProfile profile, string id, bool favorite,
            Func<bool> persist = null)
        {
            var item = PixelCitizen.Find(id);
            if (item == null || profile == null || profile.cloudBanned ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null)))
                return LocalizationService.Get("citizen.unavailable");
            if (item.Favorite(profile) == favorite) return null;
            return CommitChange(profile, () =>
            {
                var next = new List<string>();
                foreach (var candidate in PixelCitizen.All)
                    if (candidate == item ? favorite : candidate.Favorite(profile)) next.Add(candidate.Id);
                profile.favoriteCitizens = next;
            }, persist);
        }

        internal static string ChooseCitizen(PlayerProfile profile, string id, bool confirmPurchase,
            Func<bool> persist = null, string paint = null, string accessory = null)
        {
            var choice = PixelCitizen.Find(id);
            if (choice == null || profile?.owned == null || profile.cloudBanned ||
                (persist == null && (profile != Active || CloudProfiles.ConflictFor(profile) != null)))
                return LocalizationService.Get("citizen.unavailable");
            var saved = choice.Saved(profile);
            var next = paint == null ? saved : saved.Painted(paint);
            if (accessory != null) next = next.WithAccessory(accessory);
            if ((paint != null && paint != next.ColorKey) || (accessory != null && accessory != next.AccessoryKey))
                return LocalizationService.Get("citizen.unavailable");

            if (!next.GearAvailable(profile)) return LocalizationService.Get("citizen.case_hint");

            void EquipCitizen()
            {
                profile.pixelCitizen = choice.Id;
                if (profile.citizenGoal == choice.Id) profile.citizenGoal = null;
                if (saved == next) return;
                // Replace, rather than mutate, so CommitChange can roll back the entire choice.
                var paints = new List<string>();
                foreach (var item in PixelCitizen.All)
                {
                    var color = item.Id == choice.Id ? next : item.Saved(profile);
                    if (color.StyleKey != "original") paints.Add(item.Id + "/" + color.StyleKey);
                }
                profile.citizenPaints = paints;
            }
            if (choice.Available(profile))
            {
                if (profile.pixelCitizen == choice.Id && saved == next && profile.citizenGoal != choice.Id) return null;
                return CommitChange(profile, EquipCitizen, persist);
            }
            if (choice.CaseOnly || choice.Price <= 0 || !confirmPurchase || profile.wallet < choice.Price)
                return LocalizationService.Get("citizen.locked");
            return Purchase(profile, () =>
            {
                profile.wallet -= choice.Price;
                Record(profile, -choice.Price, "shop", choice.Title);
                profile.owned.Add(choice.Ownership);
                EquipCitizen();
            }, persist);
        }

        public static string Buy(PlayerProfile profile, ShopItem item)
        {
            var listed = item == null ? null : Item(item.Id);
            if (profile == null || listed == null || listed.Price < 0 ||
                listed.Price != item.Price || listed.Kind != item.Kind)
                return LocalizationService.Language == "en" ? "Item unavailable." : "Вещь недоступна.";
            item = listed;
            if (profile.Owns(item.Id)) return "Уже куплено.";
            if (item.Mastery) return "Эта вещь — награда за мастерство персонажа.";
            if (item.Exclusive) return "Эта вещь выпадает только из контейнеров.";
            if (profile.wallet < item.Price) return $"Нужно {item.Price} влияния, в кошельке {profile.wallet}.";
            return Purchase(profile, () =>
            {
                profile.wallet -= item.Price;
                Record(profile, -item.Price, "shop", item.Name);
                profile.owned.Add(item.Id);
                profile.Equip(item.Kind, item.Id);
            });
        }

        // ================================================================== Одежда персонажа

        /// <summary>Купить вещь персонажа и сразу надеть. Возвращает текст ошибки или null.</summary>
        public static string BuyClothing(PlayerProfile profile, CharacterItem item)
        {
            var listed = item == null || string.IsNullOrEmpty(item.id) ? null : CharacterCatalog.Item(item.id);
            if (profile == null || listed == null || listed.slot != item.slot || listed.price != item.price) return UnavailableLook;
            item = listed;
            if (profile.HasClothing(item)) return "Уже есть.";
            if (profile.wallet < item.price) return $"Нужно {item.price} влияния, в кошельке {profile.wallet}.";
            if (!CharacterCatalog.IsKnownSlot(item.slot) || (item.slot != "body" && !item.Fits(profile.Outfit.Gender)))
                return "Вещь не подходит персонажу.";
            return Purchase(profile, () =>
            {
                profile.wallet -= item.price;
                Record(profile, -item.price, "clothing", item.name);
                profile.owned.Add(item.id);
                profile.outfit = profile.Outfit.With(item.slot, item.id).Serialize();
            });
        }

        internal static string UnavailableLook => LocalizationService.Language == "en"
            ? "This item is unavailable for this character." : "Этот предмет недоступен для персонажа.";

        internal static string EquipStyle(PlayerProfile profile, ShopKind kind, string id, Func<bool> persist = null)
        {
            if (profile == null || !Enum.IsDefined(typeof(ShopKind), kind)) return UnavailableLook;
            if (!string.IsNullOrEmpty(id))
            {
                var item = Item(id);
                if (item == null || item.Kind != kind || !profile.Owns(id)) return UnavailableLook;
            }
            return CommitChange(profile, () => profile.Equip(kind, id ?? ""), persist);
        }

        public static string SetGender(PlayerProfile profile, string gender) => ChangeGender(profile, gender, null);

        internal static string ChangeGender(PlayerProfile profile, string gender, Func<bool> persist)
        {
            if (profile == null || (gender != CharacterCatalog.Male && gender != CharacterCatalog.Female))
                return UnavailableLook;
            if (profile.Outfit.Gender == gender) return null;
            var alt = Outfit.Parse(profile.outfitAlt);
            return CommitChange(profile, () =>
            {
                profile.outfitAlt = profile.Outfit.Serialize();
                profile.outfit = (alt.Gender == gender ? alt : Outfit.DefaultFor(gender)).Serialize();
            }, persist);
        }

        public static string Wear(PlayerProfile profile, string slot, string id)
        {
            if (profile == null || !CharacterCatalog.IsKnownSlot(slot) ||
                (string.IsNullOrEmpty(id) && CharacterCatalog.IsRequired(slot))) return UnavailableLook;
            if (!string.IsNullOrEmpty(id))
            {
                var item = CharacterCatalog.Item(id);
                if (item == null || item.slot != slot || !profile.HasClothing(item) ||
                    (slot != "body" && !item.Fits(profile.Outfit.Gender))) return UnavailableLook;
            }
            return CommitChange(profile, () => profile.outfit = profile.Outfit.With(slot, id ?? "").Serialize(), null);
        }

        /// <summary>Итог зачисления после партии: кому сколько ушло в кошелёк.</summary>
        public struct Credit
        {
            public string Profile;
            public int Seat;
            /// <summary>Остаток влияния с партии.</summary>
            public int Amount;
            /// <summary>Открытые за партию достижения и задание дня (их награда уже в кошельке).</summary>
            public List<Achievement> Unlocked;
            public bool DailyDone;
            public int Bonus;
            public int WalletAfter;
            public int Total => Amount + Bonus;
            public int WalletBefore => WalletAfter - Total;
            public int AchievementReward => Unlocked?.Sum(a => a.Reward) ?? 0;
            public int DailyReward => DailyDone ? Achievements.DailyReward : 0;
            public int MasteryReward => Mastery?.Sum(n => n.Influence) ?? 0;
            public int Compensation => Bonus - AchievementReward - DailyReward - MasteryReward;
            /// <summary>Узлы древа мастерства, открытые этой партией.</summary>
            public List<MasteryNode> Mastery;
            internal string DistrictUpgrade;
        }

        /// <summary>
        /// Один профиль получает прогресс только за своё место.
        /// </summary>
        public static List<Credit> CreditAfterGame(Game game, GameSetup setup, int? onlineSeat) =>
            CreditAfterGame(game, setup, onlineSeat, Guid.NewGuid().ToString("N"), out _);

        internal static List<Credit> CreditAfterGame(Game game, GameSetup setup, int? onlineSeat, string id, out bool saved)
        {
            saved = true;
            var credits = new List<Credit>();
            int recipient = RewardSeat(setup, onlineSeat);
            if (recipient < 0 || game.Result == null) return credits;
            if (Paid(Book, id)) { saved = RetryMatch(); return credits; }
            var winners = new HashSet<int>(game.Result.Winners.Select(w => w.PlayerIndex));
            for (int i = 0; i < game.Players.Count; i++)
            {
                if (i != recipient) continue;
                var profile = Active;
                var player = game.Players[i];
                int before = profile.wallet;
                profile.wallet += Math.Max(0, player.Influence);
                profile.earnedTotal += player.InfluenceEarned;
                profile.games++;
                if (winners.Contains(i)) profile.wins++;
                if (profile.achievements == null) profile.achievements = new List<string>();
                Record(profile, Math.Max(0, player.Influence), "game",
                    winners.Contains(i) ? "Остаток влияния с партии · победа" : "Остаток влияния с партии");
                var facts = GameFacts.Of(game, i);
                var outcome = Achievements.Apply(profile, facts, DateTime.Now);
                // Мастерство персонажа: счётчики и новые узлы древа (награды — сразу в профиль).
                var branch = MasteryBranch.For(facts.Character);
                int priorStages = branch?.Count(profile) ?? 0;
                var mastery = CharacterMastery.AfterGame(profile, facts);
                credits.Add(new Credit
                {
                    Profile = profile.name, WalletAfter = profile.wallet, Seat = i, Amount = Math.Max(0, player.Influence),
                    Unlocked = outcome.Unlocked, DailyDone = outcome.DailyDone, Bonus = profile.wallet - before - Math.Max(0, player.Influence), Mastery = mastery,
                    DistrictUpgrade = mastery.Count > 0 ? branch?.Upgrade(profile, priorStages) : null
                });
            }
            saved = FinishMatch(credits, id);
            return credits;
        }

        /// <summary>
        /// Конец партии «Логистического магната»: прогресс только основного игрока,
        /// счётчики партий и побед, достижения режима «Логистика». Задание дня здесь не засчитывается.
        /// </summary>
        public static List<Credit> CreditAfterMagnate(LogisticsGame game, GameSetup setup) =>
            CreditAfterMagnate(game, setup, Guid.NewGuid().ToString("N"), out _);

        internal static List<Credit> CreditAfterMagnate(LogisticsGame game, GameSetup setup, string id, out bool saved)
        {
            saved = true;
            var credits = new List<Credit>();
            int recipient = RewardSeat(setup);
            if (recipient < 0 || game == null || game.Phase != MagnatePhase.GameOver) return credits;
            if (Paid(Book, id)) { saved = RetryMatch(); return credits; }
            int best = game.Players.Max(p => p.Score);
            for (int i = 0; i < game.Players.Count; i++)
            {
                var player = game.Players[i];
                if (player.IsBot || i >= setup.players.Count || setup.players[i].isBot) continue;
                if (i != recipient) continue;
                var profile = Active;
                int left = Math.Max(0, player.Influence);
                bool won = player.Score == best;
                profile.wallet += left;
                profile.earnedTotal += left;
                profile.games++;
                if (won) profile.wins++;
                if (profile.achievements == null) profile.achievements = new List<string>();
                Record(profile, left, "game", won ? "Остаток влияния с партии магната · победа" : "Остаток влияния с партии магната");
                var outcome = Achievements.Apply(profile, GameFacts.Of(game, i), DateTime.Now);
                credits.Add(new Credit { Profile = profile.name, WalletAfter = profile.wallet, Seat = i, Amount = left, Unlocked = outcome.Unlocked, DailyDone = false, Bonus = outcome.Reward });
            }
            saved = FinishMatch(credits, id);
            return credits;
        }
    }
}
