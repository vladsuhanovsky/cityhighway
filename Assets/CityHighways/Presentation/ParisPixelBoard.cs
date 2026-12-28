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
        internal const int GridWidth = 700, GridHeight = 400;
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
            internal const int W = GridWidth, H = GridHeight;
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

            // Use one parcel plan for the flat illustration and the 3D terrain.
            // Nothing in these passes consumes the simulation's random stream.
            static bool Park(int x, int y)
            {
                bool Ellipse(float u, float v, float w, float h)
                {
                    float dx = (x - X(u)) / w, dy = (y - Y(v)) / h;
                    return dx * dx + dy * dy < 1;
                }
                foreach (var park in Parks)
                    if (Ellipse(park.x, park.y, park.rx, park.ry)) return true;
                return false;
            }

            void Pool(int x, int y, int r, int color, int strength)
            {
                var glow = Ink(color);
                for (int j = Math.Max(0, y - r); j <= Math.Min(Height - 1, y + r); j++)
                for (int i = Math.Max(0, x - r); i <= Math.Min(Width - 1, x + r); i++)
                {
                    int d = (i - x) * (i - x) + (j - y) * (j - y);
                    if (d >= r * r) continue;
                    int a = (r * r - d) * strength / (r * r);
                    a = a * a / strength;
                    int k = At(i, j);
                    Color32 c = _pixels[k];
                    c.r = (byte)Math.Min(255, c.r + glow.r * a / 255);
                    c.g = (byte)Math.Min(255, c.g + glow.g * a / 255);
                    c.b = (byte)Math.Min(255, c.b + glow.b * a / 255);
                    _pixels[k] = c;
                }
            }

            // The city fades to cooler, softer silhouettes at the edges. This
            // also reduces distant ground detail under the perspective camera.
            void ShadeDistricts(bool paving)
            {
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    float dx = Mathf.Abs((x - Left) / (float)W - .5f);
                    float dy = Mathf.Abs((y - Top) / (float)H - .5f);
                    float rim = Mathf.Clamp01((Mathf.Max(dx, dy) - .36f) * 5.5f);
                    int mix = (int)((paving ? 62 : 19) + rim * 140);
                    int index = At(x, y);
                    var c = _pixels[index];
                    c.r = (byte)(c.r + ((16 - c.r) * mix >> 8));
                    c.g = (byte)(c.g + ((29 - c.g) * mix >> 8));
                    c.b = (byte)(c.b + ((55 - c.b) * mix >> 8));
                    _pixels[index] = c;
                }
            }

            void Parcels()
            {
                Box(0, 0, Width, Height, 0x182940);
                // Vary the street grid by neighbourhood. Outlines, paving and
                // small inner courtyards remain visible between 3D buildings.
                for (int y = -5; y < Height; y += 14)
                for (int x = -(y / 14 * 3 % 17); x < Width;)
                {
                    int w = _random.Next(16, 29);
                    bool garden = Park(x + w / 2, y + 6);
                    if (garden && _random.Next(4) != 0)
                    {
                        Box(x - 1, y - 1, w, 14, 0x18424a);
                        for (int j = 0; j < 11; j++)
                        {
                            int bx = x + _random.Next(1, w - 4), by = y + _random.Next(1, 10);
                            Box(bx, by, 4, 3, 0x20555a);
                            Box(bx, by, 3, 1, 0x376b62);
                        }
                        x += w;
                        continue;
                    }
                    int block = garden ? 0x205054 : _random.Next(4) switch
                    {
                        0 => 0x343959, 1 => 0x374360, 2 => 0x2a405a, _ => 0x303655
                    };
                    Box(x, y, w - 2, 12, 0x1e2d49);
                    Box(x + 1, y + 1, w - 4, 10, block);
                    Box(x + 1, y, w - 4, 1, garden ? 0x316965 : 0x52617c);
                    Box(x, y + 1, 1, 10, garden ? 0x336a66 : 0x404c6a);
                    if (garden || _random.Next(5) == 0)
                    {
                        Box(x + 4, y + 3, w - 10, 6, 0x174249);
                        Box(x + 5, y + 4, w - 12, 4, garden ? 0x337262 : 0x2b6161);
                        Box(x + w / 2 - 2, y + 3, 2, 6, 0x72685d);
                    }
                    else if (_random.Next(3) == 0)
                    {
                        Box(x + 3, y + 3, w - 8, 6, 0x233450);
                        Box(x + 4, y + 4, w - 10, 4, block);
                    }
                    for (int i = 0; i < 7; i++)
                        Box(x + _random.Next(1, w - 4), y + _random.Next(2, 11), 2, 1,
                            garden ? 0x44796c : 0x42526a);
                    x += w;
                }
            }

            void Boulevard(CityMap map)
            {
                foreach (var road in map.Roads)
                {
                    var a = map.GetLocation(road.A);
                    var b = map.GetLocation(road.B);
                    int x = X(a.X), y = Y(a.Y);
                    int dx = X(b.X) - x, dy = Y(b.Y) - y;
                    float length = Mathf.Sqrt(dx * dx + dy * dy);
                    if (length < 1) continue;
                    int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    for (int i = 0; i <= steps; i++)
                    {
                        int px = x + Mathf.RoundToInt(dx * (i / (float)steps));
                        int py = y + Mathf.RoundToInt(dy * (i / (float)steps));
                        Reserve(px, py, 5);
                        Box(px - 4, py - 4, 9, 9, Shadow);
                    }
                    // Warm pools on the pavements, clear of the playable centre.
                    for (float i = 15; i < length - 10; i += 17)
                    {
                        int sign = ((int)i / 17 % 2 == 0) ? 1 : -1;
                        int px = x + Mathf.RoundToInt((dx * i - dy * sign * 6) / length);
                        int py = y + Mathf.RoundToInt((dy * i + dx * sign * 6) / length);
                        Pool(px, py, 6, 0xff8141, 46);
                        Box(px - 1, py, 2, 1, 0xe9a161);
                    }
                }
                foreach (var place in map.Locations)
                {
                    int x = X(place.X), y = Y(place.Y);
                    Reserve(x, y, 9);
                    for (int j = -10; j <= 10; j++)
                    {
                        int r = Math.Min(10, 15 - Math.Abs(j));
                        Box(x - r, y + j, 2 * r + 1, 1, 0x425066);
                        if (Math.Abs(j) < 10) Box(x - r + 1, y + j, 2 * r - 1, 1, 0x1e2b43);
                    }
                }
            }

            internal Texture2D Paint(CityMap map, Layer layer = Layer.Flat)
            {
                Parcels();
                Boulevard(map);
                if (layer == Layer.Paving)
                {
                    ShadeDistricts(true);
                    return Upload("Paris · Paving");
                }

                // Continuous rows of mansard roofs alternate with pocket parks.
                for (int y = 20; y < Height - 2; y += 16)
                for (int x = 4 + y / 16 % 3 * 3; x < Width - 21; x += 16)
                {
                    bool park = Park(x + 6, y - 6) || _random.Next(5) == 0;
                    int h = _random.Next(7, 12);
                    if (!park && Clear(x - 1, y - h - 5, 17, h + 7) && _random.Next(8) != 0)
                        House(x, y, _random.Next(12, 15), h);
                    else if (!park && Clear(x, y - 11, 12, 13) && _random.Next(3) != 0)
                        House(x + 1, y, 9, 6);
                    else
                    {
                        for (int i = 0; i < (park ? 6 : 2); i++)
                        {
                            int tx = x + _random.Next(1, 14), ty = y - _random.Next(0, 8);
                            if (Clear(tx - 4, ty - 10, 10, 12)) Tree(tx, ty);
                        }
                    }
                }
                ShadeDistricts(false);
                // Place quay lights after drawing both banks, so the next
                // column cannot erase half of a lantern or its reflection.
                var river = map.Rivers[0];
                for (int x = 0; x < Width; x++)
                    Quay(x, Y(RiverY(river, (x - Left) / (float)W)));
                for (int x = 8; x < Width; x += 13)
                {
                    int y = Y(RiverY(river, (x - Left) / (float)W));
                    if (!Clear(x - 1, y - 19, 3, 39)) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int lamp = y + side * 15;
                        Box(x, lamp - 4, 1, 5, Dark);
                        Pool(x, lamp - 4, 7, 0xff8a30, 94);
                        Box(x - 1, lamp - 5, 3, 2, Gold);
                        Box(x, lamp - 5, 1, 2, 0xfff5c2);
                        for (int j = 0; j < 5; j++)
                            Box(x - _random.Next(0, 3), y + side * (11 - j * 2), 3 - j / 2, 1,
                                j < 2 ? 0xffba65 : j == 2 ? 0xba8862 : 0x637581);
                    }
                }

                foreach (float u in FerryStops)
                    Bateau(X(u), Y(RiverY(river, u)) + (u < .5f ? 3 : -3));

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
                bool leftBank = y > Y(.51f);
                int wall = _random.Next(6) switch
                {
                    0 => 0x976956, 1 => 0x82707b, 2 => 0x506585,
                    3 => 0x976f63, _ => leftBank ? 0x836071 : 0x606886
                };
                int roof = _random.Next(6) switch
                {
                    0 => 0x965456, 1 => 0x39717d, 2 => 0x42466a, _ => 0x405a80
                };
                int top = y - h;
                Box(x + 2, top + 1, w, h + 1, 0x0d152e);
                Box(x, top, w, h, wall);
                Box(x + w - 3, top, 3, h, 0x303655);
                Box(x, y - 2, w - 3, 2, 0x302941);
                for (int j = top + 1; j < y - 2; j += 4)
                {
                    for (int i = x + 1; i < x + w - 3; i += 3)
                    {
                        int light = _random.Next(10);
                        Box(i, j, 2, 3, 0x23233c);
                        if (light < 4) Box(i, j, 1, 2, light == 0 ? 0xffc072 : 0xd7915a);
                        else if (light == 5) Box(i, j, 1, 1, 0x82acc2);
                    }
                    if (j + 3 < y) Box(x, j + 3, w - 3, 1, 0x47405c);
                }
                // Zinc roof, dormers, chimneys and the occasional café awning.
                Box(x - 1, top - 1, w + 1, 2, Dark);
                Box(x, top - 3, w - 1, 3, roof);
                Box(x + 1, top - 4, w - 3, 1, 0x8296ae);
                Box(x + w - 4, top - 5, 2, 3, 0x31304c);
                Box(x + w - 4, top - 5, 2, 1, 0xbe8069);
                for (int i = x + 1; i < x + w - 3; i += 4)
                {
                    Box(i, top - 2, 2, 2, Shadow);
                    Box(i, top - 2, 2, 1, 0x7592a9);
                }
                if (_random.Next(4) == 0)
                {
                    int canvas = _random.Next(2) == 0 ? 0xb64350 : 0x247573;
                    Box(x + 1, y - 3, w - 5, 2, canvas);
                    for (int i = x + 1; i < x + w - 4; i += 3) Box(i, y - 3, 1, 2, 0xffcd93);
                    Pool(x + w / 2, y, 5, 0xff7c25, 50);
                }
            }

            void Tree(int x, int y)
            {
                int t = _random.Next(10);
                int mid = t == 0 ? 0xa65540 : t == 1 ? 0x98633f : t < 5 ? 0x247163 : 0x205369;
                int high = t == 0 ? 0xf08349 : t == 1 ? 0xe7a74f : t < 5 ? 0x47a47d : 0x328582;
                Box(x - 2, y, 8, 2, Dark);
                Box(x, y - 4, 2, 5, 0x332333);
                Box(x - 3, y - 7, 8, 6, 0x132b40);
                Box(x - 4, y - 7, 7, 4, mid);
                Box(x - 2, y - 9, 6, 5, mid);
                Box(x - 2, y - 9, 4, 2, high);
                Box(x - 4, y - 7, 2, 2, high);
                Box(x, y - 6, 1, 1, high);
            }

            void Quay(int x, int y)
            {
                Box(x, y - 17, 1, 35, Dark);
                Box(x, y - 16, 1, 33, x % 6 == 0 ? 0x505675 : 0x87849a);
                Box(x, y - 14, 1, 28, x % 7 == 0 ? 0x1e304a : 0x464960);
                Box(x, y - 12, 1, 25, 0x122946);
                Box(x, y - 9, 1, 20, 0x124b70);
                Box(x, y - 5, 1, 13, 0x116485);
                Box(x, y + 9, 1, 2, 0x2684a1);
                Box(x, y + 13, 1, 1, 0xaca09d);
                if (_random.Next(3) != 0)
                    Box(x - _random.Next(2, 8), y + _random.Next(-8, 10), _random.Next(2, 7), 1,
                        _random.Next(5) == 0 ? 0x53b4c6 : 0x237797);
            }

            void Bateau(int x, int y)
            {
                Box(x - 10, y + 1, 20, 4, 0x0c314d);
                Box(x - 9, y + 2, 17, 2, 0xbd3a4b);
                Box(x - 11, y, 22, 2, 0xffd69a);
                Box(x - 8, y - 3, 16, 3, 0x173452);
                for (int i = -7; i <= 6; i += 3) Box(x + i, y - 2, 2, 2, 0xffb358);
                Box(x - 8, y - 4, 16, 2, 0xb1dae1);
                Box(x - 5, y - 6, 3, 2, 0xd64941);
                Box(x + 3, y - 5, 3, 1, Light);
                for (int i = -8; i < 9; i += 4) Box(x + i, y + 6, 2, 1, 0x68b0b4);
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

        // Moored tour boats occupy clear spans between the playable crossings.
        internal static readonly float[] FerryStops = { .068f, .409f, .586f, .88f };

        static float RiverY(System.Collections.Generic.IReadOnlyList<MapPoint> river, float u)
        {
            int i = 0;
            while (i + 2 < river.Count && u > river[i + 1].X) i++;
            var a = river[i];
            var b = river[i + 1];
            return Mathf.Lerp(a.Y, b.Y, Mathf.InverseLerp(a.X, b.X, u));
        }

        // Normalized centres with radii in the illustration's pixel grid.
        internal static readonly (float x, float y, int rx, int ry)[] Parks =
        {
            (.068f, .34f, 60, 57), (.91f, .78f, 68, 63), (.46f, .765f, 45, 37),
            (.137f, .724f, 47, 42), (.70f, .126f, 54, 35)
        };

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
                    bool moored = false;
                    foreach (float stop in FerryStops)
                        if (Mathf.Abs(stop - x) < .018f) moored = true;
                    if (moored || (x > .12f && x < .17f)) continue; // the tower rises above this stretch
                    var center = layout.ToScreen(x,
                        Mathf.Lerp(a.Y, b.Y, t) + (j - 2) * .007f);
                    Rect(p, center, 4 + j * 2, 2, new Color(.53f, .86f, .95f, .52f));
                }
            }
        }
    }
}
