using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;

namespace CityHighways.Tests
{
    public sealed class MagnatePreviewPersistenceTests
    {
        const string Owner = "local:0123456789abcdef0123456789abcdef";
        const string Other = "local:abcdefabcdefabcdefabcdefabcdefab";
        string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "magnate-preview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, true);

        static GameSetup Setup(bool preview = true)
        {
            var setup = new GameSetup { magnate = true, magnateDifficulty = 1 };
            setup.players.Add(new PlayerSlot("Human", false));
            setup.players.Add(new PlayerSlot("Bot", true));
            return preview ? GameSetup.CreateMagnateEconomyPreview(setup) : setup;
        }

        static LogisticsGame Match(GameSetup setup) => new LogisticsGame(CityGenerator.Generate(42),
            setup.players.Select(p => p.name).ToArray(), setup.players.Select(p => p.isBot).ToArray(),
            197, setup.CreateMagnateConfig(), true);

        [TestCase("ready")]
        [TestCase("loading")]
        [TestCase("animation")]
        [TestCase("changed-owner")]
        [TestCase("missing-owner")]
        [TestCase("ordinary")]
        [TestCase("tutorial")]
        [TestCase("mismatched-name")]
        [TestCase("mismatched-bot")]
        [TestCase("null-slot")]
        public void SaveGateRequiresPreviewScopeAndStableOwnerAndBoundary(string kind)
        {
            var setup = Setup();
            var game = Match(setup);
            bool ready = true, pending = false;
            string active = Owner;
            switch (kind)
            {
                case "loading": ready = false; break;
                case "animation": pending = true; break;
                case "changed-owner": active = Other; break;
                case "missing-owner": active = null; break;
                case "ordinary": setup = Setup(false); break;
                case "tutorial": setup.forceMagnateTutorial = true; break;
                case "mismatched-name": setup.players[0].name = "Different"; break;
                case "mismatched-bot": setup.players[0].isBot = true; break;
                case "null-slot": setup.players[0] = null; break;
            }
            Assert.AreEqual(kind == "ready", MagnatePreviewPersistence.CanSave(setup, game, Owner, active, ready, pending));
        }

        [Test]
        public void ResumeRestoresSeatsDifficultyAndPracticeWithoutMutatingPreferences()
        {
            var setup = Setup();
            setup.magnateDifficulty = 3;
            var game = Match(setup);
            var rng = new MagnateBotRandom();
            game.FinishBuild();
            var path = MagnateCheckpointStorage.PathFor(root, Owner);
            MagnateCheckpointStorage.Write(path, Owner, MagnateCheckpointStorage.Capture(Owner, game, rng, 25f, true));
            Assert.IsTrue(MagnatePreviewPersistence.HasSlot(root, Owner));
            Assert.IsFalse(MagnatePreviewPersistence.HasSlot(root, Other));
            var loaded = MagnatePreviewPersistence.Read(root, Owner);
            var preferences = Setup(false);
            preferences.sound = false;
            preferences.magnateLayers = 17;
            preferences.players[0].name = "Current profile";
            var restored = MagnatePreviewPersistence.RestoreSetup(loaded, preferences);
            Assert.IsTrue(restored.IsMagnateEconomyPreview);
            Assert.IsTrue(restored.practice);
            Assert.AreEqual(3, restored.magnateDifficulty);
            Assert.AreEqual("Human", restored.players[0].name);
            Assert.IsTrue(restored.players[1].isBot);
            Assert.AreEqual(17, restored.magnateLayers);
            Assert.IsFalse(restored.sound);
            Assert.AreEqual("Current profile", preferences.players[0].name);
            Assert.IsFalse(preferences.practice);
            Assert.AreEqual(25f, loaded.Data.playSeconds);
            Assert.AreEqual(game.ReportRunId, loaded.Game.ReportRunId);
            Assert.IsTrue(MagnatePreviewPersistence.CanSave(restored, loaded.Game, Owner, Owner, true, false));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void PreviewRejectsOrdinaryRulesOrRewardBearingSave(bool economy, bool practice)
        {
            var game = Match(Setup(economy));
            var path = MagnateCheckpointStorage.PathFor(root, Owner);
            MagnateCheckpointStorage.Write(path, Owner, MagnateCheckpointStorage.Capture(
                Owner, game, new MagnateBotRandom(), 1f, practice));
            var raw = MagnateCheckpointStorage.Read(path, Owner);
            Assert.Throws<InvalidDataException>(() => MagnatePreviewPersistence.Read(root, Owner));
            Assert.Throws<InvalidDataException>(() => MagnatePreviewPersistence.RestoreSetup(raw, Setup(false)));
            Assert.IsTrue(File.Exists(path));
        }

        [Test]
        public void ExplicitRecoveryKeepsProfileScopeAndRestoresPriorRound()
        {
            var game = Match(Setup());
            var path = MagnateCheckpointStorage.PathFor(root, Owner);
            var rng = new MagnateBotRandom();
            MagnateCheckpointStorage.Write(path, Owner, MagnateCheckpointStorage.Capture(Owner, game, rng, 1f, true));
            game.FinishBuild();
            MagnateCheckpointStorage.Write(path, Owner, MagnateCheckpointStorage.Capture(Owner, game, rng, 2f, true));
            Assert.IsTrue(MagnatePreviewPersistence.HasBackup(root, Owner));
            Assert.IsFalse(MagnatePreviewPersistence.HasBackup(root, Other));
            File.WriteAllText(path, "damaged");
            var archive = MagnatePreviewPersistence.Recover(root, Owner);
            Assert.AreEqual("damaged", File.ReadAllText(archive));
            Assert.AreEqual(1f, MagnatePreviewPersistence.Read(root, Owner).Data.playSeconds);
        }

        [Test]
        public void CompletionRemovesOnlyTheMatchingPracticeRun()
        {
            var setup = Setup();
            var game = Match(setup);
            var path = MagnateCheckpointStorage.PathFor(root, Owner);
            var rng = new MagnateBotRandom();
            MagnateCheckpointStorage.Write(path, Owner, MagnateCheckpointStorage.Capture(Owner, game, rng, 1f, true));
            Assert.IsFalse(MagnatePreviewPersistence.Finish(root, Owner, game));
            var different = Match(setup);
            void FinishIdle(LogisticsGame match)
            {
                int limit = match.TotalRounds * match.Players.Count * 2 + 1;
                while (match.Phase != MagnatePhase.GameOver && limit-- > 0)
                    if (match.Phase == MagnatePhase.Build) match.FinishBuild();
                    else match.FinishPlanning();
                Assert.AreEqual(MagnatePhase.GameOver, match.Phase);
            }
            FinishIdle(different);
            Assert.IsFalse(MagnatePreviewPersistence.Finish(root, Owner, different));
            Assert.IsTrue(File.Exists(path));
            FinishIdle(game);
            Assert.IsTrue(MagnatePreviewPersistence.Finish(root, Owner, game));
            Assert.IsFalse(MagnatePreviewPersistence.HasSlot(root, Owner));
        }
    }
}
