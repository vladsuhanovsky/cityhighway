using CityHighways.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    /// <summary>Общая карта открытого ряда, руки, правил и анимаций получения.</summary>
    public sealed class CardView : VisualElement
    {
        readonly Label _name, _badge;
        readonly VisualElement _dim;
        readonly ColorMesh _mesh = new ColorMesh();
        readonly bool _showTitle;
        bool _back;
        public Resource? Resource { get; private set; }

        public CardView(float width, float height, bool withCount)
        {
            style.width = width;
            style.height = height;
            style.flexShrink = 0;
            style.overflow = Overflow.Hidden;
            _showTitle = width >= 60;
            Ui.Radius(this, 2);
            Ui.Border(this, width < 40 ? 1 : 2, MenuSkin.Edge);
            _name = Ui.Text("", width >= 76 ? 12 : 10, Color.white, true);
            _name.style.unityTextAlign = TextAnchor.MiddleCenter;
            _name.style.whiteSpace = WhiteSpace.NoWrap;
            _name.style.marginTop = 3;
            _name.pickingMode = PickingMode.Ignore;
            Add(_name);
            _badge = Ui.Number("", Mathf.Max(12, Mathf.Round(height * .17f)), Theme.Text, true);
            _badge.style.position = Position.Absolute;
            _badge.style.right = _badge.style.bottom = 2;
            _badge.style.backgroundColor = MenuSkin.Inset;
            _badge.style.unityTextAlign = TextAnchor.MiddleCenter;
            _badge.pickingMode = PickingMode.Ignore;
            Ui.Padding(_badge, 0, 4);
            Ui.Border(_badge, 1, Theme.Gold);
            Add(_badge);
            _dim = Ui.Box();
            Ui.Fill(_dim);
            _dim.pickingMode = PickingMode.Ignore;
            _dim.style.backgroundColor = new Color(.03f, .07f, .14f, .64f);
            Add(_dim);
            generateVisualContent += ctx =>
            {
                if (!Resource.HasValue && !_back) return;
                _mesh.Clear();
                DrawCard(_mesh, contentRect, Resource);
                _mesh.Flush(ctx);
            };
            Set(null);
        }

        public void Set(Resource? resource, int? count = null, bool dim = false)
        {
            Resource = resource;
            _back = false;
            style.backgroundColor = resource.HasValue ? MenuSkin.Inset : new Color(1, 1, 1, .03f);
            _name.text = _showTitle && resource.HasValue ? Palette.CardTitle(resource.Value) : "";
            _badge.text = resource.HasValue && count.HasValue ? count.Value.ToString() : "";
            Ui.Show(_badge, _badge.text.Length > 0);
            Ui.Show(_dim, resource.HasValue && dim);
            Pulse(0);
            MarkDirtyRepaint();
        }

        public void ShowBack()
        {
            Set(null);
            _back = true;
            style.backgroundColor = MenuSkin.Inset;
            MarkDirtyRepaint();
        }

        public void Pulse(float k)
        {
            float bump = Mathf.Sin(k * Mathf.PI);
            _badge.style.scale = new Scale(Vector3.one * (1f + .3f * bump));
            var edge = Resource.HasValue ? Palette.Card(Resource.Value) : MenuSkin.Edge;
            var border = Color.Lerp(edge, Theme.AccentHover, bump);
            style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor = border;
        }

        internal static void DrawCard(ColorMesh mesh, Rect bounds, Resource? resource)
        {
            var g = new PixelGrid(mesh, bounds, 32, 44);
            void B(int x, int y, int w, int h, int c) => g.Box(x, y, w, h, c);
            const int ink = 0x091426, white = 0xFFF4D7, gold = 0xFFC541, steel = 0x92B5D3;
            B(0, 0, 32, 44, ink);
            if (!resource.HasValue)
            {
                B(2, 2, 28, 40, gold); B(3, 3, 26, 38, 0x1C3954);
                B(10, 4, 12, 36, ink);
                for (int i = 0; i < 5; i++) B(15, 5 + i * 7, 2, 5, gold);
                return;
            }
            int accent = resource.Value == Core.Resource.Asphalt ? 0x98B2C7 :
                resource.Value == Core.Resource.Concrete ? 0xF5E9CE :
                resource.Value == Core.Resource.Steel ? 0x65D9F0 :
                resource.Value == Core.Resource.Gravel ? 0xE99469 : gold;
            B(0, 8, 32, 31, 0x193756); B(0, 14, 32, 20, 0x255175);
            B(0, 19, 32, 14, 0x407499); B(0, 26, 32, 13, 0x152B46);
            B(0, 8, 32, 1, accent);
            for (int i = 0; i < 8; i++) B(i * 4, 41, 3, 1, accent);
            B(4, 33, 24, 2, ink);
            switch (resource.Value)
            {
                case Core.Resource.Asphalt:
                    B(22, 12, 5, 5, gold);
                    for (int i = 0; i < 10; i++)
                    {
                        B(12 - i, 16 + i * 2, 8 + i * 2, 2, 0x364355);
                        B(12 - i, 16 + i * 2, 1, 2, white); B(19 + i, 16 + i * 2, 1, 2, white);
                        if (i % 3 != 1) B(15, 16 + i * 2, 2, 2, gold);
                    }
                    break;
                case Core.Resource.Concrete:
                    for (int i = 0; i < 3; i++)
                    {
                        int x = i == 2 ? 10 : 4 + 12 * i, y = i == 2 ? 15 : 24;
                        B(x, y, 12, 10, ink); B(x + 1, y + 1, 10, 8, 0xACAFAF);
                        B(x + 1, y + 1, 10, 3, 0xEBE8D8); B(x + 9, y + 4, 2, 5, 0x727D8A);
                        B(x + 2, y + 2, 3, 1, ink); B(x + 7, y + 2, 3, 1, ink);
                        B(x + 2, y + 5, 1, 1, white);
                    }
                    break;
                case Core.Resource.Steel:
                    for (int i = 0; i < 2; i++)
                    {
                        int x = 4 + i * 5, y = 13 + i * 11;
                        B(x, y, 19, 10, ink);
                        B(x + 1, y + 1, 17, 2, steel); B(x + 1, y + 3, 17, 5, 0x407191);
                        B(x + 1, y + 8, 17, 1, accent);
                        B(x + 1, y + 2, 8, 6, ink); B(x + 4, y + 2, 2, 6, white);
                        B(x + 1, y + 1, 8, 2, white); B(x + 1, y + 7, 8, 2, white);
                        B(x + 12, y + 1, 1, 8, 0x2BBED4);
                    }
                    break;
                case Core.Resource.Gravel:
                    for (int row = 0; row < 4; row++)
                    for (int i = 0; i <= row; i++)
                    {
                        int x = 13 - 3 * row + i * 6, y = 15 + row * 5;
                        B(x, y + 2, 6, 4, ink); B(x + 1, y + 1, 4, 4, 0xAC654D);
                        B(x + 2, y, 3, 2, 0xFFD1A2); B(x, y + 2, 3, 2, accent);
                    }
                    break;
                case Core.Resource.Machinery:
                    B(4, 29, 18, 5, ink); B(6, 30, 14, 3, steel);
                    for (int i = 0; i < 4; i++) B(7 + i * 4, 31, 2, 2, ink);
                    B(3, 23, 16, 6, 0xDD6C18); B(3, 23, 16, 4, gold);
                    B(8, 17, 9, 7, ink); B(10, 18, 6, 5, 0x84D7F9);
                    B(8, 16, 9, 1, gold); B(5, 25, 4, 1, ink);
                    for (int i = 0; i < 6; i++) B(16 + i, 23 - 2 * i, 3, 4, gold);
                    B(22, 13, 4, 3, gold); B(24, 15, 3, 7, 0xEF8417);
                    B(25, 22, 2, 6, white); B(22, 28, 7, 4, gold); B(20, 31, 8, 2, 0xDD6C18);
                    break;
            }
        }
    }
}
