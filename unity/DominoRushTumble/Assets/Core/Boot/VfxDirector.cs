using DominoRush.Core.Accessibility;
using DominoRush.Core.UI;
using DominoRush.Features.Tumble;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public sealed class VfxDirector : MonoBehaviour
    {
        private const int DustPoolSize = 40;
        private const int SparklePoolSize = 96;
        private const int RingPoolSize = 8;
        private const int BeamPoolSize = 4;
        private const int TextPoolSize = 8;
        private const int PendingCapacity = 16;
        private const float TwoPi = 6.2831853f;

        private struct DustParticle
        {
            public bool active;
            public Vector3 position;
            public Vector3 velocity;
            public float age;
            public float life;
            public float sizeStart;
            public float sizeEnd;
            public Color color;
        }

        private struct SparkleParticle
        {
            public bool active;
            public Vector3 position;
            public Vector3 velocity;
            public float age;
            public float life;
            public float size;
            public float drag;
            public float gravity;
            public float angle;
            public float spin;
            public Color color;
        }

        private struct RingParticle
        {
            public bool active;
            public Vector3 position;
            public float age;
            public float life;
            public float startSize;
            public float endSize;
            public float pulseAmp;
            public float pulsePhase;
            public bool horizontal;
            public bool pulse;
            public Color color;
        }

        private struct BeamParticle
        {
            public bool active;
            public Vector3 position;
            public float age;
            public float life;
            public float width;
            public float height;
            public Color color;
        }

        private struct PendingBurst
        {
            public float delay;
            public byte kind;
            public bool flag;
            public Vector3 position;
            public Color color;
            public float a;
            public float b;
            public float c;
        }

        private GreyboxWorld world;
        private CameraRig rig;
        private GreyboxGame game;
        private Transform vfxRoot;
        private Camera cam;
        private Font font;
        private bool initialized;
        private uint rng = 0x9E3779B9u;

        private readonly VfxQuad[] dustQuads = new VfxQuad[DustPoolSize];
        private readonly DustParticle[] dust = new DustParticle[DustPoolSize];
        private int dustCursor;
        private int dustActive;

        private readonly VfxQuad[] sparkleQuads = new VfxQuad[SparklePoolSize];
        private readonly SparkleParticle[] sparkles = new SparkleParticle[SparklePoolSize];
        private int sparkleCursor;
        private int sparkleActive;

        private readonly VfxQuad[] ringQuads = new VfxQuad[RingPoolSize];
        private readonly RingParticle[] rings = new RingParticle[RingPoolSize];
        private int ringCursor;
        private int ringActive;

        private readonly VfxQuad[] beamQuads = new VfxQuad[BeamPoolSize];
        private readonly BeamParticle[] beams = new BeamParticle[BeamPoolSize];
        private int beamCursor;
        private int beamActive;

        // One sign per element: it jumps out of the stone when its beat is hit.
        private sealed class SignPop
        {
            public VfxQuad quad;
            public Vector3 position;
            public float age;
            public float life;
            public float size;
            public Color color;
        }

        private readonly SignPop[] signs = new SignPop[ElementCombo.Beats];

        private readonly FloatingRewardText[] texts = new FloatingRewardText[TextPoolSize];
        private int textCursor;

        private readonly PendingBurst[] pending = new PendingBurst[PendingCapacity];
        private int pendingCount;

        private VfxQuad flashQuad;
        private Color flashColor = Color.white;
        private float flashTimer;
        private float flashLife;
        private float flashAlpha;

        private bool cardAuraActive;
        private float cardAuraTimer;
        private float cardAuraSparkle;
        private Vector3 cardAuraPosition;

        public void Initialize(GreyboxWorld greyboxWorld, CameraRig cameraRig, GreyboxGame owner)
        {
            world = greyboxWorld;
            rig = cameraRig;
            game = owner;
            if (initialized) return;

            VfxPools.EnsureInitialized();
            var rootObject = new GameObject("VfxRoot");
            rootObject.transform.position = Vector3.zero;
            rootObject.transform.rotation = Quaternion.identity;
            rootObject.transform.localScale = Vector3.one;
            vfxRoot = rootObject.transform;

            for (var i = 0; i < DustPoolSize; i++) dustQuads[i] = VfxPools.CreateQuad("VfxDust", vfxRoot, VfxPools.CircleMaterial);
            for (var i = 0; i < SparklePoolSize; i++) sparkleQuads[i] = VfxPools.CreateQuad("VfxSparkle", vfxRoot, VfxPools.SparkMaterial);
            for (var i = 0; i < RingPoolSize; i++) ringQuads[i] = VfxPools.CreateQuad("VfxRing", vfxRoot, VfxPools.RingMaterial);
            for (var i = 0; i < BeamPoolSize; i++) beamQuads[i] = VfxPools.CreateQuad("VfxBeam", vfxRoot, VfxPools.BeamMaterial);
            for (var i = 0; i < signs.Length; i++) signs[i] = new SignPop { quad = VfxPools.CreateQuad("VfxSign", vfxRoot, VfxPools.SignMaterial(ElementCombo.Signs[i])) };

            font = UiFonts.Display;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font != null)
            {
                for (var i = 0; i < TextPoolSize; i++)
                {
                    var floating = new FloatingRewardText();
                    floating.Initialize(vfxRoot, font, i);
                    texts[i] = floating;
                }
            }

            EnsureCamera();
            initialized = true;
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            ClearAll();
            if (flashQuad != null && flashQuad.gameObject != null) Destroy(flashQuad.gameObject);
            if (vfxRoot != null) Destroy(vfxRoot.gameObject);
            flashQuad = null;
            vfxRoot = null;
            initialized = false;
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            EnsureCamera();
            var delta = Time.deltaTime;
            TickPending(delta);
            TickDust(delta);
            TickSparkles(delta);
            TickRings(delta);
            TickBeams(delta);
            TickSigns(delta);
            TickCardAura(delta);
            TickFlash(delta);
            TickTexts(delta);
        }

        public void ClearAll()
        {
            if (!initialized) return;
            for (var i = 0; i < DustPoolSize; i++)
            {
                dust[i].active = false;
                if (dustQuads[i] != null && dustQuads[i].gameObject != null && dustQuads[i].gameObject.activeSelf) dustQuads[i].gameObject.SetActive(false);
            }

            dustActive = 0;
            dustCursor = 0;

            for (var i = 0; i < SparklePoolSize; i++)
            {
                sparkles[i].active = false;
                if (sparkleQuads[i] != null && sparkleQuads[i].gameObject != null && sparkleQuads[i].gameObject.activeSelf) sparkleQuads[i].gameObject.SetActive(false);
            }

            sparkleActive = 0;
            sparkleCursor = 0;

            for (var i = 0; i < RingPoolSize; i++)
            {
                rings[i].active = false;
                if (ringQuads[i] != null && ringQuads[i].gameObject != null && ringQuads[i].gameObject.activeSelf) ringQuads[i].gameObject.SetActive(false);
            }

            ringActive = 0;
            ringCursor = 0;

            for (var i = 0; i < BeamPoolSize; i++)
            {
                beams[i].active = false;
                if (beamQuads[i] != null && beamQuads[i].gameObject != null && beamQuads[i].gameObject.activeSelf) beamQuads[i].gameObject.SetActive(false);
            }

            beamActive = 0;
            beamCursor = 0;
            foreach (var sign in signs)
            {
                if (sign != null && sign.quad.gameObject != null) sign.quad.gameObject.SetActive(false);
            }

            pendingCount = 0;
            cardAuraActive = false;
            cardAuraTimer = 0f;
            cardAuraSparkle = 0f;

            for (var i = 0; i < TextPoolSize; i++)
            {
                if (texts[i] != null) texts[i].Hide();
            }

            textCursor = 0;
            flashTimer = 0f;
            flashLife = 0f;
            flashAlpha = 0f;
            if (flashQuad != null && flashQuad.gameObject != null && flashQuad.gameObject.activeSelf) flashQuad.gameObject.SetActive(false);
        }

        public void DominoDust(Vector3 basePosition, string chainMaterial)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            var color = VfxPools.MaterialColor(chainMaterial);
            color.a = 0.44f;
            SpawnDust(basePosition, color, 2, 1f);
        }

        // What the falling wave stirs up as it runs through an element.
        public void ElementTrail(int element, int stone, Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            var color = GreyboxWorldBuilder.ElementLight[element];
            color.a = 0.8f;
            var top = position + (Vector3.up * 0.7f);
            switch (element)
            {
                case 0: // earth: grit
                    SpawnDust(position, new Color(0.62f, 0.45f, 0.27f, 0.6f), 3, 1.3f);
                    break;
                case 1: // air: widening gusts
                    if (stone % 2 == 0) SpawnRing(top, color, 0.3f, 1.9f, 0.4f, true, false, 0f);
                    SpawnDust(top, new Color(0.92f, 0.97f, 1f, 0.35f), 1, 1.6f);
                    break;
                case 2: // fire: tongues and sparks
                    if (stone % 3 == 0) SpawnBeam(position, color, 0.55f, 1.7f, 0.34f);
                    SparkleBurst(top, color, 2, 2.4f);
                    break;
                default: // water: ripples and drops
                    if (stone % 2 == 0) SpawnRing(position + (Vector3.up * 0.06f), color, 0.3f, 1.7f, 0.45f, true, false, 0f);
                    SparkleBurst(top, color, 2, 2f);
                    break;
            }
        }

        public void ElementHit(int element, Vector3 position, bool perfect)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            EnsureCamera();
            var color = GreyboxWorldBuilder.ElementLight[element];
            color.a = 1f;
            SpawnRing(position + (Vector3.up * 0.1f), color, 0.5f, perfect ? 4.4f : 2.8f, 0.5f, true, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.9f), color, perfect ? 22 : 10, perfect ? 3.6f : 2.4f);
            // The same size on screen whether the stone is at the player's feet or at the far end.
            var reach = cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, position) / 9f, 0.3f, 1.6f) : 1f;
            if (perfect) SpawnBeam(position, color, 1.1f * reach, 4.5f * reach, 0.45f);
            if (perfect) Flash(color, 0.1f, 0.2f);
            if (cam != null) PopSign(element, cam.transform.position + (cam.transform.forward * 9f) + (cam.transform.up * 0.9f), perfect ? 1.35f : 1f, 0.6f); // under the verdict
        }

        // One element takes the whole line.
        public void ElementStorm(int element)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            EnsureCamera();
            if (cam == null) return;
            var at = cam.transform.position + (cam.transform.forward * 9f) + (cam.transform.up * 1.2f);
            var color = GreyboxWorldBuilder.ElementLight[element];
            color.a = 1f;
            PopSign(element, at, 2.6f, 0.9f);
            SparkleBurst(at, color, 36, 5f);
            Flash(color, 0.22f, 0.5f);
        }

        // The signs that made the bonus, side by side in front of the player.
        public void Celebrate(ElementCombo combo, int run, int lastBeat)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            EnsureCamera();
            if (cam == null) return;
            var eye = cam.transform;
            var at = eye.position + (eye.forward * 9f) + (eye.up * 2.6f); // above the text, which rises to 1.7
            if (combo.IsHarmony)
            {
                for (var i = 0; i < signs.Length; i++) PopSign(combo.Element(i), at + (eye.right * ((i - 1.5f) * 1.05f)), 1f, 1.5f);
            }
            else PopSign(combo.Element(lastBeat), at, 0.6f + (run * 0.35f), 1.5f);

            SparkleBurst(at, combo.IsHarmony ? VfxPools.Gold : GreyboxWorldBuilder.ElementLight[combo.Element(lastBeat)], combo.IsHarmony ? 24 : run * 8, 3.6f);
            if (combo.IsHarmony || run > 2) Flash(VfxPools.Gold, 0.14f, 0.3f);
        }

        private void PopSign(int element, Vector3 position, float size, float life)
        {
            var sign = signs[element];
            if (sign == null || sign.quad.gameObject == null) return;
            // On the screen, like the texts: the camera moves on while it shows. Drawn at a third of the distance and size,
            // which looks the same and keeps it in front of the stones at the player's feet.
            sign.position = cam.transform.InverseTransformPoint(position) / 3f;
            sign.age = 0f;
            sign.life = life;
            sign.size = size / 3f;
            sign.color = Color.Lerp(GreyboxWorldBuilder.ElementLight[element], Color.white, 0.35f);
            sign.quad.gameObject.SetActive(true);
            TickSigns(0f);
        }

        private void TickSigns(float delta)
        {
            foreach (var sign in signs)
            {
                if (cam == null || sign == null || sign.quad.gameObject == null || !sign.quad.gameObject.activeSelf) continue;
                sign.age += delta;
                var t = sign.age / sign.life;
                if (t >= 1f)
                {
                    sign.quad.gameObject.SetActive(false);
                    continue;
                }

                var pop = t < 0.18f ? Mathf.Lerp(0.3f, 1.2f, t / 0.18f) : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((t - 0.18f) / 0.15f));
                sign.quad.transform.position = cam.transform.TransformPoint(sign.position) + (cam.transform.up * (t * 0.12f));
                sign.quad.transform.rotation = cam.transform.rotation;
                sign.quad.transform.localScale = new Vector3(sign.size * pop, sign.size * pop, 1f);
                var c = sign.color;
                c.a = Mathf.Clamp01((1f - t) * 2.5f);
                VfxPools.Tint(sign.quad, c);
            }
        }

        public void ChargeSparkles(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SparkleBurst(position, VfxPools.WarmGold, 8, 1.9f);
        }

        public void ChainStart(Vector3 position, bool charged)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnRing(position, charged ? VfxPools.Gold : VfxPools.WarmGold, 0.4f, charged ? 2.8f : 2.0f, 0.42f, true, false, 0f);
            if (!charged) return;
            SparkleBurst(position + (Vector3.up * 0.5f), VfxPools.Gold, 16, 2.8f);
            Flash(VfxPools.Gold, 0.1f, 0.22f);
        }

        public void ChargedChain(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnRing(position, VfxPools.Gold, 0.6f, 3.6f, 0.5f, true, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.6f), VfxPools.Gold, 20, 3.2f);
            QueueSparkles(0.12f, position + (Vector3.up * 0.8f), VfxPools.WarmGold, 12, 2.8f);
            Flash(VfxPools.Gold, 0.12f, 0.24f);
        }

        public void OutcomeBanner(Vector3 position, Color color, bool grand)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnRing(position, color, 0.4f, grand ? 4.2f : 2.4f, grand ? 0.6f : 0.45f, true, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.45f), color, grand ? 20 : 8, grand ? 3.2f : 2.0f);
            if (!grand) return;
            QueueRing(0.14f, position, VfxPools.White, 0.3f, 5.2f, 0.55f, true);
            QueueSparkles(0.16f, position + (Vector3.up * 0.8f), VfxPools.WarmGold, 14, 3.2f);
            Flash(color, 0.14f, 0.24f);
        }

        public void ImpactBurst(Vector3 position, Color color, bool grand)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnRing(position, color, 0.5f, grand ? 4.6f : 3.0f, grand ? 0.55f : 0.45f, true, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.35f), color, grand ? 26 : 14, grand ? 3.8f : 2.6f);
            if (grand) QueueSparkles(0.1f, position + (Vector3.up * 0.6f), VfxPools.White, 10, 3.4f);
            Flash(color, grand ? 0.16f : 0.08f, 0.22f);
        }

        public void Celebrate(Vector3 position, string outcome)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            var jackpot = outcome == TumbleOutcomes.Jackpot;
            var wreck = outcome == TumbleOutcomes.Wreck;
            var main = jackpot ? VfxPools.Gold : (wreck ? VfxPools.Red : VfxPools.Cyan);
            var second = jackpot ? VfxPools.WarmGold : VfxPools.White;
            SpawnRing(position, main, 0.4f, jackpot ? 6.0f : 4.6f, 0.7f, true, false, 0f);
            QueueRing(0.18f, position, second, 0.3f, jackpot ? 7.0f : 5.2f, 0.65f, true);
            SparkleBurst(position + (Vector3.up * 0.4f), main, jackpot ? 40 : 26, jackpot ? 4.6f : 3.8f);
            QueueSparkles(0.2f, position + Vector3.up, second, jackpot ? 24 : 16, 3.8f);
            QueueSparkles(0.42f, position + (Vector3.up * 1.4f), main, jackpot ? 20 : 12, 3.2f);
            Flash(main, jackpot ? 0.2f : 0.14f, 0.3f);
            if (!jackpot) return;
            for (var i = 0; i < 3; i++)
            {
                var offset = new Vector3((NextFloat() - 0.5f) * 2.8f, 1.4f + (NextFloat() * 1.8f), (NextFloat() - 0.5f) * 2.2f);
                QueueFirework(0.28f + (i * 0.16f), position + offset, FireworkColor(i + 1), 2.2f + (NextFloat() * 0.8f));
            }
        }

        public void RivalPrompt(Vector3 position, bool wreck)
        {
            if (!initialized) return;
            var color = wreck ? VfxPools.Red : VfxPools.Cyan;
            var glow = wreck ? new Color(1f, 0.62f, 0.25f, 1f) : VfxPools.Gold;
            if (AccessibilitySettings.ReducedMotion)
            {
                SpawnRing(position + (Vector3.up * 0.12f), color, 2.0f, 2.0f, 1.4f, true, false, 0f);
                return;
            }

            QueueHighlightRing(0f, position + (Vector3.up * 0.12f), color, 1.5f, 2.2f, 2.2f);
            QueueHighlightRing(0.14f, position + (Vector3.up * 0.12f), glow, 1.1f, 1.8f, 2.0f);
            SpawnBeam(position, color, 0.9f, 6.0f, 0.65f);
            SpawnBeam(position + (Vector3.up * 0.05f), glow, 0.55f, 4.6f, 0.5f);
            SparkleBurst(position + (Vector3.up * 0.7f), color, 14, 3.0f);
            QueueSparkles(0.2f, position + Vector3.up, glow, 10, 2.4f);
            Flash(color, 0.1f, 0.24f);
        }

        public void CardReveal(Vector3 position, float duration)
        {
            if (!initialized) return;
            cardAuraActive = true;
            cardAuraTimer = duration > 0f ? duration : 1.1f;
            cardAuraSparkle = 0f;
            cardAuraPosition = position;
            if (AccessibilitySettings.ReducedMotion) return;
            SpawnRing(position, VfxPools.Gold, 0.5f, 2.8f, 0.55f, false, false, 0f);
            SpawnRing(position, VfxPools.WarmGold, 0.2f, 1.9f, 0.45f, false, false, 0f);
            SparkleBurst(position, VfxPools.WarmGold, 16, 2.6f);
            QueueSparkles(0.2f, position, VfxPools.Gold, 10, 2.2f);
            QueueSparkles(0.42f, position, VfxPools.WarmGold, 8, 2.0f);
        }

        public void ShieldPulse(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            var color = VfxPools.Cyan;
            SpawnRing(position + (Vector3.up * 0.1f), color, 0.8f, 3.0f, 0.55f, true, false, 0f);
            QueueRing(0.1f, position + (Vector3.up * 0.1f), VfxPools.White, 0.5f, 2.3f, 0.5f, true);
            SpawnRing(position + Vector3.up, color, 0.7f, 2.4f, 0.45f, false, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.9f), color, 14, 2.4f);
            QueueSparkles(0.16f, position + (Vector3.up * 1.2f), VfxPools.White, 8, 1.8f);
            Flash(color, 0.07f, 0.2f);
        }

        public void UpgradeBurst(Vector3 position, bool grand)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            var dustColor = new Color(0.84f, 0.78f, 0.66f, 0.58f);
            SpawnDust(position + (Vector3.up * 0.18f), dustColor, grand ? 12 : 6, grand ? 1.6f : 1.1f);
            SpawnRing(position + (Vector3.up * 0.14f), grand ? VfxPools.Gold : VfxPools.WarmGold, 0.6f, grand ? 4.6f : 2.6f, grand ? 0.65f : 0.5f, true, false, 0f);
            SparkleBurst(position + (Vector3.up * 0.6f), grand ? VfxPools.Gold : VfxPools.WarmGold, grand ? 26 : 12, grand ? 4.2f : 2.8f);
            if (!grand) return;
            QueueRing(0.12f, position + (Vector3.up * 0.14f), VfxPools.White, 0.4f, 5.4f, 0.6f, true);
            QueueSparkles(0.18f, position + (Vector3.up * 0.8f), VfxPools.Gold, 14, 3.4f);
            Flash(VfxPools.Gold, 0.14f, 0.25f);
        }

        public void Fireworks(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            Flash(VfxPools.White, 0.12f, 0.28f);
            for (var i = 0; i < 6; i++)
            {
                var offset = new Vector3((NextFloat() - 0.5f) * 4.2f, 1.8f + (NextFloat() * 2.6f), (NextFloat() - 0.5f) * 3.2f);
                QueueFirework(i * 0.18f, position + offset, FireworkColor(i), 2.4f + (NextFloat() * 1.2f));
            }
        }

        public void CoinSpawn(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnSparkle(position, VfxPools.Gold, 1.6f, 0.2f, 0.45f);
            SpawnSparkle(position, VfxPools.WarmGold, 1.3f, 0.16f, 0.4f);
        }

        public void CoinTrail(Vector3 position)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            SpawnSparkle(position, VfxPools.WarmGold, 0.25f, 0.12f, 0.35f);
        }

        // ride: stay at this place on the screen while the camera turns to its next shot.
        public FloatingRewardText FloatingText(string text, Vector3 position, Color color, float scale, bool ride = true)
        {
            if (!initialized || font == null || string.IsNullOrEmpty(text)) return null;
            EnsureCamera();
            if (cam != null)
            {
                // Keep the middle of a word away from the screen edges, the wider the word the further, or letters are cut off.
                var margin = Mathf.Clamp(0.027f * text.Length * scale, 0.06f, 0.42f);
                var view = cam.WorldToViewportPoint(position);
                if (view.z > 0f) position = cam.ViewportToWorldPoint(new Vector3(Mathf.Clamp(view.x, margin, 1f - margin), view.y, view.z));
            }

            var index = textCursor;
            textCursor++;
            if (textCursor >= TextPoolSize) textCursor = 0;
            var floating = texts[index];
            if (floating != null) floating.Show(text, position, color, scale, FloatingRewardText.Lifetime, ride && cam != null ? cam.transform : null);
            return floating;
        }

        public void SparkleBurst(Vector3 position, Color color, int count, float speed)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            for (var n = 0; n < count; n++)
            {
                var offset = new Vector3((NextFloat() - 0.5f) * 0.3f, (NextFloat() - 0.5f) * 0.25f, (NextFloat() - 0.5f) * 0.3f);
                SpawnSparkle(position + offset, color, speed * (0.5f + (NextFloat() * 0.8f)), 0.2f, 0f);
            }
        }

        public void Flash(Color color, float alpha, float duration)
        {
            if (!initialized || AccessibilitySettings.ReducedMotion) return;
            if (cam == null)
            {
                cam = Camera.main;
                if (cam != null) AttachFlash();
            }

            if (flashQuad == null || flashQuad.gameObject == null) return;
            flashColor = color;
            flashAlpha = Mathf.Clamp01(alpha);
            flashLife = Mathf.Max(0.02f, duration);
            flashTimer = flashLife;
            if (!flashQuad.gameObject.activeSelf) flashQuad.gameObject.SetActive(true);
            var c = flashColor;
            c.a = flashAlpha;
            VfxPools.Tint(flashQuad, c);
        }

        private void EnsureCamera()
        {
            if (cam != null) return;
            cam = Camera.main;
            if (cam != null) AttachFlash();
        }

        private void AttachFlash()
        {
            if (cam == null) return;
            if (flashQuad != null && (flashQuad.transform == null || flashQuad.gameObject == null))
            {
                flashQuad = null;
            }

            if (flashQuad == null)
            {
                flashQuad = VfxPools.CreateQuad("VfxFlash", cam.transform, VfxPools.FlashMaterial);
                if (flashQuad == null) return;
            }
            else
            {
                flashQuad.transform.SetParent(cam.transform, false);
            }

            flashQuad.transform.localPosition = new Vector3(0f, 0f, 0.32f);
            flashQuad.transform.localRotation = Quaternion.identity;
            flashQuad.transform.localScale = new Vector3(6f, 8f, 1f);
            flashQuad.gameObject.SetActive(false);
        }

        private void SpawnDust(Vector3 position, Color color, int count, float force)
        {
            for (var n = 0; n < count; n++)
            {
                var i = NextIndex(ref dustCursor, DustPoolSize);
                if (!dust[i].active) dustActive++;
                var angle = NextFloat() * TwoPi;
                var speed = (0.25f + (NextFloat() * 0.55f)) * force;
                var p = new DustParticle
                {
                    active = true,
                    position = position + new Vector3((NextFloat() - 0.5f) * 0.34f, 0.06f + (NextFloat() * 0.08f), (NextFloat() - 0.5f) * 0.34f),
                    velocity = new Vector3(Mathf.Cos(angle) * speed, 0.22f + (NextFloat() * 0.32f * force), Mathf.Sin(angle) * speed),
                    age = 0f,
                    life = 0.42f + (NextFloat() * 0.16f),
                    sizeStart = 0.16f + (NextFloat() * 0.08f),
                    sizeEnd = 0.48f + (NextFloat() * 0.22f),
                    color = color,
                };
                dust[i] = p;
                var quad = dustQuads[i];
                if (quad == null || quad.gameObject == null || quad.transform == null) continue;
                quad.transform.position = p.position;
                quad.transform.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
                quad.transform.localScale = new Vector3(p.sizeStart, p.sizeStart, 1f);
                VfxPools.Tint(quad, color);
                if (!quad.gameObject.activeSelf) quad.gameObject.SetActive(true);
            }
        }

        private void SpawnSparkle(Vector3 position, Color color, float speed, float size, float life)
        {
            var i = NextIndex(ref sparkleCursor, SparklePoolSize);
            if (!sparkles[i].active) sparkleActive++;
            var angle = NextFloat() * TwoPi;
            var y = (NextFloat() - 0.35f) * 0.9f;
            var dir = new Vector3(Mathf.Cos(angle), y, Mathf.Sin(angle));
            var length = dir.magnitude;
            if (length > 0.001f) dir /= length;
            var tint = color;
            if (NextFloat() < 0.35f) tint = Color.Lerp(color, Color.white, 0.35f + (NextFloat() * 0.35f));
            tint.a = color.a;
            var p = new SparkleParticle
            {
                active = true,
                position = position,
                velocity = dir * speed,
                age = 0f,
                life = life > 0f ? life : 0.45f + (NextFloat() * 0.4f),
                size = size * (0.7f + (NextFloat() * 0.7f)),
                drag = 1.3f,
                gravity = 5.5f,
                angle = NextFloat() * 360f,
                spin = (NextFloat() - 0.5f) * 420f,
                color = tint,
            };
            sparkles[i] = p;
            var quad = sparkleQuads[i];
            if (quad == null || quad.gameObject == null || quad.transform == null) return;
            quad.renderer.sharedMaterial = size >= 0.7f ? VfxPools.StarMaterial : VfxPools.SparkMaterial;
            quad.transform.position = p.position;
            quad.transform.rotation = (cam != null ? cam.transform.rotation : Quaternion.identity) * Quaternion.Euler(0f, 0f, p.angle);
            quad.transform.localScale = new Vector3(p.size, p.size, 1f);
            VfxPools.Tint(quad, p.color);
            if (!quad.gameObject.activeSelf) quad.gameObject.SetActive(true);
        }

        private void SpawnRing(Vector3 position, Color color, float startSize, float endSize, float life, bool horizontal, bool pulse, float pulseAmp)
        {
            var i = NextIndex(ref ringCursor, RingPoolSize);
            if (!rings[i].active) ringActive++;
            var p = new RingParticle
            {
                active = true,
                position = position,
                age = 0f,
                life = Mathf.Max(0.05f, life),
                startSize = startSize,
                endSize = endSize,
                pulseAmp = pulseAmp,
                pulsePhase = NextFloat() * TwoPi,
                horizontal = horizontal,
                pulse = pulse,
                color = color,
            };
            rings[i] = p;
            var quad = ringQuads[i];
            if (quad == null || quad.gameObject == null || quad.transform == null) return;
            quad.transform.position = position;
            quad.transform.rotation = horizontal ? Quaternion.Euler(90f, 0f, 0f) : (cam != null ? cam.transform.rotation : Quaternion.identity);
            quad.transform.localScale = new Vector3(startSize, startSize, 1f);
            var c = color;
            c.a = 0f;
            VfxPools.Tint(quad, c);
            if (!quad.gameObject.activeSelf) quad.gameObject.SetActive(true);
        }

        private void SpawnBeam(Vector3 position, Color color, float width, float height, float life)
        {
            var i = NextIndex(ref beamCursor, BeamPoolSize);
            if (!beams[i].active) beamActive++;
            var p = new BeamParticle
            {
                active = true,
                position = position,
                age = 0f,
                life = Mathf.Max(0.05f, life),
                width = width,
                height = height,
                color = color,
            };
            beams[i] = p;
            var quad = beamQuads[i];
            if (quad == null || quad.gameObject == null || quad.transform == null) return;
            quad.transform.position = position + (Vector3.up * (height * 0.5f));
            quad.transform.rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
            quad.transform.localScale = new Vector3(width, height, 1f);
            var c = color;
            c.a = 0f;
            VfxPools.Tint(quad, c);
            if (!quad.gameObject.activeSelf) quad.gameObject.SetActive(true);
        }

        private static int NextIndex(ref int cursor, int size)
        {
            var index = cursor;
            cursor++;
            if (cursor >= size) cursor = 0;
            return index;
        }

        private float NextFloat()
        {
            unchecked
            {
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;
            }

            return (rng & 0xFFFFFFu) / 16777216f;
        }

        private void TickDust(float delta)
        {
            if (dustActive <= 0) return;
            var camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (var i = 0; i < DustPoolSize; i++)
            {
                if (!dust[i].active) continue;
                var p = dust[i];
                p.age += delta;
                if (p.age >= p.life)
                {
                    p.active = false;
                    dust[i] = p;
                    dustActive--;
                    if (dustQuads[i] != null && dustQuads[i].gameObject != null && dustQuads[i].gameObject.activeSelf) dustQuads[i].gameObject.SetActive(false);
                    continue;
                }

                var t = p.age / p.life;
                var damp = Mathf.Max(0f, 1f - (3.4f * delta));
                p.velocity *= damp;
                p.velocity.y += 0.5f * delta;
                p.position += p.velocity * delta;
                dust[i] = p;
                var ease = 1f - (1f - t) * (1f - t);
                var scale = Mathf.Lerp(p.sizeStart, p.sizeEnd, ease);
                var alpha = p.color.a * (1f - t) * (1f - (t * 0.25f));
                var quad = dustQuads[i];
                if (quad == null || quad.gameObject == null || quad.transform == null) continue;
                quad.transform.position = p.position;
                quad.transform.rotation = camRot;
                quad.transform.localScale = new Vector3(scale, scale, 1f);
                VfxPools.Tint(quad, new Color(p.color.r, p.color.g, p.color.b, alpha));
            }
        }

        private void TickSparkles(float delta)
        {
            if (sparkleActive <= 0) return;
            var camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (var i = 0; i < SparklePoolSize; i++)
            {
                if (!sparkles[i].active) continue;
                var p = sparkles[i];
                p.age += delta;
                if (p.age >= p.life)
                {
                    p.active = false;
                    sparkles[i] = p;
                    sparkleActive--;
                    if (sparkleQuads[i] != null && sparkleQuads[i].gameObject != null && sparkleQuads[i].gameObject.activeSelf) sparkleQuads[i].gameObject.SetActive(false);
                    continue;
                }

                var t = p.age / p.life;
                p.velocity.y -= p.gravity * delta;
                p.velocity *= Mathf.Max(0f, 1f - (p.drag * delta));
                p.position += p.velocity * delta;
                p.angle += p.spin * delta;
                sparkles[i] = p;
                var size = p.size * (1f - (t * 0.5f));
                var alpha = p.color.a * (t < 0.12f ? t / 0.12f : 1f - ((t - 0.12f) / 0.88f));
                var quad = sparkleQuads[i];
                if (quad == null || quad.gameObject == null || quad.transform == null) continue;
                quad.transform.position = p.position;
                quad.transform.rotation = camRot * Quaternion.Euler(0f, 0f, p.angle);
                quad.transform.localScale = new Vector3(size, size, 1f);
                VfxPools.Tint(quad, new Color(p.color.r, p.color.g, p.color.b, alpha));
            }
        }

        private void TickRings(float delta)
        {
            if (ringActive <= 0) return;
            var camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (var i = 0; i < RingPoolSize; i++)
            {
                if (!rings[i].active) continue;
                var p = rings[i];
                p.age += delta;
                if (p.age >= p.life)
                {
                    p.active = false;
                    rings[i] = p;
                    ringActive--;
                    if (ringQuads[i] != null && ringQuads[i].gameObject != null && ringQuads[i].gameObject.activeSelf) ringQuads[i].gameObject.SetActive(false);
                    continue;
                }

                var t = p.age / p.life;
                float scale;
                float alpha;
                if (p.pulse)
                {
                    var env = Mathf.Min(1f, Mathf.Min(t * 8f, (1f - t) * 4f));
                    var wave = AccessibilitySettings.ReducedMotion ? 0f : Mathf.Sin((p.age * 9.5f) + p.pulsePhase);
                    scale = Mathf.Lerp(p.startSize, p.endSize, t) * (1f + (wave * p.pulseAmp));
                    alpha = p.color.a * env;
                }
                else
                {
                    var ease = 1f - (1f - t) * (1f - t);
                    scale = Mathf.Lerp(p.startSize, p.endSize, ease);
                    alpha = p.color.a * (1f - t) * (1f - (t * 0.2f));
                }

                rings[i] = p;
                var quad = ringQuads[i];
                if (quad == null || quad.gameObject == null || quad.transform == null) continue;
                quad.transform.position = p.position;
                quad.transform.rotation = p.horizontal ? Quaternion.Euler(90f, 0f, 0f) : camRot;
                quad.transform.localScale = new Vector3(scale, scale, 1f);
                VfxPools.Tint(quad, new Color(p.color.r, p.color.g, p.color.b, alpha));
            }
        }

        private void TickBeams(float delta)
        {
            if (beamActive <= 0) return;
            var camRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            for (var i = 0; i < BeamPoolSize; i++)
            {
                if (!beams[i].active) continue;
                var p = beams[i];
                p.age += delta;
                if (p.age >= p.life)
                {
                    p.active = false;
                    beams[i] = p;
                    beamActive--;
                    if (beamQuads[i] != null && beamQuads[i].gameObject != null && beamQuads[i].gameObject.activeSelf) beamQuads[i].gameObject.SetActive(false);
                    continue;
                }

                var t = p.age / p.life;
                var alpha = p.color.a * (t < 0.12f ? t / 0.12f : 1f - ((t - 0.12f) / 0.88f));
                var grow = 1f - (1f - t) * (1f - t);
                var height = p.height * (0.65f + (0.35f * grow));
                var width = p.width * (1f + (0.25f * Mathf.Sin(t * Mathf.PI)) - (0.35f * t));
                beams[i] = p;
                var quad = beamQuads[i];
                if (quad == null || quad.gameObject == null || quad.transform == null) continue;
                quad.transform.position = p.position + (Vector3.up * (height * 0.5f));
                quad.transform.rotation = camRot;
                quad.transform.localScale = new Vector3(width, height, 1f);
                VfxPools.Tint(quad, new Color(p.color.r, p.color.g, p.color.b, alpha));
            }
        }

        private void TickFlash(float delta)
        {
            if (flashTimer <= 0f || flashQuad == null || flashQuad.gameObject == null) return;
            flashTimer -= delta;
            if (flashTimer <= 0f)
            {
                flashTimer = 0f;
                if (flashQuad.gameObject.activeSelf) flashQuad.gameObject.SetActive(false);
                return;
            }

            var k = flashLife > 0f ? Mathf.Clamp01(flashTimer / flashLife) : 0f;
            var c = flashColor;
            c.a = flashAlpha * k * k;
            VfxPools.Tint(flashQuad, c);
        }

        private void TickCardAura(float delta)
        {
            if (!cardAuraActive) return;
            cardAuraTimer -= delta;
            if (cardAuraTimer <= 0f)
            {
                cardAuraActive = false;
                return;
            }

            if (AccessibilitySettings.ReducedMotion) return;
            if (world != null && world.cardVisual != null && world.cardVisual.activeInHierarchy)
            {
                cardAuraPosition = world.cardVisual.transform.position;
            }

            cardAuraSparkle -= delta;
            if (cardAuraSparkle > 0f) return;
            cardAuraSparkle = 0.09f;
            var offset = new Vector3((NextFloat() - 0.5f) * 1.6f, (NextFloat() - 0.5f) * 0.9f, (NextFloat() - 0.5f) * 1.0f);
            SpawnSparkle(cardAuraPosition + offset, NextFloat() < 0.5f ? VfxPools.Gold : VfxPools.WarmGold, 0.5f + (NextFloat() * 0.7f), 0.13f, 0.5f);
        }

        private void TickTexts(float delta)
        {
            var camTransform = cam != null ? cam.transform : null;
            for (var i = 0; i < TextPoolSize; i++)
            {
                var floating = texts[i];
                if (floating != null && floating.Active) floating.Tick(delta, camTransform);
            }
        }

        private void TickPending(float delta)
        {
            if (pendingCount <= 0) return;
            for (var i = pendingCount - 1; i >= 0; i--)
            {
                var item = pending[i];
                item.delay -= delta;
                if (item.delay > 0f)
                {
                    pending[i] = item;
                    continue;
                }

                pending[i] = pending[pendingCount - 1];
                pendingCount--;
                FirePending(ref item);
            }
        }

        private void FirePending(ref PendingBurst item)
        {
            switch (item.kind)
            {
                case 0:
                    SparkleBurst(item.position, item.color, Mathf.RoundToInt(item.a), item.b);
                    break;
                case 1:
                    SpawnRing(item.position, item.color, item.a, item.b, item.c, item.flag, false, 0f);
                    break;
                case 2:
                    FireworkShell(item.position, item.color, item.a);
                    break;
                case 4:
                    SpawnRing(item.position, item.color, item.a, item.b, item.c, true, true, 0.08f);
                    break;
            }
        }

        private void FireworkShell(Vector3 position, Color color, float size)
        {
            SparkleBurst(position, color, 18, size * 2.6f);
            SpawnRing(position, color, 0.3f, size, 0.55f, false, false, 0f);
            SpawnSparkle(position, color, size * 0.5f, 0.28f, 0.8f);
        }

        private void QueueSparkles(float delay, Vector3 position, Color color, int count, float speed)
        {
            if (pendingCount >= PendingCapacity) return;
            pending[pendingCount] = new PendingBurst
            {
                delay = delay,
                kind = 0,
                position = position,
                color = color,
                a = count,
                b = speed,
            };
            pendingCount++;
        }

        private void QueueRing(float delay, Vector3 position, Color color, float startSize, float endSize, float life, bool horizontal)
        {
            if (pendingCount >= PendingCapacity) return;
            pending[pendingCount] = new PendingBurst
            {
                delay = delay,
                kind = 1,
                flag = horizontal,
                position = position,
                color = color,
                a = startSize,
                b = endSize,
                c = life,
            };
            pendingCount++;
        }

        private void QueueHighlightRing(float delay, Vector3 position, Color color, float startSize, float endSize, float life)
        {
            if (pendingCount >= PendingCapacity) return;
            pending[pendingCount] = new PendingBurst
            {
                delay = delay,
                kind = 4,
                position = position,
                color = color,
                a = startSize,
                b = endSize,
                c = life,
            };
            pendingCount++;
        }

        private void QueueFirework(float delay, Vector3 position, Color color, float size)
        {
            if (pendingCount >= PendingCapacity) return;
            pending[pendingCount] = new PendingBurst
            {
                delay = delay,
                kind = 2,
                position = position,
                color = color,
                a = size,
            };
            pendingCount++;
        }

        private static Color FireworkColor(int index)
        {
            switch (index % 6)
            {
                case 0: return VfxPools.Gold;
                case 1: return VfxPools.Cyan;
                case 2: return VfxPools.Pink;
                case 3: return VfxPools.Green;
                case 4: return VfxPools.WarmGold;
                default: return VfxPools.White;
            }
        }
    }
}
