using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;

namespace DominoRush.Core.Audio
{
    public sealed class PrototypeAudio : MonoBehaviour
    {
        private const int SampleRate = 44100;

        private enum ClipKind
        {
            ClackWood,
            ClackStone,
            ClackCandy,
            Coin,
            Card,
            Shield,
            Raid,
            Wreck,
            Jackpot,
            Upgrade,
            Error,
        }

        private readonly Dictionary<ClipKind, AudioClip> clips = new Dictionary<ClipKind, AudioClip>();
        private AudioSource[] pool;
        private int next;

        public void Initialize()
        {
            pool = new AudioSource[10];
            for (var i = 0; i < pool.Length; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                pool[i] = source;
            }

            clips[ClipKind.ClackWood] = Build("clack_wood", ClipKind.ClackWood, 0.09f);
            clips[ClipKind.ClackStone] = Build("clack_stone", ClipKind.ClackStone, 0.08f);
            clips[ClipKind.ClackCandy] = Build("clack_candy", ClipKind.ClackCandy, 0.1f);
            clips[ClipKind.Coin] = Build("coin", ClipKind.Coin, 0.28f);
            clips[ClipKind.Card] = Build("card", ClipKind.Card, 0.22f);
            clips[ClipKind.Shield] = Build("shield", ClipKind.Shield, 0.4f);
            clips[ClipKind.Raid] = Build("raid", ClipKind.Raid, 0.45f);
            clips[ClipKind.Wreck] = Build("wreck", ClipKind.Wreck, 0.35f);
            clips[ClipKind.Jackpot] = Build("jackpot", ClipKind.Jackpot, 0.9f);
            clips[ClipKind.Upgrade] = Build("upgrade", ClipKind.Upgrade, 0.45f);
            clips[ClipKind.Error] = Build("error", ClipKind.Error, 0.18f);
        }

        private void Update()
        {
            AudioListener.volume = AccessibilitySettings.AudioEnabled ? Mathf.Clamp01(AccessibilitySettings.MasterVolume) : 0f;
        }

        public void PlayClack(int chainIndex, string material)
        {
            var kind = material == "stone" ? ClipKind.ClackStone : (material == "candy" ? ClipKind.ClackCandy : ClipKind.ClackWood);
            var ladder = Mathf.Clamp01(chainIndex / 40f);
            Play(kind, 0.92f + (ladder * 0.95f), 0.55f - (ladder * 0.2f));
        }

        public void PlayCoin() { Play(ClipKind.Coin, 1f + UnityEngine.Random.Range(-0.03f, 0.03f), 0.65f); }
        public void PlayCard() { Play(ClipKind.Card, 1f, 0.6f); }
        public void PlayShield() { Play(ClipKind.Shield, 1f, 0.6f); }
        public void PlayRaid() { Play(ClipKind.Raid, 1f, 0.7f); }
        public void PlayWreck() { Play(ClipKind.Wreck, 1f, 0.75f); }
        public void PlayJackpot() { Play(ClipKind.Jackpot, 1f, 0.8f); }
        public void PlayUpgrade() { Play(ClipKind.Upgrade, 1f, 0.65f); }
        public void PlayError() { Play(ClipKind.Error, 1f, 0.5f); }

        private void Play(ClipKind kind, float pitch, float volume)
        {
            if (!AccessibilitySettings.AudioEnabled || pool == null || !clips.ContainsKey(kind)) return;
            var source = pool[next];
            next = (next + 1) % pool.Length;
            source.Stop();
            source.pitch = pitch;
            source.volume = Mathf.Clamp01(volume * AccessibilitySettings.MasterVolume);
            source.clip = clips[kind];
            source.Play();
        }

        private static AudioClip Build(string name, ClipKind kind, float duration)
        {
            var samples = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            var data = new float[samples];
            uint noise = 0x1234567u ^ (uint)((int)kind * 2654435761u);
            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)SampleRate;
                var x = t / duration;
                data[i] = Sample(kind, t, x, duration, ref noise) * 0.65f;
            }

            var clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static float NextNoise(ref uint state)
        {
            unchecked
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return ((state & 0xFFFF) / 32768f) - 1f;
            }
        }

        private static float Sample(ClipKind kind, float t, float x, float duration, ref uint noise)
        {
            var envelope = Mathf.Pow(1f - Mathf.Clamp01(x), 2f);
            var n = NextNoise(ref noise);
            switch (kind)
            {
                case ClipKind.ClackWood:
                    return ((n * 0.5f) + Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.5f) * envelope;
                case ClipKind.ClackStone:
                    return ((n * 0.7f) + Mathf.Sin(2f * Mathf.PI * 170f * t) * 0.6f) * envelope;
                case ClipKind.ClackCandy:
                    return ((n * 0.35f) + Mathf.Sin(2f * Mathf.PI * 760f * t) * 0.6f) * envelope;
                case ClipKind.Coin:
                    return (Mathf.Sin(2f * Mathf.PI * 1320f * t) + Mathf.Sin(2f * Mathf.PI * 1760f * t) * 0.6f) * envelope;
                case ClipKind.Card:
                    return (n * 0.5f + Mathf.Sin(2f * Mathf.PI * (300f + 900f * x) * t) * 0.5f) * envelope;
                case ClipKind.Shield:
                    return Mathf.Sin(2f * Mathf.PI * (520f + 260f * Mathf.Sin(x * Mathf.PI)) * t) * envelope;
                case ClipKind.Raid:
                    return (n * 0.6f + Mathf.Sin(2f * Mathf.PI * (220f + 700f * x) * t) * 0.4f) * envelope;
                case ClipKind.Wreck:
                    return (n * 0.4f + Mathf.Sin(2f * Mathf.PI * (90f - 40f * x) * t) * 0.8f) * envelope;
                case ClipKind.Jackpot:
                {
                    var note = new[] { 523.25f, 659.25f, 783.99f, 1046.5f };
                    var idx = Mathf.Min(note.Length - 1, (int)(x * note.Length));
                    var local = (x * note.Length) - idx;
                    return Mathf.Sin(2f * Mathf.PI * note[idx] * t) * Mathf.Pow(1f - local, 1.5f);
                }
                case ClipKind.Upgrade:
                    return (Mathf.Sin(2f * Mathf.PI * (392f + 392f * x) * t) * 0.6f + n * 0.15f) * envelope;
                default:
                    return Mathf.Sin(2f * Mathf.PI * 180f * t) * envelope;
            }
        }
    }
}
