using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CityHighways.Presentation
{
    // Keep a complete post-match snapshot until the profile replacement succeeds.
    internal static class MatchJournal
    {
        internal static string Fingerprint(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }

        static string Existing(string path)
        {
            try { return File.ReadAllText(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        static string Base(string json) => json == null ? "absent" : Fingerprint(json);

        internal static void Stage(string path, string json)
        {
            ReplayStorageIO.WriteAtomic(path + ".match",
                Base(Existing(path)) + "\n" + Fingerprint(json) + "\n" + json);
        }

        internal static string Read(string path) => Read(path, out _);

        internal static string Read(string path, out string primary)
        {
            primary = null;
            string pending = Existing(path + ".match");
            if (pending == null) return File.ReadAllText(path);
            var parts = pending.Split(new[] { '\n' }, 3);
            string current = Existing(path);
            primary = current;
            if (parts.Length != 3 || parts[1] != Fingerprint(parts[2]))
            {
                if (current != null) return current;
                throw new InvalidDataException("Damaged pending match snapshot.");
            }
            if (current == parts[2] || Base(current) == parts[0]) return parts[2];
            // Never replace a different profile with a stale snapshot.
            if (current != null) return current;
            throw new InvalidDataException("Missing original profile for pending match.");
        }

        internal static void Clear(string path)
        {
            try { File.Delete(path + ".match"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
