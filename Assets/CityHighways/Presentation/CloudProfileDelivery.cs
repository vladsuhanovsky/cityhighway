using System;
using System.Collections.Generic;
using System.Linq;
using static CityHighways.Presentation.CampaignText;

namespace CityHighways.Presentation
{
    // One server response is one local save. Stage only the fields affected by
    // this protocol so gameplay and UI references to the live profile survive.
    internal static class CloudProfileDelivery
    {
        internal enum Result { Invalid, StorageFailed, Saved, FollowUp }

        static void CopyFields(PlayerProfile from, PlayerProfile to)
        {
            to.cloudRevision = from.cloudRevision;
            to.pendingCloudRevision = from.pendingCloudRevision;
            to.cloudBanned = from.cloudBanned;
            to.cloudBanReason = from.cloudBanReason;
            to.appliedActions = from.appliedActions;
            to.owned = from.owned;
            to.history = from.history;
            to.wallet = from.wallet;
            to.earnedTotal = from.earnedTotal;
            to.emblem = from.emblem;
            to.frame = from.frame;
            to.title = from.title;
            to.outfit = from.outfit;
        }

        static bool ValidActions(CloudProfiles.AdminAction[] actions)
        {
            if (actions == null) return false;
            var ids = new HashSet<long>();
            foreach (var action in actions)
            {
                if (action == null || action.id <= 0 || !ids.Add(action.id)) return false;
                switch (action.kind)
                {
                    case "grant_item":
                    case "revoke_item":
                        if (string.IsNullOrWhiteSpace(action.item)) return false;
                        break;
                    case "grant_influence":
                    case "set_wallet":
                    case "message":
                        break;
                    default: return false;
                }
            }
            return true;
        }

        internal static Result Commit(PlayerProfile profile, CloudProfiles.SyncResponse response,
            string owner, string revision, long[] sent, Func<bool> persist, List<string> notifications)
        {
            if (profile == null || response == null || !string.IsNullOrEmpty(response.error) ||
                string.IsNullOrEmpty(owner) || profile.steamId != owner || response.platformUserId != owner ||
                response.id != "steam:" + owner || !Guid.TryParseExact(revision, "N", out _) ||
                revision != profile.pendingCloudRevision || response.revision != revision ||
                revision == profile.cloudRevision ||
                (response.unchanged && (response.repeated || !Guid.TryParseExact(profile.cloudRevision, "N", out _))) ||
                !ValidActions(response.actions)) return Result.Invalid;

            var before = new PlayerProfile();
            CopyFields(profile, before);
            var staged = new PlayerProfile();
            CopyFields(profile, staged);
            staged.owned = new List<string>(profile.owned ?? new List<string>());
            staged.history = new List<WalletEntry>(profile.history ?? new List<WalletEntry>());
            staged.appliedActions = new List<long>(profile.appliedActions ?? new List<long>());
            if (!response.unchanged) staged.cloudRevision = revision;
            staged.pendingCloudRevision = "";
            staged.cloudBanned = response.banned;
            staged.cloudBanReason = response.banReason ?? "";

            var messages = new List<string>();
            bool confirmed = CloudActionReceipts.Confirm(staged.appliedActions, sent ?? Array.Empty<long>(),
                response.acknowledged, response.actions.Select(a => a.id));
            // An old server can omit acknowledgements. Retain the receipts without
            // continuously resending a batch that made no progress.
            bool followUp = response.repeated || (confirmed && staged.appliedActions.Count > 0);
            var applied = new HashSet<long>(staged.appliedActions);
            try
            {
                foreach (var action in response.actions)
                {
                    if (!applied.Add(action.id)) continue;
                    ApplyAction(staged, action, messages);
                    staged.appliedActions.Add(action.id);
                    followUp = true;
                }
            }
            catch (OverflowException) { return Result.Invalid; }

            bool saved = false;
            try
            {
                CopyFields(staged, profile);
                saved = persist();
            }
            catch (Exception) { return Result.StorageFailed; }
            finally
            {
                if (!saved) CopyFields(before, profile);
            }
            if (!saved) return Result.StorageFailed;
            notifications.AddRange(messages);
            return followUp ? Result.FollowUp : Result.Saved;
        }

        static void ApplyAction(PlayerProfile profile, CloudProfiles.AdminAction action, List<string> messages)
        {
            string note = string.IsNullOrWhiteSpace(action.note) ? "" : action.note.Trim();
            switch (action.kind)
            {
                case "grant_influence":
                    long balance = Math.Max(0L, (long)profile.wallet + action.amount);
                    int change = checked((int)balance - profile.wallet);
                    profile.wallet = (int)balance;
                    if (change > 0) profile.earnedTotal = checked(profile.earnedTotal + change);
                    Profiles.Record(profile, change, "admin", note.Length > 0 ? note :
                        T("Developer adjustment", "Изменение от разработчика"));
                    if (change != 0)
                        messages.Add(change > 0
                            ? T($"Developer granted {change} influence.", $"Разработчик начислил {change} влияния.")
                            : T($"Developer deducted {-change} influence.", $"Разработчик списал {-change} влияния."));
                    break;
                case "set_wallet":
                    int delta = Math.Max(0, action.amount) - profile.wallet;
                    profile.wallet = Math.Max(0, action.amount);
                    Profiles.Record(profile, delta, "admin", note.Length > 0 ? note : T("Wallet updated by developer", "Кошелёк изменён разработчиком"));
                    break;
                case "grant_item":
                    if (!string.IsNullOrEmpty(action.item) && !profile.owned.Contains(action.item))
                    {
                        profile.owned.Add(action.item);
                        messages.Add(T($"Developer gift · {ItemName(action.item)}", $"Подарок от разработчика · {ItemName(action.item)}"));
                    }
                    break;
                case "revoke_item":
                    if (!string.IsNullOrEmpty(action.item))
                    {
                        profile.owned.Remove(action.item);
                        // Надетое — снять.
                        if (profile.emblem == action.item) profile.emblem = "";
                        if (profile.title == action.item) profile.title = "";
                        if (profile.frame == action.item) profile.frame = "";
                        var clothing = CharacterCatalog.Item(action.item);
                        if (clothing != null && profile.Outfit.Get(clothing.slot) == action.item)
                        {
                            var fallback = CharacterCatalog.IsRequired(clothing.slot) ? CharacterCatalog.DefaultFor(clothing.slot, profile.Outfit.Gender) : "";
                            profile.outfit = profile.Outfit.With(clothing.slot, fallback ?? "").Serialize();
                        }
                    }
                    break;
            }
            if (action.kind == "message" || (note.Length > 0 && action.kind != "grant_influence" && action.kind != "set_wallet"))
                messages.Add(note.Length > 0 ? note : T("Message from developer.", "Сообщение от разработчика."));
        }

        static string ItemName(string id) => Profiles.Item(id)?.Name ?? CharacterCatalog.Item(id)?.name ?? id;
    }
}
