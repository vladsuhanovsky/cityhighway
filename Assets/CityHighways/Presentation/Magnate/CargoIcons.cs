using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>One pixel pattern per cargo type, shared by hub markers, controls and rules.</summary>
    public static class CargoIcons
    {
        public const string ResourcePath = GeneratedArt.CargoIcons;
        const int Size = 16;

        sealed class Symbol
        {
            readonly string[] _rows;
            readonly Color32[] _colors;
            Sprite _sprite;

            internal Symbol(CargoKind kind, params string[] rows)
            {
                _rows = rows;
                Color ink = MagnateView.KindColor(kind);
                _colors = new Color32[] { Color.Lerp(ink, Color.black, .42f), ink,
                    Color.Lerp(ink, Color.white, .45f), Color.white };
            }

            internal Sprite Sprite()
            {
                if (_sprite != null) return _sprite;
                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool rim = x == 0 || y == 0 || x == Size - 1 || y == Size - 1;
                    int tint = x >= 2 && x < 14 && y >= 2 && y < 14
                        ? "=#+@".IndexOf(_rows[y - 2][x - 2]) : -1;
                    pixels[(Size - y - 1) * Size + x] = rim ? _colors[1] :
                        tint < 0 ? new Color32(11, 25, 45, 255) : _colors[tint];
                }
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                _sprite = UnityEngine.Sprite.Create(texture, new Rect(0, 0, Size, Size),
                    new Vector2(.5f, .5f), Size, 0, SpriteMeshType.FullRect);
                _sprite.hideFlags = HideFlags.HideAndDontSave;
                return _sprite;
            }

            // Painter2D has no sprite brush. Batch adjacent pixels of each shade into a single path.
            internal void Paint(Painter2D p, Vector2 center)
            {
                float left = Mathf.Round(center.x) - 6, top = Mathf.Round(center.y) - 6;
                for (int tint = 0; tint < _colors.Length; tint++)
                {
                    char key = "=#+@"[tint];
                    p.BeginPath();
                    bool drawn = false;
                    for (int y = 0; y < _rows.Length; y++)
                    {
                        string row = _rows[y];
                        for (int x = 0; x < row.Length; x++)
                        {
                            if (row[x] != key) continue;
                            int start = x;
                            while (x + 1 < row.Length && row[x + 1] == key) x++;
                            p.MoveTo(new Vector2(left + start, top + y));
                            p.LineTo(new Vector2(left + x + 1, top + y));
                            p.LineTo(new Vector2(left + x + 1, top + y + 1));
                            p.LineTo(new Vector2(left + start, top + y + 1));
                            p.ClosePath();
                            drawn = true;
                        }
                    }
                    if (!drawn) continue;
                    p.fillColor = _colors[tint];
                    p.Fill();
                }
            }
        }

        // Shadow, base, highlight and glint use =, #, + and @ respectively.
        static readonly System.Collections.Generic.Dictionary<CargoKind, Symbol> Symbols = new()
        {
            [CargoKind.Regular] = new Symbol(CargoKind.Regular,
                "............",
                ".++++++++++.",
                ".+@@@@@@@@#.",
                ".+##====##=.",
                ".+@##==##@=.",
                ".+==####===.",
                ".+===##====.",
                ".+==####===.",
                ".+@##==##@=.",
                ".+##====##=.",
                ".##########.",
                "............"),
            [CargoKind.Perishable] = new Symbol(CargoKind.Perishable,
                ".......##...",
                "......#+#...",
                ".....#......",
                "..#######...",
                ".##++#####..",
                ".#+@######=.",
                ".#+#######=.",
                ".########==.",
                ".#######===.",
                "..#####===..",
                "...##.===...",
                "............"),
            [CargoKind.Heavy] = new Symbol(CargoKind.Heavy,
                "....####....",
                "...#++++#...",
                "...#+..+#...",
                "...######...",
                "..#++++++#..",
                "..########..",
                "..#@@@@@@#..",
                ".####@@###=.",
                ".####@@###=.",
                ".####@@###=.",
                ".==========.",
                "............"),
            [CargoKind.Hazard] = new Symbol(CargoKind.Hazard,
                ".....##.....",
                "....#++#....",
                "....#++#....",
                "...#++++#...",
                "...#+..+#...",
                "..#++..++#..",
                "..#++..++#..",
                ".#++++++++#.",
                ".#+++..+++#.",
                "#++++++++++#",
                "############",
                "............"),
            [CargoKind.Fragile] = new Symbol(CargoKind.Fragile,
                ".##......##.",
                ".#++++++++#.",
                ".#+++#.+++#.",
                ".#++#..+++#.",
                "..#+..#++#..",
                "..###.###=..",
                "...#####=...",
                ".....##.....",
                ".....##.....",
                ".....##.....",
                "...######...",
                "..++++++++.."),
            [CargoKind.Valuable] = new Symbol(CargoKind.Valuable,
                "............",
                "...######...",
                "..+@@++###..",
                ".+@@+##+###.",
                "+@@+####+###",
                ".++#++++#==.",
                "..+#++++#=..",
                "...+#++#=...",
                "....+##=....",
                ".....+=.....",
                "............",
                "............"),
            [CargoKind.Oversized] = new Symbol(CargoKind.Oversized,
                "..#......#..",
                ".##......##.",
                "############",
                ".##......##.",
                "..#......#..",
                "............",
                "++++++++++++",
                "#@##@##@##@#",
                "#@##@##@##@#",
                "############",
                "..==....==..",
                "............"),
        };

        public static bool Available => Symbols.Count > 0;
        public static Sprite Get(CargoKind kind) => Symbols.TryGetValue(kind, out var symbol) ? symbol.Sprite() : null;

        internal static void Marker(Painter2D painter, Vector2 center, CargoKind kind)
        {
            if (Symbols.TryGetValue(kind, out var symbol)) symbol.Paint(painter, center);
        }

        public static Label Chip(CargoKind kind, float size, float letterScale = .6f, float radius = 4f)
        {
            var sprite = Get(kind);
            var chip = Ui.Text(sprite == null ? MagnateView.KindLetter(kind) : "", size * letterScale, Theme.Text, true);
            chip.name = "cargo-icon-" + kind;
            chip.style.width = chip.style.height = size;
            chip.style.flexShrink = 0;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            if (sprite != null)
            {
                chip.style.backgroundImage = new StyleBackground(sprite);
                chip.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            }
            return chip;
        }
    }
}
