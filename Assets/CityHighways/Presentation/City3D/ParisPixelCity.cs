using System.Collections.Generic;
using UnityEngine;
using Board = CityHighways.Presentation.ParisPixelBoard;

namespace CityHighways.Presentation
{
    // District-batched geometry in the normal city camera. Keep the existing
    // terrain relief, road meshes, traffic, crossings and construction crews.
    internal static class ParisPixelCity
    {
        const int Tile = 16, Columns = 8, Rows = 6;
        const int Slate = 0, Zinc = 1, Gold = 2, Brass = 3, Cream = 4, Lamp = 5,
            Blue = 6, Glass = 7, Hedge = 8, Leaf = 9, Trunk = 10, Field = 11,
            Stone = 12, Red = 13, White = 14, Deep = 15, Facade = 16,
            Roof = 32, Ochre = 40, Maple = 41, Copper = 42, TileRed = 43, Hull = 44, Foam = 45;
        static readonly int[] Colors =
        {
            0x20304b, 0x617da0, 0xffb451, 0xb86133, 0xffdda2, 0xffdd70, 0x26638d, 0x55ccdc,
            0x18505a, 0x378572, 0x47374a, 0x38866a, 0xc98e72, 0x964746, 0xd5e1ed, 0x0e1a31,
            0xad8991, 0x9d8e92, 0xc98e74, 0x7787a2, 0xb57362, 0x9d9494, 0x877b93, 0xc3a17c,
            0x536e9a, 0x476795, 0x3e6578, 0x49557b, 0xb2564c, 0x596a92, 0x417e82, 0x425278,
            0xb76536, 0xf2a645, 0x469392, 0xdd5944, 0xf1464d, 0x7be6ed, 0x719bad, 0x383951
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
                // The second row of façades reuses the first row's wall colours.
                int rgb = Colors[tile < Facade + Columns ? tile : tile - Columns];
                int lit = tile == Lamp ? 0xffbd62 : tile == Gold ? 0x814318 : tile == Glass ? 0x286783 : 0;
                if (tile >= Roof && tile < Roof + Columns)
                {
                    if (y == 0 || x == 15) rgb = Colors[Slate];
                    else if (x == 0 || y == 15 || (y == 8 && x < 12)) rgb = 0x879dbc;
                    else if (x % 5 == 2 && y > 1) rgb = 0x3a5173;
                    if ((x == 5 || x == 6) && (y == 4 || y == 5))
                    {
                        rgb = tile % 3 == 0 ? 0xf9bd86 : 0x9ac4d5;
                        if (tile % 3 == 0) lit = 0xe58941;
                    }
                }
                else if (tile >= Facade && tile < Roof)
                {
                    int floor = tile < 24 ? 5 : 3;
                    if (y == 0 || y == 15 || x == 15) rgb = Colors[Slate];
                    else if (y == 3 && tile % 3 == 0)
                        rgb = x % 4 < 2 ? 0xe05449 : 0xffdba8;
                    else if (y % floor == 0) rgb = 0x4c485d;
                    else if (x % 4 == 1 || x % 4 == 2)
                    {
                        if (y % floor == 1 || y % floor == 2)
                        {
                            int window = (tile * 7 + x / 4 * 13 + y / floor * 3) % 11;
                            rgb = window < 4 ? 0xffbe71 : window < 6 ? 0x88afc8 : Colors[Deep];
                            if (window < 5) lit = window == 4 ? 0x437e9b : 0xff9239;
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
            // The dark cornice and two successively smaller courses give
            // the silhouettes a mansard profile, even on the lowest setting.
            float eave = height * .72f;
            int roof = Roof + ((seed >> 4) & 7);
            Box(b, facade, 0, 0, w, d, 0, eave, Slate);
            Box(b, Slate, 0, 0, w, d, eave, height * .08f, Zinc);
            Box(b, roof, 0, 0, w * .90f, d * .87f, height * .80f, height * .20f);
            if (quality == 0) return;
            Box(b, roof, 0, 0, w * .74f, d * .56f, height, .012f);
            if ((seed & 1) == 0)
                Box(b, Stone, w * .25f, d * .13f, w * .12f, d * .14f, height + .012f, .022f, Red);
            else
                Box(b, Blue, 0, 0, w * .35f, d * .16f, height + .012f, .006f, Glass);
            if (quality == 2 && seed % 3 == 0)
                for (int side = -1; side <= 1; side += 2)
                    Box(b, Slate, w * .21f * side, -d * .39f, w * .16f, d * .18f,
                        height * .82f, height * .14f, Cream);
        }

        internal static void Tree(MeshBuilder b, Vector3 at, float size, int seed)
        {
            float span = size * ((seed & 1) == 0 ? .68f : .79f);
            bool fringe = Mathf.Abs(at.x) > BoardLayout.WorldWidth * .43f ||
                Mathf.Abs(at.z) > BoardLayout.WorldDepth * .43f;
            bool autumn = !fringe && (seed & 7) == 1;
            int baseLeaf = autumn ? Ochre : Hedge;
            int tip = fringe ? Hedge : autumn ? Maple : (seed & 2) == 0 ? Copper : Leaf;
            if (fringe) baseLeaf = Deep;
            Box(b, Trunk, at.x, at.z, size * .12f, size * .12f, at.y, size * .34f);
            Box(b, baseLeaf, at.x, at.z, span, span, at.y + size * .34f, size * .39f, tip);
            Box(b, tip, at.x, at.z, span * .69f, span * .69f, at.y + size * .73f, size * .27f);
        }

        // Use the same smoothed centreline as the water collider. Each item
        // is baked into the promenade mesh, with no individual GameObjects.
        internal static Vector3 RiverPoint(IReadOnlyList<Vector3> river, float u, out Vector3 tangent)
        {
            float x = (u - .5f) * BoardLayout.WorldWidth;
            int i = 0;
            while (i + 2 < river.Count && river[i + 1].x < x) i++;
            Vector3 a = river[i], b = river[i + 1];
            tangent = (b - a).normalized;
            return Vector3.Lerp(a, b, Mathf.InverseLerp(a.x, b.x, x));
        }

        internal static void Promenade(MeshBuilder output, IReadOnlyList<Vector3> river,
            CityHighways.Core.CityMap map, float bankRadius, float bankHeight, float waterHeight)
        {
            var local = new MeshBuilder();
            var spans = new List<(Vector3 start, Vector3 dir)>();
            foreach (var road in map.Roads)
            {
                if (!road.IsBridge) continue;
                var a = map.GetLocation(road.A);
                var b = map.GetLocation(road.B);
                var start = BoardLayout.World(a.X, a.Y);
                var end = BoardLayout.World(b.X, b.Y);
                start.y = end.y = 0;
                spans.Add((start, end - start));
            }
            bool NearBridge(Vector3 at)
            {
                foreach (var (start, dir) in spans)
                {
                    float t = Mathf.Clamp01(Vector3.Dot(at - start, dir) / Mathf.Max(.0001f, dir.sqrMagnitude));
                    if ((at - start - dir * t).sqrMagnitude < .0225f) return true;
                }
                return false;
            }

            // Gas lamps are part of the emissive atlas, not real-time lights.
            for (int i = 1; i < 54; i++)
            {
                float u = i / 54f;
                var point = RiverPoint(river, u, out var direction);
                var normal = new Vector3(direction.z, 0, -direction.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    var p = point + normal * (side * bankRadius);
                    if (NearBridge(p)) continue;
                    Box(output, Deep, p.x, p.z, .026f, .026f, bankHeight, .027f, Brass);
                    Box(output, Slate, p.x, p.z, .013f, .013f, bankHeight + .027f, .083f);
                    Box(output, Lamp, p.x, p.z, .031f, .031f, bankHeight + .11f, .034f);
                    Box(output, Brass, p.x, p.z, .041f, .041f, bankHeight + .144f, .009f, Gold);
                    // Short broken reflection in the water, just inside the wall.
                    var glint = point + normal * (side * (bankRadius - .042f));
                    Box(output, Gold, glint.x, glint.z, .032f, .014f, waterHeight, .002f);
                }
            }

            // Glazed excursion boats moored between the bridge spans.
            foreach (float u in Board.FerryStops)
            {
                var point = RiverPoint(river, u, out var direction);
                var normal = new Vector3(direction.z, 0, -direction.x);
                point += normal * (u < .5f ? .044f : -.044f);
                local.Clear();
                Box(local, Hull, 0, 0, .35f, .095f, 0, .029f, White);
                Box(local, White, 0, 0, .37f, .10f, .029f, .011f);
                Box(local, Blue, 0, 0, .29f, .082f, .04f, .033f, Glass);
                for (int i = -3; i <= 3; i++)
                    Box(local, Lamp, i * .039f, 0, .026f, .085f, .047f, .019f);
                Box(local, White, 0, 0, .31f, .09f, .073f, .009f);
                Box(local, Glass, .037f, 0, .175f, .064f, .082f, .008f);
                Box(local, TileRed, -.093f, 0, .035f, .044f, .082f, .041f, Slate);
                for (int i = 0; i < 3; i++)
                    Box(local, Foam, -.221f - i * .05f, .018f * (i % 2), .034f, .012f, 0, .002f);
                point.y = waterHeight;
                output.Append(local, Matrix4x4.TRS(point, Quaternion.FromToRotation(Vector3.right, direction), Vector3.one));
            }
        }

        internal static Texture2D Water()
        {
            const int w = 64, h = 16;
            var pixels = new Color32[w * h];
            var random = new System.Random(1889);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w;)
            {
                int n = random.Next(2, 8);
                var c = y < 2 || y > 13 ? new Color32(27, 91, 158, 255)
                    : random.Next(7) == 0 ? new Color32(116, 221, 234, 255)
                    : random.Next(2) == 0 ? new Color32(30, 163, 205, 255)
                    : new Color32(32, 123, 194, 255);
                for (int i = 0; i < n && x < w; i++) pixels[y * w + x++] = c;
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Paris · Seine current", filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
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

        internal static IEnumerable<Vector3> Parks()
        {
            foreach (var park in Board.Parks)
                yield return new Vector3(park.x * CityPlanner.FieldW, park.y * CityPlanner.FieldH,
                    Mathf.Min(park.rx * CityPlanner.FieldW / Board.GridWidth,
                        park.ry * CityPlanner.FieldH / Board.GridHeight) * .83f);
        }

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
            // Four open, tapering trusses. The upper stages are progressively
            // narrower. Cross-bracing reads from both sides of the river.
            var iron = TileUv(Brass);
            var gold = TileUv(Gold);
            var lights = TileUv(Lamp);
            void Stage(float y0, float y1, float lo, float hi, float girder, int bays)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 Leg(int index, float t)
                    {
                        float r = Mathf.Lerp(lo, hi, t);
                        return new Vector3(index % 4 < 2 ? r : -r, Mathf.Lerp(y0, y1, t),
                            (index % 4 == 1 || index % 4 == 2 ? 1 : -1) * r * .79f);
                    }
                    var foot = Leg(corner, 0);
                    var top = Leg(corner, 1);
                    b.Beam(foot, top, girder, girder, gold, lights);
                    for (int j = 0; j < bays; j++)
                    {
                        float a = j / (float)bays, c = (j + 1f) / bays;
                        var left = Leg(corner, a);
                        var right = Leg(corner + 1, a);
                        b.Beam(left, Leg(corner + 1, c), .012f, .012f, iron, gold);
                        b.Beam(right, Leg(corner, c), .012f, .012f, iron, gold);
                        b.Beam(left, right, .013f, .013f, gold, gold);
                    }
                }
            }
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                Box(b, Stone, i * .193f, j * .152f, .092f, .080f, 0, .036f, Cream);
            Stage(.03f, .265f, .193f, .132f, .055f, 0);
            for (int axis = 0; axis < 2; axis++)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 ArchPoint(int k)
                {
                    float t = k / 5f;
                    float h = .232f - t * t * .102f;
                    float plane = side * (.14f + .029f * t * t);
                    return axis == 0 ? new Vector3(t * .154f, h, plane * .79f) :
                        new Vector3(plane, h, t * .12f);
                }
                for (int k = -5; k < 5; k++) b.Beam(ArchPoint(k), ArchPoint(k + 1), .024f, .031f, gold, lights);
            }
            Box(b, Brass, 0, 0, .36f, .30f, .252f, .045f, Gold);
            Box(b, Lamp, 0, 0, .37f, .31f, .292f, .014f);
            Stage(.306f, .56f, .132f, .067f, .035f, 2);
            Box(b, Brass, 0, 0, .202f, .175f, .545f, .036f, Gold);
            Box(b, Lamp, 0, 0, .21f, .18f, .581f, .013f);
            Stage(.594f, 1.03f, .065f, .018f, .022f, 5);
            Box(b, Lamp, 0, 0, .105f, .095f, 1.015f, .037f);
            Box(b, Gold, 0, 0, .029f, .029f, 1.052f, .142f);
            Box(b, Lamp, 0, 0, .04f, .04f, 1.194f, .036f);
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
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = -5; i <= 5; i++)
                    Box(b, Cream, i * .038f, side * .11f, .018f, .018f, .307f, .043f);
                for (int pier = -1; pier <= 1; pier += 2)
                {
                    Box(b, Brass, pier * .15f, side * .102f, .065f, .018f, .052f, .129f);
                    Box(b, Cream, pier * .15f, side * .115f, .032f, .012f, .071f, .085f);
                    Box(b, Lamp, pier * .15f, side * .11f, .047f, .018f, .197f, .017f);
                }
            }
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
