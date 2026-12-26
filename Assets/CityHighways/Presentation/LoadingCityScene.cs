using UnityEngine;
using UnityEngine.UIElements;
using Vehicle = CityHighways.Presentation.MenuHighwayOverlay.Vehicle;

namespace CityHighways.Presentation
{
    /// <summary>A harbour, a starting grid or a suspension bridge on the menu's pixel highway.</summary>
    internal sealed class LoadingCityScene : VisualElement
    {
        readonly GameMode _mode;
        readonly ColorMesh _mesh = new ColorMesh();
        float _elapsed, _unit, _width, _deck;
        bool Night => _mode == GameMode.Coop;

        internal LoadingCityScene(GameMode mode)
        {
            _mode = mode;
            name = "loading-city";
            pickingMode = PickingMode.Ignore;
            Ui.Fill(this);
            generateVisualContent += Draw;
            schedule.Execute(() =>
            {
                if (Ui.ReducedMotion) return;
                _elapsed += .05f;
                MarkDirtyRepaint();
            }).Every(50);
        }

        static Color Ink(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        // Snap shared edges, including at non-integer UI scales.
        void Block(float x, float y, float width, float height, Color color)
        {
            _mesh.Rect(Rect.MinMaxRect(Mathf.Round(x * _unit), Mathf.Round(y * _unit),
                Mathf.Round((x + width) * _unit), Mathf.Round((y + height) * _unit)), color);
        }

        void Draw(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w < 1 || h < 1) return;
            _mesh.Clear();
            _unit = Mathf.Min(w / 300f, h / 200f);
            _width = w / _unit;
            _deck = Mathf.Round(h * .64f / _unit);
            float horizon = _deck - 16;
            Color sky = Ink(Night ? 0x15699d : _mode == GameMode.Classic ? 0xcd4d72 : 0xb46467);
            Color glow = Ink(Night ? 0x56c9ce : _mode == GameMode.Classic ? 0xff956b : 0xffc372);
            float split = horizon * .52f;
            _mesh.VerticalGradient(new Rect(0, 0, w, split * _unit), Ink(0x081328), Color.Lerp(Ink(0x121f42), sky, .33f));
            _mesh.VerticalGradient(new Rect(0, split * _unit, w, (horizon - split) * _unit),
                Color.Lerp(Ink(0x121f42), sky, .33f), glow);
            _mesh.VerticalGradient(new Rect(0, horizon * _unit, w, h - horizon * _unit),
                Ink(0x193252), Ink(0x070f20));
            Sky(horizon, glow);
            Skyline(horizon);
            switch (_mode)
            {
                case GameMode.Magnate: Port(horizon); break;
                case GameMode.Classic: Circuit(); break;
                case GameMode.Coop: Bridge(); break;
            }
            Highway();
            _mesh.Flush(context);
        }

        void Sky(float y, Color glow)
        {
            float x = Mathf.Round(_width * (Night ? .58f : _mode == GameMode.Classic ? .5f : .65f));
            for (int i = 0; i < 80; i++)
            {
                float sx = (i * 193 % 397) * _width / 397;
                float sy = (i * 73 % 83) * y / 107;
                if (sx > _width * .22f && sx < _width * .78f && sy < y * .52f) continue;
                Block(sx, sy, 1, 1, new Color(1, 1, 1, i % 3 == 0 ? .8f : .38f));
            }
            float radius = Night ? 10 : 19;
            for (int i = 0; i < 3; i++)
            {
                float r = radius + (2 - i) * 5;
                for (int row = -(int)r; row <= r; row++)
                {
                    if (!Night && row > 0 && row % 4 == 0) continue;
                    float half = Mathf.Round(Mathf.Sqrt(r * r - row * row));
                    Color light = Night ? Ink(0xe4ffff) : Color.Lerp(Ink(0xfff9bf), glow, (row + r) / (2 * r));
                    light.a = i == 2 ? 1f : .10f;
                    Block(x - half, y - (Night ? 34 : 24) + row, 2 * half, 1, light);
                }
            }
            for (int i = 0; i < 12; i++)
            {
                float sx = (i * 43 % 53) * _width / 53;
                float sy = y - 46 + i * 19 % 29;
                var tint = new Color(1, .9f, .8f, Night ? .09f : .17f);
                Block(sx, sy, 20 + i % 7, 1, tint);
                Block(sx + 5, sy - 2, 9 + i % 8, 2, tint);
            }
            for (int i = 0; i < 65; i++)
            {
                float sx = (i * 73 % 83) * _width / 83;
                Block(sx, y + i * 7 % 14, 2 + i % 10, 1, new Color(.3f, .8f, 1f, .24f));
                if (i < 13) Block(x - 14 + i * 13 % 21 + Mathf.Round(3 * Mathf.Sin(i + _elapsed * 2)),
                    y + i, 4 + i % 9, 1, glow);
            }
        }

        void Skyline(float y)
        {
            for (int layer = 0; layer < 2; layer++)
            {
                Color wall = layer == 0 ? Ink(Night ? 0x254972 : 0x704563) : Ink(0x182744);
                float left = 0;
                for (int i = 0; left < _width; i++)
                {
                    int seed = i * 37 + layer * 31;
                    int width = 6 + seed % 11;
                    float side = Mathf.Abs(left / _width - .5f) * 2;
                    float height = 4 + Mathf.Floor((seed % 23 + (1 - layer) * 8) * (.23f + side));
                    float top = y - height;
                    Block(left, top, width, height, wall);
                    if (i % 3 == 0)
                    {
                        Block(left + 2, top - 2, width - 4, 2, wall);
                        Block(left + 4, top - 7, 1, 5, wall);
                        Block(left + 4, top - 8, 1, 1, Ink(0xff755b));
                    }
                    if (layer == 1)
                        for (int col = 2; col < width - 1; col += 3)
                            for (int row = 2; row < height - 1; row += 3)
                                if ((col * 5 + row + seed) % 7 < 4)
                                    Block(left + col, top + row, 1, 1, Ink((row + i) % 3 == 0 ? 0xffcf70 : 0x5796bf));
                    left += width;
                }
            }
        }

        void Container(float x, float y, Color color)
        {
            Block(x, y, 17, 8, Ink(0x111f36));
            Block(x + 1, y + 1, 15, 6, color);
            Block(x + 1, y + 1, 15, 1, new Color(1, 1, 1, .28f));
            for (int i = 2; i < 16; i += 3) Block(x + i, y + 2, 1, 5, new Color(0, 0, 0, .24f));
        }

        void Port(float y)
        {
            Color steel = Ink(0x252641), gold = Ink(0xffae33);
            void Crane(float x, float top)
            {
                Block(x - 4, top, 8, y - top, steel);
                Block(x - 3, top, 2, y - top, gold);
                Block(x - 17, top, 54, 4, steel);
                Block(x - 17, top, 54, 2, gold);
                Block(x - 14, top + 4, 8, 5, steel);
                Block(x + 4, top + 4, 6, 6, steel);
                Block(x + 5, top + 5, 4, 3, Ink(0x8fe6fb));
                Block(x, top - 12, 2, 12, steel);
                for (int i = 0; i < 12; i++)
                {
                    Block(x - i, top - 12 + i, 2, 1, steel);
                    Block(x + 1 + i * 3, top - 12 + i, 3, 1, steel);
                }
                float drop = 14 + Mathf.Round(3 * Mathf.Sin(_elapsed + x));
                Block(x + 20, top + 4, 1, drop, steel);
                Block(x + 31, top + 4, 1, drop, steel);
                Container(x + 17, top + 4 + drop, gold);
            }
            Crane(Mathf.Round(_width * .17f), y - 44);
            Crane(Mathf.Round(_width * .76f), y - 36);
            float start = Mathf.Round(_width * .48f) - 62;
            Block(start + 5, y - 6, 113, 12, steel);
            Block(start, y - 6, 126, 4, steel);
            Block(start + 5, y + 4, 113, 2, Ink(0xe45542));
            Block(start + 9, y - 23, 16, 17, Ink(0xffecc8));
            Block(start + 5, y - 25, 23, 5, steel);
            Block(start + 9, y - 24, 16, 2, Ink(0x7ccbea));
            Block(start + 14, y - 31, 4, 6, steel);
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < (i == 1 ? 3 : i == 4 ? 1 : 2); j++)
                    Container(start + 27 + i * 18, y - 14 - 8 * j, (i + j) % 3 == 0 ? gold :
                        Ink((i + j) % 3 == 1 ? 0xe94e48 : 0x13bcb5));
        }

        void Circuit()
        {
            Color steel = Ink(0x19203a);
            for (int i = 0; i < 2; i++)
            {
                float x = Mathf.Round(_width * (i == 0 ? .23f : .77f));
                float top = _deck - 55;
                Block(x - 2, top, 5, 55, steel);
                Block(x - 1, top, 1, 55, Ink(0x8d5984));
                Block(x - 16, top - 1, 33, 15, steel);
                for (int col = 0; col < 10; col++)
                    for (int row = 0; row < 4; row++)
                        if ((col + row) % 2 == 0)
                            Block(x - 15 + col * 3, top + row * 3, 3, 3, Color.white);
                Block(x - 11, top + 14, 22, 7, steel);
                for (int j = 0; j < 4; j++) Block(x - 9 + 5 * j, top + 15, 4, 4, Ink(0x53ffcd));
            }
            Block(0, _deck - 16, _width, 5, steel);
            for (int i = 0; i < _width; i += 12)
                for (int j = 0; j < 5; j++) Block(i + 2 - Mathf.Abs(j - 2), _deck - 16 + j, 4, 1, Ink(0xff405d));
        }

        void Bridge()
        {
            Color steel = Ink(0x10243d), teal = Ink(0x4af2de);
            float span = Mathf.Round(_width * .26f);
            for (int i = 0; i <= _width; i++)
            {
                float t = i < span ? (span - i) / span : i > _width - span ? (i + span - _width) / span :
                    (i - _width * .5f) / (_width * .5f - span);
                float y = _deck - 25 - Mathf.Round(30 * t * t);
                Block(i, y, 1, 2, teal);
                if (i % 6 == 0) Block(i, y + 2, 1, _deck - y - 2, Ink(0x3780a2));
                if (i % 12 == 0) Block(i, y + 2, 1, 2, Ink(0xffec93));
            }
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? span : _width - span;
                Block(x - 9, _deck - 55, 18, 5, steel);
                Block(x - 9, _deck - 37, 18, 4, steel);
                for (int j = -1; j <= 1; j += 2)
                {
                    Block(x + j * 7 - 3, _deck - 60, 6, 60, steel);
                    Block(x + j * 7 - 2, _deck - 59, 2, 58, teal);
                    Block(x + j * 7 - 2, _deck - 62, 3, 2, Ink(0xff805f));
                }
            }
        }

        void Highway()
        {
            Block(0, _deck - 3, _width, 16, Ink(0x10182a));
            Block(0, _deck - 3, _width, 1, Ink(0x8293ab));
            Block(0, _deck + 6, _width, 1, Ink(0x657697));
            for (int i = 0; i < _width; i += 16) Block(i, _deck + 3, 8, 1, Ink(0xffdf96));
            void Drive(float offset, float speed, int color, Vehicle vehicle)
            {
                float x = Mathf.Repeat(_width * offset + speed * _elapsed + 32, _width + 64) - 32;
                MenuHighwayOverlay.PixelCar(_mesh, Mathf.Round(x) * _unit, (_deck - 5) * _unit,
                    Ink(color), true, _unit, vehicle, Night ? 1f : .35f);
            }
            if (_mode == GameMode.Magnate)
            {
                Drive(.33f, 19, 0xffad29, Vehicle.DumpTruck);
                Drive(.65f, 19, 0xff6945, Vehicle.DumpTruck);
            }
            else if (Night)
            {
                Drive(.42f, 25, 0x30dcca, Vehicle.Bus);
                Drive(.57f, 25, 0xffc63a, Vehicle.Car);
            }
            else
            {
                Drive(.36f, 62, 0x56c6ff, Vehicle.Car);
                Drive(.57f, 62, 0xff3146, Vehicle.Car);
                Drive(.82f, 62, 0xffbd2b, Vehicle.Car);
            }
        }
    }
}
