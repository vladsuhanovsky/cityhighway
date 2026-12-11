using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    // Private local storage format, not a cloud protocol or public replay.
    [Serializable]
    public sealed class MagnateStoredSession
    {
        public string owner, savedUtc;
        public float playSeconds;
        public int botRandomVersion, botDraws;
        // A preview/practice session must never be treated as a rewarded match.
        public bool practice;
        public MagnateCommandCheckpoint checkpoint;
    }

    public sealed class MagnateLoadedSession
    {
        public MagnateStoredSession Data { get; }
        public LogisticsGame Game { get; }
        public MagnateBotRandom BotRandom { get; }
        internal MagnateLoadedSession(MagnateStoredSession data, LogisticsGame game)
        {
            Data = data;
            Game = game;
            BotRandom = new MagnateBotRandom(data.botDraws);
        }
    }

    /// <summary>
    /// Single-owner local checkpoint slot. Only fully reconstructed snapshots
    /// are eligible for writing or rotation. Recovery is explicit and archives
    /// the previous bytes. Does not read/write Classic saves, profile rewards,
    /// or global settings. Intended for a single local game thread.
    /// </summary>
    public static class MagnateCheckpointStorage
    {
        public const int Version = 1, MaxBytes = 8 * 1024 * 1024;
        public const float MaxPlaySeconds = 604800f;

        [Serializable]
        sealed class Envelope
        {
            public int version;
            public string payload, sha256;
        }

        static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(new UTF8Encoding(false, true).GetBytes(value)))
                    .Replace("-", "").ToLowerInvariant();
        }

        static void RequireOwner(string owner)
        {
            if (!CampaignStorage.ValidOwner(owner)) throw new ArgumentException("Invalid Magnate owner.", nameof(owner));
        }

        // Separate directory and hashed profile key; no user-controlled path segment.
        public static string PathFor(string root, string owner)
        {
            RequireOwner(owner);
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("Missing storage root.", nameof(root));
            return Path.Combine(root, "magnate", Hash(owner), "checkpoint.json");
        }

        public static string BackupPath(string path) => path + ".bak";

        static void RequireScopedPath(string path, string owner)
        {
            RequireOwner(owner);
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Missing checkpoint path.", nameof(path));
            string full = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(full);
            string parent = Path.GetDirectoryName(folder);
            if (Path.GetFileName(full) != "checkpoint.json" || Path.GetFileName(folder) != Hash(owner) ||
                Path.GetFileName(parent) != "magnate")
                throw new InvalidDataException("Checkpoint path is outside the owner's Magnate slot.");
        }

        public static MagnateStoredSession Capture(string owner, LogisticsGame game, MagnateBotRandom botRandom,
            float playSeconds, bool practice)
        {
            RequireOwner(owner);
            if (game == null || botRandom == null) throw new ArgumentNullException(game == null ? nameof(game) : nameof(botRandom));
            if (game.Phase == MagnatePhase.GameOver) throw new InvalidOperationException("Finished matches are not resumable.");
            var session = new MagnateStoredSession
            {
                owner = owner, savedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                playSeconds = playSeconds, practice = practice,
                botRandomVersion = MagnateBotRandom.Version, botDraws = botRandom.Draws,
                checkpoint = game.CaptureCommandCheckpoint()
            };
            ValidateMetadata(session, owner);
            return session;
        }

        static void ValidateMetadata(MagnateStoredSession session, string owner)
        {
            if (session == null || !string.Equals(session.owner, owner, StringComparison.Ordinal) ||
                session.checkpoint == null || session.botRandomVersion != MagnateBotRandom.Version ||
                session.botDraws < 0 || session.botDraws > MagnateBotRandom.MaxDraws ||
                float.IsNaN(session.playSeconds) || float.IsInfinity(session.playSeconds) ||
                session.playSeconds < 0f || session.playSeconds > MaxPlaySeconds ||
                !DateTime.TryParseExact(session.savedUtc, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var saved) || saved.Kind != DateTimeKind.Utc)
                throw new InvalidDataException("Invalid Magnate session scope or metadata.");
        }

        // Strict grammar and canonical serializer output are both required.
        // This rejects duplicates, omitted/defaulted fields, unknown fields,
        // incompatible versions, wrong primitive types and trailing garbage.
        // Same-version local format only; handwritten JSON is not supported.
        static T ParseCanonical<T>(string json, int maxArrayMembers) where T : class
        {
            if (!SocialReportAck.TryReadRoot(json, MaxBytes, out var fields, maxArrayMembers))
                throw new InvalidDataException("Malformed Magnate JSON.");
            if (typeof(T) == typeof(Envelope) &&
                (fields.Count != 3 || !fields.TryGetValue("version", out var version) ||
                 !SocialReportAck.ReadInt(version, Version, Version, out _) ||
                 !fields.TryGetValue("payload", out var payload) || !(payload is string) ||
                 !fields.TryGetValue("sha256", out var hash) || !(hash is string)))
                throw new InvalidDataException("Invalid Magnate envelope fields.");
            if (typeof(T) == typeof(MagnateStoredSession) &&
                (fields.Count != 7 || !fields.TryGetValue("practice", out var practice) || !(practice is bool) ||
                 !fields.TryGetValue("owner", out var owner) || !(owner is string) ||
                 !fields.TryGetValue("savedUtc", out var saved) || !(saved is string) ||
                 !fields.TryGetValue("botRandomVersion", out var rngVersion) ||
                 !SocialReportAck.ReadInt(rngVersion, MagnateBotRandom.Version, MagnateBotRandom.Version, out _) ||
                 !fields.TryGetValue("botDraws", out var draws) ||
                 !SocialReportAck.ReadInt(draws, 0, MagnateBotRandom.MaxDraws, out _) ||
                 !fields.TryGetValue("checkpoint", out var checkpoint) ||
                 !(checkpoint is System.Collections.Generic.Dictionary<string, object>) ||
                 !fields.ContainsKey("playSeconds")))
                throw new InvalidDataException("Invalid Magnate session fields.");
            T result;
            try { result = JsonUtility.FromJson<T>(json); }
            catch (ArgumentException ex) { throw new InvalidDataException("Invalid Magnate JSON.", ex); }
            if (result == null || !string.Equals(JsonUtility.ToJson(result), json, StringComparison.Ordinal))
                throw new InvalidDataException("Noncanonical or unsupported Magnate JSON.");
            return result;
        }

        static MagnateLoadedSession Decode(string json, string owner)
        {
            RequireOwner(owner);
            ReplayStorageIO.RequireUtf8Size(json, MaxBytes);
            var envelope = ParseCanonical<Envelope>(json, 256);
            if (envelope.version != Version || string.IsNullOrEmpty(envelope.payload) ||
                !string.Equals(envelope.sha256, Hash(envelope.payload), StringComparison.Ordinal))
                throw new InvalidDataException("Unsupported or damaged Magnate envelope.");
            var data = ParseCanonical<MagnateStoredSession>(envelope.payload, MagnateCommandCheckpoint.MaxCommands);
            ValidateMetadata(data, owner);
            var game = LogisticsGame.RestoreCommandCheckpoint(data.checkpoint);
            if (game.Phase == MagnatePhase.GameOver)
                throw new InvalidDataException("Finished match is not a resumable checkpoint.");
            return new MagnateLoadedSession(data, game);
        }

        static MagnateLoadedSession ReadFile(string path, string owner)
        {
            if (!File.Exists(path)) return null;
            return Decode(ReplayStorageIO.ReadBoundedUtf8(path, MaxBytes), owner);
        }

        public static MagnateLoadedSession Read(string path, string owner)
        {
            RequireScopedPath(path, owner);
            return ReadFile(path, owner);
        }

        public static MagnateLoadedSession ReadBackup(string path, string owner)
        {
            RequireScopedPath(path, owner);
            return ReadFile(BackupPath(path), owner);
        }

        public static void Write(string path, string owner, MagnateStoredSession session)
        {
            RequireScopedPath(path, owner);
            ValidateMetadata(session, owner);
            var payload = JsonUtility.ToJson(session);
            ReplayStorageIO.RequireUtf8Size(payload, MaxBytes);
            var json = JsonUtility.ToJson(new Envelope { version = Version, payload = payload, sha256 = Hash(payload) });
            // Validate actual serialized bytes and reconstruct before touching either file.
            var candidate = Decode(json, owner);
            if (File.Exists(path))
            {
                var old = ReplayStorageIO.ReadBoundedUtf8(path, MaxBytes);
                var previous = Decode(old, owner);
                if (previous.Game.ReportRunId != candidate.Game.ReportRunId ||
                    previous.Data.practice != candidate.Data.practice)
                    throw new InvalidDataException("Different match in slot; explicit discard required.");
                // An older checkpoint or divergent history must not replace a later one.
                var before = previous.Data.checkpoint;
                var after = candidate.Data.checkpoint;
                if (after.commands.Length < before.commands.Length || candidate.Data.botDraws < previous.Data.botDraws ||
                    candidate.Data.playSeconds < previous.Data.playSeconds ||
                    before.initialFingerprint != after.initialFingerprint || before.simulationSeed != after.simulationSeed)
                    throw new InvalidDataException("Checkpoint would rewind the slot.");
                for (int i = 0; i < before.commands.Length; i++)
                    if (JsonUtility.ToJson(before.commands[i]) != JsonUtility.ToJson(after.commands[i]))
                        throw new InvalidDataException("Checkpoint history diverges.");
                ReplayStorageIO.WriteAtomic(BackupPath(path), old);
            }
            else if (File.Exists(BackupPath(path)))
                throw new InvalidDataException("Recover or discard the existing backup first.");
            ReplayStorageIO.WriteAtomic(path, json);
        }

        // Never auto-load a backup or overwrite it with a damaged primary.
        // Archive original bytes before replacing primary; if replacement fails,
        // both the original and the validated backup are still available.
        public static string RestoreBackup(string path, string owner)
        {
            RequireScopedPath(path, owner);
            string raw = ReplayStorageIO.ReadBoundedUtf8(BackupPath(path), MaxBytes);
            Decode(raw, owner);
            string archive = null;
            if (File.Exists(path))
            {
                // Do not copy arbitrarily large corrupt data on recovery.
                if (new FileInfo(path).Length > MaxBytes)
                    throw new InvalidDataException("Primary exceeds archive limit; explicit discard required.");
                archive = path + ".before-restore-" + Guid.NewGuid().ToString("N");
                File.Copy(path, archive, false);
            }
            ReplayStorageIO.WriteAtomic(path, raw);
            return archive;
        }

        // Explicit discard only, limited to the requested owner's scoped slot.
        // No public UI is wired yet. Does not remove archived recovery files.
        public static void Discard(string root, string owner)
        {
            string path = PathFor(root, owner);
            if (File.Exists(BackupPath(path))) File.Delete(BackupPath(path));
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
