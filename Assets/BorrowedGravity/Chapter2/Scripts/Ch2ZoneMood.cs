using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Gives every station zone its own light, per the GDD ("har zone ka apna rang"): Docking Bay blue/white,
    /// Kitchen orange/yellow, Garden Dome green/pink, Laboratory purple/white, Engine Core red/black,
    /// Control Room gold/blue. Route lights are tinted by the zone they hang in, and the ambient light and
    /// colour grade blend to the zone the player is standing in. Runtime only, so a scene rebuild keeps it.
    /// </summary>
    public sealed class Ch2ZoneMood : MonoBehaviour
    {
        // west edge of each zone along the station's x axis (zone 1 also covers the hangar and the tunnel)
        static readonly float[] ZoneStart = { -1000f, 40f, 86f, 121f, 168f, 207f };
        static readonly Color[] Key =
        {
            new Color(0.55f, 0.76f, 1.00f), new Color(1.00f, 0.62f, 0.26f), new Color(0.42f, 1.00f, 0.55f),
            new Color(0.72f, 0.46f, 1.00f), new Color(1.00f, 0.28f, 0.16f), new Color(1.00f, 0.79f, 0.38f),
        };
        static readonly Color[] Accent =
        {
            new Color(0.92f, 0.96f, 1.00f), new Color(1.00f, 0.86f, 0.30f), new Color(1.00f, 0.45f, 0.76f),
            new Color(0.95f, 0.93f, 1.00f), new Color(0.35f, 0.08f, 0.06f), new Color(0.35f, 0.62f, 1.00f),
        };

        public Transform player;
        ColorAdjustments grade;
        Color ambientSky, ambientEquator;
        Light sun;

        public static int ZoneAt(float x)
        {
            for (int i = ZoneStart.Length - 1; i >= 0; i--) if (x >= ZoneStart[i]) return i;
            return 0;
        }

        readonly System.Collections.Generic.List<Light> routeLights = new System.Collections.Generic.List<Light>();
        float nextShadowPick;

        void Start()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional) { sun = light; sun.intensity = 1.05f; continue; }
                if (!light.name.StartsWith("RouteLight")) continue;
                int zone = ZoneAt(light.transform.position.x);
                bool accent = Mathf.RoundToInt(light.transform.position.x / 9f) % 2 != 0;
                light.color = accent ? Color.Lerp(Key[zone], Accent[zone], 0.6f) : Key[zone];
                light.intensity = 6f;
                light.range = 16f;
                light.shadows = LightShadows.None;
                light.shadowStrength = 0.85f;
                routeLights.Add(light);
                if (zone == 0) bayLights.Add((light, light.color, light.intensity, 0f));
            }
            RetuneMaterials();

            var volume = FindFirstObjectByType<Volume>();
            if (volume != null)
            {
                var profile = volume.profile; // per-play copy, the asset is not touched
                if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
                tone.active = true;
                tone.mode.Override(TonemappingMode.ACES);
                if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
                bloom.active = true;
                bloom.threshold.Override(1.0f);
                bloom.intensity.Override(0.75f);
                bloom.scatter.Override(0.68f);
                if (!profile.TryGet(out Vignette vignette)) vignette = profile.Add<Vignette>(true);
                vignette.active = true;
                vignette.intensity.Override(0.3f);
                vignette.smoothness.Override(0.45f);
                if (!profile.TryGet(out grade)) grade = profile.Add<ColorAdjustments>(true);
                grade.active = true;
                grade.postExposure.Override(0.55f);
                grade.contrast.Override(12f);
                grade.saturation.Override(20f);
                grade.colorFilter.overrideState = true;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.16f, 0.2f);
            Apply(1f);
        }

        /// <summary>
        /// The station's materials were washed out: near-white walls lit flat, and neon strips so hot they clipped
        /// to pure white. Play-time copies get a darker, metal-panel albedo and neon in each zone's own colour.
        /// The material assets themselves are never changed.
        /// </summary>
        void RetuneMaterials()
        {
            var copies = new System.Collections.Generic.Dictionary<Material, Material>();
            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (renderer.GetComponentInParent<Ch2LaserGun>() != null || renderer.GetComponentInParent<Ch2Enemy>() != null) continue;
                var mats = renderer.sharedMaterials;
                bool changed = false;
                int zone = ZoneAt(renderer.bounds.center.x);
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    bool neon = m.IsKeywordEnabled("_EMISSION") && m.name.Contains("Neon");
                    bool bright = !m.IsKeywordEnabled("_EMISSION") && Luma(m.GetColor("_BaseColor")) > 0.62f;
                    if (!neon && !bright) continue;
                    // neon picks up the colour of the zone it sits in, so key the copy by zone too
                    var key = m;
                    if (neon)
                    {
                        string id = m.name + "#" + zone;
                        key = null;
                        foreach (var kv in copies) if (kv.Value.name == id) { key = kv.Key; break; }
                        if (key == null)
                        {
                            var copy = new Material(m) { name = id };
                            Color tint = m.name.Contains("Corridor") ? new Color(0.62f, 0.8f, 1f) : Color.Lerp(Key[zone], Color.white, 0.25f);
                            copy.SetColor("_EmissionColor", tint * 1.55f);
                            copy.SetColor("_BaseColor", tint);
                            copies[copy] = copy;
                            key = copy;
                        }
                        mats[i] = copies[key];
                        changed = true;
                        continue;
                    }
                    if (!copies.TryGetValue(m, out var dim))
                    {
                        dim = new Material(m) { name = m.name + " (dimmed)" };
                        Color c = m.GetColor("_BaseColor");
                        float k = 0.7f / Luma(c);
                        dim.SetColor("_BaseColor", new Color(c.r * k, c.g * k, c.b * k, c.a));
                        if (dim.HasProperty("_Smoothness")) dim.SetFloat("_Smoothness", Mathf.Max(dim.GetFloat("_Smoothness"), 0.45f));
                        if (dim.HasProperty("_Metallic")) dim.SetFloat("_Metallic", Mathf.Max(dim.GetFloat("_Metallic"), 0.25f));
                        copies[m] = dim;
                    }
                    mats[i] = dim;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = mats;
            }
        }

        static float Luma(Color c) => c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;

        /// <summary>Only the few lights around the player cast (soft) shadows: depth without the cost.</summary>
        // ---- Docking Bay power: red emergency light until the generator is restarted ----
        static readonly Color Emergency = new Color(1f, 0.12f, 0.07f);
        readonly System.Collections.Generic.List<(Light light, Color color, float intensity, float onAt)> bayLights
            = new System.Collections.Generic.List<(Light, Color, float, float)>();
        bool powered, restoring;
        float restoreStart;

        public void RestorePower(Vector3 from)
        {
            if (powered || restoring) return;
            restoring = true;
            restoreStart = Time.time;
            // lights switch on in a wave from the generator outwards
            for (int i = 0; i < bayLights.Count; i++)
            {
                var b = bayLights[i];
                bayLights[i] = (b.light, b.color, b.intensity, Vector3.Distance(from, b.light.transform.position) / 22f);
            }
        }

        void UpdateBayPower()
        {
            if (powered) return;
            float t = Time.time;
            bool allOn = restoring;
            foreach (var (light, color, intensity, onAt) in bayLights)
            {
                if (light == null) continue;
                float since = restoring ? t - restoreStart - onAt : -1f;
                if (since < 0f)
                {
                    allOn = false;
                    // slow emergency pulse
                    light.color = Emergency;
                    light.intensity = intensity * (0.45f + 0.12f * Mathf.Sin(t * 2.4f + light.transform.position.x * 0.3f));
                    continue;
                }
                // a few flickers, then steady
                bool flick = since < 0.3f && Mathf.Repeat(since * 23f, 1f) < 0.45f;
                light.color = color;
                light.intensity = since < 0.3f ? (flick ? intensity * 1.3f : intensity * 0.1f) : intensity;
                if (since < 0.3f) allOn = false;
            }
            if (allOn) powered = true;
        }

        float BayPower => powered ? 1f : restoring ? Mathf.Clamp01((Time.time - restoreStart) / 1.5f) : 0f;

        void PickShadowLights()
        {
            if (player == null || routeLights.Count == 0) return;
            routeLights.Sort((a, b) => (a.transform.position - player.position).sqrMagnitude
                .CompareTo((b.transform.position - player.position).sqrMagnitude));
            for (int i = 0; i < routeLights.Count; i++)
                routeLights[i].shadows = i < 4 ? LightShadows.Soft : LightShadows.None;
        }

        void LateUpdate()
        {
            UpdateBayPower();
            Apply(1f - Mathf.Exp(-2.5f * Time.deltaTime));
            if (Time.time >= nextShadowPick) { nextShadowPick = Time.time + 0.4f; PickShadowLights(); }
        }

        void Apply(float blend)
        {
            int zone = player != null ? ZoneAt(player.position.x) : 0;
            Color key = Key[zone], accent = Accent[zone];
            float level = 1f;
            if (zone == 0 && !powered)
            {
                float p = BayPower;
                key = Color.Lerp(Emergency, Key[0], p);
                accent = Color.Lerp(Emergency * 0.6f, Accent[0], p);
                level = Mathf.Lerp(0.55f, 1f, p);
            }
            ambientSky = Color.Lerp(ambientSky, (key * 0.62f + new Color(0.18f, 0.18f, 0.2f)) * level, blend);
            ambientEquator = Color.Lerp(ambientEquator, (Color.Lerp(key, accent, 0.4f) * 0.42f + new Color(0.12f, 0.12f, 0.14f)) * level, blend);
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            if (grade != null)
                grade.colorFilter.value = Color.Lerp(grade.colorFilter.value, Color.Lerp(Color.white, key, 0.16f), blend);
            if (sun != null) sun.color = Color.Lerp(sun.color, Color.Lerp(Color.white, key, 0.35f), blend);
        }
    }
}
