using System;
using System.IO;
using System.Linq;
using CityHighways.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace CityHighways.Tests
{
    public class ProfileBackupTests
    {
        string folder, path;
        string[] Copies => Directory.GetFiles(folder, "book-*.snapshot", SearchOption.AllDirectories)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();

        [SetUp]
        public void Prepare()
        {
            folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            path = Path.Combine(folder, "profiles.json");
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(folder, true);

        static string Book(int wallet)
        {
            var book = new ProfileBook { active = "Owner" };
            book.profiles.Add(new PlayerProfile { name = "Owner", wallet = wallet });
            book.paidMatches.Add("match-" + wallet);
            return JsonUtility.ToJson(book, true);
        }

        [Test]
        public void RotationPreservesThreeVersionsWithoutDuplicates()
        {
            for (int i = 1; i <= 5; i++) ProfileBackups.Capture(path, Book(i));
            ProfileBackups.Capture(path, Book(5));
            Assert.AreEqual(3, Copies.Length);
            for (int i = 0; i < 3; i++)
                StringAssert.EndsWith(Book(i + 3), File.ReadAllText(Copies[i]));
        }

        [TestCase("{}")]
        [TestCase("{\"profiles\":[]}")]
        [TestCase("{\"profiles\":[")]
        public void DamagedPrimaryArchivedBeforeRecovery(string damaged)
        {
            ProfileBackups.Capture(path, Book(12));
            File.WriteAllText(path, damaged);
            var original = File.ReadAllBytes(path);
            var book = ProfileBackups.Load(path, out bool restored);
            Assert.IsTrue(restored);
            Assert.AreEqual(12, book.profiles.Single().wallet);
            Assert.IsTrue(Profiles.Paid(book, "match-12"));
            Assert.AreEqual(Book(12), File.ReadAllText(path));
            string archive = Directory.GetFiles(folder, "damaged-*.json", SearchOption.AllDirectories).Single();
            CollectionAssert.AreEqual(original, File.ReadAllBytes(archive));
        }

        [Test]
        public void MissingPrimarySkipsDamagedNewestBackup()
        {
            ProfileBackups.Capture(path, Book(3));
            ProfileBackups.Capture(path, Book(4));
            File.AppendAllText(Copies.Last(), "damage");
            Assert.AreEqual(3, ProfileBackups.Load(path, out bool restored).profiles.Single().wallet);
            Assert.IsTrue(restored);
        }

        [Test]
        public void ValidPrimaryAlwaysWins()
        {
            ProfileBackups.Capture(path, Book(4));
            File.WriteAllText(path, Book(7));
            Assert.AreEqual(7, ProfileBackups.Load(path, out bool restored).profiles.Single().wallet);
            Assert.IsFalse(restored);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidPendingBookCannotRollBackPaidMatch(bool hasBackup)
        {
            if (hasBackup) ProfileBackups.Capture(path, Book(4));
            File.WriteAllText(path, Book(9));
            var original = File.ReadAllBytes(path);
            MatchJournal.Stage(path, "{\"profiles\":[]}");

            for (int attempt = 0; attempt < 2; attempt++)
            {
                var book = ProfileBackups.Load(path, out bool restored);
                Assert.IsFalse(restored);
                Assert.AreEqual(9, book.profiles.Single().wallet);
                Assert.IsTrue(Profiles.Paid(book, "match-9"));
                CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            }
            Assert.IsEmpty(Directory.GetFiles(folder, "damaged-*.json", SearchOption.AllDirectories));
        }

        [Test]
        public void ValidPendingBookStillTakesPriorityOverValidPrimary()
        {
            File.WriteAllText(path, Book(4));
            MatchJournal.Stage(path, Book(9));
            var book = ProfileBackups.Load(path, out bool restored);
            Assert.IsFalse(restored);
            Assert.AreEqual(9, book.profiles.Single().wallet);
            Assert.IsTrue(Profiles.Paid(book, "match-9"));
        }

        [Test]
        public void MatchingPendingMatchSurvivesPrimaryLoss()
        {
            File.WriteAllText(path, Book(4));
            ProfileBackups.Capture(path, Book(4));
            MatchJournal.Stage(path, Book(9));
            File.Delete(path);
            var book = ProfileBackups.Load(path, out bool restored);
            Assert.IsTrue(restored);
            Assert.AreEqual(9, book.profiles.Single().wallet);
            Assert.IsTrue(Profiles.Paid(book, "match-9"));
        }

        [Test]
        public void NoUsableVersionLeavesOriginalUntouched()
        {
            File.WriteAllText(path, "{}");
            ProfileBackups.Capture(path, Book(1));
            File.WriteAllText(Copies.Single(), "broken");
            Assert.Throws<InvalidDataException>(() => ProfileBackups.Load(path, out _));
            Assert.AreEqual("{}", File.ReadAllText(path));
        }

        [Test]
        public void FirstRunDoesNotReportRecovery()
        {
            var book = ProfileBackups.Load(path, out bool restored);
            Assert.IsFalse(restored);
            Assert.IsEmpty(book.profiles);
            Assert.IsFalse(File.Exists(path));
        }
    }
}
