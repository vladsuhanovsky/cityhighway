using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CityHighways.Presentation
{
    // Practice only. Freeze the UTC day at launch, including retries after midnight.
    public sealed class DailyMatch
    {
        // Scores for the old five-map rotation only belong to the same map.
        internal readonly string ScoreFile;
        public readonly string Owner;
        public readonly string Day;
        public readonly string MapPath;
        public readonly int Seed;
        readonly DateTimeOffset _instant;
        public bool IsArchive { get; private set; }

        internal DailyMatch Archive(DateTimeOffset now, string owner)
        {
            int age = (now.UtcDateTime.Date - _instant.UtcDateTime.Date).Days;
            if (owner != Owner || age < 1 || age > 6) return null;
            return new DailyMatch(_instant, Owner) { IsArchive = true };
        }

        internal DailyMatch DaysAgo(int days) => new DailyMatch(_instant.AddDays(-days), Owner);

        internal (DailyMatch match, bool readable, int? score)[] Week(string folder = null)
        {
            var rows = new (DailyMatch, bool, int?)[7];
            for (int i = 0; i < rows.Length; i++)
            {
                var match = DaysAgo(i);
                bool ok = match.TryScore(folder ?? Folder, null, out var value);
                rows[i] = (match, ok, value);
            }
            return rows;
        }

        internal static string PracticeText(int score, int? best, bool english)
        {
            string label = english ? "Practice" : "Тренировка";
            if (!best.HasValue) return label + (english ? " · No saved score" : " · Нет сохранённого результата");
            long delta = (long)score - best.Value;
            string diff = delta > 0 ? "+" + delta : delta.ToString(CultureInfo.InvariantCulture);
            return english ? $"{label} · Best: {best} · Difference: {diff}"
                : $"{label} · Рекорд: {best} · Разница: {diff}";
        }

        internal static string ResultText(int score, int? previous, bool english)
        {
            if (!previous.HasValue) return english ? $"First score: {score}" : $"Первый результат: {score}";
            long delta = (long)score - previous.Value;
            if (delta > 0) return english ? $"New best: {score} (+{delta})" : $"Новый рекорд: {score} (+{delta})";
            if (delta == 0) return english ? $"Matched best: {score}" : $"Рекорд повторён: {score}";
            return english ? $"Best: {previous} · Gap: {-delta}" : $"Рекорд: {previous} · Отставание: {-delta}";
        }

        public DailyMatch(DateTimeOffset instant, string owner)
        {
            if (!CampaignStorage.ValidOwner(owner)) throw new ArgumentException(nameof(owner));
            Owner = owner;
            _instant = instant.ToUniversalTime();
            var date = instant.UtcDateTime.Date;
            Day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            int number = (int)(date.Ticks / TimeSpan.TicksPerDay);
            int slot = number % GameSetup.Maps.Length;
            MapPath = GameSetup.Maps[slot].Path;
            ScoreFile = slot == number % 5 ? Day + ".txt" : Day + "-" + Path.GetFileName(MapPath) + ".txt";
            Seed = 10000000 + number * 4;
        }

        public int BotSeed(int seat) => Seed + seat;

        public GameSetup Create(string name, bool sound)
        {
            var setup = new GameSetup
            {
                practice = true, magnate = false, cooperative = false, scenario = 0,
                turnSeconds = 0, roadPieces = 0, sound = sound, mapResourcePath = MapPath, daily = this
            };
            setup.players.Add(new PlayerSlot(name, false) { character = 0 });
            foreach (string bot in new[] { "Alex", "Sam", "Max" })
            {
                if (string.Equals(name?.Trim(), bot, StringComparison.OrdinalIgnoreCase)) continue;
                setup.players.Add(new PlayerSlot(bot, true, BotLevel.Smart) { character = 0 });
                if (setup.players.Count == 3) break;
            }
            return setup;
        }

        public bool CanStart(GameSetup setup, string owner) =>
            owner == Owner && setup?.daily == this && setup.practice && !setup.magnate &&
            !setup.cooperative && !setup.tutorial && !setup.IsCampaign && setup.mapResourcePath == MapPath &&
            setup.scenario == 0 && setup.turnSeconds == 0 && setup.roadPieces == 0 &&
            setup.players?.Count == 3 && setup.players.All(p => p != null && p.character == 0) &&
            !setup.players[0].isBot && setup.players.Skip(1).All(p => p.isBot && p.botLevel == BotLevel.Smart);

        string Folder => Path.GetDirectoryName(CampaignStorage.CheckpointPath(Owner));
        public bool Read(out int? best) => TryScore(Folder, null, out best);
        public bool Record(string owner, int score, out int? best) => Record(owner, score, out best, out _);

        public bool Record(string owner, int score, out int? best, out int? previous)
        {
            previous = best = null;
            return !IsArchive && Owner == owner && TryScore(Folder, score, out best, out previous);
        }

        internal bool TryScore(string folder, int? score, out int? best) =>
            TryScore(folder, score, out best, out _);

        internal bool TryScore(string folder, int? score, out int? best, out int? previous)
        {
            previous = best = null;
            if (IsArchive && score.HasValue) return false;
            try
            {
                string path = Path.Combine(folder, "daily-v1", ScoreFile);
                if (File.Exists(path))
                {
                    if (!int.TryParse(ReplayStorageIO.ReadBoundedUtf8(path, 32), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int stored)) return false;
                    previous = best = stored;
                }
                if (score.HasValue && (!best.HasValue || score.Value > best.Value))
                {
                    ReplayStorageIO.WriteAtomic(path, score.Value.ToString(CultureInfo.InvariantCulture));
                    best = score;
                }
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
