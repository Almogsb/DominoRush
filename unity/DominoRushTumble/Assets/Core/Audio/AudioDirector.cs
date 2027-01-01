using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;

namespace DominoRush.Core.Audio
{
    public enum HapticStrength
    {
        Light = 0,
        Medium = 1,
        Heavy = 2,
    }

    public sealed class AudioDirector : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const float TwoPi = 6.283185307179586f;
        private const int SfxPoolSize = 20;
        private const int UiPoolSize = 6;
        private const float MusicLayerGain = 0.5f;
        private const float AmbientLayerGain = 0.32f;
        private const float TensionLayerGain = 0.42f;
        private const float StingerLayerGain = 0.8f;
        private const float MusicBpm = 100f;
        private const int MusicBars = 32;

        private static readonly int[] ProgressionBass = { 36, 43, 45, 41, 36, 43, 41, 43 };

        private static readonly int[][] ProgressionChord =
        {
            new[] { 60, 64, 67 },
            new[] { 55, 59, 62 },
            new[] { 57, 60, 64 },
            new[] { 53, 57, 60 },
            new[] { 60, 64, 67 },
            new[] { 55, 59, 62 },
            new[] { 53, 57, 60 },
            new[] { 55, 59, 62 },
        };

        private static readonly int[][] MelodyPattern =
        {
            new[] { 0, 76, 2, 2, 79, 2, 4, 76, 3, 7, 74, 1 },
            new[] { 0, 79, 3, 3, 83, 1, 4, 81, 2, 6, 79, 2 },
            new[] { 0, 81, 2, 2, 76, 2, 4, 72, 3, 7, 74, 1 },
            new[] { 0, 77, 2, 2, 81, 2, 4, 79, 2, 6, 77, 2 },
            new[] { 0, 76, 1, 1, 79, 1, 2, 84, 2, 4, 81, 2, 6, 79, 2 },
            new[] { 0, 83, 2, 2, 79, 2, 4, 74, 2, 6, 79, 2 },
            new[] { 0, 81, 2, 2, 77, 2, 4, 76, 2, 6, 74, 2 },
            new[] { 0, 74, 3, 3, 79, 1, 4, 83, 2, 6, 79, 2 },
        };

        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        private readonly AudioClip[,] clackClips = new AudioClip[3, 4];
        private readonly int[] clackVariant = new int[3];

        private AudioSource[] sfxPool;
        private AudioSource[] uiPool;
        private AudioSource musicSource;
        private AudioSource ambientBirdsSource;
        private AudioSource ambientWaterSource;
        private AudioSource tensionSource;
        private AudioSource stingerSource;
        private AudioClip stingerClip;

        private int sfxCursor;
        private int uiCursor;

        private bool initialized;
        private bool musicDesired = true;
        private bool ambientDesired = true;
        private bool tensionDesired;

        private float cachedMaster = float.NaN;
        private float cachedMusic = float.NaN;
        private float cachedSfx = float.NaN;
        private float cachedUi = float.NaN;
        private bool cachedEnabled;

        private float lastCoinTime = -10f;
        private int coinStreak;

        public void Initialize(Transform host = null)
        {
            if (host != null && host != transform)
            {
                transform.SetParent(host, false);
            }

            if (initialized)
            {
                RefreshVolumes();
                return;
            }

            BuildClips();
            CreateSources();
            initialized = true;
            RefreshVolumes();
            ApplyLayerState();
        }

        private void Update()
        {
            if (!initialized)
            {
                return;
            }

            if (loops != null && loops.IsCompleted) FinishLoops();
            if (cachedEnabled != AccessibilitySettings.AudioEnabled ||
                !Mathf.Approximately(cachedMaster, AccessibilitySettings.MasterVolume) ||
                !Mathf.Approximately(cachedMusic, AccessibilitySettings.MusicVolume) ||
                !Mathf.Approximately(cachedSfx, AccessibilitySettings.SfxVolume) ||
                !Mathf.Approximately(cachedUi, AccessibilitySettings.UiVolume))
            {
                RefreshVolumes();
            }
        }

        private void OnEnable()
        {
            if (initialized)
            {
                RefreshVolumes();
            }
        }

        private void OnDestroy()
        {
            StopAll();
        }

        // Automated runs (tests, screenshots) stay silent whatever the saved volume says.
        public static bool Silent;

        public void RefreshVolumes()
        {
            cachedEnabled = AccessibilitySettings.AudioEnabled;
            cachedMaster = AccessibilitySettings.MasterVolume;
            cachedMusic = AccessibilitySettings.MusicVolume;
            cachedSfx = AccessibilitySettings.SfxVolume;
            cachedUi = AccessibilitySettings.UiVolume;

            bool enabled = AccessibilitySettings.AudioEnabled;
            float music = Mathf.Clamp01(AccessibilitySettings.MusicVolume);

            AudioListener.volume = enabled && !Silent ? Mathf.Clamp01(AccessibilitySettings.MasterVolume) : 0f;

            if (!initialized)
            {
                return;
            }

            if (musicSource != null)
            {
                musicSource.volume = MusicLayerGain * music;
            }

            if (ambientBirdsSource != null)
            {
                ambientBirdsSource.volume = AmbientLayerGain * music;
            }

            if (ambientWaterSource != null)
            {
                ambientWaterSource.volume = AmbientLayerGain * 0.9f * music;
            }

            if (tensionSource != null)
            {
                tensionSource.volume = TensionLayerGain * music;
            }

            if (stingerSource != null)
            {
                stingerSource.volume = StingerLayerGain * music;
            }

            ApplyLayerState();
        }

        public void StopAll()
        {
            musicDesired = false;
            ambientDesired = false;
            tensionDesired = false;
            StopSource(musicSource);
            StopSource(ambientBirdsSource);
            StopSource(ambientWaterSource);
            StopSource(tensionSource);
            StopSource(stingerSource);
            StopPool(sfxPool);
            StopPool(uiPool);
        }

        public void StartMusic()
        {
            musicDesired = true;
            ambientDesired = true;
            ApplyLayerState();
        }

        public void StopMusic()
        {
            musicDesired = false;
            ambientDesired = false;
            StopSource(musicSource);
            StopSource(ambientBirdsSource);
            StopSource(ambientWaterSource);
        }

        public void SetTension(bool active)
        {
            tensionDesired = active;
            ApplyLayerState();
        }

        public void PlayClack(int chainIndex, string material)
        {
            if (!AccessibilitySettings.AudioEnabled || clackClips == null)
            {
                return;
            }

            int mat = 0;
            if (!string.IsNullOrEmpty(material))
            {
                var lower = material.ToLowerInvariant();
                if (lower.Contains("stone"))
                {
                    mat = 2;
                }
                else if (lower.Contains("candy") || lower.Contains("sugar"))
                {
                    mat = 1;
                }
            }

            int chain = chainIndex < 0 ? 0 : chainIndex;
            int variant = clackVariant[mat];
            clackVariant[mat] = (variant + 1) % clackClips.GetLength(1);
            var clip = clackClips[mat, variant];
            if (clip == null)
            {
                return;
            }

            var source = NextSource(sfxPool, ref sfxCursor);
            if (source == null)
            {
                return;
            }

            float ladder = Mathf.Clamp01(chain / 40f);
            float pitch = 1f + ladder * 0.9f;
            float gain = 0.62f - ladder * 0.14f;
            float pan = ((chain & 1) == 0 ? -0.08f : 0.08f);

            source.Stop();
            source.clip = clip;
            source.loop = false;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 3f);
            source.panStereo = pan;
            source.volume = Mathf.Clamp01(Mathf.Clamp01(AccessibilitySettings.SfxVolume) * gain);
            source.Play();
        }

        public void PlayCoin()
        {
            if (!AccessibilitySettings.AudioEnabled)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - lastCoinTime < 0.12f)
            {
                coinStreak++;
            }
            else
            {
                coinStreak = 0;
            }

            lastCoinTime = now;

            if (coinStreak == 3)
            {
                PlaySfx("coin_pour", 0.55f, 1f, 0f);
                return;
            }

            float pitch = 1f + (coinStreak % 3) * 0.04f;
            float pan = (coinStreak & 1) == 0 ? -0.08f : 0.08f;
            PlaySfx("coin_tick", 0.58f, pitch, pan);
        }

        // Four rising notes: the scale tells the player how far the combo is.
        public void PlayComboNote(int beat, bool perfect)
        {
            PlaySfx("charge_ready", perfect ? 0.6f : 0.4f, Mathf.Pow(2f, ComboScale[beat] / 12f), 0f);
        }

        private static readonly int[] ComboScale = { 0, 4, 7, 12 };

        public void PlayCard()
        {
            PlaySfx("card_flip", 0.6f, 1f + UnityEngine.Random.Range(-0.03f, 0.03f), 0f);
        }

        public void PlayShield()
        {
            PlaySfx("shield_up", 0.65f, 1f, 0f);
        }

        public void PlayShieldBreak()
        {
            PlaySfx("shield_break", 0.7f, 1f, 0f);
        }

        public void PlayRaid()
        {
            PlaySfx("raid_whoosh", 0.68f, 1f, 0f);
        }

        public void PlayWreck()
        {
            PlaySfx("wreck_thud", 0.8f, 1f, 0f);
        }

        public void PlayJackpot()
        {
            PlaySfx("jackpot_fanfare", 0.82f, 1f, 0f);
        }

        public void PlayUpgrade()
        {
            PlaySfx("build_complete", 0.72f, 1f, 0f);
        }

        public void PlayBuildTap()
        {
            PlaySfx("build_tap", 0.55f, 1f, 0f);
        }

        public void PlayError()
        {
            PlaySfx("ui_error", 0.55f, 1f, 0f);
        }

        public void PlayUiClick()
        {
            PlayUi("ui_click", 0.5f, 1f);
        }

        public void PlayUiBack()
        {
            PlayUi("ui_back", 0.5f, 1f);
        }

        public void PlayUiOpen()
        {
            PlayUi("ui_open", 0.4f, 1f);
        }

        public void PlayChargeReady()
        {
            PlaySfx("charge_ready", 0.55f, 1f, 0f);
        }

        public void PlayRedeem(bool big = false)
        {
            PlaySfx("ui_redeem", big ? 0.62f : 0.54f, big ? 1.08f : 1f, 0f);
        }

        public void PlayQuestComplete()
        {
            PlaySfx("quest_complete", 0.76f, 1f, 0f);
        }

        public void PlayLevelUp()
        {
            PlaySfx("level_up", 0.8f, 1f, 0f);
        }

        public void PlayWorldComplete()
        {
            PlaySfx("world_complete", 0.85f, 1f, 0f);
        }

        public void PlayStinger()
        {
            if (!AccessibilitySettings.AudioEnabled || stingerSource == null || stingerClip == null)
            {
                return;
            }

            stingerSource.Stop();
            stingerSource.clip = stingerClip;
            stingerSource.loop = false;
            stingerSource.pitch = 1f;
            stingerSource.volume = Mathf.Clamp01(Mathf.Clamp01(AccessibilitySettings.MusicVolume) * StingerLayerGain);
            stingerSource.Play();
        }

        public void Haptic(HapticStrength strength)
        {
            if (!AccessibilitySettings.HapticsEnabled)
            {
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            // Handheld.Vibrate() is a fixed ~0.5 s buzz: far too long for a button tap. Ask for a short tick instead.
            var milliseconds = strength == HapticStrength.Heavy ? 40L : (strength == HapticStrength.Medium ? 22L : 12L);
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator"))
                {
                    vibrator.Call("vibrate", milliseconds);
                }
            }
            catch (Exception)
            {
                // Only strong moments fall back to the long buzz; this call also keeps the VIBRATE permission in the manifest.
                if (strength == HapticStrength.Heavy) Handheld.Vibrate();
            }
#endif
        }

        private void PlaySfx(string key, float gain, float pitch, float pan)
        {
            PlayOnPool(sfxPool, ref sfxCursor, key, gain, pitch, pan, false);
        }

        private void PlayUi(string key, float gain, float pitch)
        {
            PlayOnPool(uiPool, ref uiCursor, key, gain, pitch, 0f, true);
        }

        private void PlayOnPool(AudioSource[] pool, ref int cursor, string key, float gain, float pitch, float pan, bool isUi)
        {
            if (!AccessibilitySettings.AudioEnabled || pool == null)
            {
                return;
            }

            AudioClip clip;
            if (!clips.TryGetValue(key, out clip) || clip == null)
            {
                return;
            }

            var source = NextSource(pool, ref cursor);
            if (source == null)
            {
                return;
            }

            float channel = isUi
                ? Mathf.Clamp01(AccessibilitySettings.UiVolume)
                : Mathf.Clamp01(AccessibilitySettings.SfxVolume);

            source.Stop();
            source.clip = clip;
            source.loop = false;
            source.pitch = Mathf.Clamp(pitch, 0.5f, 3f);
            source.panStereo = Mathf.Clamp(pan, -1f, 1f);
            source.volume = Mathf.Clamp01(channel * gain);
            source.Play();
        }

        private AudioSource NextSource(AudioSource[] pool, ref int cursor)
        {
            if (pool == null || pool.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < pool.Length; i++)
            {
                int idx = (cursor + i) % pool.Length;
                if (!pool[idx].isPlaying)
                {
                    cursor = (idx + 1) % pool.Length;
                    return pool[idx];
                }
            }

            var fallback = pool[cursor % pool.Length];
            cursor = (cursor + 1) % pool.Length;
            return fallback;
        }

        private void ApplyLayerState()
        {
            if (!initialized)
            {
                return;
            }

            bool on = AccessibilitySettings.AudioEnabled;
            UpdateLoopSource(musicSource, musicDesired && on);
            UpdateLoopSource(ambientBirdsSource, ambientDesired && on);
            UpdateLoopSource(ambientWaterSource, ambientDesired && on);
            UpdateLoopSource(tensionSource, tensionDesired && on);
        }

        private static void UpdateLoopSource(AudioSource source, bool on)
        {
            if (source == null || source.clip == null)
            {
                return;
            }

            if (on)
            {
                if (!source.isPlaying)
                {
                    source.Play();
                }
            }
            else if (source.isPlaying)
            {
                source.Stop();
            }
        }

        private static void StopSource(AudioSource source)
        {
            if (source != null)
            {
                source.Stop();
            }
        }

        private static void StopPool(AudioSource[] pool)
        {
            if (pool == null)
            {
                return;
            }

            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] != null)
                {
                    pool[i].Stop();
                }
            }
        }

        private void CreateSources()
        {
            sfxPool = new AudioSource[SfxPoolSize];
            for (int i = 0; i < SfxPoolSize; i++)
            {
                sfxPool[i] = CreateSource("Sfx_" + i, 96);
            }

            uiPool = new AudioSource[UiPoolSize];
            for (int i = 0; i < UiPoolSize; i++)
            {
                uiPool[i] = CreateSource("Ui_" + i, 160);
            }

            musicSource = CreateSource("Music", 0);
            musicSource.loop = true;
            musicSource.clip = FindClip("kingdom_music");

            ambientBirdsSource = CreateSource("AmbientBirds", 48);
            ambientBirdsSource.loop = true;
            ambientBirdsSource.clip = FindClip("ambient_birds");

            ambientWaterSource = CreateSource("AmbientWater", 48);
            ambientWaterSource.loop = true;
            ambientWaterSource.clip = FindClip("ambient_water");

            tensionSource = CreateSource("Tension", 16);
            tensionSource.loop = true;
            tensionSource.clip = FindClip("music_tension");

            stingerSource = CreateSource("Stinger", 8);
            stingerClip = FindClip("stinger");
            stingerSource.clip = stingerClip;
        }

        private AudioSource CreateSource(string name, int priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.reverbZoneMix = 0f;
            source.volume = 1f;
            source.priority = priority;
            return source;
        }

        private AudioClip FindClip(string key)
        {
            AudioClip clip;
            return clips.TryGetValue(key, out clip) ? clip : null;
        }

        private void BuildClips()
        {
            clips.Clear();

            for (int m = 0; m < 3; m++)
            {
                for (int v = 0; v < 4; v++)
                {
                    var clip = MakeClip("clack_" + ClackMaterialName(m) + "_" + v, BuildClack(m, v));
                    clackClips[m, v] = clip;
                }
            }

            MakeClip("coin_tick", BuildCoinTick());
            MakeClip("coin_pour", BuildCoinPour());
            MakeClip("card_flip", BuildCardFlip());
            MakeClip("shield_up", BuildShieldUp());
            MakeClip("shield_break", BuildShieldBreak());
            MakeClip("raid_whoosh", BuildRaidWhoosh());
            MakeClip("wreck_thud", BuildWreckThud());
            MakeClip("build_tap", BuildBuildTap());
            MakeClip("build_complete", BuildBuildComplete());
            MakeClip("jackpot_fanfare", BuildJackpot());
            MakeClip("quest_complete", BuildQuestComplete());
            MakeClip("level_up", BuildLevelUp());
            MakeClip("world_complete", BuildWorldComplete());
            MakeClip("ui_click", BuildUiClick());
            MakeClip("ui_back", BuildUiBack());
            MakeClip("ui_error", BuildUiError());
            MakeClip("ui_open", BuildUiOpen());
            MakeClip("ui_redeem", BuildUiRedeem());
            MakeClip("charge_ready", BuildChargeReady());
            MakeClip("stinger", BuildStinger(), false);
            // The long loops take seconds to compute on a phone: work them out beside the game, which starts without them.
            loops = System.Threading.Tasks.Task.Run(() => new[] { BuildTensionLoop(), BuildAmbientBirds(), BuildAmbientWater(), BuildKingdomMusic() });
        }

        private System.Threading.Tasks.Task<float[][]> loops;

        private void FinishLoops()
        {
            var done = loops;
            loops = null;
            if (done.IsFaulted)
            {
                Debug.LogWarning("Music could not be prepared: " + done.Exception);
                return;
            }

            tensionSource.clip = MakeClip("music_tension", done.Result[0], true);
            ambientBirdsSource.clip = MakeClip("ambient_birds", done.Result[1], true);
            ambientWaterSource.clip = MakeClip("ambient_water", done.Result[2], true);
            musicSource.clip = MakeClip("kingdom_music", done.Result[3], true);
            ApplyLayerState();
        }

        private static string ClackMaterialName(int material)
        {
            if (material == 2)
            {
                return "stone";
            }

            if (material == 1)
            {
                return "candy";
            }

            return "wood";
        }

        private AudioClip MakeClip(string name, float[] data, bool loop = false)
        {
            SoftLimit(data, 0.92f);
            if (!loop)
            {
                int fadeIn = Mathf.Min(32, data.Length / 16);
                int fadeOut = Mathf.Min(140, data.Length / 10);
                ApplyEdgeFade(data, fadeIn, fadeOut);
            }

            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            clips[name] = clip;
            return clip;
        }

        private static float[] NewBuffer(float seconds)
        {
            return new float[Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate))];
        }

        private static float NextNoise(ref uint state)
        {
            unchecked
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return ((state & 0xFFFFFFu) / 8388608f) - 1f;
            }
        }

        private static float NoteHz(float midi)
        {
            return 440f * Mathf.Pow(2f, (midi - 69f) / 12f);
        }

        private static void ApplyEdgeFade(float[] data, int fadeInSamples, int fadeOutSamples)
        {
            int n = data.Length;
            int fin = Mathf.Min(fadeInSamples, n / 2);
            int fout = Mathf.Min(fadeOutSamples, n / 2);
            for (int i = 0; i < fin; i++)
            {
                data[i] *= i / (float)fin;
            }

            for (int i = 0; i < fout; i++)
            {
                data[n - 1 - i] *= i / (float)fout;
            }
        }

        private static void SoftLimit(float[] data, float ceiling)
        {
            for (int i = 0; i < data.Length; i++)
            {
                float x = data[i];
                float ax = x < 0f ? -x : x;
                if (ax > ceiling)
                {
                    float over = (ax - ceiling) / (1f - ceiling);
                    float limited = ceiling + (1f - ceiling) * (over / (1f + over));
                    data[i] = x < 0f ? -limited : limited;
                }
            }
        }

        private static void MixInto(float[] target, float[] source, int startSample, float gain, bool wrap)
        {
            int len = target.Length;
            if (len == 0)
            {
                return;
            }

            if (wrap)
            {
                int idx = startSample % len;
                if (idx < 0)
                {
                    idx += len;
                }

                for (int i = 0; i < source.Length; i++)
                {
                    target[idx] += source[i] * gain;
                    idx++;
                    if (idx >= len)
                    {
                        idx = 0;
                    }
                }
            }
            else
            {
                for (int i = 0; i < source.Length; i++)
                {
                    int idx = startSample + i;
                    if (idx < 0)
                    {
                        continue;
                    }

                    if (idx >= len)
                    {
                        break;
                    }

                    target[idx] += source[i] * gain;
                }
            }
        }

        private static float[] CrossfadeLoop(float[] source, int loopSamples, int fadeSamples)
        {
            var output = new float[loopSamples];
            Array.Copy(source, output, loopSamples);
            int fade = Mathf.Min(fadeSamples, Mathf.Min(loopSamples, source.Length - loopSamples));
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                output[i] = source[i] * t + source[loopSamples + i] * (1f - t);
            }

            return output;
        }

        private static void AddBell(float[] data, float startSec, float duration, float freq, float gain, float decayRate)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int count = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float nyquist = 0.45f * SampleRate;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                int idx = start + i;
                if (idx < 0)
                {
                    continue;
                }

                if (idx >= data.Length)
                {
                    break;
                }

                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.003f);
                float env = att * Mathf.Exp(-decayRate * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase);
                if (freq * 2f < nyquist)
                {
                    s += 0.38f * Mathf.Sin(phase * 2f);
                }

                if (freq * 3f < nyquist)
                {
                    s += 0.16f * Mathf.Sin(phase * 3f);
                }

                if (freq * 4.01f < nyquist)
                {
                    s += 0.1f * Mathf.Sin(phase * 4.01f);
                }

                data[idx] += s * env * gain;
            }
        }

        private static void AddBassNote(float[] data, float startSec, float duration, float freq, float gain, float decayRate)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int count = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float nyquist = 0.45f * SampleRate;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                int idx = start + i;
                if (idx < 0)
                {
                    continue;
                }

                if (idx >= data.Length)
                {
                    break;
                }

                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.006f);
                float env = att * Mathf.Exp(-decayRate * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase);
                if (freq * 2f < nyquist)
                {
                    s += 0.35f * Mathf.Sin(phase * 2f);
                }

                if (freq * 3f < nyquist)
                {
                    s += 0.15f * Mathf.Sin(phase * 3f);
                }

                data[idx] += s * env * gain;
            }
        }

        private static void AddShimmer(float[] data, float startSec, float duration, float gain, uint seed)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int count = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                int idx = start + i;
                if (idx < 0)
                {
                    continue;
                }

                if (idx >= data.Length)
                {
                    break;
                }

                float x = i / (float)Mathf.Max(1, count - 1);
                float env = Mathf.Sin(Mathf.PI * x);
                float nz = NextNoise(ref seed);
                lp += (nz - lp) * 0.5f;
                float hp = nz - lp;
                data[idx] += hp * env * env * gain;
            }
        }

        private static void AddChirp(float[] data, float startSec, float duration, float freqStart, float freqEnd, float gain)
        {
            int start = Mathf.RoundToInt(startSec * SampleRate);
            int count = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            int len = data.Length;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float x = i / (float)Mathf.Max(1, count - 1);
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(freqStart, freqEnd, x);
                freq *= 1f + 0.03f * Mathf.Sin(TwoPi * 38f * t);
                phase += TwoPi * freq / SampleRate;
                float env = Mathf.Sin(Mathf.PI * x);
                float s = (Mathf.Sin(phase) + 0.22f * Mathf.Sin(phase * 2f)) * env * env * gain;
                int idx = (start + i) % len;
                if (idx < 0)
                {
                    idx += len;
                }

                data[idx] += s;
            }
        }

        private static float[] BuildClack(int material, int variant)
        {
            float duration = material == 2 ? 0.11f : (material == 1 ? 0.085f : 0.095f);
            var data = NewBuffer(duration);
            uint rng = 0x9E3779B9u ^ (uint)(material * 977 + variant * 131 + 17);
            float pitch = 1f + (variant - 1.5f) * 0.05f;
            float f1;
            float f2;
            float f3;
            float noiseAmt;
            float decay;
            if (material == 0)
            {
                f1 = 420f * pitch;
                f2 = 760f * pitch;
                f3 = 1240f * pitch;
                noiseAmt = 0.45f;
                decay = 55f;
            }
            else if (material == 1)
            {
                f1 = 980f * pitch;
                f2 = 1480f * pitch;
                f3 = 2210f * pitch;
                noiseAmt = 0.22f;
                decay = 70f;
            }
            else
            {
                f1 = 150f * pitch;
                f2 = 255f * pitch;
                f3 = 420f * pitch;
                noiseAmt = 0.55f;
                decay = 42f;
            }

            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.0025f);
                float nz = NextNoise(ref rng);
                float body = Mathf.Sin(TwoPi * f1 * t) * Mathf.Exp(-decay * t)
                             + Mathf.Sin(TwoPi * f2 * t) * 0.55f * Mathf.Exp(-decay * 1.35f * t)
                             + Mathf.Sin(TwoPi * f3 * t) * 0.3f * Mathf.Exp(-decay * 1.8f * t);
                float click = nz * noiseAmt * Mathf.Exp(-decay * 2.2f * t);
                data[i] = (body * 0.62f + click * 0.8f) * att;
            }

            return data;
        }

        private static float[] MakePing(float duration, float f1, float f2, float gain, float decay)
        {
            var ping = NewBuffer(duration);
            for (int i = 0; i < ping.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.0015f);
                float s = Mathf.Sin(TwoPi * f1 * t) * Mathf.Exp(-decay * t)
                          + Mathf.Sin(TwoPi * f2 * t) * 0.6f * Mathf.Exp(-decay * 1.3f * t);
                ping[i] = s * att * gain;
            }

            return ping;
        }

        private static float[] BuildCoinTick()
        {
            var data = NewBuffer(0.16f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.0015f);
                float a = Mathf.Sin(TwoPi * 2093f * t) * Mathf.Exp(-34f * t);
                float b = Mathf.Sin(TwoPi * 2637f * t) * 0.65f * Mathf.Exp(-44f * t);
                float t2 = t - 0.032f;
                float c = 0f;
                if (t2 > 0f)
                {
                    c = (Mathf.Sin(TwoPi * 3136f * t2) * 0.55f + Mathf.Sin(TwoPi * 4186f * t2) * 0.25f) * Mathf.Exp(-36f * t2);
                }

                data[i] = (a + b + c) * att * 0.42f;
            }

            return data;
        }

        private static float[] BuildCoinPour()
        {
            var data = NewBuffer(0.85f);
            uint rng = 0xC0FFEE11u;
            for (int c = 0; c < 16; c++)
            {
                float jitter = (NextNoise(ref rng) + 1f) * 0.5f * 0.02f;
                float start = 0.02f + c * 0.032f + jitter;
                float pitch = 0.82f + ((c * 37) % 9) * 0.045f;
                var ping = MakePing(0.16f, 2093f * pitch, 2637f * pitch, 0.42f / (1f + c * 0.04f), 32f);
                MixInto(data, ping, Mathf.RoundToInt(start * SampleRate), 1f, false);
            }

            return data;
        }

        private static float[] BuildCardFlip()
        {
            var data = NewBuffer(0.18f);
            uint rng = 0x51A7C0DEu;
            float lp = 0f;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float x = i / (float)Mathf.Max(1, n - 1);
                float t = i / (float)SampleRate;
                float nz = NextNoise(ref rng);
                float sweep = Mathf.Clamp01(x / 0.7f);
                float k = Mathf.Lerp(0.06f, 0.4f, sweep);
                lp += (nz - lp) * k;
                float hp = nz - lp;
                float whooshEnv = Mathf.Pow(Mathf.Sin(Mathf.PI * sweep), 1.2f);
                float tone = Mathf.Sin(TwoPi * (520f * t + 1800f * t * t));
                float st = t - 0.12f;
                float snap = 0f;
                if (st > 0f)
                {
                    snap = (NextNoise(ref rng) * 0.6f + Mathf.Sin(TwoPi * 980f * st) * 0.4f) * Mathf.Exp(-90f * st);
                }

                data[i] = (lp * 0.7f + hp * 0.25f + tone * 0.22f) * whooshEnv * 0.6f + snap * 0.5f;
            }

            return data;
        }

        private static float[] BuildShieldUp()
        {
            const float dur = 0.55f;
            var data = NewBuffer(dur);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float x = t / dur;
                float att = Mathf.Clamp01(t / 0.06f);
                float rel = Mathf.Clamp01((dur - t) / 0.12f);
                float phase = TwoPi * (330f * t + 0.5f * 330f * t * t / dur);
                float wobble = 1f + 0.08f * Mathf.Sin(TwoPi * 12f * t);
                float tone = Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 1.5f + 0.5f) + 0.35f * Mathf.Sin(phase * 2.01f);
                float sparkleT = Mathf.Max(0f, t - 0.26f);
                float sparkleEnv = Mathf.Clamp01((t - 0.22f) / 0.05f) * Mathf.Exp(-7f * sparkleT);
                float sparkle = Mathf.Sin(TwoPi * 1320f * t) * sparkleEnv;
                data[i] = (tone * 0.3f * wobble + sparkle * 0.16f) * att * rel;
            }

            return data;
        }

        private static float[] BuildShieldBreak()
        {
            const float dur = 0.42f;
            var data = NewBuffer(dur);
            uint rng = 0xBADC0DE5u;
            float lp = 0f;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.002f);
                float nz = NextNoise(ref rng);
                lp += (nz - lp) * 0.35f;
                float hp = nz - lp;
                float shatter = hp * Mathf.Exp(-13f * t);
                float sweepPhase = TwoPi * (1400f * t - 0.5f * (1400f - 180f) / dur * t * t);
                float body = Mathf.Sin(sweepPhase) * Mathf.Exp(-7f * t) * 0.55f;
                float shard = Mathf.Sin(TwoPi * 2637f * t) * Mathf.Exp(-24f * t) * 0.18f;
                data[i] = (shatter * 0.7f + body + shard) * att;
            }

            return data;
        }

        private static float[] BuildRaidWhoosh()
        {
            var data = NewBuffer(0.62f);
            uint rng = 0x0A11D00Du;
            float lp = 0f;
            float lp2 = 0f;
            float phase = 0f;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float x = i / (float)Mathf.Max(1, n - 1);
                float nz = NextNoise(ref rng);
                float env = Mathf.Pow(Mathf.Sin(Mathf.PI * x), 1.35f);
                float k = Mathf.Lerp(0.02f, 0.28f, env);
                lp += (nz - lp) * k;
                lp2 += (lp - lp2) * 0.05f;
                float band = lp - lp2;
                float freq = 170f + 640f * env;
                phase += TwoPi * freq / SampleRate;
                float att = Mathf.Clamp01(x / 0.02f);
                data[i] = (band * 1.3f * env + Mathf.Sin(phase) * 0.3f * env) * att;
            }

            return data;
        }

        private static float[] BuildWreckThud()
        {
            var data = NewBuffer(0.55f);
            uint rng = 0x7A4D5EEDu;
            float lp = 0f;
            float phase = 0f;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.004f);
                float nz = NextNoise(ref rng);
                lp += (nz - lp) * 0.08f;
                float freq = 44f + 110f * Mathf.Exp(-10f * t);
                phase += TwoPi * freq / SampleRate;
                float thump = Mathf.Sin(phase) * Mathf.Exp(-6.5f * t) * 0.9f;
                float rumble = lp * Mathf.Exp(-9f * t) * 1.6f;
                float dt = t - 0.09f;
                float debris = 0f;
                if (dt > 0f)
                {
                    float hp = nz - lp * 0.6f;
                    debris = hp * Mathf.Exp(-16f * dt) * (0.6f + 0.4f * Mathf.Sin(TwoPi * 31f * dt)) * 0.28f;
                }

                data[i] = (thump + rumble + debris) * att;
            }

            return data;
        }

        private static float[] BuildBuildTap()
        {
            var data = NewBuffer(0.085f);
            uint rng = 0x0B01D7A9u;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.0015f);
                float nz = NextNoise(ref rng);
                float s = Mathf.Sin(TwoPi * 330f * t) * Mathf.Exp(-60f * t)
                          + Mathf.Sin(TwoPi * 590f * t) * 0.5f * Mathf.Exp(-80f * t)
                          + nz * 0.35f * Mathf.Exp(-140f * t);
                data[i] = s * att * 0.7f;
            }

            return data;
        }

        private static float[] BuildBuildComplete()
        {
            var data = NewBuffer(1.1f);
            uint rng = 0xB011D0C0u;
            for (int tap = 0; tap < 3; tap++)
            {
                var tbuf = NewBuffer(0.09f);
                float pitch = 0.92f + tap * 0.08f;
                for (int i = 0; i < tbuf.Length; i++)
                {
                    float t = i / (float)SampleRate;
                    float att = Mathf.Clamp01(t / 0.0015f);
                    float nz = NextNoise(ref rng);
                    float s = Mathf.Sin(TwoPi * 300f * pitch * t) * Mathf.Exp(-58f * t)
                              + Mathf.Sin(TwoPi * 560f * pitch * t) * 0.4f * Mathf.Exp(-75f * t)
                              + nz * 0.3f * Mathf.Exp(-130f * t);
                    tbuf[i] = s * att * 0.5f;
                }

                MixInto(data, tbuf, Mathf.RoundToInt((0.02f + tap * 0.11f) * SampleRate), 1f, false);
            }

            AddBell(data, 0.38f, 0.42f, NoteHz(72f), 0.3f, 8f);
            AddBell(data, 0.44f, 0.42f, NoteHz(76f), 0.3f, 8f);
            AddBell(data, 0.5f, 0.42f, NoteHz(79f), 0.3f, 8f);
            AddBell(data, 0.56f, 0.5f, NoteHz(84f), 0.34f, 5f);
            return data;
        }

        private static float[] BuildJackpot()
        {
            var data = NewBuffer(1.6f);
            float[] notes = { 72f, 76f, 79f, 84f };
            for (int i = 0; i < notes.Length; i++)
            {
                AddBell(data, 0.02f + i * 0.085f, 0.55f, NoteHz(notes[i]), 0.3f, 5.5f);
            }

            AddBell(data, 0.36f, 0.95f, NoteHz(84f), 0.34f, 3.2f);
            AddBell(data, 0.36f, 0.95f, NoteHz(88f), 0.2f, 3.4f);
            AddBell(data, 0.36f, 0.95f, NoteHz(91f), 0.2f, 3.6f);

            float[] sparkle = { 96f, 100f, 103f, 96f, 100f, 108f };
            for (int i = 0; i < sparkle.Length; i++)
            {
                AddBell(data, 0.62f + i * 0.07f, 0.35f, NoteHz(sparkle[i]), 0.12f, 9f);
            }

            var pour = BuildCoinPour();
            MixInto(data, pour, Mathf.RoundToInt(0.55f * SampleRate), 0.5f, false);
            AddShimmer(data, 0.0f, 1.3f, 0.12f, 0x70A1C0DEu);
            return data;
        }

        private static float[] BuildQuestComplete()
        {
            var data = NewBuffer(1.15f);
            AddBell(data, 0f, 0.5f, NoteHz(79f), 0.26f, 7f);
            AddBell(data, 0.1f, 0.5f, NoteHz(84f), 0.26f, 7f);
            AddBell(data, 0.2f, 0.55f, NoteHz(88f), 0.26f, 7f);
            AddBell(data, 0.32f, 0.75f, NoteHz(91f), 0.3f, 4.5f);
            AddBell(data, 0.32f, 0.75f, NoteHz(84f), 0.16f, 4.5f);
            AddShimmer(data, 0.28f, 0.7f, 0.05f, 0x51A1E500u);
            return data;
        }

        private static float[] BuildLevelUp()
        {
            var data = NewBuffer(1.3f);
            float[] notes = { 72f, 76f, 79f, 84f, 88f };
            for (int i = 0; i < notes.Length; i++)
            {
                AddBell(data, 0.02f + i * 0.085f, 0.5f, NoteHz(notes[i]), 0.24f, 6.5f);
            }

            AddBell(data, 0.47f, 0.8f, NoteHz(91f), 0.3f, 3.5f);
            AddBell(data, 0.47f, 0.8f, NoteHz(79f), 0.16f, 3.5f);
            AddBell(data, 0.47f, 0.8f, NoteHz(84f), 0.16f, 3.5f);
            AddShimmer(data, 0f, 0.55f, 0.045f, 0x1E7E1A00u);
            return data;
        }

        private static float[] BuildWorldComplete()
        {
            var data = NewBuffer(3f);
            float[][] chords =
            {
                new[] { 72f, 76f, 79f },
                new[] { 77f, 81f, 84f },
                new[] { 79f, 83f, 86f },
                new[] { 84f, 88f, 91f, 96f },
            };
            float[] bass = { 48f, 53f, 55f, 48f };
            float[] starts = { 0f, 0.42f, 0.84f, 1.26f };
            for (int c = 0; c < chords.Length; c++)
            {
                float dur = c == 3 ? 1.6f : 0.42f;
                float decay = c == 3 ? 1.6f : 5.5f;
                for (int n = 0; n < chords[c].Length; n++)
                {
                    AddBell(data, starts[c] + n * 0.012f, dur, NoteHz(chords[c][n]), 0.22f, decay);
                }

                AddBassNote(data, starts[c], 0.5f, NoteHz(bass[c]), 0.32f, 3.2f);
            }

            for (int r = 0; r < 8; r++)
            {
                AddBassNote(data, 1f + r * 0.035f, 0.25f, NoteHz(48f), 0.1f + r * 0.02f, 10f);
            }

            AddShimmer(data, 1.2f, 1.4f, 0.1f, 0x0F1E5A11u);
            AddShimmer(data, 0f, 0.85f, 0.04f, 0x0F1E5A12u);
            return data;
        }

        private static float[] BuildUiClick()
        {
            var data = NewBuffer(0.055f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.001f);
                float s = Mathf.Sin(TwoPi * 1240f * t) * Mathf.Exp(-80f * t)
                          + Mathf.Sin(TwoPi * 1860f * t) * 0.45f * Mathf.Exp(-110f * t);
                data[i] = s * att * 0.34f;
            }

            return data;
        }

        private static float[] BuildUiBack()
        {
            var data = NewBuffer(0.13f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.002f);
                float a = Mathf.Sin(TwoPi * 660f * t) * Mathf.Exp(-38f * t);
                float t2 = t - 0.055f;
                float b = 0f;
                if (t2 > 0f)
                {
                    b = Mathf.Sin(TwoPi * 440f * t2) * Mathf.Exp(-42f * t2) * 0.9f;
                }

                data[i] = (a * 0.6f + b) * att * 0.36f;
            }

            return data;
        }

        private static float[] BuildUiOpen()
        {
            var data = NewBuffer(0.16f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.003f);
                float sweep = Mathf.Lerp(520f, 760f, Mathf.Clamp01(t / 0.09f));
                float a = Mathf.Sin(TwoPi * sweep * t) * Mathf.Exp(-22f * t);
                float b = Mathf.Sin(TwoPi * sweep * 1.5f * t) * 0.35f * Mathf.Exp(-30f * t);
                data[i] = (a + b) * att * 0.32f;
            }

            return data;
        }

        private static float[] BuildUiRedeem()
        {
            var data = NewBuffer(0.55f);
            AddBell(data, 0f, 0.5f, NoteHz(79f), 0.24f, 9f);
            AddBell(data, 0.055f, 0.5f, NoteHz(83f), 0.24f, 9f);
            AddBell(data, 0.11f, 0.6f, NoteHz(86f), 0.3f, 7f);
            AddBell(data, 0.165f, 0.55f, NoteHz(91f), 0.22f, 6f);
            AddShimmer(data, 0f, 0.24f, 0.03f, 0x51A2E300u);
            return data;
        }

        private static float[] BuildChargeReady()
        {
            var data = NewBuffer(0.42f);
            AddBell(data, 0f, 0.6f, NoteHz(84f), 0.26f, 8.5f);
            AddBell(data, 0.07f, 0.6f, NoteHz(91f), 0.22f, 7f);
            AddShimmer(data, 0f, 0.2f, 0.025f, 0x2F7A1100u);
            return data;
        }

        private static float[] BuildUiError()
        {
            var data = NewBuffer(0.26f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.003f);
                float a = 0f;
                float b = 0f;
                for (int beep = 0; beep < 2; beep++)
                {
                    float bt = t - beep * 0.13f;
                    if (bt < 0f || bt > 0.1f)
                    {
                        continue;
                    }

                    float env = Mathf.Clamp01(bt / 0.004f) * Mathf.Clamp01((0.1f - bt) / 0.025f);
                    float phase = TwoPi * 196f * bt;
                    float s = Mathf.Sin(phase) + 0.34f * Mathf.Sin(phase * 3f) + 0.2f * Mathf.Sin(phase * 5f);
                    if (beep == 0)
                    {
                        a = s * env;
                    }
                    else
                    {
                        b = s * env * 0.88f;
                    }
                }

                data[i] = (a + b) * att * 0.22f;
            }

            return data;
        }

        private static float[] BuildStinger()
        {
            var data = NewBuffer(2.15f);
            uint rng = 0x5714E600u;
            float lp = 0f;
            float phase = 0f;
            int n = data.Length;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float x = i / (float)Mathf.Max(1, n - 1);
                float nz = NextNoise(ref rng);
                float rise = Mathf.Clamp01(x / 0.7f);
                float k = Mathf.Lerp(0.02f, 0.32f, rise * rise);
                lp += (nz - lp) * k;
                float hp = nz - lp;
                float env = rise * rise;
                if (x > 0.7f)
                {
                    env *= Mathf.Clamp01(1f - (x - 0.7f) / 0.05f);
                }

                float freq = Mathf.Lerp(110f, 220f, rise);
                phase += TwoPi * freq / SampleRate;
                float trem = 0.65f + 0.35f * Mathf.Sin(TwoPi * (6f + 8f * rise) * t);
                float tone = (Mathf.Sin(phase) + 0.4f * Mathf.Sin(phase * 2f) + 0.2f * Mathf.Sin(phase * 3f)) * trem;
                float sample = hp * 0.35f * env + tone * 0.12f * env;
                if (t >= 1.44f)
                {
                    float st = t - 1.44f;
                    float hitEnv = Mathf.Clamp01(st / 0.002f) * Mathf.Exp(-5.5f * st);
                    sample += (Mathf.Sin(TwoPi * 68f * st) * 0.55f + Mathf.Sin(TwoPi * 110f * st) * 0.3f + (NextNoise(ref rng) - lp) * 0.25f) * hitEnv * 0.6f;
                }

                data[i] = sample * 0.8f;
            }

            AddBell(data, 1.44f, 0.56f, NoteHz(57f), 0.22f, 6f);
            AddBell(data, 1.44f, 0.56f, NoteHz(60f), 0.22f, 6f);
            AddBell(data, 1.44f, 0.56f, NoteHz(64f), 0.22f, 6f);
            return data;
        }

        private static float[] MakePad(float duration, float freq, float gain)
        {
            var data = NewBuffer(duration);
            int n = data.Length;
            float attack = Mathf.Min(0.35f, duration * 0.25f);
            float release = Mathf.Min(0.35f, duration * 0.25f);
            float phaseA = 0f;
            float phaseB = 0.7f;
            float phaseC = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Clamp01(t / attack) * Mathf.Clamp01((duration - t) / release);
                phaseA += TwoPi * freq / SampleRate;
                phaseB += TwoPi * (freq * 1.004f) / SampleRate;
                phaseC += TwoPi * (freq * 2f) / SampleRate;
                float a = Mathf.Sin(phaseA) + Mathf.Sin(phaseB) + 0.25f * Mathf.Sin(phaseC);
                data[i] = a * env * gain * 0.5f;
            }

            return data;
        }

        private static float[] MakeBass(float duration, float freq, float gain)
        {
            var data = NewBuffer(duration);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.01f);
                float rel = Mathf.Clamp01((duration - t) / 0.03f);
                float env = att * rel * Mathf.Exp(-4.5f * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase) + 0.32f * Mathf.Sin(phase * 2f) + 0.12f * Mathf.Sin(phase * 3f);
                data[i] = s * env * gain;
            }

            return data;
        }

        private static float[] MakePluck(float duration, float freq, float gain, float decay)
        {
            var data = NewBuffer(duration);
            float phase = 0f;
            float nyquist = 0.45f * SampleRate;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.004f);
                float rel = Mathf.Clamp01((duration - t) / 0.04f);
                float env = att * rel * Mathf.Exp(-decay * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase) + 0.28f * Mathf.Sin(phase * 2f);
                if (freq * 3f < nyquist)
                {
                    s += 0.1f * Mathf.Sin(phase * 3f);
                }

                data[i] = s * env * gain;
            }

            return data;
        }

        private static float[] MakeBellTone(float duration, float freq, float gain, float decay)
        {
            var data = NewBuffer(duration);
            float phase = 0f;
            float nyquist = 0.45f * SampleRate;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.003f);
                float rel = Mathf.Clamp01((duration - t) / 0.05f);
                float env = att * rel * Mathf.Exp(-decay * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase);
                if (freq * 2f < nyquist)
                {
                    s += 0.35f * Mathf.Sin(phase * 2f);
                }

                if (freq * 3f < nyquist)
                {
                    s += 0.15f * Mathf.Sin(phase * 3f);
                }

                data[i] = s * env * gain;
            }

            return data;
        }

        private static float[] MakeKick()
        {
            var data = NewBuffer(0.32f);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.003f);
                float rel = Mathf.Clamp01((0.32f - t) / 0.04f);
                float freq = 46f + 80f * Mathf.Exp(-22f * t);
                phase += TwoPi * freq / SampleRate;
                data[i] = Mathf.Sin(phase) * Mathf.Exp(-11f * t) * att * rel;
            }

            return data;
        }

        private static float[] MakeShaker(float duration, float gain, uint seed)
        {
            var data = NewBuffer(duration);
            float lp = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float nz = NextNoise(ref seed);
                lp += (nz - lp) * 0.45f;
                float hp = nz - lp;
                float env = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-55f * t);
                data[i] = hp * env * gain;
            }

            return data;
        }

        private static float[] MakeWoodblock(float freq)
        {
            var data = NewBuffer(0.1f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.0015f);
                float s = Mathf.Sin(TwoPi * freq * t) * Mathf.Exp(-55f * t)
                          + Mathf.Sin(TwoPi * freq * 1.6f * t) * 0.4f * Mathf.Exp(-80f * t);
                data[i] = s * att * 0.5f;
            }

            return data;
        }

        private static float[] MakePulse(float duration, float freq, float gain, float decay)
        {
            var data = NewBuffer(duration);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.008f);
                float rel = Mathf.Clamp01((duration - t) / 0.02f);
                float env = att * rel * Mathf.Exp(-decay * t);
                phase += TwoPi * freq / SampleRate;
                float s = Mathf.Sin(phase) + 0.45f * Mathf.Sin(phase * 2f) + 0.25f * Mathf.Sin(phase * 3f) + 0.12f * Mathf.Sin(phase * 4f);
                data[i] = s * env * gain;
            }

            return data;
        }

        private static float[] MakeSub(float duration, float freq, float gain)
        {
            var data = NewBuffer(duration);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)SampleRate;
                float att = Mathf.Clamp01(t / 0.01f);
                float rel = Mathf.Clamp01((duration - t) / 0.04f);
                float env = att * rel * Mathf.Exp(-4f * t);
                phase += TwoPi * freq / SampleRate;
                data[i] = Mathf.Sin(phase) * env * gain;
            }

            return data;
        }

        private static float[] BuildTensionLoop()
        {
            const float beat = 60f / MusicBpm;
            const float bar = beat * 4f;
            const int bars = 4;
            int total = Mathf.RoundToInt(Mathf.Max(1f, bars * bar) * SampleRate);
            var data = new float[total];
            float[] roots = { NoteHz(45f), NoteHz(45f), NoteHz(41f), NoteHz(40f) };
            float[] accents = { 1f, 0.5f, 0.7f, 0.5f, 0.85f, 0.5f, 0.7f, 0.6f };
            for (int b = 0; b < bars; b++)
            {
                float barStart = b * bar;
                for (int e = 0; e < 8; e++)
                {
                    float start = barStart + e * beat * 0.5f;
                    var pulse = MakePulse(0.3f, roots[b], 0.42f * accents[e], 14f);
                    MixInto(data, pulse, Mathf.RoundToInt(start * SampleRate), 1f, true);
                }

                var sub = MakeSub(0.9f, NoteHz(33f), 0.35f);
                MixInto(data, sub, Mathf.RoundToInt(barStart * SampleRate), 1f, true);
                var droneA = MakePad(bar, NoteHz(57f), 0.08f);
                MixInto(data, droneA, Mathf.RoundToInt(barStart * SampleRate), 1f, true);
                var droneB = MakePad(bar, NoteHz(64f), 0.05f);
                MixInto(data, droneB, Mathf.RoundToInt(barStart * SampleRate), 1f, true);
            }

            return data;
        }

        private static float[] BuildAmbientWater()
        {
            const float loopSec = 8f;
            const float fadeSec = 0.6f;
            int loopSamples = Mathf.RoundToInt(loopSec * SampleRate);
            int fadeSamples = Mathf.RoundToInt(fadeSec * SampleRate);
            var source = new float[loopSamples + fadeSamples];
            uint rng = 0x3A7E2A7Eu;
            float lp1 = 0f;
            float lp2 = 0f;
            float lp3 = 0f;
            for (int i = 0; i < source.Length; i++)
            {
                float t = i / (float)SampleRate;
                float nz = NextNoise(ref rng);
                float waveA = 0.5f + 0.5f * Mathf.Sin(TwoPi * 0.25f * t);
                float waveB = 0.5f + 0.5f * Mathf.Sin(TwoPi * 0.125f * t + 1.3f);
                float swell = 0.35f + 0.65f * waveA * waveB;
                float k1 = 0.03f + 0.05f * waveA;
                lp1 += (nz - lp1) * k1;
                lp2 += (lp1 - lp2) * 0.18f;
                lp3 += (nz - lp3) * 0.6f;
                float foam = (nz - lp3) * 0.25f * waveA * waveA;
                source[i] = (lp2 * 2.2f + lp1 * 0.6f) * swell + foam;
            }

            var looped = CrossfadeLoop(source, loopSamples, fadeSamples);
            for (int i = 0; i < looped.Length; i++)
            {
                looped[i] *= 0.34f;
            }

            return looped;
        }

        private static float[] BuildAmbientBirds()
        {
            const float loopSec = 10f;
            int total = Mathf.RoundToInt(loopSec * SampleRate);
            var data = new float[total];
            float[] times = { 0.35f, 1.45f, 2.7f, 3.85f, 5.1f, 6.25f, 7.55f, 8.7f };
            float[] baseFreqs = { 3100f, 3900f, 2800f, 4300f, 3400f, 2700f, 4100f, 3600f };
            for (int g = 0; g < times.Length; g++)
            {
                int chirps = 2 + ((g * 7 + 3) % 3);
                float t = times[g];
                for (int c = 0; c < chirps; c++)
                {
                    float f0 = baseFreqs[g] * (0.92f + c * 0.05f);
                    float f1 = f0 * ((c & 1) == 0 ? 1.28f : 0.78f);
                    float dur = 0.055f + 0.025f * ((g + c) % 3);
                    AddChirp(data, t, dur, f0, f1, 0.085f / (1f + 0.25f * c));
                    t += dur + 0.035f;
                }
            }

            return data;
        }

        private static float[] BuildKingdomMusic()
        {
            const float beat = 60f / MusicBpm;
            const float bar = beat * 4f;
            int total = Mathf.RoundToInt(MusicBars * bar * SampleRate);
            var data = new float[total];
            for (int barIdx = 0; barIdx < MusicBars; barIdx++)
            {
                int phraseBar = barIdx % 8;
                int cycle = barIdx / 8;
                float barStart = barIdx * bar;
                int[] chord = ProgressionChord[phraseBar];
                float bassHz = NoteHz(ProgressionBass[phraseBar]);

                float padGain = 0.055f + 0.01f * cycle;
                for (int c = 0; c < chord.Length; c++)
                {
                    var pad = MakePad(bar, NoteHz(chord[c]), padGain);
                    MixInto(data, pad, Mathf.RoundToInt(barStart * SampleRate), 1f, true);
                }

                for (int b = 0; b < 2; b++)
                {
                    float start = barStart + b * 2f * beat;
                    var bass = MakeBass(0.52f, bassHz, 0.17f);
                    MixInto(data, bass, Mathf.RoundToInt(start * SampleRate), 1f, true);
                }

                if (cycle >= 2)
                {
                    var bassPick = MakeBass(0.3f, bassHz * 1.5f, 0.09f);
                    MixInto(data, bassPick, Mathf.RoundToInt((barStart + 3.5f * beat) * SampleRate), 1f, true);
                }

                if (cycle >= 1)
                {
                    float arpGain = cycle == 1 ? 0.055f : 0.07f;
                    int[] arpIdx = { 0, 1, 2, 3, 2, 1, 2, 1 };
                    float[] arpNotes =
                    {
                        NoteHz(chord[0] + 12f),
                        NoteHz(chord[1] + 12f),
                        NoteHz(chord[2] + 12f),
                        NoteHz(chord[0] + 24f),
                    };
                    for (int e = 0; e < 8; e++)
                    {
                        float start = barStart + e * 0.5f * beat;
                        var pluck = MakePluck(0.45f, arpNotes[arpIdx[e]], arpGain, 5.5f);
                        MixInto(data, pluck, Mathf.RoundToInt(start * SampleRate), 1f, true);
                    }
                }

                int[] melody = MelodyPattern[phraseBar];
                float melodyGain = 0.095f + 0.008f * cycle;
                for (int m = 0; m + 2 < melody.Length; m += 3)
                {
                    float startBeat = melody[m] * 0.5f;
                    float noteHz = NoteHz(melody[m + 1]);
                    float lenBeats = melody[m + 2] * 0.5f;
                    float dur = Mathf.Min(1.2f, lenBeats * beat * 1.15f);
                    var lead = MakePluck(dur, noteHz, melodyGain, 3.2f);
                    MixInto(data, lead, Mathf.RoundToInt((barStart + startBeat * beat) * SampleRate), 1f, true);
                    if (cycle == 3)
                    {
                        var octave = MakeBellTone(Mathf.Min(0.6f, dur), noteHz * 2f, melodyGain * 0.35f, 7f);
                        MixInto(data, octave, Mathf.RoundToInt((barStart + startBeat * beat) * SampleRate), 1f, true);
                    }
                }

                if (cycle >= 1)
                {
                    for (int e = 0; e < 8; e++)
                    {
                        bool offbeat = (e & 1) == 1;
                        if (cycle == 1 && !offbeat)
                        {
                            continue;
                        }

                        float gain = (offbeat ? 0.045f : 0.022f) * (cycle >= 2 ? 1.15f : 1f);
                        var shaker = MakeShaker(0.07f, gain, (uint)(0x5A4E0000 + barIdx * 131 + e * 17));
                        MixInto(data, shaker, Mathf.RoundToInt((barStart + e * 0.5f * beat) * SampleRate), 1f, true);
                    }
                }

                if (cycle >= 2)
                {
                    var kickA = MakeKick();
                    MixInto(data, kickA, Mathf.RoundToInt(barStart * SampleRate), 0.15f, true);
                    var kickB = MakeKick();
                    MixInto(data, kickB, Mathf.RoundToInt((barStart + 2f * beat) * SampleRate), 0.13f, true);
                }

                if (cycle == 3)
                {
                    var wb1 = MakeWoodblock(760f);
                    MixInto(data, wb1, Mathf.RoundToInt((barStart + 1f * beat) * SampleRate), 0.05f, true);
                    var wb2 = MakeWoodblock(920f);
                    MixInto(data, wb2, Mathf.RoundToInt((barStart + 3f * beat) * SampleRate), 0.045f, true);
                }

                if (cycle == 3 && (phraseBar == 3 || phraseBar == 7))
                {
                    var ch1 = MakeBellTone(0.9f, NoteHz(84f), 0.05f, 4f);
                    MixInto(data, ch1, Mathf.RoundToInt(barStart * SampleRate), 1f, true);
                    var ch2 = MakeBellTone(0.9f, NoteHz(88f), 0.045f, 4f);
                    MixInto(data, ch2, Mathf.RoundToInt((barStart + 1.5f * beat) * SampleRate), 1f, true);
                    var ch3 = MakeBellTone(0.9f, NoteHz(91f), 0.045f, 4f);
                    MixInto(data, ch3, Mathf.RoundToInt((barStart + 3f * beat) * SampleRate), 1f, true);
                }
            }

            return data;
        }
    }
}
