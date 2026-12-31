using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    // Coroutine-free, unscaled-time tween runner. Reduced motion turns transforms into instant snaps.
    public static class UiMotion
    {
        private static UiMotionRunner runner;

        private static UiMotionRunner Runner
        {
            get
            {
                if (runner != null) return runner;
                var go = new GameObject("UiMotionRunner");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideInHierarchy;
                runner = go.AddComponent<UiMotionRunner>();
                return runner;
            }
        }

        public static bool Reduced => AccessibilitySettings.ReducedMotion;

        public static void Pop(Transform target, float fromScale = 0.72f, float duration = UiStyle.DurationPop, float overshoot = 1.7f, float delay = 0f)
        {
            if (target == null) return;
            if (Reduced)
            {
                target.localScale = Vector3.one;
                return;
            }

            target.localScale = Vector3.one * fromScale;
            Runner.Add(new UiTween { kind = TweenKind.Scale, transform = target, from = fromScale, to = 1f, duration = duration, delay = delay, overshoot = overshoot });
        }

        public static void ScaleTo(Transform target, float to, float duration = UiStyle.DurationSnap, float delay = 0f)
        {
            if (target == null) return;
            if (Reduced || duration <= 0f)
            {
                target.localScale = Vector3.one * to;
                return;
            }

            Runner.Add(new UiTween { kind = TweenKind.Scale, transform = target, from = target.localScale.x, to = to, duration = duration, delay = delay });
        }

        public static void Pulse(Transform target, float scale = 1.06f, float duration = UiStyle.DurationBounce)
        {
            if (target == null || Reduced) return;
            Runner.Add(new UiTween { kind = TweenKind.Pulse, transform = target, from = 1f, to = scale, duration = duration });
        }

        public static void Slide(RectTransform rect, Vector2 from, Vector2 to, float duration = UiStyle.DurationSlide, float delay = 0f, Action done = null)
        {
            if (rect == null) return;
            if (Reduced || duration <= 0f)
            {
                rect.anchoredPosition = to;
                if (done != null) done();
                return;
            }

            rect.anchoredPosition = from;
            Runner.Add(new UiTween { kind = TweenKind.Slide, rect = rect, fromPos = from, toPos = to, duration = duration, delay = delay, done = done });
        }

        public static void Fade(CanvasGroup group, float from, float to, float duration = UiStyle.DurationSlide, float delay = 0f, Action done = null)
        {
            if (group == null) return;
            if (duration <= 0f)
            {
                group.alpha = to;
                if (done != null) done();
                return;
            }

            group.alpha = from;
            Runner.Add(new UiTween { kind = TweenKind.Fade, group = group, from = from, to = to, duration = duration, delay = delay, done = done });
        }

        public static void Cancel(Transform target)
        {
            if (runner != null && target != null) runner.Cancel(target);
        }
    }

    internal enum TweenKind { Scale, Pulse, Slide, Fade }

    internal sealed class UiTween
    {
        public TweenKind kind;
        public Transform transform;
        public RectTransform rect;
        public CanvasGroup group;
        public float from;
        public float to;
        public float duration;
        public float delay;
        public float overshoot;
        public float elapsed;
        public Vector2 fromPos;
        public Vector2 toPos;
        public Action done;
        public bool Done;
    }

    internal sealed class UiMotionRunner : MonoBehaviour
    {
        private readonly List<UiTween> tweens = new List<UiTween>(32);

        public void Add(UiTween tween)
        {
            if (tweens.Count >= 256) return;
            tweens.Add(tween);
        }

        public void Cancel(Transform target)
        {
            for (var i = tweens.Count - 1; i >= 0; i--)
            {
                var t = tweens[i];
                if (t.transform == target || (t.rect != null && t.rect == target)) tweens.RemoveAt(i);
            }
        }

        private void Update()
        {
            if (tweens.Count == 0) return;
            var dt = Time.unscaledDeltaTime;
            for (var i = 0; i < tweens.Count; i++)
            {
                var t = tweens[i];
                if (t.Done) continue;
                if (t.delay > 0f)
                {
                    t.delay -= dt;
                    continue;
                }

                t.elapsed += dt;
                var k = t.duration > 0f ? Mathf.Clamp01(t.elapsed / t.duration) : 1f;
                switch (t.kind)
                {
                    case TweenKind.Scale:
                        if (t.transform != null)
                        {
                            var s = Mathf.Lerp(t.from, t.to, UiStyle.BackOut(k, t.overshoot > 0f ? t.overshoot : 1.2f));
                            t.transform.localScale = new Vector3(s, s, 1f);
                        }

                        break;
                    case TweenKind.Pulse:
                        if (t.transform != null)
                        {
                            var s = 1f + (t.to - 1f) * Mathf.Sin(k * Mathf.PI);
                            t.transform.localScale = new Vector3(s, s, 1f);
                        }

                        break;
                    case TweenKind.Slide:
                        if (t.rect != null) t.rect.anchoredPosition = Vector2.LerpUnclamped(t.fromPos, t.toPos, UiStyle.EaseOutCubic(k));
                        break;
                    case TweenKind.Fade:
                        if (t.group != null) t.group.alpha = Mathf.Lerp(t.from, t.to, k);
                        break;
                }

                if (k >= 1f)
                {
                    t.Done = true;
                    if (t.done != null) t.done();
                }
            }

            for (var i = tweens.Count - 1; i >= 0; i--) if (tweens[i].Done) tweens.RemoveAt(i);
        }
    }

    // Value tick-up for chips and counters.
    public sealed class UiCountUp : MonoBehaviour
    {
        private Text label;
        private Func<int, string> formatter;
        private float shown;
        private int target;
        private int last;
        private float duration = 0.32f;
        private bool initialised;

        public void Bind(Text text, Func<int, string> format, int initial)
        {
            label = text;
            formatter = format;
            target = initial;
            last = initial;
            shown = initial;
            initialised = true;
            if (label != null) label.text = Format(initial);
        }

        public void Set(int value, bool instant = false)
        {
            if (!initialised) return;
            if (value == target) return;
            if (instant || UiMotion.Reduced)
            {
                target = value;
                last = value;
                shown = value;
                if (label != null) label.text = Format(value);
                return;
            }

            if (value < last || Mathf.Abs(value - last) > 200000)
            {
                shown = last;
            }

            target = value;
            last = value;
            gameObject.SetActive(true);
        }

        private string Format(int value)
        {
            return formatter != null ? formatter(value) : UiText.FormatNumber(value);
        }

        private void Update()
        {
            if (!initialised || label == null) return;
            if (Mathf.Approximately(shown, target)) return;
            var dt = Time.unscaledDeltaTime;
            shown = Mathf.MoveTowards(shown, target, Mathf.Max(1f, Mathf.Abs(target - shown)) * dt / duration + 0.5f);
            label.text = Format(Mathf.RoundToInt(shown));
        }
    }
}
