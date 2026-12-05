#if UNITY_EDITOR
using System;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Editor-only visual trial. Owns one separate validated procedural
    /// avatar, or explicitly adopts the existing walker at an exact endpoint.
    /// Never claims route safety.</summary>
    public sealed class CityPedestrianAvatarPreview : IDisposable
    {
        public const float TurnDegreesPerSecond = 360f;
        public const float DestinationDwellSeconds = 2f;
        readonly CityProfileWalker walker;
        CityPedestrianRoutePlayback playback;
        float lastTime, phase;
        Quaternion rotation;
        bool disposed, pausedBeforeBlock;
        public GameObject Root => disposed ? null : walker.Root;
        public int RouteVersion { get; private set; }
        public bool Blocked { get; private set; }
        public float ArrivalWait { get; private set; }
        public bool ReadyForNextDestination => !disposed && !Blocked && !Paused && Arrived &&
            ArrivalWait >= DestinationDwellSeconds;
        public float Length => playback.Length;
        public float Distance => playback.Distance;
        public Vector3[] CopyRoutePoints() => disposed ? Array.Empty<Vector3>() : playback.CopyRoutePoints();
        public bool TryGetRecoverySegment(out Vector3 a,out Vector3 b)
        {
            a = b = default;
            return !disposed && Blocked && playback.TryGetInteriorSegment(out a,out b);
        }
        public float Progress => playback.Distance / playback.Length;
        public bool Arrived => playback.Arrived;
        public bool Paused => playback.Paused;
        public bool Reversed => playback.Reversed;

        CityPedestrianAvatarPreview(CityProfileWalker walker, CityPedestrianRoutePlayback playback, float time)
        {
            this.walker = walker; this.playback = playback; lastTime = time;
            playback.Sample(out _,out rotation);
        }

        public static bool TryCreate(ProfileAppearance appearance, Transform parent,
            CityPedestrianRoutePlayback playback, float time, Camera camera,
            out CityPedestrianAvatarPreview preview, Func<string,ProfileAvatarRig> load = null)
        {
            preview = null;
            if (playback == null || playback.Cancelled || playback.Arrived ||
                float.IsNaN(time) || float.IsInfinity(time)) return false;
            // Deliberately bypass the optional local Scenario bank. Geometry
            // acceptance of that bank is independent of navigation testing.
            var walker = CityProfileWalker.TryCreate(appearance,parent,
                load ?? (path => Resources.Load<GameObject>(path)?.GetComponent<ProfileAvatarRig>()));
            if (walker == null) return false;
            var next = new CityPedestrianAvatarPreview(walker,playback,time);
            walker.Root.name = "NAVIGATION PREVIEW (diagnostic)";
            if (!next.Tick(time,true,camera)) { next.Dispose(); return false; }
            preview = next;
            return true;
        }

        // Ownership transfers only on success. No pose sample, relocation,
        // new instance or initial rotation snap during adoption.
        public static bool TryAdopt(CityProfileWalker existing,CityPedestrianRoutePlayback route,
            float time,out CityPedestrianAvatarPreview preview)
        {
            preview = null;
            if (existing?.Root == null || !existing.Root.activeInHierarchy ||
                route == null || route.Cancelled || route.Arrived || route.Reversed ||
                route.Distance != 0f || float.IsNaN(time) || float.IsInfinity(time)) return false;
            route.Sample(out var start,out _);
            if (!existing.Root.transform.position.Equals(start)) return false;
            var next = new CityPedestrianAvatarPreview(existing,route,time);
            next.rotation = existing.Root.transform.rotation;
            existing.PrepareNavigationHandoff();
            preview = next;
            return true;
        }

        public void SetPaused(bool paused) { if (!disposed && !Blocked) playback.SetPaused(paused); }
        public void Reverse()
        {
            if (disposed || Blocked) return;
            playback.Reverse();
            ArrivalWait = 0f;
        }

        public void Block()
        {
            if (disposed || Blocked) return;
            pausedBeforeBlock = playback.Paused;
            Blocked = true;
            playback.SetPaused(true);
        }

        // Preserve the same avatar, position and heading. Reject relocation
        // even by a small amount; no projection onto nearby geometry.
        public bool TryReplaceRoute(CityPedestrianRoutePlayback next,float time)
        {
            if (disposed || walker.Root == null || next == null || ReferenceEquals(next,playback) || next.Cancelled ||
                next.Arrived || next.Reversed || next.Distance != 0f ||
                float.IsNaN(time) || float.IsInfinity(time)) return false;
            playback.Sample(out var current,out _);
            next.Sample(out var start,out _);
            if (!current.Equals(start) || !walker.Root.transform.position.Equals(start)) return false;
            bool paused = Blocked ? pausedBeforeBlock : playback.Paused;
            playback.Cancel();
            playback = next;
            playback.SetPaused(paused);
            lastTime = time;
            Blocked = false;
            ArrivalWait = 0f;
            RouteVersion++;
            return true;
        }

        public bool Tick(float time, bool available, Camera camera)
        {
            if (disposed || walker.Root == null) { Dispose(); return false; }
            if (!available) { playback.Cancel(); Dispose(); return false; }
            if (float.IsNaN(time) || float.IsInfinity(time)) return true;
            float dt = (float)Math.Min(Math.Max((double)time-lastTime,0d),CityPedestrianRoutePlayback.MaxTimeStep);
            lastTime = time;
            float before = playback.Distance;
            bool wasArrived = playback.Arrived;
            playback.Advance(time,true);
            if (!playback.Arrived) ArrivalWait = 0f;
            else if (wasArrived && !Blocked && !playback.Paused)
                ArrivalWait = Mathf.Min(DestinationDwellSeconds,ArrivalWait+dt);
            playback.Sample(out var position,out var heading);
            rotation = Quaternion.RotateTowards(rotation,heading,TurnDegreesPerSecond*dt);
            bool moving = playback.Moving;
            phase = Mathf.Repeat(phase + (moving
                ? Mathf.Abs(playback.Distance-before)/CityPedestrianRoutePlayback.DefaultSpeed
                : dt),1024f);
            if (walker.SetPose(position,rotation,phase,camera,false,
                moving ? ProfileAvatarMotionMode.Walk : ProfileAvatarMotionMode.Idle)) return true;
            Dispose();
            return false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            playback.Cancel();
            walker.Release();
        }
    }
}
#endif
