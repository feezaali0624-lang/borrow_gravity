using System.Collections.Generic;
using UnityEngine;

namespace BorrowGravity.Chapter2
{
    public enum Ch2Sound { RifleShot, EnemyShot, CaptainShot, Charge, ImpactWall, ImpactBot, MagOut, MagIn, Bolt, Step, Land, Empty, Explosion, Glass, Splash, Pour }

    /// <summary>Local weapon and movement cues, plus positional effects in the station.</summary>
    public static class Ch2Audio
    {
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
            var clip = set[rng.Next(set.Length)];
            if (clip != null) ui.PlayOneShot(clip, volume * Volume);
        }

        public static void PlayAt(Ch2Sound id, Vector3 at, float volume = 1f, float maxDistance = 45f)
        {
            var set = Get(id);
            var clip = set[rng.Next(set.Length)];
            if (clip == null) return;
            var go = new GameObject("Ch2Sound");
            go.transform.position = at;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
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
            if (clips.TryGetValue(id, out var set) && set[0] != null) return set;
            int variants = id == Ch2Sound.RifleShot || id == Ch2Sound.Step || id == Ch2Sound.ImpactWall ? 3 : 2;
            set = new AudioClip[variants];
            for (int v = 0; v < variants; v++) set[v] = Resources.Load<AudioClip>($"OrbitAudio/{id}{v + 1}");
            clips[id] = set;
            return set;
        }
    }
}
