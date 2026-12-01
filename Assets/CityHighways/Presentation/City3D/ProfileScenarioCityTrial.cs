namespace CityHighways.Presentation
{
    // One opt-in local full-geometry trial, not the production city LOD target.
    public static class ProfileScenarioCityTrial
    {
        public const string PreferenceKey = "CityHighways.ScenarioV2.CityTrial.Enabled";
        public const int VisibleTriangleLimit = 80000;
        public static bool WithinBudget(int renderers, long triangles) =>
            renderers > 0 && renderers <= CityProfileWalker.MaxVisibleRenderers &&
            triangles > 0 && triangles <= VisibleTriangleLimit;
    }
}
