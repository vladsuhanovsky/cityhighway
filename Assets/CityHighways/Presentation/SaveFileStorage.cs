using System;
using System.IO;
using System.Linq;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Bounded Classic/campaign save I/O. Backup is explicit recovery
    /// material, never silently loaded instead of the primary file.</summary>
    public static class SaveFileStorage
    {
        public const int MaxSaveBytes = 16 * 1024 * 1024;
        public static string BackupPath(string path) => path + ".bak";

        public static SaveFile Read(string path, string owner)
        {
            if (!File.Exists(path)) return null;
            return Parse(ReplayStorageIO.ReadBoundedUtf8(path, MaxSaveBytes), owner);
        }

        static SaveFile Parse(string json, string owner)
        {
            var file = JsonUtility.FromJson<SaveFile>(json);
            if (file == null || file.game == null || file.setup == null || file.setup.players == null ||
                file.game.players == null || file.game.players.Length < 2 ||
                file.setup.players.Count != file.game.players.Length ||
                file.setup.players.Any(p => p == null) || file.game.players.Any(p => p == null))
                return null;
            if (owner == null ? file.setup.IsCampaign :
                !CampaignStorage.ValidOwner(owner) || !file.setup.IsCampaign ||
                file.setup.campaignOwner != owner || CampaignCatalog.Find(file.setup.campaignMission) == null)
                return null;
            return file;
        }

        public static void Write(string path, SaveFile file)
        {
            if (file?.setup == null || file.game == null) throw new ArgumentException("Missing save data.");
            string owner = file.setup.IsCampaign ? file.setup.campaignOwner : null;
            string json = JsonUtility.ToJson(file);
            ReplayStorageIO.RequireUtf8Size(json, MaxSaveBytes);
            if (Parse(json, owner) == null) throw new InvalidDataException("Invalid save scope.");

            // Only rotate a readable, scope-matching supported snapshot into the backup.
            // A damaged or newer primary must not replace an existing useful backup.
            string previous = null;
            if (File.Exists(path))
            {
                try
                {
                    string raw = ReplayStorageIO.ReadBoundedUtf8(path, MaxSaveBytes);
                    var candidate = Parse(raw, owner);
                    if (candidate != null && candidate.game.version >= GameSaveData.OldestSupportedVersion &&
                        candidate.game.version <= GameSaveData.CurrentVersion)
                        previous = raw;
                }
                catch (ArgumentException) { /* Invalid JSON or UTF-8. */ }
                catch (InvalidDataException) { /* Oversized file. */ }
            }
            if (previous != null) ReplayStorageIO.WriteAtomic(BackupPath(path), previous);
            ReplayStorageIO.WriteAtomic(path, json);
        }

        /// <summary>Explicit opt-in recovery. Validate the backup against the
        /// current map before changing anything; archive original bytes first.
        /// Returns the archive path, or null when no primary existed.</summary>
        public static string RestoreBackup(string path, string owner)
        {
            string raw = ReplayStorageIO.ReadBoundedUtf8(BackupPath(path), MaxSaveBytes);
            return RestoreValidated(path, owner, raw, null);
        }

        internal sealed class Recovery
        {
            readonly string _path, _backup, _primary, _owner;
            internal readonly SaveFile Preview;

            internal static string Stamp(string path)
            {
                if (!File.Exists(path)) return null;
                using (var stream = File.OpenRead(path))
                using (var hash = System.Security.Cryptography.SHA256.Create())
                {
                    if (stream.Length > MaxSaveBytes) throw new InvalidDataException("Save too large.");
                    return Convert.ToBase64String(hash.ComputeHash(stream));
                }
            }

            internal Recovery(string path, string owner = null)
            {
                _owner = owner;
                _path = path;
                _primary = Stamp(path);
                _backup = ReplayStorageIO.ReadBoundedUtf8(BackupPath(path), MaxSaveBytes);
                Preview = Parse(_backup, owner);
                if (Preview == null || !SaveSystem.AllowsCheckpoint(Preview.setup) ||
                    Preview.game.version < GameSaveData.OldestSupportedVersion ||
                    Preview.game.version > GameSaveData.CurrentVersion)
                    throw new InvalidDataException("Unsupported backup.");
            }

            internal string Apply(Func<string, bool> paid)
            {
                if (_owner != null) throw new InvalidDataException("Expected an ordinary save.");
                return ApplyChecked(file => !paid(file.MatchKey));
            }

            internal string ApplyCampaign(string activeOwner, int completed)
            {
                if (_owner == null || _owner != activeOwner)
                    throw new InvalidDataException("Campaign profile changed.");
                return ApplyChecked(file => CampaignMenuPolicy.CanResume(file, _owner, activeOwner, completed));
            }

            string ApplyChecked(Func<SaveFile, bool> allowed)
            {
                return RestoreValidated(_path, _owner, _backup, file =>
                {
                    if (!allowed(file) || Stamp(_path) != _primary ||
                        ReplayStorageIO.ReadBoundedUtf8(BackupPath(_path), MaxSaveBytes) != _backup)
                        throw new InvalidDataException("Save changed or already settled.");
                });
            }
        }

        static string RestoreValidated(string path, string owner, string raw, Action<SaveFile> guard)
        {
            var file = Parse(raw, owner);
            if (file == null) throw new InvalidDataException("Backup has an invalid save scope or shape.");
            // Do not publish any replay results or touch profiles: this is a local model load.
            Game.Load(CityHighwaysApp.LoadMap(file.setup.mapResourcePath), file.game);
            guard?.Invoke(file);
            string archive = null;
            if (File.Exists(path))
            {
                archive = path + ".before-restore-" + Guid.NewGuid().ToString("N");
                File.Copy(path, archive, false);
            }
            ReplayStorageIO.WriteAtomic(path, raw);
            return archive;
        }

        // Pin both files while the player reads the confirmation. An empty
        // slot or a newly created backup is also a change of state.
        internal sealed class CampaignSlot
        {
            readonly string _path, _owner, _primary, _backup;
            internal CampaignSlot(string path, string owner)
            {
                if (!CampaignStorage.ValidOwner(owner)) throw new InvalidDataException("Invalid owner.");
                _path = path;
                _owner = owner;
                _primary = Revision(path);
                _backup = Revision(BackupPath(path));
            }

            // Oversized files cannot be loaded, but must remain explicitly disposable.
            static string Revision(string path)
            {
                var info = new FileInfo(path);
                return info.Exists && info.Length > MaxSaveBytes
                    ? "oversize:" + info.Length + ":" + info.LastWriteTimeUtc.Ticks
                    : Recovery.Stamp(path);
            }

            internal bool Current(string activeOwner) => activeOwner == _owner &&
                _primary == Revision(_path) && _backup == Revision(BackupPath(_path));

            internal void Discard(string activeOwner)
            {
                if (!Current(activeOwner)) throw new InvalidDataException("Campaign checkpoint changed.");
                Delete(_path);
            }
        }

        /// <summary>Explicit discard or normal end-of-game cleanup, never on load failure.</summary>
        public static void Delete(string path)
        {
            string backup = BackupPath(path);
            if (File.Exists(backup)) File.Delete(backup);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
