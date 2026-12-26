using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Signature pixel highway in front of both live city and optional key art.
    /// Draws lightweight quads; no textures, instantiated game objects or GC
    /// allocations per car, and does not intercept mouse/controller input.
    /// </summary>
    public sealed class MenuHighwayOverlay : VisualElement
    {
        readonly ColorMesh _mesh = new ColorMesh();
        readonly float _trafficSpeed;
        float _trafficTime, _walkTime;
        internal int SkylineLevel = 1;

        internal static float RaceTime(int level, float time, bool paused)
        {
            if (level < 50 || paused) return -1;
            float t = time % 65f - 18f;
            return t >= 0 && t < 10 ? t : -1;
        }

        static float TrafficOpacity(float t) => t < 0 ? 1 :
            Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Max(1f - t / 1.5f, (t - 8.5f) / 1.5f)));

        void Race(float t, float width, float height, float scale)
        {
            // Each pair rolls into view before accelerating. The staggered lanes leave room to pass.
            for (int i = 0; i < 4; i++)
            {
                float elapsed = t - .9f - (i/2)*.62f - (i%2)*.16f;
                if (elapsed < 0) continue;
                float run = Mathf.Max(0, elapsed - 2f);
                float x = Mathf.Lerp(-90f, width*.21f, Mathf.Min(1, elapsed / 2f))
                    + width * (run * .045f + run * run * (i%2 == 0 ? .08f : .092f));
                if (x > width + 160) continue;
                float y = MenuRoadDeparture.LaneY(height, i%2 == 0);
                Color paint = i == 0 ? new Color32(255,58,68,255) : i == 1 ? new Color32(50,224,255,255) :
                    i == 2 ? new Color32(255,194,44,255) : new Color32(168,107,255,255);
                Color rubber = new Color32(20,25,40,255);
                void Part(float dx, float dy, float w, float h, Color c) =>
                    _mesh.Rect(new Rect(Mathf.Round(x+dx*scale), Mathf.Round(y+dy*scale), w*scale, h*scale), c);
                if (run > 0) Part(-13-Mathf.Min(28,run*10),0,Mathf.Min(28,run*10),1,new Color(.5f,.85f,1,.6f));
                Part(-12,-1,24,4,paint);
                Part(-11,-2,19,1,paint);
                Part(-7,-3,11,1,paint);
                Part(-5,-5,7,2,paint);
                Part(-4,-4,6,2,rubber);
                Part(2,-3,2,1,Color.cyan);
                Part(-11,-4,1,3,rubber);
                Part(-13,-5,5,1,paint);
                Part(-12,0,2,1,Color.red);
                Part(9,-1,3,1,Color.white);
                Part(-12,2,24,1,rubber);
                for (int axle=-7; axle<=7; axle+=14)
                {
                    Part(axle-2,0,4,4,rubber);
                    Part(axle-1,1,2,2,Color.white);
                }
            }
        }
        PixelCitizen _citizen = PixelCitizen.All[0];
        internal PixelCitizen Citizen
        {
            get => _citizen;
            set
            {
                if (value == null || value == _citizen) return;
                _citizen = value;
                MarkDirtyRepaint();
            }
        }
        PixelCitizen[] _roster = System.Array.Empty<PixelCitizen>();
        PixelCitizen[] _visitors = System.Array.Empty<PixelCitizen>();
        internal void SetVisitors(PixelCitizen[] team)
        {
            team = team ?? System.Array.Empty<PixelCitizen>();
            // The profile card refreshes once per second even when nothing has changed.
            if (team.Length == _roster.Length)
            {
                int i = 0;
                while (i < team.Length && team[i] == _roster[i]) i++;
                if (i == team.Length) return;
            }
            _roster = team;
            _visitors = Walk.Guests(_roster);
            MarkDirtyRepaint();
        }

        WalkOptions _walk;
        internal WalkOptions Walk
        {
            get => _walk;
            set
            {
                if (_walk.Equals(value)) return;
                if (_walk.Pace != value.Pace && contentRect.width > 0 && contentRect.height > 0)
                {
                    var path = new HomePromenade(contentRect.width, contentRect.height, NewsWidth);
                    float span = BetweenCards ? path.Width : contentRect.width;
                    float unit = BetweenCards ? path.Unit : StreetUnit(contentRect.height);
                    _heroTime = ChangePace(_heroTime, span, unit, _walk, value);
                }
                _walk = value;
                _visitors = value.Guests(_roster);
                MarkDirtyRepaint();
            }
        }

        internal bool HoldWalker;
        float _heroTime;

        internal string Greeting = "wave";
        internal static readonly string[] WeatherModes = { "clear", "rain", "snow", "autumn", "outfit" };
        internal static string NormalizeWeather(string key) =>
            System.Array.IndexOf(WeatherModes, key) < 0 ? "clear" : key;

        internal static string WeatherFor(string mode, PixelCitizen citizen)
        {
            if (mode != "outfit") return NormalizeWeather(mode);
            switch (citizen?.AccessoryKey)
            {
                case "hood": return "rain";
                case "beanie": return "snow";
                case "leaf": return "autumn";
                default: return "clear";
            }
        }

        string _weather = "clear";
        float _weatherClock;
        int _weatherMotion;
        internal int WeatherMotion
        {
            get => _weatherMotion;
            set
            {
                int next = DisplaySettings.WeatherMode(value);
                if (next == _weatherMotion) return;
                _weatherMotion = next;
                MarkDirtyRepaint();
            }
        }
        internal float WeatherTime => _weatherClock;
        internal bool WeatherMoving => DisplaySettings.WeatherMoves(WeatherMotion, Ui.ReducedMotion);

        internal static float AdvanceWeather(float time, float dt, bool moving, string season)
        {
            if (!moving || season == "clear" || dt <= 0 || float.IsNaN(dt) || float.IsInfinity(dt)) return time;
            return time + dt;
        }
        internal string Weather
        {
            get => _weather;
            set
            {
                string next = NormalizeWeather(value);
                if (next == _weather) return;
                _weather = next;
                MarkDirtyRepaint();
            }
        }
        internal float NewsWidth = 360f;
        bool _betweenCards;
        internal bool BetweenCards
        {
            get => _betweenCards;
            set
            {
                if (_betweenCards == value) return;
                _betweenCards = value;
                _heroTime = _walkTime = 0;
                HoldWalker = false;
                MarkDirtyRepaint();
            }
        }
        bool _still;
        float _departureElapsed = MenuRoadDeparture.DurationSeconds;
        bool _departing;
        bool _festive;
        internal bool Festive
        {
            get => _festive;
            set
            {
                if (_festive == value) return;
                _festive = value;
                MarkDirtyRepaint();
            }
        }
        float _darkness;
        internal float Darkness
        {
            get => _darkness;
            set
            {
                float next = Mathf.Clamp01(value);
                if (next == _darkness) return;
                _darkness = next;
                // Свет меняется и при остановленном потоке машин.
                MarkDirtyRepaint();
            }
        }

        internal static float StreetLight(float darkness) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .72f, darkness));
        internal Color FleetColor = Theme.Gold;
        internal FleetLivery Paver;
        internal enum Vehicle { Car, Bus, DumpTruck, Paver }

        internal float TrafficTime => _trafficTime;
        public bool Departing => _departing;
        public float DepartureProgress => MenuRoadDeparture.Progress(_departureElapsed);

        public MenuHighwayOverlay()
        {
            var style = MainMenuStyle.Current;
            _trafficSpeed = style != null ? Mathf.Clamp(style.trafficSpeed, 0f, 2f) : 1f;
            pickingMode = PickingMode.Ignore;
            Ui.Fill(this);
            generateVisualContent += Draw;
        }

        internal void CancelDeparture()
        {
            if (!_departing) return;
            _departing = false;
            _departureElapsed = MenuRoadDeparture.DurationSeconds;
            MarkDirtyRepaint();
        }

        public void BeginDeparture()
        {
            _departureElapsed = 0f;
            _departing = true;
            MarkDirtyRepaint();
        }

        public void Tick(float dt, bool reducedMotion)
        {
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            if (!reducedMotion) _trafficTime += dt * _trafficSpeed;
            bool still = Walk.Frozen(Ui.ReducedMotion);
            if (!still)
            {
                _walkTime += dt;
                if (!HoldWalker) _heroTime += dt;
            }
            float previous = _weatherClock;
            _weatherClock = AdvanceWeather(previous, dt, WeatherMoving, WeatherFor(Weather, Citizen));
            if (_still != still || !still || previous != _weatherClock) MarkDirtyRepaint();
            _still = still;
            bool repaintDeparture = _departing;
            if (_departing)
            {
                _departureElapsed += dt;
                if (_departureElapsed >= MenuRoadDeparture.DurationSeconds)
                {
                    _departureElapsed = MenuRoadDeparture.DurationSeconds;
                    _departing = false;
                }
            }
            if ((!reducedMotion && _trafficSpeed > 0f) || repaintDeparture) MarkDirtyRepaint();
        }

        internal static void PixelCar(ColorMesh mesh, float x, float y, Color paint,
            bool faceRight, float scale = 2.4f, Vehicle kind = Vehicle.Car, float night = 0f, FleetLivery livery = null)
        {
            float w = (kind == Vehicle.Car ? 17f : kind == Vehicle.Bus ? 30f : 24f) * scale, h = 8f * scale;
            float direction = faceRight ? 1f : -1f;
            float front = x + direction * w * .5f;
            // Тень и отблеск заднего фонаря привязаны к корпусу, включая выезд.
            mesh.Rect(new Rect(x - w * .55f, y + h * .46f, w * 1.1f, h * .22f),
                new Color(0f, 0f, 0f, .32f));
            if (night > 0f)
            {
                float rear = x - direction * w * .5f;
                mesh.Rect(new Rect(rear - (faceRight ? h : 0f), y + h * .51f, h, h * .12f),
                    new Color(1f, .16f, .09f, .25f * night));
                var beam = new Color(1f, .9f, .62f, .32f * night);
                var fade = new Color(1f, .9f, .62f, 0f);
                float left = faceRight ? front : front - h * 2;
                var a = faceRight ? beam : fade;
                var b = faceRight ? fade : beam;
                mesh.Quad(new Vector2(left,y), new Vector2(left + h * 2,y),
                    new Vector2(left + h * 2,y + h * (faceRight ? .65f : .2f)),
                    new Vector2(left,y + h * (faceRight ? .2f : .65f)), a,b,b,a);
            }
            mesh.Rect(new Rect(x - w * 0.5f, y - h * 0.25f, w, h * 0.72f), paint);
            var glass = new Color(.56f, .76f, .86f);
            if (kind == Vehicle.Bus)
            {
                mesh.Rect(new Rect(x - w / 2, y - h, w, h), paint);
                for (int j = 0; j < 7; j++)
                    mesh.Rect(new Rect(x - w / 2 + (1 + j * 4) * scale, y - h * .85f, scale * 3, h * .48f), glass);
            }
            else if (kind == Vehicle.Paver && livery != null)
            {
                // Compact asphalt paver, with a forward hopper and rear screed.
                float left = x - w * .5f;
                mesh.Rect(new Rect(left, y-h*.45f, w*.53f, h*.52f), livery.Primary);
                mesh.Rect(new Rect(left+scale*3, y-h*1.1f, scale*2, h*.74f), livery.Secondary);
                mesh.Rect(new Rect(left+scale, y-h*1.18f, scale*11, scale*1.5f), livery.Secondary);
                mesh.Rect(new Rect(x+scale*2, y-h*.55f, scale*10, h*.68f), livery.Secondary);
                mesh.Rect(new Rect(left-scale*3, y+h*.35f, scale*6, scale*2), livery.Secondary);
                mesh.Rect(new Rect(left+scale, y+h*.34f, w*.65f, scale*3), new Color(.09f,.1f,.12f));
            }
            else if (kind == Vehicle.DumpTruck)
            {
                mesh.Rect(new Rect(x - direction * w * .16f - w * .32f, y - h * .78f, w * .64f, h * .75f), paint);
                mesh.Rect(new Rect(x + direction * w * .34f - w * .14f, y - h, w * .28f, h), Theme.Gold);
                mesh.Rect(new Rect(x + direction * w * .36f - scale * 2, y - h * .86f, scale * 4, h * .45f), glass);
            }
            else
            {
                mesh.Rect(new Rect(x - w * .3f, y - h * .7f, w * .6f, h * .5f), paint);
                for (int j = -1; j <= 0; j++)
                    mesh.Rect(new Rect(x + j * scale * 4, y - h * .6f, scale * 3.4f, h * .35f), glass);
            }
            var black = new Color(0.055f, 0.065f, 0.09f);
            mesh.Rect(new Rect(x - w * 0.33f, y + h * 0.39f, 3f * scale, 2.7f * scale), black);
            mesh.Rect(new Rect(x + w * 0.23f, y + h * 0.39f, 3f * scale, 2.7f * scale), black);
            float offset = w * 0.5f - scale;
            float lampY = y + h * 0.06f;
            Lamp(mesh, x + direction * offset, lampY, scale, new Color(1f, 0.94f, 0.68f));
            Lamp(mesh, x - direction * offset, lampY, scale, new Color(1f, 0.18f, 0.12f));
        }

        static void Lamp(ColorMesh mesh, float x, float y, float scale, Color color)
        {
            var glow = color;
            glow.a = 0.18f;
            mesh.Rect(new Rect(x - 3f * scale, y - 2f * scale, 6f * scale, 4f * scale), glow);
            mesh.Rect(new Rect(x - scale, y - scale, 2f * scale, 2f * scale), color);
        }

        internal static int Count(float width, int lane) =>
            Mathf.Max(3, Mathf.FloorToInt((width + 200f) / (lane == 0 ? 205f : 170f)));

        internal float CarX(int index, int lane, float width)
        {
            // Fixed headway plus bounded variation prevents cars overtaking in one lane.
            float span = width + 200f;
            float phase = index * span / Count(width, lane) + lane * 54f;
            float travel = _trafficTime * (lane == 1 ? 92f : -76f);
            float drift = 19f * Mathf.Sin(index * 2.1f + _trafficTime * .54f);
            return Mathf.Repeat(phase + travel + drift, span) - 100f;
        }

        void DrawStreet(float width, float y, float height)
        {
            var steel = new Color(.64f,.71f,.76f);
            var pole = new Color(.14f,.2f,.26f);
            for (float x = 0; x < width; x += 54)
                _mesh.Rect(new Rect(x, y - 16, 3, 16), steel);
            _mesh.Rect(new Rect(0, y - 16, width, 3), steel);
            _mesh.Rect(new Rect(0, y - 8, width, 2), steel);
            float power = StreetLight(Darkness);
            for (float x = width * .09f; x < width; x += width * .25f)
            {
                _mesh.Rect(new Rect(x,y - 80,5,80),pole);
                _mesh.Rect(new Rect(x,y - 80,32,5),pole);
                _mesh.Rect(new Rect(x + 13,y - 75,19,4),Color.Lerp(steel,Theme.Gold,power));
                if (power <= 0f) continue;
                var glow = new Color(1,.82f,.42f,.38f * power);
                var edge = new Color(1,.82f,.42f,0f);
                float center = x + 27f;
                float bottom = y + height * .42f;
                var pool = new Color(1,.82f,.42f,.15f * power);
                _mesh.Quad(new Vector2(center-43,y+3),new Vector2(center,y+3),
                    new Vector2(center,bottom),new Vector2(center-57,bottom),edge,pool,edge,edge);
                _mesh.Quad(new Vector2(center,y+3),new Vector2(center+43,y+3),
                    new Vector2(center+57,bottom),new Vector2(center,bottom),pool,edge,edge,edge);
                _mesh.Quad(new Vector2(x+13,y-71),new Vector2(x+32,y-71),
                    new Vector2(x+70,y+8),new Vector2(x-16,y+8),glow,glow,edge,edge);
            }
            for (int i = 0; i < width / 4; i++)
                _mesh.Rect(new Rect(i * 4, y + Mathf.Repeat(i * 37.7f, height), 3, 1),new Color(1,1,1,.08f));
            float sign = width * .22f;
            _mesh.Rect(new Rect(sign,y-46,4,46),pole);
            _mesh.Rect(new Rect(sign-16,y-50,36,22),new Color(.06f,.43f,.34f));
            _mesh.Rect(new Rect(sign-10,y-40,19,3),Color.white);
            for (int i = 0; i < 4; i++)
                _mesh.Rect(new Rect(sign+9-i*2,y-40-i*2,3,3+i*4),Color.white);
            if (Festive)
                for (int i = 0; i < width / 18; i++)
                    Lamp(_mesh, i*18, y-14 + 5*Mathf.Abs(Mathf.Sin(i*.38f)), 1.8f,
                        i % 3 == 0 ? Theme.Gold : i % 3 == 1 ? Color.cyan : Color.red);
        }

        static float StreetUnit(float height) =>
            Mathf.Max(1f, Mathf.Floor(MenuRoadDeparture.FooterSpace(height) * .76f / PixelCitizen.Height));

        // Preserve the current stride, direction and greeting phase when changing pace.
        internal static float ChangePace(float time, float span, float unit, WalkOptions before, WalkOptions after)
        {
            float travel = span - PixelCitizen.Width * unit - 16f;
            if (travel < 6f || time <= 0 || before.Pace == after.Pace) return time;
            float old = Crossing(travel, before), next = Crossing(travel, after);
            float greeting = PixelCitizen.GreetingDuration;
            float phase = Mathf.Repeat(time + old * .5f, old * 2 + greeting + .55f);
            float mapped;
            if (phase < old) mapped = phase / old * next;
            else if (phase < old + greeting) mapped = next + (phase - old);
            else if (phase < 2 * old + greeting) mapped = next + greeting + (phase - old - greeting) / old * next;
            else mapped = next * 2 + (phase - 2 * old);
            return Mathf.Repeat(mapped - next * .5f, next * 2 + greeting + .55f);
        }

        internal readonly struct StepPose
        {
            internal readonly float center, greeting;
            internal readonly bool reverse, still;

            internal StepPose(float center, bool reverse, bool still, float greeting = -1)
            {
                this.center = center;
                this.reverse = reverse;
                this.still = still;
                this.greeting = greeting;
            }
        }

        // Start midway. A crossing takes longer on wide monitors, but the greeting
        // uses real seconds for every pace, and a narrow layout never clips the arms.
        internal static float Crossing(float travel, WalkOptions options) =>
            Mathf.Clamp(travel / 80f, 2.4f, 15f) / options.Speed;

        internal static StepPose SampleWalk(float middle, float span, float unit, float time,
            WalkOptions options, bool reduced)
        {
            float radius = span * .5f - PixelCitizen.Width * .5f * unit - 8f;
            if (reduced || radius < 3 || !(time >= 0) || float.IsInfinity(time))
                return new StepPose(middle, false, true);

            float crossing = Crossing(2f * radius, options);
            float leg = crossing + PixelCitizen.GreetingDuration;
            float phase = (time + crossing * .5f) % (leg + crossing + .55f);
            bool reverse = phase >= leg;
            if (reverse) phase -= leg;
            bool waiting = phase >= crossing;
            float offset = radius * (2f * Mathf.Min(1, phase / crossing) - 1f);
            return new StepPose(middle + (reverse ? -offset : offset), reverse, waiting,
                waiting && !reverse ? phase - crossing : -1);
        }

        internal StepPose HeroPosition(HomePromenade path) =>
            SampleWalk(path.Center, path.Width, path.Unit, _heroTime, Walk, Walk.Frozen(Ui.ReducedMotion));

        internal StepPose StreetPosition(float width, float unit) =>
            SampleWalk(width * .5f, width, unit, _heroTime, Walk, Walk.Frozen(Ui.ReducedMotion));

        internal static (float x, float y) Particle(int i, float width, float height, float time, string weather)
        {
            // Different periods prevent long diagonal rows on wide displays.
            float startX = Mathf.Repeat(i * .618034f + i % 13 * .031f, 1) * width;
            float startY = Mathf.Repeat(i * .414214f + i % 17 * .023f, 1) * height;
            bool rain = weather == "rain";
            bool snow = weather == "snow";
            float speed = rain ? 360 + i % 7 * 35 : snow ? 38 + i % 9 * 7 : 53 + i % 7 * 7;
            float gust = Mathf.Sin(time * .92f + i % 3 * .28f);
            float offset = rain ? -.19f * speed * time + 8 * gust :
                (snow ? 12 : 29) * time + (snow ? 14 : 32) * gust +
                (snow ? 7 : 16) * Mathf.Sin(i + time * (1.2f + i % 5 * .25f));
            return (Mathf.Floor(Mathf.Repeat(startX + offset, Mathf.Max(1f, width))),
                Mathf.Floor(Mathf.Repeat(startY + time * speed, Mathf.Max(1f, height))));
        }

        internal static void DrawWeather(ColorMesh mesh, float width, float height, float time, string weather)
        {
            if (weather == "clear" || !(width > 0 && height > 0)) return;
            bool rain = weather == "rain", leaves = weather == "autumn";
            int count = Mathf.Clamp(Mathf.RoundToInt(width * height / (leaves ? 23000f : 7600f)), 12, 520);
            for (int i = 0; i < count; i++)
            {
                var point = Particle(i, width, height, time, weather);
                float x = point.x, y = point.y;
                if (rain)
                {
                    int length = 3 + i % 4;
                    int thickness = i % 4 == 3 ? 2 : 1;
                    var color = new Color32(164, 220, 255, (byte)(95 + i % 4 * 25));
                    mesh.Rect(new Rect(x, y, thickness, length), color);
                    mesh.Rect(new Rect(x - 1, y + length, thickness, length), color);
                    if (thickness == 2) mesh.Rect(new Rect(x - 2, y + 2 * length, 2, 2), Color.white);
                }
                else if (leaves)
                {
                    var color = i % 3 == 0 ? new Color32(247, 185, 57, 210) :
                        i % 3 == 1 ? new Color32(222, 90, 43, 216) : new Color32(183, 68, 32, 215);
                    int tilt = Mathf.RoundToInt(2 * Mathf.Sin(i + time * 5));
                    mesh.Rect(new Rect(x, y, tilt == 0 ? 3 : 6, 3), color);
                    mesh.Rect(new Rect(x + 1 + tilt, y - 2, 2, 6), color);
                }
                else
                {
                    int size = 1 + i % 4;
                    var flake = new Color32(228, 245, 255, (byte)(110 + size * 28));
                    if (size == 4)
                    {
                        mesh.Rect(new Rect(x - 2, y, 6, 2), flake);
                        mesh.Rect(new Rect(x, y - 2, 2, 6), flake);
                    }
                    else mesh.Rect(new Rect(x, y, size, size), flake);
                }
            }
        }

        static void WeatherOnPavement(ColorMesh mesh, float width, float curb, float bottom, string weather, float time, bool moving)
        {
            if (weather == "clear") return;
            if (weather == "snow")
            {
                var snow = new Color32(214, 235, 248, 224);
                mesh.Rect(new Rect(0, curb, width, 3), snow);
                mesh.Rect(new Rect(0, bottom - 5, width, 5), snow);
                for (int x = 0; x < width; x += 54)
                    mesh.Rect(new Rect(x - 4, curb + 1, 17, 4), snow);
                return;
            }
            for (int i = 0; i * 87 < width; i++)
            {
                float x = i * 87 + i % 3 * 16;
                float y = Mathf.Lerp(curb, bottom, .2f + i % 5 * .14f);
                if (weather == "rain")
                {
                    mesh.Rect(new Rect(x, y, 36, 4), new Color32(42, 72, 101, 175));
                    mesh.Rect(new Rect(x + 5, y - 2, 23, 3), new Color32(46, 75, 96, 180));
                    mesh.Rect(new Rect(x + 8, y, 12, 2), new Color32(175, 219, 233, 190));
                    float phase = Mathf.Repeat(time * 1.65f + i * .618f, 1);
                    if (moving && phase < .7f)
                    {
                        float r = Mathf.Round(phase * 16);
                        var foam = new Color32(192, 230, 255, (byte)(210 - 230 * phase));
                        mesh.Rect(new Rect(x + 19 - r, y + 2, 2 * r + 2, 1), foam);
                        mesh.Rect(new Rect(x + 18 - r, y - r * .35f, 2, 2), foam);
                        mesh.Rect(new Rect(x + 20 + r, y - r * .35f, 2, 2), foam);
                    }
                }
                else
                {
                    mesh.Rect(new Rect(x, y, 8, 3), new Color32(195, 72, 27, 235));
                    mesh.Rect(new Rect(x + 2, y - 2, 3, 5), new Color32(249, 159, 56, 235));
                }
            }
        }

        // Visitors use the rear lane. The two sides rotate through disjoint roster slots.
        internal static int VisitorPose(int side, int count, float margin, float unit, float time, bool reduced,
            out float distance, out bool flipped, out float greeting)
        {
            distance = 0;
            flipped = side == 1;
            greeting = -1;
            if (side < 0 || side > 1 || side >= count || !(unit > 0) || margin < 96f + 12f * unit) return -1;
            float half = unit * PixelCitizen.Width * .5f;
            float stop = Mathf.Min(margin - half - 12, margin * .74f);
            if (reduced)
            {
                distance = stop;
                return side;
            }

            float start = -half - 4;
            float crossing = (stop - start) / (side == 0 ? 42f : 48f);
            float period = 2 * crossing + PixelCitizen.GreetingDuration + 1.8f;
            float clock = time + crossing * (side == 0 ? .8f : .45f);
            int round = (int)(clock / period);
            float phase = clock - round * period;
            if (phase < crossing) distance = start + phase * (stop - start) / crossing;
            else if (phase < crossing + PixelCitizen.GreetingDuration)
            {
                distance = stop;
                greeting = phase - crossing;
            }
            else
            {
                float remaining = period - 1.8f - phase;
                if (remaining <= 0) return -1;
                distance = start + remaining * (stop - start) / crossing;
                flipped = !flipped;
            }
            int slots = (count + 1 - side) / 2;
            return side + 2 * (round % slots);
        }

        internal static void DrawVisitor(ColorMesh mesh, int side, float edge, float margin, float feet,
            float unit, bool reduced, float time, PixelCitizen[] visitors, PixelCitizen hero, float darkness)
        {
            int index = VisitorPose(side, visitors.Length, margin, unit, time, reduced,
                out float distance, out bool flipped, out float greeting);
            if (index < 0) return;
            // Guests emerge from behind the cards without drawing over their borders.
            float half = PixelCitizen.Width * unit * .5f;
            if (distance < half) return;
            var visitor = visitors[index];
            if (visitor == null || visitor.Id == hero.Id) return;
            float center = Mathf.Round(edge + (side == 0 ? distance : -distance));
            int frame = reduced ? -1 : greeting >= 0
                ? PixelCitizen.GreetingFrame(side == 0 ? "wave" : "bow", greeting, false)
                : PixelCitizen.Step(time + side * .25f);
            DrawWalker(mesh, visitor, center, feet, unit, frame, flipped, darkness);
        }

        internal static void DrawWalker(ColorMesh mesh, PixelCitizen actor, float center, float feet,
            float unit, int frame, bool reverse, float darkness)
        {
            mesh.Rect(new Rect(center - unit*7, feet-2, unit*14, 4), new Color(.05f,.06f,.1f,.42f));
            if (actor.AccessoryKey == "lantern" && darkness > 0)
            {
                float hand = center + (reverse ? -4 : 4) * unit;
                for (int ring = 3; ring > 0; ring--)
                {
                    float reach = unit * (3 + ring * 2);
                    mesh.Rect(new Rect(hand - reach, feet - 5 * unit - reach * .6f, reach * 2, reach * 1.2f),
                        new Color(1f, .68f, .16f, darkness * .12f));
                }
            }
            actor.Draw(mesh, center, feet - unit * PixelCitizen.Height, unit, frame, reverse);
        }

        // The profile preview shares the actual street renderer and visitor roster.
        internal static void DrawPromenadeLayer(ColorMesh mesh, float left, float right, float ground, float k,
            float rearUnit, float time, bool reduced, WalkOptions options, float darkness,
            string weather, PixelCitizen[] visitors, PixelCitizen hero)
        {
            float span = right - left;
            if (!(span > 0) || !(k > 0)) return;
            if (options.Decor != 3 && span >= 132 * k)
            {
                bool pair = span >= 370 * k;
                float inset = Mathf.Clamp(span * .18f, 74 * k, 210 * k);
                void Prop(float x, bool mirrored)
                {
                    x = Mathf.Round(x);
                    if (options.Decor == 1) DrawLamp(mesh, x, ground, k, darkness, weather);
                    else if (options.Decor == 2) DrawGarden(mesh, x, ground, k, darkness, weather);
                    else DrawPark(mesh, x, ground, k, mirrored, weather, darkness);
                }
                if (!pair) Prop((left + right) * .5f, false);
                else
                {
                    Prop(left + inset, false);
                    Prop(right - inset, true);
                }
            }

            float lane = HomePromenade.GuestLane(span);
            if (options.Solo || visitors == null || visitors.Length == 0 || !HomePromenade.FitsGuests(span, rearUnit)) return;
            float feet = Mathf.Round(ground + 4 * k);
            DrawVisitor(mesh, 0, left, lane, feet, rearUnit, reduced, time, visitors, hero, darkness);
            DrawVisitor(mesh, 1, right, lane, feet, rearUnit, reduced, time, visitors, hero, darkness);
        }

        static void DrawLamp(ColorMesh mesh, float x, float y, float k, float darkness, string weather)
        {
            var iron = new Color(.10f, .16f, .22f);
            var trim = new Color(.35f, .47f, .52f);
            var glow = StreetLight(darkness);
            var glass = Color.Lerp(new Color(.75f, .88f, .96f), new Color(1f, .89f, .48f), glow);
            void Block(float dx, float up, float w, float h, Color color) =>
                mesh.Rect(new Rect(x + dx*k, y - up*k, w*k, h*k), color);
            Block(-12, 3, 26, 6, new Color(0,0,0,.24f));
            Block(-9, 6, 18, 6, iron);
            Block(-5, 14, 10, 10, iron);
            Block(-3, 44, 6, 34, iron);
            Block(-2, 41, 2, 30, trim);
            Block(-19, 39, 38, 4, iron);
            for (int side = -1; side <= 1; side += 2)
            {
                float offset = side * 16;
                if (glow > 0)
                {
                    for (int i = 1; i <= 4; i++)
                    {
                        float r = 6 + i * 4;
                        Block(offset - r, 46 + r, r*2, r*2, new Color(1f,.77f,.24f,.08f * glow));
                    }
                    Block(offset - 13, 4, 26, 6, new Color(1f,.79f,.38f,.26f * glow));
                }
                Block(offset - 7, 53, 14, 15, iron);
                Block(offset - 5, 51, 10, 11, glass);
                Block(offset - 2, 51, 2, 11, Color.white);
                Block(offset - 9, 54, 18, 3, iron);
                Block(offset - 5, 57, 10, 4, trim);
                Block(offset - 2, 60, 4, 3, Theme.Gold);
                if (weather == "snow") Block(offset - 9, 56, 18, 3, Color.white);
            }
        }

        static void DrawGarden(ColorMesh mesh, float x, float y, float k, float darkness, string weather)
        {
            bool autumn = weather == "autumn", snow = weather == "snow";
            void Block(float dx, float up, float w, float h, Color color) =>
                mesh.Rect(new Rect(x + dx*k, y - up*k, w*k, h*k), Color.Lerp(color, Color.black, darkness * .42f));
            var wood = new Color(.54f, .28f, .18f);
            var leaf = autumn ? new Color(.98f, .49f, .13f) : new Color(.18f, .56f, .33f);
            var shade = Color.Lerp(leaf, Color.black, .35f);
            Block(-42, 4, 84, 6, new Color(.22f,.24f,.28f));
            Block(-36, 16, 72, 15, wood);
            Block(-39, 17, 78, 4, new Color(.94f,.63f,.41f));
            for (int i = -1; i <= 1; i++)
            {
                int dx = i * 23;
                int h = i == 0 ? 53 : 39;
                Block(dx-3, h-9, 6, h-25, wood);
                Block(dx-11, h-4, 22, 18, shade);
                Block(dx-8, h, 16, 16, leaf);
                Block(dx-12, h-7, 15, 9, leaf);
                Block(dx-8, h, 16, 4, snow ? Color.white : Color.Lerp(leaf, Color.white, .24f));
                Block(dx+4, h-8, 4, 4, autumn ? Theme.Gold : new Color(1f,.36f,.42f));
                if (snow) Block(dx-12, h-6, 9, 3, Color.white);
            }
            if (snow) Block(-39, 19, 78, 3, Color.white);
        }

        // Park furniture sits behind the walkers and never extends under the footer cards.
        static void DrawPark(ColorMesh mesh, float x, float y, float k, bool right, string weather, float darkness)
        {
            var frame = Color.Lerp(new Color(.19f,.27f,.34f), new Color(.09f,.12f,.18f), darkness);
            var wood = Color.Lerp(new Color(.8f,.42f,.19f), new Color(.38f,.22f,.17f), darkness);
            var rim = Color.Lerp(wood, Color.white, .24f);
            var snow = new Color(.84f,.92f,1f);
            void Block(float offset, float up, float w, float h, Color color) =>
                mesh.Rect(new Rect(x + (right ? -offset - w : offset) * k, y - up*k, w*k, h*k), color);
            Block(-52, 4, 108, 6, new Color(0,0,0,.2f));
            for (int i = 0; i < 2; i++)
            {
                int leg = i * 54 - 45;
                Block(leg, 34, 5, 34, frame);
                Block(leg-2, 4, 9, 4, frame);
                int up = 35 - i * 9;
                Block(-50, up, 70, 7, wood);
                Block(-50, up, 70, 2, rim);
            }
            Block(-52, 17, 74, 6, frame);
            Block(-52, 18, 74, 4, wood);
            var leaf = weather == "autumn" ? new Color(.98f,.54f,.11f) : new Color(.22f,.61f,.38f);
            leaf = Color.Lerp(leaf, frame, darkness * .52f);
            Block(29, 17, 24, 17, frame);
            Block(27, 21, 28, 6, rim);
            Block(28, 31, 26, 10, leaf);
            Block(33, 37, 16, 8, leaf);
            if (weather == "snow")
            {
                Block(-50, 37, 70, 4, snow);
                Block(-52, 19, 74, 3, snow);
                Block(32, 39, 18, 5, snow);
                Block(28, 32, 10, 4, snow);
            }
            else
            {
                Block(31, 29, 4, 4, Theme.Gold);
                Block(40, 35, 4, 4, Theme.Gold);
                Block(46, 27, 4, 4, Theme.Gold);
                if (weather == "rain") Block(-52, 19, 74, 2, new Color(.6f,.76f,.9f,.75f));
            }
        }

        void DrawSidewalk(float width, float top, float height)
        {
            float k = Mathf.Clamp(height / 90, .45f, 1.15f);
            Color stone = Color.Lerp(new Color(.65f,.64f,.59f), new Color(.30f,.32f,.36f), Darkness);
            Color shade = Color.Lerp(stone, Color.black, .34f);
            Color rim = Color.Lerp(stone, Color.white, .23f);
            var steel = Color.Lerp(new Color(.74f,.79f,.81f), new Color(.49f,.55f,.62f), Darkness);
            var iron = new Color(.12f,.15f,.19f);
            float curb = top + k * 18;
            _mesh.Rect(new Rect(0, top, width, height), stone);
            for (int row = 0; row < 3; row++)
            {
                float y = curb + row * (height - k * 18) / 3;
                _mesh.Rect(new Rect(0, y, width, 2), shade);
                _mesh.Rect(new Rect(0, y+2, width, 1), rim);
                for (float x = row % 2 * -36; x < width; x += 72)
                {
                    _mesh.Rect(new Rect(x, y, 2, (height - k * 18) / 3), shade);
                    _mesh.Rect(new Rect(x+9, y+7*k, 6, 2), rim);
                    _mesh.Rect(new Rect(x+48, y+12*k, 3, 2), shade);
                }
            }
            _mesh.Rect(new Rect(0, top, width, 18*k), shade);
            for (float x = 0; x < width; x += 54)
            {
                _mesh.Rect(new Rect(x-3, curb-1, 13, 4), shade);
                _mesh.Rect(new Rect(x, top, 6, 19*k), iron);
                _mesh.Rect(new Rect(x, top, 3, 17*k), steel);
            }
            for (int rail = 0; rail < 2; rail++)
            {
                float y = top + rail * 9*k;
                _mesh.Rect(new Rect(0, y, width, 5*k), iron);
                _mesh.Rect(new Rect(0, y, width, 3*k), steel);
            }
            for (float x = 0; x < width; x += 108)
                _mesh.Rect(new Rect(x, top + 2*k, 6, 4*k), Theme.Gold);

            WeatherOnPavement(_mesh, width, curb, top + height, WeatherFor(Weather, Citizen), _weatherClock, WeatherMoving);
            bool still = Walk.Frozen(Ui.ReducedMotion);
            float unit = StreetUnit(contentRect.height);
            float feet = Mathf.Round(top + height * .91f);
            StepPose pose;
            if (BetweenCards)
            {
                var path = new HomePromenade(width, contentRect.height, NewsWidth);
                unit = path.Unit;
                DrawPromenadeLayer(_mesh, path.Left, path.Right, top + height * .70f, k,
                    path.RearUnit, _walkTime, still, Walk, Darkness, WeatherFor(Weather, Citizen), _visitors, Citizen);
                pose = HeroPosition(path);
            }
            else
            {
                pose = StreetPosition(width, unit);
            }

            float clock = _heroTime * Walk.Speed;
            int frame = pose.still ? -1 : PixelCitizen.Step(clock);
            if (pose.greeting >= 0)
                frame = PixelCitizen.GreetingFrame(Greeting, pose.greeting, still);
            DrawWalker(_mesh, Citizen, Mathf.Round(pose.center), feet, unit, frame, pose.reverse, Darkness);
        }

        void Draw(MeshGenerationContext context)
        {
            var r = contentRect;
            if (r.width < 100f || r.height < 100f) return;
            float y = MenuRoadDeparture.RoadTopY(r.height);
            float h = r.height * MenuRoadDeparture.RoadHeight;
            // The same road and footer remain in place while pages change.
            var asphaltTop = new Color(0.065f, 0.088f, 0.117f, 1f);
            var asphaltBottom = new Color(0.035f, 0.048f, 0.070f, 1f);
            _mesh.Clear();
            _mesh.VerticalGradient(new Rect(0f, y, r.width, r.height - y), asphaltTop, asphaltBottom);
            _mesh.Rect(new Rect(0f, y, r.width, 3f),
                new Color(0.74f, 0.78f, 0.77f, 0.85f));
            _mesh.Rect(new Rect(0f, r.height - 3f, r.width, 3f),
                new Color(0.45f, 0.48f, 0.47f, 0.82f));

            DrawSidewalk(r.width, y + h, r.height - y - h);
            DrawStreet(r.width, y, h);
            // Clear central dashed divider, stronger than the old tiny lamps.
            for (float x = -14f; x < r.width; x += 62f)
                _mesh.Rect(new Rect(x, y + h * 0.5f - 1.4f, 30f, 2.8f),
                    new Color(1f, 0.83f, 0.39f, 0.90f));

            // An explicit off-ramp: four-sided dark ribbon and edge markings.
            float exitX = r.width * MenuRoadDeparture.ExitStart;
            float exitY = MenuRoadDeparture.LaneY(r.height, true);
            float rampX = r.width * MenuRoadDeparture.ExitEnd;
            float rampY = y - MenuRoadDeparture.ExitRise;
            _mesh.Quad(
                new Vector2(exitX - 13f, exitY),
                new Vector2(exitX + 15f, exitY),
                new Vector2(rampX + 13f, rampY + 2f),
                new Vector2(rampX - 13f, rampY - 3f),
                asphaltTop, asphaltTop, asphaltTop, asphaltTop);
            _mesh.Quad(
                new Vector2(exitX - 12f, exitY),
                new Vector2(exitX - 9f, exitY),
                new Vector2(rampX - 9f, rampY - 1f),
                new Vector2(rampX - 12f, rampY - 3f),
                Color.white, Color.white, Color.white, Color.white);

            float race = RaceTime(SkylineLevel, _trafficTime, Ui.ReducedMotion || _trafficSpeed <= 0 || _departing);
            _mesh.Opacity = TrafficOpacity(race);
            // Pixel cars remain identifiable even in neon windows / daytime.
            for (int lane = 0; lane < 2; lane++)
            {
                bool right = lane == 1;
                int count = Count(r.width, lane);
                float cy = MenuRoadDeparture.LaneY(r.height, right);
                for (int i = 0; i < count; i++)
                {
                    float x = CarX(i, lane, r.width);
                    if (x < -90f || x > r.width + 90f) continue;
                    var paint = i % 4 == 0 ? new Color(0.94f, 0.38f, 0.31f) :
                        i % 4 == 1 ? new Color(0.22f, 0.69f, 0.76f) :
                        i % 4 == 2 ? new Color(0.93f, 0.70f, 0.28f) :
                        new Color(0.86f, 0.89f, 0.88f);
                    var kind = i == 1 && right ? Vehicle.DumpTruck : i == 2 && !right ? Vehicle.Bus : Vehicle.Car;
                    if (kind == Vehicle.DumpTruck) paint = FleetColor;
                    if (right && i == count - 1 && Paver != null)
                    {
                        kind = Vehicle.Paver;
                        paint = Paver.Primary;
                    }
                    float scale = Mathf.Min(2.4f, h / 33f);
                    PixelCar(_mesh, x, cy, paint, right, scale, kind, Darkness, Paver);
                }
            }

            _mesh.Opacity = 1f;
            if (race >= 0) Race(race, r.width, r.height, Mathf.Min(2.4f, h / 33f));

            // The exit signal turns green only after New Game is pressed.
            float signalX = rampX + 16f;
            float signalY = rampY - 1f;
            _mesh.Rect(new Rect(signalX, signalY, 3f, 39f),
                new Color(0.53f, 0.61f, 0.65f));
            _mesh.Rect(new Rect(signalX - 5f, signalY - 17f, 13f, 21f),
                new Color(0.025f, 0.055f, 0.075f));
            _mesh.Rect(new Rect(signalX - 2f, signalY - 14f, 7f, 7f),
                _departing ? new Color(0.16f, 0.98f, 0.42f) :
                    new Color(0.94f, 0.28f, 0.18f));
            if (_departing)
            {
                var p = MenuRoadDeparture.Position(DepartureProgress, r.width, r.height);
                PixelCar(_mesh, p.x, p.y, new Color(1f, 0.79f, 0.31f), true, Mathf.Min(2.6f, h / 32f), Vehicle.Car, Darkness);
            }
            if (WeatherMoving) DrawWeather(_mesh, r.width, r.height, _weatherClock, WeatherFor(Weather, Citizen));
            _mesh.Flush(context);
        }
    }
}
