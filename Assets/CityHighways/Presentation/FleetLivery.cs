using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CityHighways.Presentation
{
    [Serializable]
    public sealed class FleetPaintRecord
    {
        public string vehicle, scheme;
        public string primaryOverride, secondaryOverride;
        public bool hideEmblem;
    }

    /// <summary>Cosmetic catalog only. No vehicles are purchased or consumed in this garage.</summary>
    public sealed class FleetLivery
    {
        static readonly string[] Vehicles = { "paver", "mixer", "grader", "crane" };
        static readonly string[] Schemes = { "company", "reverse", "solid" };
        public static string[] VehicleIds => (string[])Vehicles.Clone();
        public static string[] SchemeIds => (string[])Schemes.Clone();

        public string Vehicle { get; }
        public string Scheme { get; }
        public bool HideEmblem { get; }
        public string Emblem { get; }
        public string CompanyName { get; }
        public string PrimaryOverride { get; }
        public string SecondaryOverride { get; }
        public Color Primary { get; }
        public Color Secondary { get; }

        static string NormalizeOverride(string id) => CompanyIdentity.ColorIds.Contains(id) ? id : "";

        FleetLivery(string vehicle, CompanyIdentity company, string scheme, bool hideEmblem,
            string primaryOverride, string secondaryOverride)
        {
            Vehicle = vehicle;
            Scheme = Schemes.Contains(scheme) ? scheme : "company";
            HideEmblem = hideEmblem;
            CompanyName = company.Name;
            Emblem = hideEmblem ? "" : company.Emblem;
            PrimaryOverride = NormalizeOverride(primaryOverride);
            SecondaryOverride = NormalizeOverride(secondaryOverride);
            string primary = PrimaryOverride.Length == 0 ? company.Primary : PrimaryOverride;
            string secondary = SecondaryOverride.Length == 0 ? company.Secondary : SecondaryOverride;
            Primary = CompanyIdentity.Paint(Scheme == "reverse" ? secondary : primary);
            Secondary = CompanyIdentity.Paint(Scheme == "solid" ? primary :
                Scheme == "reverse" ? primary : secondary);
        }

        public static FleetLivery Preview(ProfileBook book, PlayerProfile profile, string vehicle, string scheme, bool hideEmblem,
            string primaryOverride = null, string secondaryOverride = null)
        {
            if (!Vehicles.Contains(vehicle)) return null;
            return new FleetLivery(vehicle, CompanyIdentity.Read(book, profile), scheme, hideEmblem, primaryOverride, secondaryOverride);
        }

        static CompanyIdentityRecord Record(ProfileBook book, PlayerProfile profile)
        {
            string key = CompanyIdentity.OwnerKey(profile);
            return string.IsNullOrEmpty(key) ? null : book?.companies?.FirstOrDefault(r => r != null && r.owner == key);
        }

        public static FleetLivery Read(ProfileBook book, PlayerProfile profile, string vehicle)
        {
            var raw = Record(book, profile)?.fleet?.FirstOrDefault(r => r != null && r.vehicle == vehicle);
            return Preview(book, profile, vehicle, raw?.scheme, raw?.hideEmblem ?? false, raw?.primaryOverride, raw?.secondaryOverride);
        }

        /// <summary>Callers must establish the actual local action owner. Remote and bot
        /// actions pass null; an unverified profile is never inferred by display name.</summary>
        public static FleetLivery ForActionOwner(ProfileBook book, PlayerProfile verifiedLocalOwner, string vehicle)
        {
            if (book?.profiles == null || verifiedLocalOwner == null || !book.profiles.Contains(verifiedLocalOwner))
                return Read(null, null, vehicle);
            return Read(book, verifiedLocalOwner, vehicle);
        }

        // Writes a fresh bounded record and array, so callers can roll back a failed disk save
        // using a shallow copy of the previous company list. No mutation to PlayerProfile.
        public static bool Store(ProfileBook book, PlayerProfile profile, string vehicle, string scheme, bool hideEmblem,
            string primaryOverride = null, string secondaryOverride = null)
        {
            if (book == null || string.IsNullOrEmpty(CompanyIdentity.OwnerKey(profile)) || !Vehicles.Contains(vehicle)) return false;
            var prior = Read(book, profile, vehicle);
            // Null means retain an existing override for callers editing only the scheme.
            // Empty string explicitly restores inheritance.
            var next = Preview(book, profile, vehicle, scheme, hideEmblem,
                primaryOverride ?? prior.PrimaryOverride, secondaryOverride ?? prior.SecondaryOverride);
            var variants = new List<FleetPaintRecord>();
            foreach (string id in Vehicles)
            {
                var value = id == vehicle ? next : Read(book, profile, id);
                // Defaults need not occupy disk space.
                if (value.Scheme != "company" || value.HideEmblem ||
                    value.PrimaryOverride.Length != 0 || value.SecondaryOverride.Length != 0)
                    variants.Add(new FleetPaintRecord { vehicle = id, scheme = value.Scheme, hideEmblem = value.HideEmblem,
                        primaryOverride = value.PrimaryOverride, secondaryOverride = value.SecondaryOverride });
            }
            CompanyIdentity.Store(book, profile, CompanyIdentity.Read(book, profile));
            Record(book, profile).fleet = variants.ToArray();
            return true;
        }
    }
}
