using System;

namespace CityHighways.Core
{
    // Version 1 mirrors the existing MagnateView decision stream (seed 17).
    // Only NextDouble is used by LogisticsBot. All other entry points fail
    // explicitly so future bot changes cannot silently escape draw accounting.
    public sealed class MagnateBotRandom : Random
    {
        public const int Version = 1, Seed = 17, MaxDraws = 1000000;
        readonly Random _source = new Random(Seed);
        public int Draws { get; private set; }

        public MagnateBotRandom(int draws = 0)
        {
            if (draws < 0 || draws > MaxDraws) throw new ArgumentOutOfRangeException(nameof(draws));
            for (int i = 0; i < draws; i++) _source.NextDouble();
            Draws = draws;
        }

        public override double NextDouble()
        {
            if (Draws >= MaxDraws) throw new InvalidOperationException("Bot decision stream limit exceeded.");
            Draws++;
            return _source.NextDouble();
        }

        public override int Next() => throw new NotSupportedException("Use NextDouble for Magnate bot decisions.");
        public override int Next(int maxValue) => throw new NotSupportedException("Use NextDouble for Magnate bot decisions.");
        public override int Next(int minValue, int maxValue) => throw new NotSupportedException("Use NextDouble for Magnate bot decisions.");
        public override void NextBytes(byte[] buffer) => throw new NotSupportedException("Use NextDouble for Magnate bot decisions.");
    }
}
