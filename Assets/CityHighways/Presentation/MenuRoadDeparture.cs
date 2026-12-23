using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Fixed-time departure choreography for the main-menu highway.
    /// Independent of screen resolution and the game's Unity update loop.
    /// </summary>
    public static class MenuRoadDeparture
    {
        // The footer follows the cards instead of growing with ultrawide or tall displays.
        public const float FooterHeight = 100f;
        public static float FooterSpace(float height) => Mathf.Min(FooterHeight, height * .114f);
        public static float RoadTopY(float height) => height * (1f - RoadHeight) - FooterSpace(height);
        public const float RoadHeight = .115f;
        internal const float ExitStart = .74f, ExitEnd = .84f, ExitRise = 55f;
        internal static float LaneY(float height, bool towardExit) =>
            RoadTopY(height) + height * RoadHeight * (towardExit ? .72f : .29f);
        public const float DurationSeconds = 0.85f;

        public static float Progress(float elapsed) =>
            Mathf.Clamp01(elapsed / DurationSeconds);

        /// <summary>Travel along the near lane, then turn onto the visible exit ramp.</summary>
        public static Vector2 Position(float progress, float width, float height)
        {
            float t = Mathf.Clamp01(progress);
            float roadTop = RoadTopY(height);
            float lane = LaneY(height, true);
            if (t <= 0.55f)
                return new Vector2(Mathf.Lerp(width * 0.61f, width * ExitStart, t / 0.55f), lane);
            float turn = (t - 0.55f) / 0.45f;
            return new Vector2(Mathf.Lerp(width * ExitStart, width * ExitEnd, turn),
                Mathf.Lerp(lane, roadTop - ExitRise, turn));
        }
    }
}
