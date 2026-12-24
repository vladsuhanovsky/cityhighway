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

    // One coordinate system for the transformed cards, scene and the moving button.
    internal readonly struct HomePromenade
    {
        internal const float Inset = 18f;
        internal const float MinimumGap = 144f;
        internal const float TargetWidth = 80f;
        internal readonly float Scale, Row, Left, Right, Unit;
        internal float Width => Right - Left;
        internal float Center => (Left + Right) * .5f;

        internal HomePromenade(float width, float height, float news)
        {
            Scale = MainMenuView.FooterScale(width, height, news);
            Row = Scale > 0 ? MainMenuView.FooterWidth(width / Scale, news) : 0f;
            float offset = (width - Row * Scale) * .5f;
            Left = offset + MainMenuView.ProfileWidth * Scale;
            Right = width - offset - news * Scale;
            float size = Mathf.Floor(MenuRoadDeparture.FooterSpace(height) * .76f / PixelCitizen.Height);
            Unit = Mathf.Min(Mathf.Max(1f, size), Scale * 4f);
        }

        internal float ButtonLeft(float center)
        {
            if (!(Scale > 0)) return 0f;
            float x = (center - Left) / Scale - TargetWidth * .5f;
            return Mathf.Clamp(x, 0, Mathf.Max(0, Width / Scale - TargetWidth));
        }

        internal static float GuestLane(float span) => Mathf.Min(390f, span * .39f);
        internal float RearUnit => Mathf.Max(1f, Unit * .66f);
        internal static bool FitsGuests(float span, float unit) => GuestLane(span) >= 96f + 12f * unit;
    }
}
