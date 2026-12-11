using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;
using Random = System.Random;

namespace CityHighways.Tests
{
    public sealed class MagnateCheckpointStorageTests
    {
        const string Owner = "local:0123456789abcdef0123456789abcdef";
        const string Other = "local:abcdefabcdefabcdefabcdefabcdefab";
        string root, path;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "magnate-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            path = MagnateCheckpointStorage.PathFor(root, Owner);
        }

        [TearDown]
        public void TearDown() { Directory.Delete(root, true); }

        static LogisticsGame Match(bool economy = true)
        {
            var cfg = MagnateConfig.For(MagnateDifficulty.Normal);
            cfg.RandomFirstPlayer = true;
            cfg.OpeningBuildRound = false;
            cfg.TrafficPolicy = economy ? MagnateTrafficPolicy.PriorityAdmission : MagnateTrafficPolicy.LegacyGridlock;
            cfg.ProductionChains = cfg.ProductionBacklog = cfg.SpecializedProduction = cfg.DynamicCityDemand = economy;
            return new LogisticsGame(CityGenerator.Generate(42), new[] { "Компания А", "Компания Б" },
                new[] { true, true }, 197, cfg, true);
        }

        static void Step(LogisticsGame game, Random rng)
        {
            if (game.Phase == MagnatePhase.Build) LogisticsBot.Build(game, rng);
            else if (game.Phase == MagnatePhase.Plan) LogisticsBot.Plan(game, rng);
            else Assert.Fail("Unexpected terminal state.");
        }

        static MagnateStoredSession Capture(LogisticsGame game, MagnateBotRandom rng, float seconds = 12f) =>
            MagnateCheckpointStorage.Capture(Owner, game, rng, seconds, true);

        [Test]
        public void BotRandomMatchesOriginalStreamAndCanResume()
        {
            var original = new Random(MagnateBotRandom.Seed);
            var tracked = new MagnateBotRandom();
            for (int i = 0; i < 500; i++) Assert.AreEqual(original.NextDouble(), tracked.NextDouble());
            Assert.AreEqual(500, tracked.Draws);
            var restored = new MagnateBotRandom(tracked.Draws);
            for (int i = 0; i < 500; i++)
            {
                double next = original.NextDouble();
                Assert.AreEqual(next, tracked.NextDouble());
                Assert.AreEqual(next, restored.NextDouble());
            }
            Assert.AreEqual(tracked.Draws, restored.Draws);
            Assert.Throws<ArgumentOutOfRangeException>(() => new MagnateBotRandom(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MagnateBotRandom(MagnateBotRandom.MaxDraws + 1));
            Assert.Throws<NotSupportedException>(() => tracked.Next(4));
            Assert.AreEqual(1000, tracked.Draws);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DiskRoundTripContinuesWithOriginalBotStream(bool economy)
        {
            var game = Match(economy);
            var rng = new MagnateBotRandom();
            for (int i = 0; i < 9; i++) Step(game, rng);
            Assert.AreEqual(MagnatePhase.Plan, game.Phase);
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng));
            var loaded = MagnateCheckpointStorage.Read(path, Owner);
            Assert.AreEqual(game.ReportRunId, loaded.Game.ReportRunId);
            Assert.AreEqual(game.CheckpointFingerprint(), loaded.Game.CheckpointFingerprint());
            Assert.AreEqual(rng.Draws, loaded.BotRandom.Draws);
            Assert.IsTrue(loaded.Data.practice);
            Assert.AreEqual(12f, loaded.Data.playSeconds);
            int steps = 0;
            while (game.Phase != MagnatePhase.GameOver && steps++ < 2 * game.Players.Count * game.TotalRounds)
            {
                Step(game, rng);
                Step(loaded.Game, loaded.BotRandom);
                Assert.AreEqual(game.CheckpointFingerprint(), loaded.Game.CheckpointFingerprint());
                Assert.AreEqual(rng.Draws, loaded.BotRandom.Draws);
            }
            Assert.AreEqual(MagnatePhase.GameOver, game.Phase);
            Assert.AreEqual(game.ReportRunId, loaded.Game.ReportRunId);
            Assert.Throws<InvalidOperationException>(() => Capture(game, rng));
        }

        [Test]
        public void MoreThan256CommandsRoundTrip()
        {
            var game = Match();
            var rng = new MagnateBotRandom();
            game.FinishBuild();
            var truck = game.Trucks.First(t => t.Owner == game.CurrentPlayerIndex);
            for (int i = 0; i < 300; i++) game.ClearTruck(truck.Id);
            var data = Capture(game, rng);
            Assert.AreEqual(301, data.checkpoint.commands.Length);
            MagnateCheckpointStorage.Write(path, Owner, data);
            Assert.AreEqual(301, MagnateCheckpointStorage.Read(path, Owner).Data.checkpoint.commands.Length);
        }

        [Test]
        public void BackupIsPreviousValidCheckpointAndRecoveryArchivesPrimary()
        {
            var game = Match();
            var rng = new MagnateBotRandom();
            var first = Capture(game, rng);
            MagnateCheckpointStorage.Write(path, Owner, first);
            string original = File.ReadAllText(path);
            game.FinishBuild();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 20f));
            Assert.AreEqual(original, File.ReadAllText(MagnateCheckpointStorage.BackupPath(path)));
            Assert.AreEqual(MagnatePhase.Build, MagnateCheckpointStorage.ReadBackup(path, Owner).Game.Phase);
            Assert.AreEqual(MagnatePhase.Plan, MagnateCheckpointStorage.Read(path, Owner).Game.Phase);
            File.WriteAllText(path, "damaged");
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Read(path, Owner));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 21f)));
            Assert.AreEqual("damaged", File.ReadAllText(path));
            Assert.AreEqual(original, File.ReadAllText(MagnateCheckpointStorage.BackupPath(path)));
            string archive = MagnateCheckpointStorage.RestoreBackup(path, Owner);
            Assert.AreEqual("damaged", File.ReadAllText(archive));
            Assert.AreEqual(original, File.ReadAllText(path));
            Assert.AreEqual(original, File.ReadAllText(MagnateCheckpointStorage.BackupPath(path)));
            Assert.AreEqual(first.checkpoint.finalFingerprint, MagnateCheckpointStorage.Read(path, Owner).Game.CheckpointFingerprint());
        }

        [Test]
        public void MissingPrimaryDoesNotSilentlyLoadOrOverwriteBackup()
        {
            var game = Match(); var rng = new MagnateBotRandom();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng));
            game.FinishBuild();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 20));
            File.Delete(path);
            Assert.IsNull(MagnateCheckpointStorage.Read(path, Owner));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 21)));
            Assert.IsNull(MagnateCheckpointStorage.RestoreBackup(path, Owner));
            Assert.AreEqual(MagnatePhase.Build, MagnateCheckpointStorage.Read(path, Owner).Game.Phase);
        }

        [Test]
        public void ForeignOwnerDifferentMatchAndRewindCannotOverwriteSlot()
        {
            var game = Match(); var rng = new MagnateBotRandom();
            var first = Capture(game, rng);
            MagnateCheckpointStorage.Write(path, Owner, first);
            game.FinishBuild();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 20f));
            byte[] primary = File.ReadAllBytes(path);
            byte[] backup = File.ReadAllBytes(MagnateCheckpointStorage.BackupPath(path));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Read(path, Other));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.RestoreBackup(path, Other));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(path, Owner, Capture(Match(), new MagnateBotRandom())));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(path, Owner, first));
            CollectionAssert.AreEqual(primary, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(MagnateCheckpointStorage.BackupPath(path)));
            Assert.AreNotEqual(path, MagnateCheckpointStorage.PathFor(root, Other));
            Assert.Throws<ArgumentException>(() => MagnateCheckpointStorage.PathFor(root, "local:../bad"));
        }

        [TestCase("truncated")]
        [TestCase("duplicate")]
        [TestCase("trailing")]
        [TestCase("hash")]
        [TestCase("future")]
        [TestCase("bad-utf8")]
        [TestCase("oversize")]
        public void DamagedPrimaryFailsWithoutChangingBytes(string kind)
        {
            var game = Match(); var rng = new MagnateBotRandom();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng));
            string raw = File.ReadAllText(path);
            switch (kind)
            {
                case "truncated": File.WriteAllText(path, raw.Substring(0, raw.Length / 2)); break;
                case "duplicate": File.WriteAllText(path, "{\"version\":1," + raw.Substring(1)); break;
                case "trailing": File.WriteAllText(path, raw + "{}"); break;
                case "hash": File.WriteAllText(path, raw.Replace("\"sha256\":\"", "\"sha256\":\"0")); break;
                case "future": File.WriteAllText(path, raw.Replace("{\"version\":1,", "{\"version\":2,")); break;
                case "bad-utf8": File.WriteAllBytes(path, new byte[] { 0xff, 0xfe, 0xff }); break;
                case "oversize": using (var stream = File.Create(path)) stream.SetLength(MagnateCheckpointStorage.MaxBytes + 1L); break;
            }
            byte[] damaged = File.ReadAllBytes(path);
            if (kind == "bad-utf8")
                Assert.Throws<DecoderFallbackException>(() => MagnateCheckpointStorage.Read(path, Owner));
            else Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Read(path, Owner));
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(path));
            Assert.IsFalse(File.Exists(MagnateCheckpointStorage.BackupPath(path)));
        }

        [TestCase("missing-field")]
        [TestCase("wrong-type")]
        [TestCase("unknown-field")]
        [TestCase("bot-version")]
        [TestCase("bot-count")]
        [TestCase("owner")]
        public void RehashedInvalidPayloadIsStillRejected(string kind)
        {
            var game = Match(); var rng = new MagnateBotRandom();
            string original = JsonUtility.ToJson(Capture(game, rng));
            string payload = original;
            switch (kind)
            {
                case "missing-field": payload = payload.Replace("\"practice\":true,", ""); break;
                case "wrong-type": payload = payload.Replace("\"practice\":true", "\"practice\":1"); break;
                case "unknown-field": payload = "{\"unknown\":1," + payload.Substring(1); break;
                case "bot-version": payload = payload.Replace("\"botRandomVersion\":1", "\"botRandomVersion\":2"); break;
                case "bot-count": payload = payload.Replace("\"botDraws\":0", "\"botDraws\":1000001"); break;
                case "owner": payload = payload.Replace(Owner, Other); break;
            }
            Assert.AreNotEqual(original, payload);
            string hash;
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-", "").ToLowerInvariant();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(new TestEnvelope { version = 1, payload = payload, sha256 = hash }));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Read(path, Owner));
        }

        [Serializable]
        sealed class TestEnvelope { public int version; public string payload, sha256; }

        [Test]
        public void InvalidCandidateDoesNotRotateBackupAndDiscardIsScoped()
        {
            var game = Match(); var rng = new MagnateBotRandom();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng));
            game.FinishBuild();
            MagnateCheckpointStorage.Write(path, Owner, Capture(game, rng, 20));
            byte[] before = File.ReadAllBytes(path), backup = File.ReadAllBytes(MagnateCheckpointStorage.BackupPath(path));
            var broken = Capture(game, rng, 21);
            broken.checkpoint.finalFingerprint = new string('0', 64);
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(path, Owner, broken));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(backup, File.ReadAllBytes(MagnateCheckpointStorage.BackupPath(path)));
            string classic = Path.Combine(root, "cityhighways_save.json");
            File.WriteAllText(classic, "classic");
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Write(classic, Owner, Capture(game, rng, 22)));
            Assert.Throws<InvalidDataException>(() => MagnateCheckpointStorage.Read(classic, Owner));
            MagnateCheckpointStorage.Discard(root, Other);
            Assert.IsTrue(File.Exists(path));
            MagnateCheckpointStorage.Discard(root, Owner);
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(File.Exists(MagnateCheckpointStorage.BackupPath(path)));
            Assert.AreEqual("classic", File.ReadAllText(classic));
        }
    }
}
