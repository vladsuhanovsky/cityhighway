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
        PixelCitizen[] _visitors = System.Array.Empty<PixelCitizen>();
        internal void SetVisitors(PixelCitizen[] team)
        {
            _visitors = team ?? System.Array.Empty<PixelCitizen>();
            MarkDirtyRepaint();
        }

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
                _walkTime = 0;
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
        enum Vehicle { Car, Bus, DumpTruck, Paver }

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
            bool still = Ui.ReducedMotion;
            if (!still) _walkTime += dt;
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

        static void PixelCar(ColorMesh mesh, float x, float y, Color paint,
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

        internal static float WalkerCenter(float width, float time, bool still, out bool reverse)
        {
            // The profile card is wider than the news card. Start in the gap between them.
            float start = width * .5f + Mathf.Min(width * .035f, 50f);
            float travel = Mathf.Max(0, width - 48);
            if (still || travel < 1) { reverse = false; return start; }
            float phase = Mathf.Repeat(start - 24 + time * 54, travel * 2);
            reverse = phase > travel;
            return 24 + (reverse ? travel * 2 - phase : phase);
        }

        // Card transforms scale around the footer centre. Keep both swinging arms visible.
        internal static float HomeWalker(float width, float screenHeight, float news, float time, ref float unit,
            ref bool still, out bool reverse) =>
            HomeWalker(width, screenHeight, news, time, ref unit, ref still, out reverse, out _);

        internal static float HomeWalker(float width, float screenHeight, float news, float time, ref float unit,
            ref bool still, out bool reverse, out float greetingTime)
        {
            greetingTime = -1;
            float scale = MainMenuView.FooterScale(width, screenHeight, news);
            float cards = MainMenuView.ProfileWidth + news;
            float gap = (MainMenuView.FooterWidth(width / scale, news) - cards) * scale;
            float middle = (width + (MainMenuView.ProfileWidth - news) * scale) / 2;
            unit = Mathf.Min(unit, Mathf.Max(.25f, (gap - 4) / PixelCitizen.Width));
            float radius = (gap - unit * PixelCitizen.Width - 4) / 2;
            reverse = false;
            if (still || radius < 3)
            {
                if (!still) greetingTime = time % 7;
                still = true;
                return middle;
            }

            float crossing = Mathf.Max(1.15f, radius * 2 / 32);
            const float pause = .55f;
            float leg = crossing + PixelCitizen.GreetingDuration;
            float phase = (time + crossing / 2) % (leg + crossing + pause);
            reverse = phase >= leg;
            if (reverse) phase -= leg;
            still = phase >= crossing;
            if (still && !reverse) greetingTime = phase - crossing;
            float offset = radius * (2 * Mathf.Min(1, phase / crossing) - 1);
            return middle + (reverse ? -offset : offset);
        }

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

        internal static float SidewalkMargin(float width, float height, float news)
        {
            if (!(width > 0 && height > 0 && news > 0)) return 0;
            float scale = MainMenuView.FooterScale(width, height, news);
            return Mathf.Max(0, (width - MainMenuView.FooterWidth(width / scale, news) * scale) * .5f);
        }

        // Even and odd slots walk on opposite sides. A costume changes only off screen.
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

        void DrawVisitor(int side, float width, float margin, float feet, float unit, bool reduced)
        {
            int index = VisitorPose(side, _visitors.Length, margin, unit, _walkTime, reduced,
                out float distance, out bool flipped, out float greeting);
            if (index < 0) return;
            var visitor = _visitors[index];
            if (visitor == null || visitor.Id == Citizen.Id) return;
            float center = Mathf.Round(side == 0 ? distance : width - distance);
            int frame = reduced ? -1 : greeting >= 0
                ? PixelCitizen.GreetingFrame(side == 0 ? "wave" : "bow", greeting, false)
                : PixelCitizen.Step(_walkTime + side * .25f);
            DrawWalker(visitor, center, feet, unit, frame, flipped);
        }

        void DrawWalker(PixelCitizen actor, float center, float feet, float unit, int frame, bool reverse)
        {
            _mesh.Rect(new Rect(center - unit*7, feet-2, unit*14, 4), new Color(.05f,.06f,.1f,.42f));
            if (actor.AccessoryKey == "lantern" && Darkness > 0)
            {
                float hand = center + (reverse ? -4 : 4) * unit;
                for (int ring = 3; ring > 0; ring--)
                {
                    float reach = unit * (3 + ring * 2);
                    _mesh.Rect(new Rect(hand - reach, feet - 5 * unit - reach * .6f, reach * 2, reach * 1.2f),
                        new Color(1f, .68f, .16f, Darkness * .12f));
                }
            }
            actor.Draw(_mesh, center, feet - unit * PixelCitizen.Height, unit, frame, reverse);
        }

        // Park furniture sits behind the walkers and never extends under the footer cards.
        void DrawPark(float x, float y, float k, bool right, string weather)
        {
            var frame = Color.Lerp(new Color(.19f,.27f,.34f), new Color(.09f,.12f,.18f), Darkness);
            var wood = Color.Lerp(new Color(.8f,.42f,.19f), new Color(.38f,.22f,.17f), Darkness);
            var rim = Color.Lerp(wood, Color.white, .24f);
            var snow = new Color(.84f,.92f,1f);
            void Block(float offset, float up, float w, float h, Color color) =>
                _mesh.Rect(new Rect(x + (right ? -offset - w : offset) * k, y - up*k, w*k, h*k), color);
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
            leaf = Color.Lerp(leaf, frame, Darkness * .52f);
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
            bool still = Ui.ReducedMotion;
            float unit = Mathf.Max(1f, Mathf.Floor(height * .76f / PixelCitizen.Height));
            bool reverse;
            if (BetweenCards)
            {
                float margin = SidewalkMargin(width, contentRect.height, NewsWidth);
                if (margin >= 160f * k)
                {
                    string weather = WeatherFor(Weather, Citizen);
                    float x = Mathf.Round(margin * .48f);
                    DrawPark(x, top + height * .78f, k, false, weather);
                    DrawPark(width - x, top + height * .78f, k, true, weather);
                }
                float ground = Mathf.Round(top + height * .94f);
                DrawVisitor(0, width, margin, ground, unit, still);
                DrawVisitor(1, width, margin, ground, unit, still);
            }
            float greetingTime = -1;
            float center = Mathf.Round(BetweenCards
                ? HomeWalker(width, contentRect.height, NewsWidth, _walkTime, ref unit, ref still, out reverse, out greetingTime)
                : WalkerCenter(width, _walkTime, still, out reverse));
            float feet = Mathf.Round(top + height * .91f);
            int frame = still ? -1 : PixelCitizen.Step(_walkTime);
            if (greetingTime >= 0)
                frame = PixelCitizen.GreetingFrame(Greeting, greetingTime, Ui.ReducedMotion);
            DrawWalker(Citizen, center, feet, unit, frame, reverse);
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
