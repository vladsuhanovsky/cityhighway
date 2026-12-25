using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>
    /// Быстрый «цветной меш»: прямоугольники, треугольники и полосы с цветом в каждой вершине — для градиентов
    /// и сотен окон без тесселяции Painter2D. Сбрасывается в MeshGenerationContext кусками до 60 000 вершин.
    /// </summary>
    public sealed class ColorMesh
    {
        readonly List<Vertex> _vertices = new List<Vertex>();
        readonly List<float> _stops = new List<float>(35);
        readonly List<ushort> _indices = new List<ushort>();
        readonly List<(Vertex[] v, ushort[] i)> _chunks = new List<(Vertex[], ushort[])>();

        public void Clear()
        {
            SetLean(0f, 0f);
            _vertices.Clear();
            _indices.Clear();
            _chunks.Clear();
        }

        void Room(int vertices)
        {
            if (_vertices.Count + vertices <= 60000) return;
            _chunks.Add((_vertices.ToArray(), _indices.ToArray()));
            _vertices.Clear();
            _indices.Clear();
        }

        float _baseY, _lean;

        internal void SetLean(float baseY, float lean)
        {
            _baseY = baseY;
            _lean = lean;
        }

        internal float Opacity = 1f;
        Vertex V(Vector2 p, Color c) => new Vertex
        {
            position = new Vector3(p.x + (_baseY - p.y) * _lean, p.y, Vertex.nearZ),
            tint = new Color(c.r, c.g, c.b, c.a * Opacity)
        };

        /// <summary>Четырёхугольник a-b-c-d (по часовой) со своими цветами вершин.</summary>
        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            Room(4);
            ushort s = (ushort)_vertices.Count;
            _vertices.Add(V(a, ca));
            _vertices.Add(V(b, cb));
            _vertices.Add(V(c, cc));
            _vertices.Add(V(d, cd));
            _indices.Add(s);
            _indices.Add((ushort)(s + 1));
            _indices.Add((ushort)(s + 2));
            _indices.Add(s);
            _indices.Add((ushort)(s + 2));
            _indices.Add((ushort)(s + 3));
        }

        public void Rect(Rect r, Color color) =>
            Quad(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), color, color, color, color);

        /// <summary>Вертикальный градиент: top — цвет сверху, bottom — снизу.</summary>
        public void VerticalGradient(Rect r, Color top, Color bottom) =>
            Quad(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), top, top, bottom, bottom);

        public void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            Room(3);
            ushort s = (ushort)_vertices.Count;
            _vertices.Add(V(a, color));
            _vertices.Add(V(b, color));
            _vertices.Add(V(c, color));
            _indices.Add(s);
            _indices.Add((ushort)(s + 1));
            _indices.Add((ushort)(s + 2));
        }

        /// <summary>
        /// Скруглённый прямоугольник с горизонтальным градиентом: colorAt(t) даёт цвет для доли ширины t (0..1).
        /// Строится вертикальными полосками; у скруглений полоски чаще, чтобы край был гладким.
        /// </summary>
        public void RoundRectGradient(Rect r, float radius, Func<float, Color> colorAt)
        {
            radius = Mathf.Min(radius, Mathf.Min(r.width, r.height) * .5f);
            var xs = _stops;
            xs.Clear();
            const int cornerSteps = 8, middleSteps = 18;
            for (int i = 0; i <= cornerSteps; i++) xs.Add(r.xMin + radius * i / cornerSteps);
            for (int i = 1; i < middleSteps; i++) xs.Add(Mathf.Lerp(r.xMin + radius, r.xMax - radius, i / (float)middleSteps));
            for (int i = 0; i <= cornerSteps; i++) xs.Add(r.xMax - radius + radius * i / cornerSteps);
            float Inset(float x)
            {
                float d = x < r.xMin + radius ? r.xMin + radius - x : x > r.xMax - radius ? x - (r.xMax - radius) : 0f;
                if (d <= 0f || radius <= 0f) return 0f;
                return radius - Mathf.Sqrt(Mathf.Max(0f, radius * radius - d * d));
            }
            for (int i = 0; i < xs.Count - 1; i++)
            {
                float x0 = xs[i], x1 = xs[i + 1];
                if (x1 - x0 < 0.01f) continue;
                float i0 = Inset(x0), i1 = Inset(x1);
                var c0 = colorAt((x0 - r.xMin) / r.width);
                var c1 = colorAt((x1 - r.xMin) / r.width);
                Quad(new Vector2(x0, r.yMin + i0), new Vector2(x1, r.yMin + i1), new Vector2(x1, r.yMax - i1), new Vector2(x0, r.yMax - i0), c0, c1, c1, c0);
            }
        }

        public void Flush(MeshGenerationContext context)
        {
            foreach (var (v, i) in _chunks)
            {
                if (v.Length == 0 || i.Length == 0) continue;
                var mesh = context.Allocate(v.Length, i.Length);
                mesh.SetAllVertices(v);
                mesh.SetAllIndices(i);
            }
            // Обычный кадр помещается в одну порцию. Заполняем буфер Unity
            // напрямую, без промежуточных копий массивов при каждой отрисовке.
            if (_vertices.Count > 0)
            {
                var mesh = context.Allocate(_vertices.Count, _indices.Count);
                for (int i = 0; i < _vertices.Count; i++) mesh.SetNextVertex(_vertices[i]);
                for (int i = 0; i < _indices.Count; i++) mesh.SetNextIndex(_indices[i]);
            }
            _vertices.Clear();
            _indices.Clear();
            _chunks.Clear();
        }
    }

    /// <summary>
    /// Живой фон главного меню: небо, солнце или луна со звёздами, три слоя московских небоскрёбов
    /// (дальние силуэты, сталинские высотки со шпилями, стеклянные башни Сити), горящие окна, эстакада и шоссе
    /// с бегущими огнями машин. Слои сдвигаются за мышью (параллакс), освещение плавно меняется: день, закат, ночь.
    /// </summary>
    public sealed class MenuBackground : VisualElement
    {
        /// <summary>Режим света: игровой цикл, всегда день или всегда ночь.</summary>
        public enum LightMode { Auto, Day, Night }

        sealed class Building
        {
            public float X, Width, Height;   // в долях ширины и высоты окна
            public int Kind;                 // 0 — коробка, 1 — высотка со шпилем, 2 — стеклянная башня
            public int Seed, Unlock;
            public float Impulse, Start;
        }

        struct Palette3
        {
            public Color SkyDayTop, SkyDayBottom, SkyNightTop, SkyNightBottom, Window, WindowAlt, Glass;
        }

        static readonly Palette3[] Palettes =
        {
            // «Синий час» — по умолчанию.
            new Palette3
            {
                SkyDayTop = new Color(0.29f, 0.56f, 0.76f), SkyDayBottom = new Color(0.66f, 0.83f, 0.93f),
                SkyNightTop = new Color(0.025f, 0.055f, 0.22f), SkyNightBottom = new Color(0.12f, 0.21f, 0.31f),
                Window = new Color(1f, 0.82f, 0.48f), WindowAlt = new Color(0.98f, 0.93f, 0.75f), Glass = new Color(0.55f, 0.75f, 0.90f)
            },
            // «Закат».
            new Palette3
            {
                SkyDayTop = new Color(0.95f, 0.61f, 0.42f), SkyDayBottom = new Color(1f, 0.85f, 0.66f),
                SkyNightTop = new Color(0.17f, 0.06f, 0.21f), SkyNightBottom = new Color(0.36f, 0.16f, 0.27f),
                Window = new Color(1f, 0.70f, 0.36f), WindowAlt = new Color(1f, 0.86f, 0.62f), Glass = new Color(0.98f, 0.70f, 0.55f)
            },
            // «Неон».
            new Palette3
            {
                SkyDayTop = new Color(0.23f, 0.25f, 0.48f), SkyDayBottom = new Color(0.56f, 0.49f, 0.76f),
                SkyNightTop = new Color(0.03f, 0.03f, 0.07f), SkyNightBottom = new Color(0.11f, 0.06f, 0.21f),
                Window = new Color(0.35f, 0.95f, 0.95f), WindowAlt = new Color(1f, 0.40f, 0.85f), Glass = new Color(0.55f, 0.50f, 0.95f)
            }
        };

        public static readonly string[] PaletteNames = { "Синий час", "Закат", "Неон" };

        /// <summary>Цвета палитры для превью в настройках: небо сверху и снизу, окна.</summary>
        public static (Color top, Color bottom, Color window) PreviewColors(int palette, bool night)
        {
            var p = Palettes[Mathf.Clamp(palette, 0, Palettes.Length - 1)];
            return night ? (p.SkyNightTop, p.SkyNightBottom, p.Window) : (p.SkyDayTop, p.SkyDayBottom, p.WindowAlt);
        }

        internal int SkylineLevel = 1;
        internal int Awards;
        internal float Darkness => Night;
        // The foreground highway owns the clock for both lanes and the overpass.
        internal float OverpassTime { get; private set; }
        internal bool InteractiveBuildings = true;
        internal static float CycleHour(float seconds) =>
            13f + 10f * Mathf.PingPong(0.55f + seconds / 120f, 1f);

        readonly List<Building>[] _layers = { new List<Building>(), new List<Building>(), new List<Building>() };
        readonly ColorMesh _mesh = new ColorMesh();
        float _time;
        // Ручное переключение смешивает видимое освещение, а не скорость игровых часов.
        internal struct LightTransition
        {
            internal const float Duration = 2.4f;
            LightMode _mode;
            float _from, _elapsed;
            public float Night { get; private set; }

            internal LightTransition(float hour)
            {
                _mode = LightMode.Auto;
                _elapsed = Duration;
                Night = _from = AtHour(hour);
            }

            internal static float AtHour(float hour) => Smooth(16f, 23f, hour);

            internal void Advance(LightMode mode, float autoHour, float dt, bool reduced)
            {
                if (_mode != mode)
                {
                    _from = Night;
                    _mode = mode;
                    _elapsed = 0f;
                }
                float target = mode == LightMode.Auto ? AtHour(autoHour) : mode == LightMode.Day ? 0f : 1f;
                // При сниженной анимации оставляем только короткое растворение без движения дисков.
                _elapsed = Mathf.Min(Duration, _elapsed + Mathf.Max(0f, dt) * (reduced ? 4f : 1f));
                Night = Mathf.Lerp(_from, target, Smooth(0f, Duration, _elapsed));
            }
        }

        LightTransition _light = new LightTransition(CycleHour(0f));
        Vector2 _pointer = new Vector2(0.5f, 0.5f), _smoothPointer = new Vector2(0.5f, 0.5f);

        public LightMode Mode = LightMode.Auto;
        public int PaletteIndex;
        public MenuBackground() : this(LightMode.Auto) { }

        internal MenuBackground(LightMode initialMode)
        {
            Mode = initialMode;
            _light.Advance(Mode, CycleHour(0f), LightTransition.Duration, false);
            pickingMode = PickingMode.Ignore;
            Ui.Fill(this);
            generateVisualContent += Draw;
            Generate();
        }

        /// <summary>Положение мыши в долях окна (0..1) — для параллакса.</summary>
        Building _hovered;
        bool _tracking;

        internal static float Sway(float age, float impulse)
        {
            if (impulse == 0f || age <= 0f || age >= 1.2f) return 0f;
            return impulse * Mathf.Sin(age * Mathf.PI * 10f / 3f) * Mathf.Exp(-age * 3.8f);
        }

        static Vector2 LayerOffset(int layer, Vector2 parallax)
        {
            float shift = layer == 0 ? 8f : layer == 1 ? 18f : 32f;
            return new Vector2(-parallax.x * shift, -parallax.y * shift * .35f);
        }

        internal static bool HitsFacade(int kind, float width, float height, float x, float y)
        {
            if (width <= 0f || height <= 0f || x < 0f || x > width) return false;
            if (kind == 2) return y >= RoofDrop(width, x);
            if (kind != 1) return y >= 0f;
            float dx = Mathf.Abs(x / width - .5f);
            if (y >= .35f * height) return true;
            if (y >= .18f * height) return dx <= .32f;
            if (y >= .06f * height) return dx <= .18f;
            return y >= -.1f * height && dx <= .08f * (y / height + .1f) / .17f;
        }

        Building HitBuilding(Vector2 point, Vector2 size)
        {
            float horizon = MenuRoadDeparture.RoadTopY(size.y);
            if (point.y >= horizon) return null;
            var parallax = (_smoothPointer - new Vector2(.5f, .5f)) * 2f;
            for (int layer = 2; layer >= 0; layer--)
            {
                var offset = LayerOffset(layer, parallax);
                var buildings = _layers[layer];
                for (int i = buildings.Count - 1; i >= 0; i--)
                {
                    var b = buildings[i];
                    if (b.Unlock > SkylineLevel) continue;
                    float h = size.y * b.Height;
                    float x = point.x - size.x * b.X - offset.x;
                    float y = point.y - horizon + h - offset.y;
                    if (HitsFacade(b.Kind, size.x * b.Width, h, x, y)) return b;
                }
            }
            return null;
        }

        public void ResetHover()
        {
            _hovered = null;
            _tracking = false;
        }

        public void SetPointer(Vector2 normalized)
        {
            Vector2 previous = _pointer;
            _pointer = normalized;
            var size = contentRect.size;
            if (Ui.ReducedMotion || !InteractiveBuildings || !(size.x > 0f && size.y > 0f))
            {
                ResetHover();
                return;
            }
            // При быстром движении курсор может пересечь несколько узких домов между событиями.
            int steps = _tracking ? Mathf.Clamp(Mathf.CeilToInt((normalized - previous).magnitude * 65f), 1, 24) : 1;
            _tracking = true;
            for (int i = 1; i <= steps; i++)
            {
                var point = Vector2.Scale(Vector2.Lerp(previous, normalized, i / (float)steps), size);
                var b = HitBuilding(point, size);
                if (b == _hovered) continue;
                _hovered = b;
                if (b == null || (b.Impulse != 0f && _time - b.Start < .45f)) continue;
                b.Start = _time;
                b.Impulse = normalized.x < previous.x ? -.024f : .024f;
            }
        }

        /// <summary>Сейчас ночь (больше половины)? Для подписи режима.</summary>
        public bool IsNight => Night > 0.5f;

        public void Tick(float dt) => Tick(dt, OverpassTime +
            (Ui.ReducedMotion || float.IsNaN(dt) || float.IsInfinity(dt) ? 0f : Mathf.Max(0f, dt)));

        internal void Tick(float dt, float trafficTime)
        {
            OverpassTime = trafficTime;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) dt = 0f;
            if (!Ui.ReducedMotion) _time += dt;
            _light.Advance(Mode, CycleHour(_time), dt, Ui.ReducedMotion);
            _smoothPointer = Ui.ReducedMotion ? new Vector2(.5f, .5f) :
                Vector2.Lerp(_smoothPointer, _pointer, 1f - Mathf.Exp(-dt * 4f));
            MarkDirtyRepaint();
        }

        // ------------------------------------------------------------------ Свет

        float Night => _light.Night;
        float Dusk => 4f * Night * (1f - Night);

        internal static Vector2 DiscPosition(bool moon, float night, bool reduced)
        {
            float t = moon ? 1f - night : night;
            if (reduced) t = 0f;
            return moon ? new Vector2(.18f - .07f * t, .22f + .41f * t * t)
                        : new Vector2(.76f + .11f * t, .26f + .54f * t * t);
        }

        static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01(Mathf.InverseLerp(from, to, x));
            return t * t * (3f - 2f * t);
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // ------------------------------------------------------------------ Город

        void Generate()
        {
            var random = new System.Random(2026);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
            // Дальний слой — сплошная гряда невысоких силуэтов.
            for (float x = -0.12f; x < 1.12f;)
            {
                float w = Range(0.025f, 0.06f);
                _layers[0].Add(new Building { X = x, Width = w, Height = Range(0.16f, 0.32f), Kind = 0, Seed = random.Next() });
                x += w * Range(0.7f, 1.0f);
            }
            // Средний слой — жилые дома и две сталинские высотки со шпилями.
            for (float x = -0.12f; x < 1.12f;)
            {
                float w = Range(0.035f, 0.075f);
                _layers[1].Add(new Building { X = x, Width = w, Height = Range(0.12f, 0.26f), Kind = 0, Seed = random.Next() });
                x += w + Range(0.004f, 0.02f);
            }
            // Высотки и Сити — по сторонам, чтобы их не закрывало меню посередине.
            _layers[1].Add(new Building { X = 0.10f, Width = 0.07f, Height = 0.44f, Kind = 1, Seed = 11 });
            _layers[1].Add(new Building { X = 0.27f, Width = 0.06f, Height = 0.38f, Kind = 1, Seed = 23 });
            // Ближний слой — кластер стеклянных башен Сити справа и дома пониже.
            for (float x = -0.12f; x < 1.12f;)
            {
                float w = Range(0.045f, 0.09f);
                bool city = x > 0.68f && x < 0.86f;
                _layers[2].Add(new Building
                {
                    X = x, Width = w, Height = city ? Range(0.38f, 0.55f) : Range(0.12f, 0.24f),
                    Kind = city ? 2 : 0, Seed = random.Next()
                });
                x += w + Range(0.006f, 0.03f);
            }
            for (int i = 0; i < 4; i++)
                _layers[1].Add(new Building { X = i % 2 == 0 ? .19f + i * .06f : .91f - (i - 1) * .15f,
                    Width = .045f, Height = .36f + i * .037f, Kind = i % 2 + 1, Seed = 220 + i, Unlock = 2 + i * 3 });
            // Высокие — позади низких в своём слое.
            foreach (var layer in _layers) layer.Sort((a, b) => b.Height.CompareTo(a.Height));
        }

        // События используют время меню. Между пролётами сцена остаётся спокойной.
        internal static float SkyEvent(float seconds, float period, float duration, bool reduced)
        {
            if (reduced || duration <= 0f || period < duration) return -1f;
            float elapsed = Mathf.Repeat(seconds, period);
            return elapsed < duration ? elapsed / duration : -1f;
        }

        // Short, staggered flights leave the centre clear between events.
        void DrawRewards(float width, float horizon, float night)
        {
            if (SkylineLevel < 5 || Ui.ReducedMotion) return;
            Color ink = new Color32(23, 36, 61, 255), ice = new Color32(156, 232, 249, 255);
            Color gold = new Color32(255, 190, 53, 255), red = new Color32(247, 66, 83, 255);
            float x = 0, y = 0;
            void Pixel(float dx, float dy, float w, float h, Color paint) =>
                _mesh.Rect(new Rect(Mathf.Round(x + dx * 3), Mathf.Round(y + dy * 3), w * 3, h * 3), paint);
            float t = SkyEvent(_time, 41, 15, false);
            if (t >= 0)
            {
                x = Mathf.Lerp(-85, width + 85, t);
                y = horizon * .19f + 14 * Mathf.Sin(t * 11);
                int rotor = 5 + Mathf.RoundToInt(10 * Mathf.Abs(Mathf.Cos(_time * 16)));
                Pixel(-rotor,-10,rotor*2,1,ink);
                Pixel(-1,-9,2,4,ink);
                Pixel(-16,-4,12,2,gold);
                Pixel(-17,-6,3,4,red);
                Pixel(-16,-5,1,6,ink);
                Pixel(-18,-3,5,1,ice);
                Pixel(-7,-6,12,9,ink);
                Pixel(-6,-5,12,7,gold);
                Pixel(4,-4,4,5,ink);
                Pixel(8,-2,2,3,ink);
                Pixel(1,-5,4,4,ice);
                Pixel(5,-3,2,2,ice);
                Pixel(-4,-4,3,3,ink);
                Pixel(-3,3,1,2,ink);
                Pixel(4,3,1,2,ink);
                Pixel(-6,5,14,1,ink);
                Pixel(7,4,2,1,ink);
                if (night > .55f)
                {
                    var top = new Vector2(x+20,y+4);
                    var beam = new Color(1,.92f,.65f,.2f*night);
                    _mesh.Quad(top,top+Vector2.right*6,top+new Vector2(115,170),top+new Vector2(25,170),
                        beam,beam,Color.clear,Color.clear);
                }
            }
            if (SkylineLevel >= 15 && (t = SkyEvent(_time + 54, 62, 32, false)) >= 0)
            {
                x = width * (.89f - t * .19f);
                y = Mathf.Lerp(horizon*.8f, -70, t) + 10*Mathf.Sin(12*t);
                Pixel(-4,-9,8,15,red); Pixel(-7,-6,14,10,red);
                Pixel(-2,-9,4,15,gold); Pixel(-2,6,4,2,ink);
                Pixel(-2,10,4,3,gold); Pixel(-3,7,1,4,ink); Pixel(2,7,1,4,ink);
            }
            if (SkylineLevel >= 20 && night > .45f)
            {
                x = width*.19f; y = horizon*.28f;
                float glow = (night-.45f)*(.75f+.23f*Mathf.Sin(_time));
                for (int i=0;i<7;i++)
                {
                    int dx=i*7, dy=i<3 ? i*2 : i==6 ? 4 : i==5 ? 13 : i==4 ? 14 : 6;
                    Pixel(dx-1,dy,3,1,new Color(.8f,.94f,1,glow));
                    Pixel(dx,dy-1,1,3,new Color(.8f,.94f,1,glow));
                }
            }
            if (SkylineLevel >= 25 && (t = SkyEvent(_time+53,73,28,false)) >= 0)
            {
                x = Mathf.Lerp(width+100,-100,t); y = horizon*.34f + 8*Mathf.Cos(9*t);
                Pixel(11,-7,4,14,red); Pixel(-15,-3,28,6,ice);
                Pixel(-11,-5,20,10,ice); Pixel(-13,1,25,2,red);
                Pixel(-5,5,8,3,ink); Pixel(-4,5,6,1,gold);
                for(int i=-2;i<=2;i++) Pixel(i*3,-2,2,2,ink);
            }
            if (SkylineLevel >= 30 && night > .55f)
            {
                for (int i=0;i<96;i++)
                {
                    float f=i/96f;
                    float a=(night-.55f)*Mathf.Sin(f*Mathf.PI)*(.27f+.11f*Mathf.Sin(_time*.3f));
                    float h= horizon*(.16f+.065f*Mathf.Sin(f*15+_time*.4f));
                    float left = i * width / 96f, right = (i+1) * width / 96f;
                    var green = new Color(.14f,.95f,.8f,a);
                    var blue = new Color(.4f,.77f,1,a*.22f);
                    _mesh.Quad(new Vector2(left,0), new Vector2(right,0), new Vector2(right,h), new Vector2(left,h),
                        Color.clear, Color.clear, green, green);
                    _mesh.Quad(new Vector2(left,h), new Vector2(right,h), new Vector2(right,h+20), new Vector2(left,h+20),
                        green, green, blue, blue);
                }
            }
            if (SkylineLevel >= 35 && (t = SkyEvent(_time+33,51,6,false)) >= 0)
            {
                for(int i=-1;i<=1;i++)
                {
                    x = Mathf.Lerp(-130,width+220,t) - Mathf.Abs(i)*50;
                    y = horizon*(.4f-.26f*t)+i*27;
                    Pixel(-39,0,38,1,i==0?gold:i==1?red:ice);
                    Pixel(-4,-1,9,2,ink); Pixel(-2,-3,2,6,ink); Pixel(5,0,2,1,ice);
                }
            }
            if (SkylineLevel >= 40 && night > .5f)
            {
                for (int i=0;i<3;i++)
                {
                    t = SkyEvent(_time+31-i*.75f,35,2.4f,false);
                    if (t<0) continue;
                    x=width*(i==0?.17f:i==1?.86f:.76f);
                    y=horizon*(i==1?.26f:.35f)+50*t*t;
                    Color c=i==0?gold:i==1?red:ice;
                    c.a=(1-t)*night;
                    for(int j=0;j<20;j++)
                    {
                        float radius=(1-(1-t)*(1-t))*(j%2==0?27:16);
                        Pixel(radius*Mathf.Cos(j*Mathf.PI*.1f),radius*Mathf.Sin(j*Mathf.PI*.1f),2,2,c);
                    }
                }
            }
            if (SkylineLevel >= 45 && night > .5f)
                for(int i=0;i<8;i++)
                {
                    t = SkyEvent(_time+40-i*1.6f,55,18,false);
                    if (t<0) continue;
                    x=width*(i%2==0?.12f:.77f)+i*19+34*Mathf.Sin(t*5+i);
                    y=horizon*(1-t)-25;
                    Pixel(-3,-4,6,8,new Color(1,.52f,.18f,.18f));
                    Pixel(-2,-3,4,5,red); Pixel(-1,-2,2,5,gold); Pixel(-1,3,2,1,ink);
                }
        }

        void DrawSkyEvents(float width, float horizon, float night, Vector2 parallax)
        {
            float flock = SkyEvent(_time + 3f, 43f, 24f, Ui.ReducedMotion);
            if (flock >= 0f && night < .8f)
            {
                var ink = new Color(.07f, .14f, .24f, .8f - night);
                float lead = Mathf.Lerp(width + 20f, -100f, flock) - parallax.x * 9f;
                for (int i = 0; i < 5; i++)
                {
                    int rank = (i + 1) / 2;
                    float x = Mathf.Round(lead + rank * 30f + (i % 2) * 6f);
                    float y = Mathf.Round(horizon * (.29f - .09f * flock)
                        + (i % 2 == 0 ? 1 : -1) * rank * 10f + 3f * Mathf.Sin(_time + i) - parallax.y * 4f);
                    float beat = Mathf.Round(2f * Mathf.Sin(_time * 4f + i * 1.7f));
                    _mesh.Rect(new Rect(x - 2f, y, 4f, 2f), ink);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        _mesh.Rect(new Rect(x + side * 3f - 2f, y + beat, 4f, 2f), ink);
                        _mesh.Rect(new Rect(x + side * 6f - 2f, y + beat * 2f, 4f, 2f), ink);
                    }
                }
            }

            float trail = SkyEvent(_time + 9f, 31f, 1.8f, Ui.ReducedMotion);
            if (trail < 0f || night <= .65f) return;
            float alpha = Smooth(.65f, 1f, night) * Mathf.Sin(trail * Mathf.PI);
            var head = new Vector2(width * (.88f - .2f * trail), horizon * (.08f + .2f * trail));
            var tail = head + new Vector2(width * .046f, -horizon * .046f);
            var bright = new Color(.87f, .95f, 1f, alpha);
            var fade = new Color(.65f, .84f, 1f, 0f);
            _mesh.Quad(head, tail, tail + Vector2.up, head + Vector2.up * 2f, bright, fade, fade, bright);
            _mesh.Rect(new Rect(head.x - 1f, head.y - 1f, 3f, 3f), bright);
        }

        void Draw(MeshGenerationContext context)
        {
            var r = contentRect;
            if (float.IsNaN(r.width) || r.width < 50f || r.height < 50f) return;
            var pal = Palettes[Mathf.Clamp(PaletteIndex, 0, Palettes.Length - 1)];
            float night = Night, dusk = Dusk;
            var parallax = (_smoothPointer - new Vector2(0.5f, 0.5f)) * 2f; // −1..1
            float horizon = MenuRoadDeparture.RoadTopY(r.height);

            _mesh.Clear();
            // Небо: день ↔ ночь, у горизонта к закату — тёплая полоса.
            var top = Color.Lerp(pal.SkyDayTop, pal.SkyNightTop, night);
            var bottom = Color.Lerp(pal.SkyDayBottom, pal.SkyNightBottom, night);
            top = Color.Lerp(top, new Color(.93f, .39f, .29f), dusk * .91f);
            bottom = Color.Lerp(bottom, new Color(1f, .72f, .42f), dusk);
            // Полоса персикового света ниже середины неба. В полдень и ночью
            // сохраняем исходный градиент выбранной палитры.
            float band = horizon * .62f;
            var middle = Color.Lerp(Color.Lerp(top, bottom, .62f), new Color(1f, .52f, .36f), dusk * .85f);
            _mesh.VerticalGradient(new Rect(0f, 0f, r.width, band), top, middle);
            _mesh.VerticalGradient(new Rect(0f, band, r.width, horizon - band), middle, bottom);
            _mesh.Rect(new Rect(0f, horizon, r.width, r.height - horizon), Color.Lerp(new Color(0.18f, 0.22f, 0.26f), new Color(0.05f, 0.06f, 0.09f), night));
            _mesh.Flush(context);

            var p = context.painter2D;
            // Звёзды ночью — мерцают, чуть сдвигаются за мышью.
            if (night > 0f)
            {
                for (int i = 0; i < 90; i++)
                {
                    float sx = Hash(i, 1) * r.width - parallax.x * 4f;
                    float sy = Hash(i, 2) * horizon * 0.75f - parallax.y * 3f;
                    float twinkle = 0.6f + 0.4f * Mathf.Sin(_time * (1.5f + Hash(i, 3) * 2f) + i);
                    p.fillColor = new Color(1f, 1f, 1f, 0.75f * night * twinkle);
                    p.BeginPath();
                    p.Arc(new Vector2(sx, sy), 0.8f + Hash(i, 4) * 1.2f, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Fill();
                }
            }
            // Обе дуги вынесены за центральную колонку кнопок.
            var skySize = new Vector2(r.width, horizon);
            if (night < 1f)
            {
                var sun = Vector2.Scale(DiscPosition(false, night, Ui.ReducedMotion), skySize) - parallax * 6f;
                var sunColor = Color.Lerp(new Color(1f, 0.95f, 0.75f), new Color(1f, 0.62f, 0.32f), dusk);
                for (int ring = 4; ring >= 1; ring--)
                {
                    p.fillColor = new Color(sunColor.r, sunColor.g, sunColor.b, 0.08f * (1f - night));
                    p.BeginPath();
                    p.Arc(sun, 34f + ring * 16f, Angle.Degrees(0f), Angle.Degrees(360f));
                    p.Fill();
                }
                p.fillColor = new Color(sunColor.r, sunColor.g, sunColor.b, 1f - night);
                p.BeginPath();
                p.Arc(sun, 34f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }
            if (night > 0f)
            {
                var moon = Vector2.Scale(DiscPosition(true, night, Ui.ReducedMotion), skySize) - parallax * 6f;
                p.fillColor = new Color(0.95f, 0.95f, 0.88f, 0.10f * night);
                p.BeginPath();
                p.Arc(moon, 60f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.fillColor = new Color(0.96f, 0.95f, 0.88f, night);
                p.BeginPath();
                // Единый силуэт полумесяца не закрашивает небо и звёзды при появлении.
                p.MoveTo(moon + new Vector2(4f, -26f));
                p.BezierCurveTo(moon + new Vector2(-36f, -24f), moon + new Vector2(-34f, 27f), moon + new Vector2(1f, 26f));
                p.QuadraticCurveTo(moon + new Vector2(17f, 26f), moon + new Vector2(25f, 9f));
                p.BezierCurveTo(moon + new Vector2(4f, 18f), moon + new Vector2(-11f, -8f), moon + new Vector2(4f, -26f));
                p.ClosePath();
                p.Fill();
            }

            // Нижняя кромка облаков подхватывает цвет заката.
            for (int i = 0; i < 7; i++)
            {
                float x = Mathf.Repeat(Hash(i, 91) * (r.width + 180f) + _time * (3 + i), r.width + 180f) - 170f;
                float y = horizon * (.11f + .27f * Hash(i, 17));
                var mist = Color.Lerp(new Color(1f, .94f, .81f, .42f - night * .34f),
                    new Color(1f, .76f, .61f, .56f), dusk);
                if (dusk > 0f)
                    _mesh.Rect(new Rect(x + 8, y + 8, 126, 3), new Color(1f, .86f, .52f, dusk * .66f));
                _mesh.Rect(new Rect(x, y, 150, 8), mist);
                _mesh.Rect(new Rect(x + 24, y - 9, 104, 9), mist);
                _mesh.Rect(new Rect(x + 47, y - 18, 40 + i * 4, 9), mist);
            }
            DrawRewards(r.width, horizon, night);
            DrawSkyEvents(r.width, horizon, night, parallax);
            _heartDrawn = false;
            for (int layer = 0; layer < 3; layer++)
            {
                float k = layer / 2f;
                var dayColor = Color.Lerp(Color.Lerp(bottom, new Color(0.45f, 0.52f, 0.60f), 0.55f), new Color(0.32f, 0.38f, 0.45f), k);
                var nightColor = Color.Lerp(new Color(0.10f, 0.14f, 0.21f), new Color(0.05f, 0.07f, 0.11f), k);
                var color = Color.Lerp(dayColor, nightColor, night);
                color = Color.Lerp(color, new Color(.86f, .53f, .49f), dusk * (1f - k) * .46f);
                var offset = LayerOffset(layer, parallax);
                foreach (var b in _layers[layer])
                {
                    if (b.Unlock > SkylineLevel) continue;
                    float lean = Ui.ReducedMotion ? 0f : Sway(_time - b.Start, b.Impulse);
                    _mesh.SetLean(horizon, lean);
                    AddBuilding(b, r, horizon, offset, color, layer, pal, night);
                }
                _mesh.SetLean(0f, 0f);
            }
            // Флаги достижений на опорах эстакады.
            for (int i = 0; i < Mathf.Min(6, Awards); i++)
            {
                float x = -40f + (i % 2 == 0 ? 1 + i / 2 : 7 - i / 2) * (r.width + 80f) / 8f - parallax.x * 24f;
                float y = horizon - r.height * .12f - parallax.y * 6f;
                _mesh.Rect(new Rect(x, y - 32, 2, 32), Color.white);
                _mesh.Rect(new Rect(x + 2, y - 32, 20, 12), Theme.Gold);
            }
            // Эстакада между средним и ближним слоем — тонкая полоса с огоньками.
            float overpassY = horizon - r.height * 0.12f;
            var overpassOffset = new Vector2(-parallax.x * 24f, -parallax.y * 6f);
            _mesh.Rect(new Rect(-40f + overpassOffset.x, overpassY + overpassOffset.y, r.width + 80f, 6f),
                Color.Lerp(new Color(0.30f, 0.33f, 0.37f), new Color(0.08f, 0.09f, 0.12f), night));
            for (int i = 0; i < 9; i++)
            {
                float x = -40f + i * (r.width + 80f) / 8f + overpassOffset.x;
                if (night > .15f)
                {
                    float glow = Mathf.InverseLerp(.15f, .8f, night);
                    float deck = overpassY + overpassOffset.y;
                    _mesh.Rect(new Rect(x - 8f, deck + 1f, 16f, 5f), new Color(1f, .64f, .21f, glow * .25f));
                    _mesh.Rect(new Rect(x - 3f, deck + 2f, 6f, 2f), new Color(1f, .83f, .52f, glow));
                }
                _mesh.Rect(new Rect(x - 3f, overpassY + 6f + overpassOffset.y, 6f, horizon - overpassY - 6f), Color.Lerp(new Color(0.28f, 0.31f, 0.35f), new Color(0.07f, 0.08f, 0.11f), night));
            }
            _mesh.Flush(context);
            DrawTraffic(p, r, overpassY + overpassOffset.y - 1f, overpassOffset.x, 0.6f, 9, night);

            // The same highway covers the lower edge on every menu page.
            // Тёплый свет заката поверх и затемнение (если просили).
            var p2 = context.painter2D;
            if (dusk > 0.02f)
            {
                p2.fillColor = new Color(1f, 0.55f, 0.25f, 0.10f * dusk);
                p2.BeginPath();
                p2.MoveTo(Vector2.zero);
                p2.LineTo(new Vector2(r.width, 0f));
                p2.LineTo(new Vector2(r.width, r.height));
                p2.LineTo(new Vector2(0f, r.height));
                p2.ClosePath();
                p2.Fill();
            }
            const float darken = 0.25f;
            p2.fillColor = new Color(0.02f, 0.03f, 0.05f, darken);
            p2.BeginPath();
            p2.MoveTo(Vector2.zero);
            p2.LineTo(new Vector2(r.width, 0f));
            p2.LineTo(new Vector2(r.width, r.height));
            p2.LineTo(new Vector2(0f, r.height));
            p2.ClosePath();
            p2.Fill();
        }

        internal static float RoofDrop(float width, float localX) =>
            Mathf.Max(0f, width - localX) * .25f;

        internal static float WindowPower(float hash, float night) =>
            hash > .55f || night <= hash ? 0f : Smooth(hash, hash + .32f, night);

        internal static float BeaconIntensity(float seconds, float night, bool reduced)
        {
            float dusk = Mathf.InverseLerp(.25f, .85f, night);
            if (reduced || dusk <= 0f) return dusk * .65f;
            float wave = .5f + .5f * Mathf.Cos(seconds * 2f);
            return dusk * (.35f + .65f * wave * wave);
        }

        bool _heartDrawn;
        static readonly string[] Heart = { "0110110", "1111111", "1111111", "0111110", "0011100", "0001000" };

        void AddBuilding(Building b, Rect r, float horizon, Vector2 offset, Color color, int layer, Palette3 pal, float night)
        {
            float x = b.X * r.width + offset.x;
            float w = b.Width * r.width;
            float h = b.Height * r.height;
            float y = horizon - h + offset.y;
            var body = new Rect(x, y, w, horizon - y + 4f);
            // Сторона к солнцу светлее, другая — в тени (днём заметно, ночью почти нет).
            float light = 0.10f * (1f - night);
            var lit = new Color(color.r + light, color.g + light, color.b + light);
            var shade = new Color(color.r * (1f - light), color.g * (1f - light), color.b * (1f - light));

            if (b.Kind == 2)
            {
                // Стеклянная башня: вертикальный градиент цвета стекла, скошенный верх.
                var glassTop = Color.Lerp(Color.Lerp(pal.Glass, color, 0.35f), color, night * 0.7f);
                _mesh.Quad(new Vector2(x, y + w * 0.25f), new Vector2(x + w, y), new Vector2(x + w, horizon + 4f), new Vector2(x, horizon + 4f),
                    glassTop, glassTop, color, color);
                if (layer > 0 && h > r.height * .24f)
                {
                    float beacon = BeaconIntensity(_time + Hash(b.Seed, 0) * 3f, night, Ui.ReducedMotion);
                    float mast = x + w - 3f;
                    _mesh.Rect(new Rect(mast, y - 9f, 2f, 11f), shade);
                    if (beacon > 0f)
                    {
                        _mesh.Rect(new Rect(mast - 4f, y - 14f, 10f, 10f), new Color(1f, .22f, .12f, .18f * beacon));
                        _mesh.Rect(new Rect(mast - 1f, y - 11f, 4f, 4f), new Color(1f, .32f, .18f, beacon));
                    }
                }
            }
            else if (b.Kind == 1)
            {
                // Сталинская высотка: ступенчатый силуэт и шпиль со звездой.
                _mesh.Rect(new Rect(x, y + h * 0.35f, w, horizon - y - h * 0.35f + 4f), color);
                _mesh.Rect(new Rect(x + w * 0.18f, y + h * 0.18f, w * 0.64f, h * 0.2f), color);
                _mesh.Rect(new Rect(x + w * 0.32f, y + h * 0.06f, w * 0.36f, h * 0.14f), color);
                _mesh.Triangle(new Vector2(x + w * 0.42f, y + h * 0.07f), new Vector2(x + w * 0.58f, y + h * 0.07f), new Vector2(x + w * 0.5f, y - h * 0.10f), color);
                var star = Color.Lerp(new Color(0.85f, 0.25f, 0.20f), new Color(1f, 0.30f, 0.25f), night);
                _mesh.Rect(new Rect(x + w * 0.5f - 2.5f, y - h * 0.10f - 4f, 5f, 5f), star);
            }
            else
            {
                _mesh.Rect(body, color);
            }
            // Боковая грань — светлая или тёмная полоска.
            float edge = Mathf.Max(2f, w * 0.12f);
            void Facet(float left, float span, Color tint)
            {
                float right = left + span;
                float y0 = b.Kind == 2 ? y + RoofDrop(w, left) : y;
                float y1 = b.Kind == 2 ? y + RoofDrop(w, right) : y;
                _mesh.Quad(new Vector2(x + left, y0), new Vector2(x + right, y1),
                    new Vector2(x + right, horizon + 4f), new Vector2(x + left, horizon + 4f),
                    tint, tint, tint, tint);
            }
            if (b.Kind != 1 && layer > 0)
            {
                Facet(w - edge, edge, lit);
                Facet(0f, edge * .6f, shade);
            }

            // Дневной отблеск постепенно уступает место свету квартир.
            if (layer == 0 || (night <= 0f && layer == 1)) return;
            float reflection = layer == 2 ? .10f * (1f - Smooth(0f, .28f, night)) : 0f;
            float cell = layer == 1 ? 7f : 9f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((w - 6f) / cell));
            int rows = Mathf.Max(1, Mathf.FloorToInt((horizon - y - 12f) / (cell * 1.3f)));
            float startY = y + (b.Kind == 1 ? h * 0.4f : 8f);
            bool heart = !_heartDrawn && SkylineLevel >= 10 && night > .55f && layer == 2 &&
                cols >= 7 && x > 0 && x + w < r.width && (x + w < r.width*.37f || x > r.width*.63f) &&
                horizon - startY >= 9 * cell * 1.3f;
            if (heart) _heartDrawn = true;
            for (int row = 0; row < rows; row++)
            {
                float wy = startY + row * cell * 1.3f;
                if (wy > horizon - 6f) break;
                for (int col = 0; col < cols; col++)
                {
                    float hash = Hash(b.Seed + col * 31, row);
                    float wx = x + 4f + col * cell;
                    if (b.Kind == 2 && wy < y + RoofDrop(w, wx - x) + 2f) continue;
                    int heartCol = col - (cols - 7) / 2;
                    if (heart && row >= 2 && row < 8 && heartCol >= 0 && heartCol < 7)
                    {
                        if (Heart[row-2][heartCol] == '1')
                            _mesh.Rect(new Rect(wx, wy, cell*.65f, cell*.83f), new Color(1,.19f,.35f, Smooth(.55f, .85f, night)));
                        continue;
                    }
                    float power = WindowPower(hash, night);
                    float glint = hash < .35f ? reflection : 0f;
                    if (power <= 0f && glint <= 0f) continue;
                    var lamp = hash < .12f ? pal.WindowAlt : pal.Window;
                    var pane = Color.Lerp(Color.white, lamp, power);
                    pane.a = glint + (.85f - glint) * power;
                    _mesh.Rect(new Rect(wx, wy, cell * .5f, cell * .7f), pane);
                }
            }
        }

        /// <summary>Огни машин по прямой: фары (белые) или стоп-сигналы (красные), с мягким ореолом ночью.</summary>
        void DrawTraffic(Painter2D p, Rect r, float y, float offsetX, float speed, int cars, float night)
        {
            float span = r.width + 200f;
            for (int i = 0; i < cars; i++)
            {
                float seed = Hash(i, 5);
                float v = (60f + seed * 70f) * speed;
                float t = Mathf.Repeat(OverpassTime * v + seed * span, span);
                float x = t - 100f + offsetX;
                var color = new Color(1f, 0.95f, 0.78f);
                float glow = 0.15f + 0.45f * night;
                p.fillColor = new Color(color.r, color.g, color.b, glow * 0.5f);
                p.BeginPath();
                p.Arc(new Vector2(x, y), 7f + 4f * night, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                // Пара огней одной машины.
                p.fillColor = new Color(color.r, color.g, color.b, 0.55f + 0.45f * night);
                p.BeginPath();
                p.Arc(new Vector2(x, y - 1.5f), 1.6f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
                p.BeginPath();
                p.Arc(new Vector2(x, y + 1.5f), 1.6f, Angle.Degrees(0f), Angle.Degrees(360f));
                p.Fill();
            }
        }
    }
}
