using System;
using System.Collections.Generic;
using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>A single painted junction arm. Only its exact centre-line
    /// traversal may be evaluated with the matching road/own junction omitted.
    /// No approach lanes, traffic priority or live movement permission.</summary>
    public sealed class CityPedestrianCrosswalk
    {
        public const int MaxCrosswalks = 2048;
        public string Location { get; }
        public string RoadTarget { get; }
        public Vector2 A { get; }
        public Vector2 B { get; }
        public bool HasUniqueRoad => !string.IsNullOrEmpty(RoadTarget);
        readonly float surfaceOffset;

        CityPedestrianCrosswalk(string location,string roadTarget,Vector2 a,Vector2 b,float offset)
        { Location=location; RoadTarget=roadTarget; A=a; B=b; surfaceOffset=offset; }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static bool FinitePoint(Vector2 p) => Finite(p.x) && Finite(p.y);

        public static CityPedestrianCrosswalk TryCreate(string location,string roadTarget,
            Vector2 center,Vector2 direction,float halfWidth,float near,float far,float surfaceOffset)
        {
            if (string.IsNullOrWhiteSpace(location) || roadTarget == location ||
                !FinitePoint(center) || !FinitePoint(direction) ||
                Mathf.Abs(direction.sqrMagnitude-1f) > .0001f ||
                !Finite(halfWidth) || !Finite(near) || !Finite(far) || !Finite(surfaceOffset) ||
                halfWidth <= 0f || halfWidth*2f > CityPedestrianConnectorAudit.MaxDistance ||
                near <= 0f || far <= near || far > BoardLayout.JunctionArm ||
                surfaceOffset < 0f || surfaceOffset > CityPedestrianConnectorAudit.MaxGroundDeviation) return null;
            var middle=center+direction*((near+far)*.5f);
            var side=new Vector2(-direction.y,direction.x)*halfWidth;
            var a=middle-side; var b=middle+side;
            if (!FinitePoint(a) || !FinitePoint(b)) return null;
            return new CityPedestrianCrosswalk(location,roadTarget,a,b,surfaceOffset);
        }

        // Caller may omit only the uniquely matched road and own junction
        // approximation for this fixed segment, never for a general path.
        public bool TryPlan(IReadOnlyList<CityPedestrianConnectorAudit.Obstacle> otherObstacles,
            Func<float,float,float> height,out Vector3[] path)
        {
            path=Array.Empty<Vector3>();
            if (!HasUniqueRoad || height == null || otherObstacles == null) return false;
            var a=new Vector3(A.x,height(A.x,A.y)+surfaceOffset,A.y);
            var b=new Vector3(B.x,height(B.x,B.y)+surfaceOffset,B.y);
            if (Mathf.Abs(a.x)>BoardLayout.WorldWidth*.5f || Mathf.Abs(b.x)>BoardLayout.WorldWidth*.5f ||
                Mathf.Abs(a.z)>BoardLayout.WorldDepth*.5f || Mathf.Abs(b.z)>BoardLayout.WorldDepth*.5f ||
                CityPedestrianConnectorAudit.Evaluate(a,b,otherObstacles,height)!=PedestrianConnectorIssue.None) return false;
            path=new[]{a,b};
            return true;
        }

        public bool MatchesRoad(string a,string b) => HasUniqueRoad &&
            ((a==Location && b==RoadTarget) || (b==Location && a==RoadTarget));
    }
}
