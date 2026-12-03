namespace CityHighways.Presentation
{
    // Only the selected pedestrian uses this clock. A pause or reversal starts
    // at its last displayed position, independent of the other city actors.
    internal sealed class CityWalkPlayback
    {
        public float StartTime { get; private set; }
        public float Elapsed { get; private set; }
        public bool Paused { get; set; }
        public bool Reversed { get; set; }
        float lastTime;

        public void Start(float time)
        {
            lastTime = StartTime = time;
            Elapsed = 0f;
            ResumeForward();
        }

        public void Advance(float time)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) return;
            float delta = time - lastTime;
            lastTime = time;
            if (delta > 0f && !Paused) Elapsed += Reversed ? -delta : delta;
        }

        public void ResumeForward()
        {
            Paused = false;
            Reversed = false;
        }
    }
}
