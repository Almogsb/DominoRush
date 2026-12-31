using UnityEngine;

namespace DominoRush.Core.UI
{
    // Motion timing and easing. Reference canvas is 1080x1920.
    public static class UiStyle
    {
        public const float DurationSnap = 0.14f;
        public const float DurationPop = 0.26f;
        public const float DurationSlide = 0.26f;
        public const float DurationBounce = 0.42f;

        public static float BackOut(float k, float overshoot)
        {
            k = Mathf.Clamp01(k);
            var c3 = overshoot + 1f;
            var u = k - 1f;
            return 1f + c3 * u * u * u + overshoot * u * u;
        }

        public static float EaseOutCubic(float k)
        {
            k = Mathf.Clamp01(k);
            return 1f - (1f - k) * (1f - k) * (1f - k);
        }
    }
}
