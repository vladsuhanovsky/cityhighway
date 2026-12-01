using System;

namespace CityHighways.Presentation
{
    // One instance per experimental city walker. No accumulated time debt:
    // the caller always samples the current route phase, never missed poses.
    public sealed class ProfileCityMotionBudget
    {
        public const double NearInterval = 1.0 / 20.0;
        public const double FarInterval = 1.0 / 8.0;
        bool initialized;
        double last;
        ProfileAvatarDetail previous;

        public void Reset() { initialized = false; }

        public bool ShouldSample(double now, ProfileAvatarDetail detail)
        {
            if (double.IsNaN(now) || double.IsInfinity(now))
            { Reset(); return true; }
            double interval = detail == ProfileAvatarDetail.Near ? NearInterval :
                detail == ProfileAvatarDetail.Far ? FarInterval : 0.0;
            if (initialized && detail == previous && now >= last && interval > 0.0 &&
                now - last < interval) return false;
            initialized = true;
            previous = detail;
            last = now;
            return true;
        }
    }
}
