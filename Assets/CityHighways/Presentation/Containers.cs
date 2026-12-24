using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Вещь, которая может выпасть из контейнера: пиксельный персонаж или оформление.</summary>
    public sealed class LootItem
    {
        public string Id;
        public string Name;
        internal PixelCitizen Citizen;
        internal string Gear;
        public string DisplayName => Gear != null ? LocalizationService.Get("citizen.gear." + Gear) :
            Citizen != null ? Citizen.Title : Clothing != null ? Clothing.DisplayName : Style != null ? Style.DisplayName : Name;
        /// <summary>Условная ценность для определения редкости. Возврат задаёт контейнер.</summary>
        public int Value;
        public CharacterItem Clothing;
        public ShopItem Style;

        /// <summary>Редкость: у одежды — её собственная (может быть задана в catalog.json), у оформления — по цене.</summary>
        public Rarity.Level Level => Citizen != null ? Citizen.DropValue <= 30 ? Rarity.Level.Common :
            Citizen.DropValue <= 45 ? Rarity.Level.Rare : Citizen.DropValue <= 70 ? Rarity.Level.Epic : Rarity.Level.Legendary :
            Clothing != null ? Clothing.Level : Rarity.Of(Value);
        public bool Exclusive => Gear != null || Citizen?.CaseOnly == true || Style?.Exclusive == true;

        /// <summary>Что это за вещь, коротко: «Головной убор», «Титул»…</summary>
        public string KindTitle => Gear != null ? LocalizationService.Get("profile.case.accessory") :
            Citizen != null ? LocalizationService.Get("profile.case.citizen") : Clothing != null ? CharacterCatalog.SlotTitle(Clothing.slot)
            : LocalizationService.Get(Style.Kind == ShopKind.Emblem ? "profile.case.emblem" :
                Style.Kind == ShopKind.Title ? "profile.case.title" : "profile.case.frame");
    }

    /// <summary>Вид контейнера: цена и шансы редкостей (обычный, редкий, эпический, легендарный — в сумме 100).</summary>
    public sealed class ContainerKind
    {
        public string Id;
        public string Name;
        public string Description;
        public string DisplayName => LocalizationService.GetOrFallback("container." + Id + ".name", Name);
        public string DisplayDescription => LocalizationService.GetOrFallback("container." + Id + ".description", Description);
        public int Price;
        public int DuplicateRefund;
        public int[] Odds;
        public Color Color;
    }

    /// <summary>Итог открытия: что выпало; дубликат — вещь уже была, вместо неё вернули часть ценности.</summary>
    public sealed class ContainerResult
    {
        public ContainerKind Container;
        public LootItem Item;
        public bool Duplicate;
        public int Refund;
    }

    /// <summary>
    /// Контейнеры профиля: открываются за влияние из кошелька, внутри — персонажи и оформление,
    /// в том числе вещи, которых нет в продаже. Сначала по шансам контейнера выбирается редкость, затем случайная вещь
    /// этой редкости, которой у игрока ещё нет. Если такая редкость собрана, за дубликат
    /// возвращается фиксированное количество влияния по типу контейнера. Шансы показываются у каждого контейнера.
    /// </summary>
    public static class Containers
    {
        public static readonly ContainerKind[] Kinds =
        {
            new ContainerKind
            {
                Id = "box_foreman", Name = "Ящик прораба", Price = 15, DuplicateRefund = 2, Odds = new[] { 60, 30, 9, 1 },
                Description = "Чаще всего — обычные вещи, иногда редкие.", Color = new Color(0.72f, 0.52f, 0.30f)
            },
            new ContainerKind
            {
                Id = "box_mayor", Name = "Сейф мэрии", Price = 30, DuplicateRefund = 3, Odds = new[] { 25, 45, 24, 6 },
                Description = "В основном редкие и эпические вещи.", Color = new Color(0.36f, 0.50f, 0.66f)
            },
            new ContainerKind
            {
                Id = "box_gold", Name = "Золотой контейнер", Price = 60, DuplicateRefund = 6, Odds = new[] { 0, 30, 50, 20 },
                Description = "Без обычных вещей: эпические и легендарные — чаще всего.", Color = new Color(0.95f, 0.75f, 0.25f)
            }
        };

        public static readonly string[] RarityNames = { "Обычные", "Редкие", "Эпические", "Легендарные" };

        static readonly System.Random Random = new System.Random();

        /// <summary>Всё, что может выпасть этому игроку: персонажи и оформление без наград мастерства.</summary>
        public static List<LootItem> Pool(PlayerProfile profile)
        {
            var list = new List<LootItem>();
            foreach (var citizen in PixelCitizen.All)
                if (citizen.DropValue > 0)
                    list.Add(new LootItem { Id = citizen.Ownership, Name = citizen.Title,
                        Value = citizen.DropValue, Citizen = citizen });
            foreach (string gear in PixelCitizen.CaseGear)
                list.Add(new LootItem { Id = PixelCitizen.GearId(gear), Gear = gear,
                    Name = LocalizationService.Get("citizen.gear." + gear), Value = gear == "camera" ? 30 : 20 });
            foreach (var item in Profiles.Catalog.Where(i => !i.Mastery))
                list.Add(new LootItem { Id = item.Id, Name = item.Name, Value = item.Price, Style = item });
            return list;
        }

        public static bool Owns(PlayerProfile profile, LootItem item) =>
            item.Clothing != null ? profile.HasClothing(item.Clothing) : profile.Owns(item.Id);

        internal static List<LootItem> Candidates(PlayerProfile profile, List<LootItem> pool, int tier)
        {
            var same = pool.Where(x => (int)x.Level == tier).ToList();
            var fresh = same.Where(x => !Owns(profile, x)).ToList();
            return fresh.Count > 0 ? fresh : same;
        }

        internal static int[] EffectiveOdds(List<LootItem> pool, ContainerKind kind)
        {
            var odds = new int[kind.Odds.Length];
            if (pool.Count > 0)
                for (int i = 0; i < odds.Length; i++)
                    odds[AvailableTier(pool, i)] += kind.Odds[i];
            return odds;
        }

        internal static double DropPercent(int[] odds, LootItem item, List<LootItem> candidates)
        {
            return candidates.Any(candidate => candidate.Id == item.Id)
                ? odds[(int)item.Level] / (double)candidates.Count : 0;
        }

        // A repeat is possible only when the entire rolled tier is already owned.
        internal static int DuplicatePercent(PlayerProfile profile, List<LootItem> pool, int[] weights)
        {
            int percent = 0;
            for (int i = 0; i < weights.Length; i++)
                if (weights[i] > 0 && !pool.Any(item => (int)item.Level == i && !Owns(profile, item)))
                    percent += weights[i];
            return percent;
        }

        /// <summary>Случайная вещь по шансам контейнера (для ленты рулетки — без учёта того, что уже есть).</summary>
        public static LootItem RollAny(List<LootItem> pool, ContainerKind kind, System.Random random)
        {
            var tier = RollTier(pool, kind, random);
            var items = pool.Where(i => (int)i.Level == tier).ToList();
            return items.Count > 0 ? items[random.Next(items.Count)] : pool[random.Next(pool.Count)];
        }

        static int RollTier(List<LootItem> pool, ContainerKind kind, System.Random random)
        {
            int roll = random.Next(100), tier = 0, sum = 0;
            for (int i = 0; i < kind.Odds.Length; i++)
            {
                sum += kind.Odds[i];
                if (roll < sum) { tier = i; break; }
            }
            return AvailableTier(pool, tier);
        }

        static int AvailableTier(List<LootItem> pool, int tier)
        {
            // Если такой редкости в пуле нет — ближайшая ниже, потом выше.
            for (int step = 0; step < 4; step++)
            {
                foreach (int t in new[] { tier - step, tier + step })
                    if (t >= 0 && t < 4 && pool.Any(i => (int)i.Level == t)) return t;
            }
            return tier;
        }

        /// <summary>Открыть контейнер: списать цену, выдать вещь (или вернуть часть за дубликат), сохранить. Ошибка — текст.</summary>
        public static string Open(PlayerProfile profile, ContainerKind kind, out ContainerResult result)
        {
            result = null;
            if (profile == null || kind == null || kind.Price <= 0) return InvalidDrop();
            if (profile.wallet < kind.Price) return $"Нужно {kind.Price} влияния, в кошельке {profile.wallet}.";
            var pool = Pool(profile);
            if (pool.Count == 0) return "В контейнерах пока пусто.";
            int tier = RollTier(pool, kind, Random);
            var candidates = Candidates(profile, pool, tier);
            return CommitDrop(profile, kind, candidates[Random.Next(candidates.Count)], null, out result);
        }

        static string InvalidDrop() => LocalizationService.Language == "en"
            ? "Cannot open this container. No influence was spent."
            : "Не удалось открыть контейнер. Влияние не списано.";

        internal static string CommitDrop(PlayerProfile profile, ContainerKind kind, LootItem item,
            Func<bool> persist, out ContainerResult result)
        {
            result = null;
            if (profile == null || kind == null || kind.Price <= 0 || profile.wallet < kind.Price ||
                item == null || string.IsNullOrWhiteSpace(item.Id) || item.Value < 0 ||
                profile.containersOpened == int.MaxValue) return InvalidDrop();
            var drop = new ContainerResult { Container = kind, Item = item, Duplicate = Owns(profile, item) };
            if (drop.Duplicate) drop.Refund = kind.DuplicateRefund;
            if (drop.Refund < 0 || drop.Refund > kind.Price) return InvalidDrop();
            if ((long)profile.wallet - kind.Price + drop.Refund > int.MaxValue) return InvalidDrop();
            string error = Profiles.Purchase(profile, () =>
            {
                profile.wallet -= kind.Price;
                Profiles.Record(profile, -kind.Price, "container", kind.DisplayName);
                profile.containersOpened++;
                if (!drop.Duplicate) profile.owned.Add(item.Id);
                else
                {
                    profile.wallet += drop.Refund;
                    Profiles.Record(profile, drop.Refund, "container", string.Format(LocalizationService.Get("profile.case.ledger"), item.DisplayName));
                }
            }, persist);
            result = error == null ? drop : null;
            return error;
        }

        /// <summary>Надеть выпавшую вещь.</summary>
        public static string Equip(PlayerProfile profile, LootItem item)
        {
            if (profile == null || item == null || string.IsNullOrEmpty(item.Id)) return Profiles.UnavailableLook;
            if (item.Gear != null)
            {
                if (item.Id != PixelCitizen.GearId(item.Gear) || Array.IndexOf(PixelCitizen.CaseGear, item.Gear) < 0 ||
                    !Owns(profile, item)) return Profiles.UnavailableLook;
                var selected = PixelCitizen.Selected(profile);
                return Profiles.ChooseCitizen(profile, selected.Id, false, accessory: item.Gear);
            }
            if (item.Citizen != null)
                return item.Id == item.Citizen.Ownership && Owns(profile, item)
                    ? Profiles.ChooseCitizen(profile, item.Citizen.Id, false) : Profiles.UnavailableLook;
            if (item.Clothing != null)
                return item.Clothing.id == item.Id ? Profiles.Wear(profile, item.Clothing.slot, item.Id) : Profiles.UnavailableLook;
            if (item.Style == null || item.Style.Id != item.Id) return Profiles.UnavailableLook;
            return Profiles.EquipStyle(profile, item.Style.Kind, item.Id);
        }

        public static bool IsEquipped(PlayerProfile profile, LootItem item) =>
            item.Gear != null ? PixelCitizen.Selected(profile).AccessoryKey == item.Gear :
            item.Citizen != null ? PixelCitizen.Selected(profile).Id == item.Citizen.Id :
            item.Clothing != null ? profile.Outfit.Get(item.Clothing.slot) == item.Id : profile.Equipped(item.Style.Kind) == item.Id;
    }
}
