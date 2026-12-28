using System.Collections.Generic;
using UnityEngine;
using Board = CityHighways.Presentation.ParisPixelBoard;

namespace CityHighways.Presentation
{
    // District-batched geometry in the normal city camera. Keep the existing
    // terrain relief, road meshes, traffic, crossings and construction crews.
    internal static class ParisPixelCity
    {
        const int Tile = 16, Columns = 8, Rows = 4;
        const int Slate = 0, Zinc = 1, Gold = 2, Brass = 3, Cream = 4, Lamp = 5,
            Blue = 6, Glass = 7, Hedge = 8, Leaf = 9, Trunk = 10, Field = 11,
            Stone = 12, Red = 13, White = 14, Deep = 15, Facade = 16;
        static readonly int[] Colors =
        {
            0x20304b, 0x617da0, 0xffb451, 0xb86133, 0xffdda2, 0xffdd70, 0x26638d, 0x55ccdc,
            0x18505a, 0x378572, 0x47374a, 0x38866a, 0xc98e72, 0x964746, 0xd5e1ed, 0x0e1a31,
            0x526387, 0x565e7b, 0x706073, 0x416786, 0x926258, 0x426276, 0x425573, 0x866f65
        };

        // Local textures belong to one scene, never change the normal city atlas.
        internal static Texture2D Atlas(bool emission)
        {
            const int w = Tile * Columns, h = Tile * Rows;
            var pixels = new Color32[w * h];
            for (int tile = 0; tile < Columns * Rows; tile++)
            for (int y = 0; y < Tile; y++)
            for (int x = 0; x < Tile; x++)
            {
                int rgb = Colors[tile < Facade ? tile : Facade + tile % Columns];
                int lit = tile == Lamp ? 0xffbd62 : tile == Gold ? 0x814318 : tile == Glass ? 0x286783 : 0;
                if (tile >= Facade)
                {
                    int floor = tile < 24 ? 5 : 3;
                    if (y == 0 || y == 15 || x == 15) rgb = Colors[Slate];
                    else if (x % 4 == 1 || x % 4 == 2)
                    {
                        if (y % floor == 1 || y % floor == 2)
                        {
                            int window = (tile * 7 + x / 4 * 13 + y / floor * 3) % 11;
                            rgb = window < 3 ? 0xf0af6f : window < 5 ? 0x82adb9 : Colors[Deep];
                            if (window < 6) lit = window == 4 ? 0x6abdda : 0xffb25c;
                        }
                    }
                }
                int color = emission ? lit : rgb;
                int index = (tile / Columns * Tile + y) * w + tile % Columns * Tile + x;
                pixels[index] = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = emission ? "Paris · Window lights" : "Paris · Facades",
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal static Rect Foundation => TileUv(Slate);

        static Rect TileUv(int id) => new Rect((id % Columns + .025f) / Columns,
            (id / Columns + .025f) / Rows, .95f / Columns, .95f / Rows);

        static void Box(MeshBuilder b, int tile, float x, float z, float w, float d, float y, float h,
            int top = -1) => b.Box(x, z, w, d, y, h, TileUv(tile), TileUv(top < 0 ? tile : top));

        internal static void House(MeshBuilder b, float w, float d, float height, int seed, int quality)
        {
            int facade = Facade + (seed & 7) + (height > .32f ? 8 : 0);
            float eave = height * .78f;
            Box(b, facade, 0, 0, w, d, 0, eave, Slate);
            Box(b, Slate, 0, 0, w, d, eave, height * .08f, Zinc);
            int roof = (seed & 15) == 1 ? Red : Zinc;
            Box(b, roof, 0, 0, w * .78f, d * .72f, height * .86f, height * .14f);
            if (quality == 0) return;
            if ((seed & 1) == 0)
                Box(b, Slate, w * .23f, d * .14f, w * .13f, d * .18f, height, .028f, Stone);
            else
                Box(b, Blue, 0, 0, w * .48f, d * .27f, height, .012f, Glass);
        }

        internal static void Tree(MeshBuilder b, Vector3 at, float size, int seed)
        {
            float span = size * ((seed & 1) == 0 ? .52f : .63f);
            Box(b, Trunk, at.x, at.z, size * .12f, size * .12f, at.y, size * .34f);
            Box(b, Hedge, at.x, at.z, span, span, at.y + size * .34f, size * .39f, Leaf);
            Box(b, Leaf, at.x, at.z, span * .69f, span * .69f, at.y + size * .73f, size * .27f);
        }

        internal readonly struct Site
        {
            internal readonly string Name, District;
            internal readonly Vector2 Center;
            internal readonly float Width, Depth;
            internal readonly System.Action<MeshBuilder> Draw;

            // Flat icons are registered at the front edge. Move the footprint
            // toward its centre before sampling relief and reserving the lot.
            internal Site(string name, string district, Vector2 anchor, float setback, float w, float d,
                System.Action<MeshBuilder> draw)
            {
                Name = name;
                District = district;
                Center = new Vector2(anchor.x * CityPlanner.FieldW, (anchor.y - setback) * CityPlanner.FieldH);
                Width = w;
                Depth = d;
                Draw = draw;
            }

            internal float Radius => .5f * Mathf.Sqrt(Width * Width + Depth * Depth) * CityPlanner.PixelsPerUnit;
        }

        internal static readonly Site[] Sites =
        {
            new Site("Eiffel", "museum", Board.Tower, .024f, .52f, .40f, Tower),
            new Site("Arc", "west", Board.Arch, .018f, .50f, .26f, Arch),
            new Site("Louvre", "center", Board.Museum, .008f, .82f, .22f, Museum),
            new Site("Montmartre", "north", Board.Basilica, .015f, .57f, .30f, Basilica),
            new Site("Defense", "business", Board.HighRise, .025f, .74f, .27f, HighRise),
            new Site("Versailles", "versailles", Board.Palace, .026f, .85f, .26f, Palace),
            new Site("Stade", "denis", Board.Stadium, .009f, .80f, .44f, Stadium),
            new Site("West garden", "west", Board.WestGarden, 0, .54f, .20f, Garden),
            new Site("East garden", "east", Board.EastGarden, 0, .54f, .20f, Garden)
        };

        internal static void Reserve(List<CityPlanner.ExclusionZone> zones)
        {
            foreach (var s in Sites)
                zones.Add(new CityPlanner.ExclusionZone(s.Center, s.Radius + 3f, true, true));
        }

        internal static void BuildSite(MeshBuilder b, Site site, out Vector3 at)
        {
            at = CityPlanner.ToWorld(site.Center);
            float high = at.y, low = at.y;
            for (int i = 0; i < 4; i++)
            {
                float y = Relief.At(at.x + ((i & 1) == 0 ? -.5f : .5f) * site.Width,
                    at.z + ((i & 2) == 0 ? -.5f : .5f) * site.Depth);
                high = Mathf.Max(high, y);
                low = Mathf.Min(low, y);
            }
            at.y = high + .018f;
            Box(b, Slate, 0, 0, site.Width, site.Depth, low - at.y - .008f, at.y - low + .008f, Zinc);
            site.Draw(b);
        }

        static void Tower(MeshBuilder b)
        {
            // Four tapering piers leave the archway open from all four sides.
            for (int i = 0; i < 16; i++)
            {
                float f = 1f - i / 16f;
                float r = .015f + .18f * f * f;
                float w = .032f + .043f * f;
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    Box(b, (i % 3 == 0) ? Gold : Brass, x * r, z * r * .79f, w, w * .86f, i * .047f, .047f, Gold);
            }
            Box(b, Brass, 0, 0, .37f, .30f, .218f, .044f, Gold);
            Box(b, Lamp, 0, 0, .38f, .31f, .262f, .014f);
            Box(b, Gold, 0, 0, .22f, .18f, .461f, .03f, Lamp);
            Box(b, Lamp, 0, 0, .13f, .11f, .752f, .032f);
            Box(b, Gold, 0, 0, .039f, .039f, .784f, .14f);
            Box(b, Lamp, 0, 0, .034f, .034f, .924f, .038f);
        }

        static void Arch(MeshBuilder b)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Box(b, Stone, side * .15f, 0, .14f, .20f, 0, .29f, Cream);
                Box(b, Cream, side * .122f, 0, .118f, .21f, .19f, .055f);
                Box(b, Cream, side * .114f, 0, .154f, .21f, .245f, .048f);
                Box(b, Brass, side * .15f, 0, .16f, .23f, 0, .031f);
            }
            Box(b, Stone, 0, 0, .46f, .215f, .29f, .085f);
            Box(b, Cream, 0, 0, .49f, .24f, .375f, .027f);
            Box(b, Gold, 0, 0, .42f, .18f, .402f, .012f);
        }

        static void Museum(MeshBuilder b)
        {
            Box(b, Facade + 7, 0, .068f, .79f, .074f, 0, .142f, Cream);
            for (int i = 0; i < 7; i++)
            {
                float w = .186f - i * .026f;
                Box(b, i % 2 == 0 ? Glass : Blue, 0, -.01f, w, w, i * .028f, .028f, Glass);
            }
            for (int side = -1; side <= 1; side += 2)
                Box(b, Facade + 4, side * .34f, -.025f, .11f, .15f, 0, .176f, Zinc);
        }

        static void Basilica(MeshBuilder b)
        {
            Box(b, Stone, 0, 0, .53f, .24f, 0, .13f, Cream);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * .18f, size = i == 0 ? .19f : .127f, top = i == 0 ? .36f : .24f;
                Box(b, Cream, x, 0, size, size, .13f, top - .13f);
                for (int j = 0; j < 4; j++)
                {
                    float d = size * (1f - j * .19f);
                    Box(b, White, x, 0, d, d, top + .027f * j, .027f);
                }
                Box(b, Gold, x, 0, .017f, .017f, top + .108f, .065f);
                Box(b, Slate, x, -.126f, .055f, .018f, 0, .093f);
            }
        }

        static void HighRise(MeshBuilder b)
        {
            for (int i = 0; i < 4; i++)
            {
                float h = .32f + .115f * i;
                Box(b, Facade + 11, (i - 1.5f) * .18f, 0, .15f, .21f, 0, h, Glass);
                Box(b, Blue, (i - 1.5f) * .18f, 0, .11f, .17f, h, .04f, Glass);
            }
        }

        static void Palace(MeshBuilder b)
        {
            Box(b, Facade + 7, 0, 0, .82f, .14f, 0, .15f, Gold);
            for (int i = -1; i <= 1; i++)
            {
                Box(b, Facade + 4, i * .331f, -.024f, .167f, .195f, 0, .19f, Gold);
                Box(b, Blue, i * .331f, -.024f, .135f, .16f, .19f, .055f, Zinc);
                Box(b, Gold, i * .331f, -.024f, .02f, .02f, .245f, .056f);
            }
        }

        static void Stadium(MeshBuilder b)
        {
            Box(b, Field, 0, 0, .65f, .31f, 0, .02f);
            Box(b, White, 0, 0, .012f, .26f, .02f, .002f);
            for (int i = -1; i <= 1; i += 2)
            {
                Box(b, Blue, i * .345f, 0, .078f, .306f, 0, .106f, White);
                Box(b, Blue, 0, i * .171f, .64f, .078f, 0, .106f, White);
                for (int j = -1; j <= 1; j += 2)
                {
                    Box(b, Slate, i * .29f, j * .17f, .019f, .019f, .106f, .13f);
                    Box(b, Lamp, i * .29f, j * .17f, .085f, .024f, .236f, .025f);
                }
            }
        }

        static void Garden(MeshBuilder b)
        {
            Box(b, Blue, 0, 0, .14f, .14f, 0, .021f, Glass);
            Box(b, Glass, 0, 0, .027f, .027f, .021f, .061f);
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                Box(b, Hedge, i * .17f, j * .055f, .15f, .065f, 0, .042f, Leaf);
        }
    }
}
