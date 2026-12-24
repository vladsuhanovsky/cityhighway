using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    // Round shared edges, so adjacent pixels meet at fractional UI scales too.
    internal readonly struct PixelGrid
    {
        readonly ColorMesh _mesh;
        readonly float _scale, _x, _y;

        internal PixelGrid(ColorMesh mesh, Rect bounds, int width, int height)
        {
            _mesh = mesh;
            _scale = Mathf.Min(bounds.width / width, bounds.height / height);
            _x = bounds.x + (bounds.width - width * _scale) * .5f;
            _y = bounds.y + (bounds.height - height * _scale) * .5f;
        }

        internal void Box(int x, int y, int w, int h, int rgb) =>
            Box(x, y, w, h, new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));

        internal void Box(int x, int y, int w, int h, Color32 color)
        {
            float left = Mathf.Round(_x + x * _scale), top = Mathf.Round(_y + y * _scale);
            float width = Mathf.Round(_x + (x + w) * _scale) - left;
            float height = Mathf.Round(_y + (y + h) * _scale) - top;
            if (width > 0 && height > 0) _mesh.Rect(new Rect(left, top, width, height), color);
        }
    }

    /// <summary>Знак игровой роли. Цвет рамки принадлежит игроку.</summary>
    public sealed class CharacterIcon : VisualElement
    {
        readonly ColorMesh _mesh = new ColorMesh();
        CharacterKind _kind;
        Color _color;

        public CharacterIcon(float size, CharacterKind kind = CharacterKind.None, Color? color = null)
        {
            pickingMode = PickingMode.Ignore;
            style.width = style.height = size;
            style.flexShrink = 0;
            Set(kind, color ?? Theme.Gold);
            generateVisualContent += ctx =>
            {
                _mesh.Clear();
                DrawRole(_mesh, contentRect, _kind, _color);
                _mesh.Flush(ctx);
            };
        }

        public void Set(CharacterKind kind, Color color)
        {
            _kind = kind;
            _color = color;
            MarkDirtyRepaint();
        }

        internal static void DrawRole(ColorMesh mesh, Rect bounds, CharacterKind kind, Color32 rim)
        {
            var g = new PixelGrid(mesh, bounds, 24, 24);
            void B(int x, int y, int w, int h, int c) => g.Box(x, y, w, h, c);
            const int ink = 0x091728, white = 0xFFF4DC, gold = 0xFFC346, red = 0xFF515B, sky = 0x76DCFF;
            g.Box(3, 0, 18, 24, rim);
            g.Box(0, 3, 24, 18, rim);
            g.Box(1, 1, 22, 22, rim);
            B(2, 4, 20, 16, ink); B(4, 2, 16, 20, ink); B(3, 3, 18, 18, ink);
            B(4, 3, 16, 9, 0x1C3954); B(3, 5, 18, 6, 0x1C3954);
            switch (kind)
            {
                case CharacterKind.Lucky:
                    B(12, 12, 2, 7, 0x269E71); B(14, 18, 3, 2, 0x62E394);
                    for (int i = 0; i < 4; i++)
                    {
                        int x = i % 2 == 0 ? 5 : 12, y = i < 2 ? 4 : 11;
                        B(x + 1, y, 4, 6, 0x2BB978); B(x, y + 1, 6, 4, 0x4CDA76);
                        B(x + 1, y, 3, 2, 0xBDFA6C); B(x + 1, y + 5, 4, 1, 0x16865F);
                    }
                    B(10, 9, 3, 3, gold);
                    break;
                case CharacterKind.Foreman:
                    B(5, 10, 14, 6, 0xF58324); B(7, 7, 10, 7, gold);
                    B(10, 5, 4, 9, 0xDE631C); B(10, 5, 2, 8, 0xFFE873);
                    B(6, 10, 2, 4, 0xFFE873); B(8, 8, 2, 2, white);
                    B(4, 15, 16, 3, 0xD7581F); B(4, 15, 16, 1, 0xFFF18B);
                    B(6, 18, 12, 1, gold);
                    break;
                case CharacterKind.Insurer:
                    B(5, 6, 14, 8, sky); B(8, 5, 8, 2, sky); B(10, 4, 4, 1, white);
                    for (int i = 0; i < 3; i++) B(6 + 2 * i, 14 + i * 2, 12 - i * 4, 2, sky);
                    B(7, 8, 10, 6, 0x2374D2); B(9, 7, 6, 9, 0x2374D2); B(11, 16, 2, 2, 0x2374D2);
                    B(8, 11, 2, 2, white); B(10, 13, 2, 2, white);
                    for (int i = 0; i < 3; i++) B(11 + i * 2, 12 - i * 2, 2, 2, white);
                    break;
                case CharacterKind.Tollman:
                    B(5, 9, 4, 10, 0xED7344); B(4, 17, 7, 2, white);
                    B(5, 6, 4, 3, red); B(6, 5, 2, 2, gold);
                    B(5, 9, 15, 3, white);
                    for (int i = 0; i < 3; i++) B(6 + i * 5, 9, 3, 3, red);
                    B(13, 13, 5, 7, 0xD27B22); B(12, 14, 7, 5, gold);
                    B(14, 15, 3, 3, 0xE88C22); B(14, 14, 2, 1, white);
                    break;
                case CharacterKind.Official:
                    for (int i = 0; i < 4; i++) B(10 - 2 * i, 4 + i, 4 + 4 * i, 1, gold);
                    B(4, 8, 16, 2, white);
                    for (int i = 0; i < 4; i++)
                    {
                        B(5 + i * 4, 10, 2, 7, 0x95AECE); B(5 + i * 4, 10, 1, 6, white);
                    }
                    B(5, 17, 14, 1, white); B(4, 18, 16, 2, gold);
                    break;
                case CharacterKind.Bridger:
                    for (int i = 0; i < 4; i++)
                    {
                        B(7 + i, 6 + i, 2, 2, white); B(15 - i, 6 + i, 2, 2, white);
                        B(4 + i * 5, 10, 1, 4, gold);
                    }
                    B(6, 5, 2, 13, red); B(16, 5, 2, 13, red);
                    B(4, 13, 16, 2, gold); B(4, 13, 16, 1, white);
                    B(4, 18, 6, 1, sky); B(11, 19, 3, 1, sky); B(15, 18, 5, 1, sky);
                    break;
                default:
                    B(8, 6, 8, 2, white); B(7, 8, 2, 2, white); B(15, 8, 2, 4, white);
                    B(11, 11, 5, 2, white); B(11, 13, 2, 2, white); B(11, 17, 2, 2, gold);
                    break;
            }
        }
    }
}
