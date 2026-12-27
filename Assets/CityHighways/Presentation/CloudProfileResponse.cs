using System.Collections.Generic;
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
