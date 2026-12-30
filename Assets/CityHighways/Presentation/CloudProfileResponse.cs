using System.Collections.Generic;
using UnityEngine;
using Fields = System.Collections.Generic.Dictionary<string, object>;

namespace CityHighways.Presentation
{
    // JsonUtility cannot distinguish a missing amount from an explicit zero.
    // Decode the success envelope before touching the local profile or receipts.
    internal static class CloudProfileResponse
    {
        internal const int MaxCharacters = 512 * 1024;
        // The server acknowledges only Number.isSafeInteger identifiers.
        const long MaxId = 9007199254740991L;

        internal static bool TryRead(string json, out CloudProfiles.SyncResponse response)
        {
            response = null;
            if (!SocialReportAck.TryReadRoot(json, MaxCharacters, out var root, 8192) ||
                root.ContainsKey("error") ||
                !root.TryGetValue("id", out var rawId) || !(rawId is string id) ||
                !root.TryGetValue("platformUserId", out var rawOwner) || !(rawOwner is string owner) ||
                !root.TryGetValue("revision", out var rawRevision) || !(rawRevision is string revision) ||
                !root.TryGetValue("verified", out var rawVerified) || !(rawVerified is bool verified) ||
                !root.TryGetValue("banned", out var rawBanned) || !(rawBanned is bool banned) ||
                !root.TryGetValue("repeated", out var rawRepeated) || !(rawRepeated is bool repeated) ||
                !root.TryGetValue("unchanged", out var rawUnchanged) || !(rawUnchanged is bool unchanged) ||
                !OptionalText(root, "banReason", out var reason) ||
                !root.TryGetValue("actions", out var rawActions) || !(rawActions is List<object> actions) ||
                !ReadReceipts(root, out var receipts)) return false;

            var batch = new CloudProfiles.AdminAction[actions.Count];
            for (int i = 0; i < batch.Length; i++)
            {
                if (!(actions[i] is Fields fields) ||
                    !fields.TryGetValue("id", out var number) || !SocialReportAck.ReadLong(number, 1, MaxId, out long actionId) ||
                    !fields.TryGetValue("kind", out var rawKind) || !(rawKind is string kind) ||
                    !OptionalText(fields, "item", out var item) || !OptionalText(fields, "note", out var note))
                    return false;

                fields.TryGetValue("amount", out var value);
                int amount = 0;
                if ((kind == "grant_influence" || kind == "set_wallet" || value != null) &&
                    !SocialReportAck.ReadInt(value, int.MinValue, int.MaxValue, out amount)) return false;
                batch[i] = new CloudProfiles.AdminAction
                {
                    id = actionId, kind = kind, amount = amount, item = item, note = note
                };
            }

            response = new CloudProfiles.SyncResponse
            {
                id = id, platformUserId = owner, revision = revision, verified = verified,
                banned = banned, banReason = reason, repeated = repeated, unchanged = unchanged,
                actions = batch, acknowledged = receipts
            };
            return true;
        }

        static bool ValidRecord(Fields fields) =>
            fields.TryGetValue("games", out var games) && SocialReportAck.ReadInt(games, 0, int.MaxValue, out int played) &&
            fields.TryGetValue("wins", out var wins) && SocialReportAck.ReadInt(wins, 0, played, out _);

        // A conflict can replace the whole profile. Inspect the original JSON
        // before Unity fills omitted counters with zero or skips unfamiliar data.
        internal static bool TryReadConflict(string json, out CloudProfiles.SyncResponse conflict) =>
            TryReadSnapshot(json, false, out conflict);

        internal static bool TryReadReview(string json, string owner, out PlayerProfile remote)
        {
            remote = null;
            if (!TryReadSnapshot(json, true, out var response) || response.platformUserId != owner) return false;
            remote = response.remote;
            return true;
        }

        static bool TryReadSnapshot(string json, bool review, out CloudProfiles.SyncResponse conflict)
        {
            conflict = null;
            if (!SocialReportAck.TryReadRoot(json, MaxCharacters, out var root, 8192) ||
                (review ? root.ContainsKey("error") || root.ContainsKey("actions") || root.ContainsKey("acknowledged") ||
                    !root.TryGetValue("action", out var action) || !Equals(action, "review") :
                    !root.TryGetValue("error", out var error) || !Equals(error, "profile_conflict")) ||
                !root.TryGetValue("verified", out var verified) || !Equals(verified, true) ||
                !root.TryGetValue("platformUserId", out var user) || !(user is string owner) ||
                !SocialReportOutbox.ValidOwner(owner) ||
                !root.TryGetValue("id", out var id) || !Equals(id, "steam:" + owner) ||
                !root.TryGetValue("remote", out var raw) || !(raw is Fields fields) ||
                !fields.TryGetValue("steamId", out var steam) || !Equals(steam, owner) ||
                !fields.TryGetValue("cloudRevision", out var revision) || !(revision is string version) ||
                !System.Guid.TryParseExact(version, "N", out _) || version != version.ToLowerInvariant() ||
                !fields.TryGetValue("pendingCloudRevision", out var pending) || !Equals(pending, "") ||
                !Counters(fields, "wallet", "earnedTotal") || !ValidRecord(fields) ||
                !Collections(fields)) return false;

            try
            {
                var decoded = JsonUtility.FromJson<CloudProfiles.SyncResponse>(json);
                if (decoded == null || (!review && decoded.error != "profile_conflict") || decoded.platformUserId != owner ||
                    !CloudProfiles.ValidSnapshot(decoded.remote, owner) ||
                    !SocialReportAck.TryReadRoot(JsonUtility.ToJson(decoded.remote), MaxCharacters, out var restored, 8192) ||
                    !Preserved(fields, restored)) return false;
                conflict = decoded;
                return true;
            }
            catch (System.ArgumentException) { return false; }
        }

        static bool Counters(Fields fields, params string[] names)
        {
            foreach (string key in names)
                if (!fields.TryGetValue(key, out var value) ||
                    !SocialReportAck.ReadInt(value, 0, int.MaxValue, out _)) return false;
            return true;
        }

        static bool TextList(object value) =>
            value is List<object> entries && entries.TrueForAll(entry => entry is string);

        static bool Collections(Fields fields)
        {
            foreach (string key in new[] { "owned", "achievements", "marks", "masteryDone" })
                if (!fields.TryGetValue(key, out var raw) || !TextList(raw)) return false;

            // Legacy profiles may lack cosmetic lists. Reject malformed entries
            // when supplied, even if JsonUtility would coerce or skip them.
            foreach (string key in new[] { "citizenPresets", "favoriteCitizens", "citizenPaints" })
                if (fields.TryGetValue(key, out var optional) && !TextList(optional)) return false;
            foreach (string key in new[] { "dailyTotal", "containersOpened" })
                if (fields.TryGetValue(key, out var count) &&
                    !SocialReportAck.ReadInt(count, 0, int.MaxValue, out _)) return false;

            if (!fields.TryGetValue("appliedActions", out var ids) || !(ids is List<object> receipts) ||
                !fields.TryGetValue("history", out var entries) || !(entries is List<object> history) ||
                !fields.TryGetValue("characterProgress", out var stats) || !(stats is List<object> roles)) return false;
            var seen = new HashSet<long>();
            foreach (var value in receipts)
                if (!SocialReportAck.ReadLong(value, 1, MaxId, out long action) || !seen.Add(action)) return false;
            foreach (var entry in history)
                if (!(entry is Fields row) || !row.TryGetValue("amount", out var amount) ||
                    !SocialReportAck.ReadInt(amount, int.MinValue, int.MaxValue, out _) ||
                    !row.TryGetValue("source", out var source) || !(source is string) ||
                    (row.TryGetValue("note", out var note) && !(note is string)) ||
                    !row.TryGetValue("time", out var time) || !(time is string)) return false;
            foreach (var item in roles)
                if (!(item is Fields role) || !role.TryGetValue("kind", out var kind) ||
                    !(kind is string name) || string.IsNullOrWhiteSpace(name) ||
                    !ValidRecord(role) ||
                    !role.TryGetValue("metric", out var metric) ||
                    !SocialReportAck.ReadInt(metric, int.MinValue, int.MaxValue, out _)) return false;
            return true;
        }

        // Older profiles can omit optional fields. Every field actually sent
        // must survive conversion, including nested transactions and long ids.
        static bool Preserved(object source, object decoded)
        {
            if (source is Fields fields && decoded is Fields copy)
            {
                foreach (var field in fields)
                    if (!copy.TryGetValue(field.Key, out var value) || !Preserved(field.Value, value)) return false;
                return true;
            }
            if (source is List<object> list && decoded is List<object> other)
            {
                if (list.Count != other.Count) return false;
                for (int i = 0; i < list.Count; i++)
                    if (!Preserved(list[i], other[i])) return false;
                return true;
            }
            if (SocialReportAck.ReadLong(source, long.MinValue, long.MaxValue, out long number))
                return SocialReportAck.ReadLong(decoded, long.MinValue, long.MaxValue, out long actual) && number == actual;
            return source != null && source.Equals(decoded);
        }

        static bool OptionalText(Fields fields, string name, out string text)
        {
            fields.TryGetValue(name, out var value);
            text = value as string;
            return value == null || text != null;
        }

        static bool ReadReceipts(Fields root, out long[] receipts)
        {
            receipts = null;
            // Legacy servers omit this field. Never infer delivery from an empty action list.
            if (!root.TryGetValue("acknowledged", out var raw) || raw == null) return true;
            if (!(raw is List<object> ids) || ids.Count > CloudActionReceipts.BatchSize) return false;
            var seen = new HashSet<long>();
            receipts = new long[ids.Count];
            for (int i = 0; i < receipts.Length; i++)
                if (!SocialReportAck.ReadLong(ids[i], 1, MaxId, out receipts[i]) || !seen.Add(receipts[i]))
                    return false;
            return true;
        }
    }
}
