using System;
using System.IO;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class MatchJournalTests
    {
        string folder, path;

        [SetUp]
        public void Prepare()
        {
            folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            path = Path.Combine(folder, "profiles.json");
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(folder, true);

        [TestCase(false)]
        [TestCase(true)]
        public void CrashBeforeProfileReplacementKeepsRewardAndReceiptTogether(bool existing)
        {
            var book = new ProfileBook();
            book.profiles.Add(new PlayerProfile { wallet = 10 });
            if (existing) File.WriteAllText(path, JsonUtility.ToJson(book));
            book.profiles[0].wallet += 5;
            book.paidMatches.Add("match-A");
            MatchJournal.Stage(path, JsonUtility.ToJson(book));
            var restored = JsonUtility.FromJson<ProfileBook>(MatchJournal.Read(path));
            Assert.AreEqual(15, restored.profiles[0].wallet);
            Assert.IsTrue(Profiles.Paid(restored, "match-A"));
            Assert.IsFalse(Profiles.Paid(restored, "match-B"));
            Assert.AreEqual(existing, File.Exists(path));
        }

        [Test]
        public void CrashAfterReplacementDoesNotReplayOrReplaceNewerProgress()
        {
            File.WriteAllText(path, "before");
            MatchJournal.Stage(path, "after");
            ReplayStorageIO.WriteAtomic(path, "after");
            Assert.AreEqual("after", MatchJournal.Read(path));
            ReplayStorageIO.WriteAtomic(path, "newer");
            Assert.AreEqual("newer", MatchJournal.Read(path));
            MatchJournal.Clear(path);
            Assert.AreEqual("newer", MatchJournal.Read(path));
        }

        [Test]
        public void TruncatedJournalCannotReplaceProfile()
        {
            File.WriteAllText(path, "original");
            MatchJournal.Stage(path, "reward");
            File.AppendAllText(path + ".match", "damage");
            Assert.AreEqual("original", MatchJournal.Read(path));
            Assert.AreEqual("original", File.ReadAllText(path));
        }

        [Test]
        public void SavedMatchKeySurvivesSerialization()
        {
            var save = new SaveFile { matchId = Guid.NewGuid().ToString("N") };
            var restored = JsonUtility.FromJson<SaveFile>(JsonUtility.ToJson(save));
            Assert.AreEqual(save.matchId, restored.MatchKey);
        }

        [Test]
        public void LegacyBookWithoutReceiptsRemainsReadable()
        {
            var book = JsonUtility.FromJson<ProfileBook>("{\"profiles\":[{\"name\":\"Owner\"}]}");
            Assert.IsFalse(Profiles.Paid(book, "new-match"));
        }
    }
}
