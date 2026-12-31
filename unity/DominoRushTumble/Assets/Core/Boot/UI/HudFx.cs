using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;
using UnityEngine.UI;

namespace DominoRush.Core.UI
{
    // Screen-space reward feedback layered over the HUD: coins that arc from the 3D stage into the
    // coin chip, a radiating burst for big moments, and pastel confetti for jackpots.
    public sealed class HudFx : MonoBehaviour
    {
        private sealed class CoinFlight
        {
            public RectTransform rect;
            public Image image;
            public Vector2 start;
            public Vector2 control;
            public Vector2 end;
            public float delay;
            public float duration;
            public float age;
            public float size;
            public float wobble;
        }

        private sealed class Shard
        {
            public RectTransform rect;
            public Image image;
            public Vector2 position;
            public float fallSpeed;
            public float sway;
            public float phase;
            public float age;
            public float lifetime;
            public float rotation;
            public float spin;
            public Color color;
        }

        private sealed class Flash
        {
            public RectTransform rect;
            public Image image;
            public float age;
            public float lifetime;
            public float from;
            public float to;
            public Color color;
            public bool ring;
        }

        private static readonly Color[] ConfettiColors =
        {
            new Color32(0xFF, 0xD1, 0x4A, 0xFF),
            new Color32(0xFF, 0x6F, 0xA8, 0xFF),
            new Color32(0x4F, 0xE3, 0xC3, 0xFF),
            new Color32(0x6B, 0xC7, 0xFF, 0xFF),
            new Color32(0xFF, 0xF1, 0xD6, 0xFF),
            new Color32(0xFF, 0xA4, 0x3D, 0xFF),
        };

        private RectTransform canvasRect;
        private RectTransform coinTarget;
        private System.Action onCoinArrived;
        private Sprite coinSprite;
        private Sprite shardSprite;
        private Sprite glowSprite;
        private Sprite ringSprite;
        private readonly List<CoinFlight> flights = new List<CoinFlight>();
        private readonly List<Shard> shards = new List<Shard>();
        private readonly List<Flash> flashes = new List<Flash>();

        public void Configure(UiFactory factory, RectTransform target, System.Action coinArrived)
        {
            canvasRect = factory != null ? factory.CanvasRect : null;
            coinTarget = target;
            onCoinArrived = coinArrived;
        }

        public void SetCoinTarget(RectTransform target)
        {
            coinTarget = target;
        }

        public void PlayCoinStream(Vector3 screenPoint, int amount)
        {
            if (canvasRect == null) return;
            if (AccessibilitySettings.ReducedMotion || coinTarget == null)
            {
                if (onCoinArrived != null) onCoinArrived();
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, new Vector2(screenPoint.x, screenPoint.y), null, out var start)) return;
            var targetScreen = RectTransformUtility.WorldToScreenPoint(null, coinTarget.position);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, targetScreen, null, out var end)) return;
            if (coinSprite == null) coinSprite = ProceduralTextures.RichIcon("coin");

            var count = Mathf.Clamp(3 + (amount / 3), 4, 9);
            for (var i = 0; i < count; i++)
            {
                var size = UnityEngine.Random.Range(52f, 70f);
                var rect = UiFactory.CreateRect("HudCoin", transform);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(size, size);
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = coinSprite;
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.color = new Color(1f, 1f, 1f, 0f);
                var jitter = new Vector2(UnityEngine.Random.Range(-46f, 46f), UnityEngine.Random.Range(-34f, 34f));
                var from = start + jitter;
                var mid = Vector2.Lerp(from, end, 0.5f) + new Vector2(UnityEngine.Random.Range(-170f, 170f), UnityEngine.Random.Range(170f, 320f));
                rect.anchoredPosition = from;
                flights.Add(new CoinFlight
                {
                    rect = rect,
                    image = image,
                    start = from,
                    control = mid,
                    end = end + new Vector2(UnityEngine.Random.Range(-10f, 10f), UnityEngine.Random.Range(-8f, 8f)),
                    delay = i * 0.045f,
                    duration = UnityEngine.Random.Range(0.5f, 0.64f),
                    size = size,
                    wobble = UnityEngine.Random.Range(0f, 6.28f),
                });
            }
        }

        public void PlayCelebration(bool grand)
        {
            if (canvasRect == null || AccessibilitySettings.ReducedMotion) return;
            if (glowSprite == null) glowSprite = ProceduralTextures.RadialGlow();
            if (ringSprite == null) ringSprite = ProceduralTextures.Ring(96);

            var center = new Vector2(0f, canvasRect.rect.height * 0.08f);
            AddFlash(center, glowSprite, new Color(1f, 0.85f, 0.45f, 0.72f), 380f, 1500f, 0.46f, false);
            AddFlash(center, ringSprite, new Color(1f, 0.93f, 0.65f, 0.9f), 260f, 1100f, 0.52f, true);
            if (!grand) return;

            if (shardSprite == null) shardSprite = ProceduralTextures.RoundedRect(6, 28, 44);
            var width = canvasRect.rect.width;
            var height = canvasRect.rect.height;
            var count = 44;
            for (var i = 0; i < count; i++)
            {
                var rect = UiFactory.CreateRect("HudConfetti", transform);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(UnityEngine.Random.Range(12f, 20f), UnityEngine.Random.Range(24f, 38f));
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = shardSprite;
                image.raycastTarget = false;
                var color = ConfettiColors[i % ConfettiColors.Length];
                image.color = color;
                var pos = new Vector2(UnityEngine.Random.Range(-width * 0.5f, width * 0.5f), (height * 0.5f) + UnityEngine.Random.Range(20f, 140f));
                rect.anchoredPosition = pos;
                shards.Add(new Shard
                {
                    rect = rect,
                    image = image,
                    position = pos,
                    fallSpeed = UnityEngine.Random.Range(880f, 1450f),
                    sway = UnityEngine.Random.Range(38f, 110f),
                    phase = UnityEngine.Random.Range(0f, 6.28f),
                    lifetime = UnityEngine.Random.Range(0.95f, 1.5f),
                    rotation = UnityEngine.Random.Range(0f, 360f),
                    spin = UnityEngine.Random.Range(-420f, 420f),
                    color = color,
                });
            }
        }

        private void AddFlash(Vector2 position, Sprite sprite, Color color, float from, float to, float lifetime, bool ring)
        {
            var rect = UiFactory.CreateRect(ring ? "HudBurstRing" : "HudBurstGlow", transform);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(from, from);
            rect.anchoredPosition = position;
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            image.color = new Color(color.r, color.g, color.b, 0f);
            flashes.Add(new Flash
            {
                rect = rect,
                image = image,
                lifetime = lifetime,
                from = from,
                to = to,
                color = color,
                ring = ring,
            });
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            UpdateFlights(dt);
            UpdateShards(dt);
            UpdateFlashes(dt);
        }

        private void UpdateFlights(float dt)
        {
            for (var i = flights.Count - 1; i >= 0; i--)
            {
                var coin = flights[i];
                if (coin.rect == null)
                {
                    flights.RemoveAt(i);
                    continue;
                }

                coin.age += dt;
                var local = coin.age - coin.delay;
                if (local < 0f)
                {
                    continue;
                }

                var k = Mathf.Clamp01(local / coin.duration);
                var eased = k * k * (3f - (2f * k));
                var inv = 1f - eased;
                var p = (inv * inv * coin.start) + (2f * inv * eased * coin.control) + (eased * eased * coin.end);
                coin.rect.anchoredPosition = p + new Vector2(Mathf.Sin((local * 9f) + coin.wobble) * 8f * inv, 0f);
                var scale = (0.55f + (Mathf.Sin(k * Mathf.PI) * 0.5f)) + (k * 0.25f);
                coin.rect.localScale = new Vector3(scale, scale, 1f);
                coin.image.color = new Color(1f, 1f, 1f, Mathf.Clamp01(local * 9f) * Mathf.Clamp01((1f - k) * 6f + 0.35f));
                if (k >= 1f)
                {
                    Destroy(coin.rect.gameObject);
                    flights.RemoveAt(i);
                    if (onCoinArrived != null) onCoinArrived();
                }
            }
        }

        private void UpdateShards(float dt)
        {
            for (var i = shards.Count - 1; i >= 0; i--)
            {
                var shard = shards[i];
                if (shard.rect == null)
                {
                    shards.RemoveAt(i);
                    continue;
                }

                shard.age += dt;
                shard.position.y -= shard.fallSpeed * dt;
                shard.position.x += Mathf.Sin((shard.age * 3.4f) + shard.phase) * shard.sway * dt;
                shard.rotation += shard.spin * dt;
                shard.rect.anchoredPosition = shard.position;
                shard.rect.localRotation = Quaternion.Euler(0f, 0f, shard.rotation);
                var fade = Mathf.Clamp01((shard.lifetime - shard.age) / 0.35f);
                shard.image.color = new Color(shard.color.r, shard.color.g, shard.color.b, fade);
                if (shard.age >= shard.lifetime)
                {
                    Destroy(shard.rect.gameObject);
                    shards.RemoveAt(i);
                }
            }
        }

        private void UpdateFlashes(float dt)
        {
            for (var i = flashes.Count - 1; i >= 0; i--)
            {
                var flash = flashes[i];
                if (flash.rect == null)
                {
                    flashes.RemoveAt(i);
                    continue;
                }

                flash.age += dt;
                var k = Mathf.Clamp01(flash.age / flash.lifetime);
                float eased;
                float alpha;
                if (flash.ring)
                {
                    eased = 1f - ((1f - k) * (1f - k));
                    alpha = (1f - k) * (1f - k);
                }
                else
                {
                    eased = 1f - ((1f - k) * (1f - k) * (1f - k));
                    alpha = Mathf.Pow(1f - k, 1.6f);
                }

                var size = Mathf.Lerp(flash.from, flash.to, eased);
                flash.rect.sizeDelta = new Vector2(size, size);
                flash.image.color = new Color(flash.color.r, flash.color.g, flash.color.b, flash.color.a * alpha);
                if (k >= 1f)
                {
                    Destroy(flash.rect.gameObject);
                    flashes.RemoveAt(i);
                }
            }
        }

        private void OnDestroy()
        {
            for (var i = 0; i < flights.Count; i++) if (flights[i].rect != null) Destroy(flights[i].rect.gameObject);
            for (var i = 0; i < shards.Count; i++) if (shards[i].rect != null) Destroy(shards[i].rect.gameObject);
            for (var i = 0; i < flashes.Count; i++) if (flashes[i].rect != null) Destroy(flashes[i].rect.gameObject);
            flights.Clear();
            shards.Clear();
            flashes.Clear();
        }
    }
}
