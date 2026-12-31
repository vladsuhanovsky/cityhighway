using UnityEngine;
using UnityEngine.UIElements;

namespace CityHighways.Presentation
{
    public static class MenuWordmark
    {
        const string Resource = "CityHighways/UI/ViaTopia";
        public static Texture2D Texture => Resources.Load<Texture2D>(Resource);
        // Keep the original transparent PNG intact. Ignore padding when sizing the title.
        public static readonly Rect UV = new Rect(64f / 1774, 118f / 887, 1680f / 1774, 594f / 887);
        public const float Aspect = 1680f / 594;

        internal static VisualElement Home(float width, float size)
        {
            var title = Create(Texture, Mathf.Min(width * 1.12f, size * 6.7f));
            title.name = "home-viatopia";
            title.style.marginBottom = 12f;
            return title;
        }

        internal static VisualElement Create(Texture2D texture, float width)
        {
            VisualElement mark;
            if (texture != null)
                mark = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, uv = UV };
            else
            {
                var text = Ui.Text(GameIdentity.Title, width * .16f, Theme.Gold, true);
                text.style.unityTextAlign = TextAnchor.MiddleCenter;
                text.style.whiteSpace = WhiteSpace.NoWrap;
                mark = text;
            }
            mark.pickingMode = PickingMode.Ignore;
            mark.style.width = width;
            mark.style.height = width / Aspect;
            mark.style.flexShrink = 0;
            return mark;
        }
    }
}
