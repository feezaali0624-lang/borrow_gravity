using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Weapon effects for the station fight, all built at runtime (no assets needed):
    /// glowing bolts that travel, muzzle flashes, impact sparks with a hot light, and small scorch marks.
    /// Colours above 1 are pushed through the material tint so they bloom.
    /// </summary>
    public static class Ch2Fx
    {
        static Texture2D soft, streak, sharp;
        static Material additive;

        /// <summary>Round soft dot, used for flashes, glows and sparks.</summary>
        public static Texture2D Soft
        {
            get
            {
                if (soft != null) return soft;
                const int n = 64;
                soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    soft.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
                soft.Apply();
                return soft;
            }
        }

        /// <summary>Hard-edged bar for the bright core of a bolt: crisp sides, short tapered ends.</summary>
        public static Texture2D Sharp
        {
            get
            {
                if (sharp != null) return sharp;
                const int w = 64, h = 32;
                sharp = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                    float u = Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                    float body = 1f - Mathf.SmoothStep(0.55f, 0.75f, v);
                    float ends = Mathf.Clamp01((1f - u) / 0.15f);
                    sharp.SetPixel(x, y, new Color(1f, 1f, 1f, body * ends));
                }
                sharp.Apply();
                return sharp;
            }
        }

        /// <summary>Horizontal glow bar (bright core, soft edges), for bolts and beams.</summary>
        public static Texture2D Streak
        {
            get
            {
                if (streak != null) return streak;
                const int w = 64, h = 32;
                streak = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                    float u = Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                    float core = Mathf.Clamp01(1f - v / 0.28f);
                    float glow = Mathf.Pow(Mathf.Clamp01(1f - v), 2.2f) * 0.55f;
                    float ends = Mathf.Clamp01((1f - u) / 0.35f);
                    float a = Mathf.Clamp01(core + glow) * ends;
                    float white = core * 0.85f;
                    streak.SetPixel(x, y, new Color(1f, 1f - white * 0f, 1f, a));
                }
                streak.Apply();
                return streak;
            }
        }

        static Shader AdditiveShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Sprites/Default");
            return s;
        }

        /// <summary>A new material instance that glows (HDR tint) with the given texture.</summary>
        public static Material Glow(Texture tex, Color color, float intensity)
        {
            var m = new Material(AdditiveShader()) { hideFlags = HideFlags.HideAndDontSave };
            if (m.HasProperty("_Surface"))
            {
                // URP particles unlit: transparent + additive blend
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.EnableKeyword("_BLENDMODE_ADD");
                m.renderQueue = 3100;
            }
            var c = new Color(color.r * intensity, color.g * intensity, color.b * intensity, color.a);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        // Reuse the small fixed palette of combat effects. Console screens need their own mutable materials.
        static readonly System.Collections.Generic.Dictionary<(Texture, Color, float), Material> combatMaterials = new();

        internal static Material CombatGlow(Texture texture, Color color, float intensity)
        {
            var key = (texture, color, intensity);
            if (!combatMaterials.TryGetValue(key, out var material) || material == null)
                combatMaterials[key] = material = Glow(texture, color, intensity);
            return material;
        }

        static Material Additive => additive != null ? additive : additive = Glow(Soft, Color.white, 1f);

        // ---------------------------------------------------------------- bolts

        /// <summary>
        /// Fires a visible bolt from <paramref name="from"/> to <paramref name="to"/>. If <paramref name="onArrive"/> is
        /// given the bolt is a real projectile: it checks for hits along the way and calls back with what it hit.
        /// </summary>
        public static Ch2Bolt Bolt(Vector3 from, Vector3 to, Color color, float speed, float length, float width,
            System.Action<RaycastHit?, Vector3> onArrive = null, Transform ignore = null)
        {
            var go = new GameObject("Bolt");
            var bolt = go.AddComponent<Ch2Bolt>();
            bolt.Init(from, to, color, speed, length, width, onArrive, ignore);
            return bolt;
        }

        // ---------------------------------------------------------------- muzzle flash

        public static void MuzzleFlash(Transform at, Vector3 forward, Color color, float size, bool viewmodel)
        {
            var go = new GameObject("MuzzleFlash");
            go.transform.SetParent(at, false);
            go.layer = at.gameObject.layer;
            var flash = go.AddComponent<Ch2Flash>();
            flash.Init(forward, color, size, viewmodel);
        }

        // ---------------------------------------------------------------- impact

        public static void Impact(Vector3 point, Vector3 normal, Color color, bool flesh, float scale = 1f)
        {
            var go = new GameObject("Impact");
            go.transform.position = point + normal * 0.02f;
            go.transform.rotation = Quaternion.LookRotation(normal);

            // sparks: stretched, fast, falling
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * scale, 7.5f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f * scale, 0.05f * scale);
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, color);
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.maxParticles = 64;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(flesh ? 10 : 16), (short)(flesh ? 16 : 24)) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 0.02f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color * 0.5f, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.045f;
            r.lengthScale = 2.5f;
            r.sharedMaterial = CombatGlow(Soft, Color.white, 3.2f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();

            // a hot core flash + light that dies quickly
            var flash = new GameObject("ImpactFlash");
            flash.transform.SetParent(go.transform, false);
            flash.AddComponent<Ch2Flash>().Init(normal, color, 0.38f * scale, false, 0.09f, true);

            // a dark scorch mark on walls (not on robots)
            if (!flesh)
            {
                var scorch = GameObject.CreatePrimitive(PrimitiveType.Quad);
                scorch.GetComponent<Collider>().enabled = false;
                Object.Destroy(scorch.GetComponent<Collider>());
                scorch.name = "Scorch";
                scorch.transform.SetPositionAndRotation(point + normal * 0.012f, Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
                scorch.transform.localScale = Vector3.one * Random.Range(0.12f, 0.2f) * scale;
                var sr = scorch.GetComponent<MeshRenderer>();
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.sharedMaterial = ScorchMat;
                scorch.AddComponent<Ch2Fade>().life = 6f;
            }
        }

        static Texture2D wave;
        static Material smoke;

        // One expanding, camera-facing rim followed by a slower plume. Alpha blending
        // lets the dust read against bright walls where additive fire disappears.
        public static void Burst(Vector3 point, float scale, Color tint, bool dust = true)
        {
            if (wave == null)
            {
                const int n = 128;
                wave = new Texture2D(n, n, TextureFormat.RGBA32, true)
                    { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x - 63.5f, y - 63.5f).magnitude / 64f;
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.89f) / (d < 0.89f ? 0.18f : 0.05f));
                    wave.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
                wave.Apply(true, true);
            }
            Puff(point, scale, tint, true);
            if (dust) Smoke(point, scale);
        }

        public static void Smoke(Vector3 point, float scale)
        {
            if (smoke == null)
            {
                smoke = new Material(ScorchMat) { hideFlags = HideFlags.HideAndDontSave };
                if (smoke.HasProperty("_BaseColor")) smoke.SetColor("_BaseColor", Color.white);
                if (smoke.HasProperty("_Color")) smoke.SetColor("_Color", Color.white);
            }
            Puff(point, scale, new Color(0.16f, 0.18f, 0.22f, 0.64f), false);
        }

        static void Puff(Vector3 point, float scale, Color tint, bool ring)
        {
            var go = new GameObject(ring ? "Blast rim" : "Damage smoke");
            go.transform.position = point;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.05f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = ring ? 0.23f : 1.15f;
            main.startSpeed = ring ? 0f : 0.55f * scale;
            main.gravityModifier = ring ? 0f : -0.13f;
            main.startSize = (ring ? 3.6f : 1.9f) * scale;
            main.startColor = tint;
            main.maxParticles = ring ? 1 : 7;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)main.maxParticles) });
            var shape = ps.shape;
            shape.enabled = !ring;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.17f * scale;
            var growth = ps.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(
                new Keyframe(0, 0.18f, 0, ring ? 2.3f : 1.1f), new Keyframe(1, 1)));
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(ring ? 1 : 0, 0), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ring ? CombatGlow(wave, Color.white, 2f) : smoke;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>Robot death: white flash, rolling fireball turning to smoke, sparks, flung debris, a big light.</summary>
        public static void Explosion(Vector3 point, float scale, Material debrisMaterial = null)
        {
            Burst(point, scale, new Color(1f, 0.53f, 0.14f));
            var go = new GameObject("Explosion");
            go.transform.position = point;

            // fireball: soft blobs that swell, rise and cool from yellow-white to dark smoke
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * scale, 2.6f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f * scale, 1.5f * scale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14, 20) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f * scale;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.5f, 0.12f), 0.18f),
                              new GradientColorKey(new Color(0.45f, 0.12f, 0.04f), 0.45f), new GradientColorKey(new Color(0.05f, 0.05f, 0.06f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1.5f)));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = CombatGlow(Soft, Color.white, 3.4f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.Distance;
            ps.Play();

            var flash = new GameObject("ExplosionFlash");
            flash.transform.SetParent(go.transform, false);
            flash.AddComponent<Ch2Flash>().Init(Vector3.up, new Color(1f, 0.6f, 0.25f), 1.4f * scale, false, 0.16f, true);
            var light = flash.GetComponent<Light>();
            if (light != null) { light.range = 9f * scale; light.intensity = 9f; }

            Impact(point, Vector3.up, new Color(1f, 0.6f, 0.2f), true, 2.2f * scale);

            // debris: a few dark chunks with real physics
            for (int i = 0; i < 7; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Debris";
                chunk.layer = 2; // ignore raycast: never blocks shots or the player's ground checks
                chunk.transform.position = point + Random.insideUnitSphere * 0.3f * scale;
                chunk.transform.rotation = Random.rotation;
                chunk.transform.localScale = new Vector3(Random.Range(0.06f, 0.18f), Random.Range(0.04f, 0.12f), Random.Range(0.06f, 0.2f)) * scale;
                var mr = chunk.GetComponent<MeshRenderer>();
                if (debrisMaterial != null) mr.sharedMaterial = debrisMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var body = chunk.AddComponent<Rigidbody>();
                body.mass = 0.2f;
                body.linearVelocity = (Random.onUnitSphere + Vector3.up * 1.2f).normalized * Random.Range(3f, 7.5f) * scale;
                body.angularVelocity = Random.insideUnitSphere * 18f;
                chunk.AddComponent<Ch2Fade>().life = Random.Range(2.5f, 4f);
            }
        }

        static Material scorchMat;
        static Material ScorchMat
        {
            get
            {
                if (scorchMat != null) return scorchMat;
                var s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                scorchMat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                if (scorchMat.HasProperty("_Surface"))
                {
                    scorchMat.SetFloat("_Surface", 1f);
                    scorchMat.SetFloat("_Blend", 0f);
                    scorchMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    scorchMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    scorchMat.SetInt("_ZWrite", 0);
                    scorchMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    scorchMat.renderQueue = 3000;
                }
                var c = new Color(0.02f, 0.02f, 0.025f, 0.8f);
                if (scorchMat.HasProperty("_BaseMap")) scorchMat.SetTexture("_BaseMap", Soft);
                if (scorchMat.HasProperty("_MainTex")) scorchMat.SetTexture("_MainTex", Soft);
                if (scorchMat.HasProperty("_BaseColor")) scorchMat.SetColor("_BaseColor", c);
                if (scorchMat.HasProperty("_Color")) scorchMat.SetColor("_Color", c);
                return scorchMat;
            }
        }

        /// <summary>Camera-facing quad with a soft glow texture.</summary>
        public static MeshRenderer GlowQuad(Transform parent, Color color, float intensity, float size, Texture tex = null, bool shared = false)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.GetComponent<Collider>().enabled = false;
            Object.Destroy(q.GetComponent<Collider>());
            q.name = "Glow";
            q.layer = parent.gameObject.layer;
            q.transform.SetParent(parent, false);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            tex = tex != null ? tex : Soft;
            r.sharedMaterial = shared ? CombatGlow(tex, color, intensity) : Glow(tex, color, intensity);
            return r;
        }
    }

    /// <summary>A travelling glowing bolt: hot core streak + soft halo + a small moving light.</summary>
    public class Ch2Bolt : MonoBehaviour
    {
        Vector3 start, end, dir;
        float speed, length, travelled, total, width;
        System.Action<RaycastHit?, Vector3> onArrive;
        Transform ignore;
        LineRenderer core, halo;
        Light glow;
        bool done;
        readonly RaycastHit[] hits = new RaycastHit[8];

        public void Init(Vector3 from, Vector3 to, Color color, float speed, float length, float width,
            System.Action<RaycastHit?, Vector3> onArrive, Transform ignore)
        {
            start = from; end = to; this.speed = speed; this.length = length; this.width = width;
            this.onArrive = onArrive; this.ignore = ignore;
            dir = (to - from).normalized;
            total = Vector3.Distance(from, to);
            // crisp: a hard-edged white-hot core and a thin, faint halo (a wide soft one read as blurry)
            core = Line("Core", Ch2Fx.CombatGlow(Ch2Fx.Sharp, Color.Lerp(color, Color.white, 0.7f), 5f), width);
            halo = Line("Halo", Ch2Fx.CombatGlow(Ch2Fx.Streak, color, 1.1f), width * 2.4f);
            glow = gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = color;
            glow.range = 3.2f;
            glow.intensity = 2.2f;
            glow.shadows = LightShadows.None;
            transform.position = from;
            Place();
        }

        LineRenderer Line(string name, Material m, float w)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.sharedMaterial = m;
            lr.textureMode = LineTextureMode.Stretch;
            lr.widthMultiplier = w;
            lr.alignment = LineAlignment.View;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        void Place()
        {
            Vector3 head = start + dir * Mathf.Min(travelled, total);
            Vector3 tail = start + dir * Mathf.Max(0f, Mathf.Min(travelled, total) - length);
            core.SetPosition(0, tail); core.SetPosition(1, head);
            halo.SetPosition(0, tail); halo.SetPosition(1, head);
            transform.position = head;
        }

        void Update()
        {
            if (done)
            {
                // tail catches up with the head, then it's gone
                travelled += speed * Time.deltaTime;
                float left = Mathf.Clamp01((total - (travelled - length)) / length);
                core.widthMultiplier = width * left;
                halo.widthMultiplier = width * 2.4f * left;
                glow.intensity = 2.2f * left;
                Place();
                if (left <= 0f) Destroy(gameObject);
                return;
            }
            float step = speed * Time.deltaTime;
            if (onArrive != null)
            {
                Vector3 from = start + dir * travelled;
                int n = Physics.RaycastNonAlloc(from, dir, hits, Mathf.Min(step, total - travelled + 0.05f), ~(1 << 2), QueryTriggerInteraction.Ignore);
                float best = float.MaxValue; int bi = -1;
                for (int i = 0; i < n; i++)
                {
                    if (ignore != null && hits[i].collider.transform.IsChildOf(ignore)) continue;
                    if (hits[i].distance < best) { best = hits[i].distance; bi = i; }
                }
                if (bi >= 0)
                {
                    total = travelled + best;
                    travelled = total;
                    end = hits[bi].point;
                    done = true;
                    var hit = hits[bi];
                    onArrive(hit, end);
                    Place();
                    return;
                }
            }
            travelled += step;
            if (travelled >= total)
            {
                travelled = total;
                done = true;
                onArrive?.Invoke(null, end);
            }
            Place();
        }
    }

    /// <summary>Muzzle / impact flash: a bright star + glow that pops and fades, with a short light.</summary>
    public class Ch2Flash : MonoBehaviour
    {
        float life = 0.055f, age, size;
        Light lightSource;
        Transform star, glow;
        Vector3 starScale, glowScale;
        Renderer[] renderers;

        public void Init(Vector3 forward, Color color, float size, bool viewmodel, float life = 0.055f, bool bigLight = false)
        {
            this.life = life;
            this.size = size;
            transform.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(0, 0, Random.Range(0f, 360f));
            var g = Ch2Fx.GlowQuad(transform, color, 3f, size * 2.2f, shared: true);
            glow = g.transform;
            var s = Ch2Fx.GlowQuad(transform, Color.Lerp(color, Color.white, 0.5f), 5f, size, Ch2Fx.Streak, shared: true);
            star = s.transform;
            star.localScale = new Vector3(size * 2.4f, size * 0.55f, 1f);
            // second spike, crossed
            var s2 = Ch2Fx.GlowQuad(star, Color.Lerp(color, Color.white, 0.5f), 4f, 1f, Ch2Fx.Streak, shared: true);
            s2.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            s2.transform.localScale = new Vector3(0.6f, 1f, 1f);
            starScale = star.localScale;
            glowScale = glow.localScale;
            renderers = GetComponentsInChildren<Renderer>();
            if (viewmodel)
                foreach (var r in renderers) r.gameObject.layer = gameObject.layer;
            lightSource = gameObject.AddComponent<Light>();
            lightSource.type = LightType.Point;
            lightSource.color = color;
            lightSource.range = bigLight ? 3.5f : 6f;
            lightSource.intensity = bigLight ? 4f : 7f;
            lightSource.shadows = LightShadows.None;
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / life);
            float fade = 1f - k;
            star.localScale = starScale * (0.7f + 0.6f * k);
            glow.localScale = glowScale * (0.8f + 0.4f * k);
            // face the camera on the glow; the star keeps the barrel axis roll
            var cam = Camera.main;
            if (cam != null) glow.rotation = Quaternion.LookRotation(glow.position - cam.transform.position);
            if (lightSource != null) lightSource.intensity *= fade;
            foreach (var r in renderers) r.enabled = fade > 0.05f;
            if (k >= 1f) Destroy(gameObject);
        }
    }

    /// <summary>Fades a scorch mark out and removes it.</summary>
    public class Ch2Fade : MonoBehaviour
    {
        public float life = 5f;
        float age;
        Vector3 scale;
        void Start() => scale = transform.localScale;
        void Update()
        {
            age += Time.deltaTime;
            if (age > life - 1f) transform.localScale = scale * Mathf.Clamp01(life - age);
            if (age >= life) Destroy(gameObject);
        }
    }
}
