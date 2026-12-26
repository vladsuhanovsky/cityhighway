using System;
using CityHighways.Core;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Выбор оформления для участника локальной партии.</summary>
    public static class ConstructionFleetPolicy
    {
        // Cosmetic inspection keeps the pedestrian on the existing lane.
        // Match verified seat identity, reject too close/far or elevated machines.
        public const float InspectionRange = .15f;
        public const float ApproachRange = .18f;
        public const float ApproachSeconds = 3f;

        public static bool TryInspectionHeading(int walkerSeat, int constructionSeat,
            Vector3 feet, Vector3 machine, out Quaternion heading, out float distanceSquared,
            bool allowApproach = false)
        {
            heading = Quaternion.identity;
            distanceSquared = float.PositiveInfinity;
            if (walkerSeat < 0 || walkerSeat != constructionSeat ||
                !CharacterObservation.IsFinite(feet) || !CharacterObservation.IsFinite(machine)) return false;
            var delta = machine - feet;
            if (Mathf.Abs(delta.y) > .025f) return false;
            delta.y = 0f;
            float squared = delta.sqrMagnitude;
            float maximum = allowApproach ? ApproachRange : InspectionRange;
            if (squared < .04f * .04f || squared > maximum * maximum) return false;
            distanceSquared = squared;
            heading = Quaternion.LookRotation(delta, Vector3.up);
            return true;
        }

        // Look ahead only along existing route samples; never generate a path
        // or move directly toward the machine. Preserve direction on ties.
        public static bool TryApproachDirection(Vector3 feet, Vector3 forward, Vector3 backward,
            Vector3 machine, bool currentReversed, out bool reversed)
        {
            reversed = currentReversed;
            if (!CharacterObservation.IsFinite(feet) || !CharacterObservation.IsFinite(forward) ||
                !CharacterObservation.IsFinite(backward) || !CharacterObservation.IsFinite(machine)) return false;
            float Distance(Vector3 point)
            {
                var delta = machine - point;
                delta.y = 0f;
                return delta.sqrMagnitude;
            }
            float now = Distance(feet), ahead = Distance(forward), behind = Distance(backward);
            if (Mathf.Min(ahead, behind) >= now - .0000001f) return false;
            if (Mathf.Abs(ahead - behind) > .0000001f) reversed = behind < ahead;
            return true;
        }

        public static string VehicleFor(Resource? resource)
        {
            switch (resource)
            {
                case Resource.Concrete: return "mixer";
                case Resource.Gravel: return "grader";
                case Resource.Steel: return "crane";
                default: return "paver";
            }
        }

        public static PlayerProfile ForLocalSeat(ProfileBook book, GameSetup setup, int owner, string playerName, bool online)
        {
            if (online || setup == null || setup.practice || setup.tutorial || setup.IsCampaign ||
                setup.players == null || owner < 0 || owner >= setup.players.Count ||
                string.IsNullOrWhiteSpace(playerName) || book?.profiles == null) return null;
            var slot = setup.players[owner];
            if (slot == null || slot.isBot || !SameName(slot.name, playerName)) return null;
            // После перехода на единый профиль имя в сохранённой партии может устареть.
            // Используем то же место, что и при начислении прогресса и показе портрета.
            if (book.profiles.Count == 1)
            {
                var primary = book.profiles[0];
                if (primary == null || string.IsNullOrWhiteSpace(primary.name)) return null;
                return owner == Profiles.ProgressSeat(setup) ? primary : null;
            }

            // Для старых книг до миграции по-прежнему требуется однозначное совпадение имён.
            int matchingSeats = 0;
            foreach (var other in setup.players)
                if (other != null && SameName(other.name, playerName)) matchingSeats++;
            if (matchingSeats != 1) return null;
            PlayerProfile profile = null;
            foreach (var candidate in book.profiles)
            {
                if (candidate == null || !SameName(candidate.name, playerName)) continue;
                if (profile != null) return null;
                profile = candidate;
            }
            // No implicit default fleet for a seat without a local profile.
            return profile;
        }

        public static FleetLivery Resolve(ProfileBook book, GameSetup setup, int owner, string playerName, bool online, Resource? resource)
        {
            var profile = ForLocalSeat(book, setup, owner, playerName, online);
            return profile == null ? null : FleetLivery.ForActionOwner(book, profile, VehicleFor(resource));
        }

        public static ProfileAppearance ResolveWalker(ProfileBook book, GameSetup setup, int owner,
            string playerName, bool online, bool isBot)
        {
            if (isBot || online || setup == null) return null;
            // Mission saves keep the original seat name after a rename. Resolve only
            // the appearance by the existing campaign identity, never by display name.
            if (setup.IsCampaign)
            {
                if (owner != 0 || book?.profiles == null || !CampaignStorage.ValidOwner(setup.campaignOwner) ||
                    CampaignCatalog.Find(setup.campaignMission)?.Matches(setup) != true ||
                    string.IsNullOrWhiteSpace(playerName) || (!SameName(setup.players[0].name, playerName) &&
                    !SameName(setup.PlayerNames()[0], playerName))) return null;
                PlayerProfile match = null;
                foreach (var candidate in book.profiles)
                {
                    if (CampaignStorage.Owner(candidate) != setup.campaignOwner) continue;
                    if (match != null) return null;
                    match = candidate;
                }
                return match == null ? null : ProfileAppearance.FromProfile(match);
            }
            // Training has a single local seat, bound by StartGame. Only the appearance is
            // shared with the real profile. Practice never borrows a garage or earns rewards.
            if (setup.TrainingMode.HasValue)
            {
                var learner = setup.trainingOwner;
                if (owner != 0 || learner == null || book?.profiles == null ||
                    !book.profiles.Contains(learner) || setup.players == null || setup.players.Count == 0)
                    return null;
                var slot = setup.players[0];
                if (slot == null || slot.isBot || string.IsNullOrWhiteSpace(playerName)) return null;
                // Older profiles can contain names longer than the in-game display limit.
                if (!SameName(slot.name, playerName) && !SameName(setup.PlayerNames()[0], playerName))
                    return null;
                return ProfileAppearance.FromProfile(learner);
            }
            if (setup.forceMagnateTutorial || setup.magnateTutorialMap) return null;
            var profile = ForLocalSeat(book, setup, owner, playerName, online);
            return profile == null ? null : ProfileAppearance.FromProfile(profile);
        }

        public static FleetLivery ResolveMagnate(ProfileBook book, GameSetup setup, int owner,
            string playerName, int publicOwner, bool isBot, Resource? resource)
        {
            if (isBot || owner == publicOwner || setup == null || setup.forceMagnateTutorial ||
                setup.magnateTutorialMap) return null;
            return Resolve(book, setup, owner, playerName, false, resource);
        }

        static bool SameName(string a, string b) =>
            string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
