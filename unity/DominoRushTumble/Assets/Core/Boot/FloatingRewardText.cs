using DominoRush.Core.Accessibility;
using UnityEngine;
using UnityEngine.Rendering;

namespace DominoRush.Core.Boot
{
    public sealed class FloatingRewardText
    {
        public const float RiseHeight = 1.2f;
        public const float Lifetime = 0.9f;

        private GameObject gameObject;
        private Transform transform;
        private TextMesh textMesh;
        private readonly TextMesh[] outline = new TextMesh[8];
        private static readonly Color Ink = new Color(0.06f, 0.05f, 0.3f).linear; // text colours reach the shader as they are
        private Vector3 origin;
        private Transform rider; // set: the origin is in this transform's space, so the text keeps its place on the screen
        private Color color = Color.white;
        private float age;
        private float life = Lifetime;
        private float baseScale = 1f;
        private bool active;

        public bool Active => active;

        public void Initialize(Transform parent, Font font, int index)
        {
            gameObject = new GameObject("FloatingReward_" + index);
            transform = gameObject.transform;
            transform.SetParent(parent, false);
            textMesh = gameObject.AddComponent<TextMesh>();
            textMesh.font = font;
            textMesh.fontSize = 64;
            textMesh.characterSize = 0.06f;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.fontStyle = FontStyle.Bold;
            textMesh.text = string.Empty;
            var renderer = gameObject.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                if (font != null) renderer.sharedMaterial = font.material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            // Dark copies all around, heavier below: an outline that reads over sky, grass and sand alike.
            var copies = new GameObject[outline.Length];
            for (var i = 0; i < copies.Length; i++) copies[i] = Object.Instantiate(gameObject);
            for (var i = 0; i < copies.Length; i++)
            {
                copies[i].name = "Outline" + i;
                copies[i].transform.SetParent(transform, false);
                copies[i].transform.localPosition = new Vector3(Mathf.Cos(i * Mathf.PI / 4f) * 0.046f, (Mathf.Sin(i * Mathf.PI / 4f) * 0.046f) - 0.014f, 0.03f);
                outline[i] = copies[i].GetComponent<TextMesh>();
            }

            gameObject.SetActive(false);
        }

        public void Show(string value, Vector3 position, Color tint, float scale, float duration, Transform rideOn)
        {
            if (gameObject == null || textMesh == null || transform == null) return;
            rider = rideOn;
            origin = rider != null ? rider.InverseTransformPoint(position) : position;
            color = tint;
            age = 0f;
            life = duration > 0.05f ? duration : Lifetime;
            baseScale = scale > 0.05f ? scale : 1f;
            textMesh.text = value ?? string.Empty;
            textMesh.color = color;
            foreach (var copy in outline)
            {
                copy.text = textMesh.text;
                copy.color = new Color(Ink.r, Ink.g, Ink.b, color.a);
            }

            transform.position = position;
            transform.localScale = Vector3.one * baseScale;
            active = true;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        public void Tick(float delta, Transform cameraTransform)
        {
            if (!active || gameObject == null || textMesh == null || transform == null) return;
            age += delta;
            if (age >= life)
            {
                Hide();
                return;
            }

            var reduced = AccessibilitySettings.ReducedMotion;
            var t = Mathf.Clamp01(age / life);
            var position = rider != null ? rider.TransformPoint(origin) : origin;
            if (!reduced)
            {
                var inv = 1f - t;
                var ease = 1f - (inv * inv * inv);
                position.y += RiseHeight * ease;
            }

            transform.position = position;
            if (cameraTransform != null) transform.rotation = cameraTransform.rotation;

            var scale = baseScale;
            if (!reduced)
            {
                if (t < 0.16f) scale *= Mathf.Lerp(1.35f, 1f, t / 0.16f);
                else if (t > 0.8f) scale *= Mathf.Lerp(1f, 0.9f, (t - 0.8f) / 0.2f);
            }

            transform.localScale = Vector3.one * scale;
            var alpha = t < 0.55f ? 1f : 1f - ((t - 0.55f) / 0.45f);
            textMesh.color = new Color(color.r, color.g, color.b, color.a * Mathf.Clamp01(alpha));
            foreach (var copy in outline) copy.color = new Color(Ink.r, Ink.g, Ink.b, color.a * Mathf.Clamp01(alpha * alpha));
        }

        public void Hide()
        {
            active = false;
            age = 0f;
            if (gameObject != null && gameObject.activeSelf) gameObject.SetActive(false);
        }
    }
}
