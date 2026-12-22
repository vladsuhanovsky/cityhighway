using UnityEngine;

namespace CityHighways.Presentation
{
    /// <summary>Общая ориентация карточек для одного положения камеры.</summary>
    public readonly struct CityTreeCardFrame
    {
        public readonly float Tilt, Yaw;
        public readonly Vector3 Right, Up, Normal;

        public CityTreeCardFrame(float tilt, float yaw)
        {
            Tilt = tilt;
            Yaw = yaw;
            float t = tilt * Mathf.Deg2Rad;
            float sin = Mathf.Sin(t), cos = Mathf.Cos(t);
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Right = rotation * Vector3.right;
            Up = rotation * new Vector3(0f, sin, cos);
            var toCamera = rotation * new Vector3(0f, cos, -sin);
            // Освещение кроны остаётся направленным преимущественно вверх.
            Normal = (Vector3.up + toCamera * 0.4f).normalized;
        }
    }

    /// <summary>Small pure LOD policy: only refresh billboards that can currently be drawn.</summary>
    public static class CityTreeCardRefreshPolicy
    {
        public static bool UseCards(float pixelsPerUnit, int quality, bool showingCards)
        {
            float threshold = quality == 0 ? 125f : quality == 1 ? 100f : 80f;
            return pixelsPerUnit < (showingCards ? threshold + 10f : threshold);
        }

        public static bool ShouldRefresh(bool cardsVisible, float appliedTilt,
            float appliedYaw, float cameraTilt, float cameraYaw)
        {
            if (!cardsVisible) return false;
            if (float.IsNaN(cameraTilt) || float.IsInfinity(cameraTilt) ||
                float.IsNaN(cameraYaw) || float.IsInfinity(cameraYaw)) return false;
            if (float.IsNaN(appliedTilt) || float.IsNaN(appliedYaw)) return true;
            return Mathf.Abs(cameraTilt - appliedTilt) > 3f ||
                   Mathf.Abs(Mathf.DeltaAngle(cameraYaw, appliedYaw)) > 4f;
        }
    }
}
