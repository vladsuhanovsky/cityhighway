using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // One stable ID and one pixel design across the profile, menu street and city.
    internal sealed class PixelCitizen
    {
        // Saved by key, independent of gallery order. Original colours remain the default.
        internal static readonly (string key, int coat, int trim)[] Colors =
        {
            ("original", 0, 0), ("lagoon", 0x057F92, 0x97FBDA),
            ("sunset", 0xC94836, 0xFFCB51), ("plum", 0x6544A5, 0xFFA8DA),
            ("forest", 0x256146, 0xB6EE74), ("ice", 0xDCEBFA, 0x4689D1),
            ("midnight", 0x242F59, 0x5FFAD7), ("amber", 0xFFAD29, 0x862F52)
        };
        internal readonly string Id;
        internal static readonly string[] Accessories = { "none", "scarf", "lantern", "case", "flag", "phones", "camera", "satchel", "hood", "beanie", "leaf" };
        internal static readonly string[] CaseGear = { "camera", "satchel" };
        internal static string GearId(string key) => "gear/" + key;
        internal bool GearAvailable(PlayerProfile profile) =>
            Array.IndexOf(CaseGear, AccessoryKey) < 0 || profile?.owned?.Contains(GearId(AccessoryKey)) == true;
        internal readonly string ColorKey, AccessoryKey;
        PixelCitizen[] _accessories;
        // Keep the original token for looks created before accessories.
        internal string StyleKey => AccessoryKey == "none" ? ColorKey : ColorKey + "+" + AccessoryKey;
        internal string AccessoryTitle => LocalizationService.Get("citizen.gear." + AccessoryKey);
        PixelCitizen[] _variants;
        internal Color Coat => new Color32((byte)(_coat >> 16), (byte)(_coat >> 8), (byte)_coat, 255);
        internal Color Trim => new Color32((byte)(_trim >> 16), (byte)(_trim >> 8), (byte)_trim, 255);
        internal readonly int Level, Price;
        readonly int _caseValue;
        internal bool CaseOnly => _caseValue > 0;
        internal int DropValue => CaseOnly ? _caseValue : Price;
        readonly int _skin, _hair, _coat, _trim;
        internal string Title => LocalizationService.Get("citizen.name." + Id);
        internal string Ownership => "citizen/" + Id;
        PixelCitizen(string id, int skin, int hair, int coat, int trim, int level = 1, int price = 0, string colorKey = "original", string accessory = "none", int caseValue = 0)
        {
            Id = id; Level = level; Price = price; _caseValue = caseValue; ColorKey = colorKey; AccessoryKey = accessory;
            _skin = skin; _hair = hair; _coat = coat; _trim = trim;
        }

        internal static readonly PixelCitizen[] All =
        {
            new PixelCitizen("builder", 0xAD6748, 0x382334, 0xF77926, 0xFFE168),
            new PixelCitizen("courier", 0xF7B783, 0x713C32, 0x17AFAA, 0xFFCE49),
            new PixelCitizen("student", 0xF9BF93, 0x3B2742, 0x7763DC, 0xFF90AF),
            new PixelCitizen("gardener", 0x874631, 0x291F2F, 0x539259, 0xFFDA76),
            new PixelCitizen("driver", 0xF9BB8F, 0x69332F, 0x3F82CA, 0xF6DB85, level: 2),
            new PixelCitizen("surveyor", 0xC77F52, 0x28213C, 0xE2B53A, 0xEDFAFA, level: 3),
            new PixelCitizen("cyclist", 0xE6A073, 0x4A2A2D, 0x2074BC, 0xADFF50, level: 4),
            new PixelCitizen("engineer", 0xF9BB8F, 0xB44C28, 0x348C9D, 0xEAF6FF, level: 5),
            new PixelCitizen("photographer", 0x905330, 0x231F33, 0x964B43, 0xFFE599, level: 6),
            new PixelCitizen("pilot", 0x945037, 0x231A32, 0x34507E, 0xFFD567, level: 7),
            new PixelCitizen("captain", 0xFFD19E, 0xB1AF9A, 0x264878, 0xFFCE55, level: 8),
            new PixelCitizen("architect", 0xDB9263, 0xF1E3D8, 0x8B3F69, 0xFFBD4F, level: 9),
            new PixelCitizen("conductor", 0xB66D48, 0x4C2921, 0x235D64, 0xFBD978, level: 10),
            new PixelCitizen("mayor", 0xEFA976, 0x574462, 0x2F425D, 0xE34557, level: 12),
            new PixelCitizen("skater", 0xBD7547, 0x332744, 0xD84972, 0x75F2C2, price: 25),
            new PixelCitizen("musician", 0x864F38, 0x282133, 0x8744AF, 0xFF92B6, price: 30),
            new PixelCitizen("chef", 0x925438, 0x2C1B30, 0xF1E8D4, 0xF04D44, price: 35),
            new PixelCitizen("beekeeper", 0xEAB48A, 0xA45424, 0xE7AC23, 0xFFF0C3, price: 40),
            new PixelCitizen("medic", 0xFAC195, 0xCD613A, 0xE4FBFB, 0xE4394D, price: 45),
            new PixelCitizen("fire", 0xCE885B, 0x462B32, 0xCB3B31, 0xFFDA43, price: 55),
            new PixelCitizen("diver", 0xBD704D, 0x23293A, 0x168D9E, 0xFCA742, price: 60),
            new PixelCitizen("ranger", 0xE2A06F, 0x523534, 0x37705B, 0xDBAD64, price: 70),
            new PixelCitizen("robot", 0x92CEDE, 0x3C5A78, 0x5D79AC, 0x61FCE6, price: 90),
            new PixelCitizen("astronaut", 0xCC8558, 0x372533, 0xDCE2ED, 0xE55642, price: 100),
            new PixelCitizen("mechanic", 0xAE6943, 0x321D2C, 0x36538E, 0xFFC95D, caseValue: 28),
            new PixelCitizen("dispatcher", 0xF5B882, 0x512A33, 0x126373, 0x73F4CA, caseValue: 65),
            new PixelCitizen("painter", 0x804632, 0x321F33, 0xD04865, 0xFFCE55, caseValue: 38),
            new PixelCitizen("botanist", 0xFFBF89, 0xB34F32, 0x3B875A, 0xFFE09B, caseValue: 50),
            new PixelCitizen("astronomer", 0xCA7853, 0x241C39, 0x533089, 0xFFE878, caseValue: 80)
        };

        internal static readonly string[] CityTeam = { "mechanic", "dispatcher", "painter", "botanist", "astronomer" };
        internal static readonly (string key, string paint, string gear)[] Looks =
        {
            ("night", "midnight", "lantern"), ("festival", "amber", "flag"),
            ("winter", "ice", "scarf"), ("office", "plum", "case"), ("park", "forest", "none"),
            ("radio", "lagoon", "phones"), ("reporter", "sunset", "camera"),
            ("explorer", "forest", "satchel"),
            ("rain", "amber", "hood"), ("snow", "plum", "beanie"), ("autumn", "lagoon", "leaf"),
            ("workshop", "amber", "satchel"), ("control", "midnight", "phones"),
            ("pleinair", "plum", "camera"), ("greenhouse", "forest", "hood"), ("stargazer", "ice", "lantern")
        };

        internal PixelCitizen SeasonalLook(string key)
        {
            for (int i = 0; i < Looks.Length; i++)
                if (Looks[i].key == key) return TryLook(i);
            return this;
        }

        internal PixelCitizen TryLook(int index) =>
            index < 0 || index >= Looks.Length ? this :
            Painted(Looks[index].paint).WithAccessory(Looks[index].gear);

        // Stable per seat, independent of the local player's cosmetics, progress and locale.
        static readonly string[] BotCitizens = { "driver", "engineer", "pilot", "courier", "ranger", "captain" };
        internal static PixelCitizen BotPortrait(int seat) =>
            PixelCitizen.Find(BotCitizens[Math.Max(0, seat) % BotCitizens.Length]);

        internal static PixelCitizen Find(string id)
        {
            foreach (var citizen in All) if (citizen.Id == id) return citizen;
            return null;
        }
        internal PixelCitizen Painted(string key) => PaletteBase(key).WithAccessory(AccessoryKey);

        internal PixelCitizen WithAccessory(string key)
        {
            var basis = PaletteBase(ColorKey);
            int i = Array.IndexOf(Accessories, key);
            if (i <= 0) return basis;
            if (basis._accessories == null) basis._accessories = new PixelCitizen[Accessories.Length];
            return basis._accessories[i] ?? (basis._accessories[i] =
                new PixelCitizen(Id, _skin, _hair, _coat, _trim, Level, Price, ColorKey, key, _caseValue));
        }

        internal string NetworkLook => "pixel:" + Id + ":" + StyleKey;

        internal static PixelCitizen FromNetwork(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 96 || !token.StartsWith("pixel:", StringComparison.Ordinal)) return null;
            int separator = token.IndexOf(':', 6);
            return separator < 7 ? null : Find(token.Substring(6, separator - 6))?.FromStyle(token.Substring(separator + 1));
        }

        PixelCitizen FromStyle(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            int separator = token.IndexOf('+');
            string color = separator < 0 ? token : token.Substring(0, separator);
            string gear = separator < 0 ? "none" : token.Substring(separator + 1);
            var result = PaletteBase(color).WithAccessory(gear);
            return result.StyleKey == token ? result : null;
        }

        PixelCitizen PaletteBase(string key)
        {
            var original = Find(Id);
            if (string.IsNullOrEmpty(key) || key == "original") return original;
            for (int i = 1; i < Colors.Length; i++)
            {
                var paint = Colors[i];
                if (paint.key != key) continue;
                if (original._variants == null) original._variants = new PixelCitizen[Colors.Length];
                return original._variants[i] ?? (original._variants[i] =
                    new PixelCitizen(Id, _skin, _hair, paint.coat, paint.trim, Level, Price, key, caseValue: _caseValue));
            }
            return original;
        }

        internal PixelCitizen Saved(PlayerProfile profile)
        {
            if (profile?.citizenPaints != null)
            {
                string prefix = Id + "/";
                foreach (string value in profile.citizenPaints)
                    if (value != null && value.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        var saved = FromStyle(value.Substring(prefix.Length)) ?? Find(Id);
                        return saved.GearAvailable(profile) ? saved : saved.WithAccessory("none");
                    }
            }
            return Find(Id);
        }

        internal const int PresetCount = 3;

        internal static PixelCitizen Preset(PlayerProfile profile, int slot)
        {
            var slots = profile?.citizenPresets;
            if (slots == null || slot < 0 || slot >= PresetCount || slot >= slots.Count) return null;
            string token = slots[slot];
            if (string.IsNullOrEmpty(token)) return null;
            int slash = token.IndexOf('/');
            if (slash < 1 || slash == token.Length - 1) return null;
            var item = Find(token.Substring(0, slash));
            if (item == null || !item.Available(profile)) return null;
            var saved = item.FromStyle(token.Substring(slash + 1));
            return saved != null && saved.GearAvailable(profile) ? saved : null;
        }

        internal string OutfitLabel => Title + " · " + LocalizationService.Get("citizen.color." + ColorKey)
            + (AccessoryKey == "none" ? "" : " · " + AccessoryTitle);

        internal static PixelCitizen Goal(PlayerProfile profile) => Find(profile?.citizenGoal);

        internal int GoalCost => CaseOnly ? 1 : Price > 0 ? Price : ProfileLevel.StartXp(Level);

        internal int GoalProgress(PlayerProfile profile)
        {
            if (profile == null) return 0;
            if (Available(profile)) return GoalCost;
            if (CaseOnly) return 0;
            return Math.Min(GoalCost, Math.Max(0, Price > 0 ? profile.wallet : ProfileLevel.Xp(profile)));
        }

        internal bool GoalReady(PlayerProfile profile) => profile != null && GoalProgress(profile) == GoalCost;

        internal string GoalLabel(PlayerProfile profile)
        {
            if (Available(profile)) return string.Format(LocalizationService.Get("citizen.goal_open"), Title);
            if (CaseOnly) return string.Format(LocalizationService.Get("citizen.goal_case"), Title);
            if (GoalReady(profile)) return string.Format(LocalizationService.Get("citizen.goal_afford"), Title, Price);
            return string.Format(LocalizationService.Get(Price > 0 ? "citizen.goal_balance" : "citizen.goal_xp"),
                Title, GoalProgress(profile), GoalCost);
        }

        internal bool Favorite(PlayerProfile p) => p?.favoriteCitizens?.Contains(Id) == true;

        internal int RemainingXp(PlayerProfile p) =>
            Math.Max(0, ProfileLevel.StartXp(Level) - ProfileLevel.Xp(p));

        internal static System.Collections.Generic.IEnumerable<PixelCitizen> QuickChoices(PlayerProfile p)
        {
            // Stable order within each group, including for old saves and repeated IDs.
            for (int group = 0; group < 2; group++)
                foreach (var item in All)
                    if (item.Favorite(p) == (group == 0) && item.Available(p)) yield return item.Saved(p);
        }

        internal static int Rank(PlayerProfile p) => ProfileLevel.Of(ProfileLevel.Xp(p), out _, out _);
        internal bool Available(PlayerProfile p) => p != null && (CaseOnly || Price > 0
            ? p.owned?.Contains(Ownership) == true : Rank(p) >= Level);
        internal static PixelCitizen Selected(PlayerProfile p)
        {
            var choice = Find(p?.pixelCitizen);
            return (choice != null && choice.Available(p) ? choice : All[0]).Saved(p);
        }

        // Greetings are a profile preference. They never change the purchased look
        // or the indices of the city's eight walking frames.
        internal static readonly string[] Greetings = { "wave", "bow", "cheer", "salute", "heart", "off" };
        internal const float GreetingDuration = 1.2f;
        const int Poses = 3;
        static readonly int[] Wave = { 0, 1, 2, 3, 2, 3, 2, 3, 2, 1, 0, 0 };
        static readonly int[] Bow = { 0, 1, 2, 3, 3, 3, 3, 2, 2, 1, 0, 0 };
        static readonly int[] Cheer = { 0, 1, 2, 3, 3, 2, 1, 2, 3, 2, 1, 0 };
        static readonly int[] Salute = { 0, 1, 2, 3, 3, 3, 3, 3, 2, 1, 0, 0 };
        static readonly int[] Heart = { 0, 1, 1, 2, 2, 3, 3, 3, 2, 1, 0, 0 };
        static readonly int[][] Timelines = { Wave, Bow, Cheer, Salute, Heart };
        internal static int GreetingPoseCount => Timelines.Length * Poses;
        Color32[][] _greetingPixels;

        internal static string Greeting(PlayerProfile profile)
        {
            string key = profile?.citizenGreeting;
            return Array.IndexOf(Greetings, key) >= 0 ? key : "wave";
        }

        // -1 is the usual standing frame. More negative values are reserved for poses.
        internal static int GreetingFrame(string key, float elapsed, bool reduced)
        {
            if (reduced || !(elapsed >= 0 && elapsed < GreetingDuration)) return -1;
            int group = Array.IndexOf(Greetings, key);
            if (group < 0 || group >= Timelines.Length) return -1;
            int tick = Math.Min(11, (int)(elapsed * 10));
            int pose = Timelines[group][tick];
            return pose == 0 ? -1 : -1 - group * Poses - pose;
        }

        internal Color32[] PortraitPixels(int frame)
        {
            if (frame >= -1) return Pixels(frame);
            if (frame < -1 - GreetingPoseCount) return Pixels(-1);
            int index = -2 - frame;
            if (_greetingPixels == null) _greetingPixels = new Color32[GreetingPoseCount][];
            return _greetingPixels[index] ?? (_greetingPixels[index] =
                Bake(Frames, Greetings[index / Poses], 1 + index % Poses));
        }

        internal const int Width = 16, Height = 24, Frames = 8;
        readonly Color32[][] _pixels = new Color32[Frames + 1][];
        internal static int Step(float seconds) => Mathf.FloorToInt(Mathf.Repeat(seconds * 10, Frames));
        internal Color32[] Pixels(int step)
        {
            int frame = step < 0 ? Frames : step % Frames;
            return _pixels[frame] ?? (_pixels[frame] = Bake(frame));
        }

        // Coordinates start at the top left. The walk alternates planted feet and lifted heels.
        Color32[] Bake(int frame, string greeting = null, int pose = 0)
        {
            const int ink = 0x172037, white = 0xFFFAE9, denim = 0x37476B;
            var pixels = new Color32[Width * Height];
            void Box(int x, int y, int w, int h, int color)
            {
                var rgb = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
                for (int j = y; j < y + h; j++)
                    for (int i = x; i < x + w; i++) pixels[(Height - 1 - j) * Width + i] = rgb;
            }
            bool front = frame == Frames;
            int[] swing = { 0, 1, 2, 1, 0, -1, -2, -1, 0 };
            int stride = swing[frame], bounce = !front && stride == 0 ? 1 : 0;
            for (int side = -1; side <= 1; side += 2)
            {
                int x = (side < 0 ? 5 : 8) + side * stride;
                int lift = !front && (side < 0 ? frame < 4 : frame >= 4) && Math.Abs(stride) < 2 ? 1 : 0;
                Box(x, 17, 3, 6 - lift, ink);
                Box(x + 1, 18, 2, 4 - lift, denim);
                Box(x, 22 - lift, 4, 2, ink);
                Box(x + 1, 22 - lift, 3, 1, Id == "skater" ? _trim : _hair);
            }
            int dip = greeting == "bow" ? pose : 0;
            void R(int x, int y, int w, int h, int color) =>
                Box(x, y - bounce + (y < 11 ? dip : 0), w, h, color);
            R(4, 11, 8, 8, ink);
            R(5, 11, 6, 6, _coat);
            R(5, 11, 6, 1, _trim);
            R(7, 12, 1, 5, ink);
            R(8, 17, 2, 1, _trim);
            for (int side = -1; side <= 1; side += 2)
            {
                bool freeHand = side > 0 ? AccessoryKey != "lantern" :
                    AccessoryKey != "flag" && AccessoryKey != "case";
                bool waveHand = side == (AccessoryKey == "lantern" ? -1 : 1);
                if (freeHand && waveHand && (greeting == "salute" || greeting == "heart"))
                    continue; // Draw in front of headwear after the accessory pass.
                if (freeHand && (greeting == "cheer" || greeting == "wave" && waveHand))
                {
                    // Mirror the arm around the shoulder, keeping props in the other hand.
                    void Arm(int x, int y, int w, int h, int color) =>
                        R(side > 0 ? x : Width - x - w, y, w, h, color);
                    Arm(11, 12, 4, 3, ink);
                    Arm(11, 13, 3, 1, _coat);
                    int wrist = pose == 1 ? 12 : greeting == "wave" && pose == 2 ? 9 : 7;
                    int palm = pose == 3 ? 12 : 13;
                    Arm(13, wrist, 3, 14 - wrist, ink);
                    Arm(14, wrist + 1, 1, 12 - wrist, _coat);
                    Arm(palm, wrist - 1, 3, 3, ink);
                    Arm(palm + 1, wrist - 1, 2, 2, _skin);
                    continue;
                }
                int x = (side < 0 ? 2 : 11) - side * stride;
                R(x, 12, 3, 6, ink);
                R(x + 1, 12, 1, 4, _coat);
                R(x + 1, 16, 1, 1, _skin);
            }
            if (Id == "builder" || Id == "fire" || Id == "surveyor")
            {
                R(5, 15, 6, 1, _trim); R(6, 12, 1, 3, white); R(9, 12, 1, 3, white);
            }
            if (Id == "student" || Id == "courier")
            {
                R(1, 12, 3, 6, ink); R(1, 13, 2, 4, _trim);
                R(2, 14, 1, 1, white); R(6, 12, 4, 1, _trim);
            }
            if (Id == "mayor" || Id == "pilot") { R(7, 12, 3, 1, white); R(8, 12, 1, 4, _trim); }
            if (Id == "medic") { R(8, 13, 3, 1, _trim); R(9, 12, 1, 3, _trim); }
            if (Id == "robot") { R(6, 13, 4, 3, ink); R(7, 14, 2, 1, _trim); }

            R(3, 4, 10, 6, ink); R(4, 3, 8, 8, ink);
            R(4, 4, 8, 6, _skin); R(4, 4, 8, 2, _hair);
            R(4, 6, front ? 1 : 3, 2, _hair);
            R(4, 8, 1, 1, _skin);
            if (front) R(6, 7, 1, 2, ink);
            R(10, 7, 1, 2, ink);
            R(front ? 7 : 9, 9, 2, 1, 0x773D3F);
            if (Id == "engineer" || Id == "student" || Id == "medic")
            {
                R(3, 6, 2, 6, _hair); R(2, 9, 2, 4, _hair);
            }
            if (Id == "architect" || Id == "surveyor")
            {
                R(5, 7, 8, 1, ink); R(6, 7, 1, 1, white); R(10, 7, 1, 1, white);
                R(6, 9, 5, 1, _hair);
            }
            switch (Id)
            {
                case "mechanic":
                    // Oil-stained overalls and a pair of goggles above the brim.
                    R(4, 2, 8, 4, _coat); R(3, 5, 11, 1, _trim);
                    R(4, 2, 8, 3, ink); R(5, 3, 2, 1, 0x63DFF5); R(9, 3, 2, 1, 0x63DFF5);
                    R(5, 12, 1, 4, _trim); R(10, 12, 1, 4, _trim);
                    R(6, 14, 4, 3, ink); R(7, 14, 2, 1, white); break;
                case "dispatcher":
                    R(5, 2, 6, 2, _hair); R(4, 3, 8, 1, _trim);
                    R(3, 4, 1, 4, ink); R(12, 4, 1, 4, ink);
                    R(2, 6, 3, 3, ink); R(3, 6, 1, 2, _trim);
                    R(11, 6, 3, 3, ink); R(12, 6, 1, 2, _trim);
                    R(10, 9, 3, 1, ink); R(9, 9, 1, 1, _trim);
                    R(6, 12, 4, 1, white); R(7, 13, 2, 3, _trim); break;
                case "painter":
                    R(7, 1, 2, 1, ink); R(3, 2, 8, 3, _coat);
                    R(2, 3, 3, 2, _coat); R(4, 5, 8, 1, ink); R(3, 3, 2, 1, _trim);
                    R(6, 13, 4, 4, white); R(6, 14, 2, 1, 0xFF6D24);
                    R(8, 15, 2, 2, 0x05AFC3); R(9, 13, 1, 1, _coat); break;
                case "botanist":
                    R(4, 2, 8, 3, 0xE89547); R(4, 4, 8, 1, _coat);
                    R(1, 5, 14, 1, _trim); R(10, 2, 3, 3, white);
                    R(11, 3, 1, 1, 0xEF6D28); R(3, 7, 2, 5, _hair);
                    R(7, 13, 1, 4, 0x274D30); R(5, 13, 2, 2, 0xA6DF44);
                    R(8, 12, 2, 2, 0xA6DF44); R(6, 16, 3, 1, _trim); break;
                case "astronomer":
                    R(4, 3, 8, 2, _coat); R(5, 2, 6, 1, _coat); R(7, 1, 2, 1, _trim);
                    R(3, 5, 10, 1, _trim); R(4, 6, 8, 3, ink);
                    R(5, 7, 2, 1, 0xB9B8FF); R(9, 7, 2, 1, 0xB9B8FF);
                    R(5, 14, 6, 1, _trim); R(7, 12, 2, 5, _trim);
                    R(7, 14, 2, 1, white); break;
                case "cyclist":
                    R(3, 3, 10, 3, _coat); R(5, 2, 6, 2, _coat);
                    R(5, 3, 2, 1, ink); R(9, 3, 2, 1, ink);
                    R(3, 5, 11, 1, _trim); R(4, 6, 1, 4, ink);
                    R(1, 12, 4, 6, ink); R(1, 13, 3, 4, _trim);
                    R(5, 14, 6, 1, _trim); break;
                case "photographer":
                    R(3, 3, 10, 2, _coat); R(5, 2, 7, 2, _coat);
                    R(3, 5, 9, 1, ink); R(3, 6, 2, 5, _hair);
                    R(5, 11, 1, 3, _trim); R(10, 11, 1, 3, _trim);
                    R(5, 13, 7, 4, ink); R(6, 13, 1, 1, white);
                    R(8, 14, 3, 2, 0x407595); R(9, 14, 1, 1, white); break;
                case "captain":
                    R(3, 2, 10, 3, white); R(5, 1, 6, 1, white);
                    R(3, 5, 11, 1, ink); R(7, 3, 2, 2, _trim);
                    R(4, 9, 2, 2, _hair); R(10, 9, 2, 2, _hair);
                    R(5, 10, 6, 2, _hair); R(6, 12, 4, 1, white);
                    for (int y = 13; y < 17; y += 2)
                    { R(6, y, 1, 1, _trim); R(9, y, 1, 1, _trim); }
                    break;
                case "conductor":
                    R(3, 3, 10, 3, _coat); R(4, 2, 8, 1, ink);
                    R(3, 4, 10, 1, _trim); R(7, 3, 2, 2, white);
                    R(4, 5, 10, 1, ink); R(3, 6, 2, 6, _hair);
                    R(6, 11, 4, 2, white); R(7, 12, 2, 3, _trim);
                    R(9, 14, 2, 1, white); break;
                case "musician":
                    R(3, 3, 10, 3, _hair); R(5, 2, 6, 2, _hair);
                    R(4, 2, 8, 1, _trim); R(3, 3, 1, 4, _trim);
                    R(12, 3, 1, 4, _trim); R(2, 6, 3, 4, ink);
                    R(2, 7, 2, 2, _trim); R(12, 6, 2, 4, _trim);
                    R(8, 12, 1, 4, white); R(8, 12, 2, 1, white);
                    R(6, 15, 3, 2, white); break;
                case "beekeeper":
                    R(3, 3, 10, 2, _trim); R(5, 2, 6, 1, _trim);
                    R(1, 5, 14, 1, _coat); R(2, 6, 2, 6, _trim);
                    R(12, 6, 2, 6, _trim); R(3, 11, 10, 1, white);
                    for (int x = 5; x < 12; x += 2) R(x, 8, 1, 1, white);
                    R(5, 13, 6, 1, ink); R(5, 15, 6, 1, ink); break;
                case "diver":
                    R(4, 3, 8, 3, _coat); R(5, 2, 6, 1, _coat);
                    R(4, 6, 9, 3, ink); R(5, 7, 7, 1, 0x80DFED);
                    R(6, 7, 1, 1, white); R(8, 7, 1, 1, ink);
                    R(2, 2, 1, 8, _trim); R(1, 2, 3, 1, ink);
                    R(2, 9, 7, 1, _trim); R(7, 9, 3, 2, ink);
                    R(1, 12, 2, 6, _trim); R(5, 15, 6, 1, ink); break;
                case "astronaut":
                    R(4, 2, 8, 10, white); R(2, 4, 12, 6, white);
                    R(4, 4, 9, 6, ink); R(5, 5, 7, 4, 0x345487);
                    R(6, 5, 4, 1, 0x85DBFF); R(5, 6, 2, 1, white);
                    R(2, 6, 2, 3, _trim); R(7, 10, 3, 1, ink);
                    R(1, 12, 2, 5, white); R(6, 13, 5, 3, ink);
                    R(7, 14, 1, 1, _trim); R(9, 14, 1, 1, white); break;
                case "robot":
                    R(7, 2, 1, 3, ink); R(6, 1, 3, 2, _trim);
                    R(4, 6, 9, 4, ink); R(6, 7, 2, 2, _trim); R(10, 7, 2, 2, _trim);
                    R(2, 6, 2, 3, _coat); break;
                case "chef":
                    R(3, 2, 10, 3, white); R(5, 1, 6, 4, white); R(4, 5, 8, 1, _coat); break;
                case "driver": case "pilot": case "courier":
                    R(4, 3, 8, 2, _coat); R(3, 5, 11, 1, ink); R(8, 3, 2, 2, _trim); break;
                case "gardener": case "ranger":
                    R(4, 3, 8, 2, _trim); R(3, 4, 10, 1, _hair); R(1, 5, 14, 1, _trim); break;
                case "builder": case "engineer": case "fire":
                    R(4, 3, 8, 3, _trim); R(6, 2, 4, 2, _trim); R(2, 5, 12, 1, _trim);
                    R(7, 2, 1, 3, white); R(3, 6, 10, 1, ink); break;
                case "skater": case "student":
                    R(4, 3, 8, 2, _coat); R(3, 5, 10, 1, _trim); R(7, 1, 3, 2, _trim); break;
                default:
                    R(5, 3, 6, 2, _hair); R(6, 2, 4, 1, _hair);
                    if (Id == "medic") { R(5, 4, 7, 2, white); R(8, 4, 1, 2, _trim); }
                    break;
            }
            // The hand follows the arm swing. Upright props are clipped to the sprite grid
            // by construction so all frames can share the existing city atlas.
            int headDip = dip;
            dip = 0;
            int hand = 12 - stride;
            switch (AccessoryKey)
            {
                case "hood":
                    R(4, 1 + headDip, 8, 2, ink);
                    R(3, 2 + headDip, 10, 3, 0xFFD049);
                    R(2, 4 + headDip, 3, 7, 0xE98B22);
                    R(11, 4 + headDip, 3, 7, 0xE98B22);
                    R(4, 4 + headDip, 8, 1, 0xFFF3AE);
                    R(3, 11, 10, 2, 0xFFD049);
                    R(5, 13, 1, 3, white); R(10, 13, 1, 3, white);
                    break;
                case "beanie":
                    R(6, 1 + headDip, 4, 2, white);
                    R(4, 2 + headDip, 8, 4, 0xA72D53);
                    R(3, 4 + headDip, 10, 2, 0xFF5779);
                    for (int x = 4; x < 13; x += 2) R(x, 4 + headDip, 1, 1, white);
                    R(3, 11, 10, 2, 0x72D5E2);
                    R(9, 13, 2, 3, 0x3897BA); R(9, 15, 2, 1, white);
                    break;
                case "leaf":
                    R(3, 11, 10, 2, 0x8B3524);
                    R(5, 12, 6, 3, 0xE65322);
                    R(6, 11, 4, 5, 0xFF8C23);
                    R(7, 11, 2, 6, 0xFFE763);
                    R(5, 13, 1, 1, 0xFFE763); R(10, 13, 1, 1, 0xFFE763);
                    break;
                case "phones":
                    // Follow the head through a bow and leave both hands free.
                    R(4, 2 + headDip, 8, 2, ink);
                    R(5, 2 + headDip, 6, 1, 0x62F1D1);
                    for (int ear = 2; ear <= 11; ear += 9)
                    {
                        R(ear + 1, 3 + headDip, 1, 4, ink);
                        R(ear, 6 + headDip, 3, 4, ink);
                        R(ear + 1, 6 + headDip, 1, 3, 0x62F1D1);
                        R(ear + 1, 7 + headDip, 1, 1, white);
                    }
                    break;
                case "camera":
                    R(5, 11, 1, 3, ink); R(10, 11, 1, 3, ink);
                    R(4, 13, 8, 5, ink); R(5, 13, 6, 1, 0x99ADC4);
                    R(6, 14, 4, 3, 0x409FB4); R(7, 14, 2, 2, ink);
                    R(7, 14, 1, 1, white); R(10, 12, 1, 1, 0xFF6556);
                    break;
                case "satchel":
                    for (int k = 0; k < 5; k++)
                        R(10 - k, 11 + k, 2, 1, 0x733B29);
                    R(3, 14, 6, 5, ink); R(4, 15, 4, 3, 0xAB512E);
                    R(3, 15, 6, 1, 0xF5A84D); R(5, 16, 2, 1, 0xFFDC76);
                    break;
                case "scarf":
                    R(3, 11, 10, 2, ink);
                    R(4, 11, 8, 1, 0xF44855);
                    R(5, 12, 3, 2, 0xAE2542);
                    int flutter = !front && stride < 0 ? 1 : 0;
                    R(1, 12 - flutter, 5, 2, 0xF44855);
                    R(2, 12 - flutter, 1, 2, white);
                    R(0, 13 - flutter, 2, 1, 0xAE2542);
                    break;
                case "lantern":
                    R(hand - 1, 14, 3, 4, ink);
                    R(hand, 15, 1, 2, _skin);
                    R(hand - 2, 17, 4, 5, ink);
                    R(hand - 1, 18, 2, 3, 0xFF9A2A);
                    R(hand - 1, 18, 2, 2, 0xFFF286);
                    R(hand, 18, 1, 1, white);
                    break;
                case "case":
                    int left = 1 + stride / 2;
                    R(left + 1, 15, 4, 3, ink);
                    R(left + 2, 16, 2, 1, _skin);
                    R(left, 17, 6, 5, ink);
                    R(left + 1, 18, 4, 3, 0xAC532A);
                    R(left, 18, 6, 1, 0xDF9250);
                    R(left + 2, 19, 2, 1, 0xFFDE74);
                    break;
                case "flag":
                    int pole = 1 + stride / 2;
                    R(pole, 3, 1, 15, ink);
                    R(pole, 3, 1, 10, white);
                    R(pole, 2, 1, 1, 0xFFDE74);
                    R(pole + 1, 3, 3, 4, 0x00AB93);
                    R(pole + 1, 4, 2, 1, white);
                    R(pole + 3, stride > 0 ? 3 : 4, 1, 2, 0xFFCD4A);
                    R(pole, 15, 2, 2, _skin);
                    break;
            }
            if (greeting == "salute" || greeting == "heart")
            {
                // Leave the lantern, suitcase and flag in their original hands.
                bool mirror = AccessoryKey == "lantern";
                void Hand(int x, int y, int w, int h, int color) =>
                    R(mirror ? Width - x - w : x, y, w, h, color);
                Hand(11, 12, 4, 3, ink);
                Hand(11, 13, 3, 1, _coat);
                if (greeting == "salute")
                {
                    int wrist = pose == 1 ? 11 : pose == 2 ? 8 : 6;
                    Hand(13, wrist, 3, 14 - wrist, ink);
                    Hand(14, wrist + 1, 1, 12 - wrist, _coat);
                    Hand(11, wrist - 1, 4, 3, ink);
                    Hand(11, wrist, 4, 1, _skin);
                    Hand(13, wrist - 1, 2, 1, _skin);
                }
                else
                {
                    Hand(12, 10, 4, 3, ink);
                    Hand(13, 10, 2, 2, _skin);
                    int y = 8 - pose * 2;
                    Hand(10, y, 2, 1, 0xFF597D);
                    Hand(13, y, 2, 1, 0xFF597D);
                    Hand(10, y + 1, 5, 1, 0xFC3562);
                    Hand(11, y + 2, 3, 1, 0xE72250);
                    Hand(12, y + 3, 1, 1, 0xBD1648);
                    Hand(11, y, 1, 1, 0xFFE0DE);
                }
            }
            if (greeting == "cheer" && pose > 1)
            {
                int y = pose == 3 ? 1 : 3;
                R(13, y, 3, 1, 0xFFE277);
                R(14, y - 1, 1, 3, 0xFFE277);
                R(14, y, 1, 1, white);
                if (AccessoryKey != "flag") R(1, y + 1, 2, 1, _trim);
            }
            return pixels;
        }

        internal void Draw(ColorMesh mesh, float center, float top, float unit, int frame, bool flip = false, int rows = Height)
        {
            var pixels = PortraitPixels(frame);
            for (int y = 0; y < rows; y++)
            {
                int start = (Height - 1 - y) * Width;
                for (int x = 0; x < Width;)
                {
                    Color32 c = pixels[start + x];
                    int end = x + 1;
                    while (end < Width)
                    {
                        Color32 next = pixels[start + end];
                        if (next.r != c.r || next.g != c.g || next.b != c.b || next.a != c.a) break;
                        end++;
                    }
                    if (c.a > 0) mesh.Rect(new Rect(center + ((flip ? Width - end : x) - Width / 2) * unit,
                        top + y * unit, (end - x) * unit, unit), c);
                    x = end;
                }
            }
        }
    }

    internal sealed class CitizenPortrait : VisualElement
    {
        readonly ColorMesh _mesh = new ColorMesh();
        readonly bool _head;
        PixelCitizen _look;
        int _frame = -1;
        float _lift;
        internal CitizenPortrait(float width, bool head = false)
        {
            _head = head;
            style.width = width;
            style.height = head ? width : width * 1.5f;
            style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
        }

        internal void Set(PixelCitizen look)
        {
            if (_look == look) return;
            _look = look;
            MarkDirtyRepaint();
        }

        internal void SetHatLift(float value) { _lift = value; MarkDirtyRepaint(); }
        internal bool FaceLeft;
        internal bool Standing;
        internal void Walk(float time) =>
            ShowFrame(Standing || Ui.ReducedMotion ? -1 : PixelCitizen.Step(time));

        internal void Greet(string key, float elapsed) =>
            ShowFrame(PixelCitizen.GreetingFrame(key, elapsed, Ui.ReducedMotion));

        void ShowFrame(int frame)
        {
            if (_frame == frame) return;
            _frame = frame;
            MarkDirtyRepaint();
        }
        void Paint(MeshGenerationContext context)
        {
            if (_look == null || contentRect.width <= 0) return;
            _mesh.Clear();
            _look.Draw(_mesh, contentRect.width / 2, -_lift, contentRect.width / 16, _frame, FaceLeft, _head ? 16 : 24);
            _mesh.Flush(context);
        }
    }
}
