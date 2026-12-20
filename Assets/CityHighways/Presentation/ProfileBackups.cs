using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    internal static class ProfileBackups
    {
        static string Folder(string path) => Path.Combine(Path.GetDirectoryName(path), "profile-backups", "rolling");

        static string[] Copies(string path)
        {
            try
            {
                return Directory.GetFiles(Folder(path), "book-*.snapshot")
                    .Where(file => Path.GetFileNameWithoutExtension(file).Length == 24 &&
                        long.TryParse(Path.GetFileNameWithoutExtension(file).Substring(5), out _))
                    .OrderByDescending(file => file, StringComparer.Ordinal).ToArray();
            }
            catch (DirectoryNotFoundException) { return Array.Empty<string>(); }
        }

        static ProfileBook Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.Contains("\"profiles\"")) return null;
            ProfileBook book;
            try { book = JsonUtility.FromJson<ProfileBook>(json); }
            catch (ArgumentException) { return null; }
            if (book?.profiles == null || book.profiles.Count == 0 ||
                book.profiles.Any(p => p == null || string.IsNullOrWhiteSpace(p.name))) return null;
            return book;
        }

        static string Snapshot(string file)
        {
            string raw = File.ReadAllText(file);
            int split = raw.IndexOf('\n');
            if (split != 64) return null;
            string json = raw.Substring(split + 1);
            return raw.Substring(0, split) == MatchJournal.Fingerprint(json) ? json : null;
        }

        internal static void Capture(string path, string json)
        {
            if (Parse(json) == null) throw new InvalidDataException("Invalid profile snapshot.");
            var files = Copies(path);
            if (files.Length > 0 && Snapshot(files[0]) == json) return;
            long sequence = files.Length == 0 ? 1 :
                checked(long.Parse(Path.GetFileNameWithoutExtension(files[0]).Substring(5)) + 1);
            string file = Path.Combine(Folder(path), "book-" + sequence.ToString("D19") + ".snapshot");
            ReplayStorageIO.WriteAtomic(file, MatchJournal.Fingerprint(json) + "\n" + json);
            if (Snapshot(file) != json) throw new IOException("Profile backup verification failed.");
            foreach (var old in files.Skip(2)) File.Delete(old);
        }

        internal static ProfileBook Load(string path, out bool restored)
        {
            restored = false;
            bool missing = false;
            ProfileBook current = null;
            try
            {
                string candidate = MatchJournal.Read(path, out string primary);
                current = Parse(candidate);
                // A matching checksum does not guarantee a usable profile.
                // Never roll a valid primary back to a snapshot because of a bad journal.
                if (current == null && candidate != primary) current = Parse(primary);
            }
            catch (FileNotFoundException) { missing = true; }
            catch (DirectoryNotFoundException) { missing = true; }
            catch (InvalidDataException) { }
            if (current != null) return current;

            var files = Copies(path);
            foreach (string file in files)
            {
                string json = Snapshot(file);
                var book = Parse(json);
                if (book == null) continue;
                if (File.Exists(path))
                {
                    string archive = Path.Combine(Folder(path), "damaged-" + Guid.NewGuid().ToString("N") + ".json");
                    File.Copy(path, archive, false);
                }
                ReplayStorageIO.WriteAtomic(path, json);
                restored = true;
                return Parse(MatchJournal.Read(path)) ?? book;
            }
            if (missing && files.Length == 0) return new ProfileBook();
            throw new InvalidDataException("No valid profile or backup.");
        }
    }
}
