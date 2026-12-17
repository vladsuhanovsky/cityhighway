using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace CityHighways.Presentation
{
    // Practice only. Freeze the UTC day at launch, including retries after midnight.
    public sealed class DailyMatch
    {
        static readonly string[] Cities = { "moscow", "amsterdam", "chongqing", "paris", "berlin" };
        public readonly string Owner;
        public readonly string Day;
        public readonly string MapPath;
        public readonly int Seed;

        public DailyMatch(DateTimeOffset instant, string owner)
        {
            if (!CampaignStorage.ValidOwner(owner)) throw new ArgumentException(nameof(owner));
            Owner = owner;
            var date = instant.UtcDateTime.Date;
            Day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            int number = (int)(date.Ticks / TimeSpan.TicksPerDay);
            MapPath = "CityHighways/Maps/" + Cities[number % Cities.Length];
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
        public bool Record(string owner, int score, out int? best)
        {
            best = null;
            return Owner == owner && TryScore(Folder, score, out best);
        }

        internal bool TryScore(string folder, int? score, out int? best)
        {
            best = null;
            try
            {
                string path = Path.Combine(folder, "daily-v1", Day + ".txt");
                if (File.Exists(path))
                {
                    if (!int.TryParse(ReplayStorageIO.ReadBoundedUtf8(path, 32), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int stored)) return false;
                    best = stored;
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
