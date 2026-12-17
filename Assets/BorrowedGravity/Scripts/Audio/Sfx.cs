using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity
{
    public enum SfxId
    {
        Jump, Hit, Respawn, Checkpoint, GravityShift, Nullify, Release, Denied, Warning, Alarm,
        Crack, Impact, Door, Plate, Success, Tick, Creak, Spark,
        // cinematic (cutscenes)
        Whoosh, Boom, Rumble, Riser, Comms
    }

    public enum LoopId { Ambience, EngineHum, Alarm, Drone, Music }

    /// <summary>Pre-rendered one-shots and procedurally generated ambience and music.</summary>
    public static class Sfx
    {
        const int Rate = 44100;
        static readonly Dictionary<SfxId, AudioClip> clips = new Dictionary<SfxId, AudioClip>();
        static readonly Dictionary<LoopId, AudioSource> loops = new Dictionary<LoopId, AudioSource>();
        static readonly Dictionary<LoopId, float> loopBase = new Dictionary<LoopId, float>();
        static GameObject host;
        static AudioSource[] voices;
        static int nextVoice;
        static readonly Dictionary<SfxId, float> lastPlayed = new Dictionary<SfxId, float>();
        static System.Random rng = new System.Random(7);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            host = null;
            voices = null;
            loops.Clear();
            loopBase.Clear();
            lastPlayed.Clear();
        }

        static float EffectsVolume => SoundSettings.Master * SoundSettings.Effects;
        static float LoopVolume(LoopId id) => SoundSettings.Master * (id == LoopId.Music ? SoundSettings.Music : SoundSettings.Effects);

        static void EnsureHost()
        {
            if (host != null) return;
            host = new GameObject("SfxHost");
            Object.DontDestroyOnLoad(host);
            voices = new AudioSource[12];
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = host.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }
        }

        public static void Play(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (!Application.isPlaying) return;
            NetSession.ForwardSfx(id, volume, pitch);
            PlayLocal(id, volume, pitch);
        }

        public static void PlayMenu(SfxId id, float volume = 1f, float pitch = 1f)
        {
            if (Application.isPlaying && SoundSettings.MenuSounds) PlayLocal(id, volume, pitch);
        }

        static void PlayLocal(SfxId id, float volume, float pitch)
        {
            // avoid machine-gunning the same sound
            if (lastPlayed.TryGetValue(id, out float t) && Time.unscaledTime - t < 0.05f) return;
            lastPlayed[id] = Time.unscaledTime;
            EnsureHost();
            var src = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            src.pitch = pitch;
            var clip = Get(id);
            if (clip != null) src.PlayOneShot(clip, volume * EffectsVolume);
        }

        public static void SetLoop(LoopId id, bool on, float volume = 0.5f)
        {
            if (!Application.isPlaying) return;
            if (id != LoopId.Music) NetSession.ForwardLoop(id, on, volume); // each device plays its own music
            EnsureHost();
            if (!loops.TryGetValue(id, out var src) || src == null)
            {
                if (!on) return;
                src = host.AddComponent<AudioSource>();
                src.loop = true;
                src.playOnAwake = false;
                src.clip = id == LoopId.Music ? MakeMusic() : MakeLoop(id);
                loops[id] = src;
            }
            loopBase[id] = volume;
            src.volume = volume * LoopVolume(id);
            if (on && !src.isPlaying) src.Play();
            if (!on && src.isPlaying) src.Stop();
        }

        /// <summary>Settings changed: running loops follow the new levels at once.</summary>
        public static void ApplyVolumes()
        {
            foreach (var kv in loops)
                if (kv.Value != null && loopBase.TryGetValue(kv.Key, out float v)) kv.Value.volume = v * LoopVolume(kv.Key);
        }

        /// <summary>Stops the sound loops; the music keeps going across levels (see <see cref="StopMusic"/>).</summary>
        public static void StopAllLoops()
        {
            NetSession.ForwardStopLoops();
            foreach (var kv in loops) if (kv.Value != null && kv.Key != LoopId.Music) kv.Value.Stop();
        }

        /// <summary>Cutscenes have their own sound bed: no music under them.</summary>
        public static void StopMusic()
        {
            if (loops.TryGetValue(LoopId.Music, out var src) && src != null) src.Stop();
        }

        static AudioClip Get(SfxId id)
        {
            if (clips.TryGetValue(id, out var c) && c != null) return c;
            c = Resources.Load<AudioClip>("OrbitAudio/" + id);
            clips[id] = c;
            return c;
        }

        // ---------- synthesis helpers ----------

        static float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);

        static AudioClip Clip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

        static float Note(float semitonesFromA4) => 440f * Mathf.Pow(2f, semitonesFromA4 / 12f);

        /// <summary>FM bell / chime: bright at the start, mellowing as it rings.</summary>
        static void Bell(float[] d, float start, float dur, float f, float amp, float decay = 4f, float ratio = 2.0f, float index = 2.5f)
        {
            int s = (int)(start * Rate), n = (int)(dur * Rate);
            for (int i = 0; i < n && s + i < d.Length; i++)
            {
                float t = (float)i / Rate, k = (float)i / n;
                float mod = index * Mathf.Exp(-t * 6f) * Mathf.Sin(2 * Mathf.PI * f * ratio * t);
                float env = Mathf.Exp(-decay * k) * Mathf.Clamp01(i / (Rate * 0.003f)) * Mathf.Clamp01((n - i) / (Rate * 0.01f));
                d[s + i] += Mathf.Sin(2 * Mathf.PI * f * t + mod) * amp * env;
            }
        }

        /// <summary>Small room: four feedback delays mixed back in (gives every sound a soft tail).</summary>
        static void Reverb(float[] d, float mix, float feedback = 0.62f)
        {
            int[] taps = { 1307, 1637, 1811, 1931 };
            var wet = new float[d.Length];
            var line = new float[d.Length];
            foreach (int tap in taps)
            {
                System.Array.Clear(line, 0, line.Length);
                for (int i = 0; i < d.Length; i++)
                {
                    float back = i >= tap ? line[i - tap] : 0f;
                    line[i] = d[i] + back * feedback;
                    wet[i] += back;
                }
            }
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                lp += (wet[i] - lp) * 0.35f; // darker tail
                d[i] += lp * mix / taps.Length;
            }
        }

        static AudioClip MakeLoop(LoopId id)
        {
            var d = Buf(4f);
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = (float)i / Rate;
                float s;
                switch (id)
                {
                    case LoopId.Ambience:
                        lp += (Noise() - lp) * 0.01f;
                        s = lp * 2.5f + 0.25f * Mathf.Sin(2 * Mathf.PI * 55f * t) * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 0.25f * t))
                          + 0.12f * Mathf.Sin(2 * Mathf.PI * 82.5f * t);
                        break;
                    case LoopId.Drone:
                        // low cinematic bed: two slow-beating fifths and a soft filtered air
                        lp += (Noise() - lp) * 0.004f;
                        s = 0.35f * Mathf.Sin(2 * Mathf.PI * 49f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * 49.5f * t)
                          + 0.18f * Mathf.Sin(2 * Mathf.PI * 73.5f * t) * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 0.25f * t)) + lp * 3f;
                        break;
                    case LoopId.EngineHum:
                        s = 0.4f * Mathf.Sin(2 * Mathf.PI * 70f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 140f * t) * (0.7f + 0.3f * Mathf.Sin(2 * Mathf.PI * 2f * t))
                          + 0.1f * Mathf.Sin(2 * Mathf.PI * 210f * t);
                        break;
                    default: // Alarm: a smooth wailing siren (lp holds the phase here)
                    {
                        float sweep = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * t / 2f);
                        lp += 2 * Mathf.PI * Mathf.Lerp(560f, 820f, sweep) / Rate;
                        s = 0.3f * (Mathf.Sin(lp) + 0.2f * Mathf.Sin(2f * lp));
                        break;
                    }
                }
                d[i] = s;
            }
            return Seamless(d, 0.7f, "Loop_" + id);
        }

        /// <summary>
        /// Calm space music, a 32 s loop: a slow pad over Am – F – C – G, a soft bass and a gentle bell arpeggio.
        /// </summary>
        static AudioClip MakeMusic()
        {
            const float bar = 8f, length = bar * 4f;
            var d = Buf(length + 1.5f);
            // chord tones in semitones from A4; the bells play them an octave up
            int[][] chords =
            {
                new[] { -12, -9, -5, 0 },   // Am
                new[] { -16, -12, -9, -4 }, // F
                new[] { -21, -14, -9, -5 }, // C
                new[] { -14, -10, -7, -2 }, // G
            };
            int[] roots = { -24, -28, -21, -26 };
            int[] order = { 0, 1, 2, 3, 2, 1, 2, 3 };
            for (int c = 0; c < 4; c++)
            {
                float start = c * bar;
                // pad: two slightly detuned soft tones per note, swelling in and out (overlapping the next chord)
                foreach (int semi in chords[c])
                {
                    Pad(d, start, bar + 1.2f, Note(semi), 0.08f);
                    Pad(d, start, bar + 1.2f, Note(semi) * 1.004f, 0.06f);
                }
                Pad(d, start, bar + 1.2f, Note(roots[c]), 0.14f);
                // arpeggio: one note a second up and down the chord, a quieter echo an octave higher between
                for (int i = 0; i < 8; i++)
                {
                    float t = start + i;
                    Bell(d, t, 1.6f, Note(chords[c][order[i]] + 12), i == 0 ? 0.07f : 0.05f, 4f, 2f, 1.2f);
                    if (i % 2 == 0) Bell(d, t + 0.5f, 1.2f, Note(chords[c][order[(i + 3) % 8]] + 24), 0.025f, 5f, 2f, 1f);
                }
            }
            // the last chord's tail wraps onto the start, so the loop has no seam
            int n = (int)(length * Rate);
            for (int i = n; i < d.Length; i++) d[i - n] += d[i];
            System.Array.Resize(ref d, n);
            Reverb(d, 0.5f, 0.7f);
            Normalize(d, 0.6f);
            return Clip("Loop_Music", d);
        }

        static void Pad(float[] d, float start, float dur, float f, float amp)
        {
            int s = (int)(start * Rate), n = (int)(dur * Rate);
            for (int i = 0; i < n && s + i < d.Length; i++)
            {
                float t = (float)i / Rate, k = (float)i / n;
                float env = Mathf.Sin(Mathf.PI * k); // swell in, fade out
                float w = Mathf.Sin(2 * Mathf.PI * f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 2f * f * t) * (0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * 0.2f * t));
                d[s + i] += w * amp * env;
            }
        }

        /// <summary>Crossfade the ends of a loop so it repeats without a click.</summary>
        static AudioClip Seamless(float[] d, float peak, string name)
        {
            int n = d.Length, fade = Rate / 10;
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                d[i] = d[i] * k + d[n - fade + i] * (1f - k);
            }
            System.Array.Resize(ref d, n - fade);
            Normalize(d, peak);
            return Clip(name, d);
        }

        static void Normalize(float[] d, float peak)
        {
            float max = 0.0001f;
            for (int i = 0; i < d.Length; i++) max = Mathf.Max(max, Mathf.Abs(d[i]));
            float k = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }
    }
}
