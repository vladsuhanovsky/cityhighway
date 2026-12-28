using System;
using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // Point-sampled layers for the built-in Paris board. Artwork
    // uses map coordinates. Routes, ownership, hit tests and labels stay live.
    internal static class ParisPixelBoard
    {
        internal const string Path = "CityHighways/Maps/paris";
        internal static bool Supports(string path) => string.Equals(path, Path, StringComparison.OrdinalIgnoreCase);
        static Texture2D _background, _streets, _landmarks;
        enum Layer { Flat, Streets, Paving }

        // Registration points in normalized map coordinates shared by all three views.
        internal static readonly Vector2 Tower = new Vector2(.147f, .612f);
        internal static readonly Vector2 Arch = new Vector2(.285f, .204f);
        internal static readonly Vector2 Museum = new Vector2(.425f, .432f);
        internal static readonly Vector2 Basilica = new Vector2(.433f, .194f);
        internal static readonly Vector2 HighRise = new Vector2(.277f, .061f);
        internal static readonly Vector2 Palace = new Vector2(.141f, .895f);
        internal static readonly Vector2 Stadium = new Vector2(.707f, .159f);
        internal static readonly Vector2 WestGarden = new Vector2(.136f, .689f);
        internal static readonly Vector2 EastGarden = new Vector2(.889f, .73f);

        internal static Texture2D StreetsOnly(CityMap map)
        {
            if (_streets == null || _landmarks == null)
                _streets = new Streets().Paint(map, Layer.Streets);
            return _streets;
        }

        // Owned by the 3D scene. The city supplies real water, buildings and trees.
        internal static Texture2D Paving(CityMap map) => new Streets().Paint(map, Layer.Paving);

        // Project each base onto the tilted board and raise its top without
        // stretching the ground. All seven cutouts share one transparent atlas.
        internal static void AddLandmarks(TexturedQuads quads, BoardLayout layout)
        {
            void Place(Vector2 at, int half, int height, int below)
            {
                const float m = TerrainTexture.Margin, span = 1f + 2f * m;
                float x = Mathf.Round(at.x * Streets.W) / Streets.W;
                float y = Mathf.Round(at.y * Streets.H) / Streets.H;
                float left = x - half / (float)Streets.W, right = x + (half + 1f) / Streets.W;
                float top = y - height / (float)Streets.H, bottom = y + (below + 1f) / Streets.H;
                float u = (left + m) / span, v = 1 - (top + m) / span;
                float u1 = (right + m) / span, v1 = 1 - (bottom + m) / span;
                var a = layout.ToScreen(left, top);
                var b = layout.ToScreen(right, top);
                float rise = Mathf.Min((b.x - a.x) * .32f, (layout.ToScreen(x, y).y - a.y) * .42f);
                var lift = Vector2.up * (rise * layout.Tilt);
                quads.Add(_landmarks, a + lift, b + lift, layout.ToScreen(right, bottom), layout.ToScreen(left, bottom),
                    new Vector2(u, v), new Vector2(u1, v), new Vector2(u1, v1), new Vector2(u, v1), Color.white);
            }
            Place(HighRise, 26, 39, 2);
            Place(Stadium, 31, 20, 17);
            Place(Basilica, 21, 35, 3);
            Place(Arch, 19, 27, 3);
            Place(Museum, 30, 16, 5);
            Place(Tower, 22, 60, 4);
            Place(Palace, 30, 23, 3);
        }

        internal static Texture2D Background(CityMap map)
        {
            if (_background == null) _background = new Streets().Paint(map);
            return _background;
        }

        static Color32 Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        sealed class Streets
        {
            internal const int W = 700, H = 400;
            const int Left = (int)(W * TerrainTexture.Margin + 0.5f);
            const int Top = (int)(H * TerrainTexture.Margin + 0.5f);
            const int Width = W + 2 * Left, Height = H + 2 * Top;
            const int Dark = 0x0d182e, Shadow = 0x14223c, Gold = 0xffb354, Light = 0xffe6a4;
            readonly Color32[] _pixels = new Color32[Width * Height];
            readonly bool[] _reserved = new bool[Width * Height];
            readonly System.Random _random = new System.Random(1848);

            static int At(int x, int y) => (Height - 1 - y) * Width + x;
            static int X(float x) => Left + Mathf.RoundToInt(x * W);
            static int Y(float y) => Top + Mathf.RoundToInt(y * H);

            void Box(int x, int y, int w, int h, int color)
            {
                var ink = Ink(color);
                int right = Math.Min(Width, x + w), bottom = Math.Min(Height, y + h);
                for (int j = Math.Max(0, y); j < bottom; j++)
                for (int i = Math.Max(0, x); i < right; i++)
                    _pixels[At(i, j)] = ink;
            }

            // Keep the playable graph clear even where a district starts locked.
            void Reserve(int x, int y, int r)
            {
                for (int j = y - r; j <= y + r; j++)
                for (int i = x - r; i <= x + r; i++)
                    _reserved[At(i, j)] = true;
            }

            bool Clear(int x, int y, int w, int h)
            {
                for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++)
                    if (_reserved[At(i, j)]) return false;
                return true;
            }

            internal Texture2D Paint(CityMap map, Layer layer = Layer.Flat)
            {
                Box(0, 0, Width, Height, Shadow);
                foreach (var road in map.Roads)
                {
                    var a = map.GetLocation(road.A);
                    var b = map.GetLocation(road.B);
                    int n = Math.Max(Math.Abs(X(a.X) - X(b.X)), Math.Abs(Y(a.Y) - Y(b.Y)));
                    for (int i = 0; i <= n; i++)
                    {
                        float t = i / (float)Math.Max(n, 1);
                        Reserve(X(Mathf.Lerp(a.X, b.X, t)), Y(Mathf.Lerp(a.Y, b.Y, t)), 6);
                    }
                }
                foreach (var location in map.Locations) Reserve(X(location.X), Y(location.Y), 11);

                // Short side streets stop at the edge of every playable corridor.
                // This keeps the silhouettes of empty routes readable at low zoom.
                for (int y = 0; y + 9 < Height; y += 11)
                for (int x = y % 3 * 3; x + 17 < Width; x += 19)
                {
                    if (!Clear(x, y, 17, 9)) continue;
                    Box(x, y, 17, 9, _random.Next(3) == 0 ? 0x1d324f : 0x192c48);
                    Box(x, y, 17, 1, 0x233752);
                    if (_random.Next(5) == 0) Box(x, y, 2, 1, 0xc18a64);
                }

                if (layer == Layer.Paving) return Upload("Paris · Paving");

                // Stagger the short streets and alternate courtyards and roofs.
                for (int y = 22; y < Height - 3; y += 22)
                for (int x = 6 + (y / 22 % 3) * 5; x < Width - 22; x += 21)
                {
                    if (!Clear(x, y - 16, 17, 16))
                    {
                        if (Clear(x, y - 11, 12, 12)) House(x, y, 11, 7);
                        else if (Clear(x + 5, y - 17, 12, 13)) House(x + 5, y - 5, 11, 8);
                        continue;
                    }
                    bool park = (x < X(.16f) && y > Y(.24f) && y < Y(.48f)) ||
                                (x > X(.83f) && y > Y(.69f)) ||
                                (x > X(.39f) && x < X(.51f) && y > Y(.66f) && y < Y(.88f));
                    if (park || _random.Next(6) == 0)
                    {
                        Box(x, y - 16, 18, 17, 0x163346);
                        Tree(x + 4, y - 5);
                        Tree(x + 12, y - 8);
                        Tree(x + 9, y);
                    }
                    else House(x, y, _random.Next(12, 18), _random.Next(7, 13));
                }
                for (int i = 0; i < 3800; i++)
                {
                    int x = _random.Next(5, Width - 6), y = _random.Next(11, Height - 3);
                    if (Clear(x - 4, y - 10, 9, 11) && _pixels[At(x, y - 4)].r <= 29) Tree(x, y);
                }
                var river = map.Rivers[0];
                int segment = 0;
                for (int x = 0; x < Width; x++)
                {
                    float u = (x - Left) / (float)W;
                    while (segment + 2 < river.Count && u > river[segment + 1].X) segment++;
                    var a = river[segment];
                    var b = river[segment + 1];
                    int y = Y(Mathf.Lerp(a.Y, b.Y, Mathf.InverseLerp(a.X, b.X, u)));
                    Quay(x, y);
                }

                Garden(X(WestGarden.x), Y(WestGarden.y));
                Garden(X(EastGarden.x), Y(EastGarden.y));
                Texture2D ground = null;
                if (layer == Layer.Streets)
                {
                    ground = Upload("Paris · Streets");
                    Array.Clear(_pixels, 0, _pixels.Length);
                }
                Tower(X(ParisPixelBoard.Tower.x), Y(ParisPixelBoard.Tower.y));
                Arch(X(ParisPixelBoard.Arch.x), Y(ParisPixelBoard.Arch.y));
                Museum(X(ParisPixelBoard.Museum.x), Y(ParisPixelBoard.Museum.y));
                Basilica(X(ParisPixelBoard.Basilica.x), Y(ParisPixelBoard.Basilica.y));
                HighRise(X(ParisPixelBoard.HighRise.x), Y(ParisPixelBoard.HighRise.y));
                Palace(X(ParisPixelBoard.Palace.x), Y(ParisPixelBoard.Palace.y));
                Stadium(X(ParisPixelBoard.Stadium.x), Y(ParisPixelBoard.Stadium.y));
                if (ground == null) return Upload("Paris · Seine");
                _landmarks = Upload("Paris · Landmarks");
                return ground;
            }

            Texture2D Upload(string name)
            {

                var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                texture.SetPixels32(_pixels);
                texture.Apply(false, true);
                return texture;
            }

            void House(int x, int y, int w, int h)
            {
                int wall = _random.Next(5) switch
                {
                    0 => 0x38415b, 1 => 0x364966, 2 => 0x534457, 3 => 0x243454, _ => 0x29435e
                };
                int edge = _random.Next(4) == 0 ? 0x98604e : 0x526886;
                Box(x + 2, y - h + 1, w, h + 1, Dark);
                Box(x, y - h, w, h, wall);
                Box(x + w - 4, y - h, 4, h, 0x1e304b);
                Box(x - 1, y - h, w + 2, 2, Dark);
                Box(x, y - h - 2, w, 3, 0x20314c);
                Box(x + 2, y - h - 3, w - 4, 1, edge);
                if (_random.Next(2) == 0) Box(x + 3, y - h - 5, 2, 3, 0x495674);
                else
                {
                    Box(x + 3, y - h - 5, w - 6, 2, 0x344c6c);
                    for (int i = x + 3; i < x + w - 3; i += 4) Box(i, y - h - 2, 2, 2, 0x8091a6);
                }
                for (int j = y - h + 3; j < y - 1; j += 4)
                for (int i = x + 2; i < x + w - 1; i += 4)
                {
                    int light = _random.Next(12);
                    Box(i, j, 2, 2, light == 0 ? 0xf1ad64 : light < 3 ? 0xaa7959 : light == 3 ? 0x678794 : Shadow);
                }
            }

            void Tree(int x, int y)
            {
                Box(x, y - 3, 2, 4, Dark);
                Box(x - 3, y - 7, 8, 5, 0x102539);
                Box(x - 4, y - 7, 7, 4, 0x195257);
                Box(x - 2, y - 9, 5, 4, 0x226561);
                Box(x - 2, y - 9, 3, 1, _random.Next(4) == 0 ? 0x83a473 : 0x388376);
                Box(x - 4, y - 7, 2, 2, 0x388376);
            }

            void Quay(int x, int y)
            {
                Box(x, y - 16, 1, 33, Dark);
                Box(x, y - 14, 1, 29, 0x59607a);
                Box(x, y - 12, 1, 25, 0x102e52);
                Box(x, y - 9, 1, 20, 0x155177);
                Box(x, y + 10, 1, 1, 0x3684a1);
                if (x % 18 == 0)
                {
                    Box(x, y - 20, 1, 7, Dark);
                    Box(x - 1, y - 20, 2, 2, Light);
                    Box(x - 1, y - 10, 1, 6, 0xd69558);
                    Box(x - 2, y - 7, 2, 1, 0xffc674);
                    Box(x - 1, y - 2, 1, 2, 0x93786b);
                }
                if (_random.Next(3) == 0)
                    Box(x - _random.Next(2, 8), y + _random.Next(-8, 10), 4, 1,
                        _random.Next(3) == 0 ? 0x489cba : 0x26749b);
            }

            void Tower(int x, int y)
            {
                Box(x - 20, y - 2, 41, 5, Dark);
                Box(x - 18, y - 2, 37, 2, 0x996149);
                Box(x - 1, y - 58, 3, 21, Dark);
                Box(x, y - 57, 1, 21, Light);
                for (int h = 0; h <= 46; h++)
                {
                    int d = 46 - h;
                    int r = 1 + d * d / 220 + d * d * d / 18500;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int leg = x + side * r;
                        int w = h > 25 ? 1 : 2;
                        Box(leg - w - 1, y - h, 2 * w + 3, 1, Dark);
                        Box(leg - w, y - h, 2 * w + 1, 1, 0xbb623e);
                        Box(leg - w, y - h, w, 1, h % 4 == 0 ? Light : Gold);
                        if (h % 3 == 0) Box(leg + w, y - h, 1, 1, Light);
                    }
                    if (h >= 11 && h < 32)
                    {
                        int cross = Mathf.RoundToInt((r - 1) * Mathf.PingPong((h - 11) / 4f, 1f));
                        Box(x - cross, y - h, 1, 1, Gold);
                        Box(x + cross, y - h, 1, 1, Gold);
                    }
                }
                for (int i = -10; i <= 10; i++)
                    Box(x + i, y - 12, 1, 3 + i * i / 13, Gold);
                void Deck(int h, int r)
                {
                    Box(x - r - 1, y - h, r * 2 + 3, 4, Dark);
                    Box(x - r, y - h + 1, r * 2 + 1, 1, Light);
                    Box(x - r, y - h + 2, r * 2 + 1, 1, 0xd78148);
                }
                Deck(15, 11);
                Deck(26, 7);
                Deck(48, 3);
                Box(x - 2, y - 56, 5, 1, Gold);
                Box(x, y - 58, 1, 5, Light);
            }

            void Arch(int x, int y)
            {
                Box(x - 17, y - 2, 35, 4, Dark);
                for (int i = -13; i <= 13; i++)
                {
                    int h = Math.Abs(i) > 5 ? 21 : 8 + i * i / 5;
                    Box(x + i, y - 21, 1, h, i > 9 ? 0x935e51 : 0xe7a16d);
                    if (Math.Abs(i) == 6 || i == -13) Box(x + i, y - 21, 1, h, Light);
                }
                Box(x - 15, y - 25, 30, 5, 0xb06d56);
                Box(x - 15, y - 25, 30, 2, Light);
                Box(x - 14, y - 20, 28, 1, Gold);
                for (int i = -12; i < 10; i += 3) Box(x + i, y - 18, 2, 2, Light);
                Box(x - 11, y - 11, 3, 5, 0xb16a52);
                Box(x + 7, y - 11, 2, 5, 0xb16a52);
                Box(x - 1, y - 3, 3, 2, Gold);
            }

            void Garden(int x, int y)
            {
                // A formal garden with clipped hedges, gravel walks and a fountain.
                Box(x - 23, y - 10, 47, 21, Dark);
                Box(x - 22, y - 9, 45, 19, 0x204b4e);
                Box(x - 22, y - 1, 45, 3, 0x8c7965);
                Box(x - 1, y - 9, 3, 19, 0x8c7965);
                for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    Box(x + i * 12 - 8, y + j * 5 - 2, 17, 5, 0x357465);
                    Box(x + i * 12 - 6, y + j * 5, 13, 1, 0x183f47);
                    Tree(x + i * 22, y + j * 8 + 4);
                }
                Box(x - 6, y - 3, 13, 7, 0x94897c);
                Box(x - 5, y - 2, 11, 5, 0x3686a1);
                Box(x - 1, y - 4, 3, 5, 0x82c4c6);
                Box(x, y - 6, 1, 6, 0xb5e7db);
            }

            void Stadium(int x, int y)
            {
                for (int j = -13; j <= 15; j++)
                {
                    int w = 29 - j * j / 14;
                    Box(x - w, y + j, 2 * w, 1, j > 6 ? 0x223555 : 0x607a9d);
                    if (Math.Abs(j) > 9) continue;
                    Box(x - w + 5, y + j, 2 * w - 10, 1, 0x213553);
                    if (Math.Abs(j) > 6) continue;
                    Box(x - 17, y + j, 35, 1, j % 3 == 0 ? 0x317568 : 0x27625e);
                }
                Box(x, y - 6, 1, 13, 0x85ae99);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(x + side * 24, y - 18, 1, 11, Shadow);
                    Box(x + side * 24 - 3, y - 18, 7, 2, Light);
                }
                for (int i = -20; i < 21; i += 4) Box(x + i, y + 10, 2, 1, Gold);
            }

            void Palace(int x, int y)
            {
                Box(x - 28, y - 12, 57, 14, Dark);
                Box(x - 27, y - 11, 55, 10, 0xac6650);
                Box(x - 28, y - 12, 57, 2, 0xffc16e);
                for (int i = -25; i <= 25; i += 5)
                {
                    Box(x + i, y - 9, 2, 7, Shadow);
                    Box(x + i, y - 8, 2, 3, Light);
                }
                for (int i = -22; i <= 22; i += 22)
                {
                    Box(x + i - 6, y - 16, 13, 4, 0x4c6993);
                    Box(x + i - 4, y - 18, 9, 2, 0x9ca7bf);
                    Box(x + i, y - 21, 1, 3, Gold);
                }
            }

            void Museum(int x, int y)
            {
                Box(x - 27, y - 13, 55, 11, 0x885044);
                Box(x - 28, y - 14, 57, 2, Light);
                for (int j = -25; j <= 25; j += 5)
                {
                    Box(x + j, y - 11, 2, 8, Dark);
                    Box(x + j, y - 10, 2, 3, Gold);
                }
                for (int i = 0; i <= 15; i++)
                {
                    Box(x - i - 1, y - 13 + i, 2 * i + 3, 1, Shadow);
                    Box(x - i, y - 13 + i, i + 1, 1, 0x52bdd5);
                    Box(x + 1, y - 13 + i, i, 1, 0x26638d);
                    for (int j = -i; j <= i; j += 5) Box(x + j, y - 13 + i, 1, 1, 0xc2f5eb);
                }
                Box(x - 16, y + 3, 33, 1, Light);
            }

            void Basilica(int x, int y)
            {
                Box(x - 19, y - 3, 39, 5, Dark);
                for (int i = -1; i <= 1; i++)
                {
                    int cx = x + i * 11, h = i == 0 ? 21 : 12, r = i == 0 ? 7 : 4;
                    Box(cx - r, y - h, 2 * r + 1, h, 0xd8b28e);
                    Box(cx + 2, y - h, r - 1, h, 0x947574);
                    Box(cx, y - h - r - 5, 1, 6, Light);
                    Box(cx - 1, y - h - r - 3, 3, 1, Light);
                    for (int j = 0; j < r; j++)
                    {
                        int b = r - j * j / r;
                        Box(cx - b, y - h - j, 2 * b + 1, 1, 0xa2bed3);
                        Box(cx - b, y - h - j, b, 1, 0xffebc3);
                    }
                    Box(cx - r - 1, y - h, 2 * r + 3, 1, Light);
                    Box(cx - 1, y - h + 3, 3, 4, Shadow);
                    Box(cx - 2, y - 4, 5, 4, 0x473954);
                }
            }

            void HighRise(int x, int y)
            {
                for (int i = 0; i < 4; i++)
                {
                    int u = x - 23 + i * 12, h = 12 + i * 7;
                    Box(u - 1, y - h - 2, 14, h + 3, Dark);
                    Box(u, y - h, 11, h, 0x28517a);
                    Box(u, y - h - 1, 11, 1, 0x65d4d7);
                    for (int j = 3; j < h; j += 3) Box(u + 1, y - j, 7, 1, 0x60abbf);
                    Box(u + 4, y - h - 4, 1, 2, Gold);
                }
            }
        }

        static readonly Texture2D[] Surfaces = new Texture2D[5];
        internal static Texture2D Surface(Road road)
        {
            int k = road.Resource switch
            {
                Resource.Asphalt => 0, Resource.Concrete => 1,
                Resource.Gravel => 2, Resource.Steel => 3, _ => 4
            };
            if (Surfaces[k] != null) return Surfaces[k];
            var pixels = new Color32[64];
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int rgb = k switch
                {
                    0 => y == 3 && x < 4 ? 0xe6cf86 : 0x243044,
                    1 => x == 0 ? 0x51637c : 0x9dacba,
                    2 => (3 * y + x) % 7 == 0 ? 0xd6985d : 0x805448,
                    3 => (x + y) % 4 == 0 ? 0x679cb9 : 0x30557c,
                    _ => y % 4 == 0 || (x + y / 4 * 3) % 8 == 0 ? 0x3e4961 : 0x70798b
                };
                pixels[y * 8 + x] = Ink(y == 0 || y == 7 ? 0x142034 : rgb);
            }
            var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave, name = "Paris · Road " + k
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Surfaces[k] = texture;
        }

        static void Rect(Painter2D p, Vector2 center, float width, float height, Color color)
        {
            float x = Mathf.Round(center.x - width * .5f), y = Mathf.Round(center.y - height * .5f);
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(x, y));
            p.LineTo(new Vector2(x + width, y));
            p.LineTo(new Vector2(x + width, y + height));
            p.LineTo(new Vector2(x, y + height));
            p.ClosePath();
            p.Fill();
        }

        internal static void Marker(Painter2D p, Vector2 c, Color rim, Color core, Color district, float radius)
        {
            int size = 2 * Mathf.RoundToInt(radius);
            Rect(p, c, size + 4, size - 4, rim);
            Rect(p, c, size - 4, size + 4, rim);
            Rect(p, c, size, size - 8, core);
            Rect(p, c, size - 8, size, core);
            Rect(p, c, size - 4, size - 4, core);
            Rect(p, c, 8, 8, district);
            Rect(p, c + new Vector2(-1, -2), 4, 2, rim);
        }

        internal static void Car(Painter2D p, Vector2 pos, Vector2 dir, int seed)
        {
            bool horizontal = Mathf.Abs(dir.x) >= Mathf.Abs(dir.y);
            var step = horizontal ? Vector2.right * Mathf.Sign(dir.x) : Vector2.up * Mathf.Sign(dir.y);
            var paint = (seed & 3) switch { 0 => 0xff5555, 1 => 0x58cbc5, 2 => 0xffb52e, _ => 0xf6ede1 };
            Rect(p, pos, horizontal ? 10 : 6, horizontal ? 6 : 10, Ink(0x0d1527));
            Rect(p, pos, horizontal ? 8 : 4, horizontal ? 4 : 8, Ink(paint));
            Rect(p, pos + step, horizontal ? 2 : 4, horizontal ? 4 : 2, Ink(0x36557b));
            Rect(p, pos + step * 5, 2, 2, Ink(0xfff0ae));
        }

        internal static void DrawReflections(Painter2D p, CityMap map, BoardLayout layout, float clock)
        {
            var river = map.Rivers[0];
            float phase = Ui.ReducedMotion ? 0f : Mathf.Floor(clock * 5f) * .2f;
            for (int i = 0; i + 1 < river.Count; i++)
            {
                var a = river[i];
                var b = river[i + 1];
                for (int j = 0; j < 5; j++)
                {
                    float t = Mathf.Repeat(i * .15f + j * .392f + phase * .05f, 1f);
                    float x = Mathf.Lerp(a.X, b.X, t);
                    if (x > .12f && x < .17f) continue; // the tower rises above this stretch
                    var center = layout.ToScreen(x,
                        Mathf.Lerp(a.Y, b.Y, t) + (j - 2) * .007f);
                    Rect(p, center, 4 + j * 2, 2, new Color(.53f, .86f, .95f, .52f));
                }
            }
        }
    }
}
