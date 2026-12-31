using UnityEngine;

namespace DominoRush.Core.UI
{
    // Layout and motion constants for the "Royal Storybook" skin. Reference canvas is 1080x1920.
    public static class UiStyle
    {
        public const int RadiusChip = 16;
        public const int RadiusCard = 24;
        public const int RadiusButton = 32;
        public const int RadiusPanel = 40;
        public const int RadiusHero = 56;

        public const float StrokeCard = 2f;
        public const float StrokeChip = 3f;
        public const float StrokeSecondary = 4f;
        public const float StrokePrimary = 5f;
        public const float StrokeGoldRim = 6f;

        public const float Space1 = 4f;
        public const float Space2 = 8f;
        public const float Space3 = 12f;
        public const float Space4 = 16f;
        public const float Space5 = 20f;
        public const float Space6 = 24f;
        public const float Space7 = 32f;
        public const float Space8 = 40f;

        public static readonly Vector2 ShadowChip = new Vector2(0f, -3f);
        public static readonly Vector2 ShadowCard = new Vector2(0f, -6f);
        public static readonly Vector2 ShadowPanel = new Vector2(0f, -10f);
        public static readonly Vector2 ShadowModal = new Vector2(0f, -18f);

        public const float DurationSnap = 0.14f;
        public const float DurationPop = 0.26f;
        public const float DurationSlide = 0.26f;
        public const float DurationClose = 0.15f;
        public const float DurationBounce = 0.42f;
        public const float DurationBreathe = 2.4f;

        public const float MinTouchRefPx = 96f;

        public static float Snap(float k) { return 1f - (1f - k) * (1f - k) * (1f - k); }
        public static float PopCurve(float k) { return BackOut(k, 1.7f); }
        public static float BounceCurve(float k) { return Mathf.Sin(k * Mathf.PI) * (1f - k * 0.35f); }
        public static float Breathe(float time) { return 0.5f + 0.5f * Mathf.Sin(time * (Mathf.PI * 2f / DurationBreathe)); }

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

        public static float EaseInOut(float k)
        {
            k = Mathf.Clamp01(k);
            return k < 0.5f ? 2f * k * k : 1f - Mathf.Pow(-2f * k + 2f, 2f) * 0.5f;
        }

        public static float Remap(float value, float inMin, float inMax, float outMin, float outMax)
        {
            if (Mathf.Approximately(inMax, inMin)) return outMin;
            return Mathf.Lerp(outMin, outMax, Mathf.Clamp01((value - inMin) / (inMax - inMin)));
        }
    }
}
