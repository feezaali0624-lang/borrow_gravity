using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    public enum Ch2Sound { RifleShot, EnemyShot, CaptainShot, Charge, ImpactWall, ImpactBot, MagOut, MagIn, Bolt, Step, Land, Empty, Explosion, Glass }

    /// <summary>
    /// Synthesised weapon sounds for the station fight (no audio files needed). Each sound is a few layered
    /// voices: a transient crack, a body tone with a falling pitch, and a noise tail. Enemy sounds play in 3D
    /// at the robot, so you can hear where the shot came from.
    /// </summary>
    public static class Ch2Audio
    {
        const int Rate = 44100;
        static readonly Dictionary<Ch2Sound, AudioClip[]> clips = new Dictionary<Ch2Sound, AudioClip[]>();
        static AudioSource ui;
        static readonly System.Random rng = new System.Random(11);

        static float Volume => SoundSettings.Master * SoundSettings.Effects;

        public static void Play(Ch2Sound id, float volume = 1f)
        {
            if (ui == null)
            {
                var host = new GameObject("Ch2Audio");
                ui = host.AddComponent<AudioSource>();
                ui.playOnAwake = false;
                ui.spatialBlend = 0f;
            }
            var set = Get(id);
            ui.pitch = 1f + ((float)rng.NextDouble() - 0.5f) * 0.06f;
            ui.PlayOneShot(set[rng.Next(set.Length)], volume * Volume);
        }

        public static void PlayAt(Ch2Sound id, Vector3 at, float volume = 1f, float maxDistance = 45f)
        {
            var go = new GameObject("Ch2Sound");
            go.transform.position = at;
            var src = go.AddComponent<AudioSource>();
            var set = Get(id);
            src.clip = set[rng.Next(set.Length)];
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 2f;
            src.maxDistance = maxDistance;
            src.dopplerLevel = 0f;
            src.volume = volume * Volume;
            src.pitch = 1f + ((float)rng.NextDouble() - 0.5f) * 0.08f;
            src.Play();
            Object.Destroy(go, src.clip.length / src.pitch + 0.1f);
        }

        static AudioClip[] Get(Ch2Sound id)
        {
            if (clips.TryGetValue(id, out var set)) return set;
            int variants = id == Ch2Sound.RifleShot || id == Ch2Sound.Step || id == Ch2Sound.ImpactWall ? 3 : 2;
            set = new AudioClip[variants];
            for (int v = 0; v < variants; v++) set[v] = Make(id, v);
            clips[id] = set;
            return set;
        }

        static AudioClip Make(Ch2Sound id, int variant)
        {
            var r = new System.Random(1000 + (int)id * 17 + variant);
            float Noise() => (float)r.NextDouble() * 2f - 1f;
            float len = id switch
            {
                Ch2Sound.RifleShot => 0.42f, Ch2Sound.EnemyShot => 0.5f, Ch2Sound.CaptainShot => 0.8f,
                Ch2Sound.Charge => 0.55f, Ch2Sound.ImpactWall => 0.22f, Ch2Sound.ImpactBot => 0.25f,
                Ch2Sound.MagOut => 0.16f, Ch2Sound.MagIn => 0.2f, Ch2Sound.Bolt => 0.26f,
                Ch2Sound.Step => 0.14f, Ch2Sound.Land => 0.25f, Ch2Sound.Explosion => 1.8f, Ch2Sound.Glass => 1.3f, _ => 0.1f
            };
            int n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            float phase = 0f, phase2 = 0f, lp = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            float detune = 1f + variant * 0.035f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float k = t / len;
                float s = 0f;
                float noise = Noise();
                switch (id)
                {
                    case Ch2Sound.RifleShot:
                    {
                        // crack (bright noise, 8 ms) + energy zap sweeping down + low thump + filtered tail
                        float crack = noise * Mathf.Exp(-t * 520f);
                        float f = Mathf.Lerp(1900f, 140f, Mathf.Pow(k, 0.35f)) * detune;
                        phase += f / Rate;
                        float zap = (Mathf.Repeat(phase, 1f) * 2f - 1f) * Mathf.Exp(-t * 26f) * 0.45f;
                        phase2 += Mathf.Lerp(95f, 48f, k) / Rate;
                        float thump = Mathf.Sin(phase2 * Mathf.PI * 2f) * Mathf.Exp(-t * 22f) * 0.9f;
                        lp += (noise - lp) * 0.08f;
                        float tail = lp * Mathf.Exp(-t * 9f) * 0.8f;
                        s = crack * 0.9f + zap + thump + tail;
                        break;
                    }
                    case Ch2Sound.EnemyShot:
                    case Ch2Sound.CaptainShot:
                    {
                        bool big = id == Ch2Sound.CaptainShot;
                        float f = Mathf.Lerp(big ? 900f : 1400f, big ? 70f : 120f, Mathf.Pow(k, 0.5f)) * detune;
                        phase += f / Rate;
                        float body = Mathf.Sin(phase * Mathf.PI * 2f) * 0.6f + (Mathf.Repeat(phase, 1f) * 2f - 1f) * 0.25f;
                        phase2 += (f * 0.5f + 30f * Mathf.Sin(t * 90f)) / Rate;
                        float sub = Mathf.Sin(phase2 * Mathf.PI * 2f) * (big ? 0.7f : 0.35f);
                        lp += (noise - lp) * 0.15f;
                        s = (body + sub) * Mathf.Exp(-t * (big ? 5.5f : 8f)) + lp * Mathf.Exp(-t * 30f) * 0.6f;
                        break;
                    }
                    case Ch2Sound.Charge:
                    {
                        float f = Mathf.Lerp(220f, 1300f, k * k);
                        phase += f / Rate;
                        float env = Mathf.SmoothStep(0f, 1f, k / 0.85f) * (k > 0.92f ? (1f - k) / 0.08f : 1f);
                        s = (Mathf.Sin(phase * Mathf.PI * 2f) * 0.5f + Mathf.Sin(phase * Mathf.PI * 4.02f) * 0.2f) * env * 0.55f;
                        break;
                    }
                    case Ch2Sound.ImpactWall:
                    case Ch2Sound.ImpactBot:
                    {
                        bool bot = id == Ch2Sound.ImpactBot;
                        hp = 0.85f * (hp + noise - prev); prev = noise;
                        float sizzle = hp * Mathf.Exp(-t * (bot ? 18f : 28f)) * 0.7f;
                        phase += (bot ? 2600f : 1800f) * detune / Rate;
                        float ping = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Exp(-t * (bot ? 30f : 60f)) * (bot ? 0.5f : 0.2f);
                        phase2 += 110f / Rate;
                        float knock = Mathf.Sin(phase2 * Mathf.PI * 2f) * Mathf.Exp(-t * 45f) * 0.5f;
                        s = sizzle + ping + knock;
                        break;
                    }
                    case Ch2Sound.MagOut:
                    case Ch2Sound.MagIn:
                    case Ch2Sound.Bolt:
                    case Ch2Sound.Empty:
                    {
                        // metallic clicks: two short resonant transients
                        float t2 = t - (id == Ch2Sound.Bolt ? 0.09f : id == Ch2Sound.MagIn ? 0.05f : 0.03f);
                        float click(float tt, float f) => tt < 0f ? 0f : Mathf.Sin(tt * f * Mathf.PI * 2f) * Mathf.Exp(-tt * 140f);
                        hp = 0.7f * (hp + noise - prev); prev = noise;
                        float f1 = id == Ch2Sound.MagIn ? 1650f : id == Ch2Sound.Bolt ? 1250f : 2100f;
                        s = click(t, f1 * detune) * 0.7f + click(t2, f1 * 1.37f) * 0.6f + hp * Mathf.Exp(-t * 90f) * 0.4f;
                        if (id == Ch2Sound.Empty) s *= 0.5f;
                        break;
                    }
                    case Ch2Sound.Explosion:
                    {
                        // sharp crack, deep boom dropping in pitch, rumbling filtered noise, and metal debris ticks
                        float crack = noise * Mathf.Exp(-t * 90f);
                        phase += Mathf.Lerp(70f, 28f, Mathf.Sqrt(k)) / Rate;
                        float boom = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Exp(-t * 3.2f);
                        lp += (noise - lp) * 0.035f;
                        lp2 += (lp - lp2) * 0.12f;
                        float rumble = lp2 * 6f * Mathf.Exp(-t * 2.2f);
                        hp = 0.8f * (hp + noise - prev); prev = noise;
                        float ticks = (r.NextDouble() < 0.0009 * Mathf.Exp(-t * 2f) ? 1f : 0f) * 0.6f;
                        lp += ticks;
                        s = crack * 0.8f + boom * 1.1f + rumble + hp * Mathf.Exp(-t * 14f) * 0.35f;
                        break;
                    }
                    case Ch2Sound.Glass:
                    {
                        // shatter: a hard crack, a bright noise burst, then many tiny tinkles of falling shards
                        float crack = noise * Mathf.Exp(-t * 60f);
                        hp = 0.92f * (hp + noise - prev); prev = noise;
                        float hiss = hp * Mathf.Exp(-t * 7f) * 0.5f;
                        if (r.NextDouble() < 0.004 * Mathf.Exp(-t * 2.4f)) { phase = 0f; phase2 = 2600f + (float)r.NextDouble() * 4200f; lp2 = 0.25f + (float)r.NextDouble() * 0.35f; }
                        phase += phase2 / Rate;
                        lp2 *= 0.9993f;
                        float tinkle = Mathf.Sin(phase * Mathf.PI * 2f) * lp2;
                        s = crack * 0.9f + hiss + tinkle;
                        break;
                    }
                    case Ch2Sound.Step:
                    case Ch2Sound.Land:
                    {
                        bool land = id == Ch2Sound.Land;
                        lp += (noise - lp) * (land ? 0.05f : 0.09f);
                        lp2 += (lp - lp2) * 0.3f;
                        phase += (land ? 60f : 85f) * detune / Rate;
                        float thud = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Exp(-t * (land ? 18f : 35f));
                        hp = 0.6f * (hp + noise - prev); prev = noise;
                        float clank = hp * Mathf.Exp(-t * 120f) * 0.25f;
                        s = (lp2 * 2.2f + thud * 0.6f) * Mathf.Exp(-t * (land ? 12f : 28f)) + clank;
                        s *= land ? 0.9f : 0.45f;
                        break;
                    }
                }
                // tiny fade-in/out to avoid clicks
                float edge = Mathf.Min(1f, i / 30f) * Mathf.Min(1f, (n - i) / 200f);
                data[i] = Mathf.Clamp(s * edge, -1f, 1f);
            }
            var clip = AudioClip.Create(id + "_" + variant, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
