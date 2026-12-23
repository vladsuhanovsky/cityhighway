using System;
using System.IO;
using CityHighways.Core;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class SaveFileStorageTests
    {
        string folder, path;
        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "city-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, "save.json");
        }
        [TearDown]
        public void TearDown() { Directory.Delete(folder, true); }

        static SaveFile Fixture(float seconds)
        {
            var setup = new GameSetup { magnate = false };
            setup.players.Add(new PlayerSlot("A", false));
            setup.players.Add(new PlayerSlot("B", true));
            var map = CityHighwaysApp.LoadMap(setup.mapResourcePath);
            return new SaveFile { setup = setup, game = new Game(map, new[] { "A", "B" },
                new GameConfig(), 42).CreateSave(), playSeconds = seconds };
        }

        [Test]
        public void DiscardRejectsUpdatedSlotEvenWithSameMatchAndMinute()
        {
            var file = Fixture(10);
            file.matchId = "test-match";
            file.savedAt = "23.12.2026 10:30";
            SaveFileStorage.Write(path, file);
            var shown = SaveFileStorage.Read(path, null);
            file.playSeconds = 12f;
            SaveFileStorage.Write(path, file);
            Assert.IsFalse(SaveSystem.DeleteIfUnchanged(path, shown));
            Assert.AreEqual(12f, SaveFileStorage.Read(path, null).playSeconds);
            Assert.AreEqual(10f, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void DiscardOnlyRemovesConfirmedSlotAndItsBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(12));
            var shown = SaveFileStorage.Read(path, null);
            Assert.IsFalse(SaveSystem.DeleteIfUnchanged(path, null));
            Assert.IsTrue(SaveSystem.DeleteIfUnchanged(path, shown));
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(File.Exists(SaveFileStorage.BackupPath(path)));
            Assert.IsFalse(SaveSystem.DeleteIfUnchanged(path, shown));
        }

        [Test]
        public void DiscardRefusesPracticeAndKeepsBackupWithoutPrimary()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(12));
            var shown = SaveFileStorage.Read(path, null);
            shown.setup.practice = true;
            Assert.IsFalse(SaveSystem.DeleteIfUnchanged(path, shown));
            Assert.IsTrue(File.Exists(path));
            shown.setup.practice = false;
            File.Delete(path);
            Assert.IsFalse(SaveSystem.DeleteIfUnchanged(path, shown));
            Assert.IsTrue(File.Exists(SaveFileStorage.BackupPath(path)));
        }

        [Test]
        public void ClassicBotStylesSurviveCheckpointAndSettingsRoundTrip()
        {
            var file = Fixture(10);
            file.setup.players[1].classicPersonality = ClassicBotPersonality.ReserveBuilder;
            var settings = JsonUtility.FromJson<GameSetup>(JsonUtility.ToJson(file.setup));
            Assert.AreEqual(ClassicBotPersonality.ReserveBuilder, settings.players[1].EffectiveClassicPersonality);
            SaveFileStorage.Write(path, file);
            var restored = SaveFileStorage.Read(path, null);
            Assert.AreEqual(ClassicBotPersonality.ReserveBuilder, restored.setup.players[1].EffectiveClassicPersonality);
            Assert.AreEqual(ClassicBotFactory.ReserveBuilderPieces,
                ((SmartBot)restored.setup.CreateBotForSeat(1, 42)).PieceReserve);
            Assert.AreEqual(ClassicBotPersonality.Balanced, restored.setup.players[0].EffectiveClassicPersonality);
        }

        [TestCase("")]
        [TestCase(",\"classicPersonality\":999")]
        public void OldOrUnknownStyleFallsBackToBalanced(string suffix)
        {
            var setup = JsonUtility.FromJson<GameSetup>("{\"magnate\":false,\"players\":[{\"isBot\":true,\"botLevel\":0" + suffix + "}]}");
            Assert.AreEqual(ClassicBotPersonality.Balanced, setup.players[0].EffectiveClassicPersonality);
            Assert.AreEqual(2, ((SmartBot)setup.CreateBotForSeat(0, 42)).PieceReserve);
        }

        [TestCase("online")]
        [TestCase("cooperative")]
        [TestCase("magnate")]
        [TestCase("tutorial")]
        [TestCase("practice")]
        [TestCase("campaign")]
        [TestCase("human")]
        [TestCase("random")]
        public void StyleDoesNotLeakIntoOtherModesOrSeats(string mode)
        {
            var setup = Fixture(10).setup;
            var slot = setup.players[1];
            slot.classicPersonality = ClassicBotPersonality.ReserveBuilder;
            setup.cooperative = mode == "cooperative";
            setup.magnate = mode == "magnate";
            setup.tutorial = mode == "tutorial";
            setup.practice = mode == "practice";
            if (mode == "campaign") setup.campaignMission = "test";
            if (mode == "human") slot.isBot = false;
            if (mode == "random") slot.botLevel = BotLevel.Random;
            bool online = mode == "online";
            Assert.IsFalse(setup.ShowsClassicBotPersonality(slot, online));
            var bot = setup.CreateBotForSeat(1, 42, online);
            if (mode == "random") Assert.IsInstanceOf<RandomBot>(bot);
            else Assert.AreEqual(2, ((SmartBot)bot).PieceReserve);
            Assert.AreEqual(ClassicBotPersonality.ReserveBuilder, slot.classicPersonality);
        }

        [Test]
        public void StylesAreIndependentAcrossLocalOpponents()
        {
            var setup = Fixture(10).setup;
            setup.players[1].classicPersonality = ClassicBotPersonality.ReserveBuilder;
            setup.players.Add(new PlayerSlot("C", true) { classicPersonality = ClassicBotPersonality.RiskAverse });
            var first = (SmartBot)setup.CreateBotForSeat(1, 42);
            var second = (SmartBot)setup.CreateBotForSeat(2, 42);
            Assert.AreEqual(4, first.PieceReserve);
            Assert.IsTrue(first.UseLuck);
            Assert.AreEqual(2, second.PieceReserve);
            Assert.IsFalse(second.UseLuck);
        }

        [Test]
        public void FirstWriteAndRotationPreservePreviousSnapshot()
        {
            SaveFileStorage.Write(path, Fixture(10));
            Assert.IsFalse(File.Exists(SaveFileStorage.BackupPath(path)));
            SaveFileStorage.Write(path, Fixture(20));
            Assert.AreEqual(20, SaveFileStorage.Read(path, null).playSeconds);
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
            SaveFileStorage.Write(path, Fixture(30));
            Assert.AreEqual(20, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void MalformedPrimaryDoesNotReplaceExistingBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            File.WriteAllText(path, "{");
            SaveFileStorage.Write(path, Fixture(30));
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void FuturePrimaryDoesNotReplaceExistingBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            var future = Fixture(50);
            future.game.version = GameSaveData.CurrentVersion + 1;
            File.WriteAllText(path, JsonUtility.ToJson(future));
            SaveFileStorage.Write(path, Fixture(30));
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void OversizedReadLeavesFileUntouched()
        {
            using (var stream = File.Create(path)) stream.SetLength(SaveFileStorage.MaxSaveBytes + 1L);
            Assert.Throws<InvalidDataException>(() => SaveFileStorage.Read(path, null));
            Assert.AreEqual(SaveFileStorage.MaxSaveBytes + 1L, new FileInfo(path).Length);
        }

        [Test]
        public void ExplicitDiscardRemovesPrimaryAndBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            SaveFileStorage.Delete(path);
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(File.Exists(SaveFileStorage.BackupPath(path)));
            SaveFileStorage.Delete(path);
        }

        [TestCase(0)]
        [TestCase(7)]
        [TestCase(8)]
        [TestCase(11)]
        public void CampaignCheckpointRecoveryPreservesScopeAndState(int index)
        {
            const string owner = "local:abcdefabcdefabcdefabcdefabcdefab";
            const string other = "local:12345678901234567890123456789012";
            var mission = CampaignCatalog.All[index];
            var setup = mission.CreateSetup("Tester", owner, false);
            var map = CityHighwaysApp.LoadMap(mission.Map);
            var game = new Game(map, setup.PlayerNames(), setup.CreateConfig(), mission.Seed,
                setup.ResolveCharacters(new System.Random(mission.Seed ^ 0x5bd1e995)));
            var file = new SaveFile { setup = setup, game = game.CreateSave(), playSeconds = 12 };
            SaveFileStorage.Write(path, file);
            file.playSeconds = 35;
            SaveFileStorage.Write(path, file);
            Assert.IsNull(SaveFileStorage.Read(path, other));
            Assert.IsNull(SaveFileStorage.Read(path, null));
            Assert.Throws<InvalidDataException>(() => SaveFileStorage.RestoreBackup(path, other));
            Assert.AreEqual(35f, SaveFileStorage.Read(path, owner).playSeconds);
            var stale = new SaveFileStorage.Recovery(path, owner);
            Assert.Throws<InvalidDataException>(() => stale.Apply(_ => false));
            Assert.Throws<InvalidDataException>(() => stale.ApplyCampaign(other, index));
            File.WriteAllText(path, "corrupt");
            Assert.Throws<InvalidDataException>(() => stale.ApplyCampaign(owner, index));
            Assert.AreEqual("corrupt", File.ReadAllText(path));
            var request = new SaveFileStorage.Recovery(path, owner);
            var archive = request.ApplyCampaign(owner, index);
            Assert.AreEqual("corrupt", File.ReadAllText(archive));
            var restored = SaveFileStorage.Read(path, owner);
            Assert.AreEqual(12f, restored.playSeconds);
            Assert.IsTrue(CampaignMenuPolicy.CanResume(restored, owner, owner, index));
            Assert.IsFalse(CampaignMenuPolicy.CanResume(restored, owner, other, index));
            Assert.IsTrue(game.SameGameState(Game.Load(map, restored.game)));
            restored.game.start.seed++;
            Assert.IsFalse(CampaignMenuPolicy.CanResume(restored, owner, owner, index));
        }

        [Test]
        public void NormalSaveCannotBeReadAsCampaign()
        {
            SaveFileStorage.Write(path, Fixture(10));
            Assert.IsNull(SaveFileStorage.Read(path, "local:abcdefabcdefabcdefabcdefabcdefab"));
        }

        [Test]
        public void EmptyShapeCannotRotateIntoBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            File.WriteAllText(path, "{}");
            Assert.IsNull(SaveFileStorage.Read(path, null));
            SaveFileStorage.Write(path, Fixture(30));
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void CampaignBackupRemainsScopedToOwner()
        {
            const string owner = "local:abcdefabcdefabcdefabcdefabcdefab";
            const string other = "local:12345678901234567890123456789012";
            var file = Fixture(10);
            file.setup = CampaignCatalog.All[0].CreateSetup("A", owner, false);
            SaveFileStorage.Write(path, file);
            file.playSeconds = 20;
            SaveFileStorage.Write(path, file);
            Assert.IsNull(SaveFileStorage.Read(path, null));
            Assert.IsNull(SaveFileStorage.Read(SaveFileStorage.BackupPath(path), other));
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), owner).playSeconds);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RecoveryRefusesChangedFilesEvenWithSameLength(bool changeBackup)
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            var request = new SaveFileStorage.Recovery(path);
            string changed = changeBackup ? SaveFileStorage.BackupPath(path) : path;
            File.WriteAllText(changed, JsonUtility.ToJson(Fixture(30)));
            string original = File.ReadAllText(path);
            Assert.Throws<InvalidDataException>(() => request.Apply(_ => false));
            Assert.AreEqual(original, File.ReadAllText(path));
            Assert.IsEmpty(Directory.GetFiles(folder, "*.before-restore-*"));
        }

        [Test]
        public void RecoveryAcceptsMissingPrimaryButNeverReopensPaidMatch()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            File.Delete(path);
            var request = new SaveFileStorage.Recovery(path);
            Assert.Throws<InvalidDataException>(() => request.Apply(_ => true));
            Assert.IsFalse(File.Exists(path));
            Assert.IsNull(request.Apply(_ => false));
            Assert.AreEqual(10f, SaveFileStorage.Read(path, null).playSeconds);
            Assert.Throws<InvalidDataException>(() => request.Apply(_ => false));
        }

        [Test]
        public void RecoveryArchivesMalformedBytesWithoutDecodingThem()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            byte[] damaged = { 0xff, 0xfd, 0x80 };
            File.WriteAllBytes(path, damaged);
            var request = new SaveFileStorage.Recovery(path);
            string archive = request.Apply(_ => false);
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(archive));
            Assert.AreEqual(10f, SaveFileStorage.Read(path, null).playSeconds);
        }

        [Test]
        public void ExplicitRecoveryArchivesOriginalAndRestoresBackup()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            File.WriteAllText(path, "original damaged bytes");
            string archive = SaveFileStorage.RestoreBackup(path, null);
            Assert.AreEqual("original damaged bytes", File.ReadAllText(archive));
            Assert.AreEqual(10, SaveFileStorage.Read(path, null).playSeconds);
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }

        [Test]
        public void UnsupportedBackupCannotReplacePrimary()
        {
            SaveFileStorage.Write(path, Fixture(10));
            var future = Fixture(20);
            future.game.version = GameSaveData.CurrentVersion + 1;
            File.WriteAllText(SaveFileStorage.BackupPath(path), JsonUtility.ToJson(future));
            string original = File.ReadAllText(path);
            Assert.Throws<FormatException>(() => SaveFileStorage.RestoreBackup(path, null));
            Assert.AreEqual(original, File.ReadAllText(path));
            Assert.AreEqual(2, Directory.GetFiles(folder).Length);
        }

        [Test]
        public void OversizedWriteLeavesBothSnapshotsUntouched()
        {
            SaveFileStorage.Write(path, Fixture(10));
            SaveFileStorage.Write(path, Fixture(20));
            var bad = Fixture(30);
            bad.savedAt = new string('x', SaveFileStorage.MaxSaveBytes);
            Assert.Throws<InvalidDataException>(() => SaveFileStorage.Write(path, bad));
            Assert.AreEqual(20, SaveFileStorage.Read(path, null).playSeconds);
            Assert.AreEqual(10, SaveFileStorage.Read(SaveFileStorage.BackupPath(path), null).playSeconds);
        }
    }
}
