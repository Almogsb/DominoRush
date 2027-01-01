using System;
using System.Collections;
using System.Globalization;
using DominoRush.Core.Accessibility;
using DominoRush.Core.Audio;
using DominoRush.Core.UI;
using DominoRush.Features.Tumble;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    public sealed class TumblePresentationDirector : MonoBehaviour
    {
        public const float SkipAfterSeconds = 0.55f;

        private const float StandDelay = 1.5f; // time to look at the signs that came up
        private const float RoccoSpinDuration = 0.65f;
        private const float RoccoSquashDuration = 0.34f;
        private const float RoccoAnticipateDuration = 0.28f;
        private const float RoccoPumpDuration = 0.55f;

        private GreyboxWorld world;
        private AudioDirector audioDirector;
        private CameraRig cameraRig;
        private GreyboxGame game;
        private VfxDirector vfx;
        private bool[] clackPlayed = new bool[0];
        private float chainStartTime = -1f;
        private float standTime = -1f; // when the fallen line starts to stand up again
        private Quaternion[] fallenRotations;
        private int chainStones;
        private string chainMaterial = "wood";
        private float cardLife;
        private float cardDuration = 1.1f;
        private Vector3 cardBaseScale;
        private Vector3 roccoBasePosition;
        private Vector3 roccoBaseScale = Vector3.one;
        private float roccoHop;
        private float roccoHopHeight = 0.35f;
        private float roccoSpin;
        private float roccoSpinDuration = RoccoSpinDuration;
        private float roccoSquash;
        private float roccoAnticipate;
        private float roccoPump;
        private float roccoPumpSide = 1f;
        private float coinTrailTimer;
        private int bannerTextSlot;
        private bool skipping;
        private Coroutine activeRoutine;
        private float elapsed;
        private bool skipRequested;

        private ElementCombo combo;
        private ElementCombo dealt; // stays after the combo is paid: late stones still need their sign

        // The combo while its beats are running, else null.
        public ElementCombo ActiveCombo => combo != null && !skipping && chainStartTime >= 0f && ChainTime < TumbleTimelineBuilder.ChainSeconds + 0.1f ? combo : null;
        public float ChainTime => Time.time - chainStartTime;

        // The very first line stops under the first big stone until the player taps: the beat is learned by doing it.
        public bool WaitingForTap { get; private set; }

        // The rules pay at once; the screen keeps the result secret until the stones show it.
        public bool PayoutPending { get; private set; }
        private float lessonWait;

        private FloatingRewardText gradeText;

        public void TapCombo()
        {
            var running = ActiveCombo;
            if (running != null && game.Session.TotalPushes == 1 && ChainTime < ElementCombo.BeatAt(0)) return; // nobody fails the lesson by being keen
            var beat = running != null ? running.Tap(ChainTime) : -1;
            if (beat < 0) return;
            var perfect = running.Grade(beat) == ComboGrade.Perfect;
            if (running.Grade(beat) == ComboGrade.Miss)
            {
                if (vfx == null) return;
                if (gradeText != null) gradeText.Hide();
                gradeText = vfx.FloatingText(ChainTime < ElementCombo.BeatAt(beat) ? "TOO EARLY" : "TOO LATE", AheadOfCamera(2.2f), VfxPools.White, 0.7f);
                return;
            }

            if (audioDirector != null)
            {
                audioDirector.PlayComboNote(beat, perfect);
                audioDirector.Haptic(perfect ? HapticStrength.Medium : HapticStrength.Light);
            }

            if (vfx == null) return;
            var stone = world.dominoes[((beat + 1) * ElementCombo.StonesPerElement) - 1].pivot.position;
            vfx.ElementHit(running.Element(beat), stone, perfect);
            if (gradeText != null) gradeText.Hide(); // one verdict at a time
            gradeText = vfx.FloatingText(perfect ? "PERFECT!" : "GOOD", AheadOfCamera(2.2f), perfect ? VfxPools.TextGold : VfxPools.White, perfect ? 1.05f : 0.85f);
            if (perfect && cameraRig != null) cameraRig.Shake(0.05f, 0.16f);
        }

        // Straight ahead of the camera: the middle of the view is the one place no button covers.
        private Vector3 AheadOfCamera(float up)
        {
            var eye = Camera.main != null ? Camera.main.transform : transform;
            return eye.position + (eye.forward * 9f) + (eye.up * up);
        }

        // One number for the whole push: what it paid, with the combo already inside.
        private int PayCombo(VfxDirector fx, TumbleResult result)
        {
            PayoutPending = false;
            if (game == null) return 0;
            if (combo != null) combo.Expire(float.MaxValue);
            var extra = combo != null ? game.Session.ClaimCombo(combo) : 0;
            var total = "+" + FormatCoins(result.rewards.coins + extra);
            if (fx == null) return extra;
            if (extra <= 0)
            {
                fx.FloatingText(total, AheadOfCamera(0.15f), VfxPools.TextGold, 1.3f);
                return extra;
            }

            int lastBeat;
            var run = combo.LongestRun(out lastBeat);
            var plain = run < 2 && !combo.IsHarmony;
            var name = combo.IsHarmony ? "HARMONY!" : combo.IsStorm && run == 4 ? UiContent.StormName(combo.Element(0)) + "!" : run == 4 ? "FOUR IN A ROW!" : run == 3 ? "TRIPLE!" : run == 2 ? "PAIR!" : "COMBO";
            var times = (1f + (combo.Percent() / 100f)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var gift = game.Session.ComboCards > 0 ? "  +" + game.Session.ComboCards + " card" : game.Session.ComboShields > 0 ? "  +" + game.Session.ComboShields + " shield" : string.Empty;
            fx.FloatingText(name + "  x" + times + gift, AheadOfCamera(-0.75f), VfxPools.White, 0.8f);
            fx.FloatingText(total, AheadOfCamera(0.15f), VfxPools.TextGold, plain ? 1.3f : 1.6f);
            if (plain) return extra;
            if (gradeText != null) gradeText.Hide(); // the signs need its place
            fx.Celebrate(combo, run, lastBeat);
            if (audioDirector != null) audioDirector.PlayRedeem(run > 2 || combo.IsHarmony);
            return extra;
        }

        public bool CanSkip => activeRoutine != null && elapsed >= SkipAfterSeconds;
        public float Elapsed => elapsed;

        public void Configure(GreyboxWorld greyboxWorld, AudioDirector audio, CameraRig rig, GreyboxGame owner)
        {
            world = greyboxWorld;
            audioDirector = audio;
            cameraRig = rig;
            game = owner;
            if (world != null && world.cardVisual != null) cardBaseScale = world.cardVisual.transform.localScale;
            if (world != null && world.rocco != null)
            {
                roccoBasePosition = world.rocco.localPosition;
                roccoBaseScale = world.rocco.localScale;
            }

            Time.maximumDeltaTime = 0.05f; // a stall slows the falling line instead of skipping past a beat
            if (vfx == null) vfx = GetComponent<VfxDirector>();
            if (vfx == null) vfx = gameObject.AddComponent<VfxDirector>();
            vfx.Initialize(world, rig, owner);
            ResetRoccoAnimation();
        }

        public void Play(TumbleResult result, Action<TumbleResult> onComplete)
        {
            if (activeRoutine != null) StopCoroutine(activeRoutine);
            EndHitStop();
            ResetDominoes();
            elapsed = 0f;
            lessonWait = 0f;
            skipRequested = false;
            skipping = false;
            bannerTextSlot = 0;
            coinTrailTimer = 0f;
            PayoutPending = true;
            activeRoutine = StartCoroutine(PlayRoutine(result, onComplete));
        }

        public void Skip()
        {
            if (CanSkip) skipRequested = true;
        }

        private IEnumerator PlayRoutine(TumbleResult result, Action<TumbleResult> onComplete)
        {
            var events = result.timeline ?? new TumbleTimelineEvent[0];
            var index = 0;
            var finished = false;
            var lastT = events.Length > 0 ? events[events.Length - 1].t : 0f;
            while (!finished)
            {
                if (!skipRequested && AccessibilitySettings.AutoFast && chainStartTime >= 0f && ChainTime > TumbleTimelineBuilder.ChainSeconds) skipRequested = true;
                if (skipRequested) skipping = true;
                if (!WaitingForTap || skipRequested) elapsed += Time.deltaTime;
                while (index < events.Length && elapsed >= events[index].t)
                {
                    var ev = events[index];
                    index++;
                    HandleEvent(ev, result);
                    if (skipRequested) break;
                }

                if (skipRequested)
                {
                    skipping = true;
                    while (index < events.Length)
                    {
                        HandleEvent(events[index], result);
                        index++;
                    }

                    finished = true;
                }
                else if (index >= events.Length && events.Length > 0 && elapsed >= lastT + 0.25f)
                {
                    finished = true;
                }

                if (!finished) yield return null;
            }

            chainStartTime = -1f;
            if (chainStones > 0)
            {
                standTime = Time.time + StandDelay;
                fallenRotations = world.dominoes.ConvertAll(stone => stone.pivot.rotation).ToArray();
            }

            EndHitStop();
            if (cameraRig != null) cameraRig.SetFollow(0f);
            if (cardLife > 0f) cardLife = 0f;
            if (world != null && world.cardVisual != null) world.cardVisual.SetActive(false);
            ClearRivalHighlights();
            if (skipping && vfx != null) vfx.ClearAll();
            skipping = false;
            activeRoutine = null;
            PayoutPending = false;
            if (onComplete != null) onComplete(result);
        }

        private void HandleEvent(TumbleTimelineEvent ev, TumbleResult result)
        {
            var fx = skipping ? null : vfx;
            switch (ev.kind)
            {
                case "lineup":
                    if (cameraRig != null) cameraRig.SetShot(CameraShot.PushIn);
                    if (!AccessibilitySettings.ReducedMotion) roccoAnticipate = RoccoAnticipateDuration;
                    break;
                case "charge":
                    if (audioDirector != null) audioDirector.PlayCard();
                    if (!AccessibilitySettings.ReducedMotion)
                    {
                        roccoAnticipate = RoccoAnticipateDuration;
                        if (fx != null) fx.ChargeSparkles(RoccoPosition() + (Vector3.up * 1.2f));
                    }
                    break;
                case "chain":
                    chainStartTime = Time.time;
                    combo = game != null ? game.Session.DealCombo() : null;
                    dealt = combo;
                    if (combo != null && combo.IsStorm)
                    {
                        if (game != null) game.SetBanner(UiContent.StormName(combo.Element(0)) + "! Catch all four!");
                        if (fx != null) fx.ElementStorm(combo.Element(0));
                        if (audioDirector != null && !skipping) audioDirector.PlayRedeem(true);
                    }

                    chainStones = Mathf.Min(ev.stones, world != null && world.dominoes != null ? world.dominoes.Count : 0);
                    chainMaterial = ev.material ?? "wood";
                    clackPlayed = new bool[chainStones];
                    roccoHop = 0.35f;
                    roccoHopHeight = 0.35f;
                    roccoAnticipate = 0f;
                    if (!AccessibilitySettings.ReducedMotion) roccoSquash = RoccoSquashDuration;
                    if (fx != null)
                    {
                        var start = world != null && world.rocco != null ? world.rocco.position + (Vector3.up * 0.06f) : FocusPosition();
                        fx.ChainStart(start, chainMaterial == "gold");
                    }
                    break;
                case "charged_chain":
                    if (game != null) game.SetBanner("CHARGED PUSH! Golden chain incoming...");
                    if (cameraRig != null) cameraRig.SetShot(CameraShot.BigMoment);
                    if (fx != null) fx.ChargedChain(FocusPosition());
                    break;
                case "outcome_banner":
                    if (fx != null) HandleOutcomeVfx(fx, result);
                    var extra = PayCombo(fx, result);
                    if (game != null) game.SetBanner((result.charged ? "CHARGED! " : string.Empty) + BannerFor(result, extra)); // one number, the same as over the stones
                    combo = null;
                    break;
                case "big_moment":
                    if (!AccessibilitySettings.ReducedMotion)
                    {
                        elapsed -= 0.08f;
                        if (cameraRig != null) cameraRig.Shake(result.outcome == TumbleOutcomes.Jackpot ? 0.26f : 0.2f, 0.36f);
                        TriggerRoccoBigMoment(result);
                        if (!skipping)
                        {
                            EndHitStop();
                            var jackpot = result.outcome == TumbleOutcomes.Jackpot;
                            hitStopRoutine = StartCoroutine(HitStop(jackpot ? 0.09f : 0.06f, jackpot ? 0.3f : 0.55f, jackpot ? 0.55f : 0.3f));
                        }
                    }

                    if (audioDirector != null) audioDirector.Haptic(result.outcome == TumbleOutcomes.Jackpot ? HapticStrength.Heavy : HapticStrength.Medium);

                    if (cameraRig != null) cameraRig.SetShot(CameraShot.BigMoment);
                    if (result.outcome == TumbleOutcomes.Jackpot && audioDirector != null) audioDirector.PlayJackpot();
                    else if (result.outcome == TumbleOutcomes.Raid && audioDirector != null) audioDirector.PlayRaid();
                    else if (result.outcome == TumbleOutcomes.Wreck && audioDirector != null) audioDirector.PlayWreck();
                    else if (audioDirector != null) audioDirector.PlayCoin();
                    if (fx != null) HandleBigMomentVfx(fx, result);
                    if (fx != null && game != null)
                    {
                        game.PlayHudCelebration(result.outcome == TumbleOutcomes.Jackpot || result.outcome == TumbleOutcomes.CoinsLarge);
                    }
                    break;
                case "coins_fly":
                    if (audioDirector != null) audioDirector.PlayCoin();
                    var coinAmount = Mathf.Clamp(ev.amount, 1, 16);
                    SpawnCoins(coinAmount);
                    if (!skipping && game != null) game.PlayHudCoinStream(FocusPosition() + (Vector3.up * 0.6f), coinAmount);
                    break;
                case "card_flip":
                    if (audioDirector != null) audioDirector.PlayCard();
                    ShowCard();
                    if (fx != null) HandleCardVfx(fx, ev, result);
                    break;
                case "shield_glow":
                    if (audioDirector != null) audioDirector.PlayShield();
                    if (fx != null)
                    {
                        var position = RoccoPosition();
                        fx.ShieldPulse(position);
                        var overflow = result != null && result.rewards != null && result.rewards.shieldOverflow;
                        var text = overflow ? "SHIELDS FULL" : "SHIELD UP!";
                        fx.FloatingText(text, position + (Vector3.up * 2.35f), VfxPools.Cyan, 1f);
                    }
                    break;
                case "set_complete":
                    if (audioDirector != null) audioDirector.PlayJackpot();
                    if (audioDirector != null) audioDirector.PlayQuestComplete();
                    if (game != null) game.SetBanner("Album set complete! +" + ev.amount + " coins");
                    if (fx != null)
                    {
                        fx.OutcomeBanner(FocusPosition(), VfxPools.Green, false);
                        fx.FloatingText("+" + FormatCoins(ev.amount), NextTextPosition(), VfxPools.Green, 1.1f);
                    }
                    break;
                case "raid_prompt":
                    if (audioDirector != null) audioDirector.PlayRaid();
                    HighlightRival(result.rewards != null ? result.rewards.raidTargetId : null);
                    if (cameraRig != null) cameraRig.SetShot(CameraShot.Raid);
                    if (game != null) game.ShowPrompt("raid", result);
                    if (fx != null) fx.RivalPrompt(RivalPosition(result.rewards != null ? result.rewards.raidTargetId : null), false);
                    break;
                case "wreck_prompt":
                    if (audioDirector != null) audioDirector.PlayWreck();
                    HighlightRival(result.rewards != null ? result.rewards.wreckTargetId : null);
                    if (cameraRig != null) cameraRig.SetShot(CameraShot.Raid);
                    if (game != null) game.ShowPrompt("wreck", result);
                    if (fx != null) fx.RivalPrompt(RivalPosition(result.rewards != null ? result.rewards.wreckTargetId : null), true);
                    break;
                case "settled":
                    if (cameraRig != null) cameraRig.SetFollow(0f);
                    if (cameraRig != null) cameraRig.SetShot(CameraShot.Home);
                    break;
            }
        }

        private void HandleOutcomeVfx(VfxDirector fx, TumbleResult result)
        {
            var outcome = result != null ? result.outcome : null;
            var grand = outcome == TumbleOutcomes.CoinsLarge || outcome == TumbleOutcomes.Jackpot || outcome == TumbleOutcomes.Raid || outcome == TumbleOutcomes.Wreck;
            var color = VfxPools.OutcomeColor(outcome);
            fx.OutcomeBanner(FocusPosition(), color, grand);
            if (result == null || result.rewards == null) return;
            var rewards = result.rewards;
            switch (outcome)
            {
                case TumbleOutcomes.CoinsLarge:
                    fx.FloatingText("BIG STRIKE!", NextTextPosition(), VfxPools.TextGold, 1.25f);
                    break;
                case TumbleOutcomes.Raid:
                    fx.FloatingText("RAID TOKEN!", NextTextPosition(), VfxPools.Cyan, 1.2f);
                    break;
                case TumbleOutcomes.Wreck:
                    fx.FloatingText("WRECK TOKEN!", NextTextPosition(), VfxPools.Red, 1.2f);
                    break;
                case TumbleOutcomes.Jackpot:
                    fx.FloatingText("CHAIN BONANZA!", NextTextPosition(), VfxPools.TextGold, 1.1f);
                    break;
            }
        }

        private void HandleBigMomentVfx(VfxDirector fx, TumbleResult result)
        {
            var outcome = result != null ? result.outcome : null;
            var grand = outcome == TumbleOutcomes.Jackpot;
            var focus = FocusPosition();
            fx.ImpactBurst(focus, VfxPools.OutcomeColor(outcome), grand);
            if (outcome == TumbleOutcomes.Jackpot || outcome == TumbleOutcomes.Raid || outcome == TumbleOutcomes.Wreck)
            {
                fx.Celebrate(focus, outcome);
            }
            else if (result != null && result.charged)
            {
                fx.SparkleBurst(focus + (Vector3.up * 0.5f), VfxPools.Gold, 18, 3f);
            }
        }

        private void HandleCardVfx(VfxDirector fx, TumbleTimelineEvent ev, TumbleResult result)
        {
            var position = world != null && world.cardVisual != null ? world.cardVisual.transform.position : BannerAnchor();
            fx.CardReveal(position, cardDuration);
            var cards = ev.amount > 0 ? ev.amount : (result != null && result.rewards != null ? result.rewards.relicCards : 0);
            if (cards > 0) fx.FloatingText(CardText(cards), position + (Vector3.up * 1.1f), VfxPools.TextGold, 1.1f);
        }

        private void Update()
        {
            if (world == null) return;
            var delta = Time.deltaTime;
            WaitingForTap = combo != null && !skipping && lessonWait < 12f && game != null && game.Session.TotalPushes == 1 && chainStartTime >= 0f && ChainTime >= ElementCombo.BeatAt(0) && combo.Grade(0) == ComboGrade.Open;
            if (WaitingForTap)
            {
                chainStartTime = Time.time - ElementCombo.BeatAt(0);
                lessonWait += delta;
            }

            if (chainStartTime >= 0f && chainStones > 0)
            {
                UpdateDominoesAbsolute(Time.time - chainStartTime);
            }
            else if (standTime >= 0f) StandStones();

            if (cardLife > 0f && world.cardVisual != null)
            {
                cardLife -= delta;
                var progress = Mathf.Clamp01(1f - (cardLife / cardDuration));
                var pop = Mathf.Sin(progress * Mathf.PI);
                var scale = Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(progress * 3f)) * Mathf.Lerp(1f, 0.92f, Mathf.Clamp01((progress - 0.7f) / 0.3f));
                world.cardVisual.transform.localScale = cardBaseScale * Mathf.Max(0.05f, scale);
                world.cardVisual.transform.localRotation = Quaternion.Euler(70f, progress * 360f, 0f);
                world.cardVisual.transform.localPosition = new Vector3(0f, 2.2f + (pop * 0.35f), 2.5f);
                if (cardLife <= 0f) world.cardVisual.SetActive(false);
            }

            UpdateCoins(delta);
            UpdateRocco(delta);
            if (game != null) UpdateRivalVisuals();
        }

        private void UpdateRocco(float delta)
        {
            if (world == null || world.rocco == null) return;
            var reduced = AccessibilitySettings.ReducedMotion;
            var position = roccoBasePosition;
            var yaw = 0f;
            var pitch = 0f;
            var roll = 0f;
            var stretch = 0f;
            var active = false;

            if (roccoAnticipate > 0f)
            {
                active = true;
                roccoAnticipate = Mathf.Max(0f, roccoAnticipate - delta);
                var k = roccoAnticipate / RoccoAnticipateDuration;
                var crouch = Mathf.Sin(k * Mathf.PI);
                if (!reduced)
                {
                    stretch -= crouch * 0.12f;
                    position.y = roccoBasePosition.y - (crouch * 0.1f);
                }
            }

            if (roccoHop > 0f)
            {
                active = true;
                roccoHop = Mathf.Max(0f, roccoHop - delta);
                var k = roccoHop / 0.35f;
                var hop = Mathf.Sin(k * Mathf.PI);
                position.y = Mathf.Max(position.y, roccoBasePosition.y + (hop * roccoHopHeight));
                if (!reduced) yaw += hop * -12f;
            }

            if (roccoSquash > 0f)
            {
                active = true;
                roccoSquash = Mathf.Max(0f, roccoSquash - delta);
                var k = roccoSquash / RoccoSquashDuration;
                if (!reduced) stretch += Mathf.Sin(k * Mathf.PI) * 0.13f;
            }

            if (roccoSpin > 0f)
            {
                active = true;
                roccoSpin = Mathf.Max(0f, roccoSpin - delta);
                var k = 1f - Mathf.Clamp01(roccoSpin / Mathf.Max(0.01f, roccoSpinDuration));
                if (!reduced) yaw += Mathf.SmoothStep(0f, 360f, k);
            }

            if (roccoPump > 0f)
            {
                active = true;
                roccoPump = Mathf.Max(0f, roccoPump - delta);
                var k = 1f - Mathf.Clamp01(roccoPump / RoccoPumpDuration);
                if (!reduced)
                {
                    roll = Mathf.Sin(k * Mathf.PI * 2f) * 14f * roccoPumpSide;
                    pitch = -Mathf.Sin(k * Mathf.PI) * 10f;
                }
            }

            if (!active)
            {
                var bob = reduced ? 0f : Mathf.Sin(Time.time * 1.6f) * 0.03f;
                position.y = roccoBasePosition.y + bob;
            }

            world.rocco.localPosition = position;
            world.rocco.localRotation = Quaternion.Euler(pitch, yaw, roll);
            var sxz = 1f - (stretch * 0.55f);
            var sy = 1f + stretch;
            if (reduced)
            {
                sxz = 1f;
                sy = 1f;
            }

            world.rocco.localScale = new Vector3(roccoBaseScale.x * sxz, roccoBaseScale.y * sy, roccoBaseScale.z * sxz);
            if (world.playerShieldRing != null)
            {
                world.playerShieldRing.SetActive(game != null && game.Session != null && game.Session.Shields > 0);
            }
        }

        private void UpdateRivalVisuals()
        {
            if (game.Session == null || world.rivals == null) return;
            for (var i = 0; i < world.rivals.Count && i < game.Session.Raids.Rivals.Count; i++)
            {
                var view = world.rivals[i];
                if (view == null) continue;
                var rival = game.Session.Raids.Rivals[i];
                if (view.shownShield != rival.shield)
                {
                    view.shownShield = rival.shield;
                    if (view.shieldDisc != null) view.shieldDisc.SetActive(rival.shield > 0);
                }

                if (view.vaultStack != null)
                {
                    var height = Mathf.Clamp(0.12f + (rival.vault / 4000f), 0.12f, 0.9f);
                    view.vaultStack.localScale = new Vector3(0.7f, height, 0.7f);
                    view.vaultStack.localPosition = new Vector3(0f, 0.22f + height, 0.58f);
                }
            }
        }

        private void UpdateDominoesAbsolute(float chainElapsed)
        {
            if (world == null || chainStones <= 0 || world.dominoes == null) return;
            var reduced = AccessibilitySettings.ReducedMotion;
            var stepTime = reduced ? 0.04f : ElementCombo.StoneFall;
            if (combo != null) combo.Expire(chainElapsed);
            for (var i = 0; i < chainStones && i < world.dominoes.Count; i++)
            {
                var u = (chainElapsed - (i * ElementCombo.Stagger)) / stepTime;
                if (u <= 0f) continue;
                var local = reduced ? Mathf.Clamp01(u) : FallCurve(u);
                var stone = world.dominoes[i];
                if (stone == null || stone.pivot == null) continue;
                stone.pivot.rotation = Quaternion.Slerp(stone.restRotation, stone.toppleRotation, local);
                if (!clackPlayed[i])
                {
                    clackPlayed[i] = true;
                    var element = dealt != null ? dealt.Element(Mathf.Min(i / ElementCombo.StonesPerElement, ElementCombo.Beats - 1)) : 0;
                    world.ShowStone(i, element);
                    if (cameraRig != null && !skipping) { cameraRig.SetFollow(stone.pivot.position.z - world.dominoes[0].pivot.position.z); cameraRig.SetFollowStone(i); }
                    if (audioDirector != null) audioDirector.PlayClack(i, chainMaterial);
                    if (vfx != null && !skipping) vfx.ElementTrail(element, i, stone.pivot.position);
                    // The last element has just shown itself: when it can complete the set, the player should feel it.
                    if (i == (ElementCombo.Beats - 1) * ElementCombo.StonesPerElement && combo != null && !skipping && combo.OneMore)
                    {
                        if (gradeText != null) gradeText.Hide();
                        if (vfx != null) gradeText = vfx.FloatingText("ONE MORE!", AheadOfCamera(2.2f), VfxPools.TextGold, 1.1f);
                        if (audioDirector != null) audioDirector.Haptic(HapticStrength.Heavy);
                        if (cameraRig != null && !reduced) cameraRig.Shake(0.07f, 0.3f);
                    }
                }
            }
        }

        // The line rises from the far end towards the player and turns its blank side out, ready to hide the next four
        // elements. Starting a push earlier snaps it up at once (ResetDominoes).
        private void StandStones()
        {
            var last = world.dominoes.Count - 1;
            var elapsedStand = Time.time - standTime;
            for (var i = 0; i <= last; i++)
            {
                var u = AccessibilitySettings.ReducedMotion ? (elapsedStand >= 0f ? 1f : 0f) : Mathf.Clamp01((elapsedStand - ((last - i) * 0.018f)) / 0.3f);
                if (u <= 0f) continue;
                world.dominoes[i].pivot.rotation = Quaternion.Slerp(fallenRotations[i], world.dominoes[i].restRotation, Mathf.SmoothStep(0f, 1f, u));
                if (u >= 0.5f) world.ShowStone(i, -1);
                if (i == 0 && u >= 1f) standTime = -1f;
            }
        }

        // Gravity-style fall (slow start, fast hit), then a short damped rebound off the next stone.
        private static float FallCurve(float u)
        {
            if (u < 1f) return u * u;
            var after = u - 1f;
            return 1f - (0.1f * Mathf.Exp(-after * 2.2f) * Mathf.Abs(Mathf.Sin(after * 4.2f)));
        }

        // Freezes the frame on the big hit so it reads as an impact, then eases back to full speed.
        private IEnumerator HitStop(float freezeSeconds, float slowScale, float slowSeconds)
        {
            hitStopBase = Time.timeScale; // tests and fast modes run at other speeds: return to theirs, not to 1
            Time.timeScale = 0.02f;
            yield return new WaitForSecondsRealtime(freezeSeconds);
            var t = 0f;
            while (t < slowSeconds)
            {
                t += Time.unscaledDeltaTime;
                Time.timeScale = hitStopBase * Mathf.Lerp(slowScale, 1f, (t / slowSeconds) * (t / slowSeconds));
                yield return null;
            }

            Time.timeScale = hitStopBase;
            hitStopRoutine = null;
        }

        public void EndHitStop()
        {
            if (hitStopRoutine == null) return;
            StopCoroutine(hitStopRoutine);
            hitStopRoutine = null;
            Time.timeScale = hitStopBase;
        }

        private Coroutine hitStopRoutine;
        private float hitStopBase = 1f;

        public void ResetDominoes()
        {
            if (world != null)
            {
                if (world.dominoes != null)
                {
                    for (var i = 0; i < world.dominoes.Count; i++)
                    {
                        var stone = world.dominoes[i];
                        if (stone != null && stone.pivot != null) stone.pivot.rotation = stone.restRotation;
                        world.ShowStone(i, -1);
                    }
                }

                if (world.cardVisual != null) world.cardVisual.SetActive(false);
                if (world.playerShieldRing != null && game != null && game.Session != null)
                {
                    world.playerShieldRing.SetActive(game.Session.Shields > 0);
                }
            }

            chainStartTime = -1f;
            standTime = -1f;
            chainStones = 0;
            cardLife = 0f;
            if (vfx != null) vfx.ClearAll();
            ResetRoccoAnimation();
        }

        private void OnDisable()
        {
            EndHitStop();
            if (vfx != null) vfx.ClearAll();
            roccoHop = 0f;
            roccoSpin = 0f;
            roccoPump = 0f;
            roccoSquash = 0f;
            roccoAnticipate = 0f;
            if (world != null && world.rocco != null)
            {
                world.rocco.localRotation = Quaternion.identity;
                world.rocco.localScale = roccoBaseScale;
            }
        }

        private void ResetRoccoAnimation()
        {
            roccoHop = 0f;
            roccoHopHeight = 0.35f;
            roccoSpin = 0f;
            roccoPump = 0f;
            roccoSquash = 0f;
            roccoAnticipate = 0f;
            if (world != null && world.rocco != null)
            {
                world.rocco.localPosition = roccoBasePosition;
                world.rocco.localRotation = Quaternion.identity;
                world.rocco.localScale = roccoBaseScale;
            }
        }

        private void TriggerRoccoBigMoment(TumbleResult result)
        {
            var outcome = result != null ? result.outcome : null;
            if (game != null) game.CheerRocco(outcome == TumbleOutcomes.Jackpot ? 2.4f : result != null && result.bigMoment ? 1.7f : 1f);
            if (outcome == TumbleOutcomes.Jackpot)
            {
                roccoHop = 0.35f;
                roccoHopHeight = 0.7f;
                roccoSpinDuration = RoccoSpinDuration;
                roccoSpin = RoccoSpinDuration;
                roccoPump = 0f;
                roccoSquash = RoccoSquashDuration;
            }
            else if (outcome == TumbleOutcomes.CoinsLarge || outcome == TumbleOutcomes.Raid || outcome == TumbleOutcomes.Wreck)
            {
                roccoHop = 0.35f;
                roccoHopHeight = 0.52f;
                roccoPumpSide = -roccoPumpSide;
                roccoPump = RoccoPumpDuration;
                roccoSquash = RoccoSquashDuration;
            }
            else
            {
                roccoHop = 0.35f;
                roccoHopHeight = 0.35f;
            }
        }

        private void ShowCard()
        {
            if (world == null || world.cardVisual == null) return;
            world.cardVisual.SetActive(true);
            cardLife = cardDuration;
            world.cardVisual.transform.localScale = cardBaseScale * 0.2f;
        }

        private void SpawnCoins(int count, Vector3? from = null)
        {
            if (world == null || world.coins == null || world.coinVelocities == null || world.coinLife == null) return;
            var limit = Mathf.Min(world.coins.Count, Mathf.Min(world.coinVelocities.Count, world.coinLife.Count));
            var spawned = 0;
            for (var i = 0; i < limit && spawned < count; i++)
            {
                if (world.coinLife[i] > 0f) continue;
                var coin = world.coins[i];
                if (coin == null) continue;
                coin.gameObject.SetActive(true);
                coin.position = new Vector3(UnityEngine.Random.Range(-1.2f, 1.2f), 1.4f, 4f + UnityEngine.Random.Range(-1.5f, 2.5f));
                // First person: the fixed spawn box sits where the player stands, so a coin can fill the lens. Spawn ahead instead.
                var lens = CameraRig.FirstPerson ? Camera.main : null;
                if (from.HasValue) coin.position = from.Value + (UnityEngine.Random.insideUnitSphere * 0.4f);
                else if (lens != null) coin.position = lens.transform.position + (lens.transform.forward * 12f) + (lens.transform.right * UnityEngine.Random.Range(-2.6f, 2.6f)) + (Vector3.up * UnityEngine.Random.Range(-1.8f, -0.6f));
                world.coinVelocities[i] = new Vector3(UnityEngine.Random.Range(-1.6f, 1.6f), UnityEngine.Random.Range(3.2f, 5f), UnityEngine.Random.Range(-0.6f, 1.2f));
                world.coinLife[i] = 0.9f;
                if (vfx != null && !skipping) vfx.CoinSpawn(coin.position);
                spawned++;
            }
        }

        private void UpdateCoins(float delta)
        {
            if (world == null || world.coins == null || world.coinVelocities == null || world.coinLife == null) return;
            var limit = Mathf.Min(world.coins.Count, Mathf.Min(world.coinVelocities.Count, world.coinLife.Count));
            var trailCoin = -1;
            for (var i = 0; i < limit; i++)
            {
                if (world.coinLife[i] <= 0f) continue;
                if (trailCoin < 0) trailCoin = i;
                world.coinLife[i] -= delta;
                var coin = world.coins[i];
                if (coin == null) continue;
                var velocity = world.coinVelocities[i];
                if (velocity.y < 0f)
                {
                    velocity.y -= 6f * delta;
                    var target = new Vector3(0f, 3f, 2.6f);
                    var toTarget = target - coin.position;
                    var distance = toTarget.magnitude;
                    if (distance > 0.1f) velocity += (toTarget / distance) * (4.8f * delta);
                }
                else
                {
                    velocity.y -= 9.5f * delta;
                }

                world.coinVelocities[i] = velocity;
                coin.position += velocity * delta;
                coin.Rotate(0f, 360f * delta, 0f, Space.Self);
                var life = Mathf.Clamp01(world.coinLife[i] / 0.35f);
                coin.localScale = new Vector3(0.48f, 0.04f, 0.48f) * Mathf.Max(0.01f, life);
                if (world.coinLife[i] <= 0f)
                {
                    coin.gameObject.SetActive(false);
                }
            }

            if (trailCoin >= 0 && vfx != null && !skipping)
            {
                coinTrailTimer += delta;
                if (coinTrailTimer >= 0.055f)
                {
                    coinTrailTimer -= 0.055f;
                    var coin = world.coins[trailCoin];
                    if (coin != null) vfx.CoinTrail(coin.position);
                }
            }
        }

        private Vector3 BannerAnchor()
        {
            return new Vector3(0f, 3.05f, 2.6f);
        }

        private Vector3 NextTextPosition()
        {
            // One line under the other in the middle of the screen, below the combo's own line.
            var slot = bannerTextSlot;
            bannerTextSlot++;
            return AheadOfCamera(-1.65f - (slot % 3 * 1.05f));
        }

        private Vector3 RoccoPosition()
        {
            return world != null && world.rocco != null ? world.rocco.position : new Vector3(-2.6f, 0f, -0.8f);
        }

        private Vector3 FocusPosition()
        {
            if (world != null && world.dominoes != null && world.dominoes.Count > 0)
            {
                var count = world.dominoes.Count;
                var mid = chainStones > 0 ? Mathf.Clamp(chainStones / 2, 0, count - 1) : count / 2;
                var stone = world.dominoes[mid];
                if (stone != null && stone.pivot != null) return stone.pivot.position + (Vector3.up * 0.35f);
            }

            if (world != null && world.rocco != null) return world.rocco.position + Vector3.up;
            return new Vector3(0f, 0.8f, 4f);
        }

        // The raid as a picture: the camera stays on the rival's hut while the strike lands and the coins burst out.
        public void StrikeRival(string targetId, string word, int coins, bool wreck)
        {
            if (vfx == null || activeRoutine != null) return;
            var hut = RivalPosition(targetId);
            HighlightRival(targetId);
            if (cameraRig != null)
            {
                cameraRig.LookAtLandmark(hut);
                cameraRig.SetShot(CameraShot.Strike);
                if (!AccessibilitySettings.ReducedMotion) cameraRig.Shake(0.16f, 0.35f);
            }

            vfx.ImpactBurst(hut + (Vector3.up * 1.1f), wreck ? VfxPools.Red : VfxPools.Gold, true);
            SpawnCoins(Mathf.Clamp(coins / 40, 6, 16), hut + (Vector3.up * 1.2f));
            vfx.FloatingText(word, AheadOfCamera(1.75f), VfxPools.White, 0.8f);
            vfx.FloatingText("+" + FormatCoins(coins), AheadOfCamera(0.7f), VfxPools.TextGold, 1.6f);
            if (game != null) game.PlayHudCoinStream(hut + (Vector3.up * 1.2f), Mathf.Clamp(coins / 40, 6, 16));
        }

        public void EndStrike()
        {
            if (activeRoutine == null) ClearRivalHighlights();
        }

        private Vector3 RivalPosition(string targetId)
        {
            if (world != null && world.rivals != null)
            {
                for (var i = 0; i < world.rivals.Count; i++)
                {
                    var view = world.rivals[i];
                    if (view == null || view.root == null) continue;
                    var match = targetId != null && view.root.name == "SparringRival_" + (i + 1) && targetId == "sparring-" + (i + 1);
                    if (match) return view.root.transform.position;
                }

                for (var i = 0; i < world.rivals.Count; i++)
                {
                    var view = world.rivals[i];
                    if (view != null && view.root != null) return view.root.transform.position;
                }
            }

            return new Vector3(0f, 0f, 14.2f);
        }

        private static string FormatCoins(int coins)
        {
            return coins.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string CardText(int cards)
        {
            if (cards <= 1) return "+1 CARD";
            return "+" + cards.ToString(CultureInfo.InvariantCulture) + " CARDS";
        }

        private void HighlightRival(string targetId)
        {
            if (world == null || world.rivals == null) return;
            for (var i = 0; i < world.rivals.Count; i++)
            {
                var view = world.rivals[i];
                if (view == null) continue;
                var match = targetId != null && view.root != null && view.root.name == "SparringRival_" + (i + 1) && targetId == "sparring-" + (i + 1);
                if (view.baseRenderer != null)
                {
                    view.baseRenderer.sharedMaterial = match ? view.highlightBase : view.normalBase;
                }
            }
        }

        private void ClearRivalHighlights()
        {
            if (world == null || world.rivals == null) return;
            for (var i = 0; i < world.rivals.Count; i++)
            {
                var view = world.rivals[i];
                if (view != null && view.baseRenderer != null) view.baseRenderer.sharedMaterial = view.normalBase;
            }
        }

        public static string BannerFor(TumbleResult result, int extra = 0)
        {
            if (result == null || result.rewards == null) return string.Empty;
            var coins = result.rewards.coins + extra;
            switch (result.outcome)
            {
                case TumbleOutcomes.CoinsSmall: return "+" + coins + " coins";
                case TumbleOutcomes.CoinsMedium: return "Nice! +" + coins + " coins";
                case TumbleOutcomes.CoinsLarge: return "BIG STRIKE! +" + coins + " coins";
                case TumbleOutcomes.Relic: return "Relic card found! +" + coins + " coins";
                case TumbleOutcomes.Shield: return result.rewards.shieldOverflow ? "Shields full: +" + coins + " coins" : "Shield up! +" + coins + " coins";
                case TumbleOutcomes.Raid: return "Raid!";
                case TumbleOutcomes.Wreck: return "Wreck!";
                case TumbleOutcomes.Jackpot: return "CHAIN BONANZA! +" + coins + " coins + " + result.rewards.relicCards + " cards";
                default: return result.outcome;
            }
        }
    }
}
