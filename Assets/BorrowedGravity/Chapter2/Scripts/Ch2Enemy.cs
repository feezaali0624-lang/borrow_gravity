using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// A station opponent with a short patrol, a line-of-sight attack, and an optional code digit.
    /// </summary>
    public class Ch2Enemy : MonoBehaviour
    {
        public float maxHealth = 75f;
        public bool isCodeCarrier;
        public int codeDigit = -1;
        public event System.Action<Ch2Enemy> Died;

        public float Health { get; private set; }
        public bool Dead { get; private set; }

        Renderer[] rends;
        MaterialPropertyBlock mpb;
        float flashUntil, deathTime;
        Vector3 startScale;
        Quaternion fallFrom, fallTo;
        public int Encounter { get; private set; }
        public bool IsCaptain { get; private set; }
        Ch2Station station;
        PlayerController target;
        Transform beacon;
        LineRenderer shot, charge;
        Transform animatedBody;
        Transform[] wheels = System.Array.Empty<Transform>();
        Quaternion[] wheelRest = System.Array.Empty<Quaternion>();
        Vector3 home, patrol, lockedAim, visualRest;
        Quaternion visualRotation;
        readonly RaycastHit[] sightHits = new RaycastHit[16];
        float nextAttack, shotUntil, phaseOffset, reach, attackDamage, interval, windup, strafeSpeed, recoil, flinch, wheelAngle;
        bool drone, boss, hover, aiming;

        public void ResetHealth(float value)
        {
            maxHealth = value;
            Health = value;
            isCodeCarrier = false;
            codeDigit = -1;
        }

        public void ReplaceVisual(GameObject model, System.Func<string, Material> materialFor)
        {
            var oldColliders = GetComponentsInChildren<Collider>();
            var visual = Instantiate(model, transform, false);
            visual.name = model.name;
            var renderers = visual.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) { Destroy(visual); return; }

            foreach (var renderer in rends) renderer.enabled = false;
            foreach (var collider in oldColliders) collider.enabled = false;

            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                var materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    if (materials[index] == null) continue;
                    var material = materialFor(materials[index].name);
                    if (material != null) materials[index] = material;
                }
                renderer.sharedMaterials = materials;
            }
            float scale = 1.72f / Mathf.Max(0.1f, bounds.size.y);
            visual.transform.localScale *= scale;
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            visual.transform.position += transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            var body = gameObject.AddComponent<CapsuleCollider>();
            body.center = transform.InverseTransformPoint(transform.position + Vector3.up * 0.86f);
            var worldScale = transform.lossyScale;
            body.height = 1.72f / Mathf.Max(0.01f, Mathf.Abs(worldScale.y));
            body.radius = Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * 0.5f, 0.36f, 0.63f)
                / Mathf.Max(0.01f, Mathf.Max(Mathf.Abs(worldScale.x), Mathf.Abs(worldScale.z)));
            rends = renderers;
            animatedBody = visual.transform;
            visualRest = animatedBody.localPosition;
            visualRotation = animatedBody.localRotation;
            hover = model.name == "HoverSkimmer";
            var rollingParts = new System.Collections.Generic.List<Transform>();
            foreach (var part in visual.GetComponentsInChildren<Transform>())
                if (part.name.StartsWith("Wheel", System.StringComparison.Ordinal)) rollingParts.Add(part);
            wheels = rollingParts.ToArray();
            wheelRest = new Quaternion[wheels.Length];
            for (int i = 0; i < wheels.Length; i++) wheelRest[i] = wheels[i].localRotation;
        }

        public void Configure(Ch2Station owner, PlayerController player, int encounter, string type, bool captain)
        {
            station = owner;
            target = player;
            Encounter = encounter;
            IsCaptain = captain;
            drone = type == "drone";
            boss = type == "boss_model";
            home = transform.position;
            patrol = home;
            phaseOffset = Random.Range(0f, Mathf.PI * 2f);
            float difficulty = Mathf.InverseLerp(1f, 6f, encounter);
            reach = captain ? 62f : Mathf.Lerp(42f, 56f, difficulty) + (drone ? 3f : 0f);
            attackDamage = captain ? 23f : Mathf.Lerp(6f, 15f, difficulty) + (boss ? 5f : 0f);
            interval = Mathf.Lerp(1.85f, 0.95f, difficulty) + (boss && !captain ? 0.15f : 0f);
            windup = Mathf.Lerp(0.62f, 0.34f, difficulty);
            strafeSpeed = encounter < 3 ? 0f : Mathf.Lerp(1.2f, 2.15f, difficulty);
            nextAttack = Time.time;
            if (isCodeCarrier)
            {
                var light = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                light.name = "Code Carrier Beacon";
                Destroy(light.GetComponent<Collider>());
                light.transform.SetParent(transform, false);
                light.transform.localPosition = new Vector3(0f, 1.35f, 0.32f);
                light.transform.localScale = Vector3.one * 0.17f;
                var renderer = light.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = Ch2Effects.Surface;
                var color = new MaterialPropertyBlock();
                color.SetColor("_BaseColor", new Color(0.2f, 1f, 0.85f));
                color.SetColor("_Color", new Color(0.2f, 1f, 0.85f));
                renderer.SetPropertyBlock(color);
                beacon = light.transform;
            }
            MakeReadable();
        }

        // ---- readability: robots must pop out of the station, never blend into it ----
        static readonly System.Collections.Generic.Dictionary<Material, Material> readable = new System.Collections.Generic.Dictionary<Material, Material>();
        static Material outline, outlineCool;

        static Material OutlineMaterial(string name, Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Cull", 1f); // front faces culled: only the shell's rim shows around the body
            return m;
        }

        /// <summary>
        /// The rusty brown bodies vanished against the dark station. Every robot gets a brighter, slightly
        /// self-lit body, hot red eyes and a thin glowing red outline, so it reads as an enemy at any distance.
        /// </summary>
        void MakeReadable()
        {
            if (outline == null)
            {
                outline = OutlineMaterial("Robot outline", new Color(1f, 0.22f, 0.12f));
                outlineCool = OutlineMaterial("Robot outline (cyan)", new Color(0.35f, 1f, 1f));
            }
            // the Engine Core is lit red, so a red rim would vanish there: its robots get a cyan one
            var rim = Encounter == 5 ? outlineCool : outline;
            foreach (var r in rends)
            {
                if (!(r is MeshRenderer) || !r.enabled || r.transform == beacon) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    if (!readable.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (readable)", hideFlags = HideFlags.HideAndDontSave };
                        Color c = m.GetColor("_BaseColor");
                        bool eye = m.name.Contains("Eye") || m.name.Contains("Optic");
                        Color body = eye ? c : m.name.Contains("Rust") ? Color.Lerp(c, new Color(1f, 0.42f, 0.12f), 0.65f) : Color.Lerp(c, Color.white, 0.15f);
                        copy.SetColor("_BaseColor", body);
                        copy.EnableKeyword("_EMISSION");
                        copy.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                        copy.SetColor("_EmissionColor", eye ? new Color(1f, 0.15f, 0.06f) * 4f : body * 0.28f);
                        readable[m] = copy;
                    }
                    mats[i] = copy;
                }
                r.sharedMaterials = mats;

                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var shell = new GameObject("__Outline");
                shell.transform.SetParent(r.transform, false);
                Mesh shellMesh = filter.sharedMesh;
                if (filter.sharedMesh.isReadable)
                {
                    if (!hulls.TryGetValue(filter.sharedMesh, out shellMesh)) hulls[filter.sharedMesh] = shellMesh = Hull(filter.sharedMesh, r.transform.lossyScale);
                }
                else
                {
                    // fallback shell: the same mesh grown ~2.5 cm on every side around its own centre
                    var mb = filter.sharedMesh.bounds;
                    var lossy = r.transform.lossyScale;
                    Vector3 k = new Vector3(Grow(mb.size.x * Mathf.Abs(lossy.x)), Grow(mb.size.y * Mathf.Abs(lossy.y)), Grow(mb.size.z * Mathf.Abs(lossy.z)));
                    shell.transform.localScale = k;
                    shell.transform.localPosition = mb.center - Vector3.Scale(mb.center, k);
                }
                shell.AddComponent<MeshFilter>().sharedMesh = shellMesh;
                var sr = shell.AddComponent<MeshRenderer>();
                var shellMats = new Material[filter.sharedMesh.subMeshCount];
                for (int i = 0; i < shellMats.Length; i++) shellMats[i] = rim;
                sr.sharedMaterials = shellMats;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.receiveShadows = false;
                outlines.Add(sr);
            }
        }

        readonly System.Collections.Generic.List<MeshRenderer> outlines = new System.Collections.Generic.List<MeshRenderer>();

        static readonly System.Collections.Generic.Dictionary<Mesh, Mesh> hulls = new System.Collections.Generic.Dictionary<Mesh, Mesh>();

        /// <summary>The mesh pushed out along its welded normals by ~3 cm in world terms.</summary>
        static Mesh Hull(Mesh source, Vector3 lossy)
        {
            var v = source.vertices;
            var n = source.normals;
            var smooth = new System.Collections.Generic.Dictionary<Vector3Int, Vector3>();
            Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            for (int i = 0; i < v.Length; i++)
            {
                var key = Key(v[i]);
                smooth.TryGetValue(key, out var acc);
                smooth[key] = acc + (i < n.Length ? n[i] : Vector3.zero);
            }
            float scale = Mathf.Max(0.0001f, (Mathf.Abs(lossy.x) + Mathf.Abs(lossy.y) + Mathf.Abs(lossy.z)) / 3f);
            float push = 0.03f / scale;
            var outV = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) outV[i] = v[i] + smooth[Key(v[i])].normalized * push;
            var mesh = new Mesh { name = source.name + " hull", indexFormat = source.indexFormat, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = outV;
            mesh.subMeshCount = source.subMeshCount;
            for (int s = 0; s < source.subMeshCount; s++) mesh.SetTriangles(source.GetTriangles(s), s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static float Grow(float worldSize) => Mathf.Min(1.35f, 1f + 0.05f / Mathf.Max(worldSize, 0.05f));

        void Awake()
        {
            Health = maxHealth;
            rends = GetComponentsInChildren<Renderer>();
            mpb = new MaterialPropertyBlock();
            startScale = transform.localScale;
        }

        public bool Protected => IsCaptain && station != null && !station.CaptainUnlocked;
        public bool Charging => aiming;
        public string CombatName => IsCaptain ? "CAPTAIN ZERO" : boss ? "GUARDIAN" : drone ? "DRONE"
            : hover ? "SKIMMER" : animatedBody != null ? "SENTRY" : "ROBOT";
        float staggerUntil, lastInterrupt = -100f;
        public bool CanInterrupt => aiming && !boss && Time.time - lastInterrupt >= 2.5f;

        // A timed hit during the warning breaks a normal robot's burst. Bosses take bonus damage.
        public bool HitByBlaster(float amount, Vector3 at)
        {
            if (Dead || Protected || (station != null && !station.CanFight(Encounter))) return false;
            bool interrupt = CanInterrupt;
            TakeDamage(aiming ? amount * 1.6f : amount, at);
            if (interrupt && !Dead)
            {
                CancelAim();
                lastInterrupt = Time.time;
                staggerUntil = Time.time + 0.48f;
                nextAttack = staggerUntil;
                Ch2Audio.PlayAt(Ch2Sound.MagOut, at, 0.7f, 25f);
            }
            return true;
        }

        public void TakeDamage(float amount, Vector3 at)
        {
            if (Dead || Protected || (station != null && !station.CanFight(Encounter))) return;
            Health -= amount;
            flinch = 1f;
            // getting shot gives away where you are: turn, hunt you down and answer fire quickly
            if (target != null)
            {
                lastSeen = target.transform.position;
                hunting = true;
                if (!aiming && burstLeft == 0 && nextAttack > Time.time + 0.5f) nextAttack = Time.time + 0.5f;
            }
            flashUntil = Time.time + 0.08f;
            SetFlash(true);
            if (Health <= 0f) Die();
        }

        void Die()
        {
            Dead = true;
            burstLeft = 0;
            exploded = false;
            // overload: a burst of sparks and a stagger, then it blows apart (see Update)
            Ch2Fx.Impact(BodyCenter, -transform.forward, new Color(1f, 0.6f, 0.2f), true, 1.6f);
            Ch2Audio.PlayAt(Ch2Sound.ImpactBot, transform.position, 1f, 40f);
            if (beacon != null) beacon.gameObject.SetActive(false);
            if (shot != null) shot.enabled = false;
            CancelAim();
            deathTime = Time.time;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            fallFrom = transform.rotation;
            fallTo = Quaternion.AngleAxis(85f, transform.right) * transform.rotation;
            Died?.Invoke(this);
        }

        float nextSmoke, nextSpark, arcUntil;
        LineRenderer damageArc;

        // Trace a broken arc between two points on the visible side of the chassis.
        // Reuse the line for each pulse, independently of the weapon's aim beam.
        void Arc(Bounds body, float strength)
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (damageArc == null)
            {
                damageArc = MakeBeam("Electrical fault");
                damageArc.positionCount = 13;
                damageArc.numCornerVertices = 2;
                damageArc.startColor = new Color(0.12f, 0.68f, 1f);
                damageArc.endColor = new Color(0.72f, 0.96f, 1f);
            }
            Vector3 right = cam.transform.right;
            Vector3 up = cam.transform.up;
            float radius = Mathf.Clamp(body.extents.y, 0.35f, 1.6f);
            Vector3 front = body.center + (cam.transform.position - body.center).normalized * radius * 0.72f;
            float start = Time.time * 23f + phaseOffset;
            int last = damageArc.positionCount - 1;
            for (int i = 0; i <= last; i++)
            {
                float t = (float)i / last;
                float angle = start + t * 2.8f;
                float jitter = Mathf.Sin(2.55f * i + start * 12f) * 0.25f
                             + Mathf.Sin(1.31f * i - start * 5f) * 0.095f;
                float reach = 0.42f + Mathf.Sin(t * Mathf.PI) * (0.55f + strength * 0.35f + jitter);
                damageArc.SetPosition(i, front + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius * reach);
            }
            damageArc.widthMultiplier = radius * (0.035f + 0.045f * strength);
            damageArc.enabled = true;
            arcUntil = Time.time + 0.105f;
        }

        void Update()
        {
            if (flashUntil > 0f && Time.time >= flashUntil) { flashUntil = 0f; SetFlash(false); }
            if (Time.deltaTime <= 0f) return;
            if (damageArc != null && Time.time >= arcUntil) damageArc.enabled = false;
            if (!Dead)
            {
                if (Health <= maxHealth * 0.35f && Time.time >= nextSmoke)
                {
                    nextSmoke = Time.time + 0.48f;
                    var body = BodyBounds;
                    Ch2Fx.Smoke(body.center + Vector3.up * body.extents.y, drone ? 0.54f : 0.82f);
                    Arc(body, 0.35f);
                }
                UpdateCombat();
                return;
            }
            float elapsed = Time.time - deathTime;
            float overload = IsCaptain ? 0.9f : 0.32f;
            if (elapsed < overload)
            {
                // stagger and shake as the core overloads
                float k = elapsed / overload;
                transform.rotation = Quaternion.Slerp(fallFrom, fallTo, k * 0.18f) * Quaternion.Euler(Random.insideUnitSphere * 6f * k);
                if (Time.time >= nextSpark)
                {
                    nextSpark = Time.time + Mathf.Lerp(0.12f, 0.045f, k);
                    var body = BodyBounds;
                    Arc(body, k);
                    Ch2Fx.Impact(body.center + Random.insideUnitSphere * 0.3f, Random.onUnitSphere, new Color(1f, 0.7f, 0.3f), true, 0.7f + k * 0.5f);
                }
                return;
            }
            if (!exploded)
            {
                exploded = true;
                if (damageArc != null) damageArc.enabled = false;
                Vector3 c = BodyCenter;
                float size = IsCaptain ? 2.2f : boss ? 1.6f : drone ? 0.8f : 1.1f;
                foreach (var o in outlines) if (o != null) o.enabled = false;
                Ch2Shatter.Break(rends, c, IsCaptain ? 9f : 6.5f);
                foreach (var r in rends) if (r != null) r.enabled = false;
                if (beacon != null) beacon.gameObject.SetActive(false);
                Ch2Fx.Explosion(c, size, rends.Length > 0 && rends[0] != null ? rends[0].sharedMaterial : null);
                Ch2Audio.PlayAt(Ch2Sound.Explosion, c, IsCaptain ? 1f : 0.85f, 70f);
                var cam = Camera.main;
                if (cam != null && cam.TryGetComponent(out Ch2FirstPersonCamera view))
                    view.Shake(Mathf.Clamp01(1.2f - Vector3.Distance(cam.transform.position, c) / 14f) * (IsCaptain ? 1f : 0.6f));
            }
            if (elapsed >= overload + 0.1f) gameObject.SetActive(false);
        }

        void UpdateCombat()
        {
            if (target == null || station == null) return;
            if (shot != null && Time.time >= shotUntil) shot.enabled = false;
            Vector3 to = target.transform.position - transform.position;
            bool engaged = station.CanFight(Encounter) && !Protected;
            if (beacon != null)
                beacon.gameObject.SetActive(engaged && (Encounter == 1 || to.sqrMagnitude < 85f) && Mathf.Sin(Time.time * 7f + phaseOffset) > -0.35f);
            if (!engaged || Time.time < staggerUntil)
            {
                burstLeft = 0;
                hadSight = false;
                CancelAim();
                if (engaged) AnimateBody(Vector3.zero);
                return;
            }

            Vector3 origin = transform.position + Vector3.up * (drone ? 0.2f : boss ? 1.9f : hover ? 0.86f : 1.35f);
            Vector3 playerAim = target.transform.position + target.Up * 0.25f;
            bool sees = (playerAim - origin).sqrMagnitude <= reach * reach && CanSee(origin, playerAim);
            if (!sees && to.sqrMagnitude <= reach * reach)
            {
                playerAim = target.transform.position + target.Up * 0.75f;
                sees = CanSee(origin, playerAim);
            }
            Vector3 desiredAim = (aiming ? lockedAim : playerAim) - origin;

            // the moment a robot spots you it opens fire (a short reaction, no idle wait)
            if (sees && !hadSight && !aiming && burstLeft == 0) nextAttack = Mathf.Min(nextAttack, Time.time + 0.15f);
            hadSight = sees;
            if (sees || aiming)
            {
                var flat = Vector3.ProjectOnPlane(desiredAim, Vector3.up);
                if (flat.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), Time.deltaTime * 300f);
            }

            Vector3 moved = Vector3.zero;
            if (!aiming && to.sqrMagnitude < 4900f)
            {
                Vector3 next;
                float speed;
                if (sees)
                {
                    // fight like a soldier: close to a preferred range, back off when rushed, and keep strafing
                    float distance = Mathf.Sqrt(to.sqrMagnitude);
                    Vector3 toward = Vector3.ProjectOnPlane(to, Vector3.up).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, toward);
                    float preferred = drone ? 9f : boss ? 11f : Mathf.Lerp(10f, 7f, Mathf.InverseLerp(1f, 6f, Encounter));
                    float approach = distance > preferred + 2f ? 1f : distance < preferred - 3f ? -0.8f : 0f;
                    float weave = Mathf.Sin(Time.time * 0.9f + phaseOffset);
                    next = transform.position + toward * approach * 2f + side * weave * 2f;
                    speed = Mathf.Max(1.6f, strafeSpeed + 1.2f) * (boss ? 0.7f : 1f);
                    lastSeen = target.transform.position;
                    hunting = true;
                }
                else if (hunting)
                {
                    // lost sight: go to where the player was last seen
                    next = lastSeen;
                    speed = 2.4f;
                    if ((Vector3.ProjectOnPlane(lastSeen - transform.position, Vector3.up)).sqrMagnitude < 1f) hunting = false;
                }
                else
                {
                    if (Time.time >= patrolUntil || (patrol != home && (patrol - transform.position).sqrMagnitude < 0.25f))
                        PickPatrol(origin);
                    next = patrol;
                    speed = drone ? 2.3f : 1.65f;
                }
                next.y = transform.position.y;
                var step = Vector3.MoveTowards(transform.position, next, Time.deltaTime * speed) - transform.position;
                if (step.sqrMagnitude > 0.000001f && !CanStep(origin, step))
                {
                    hunting = false;
                    patrolUntil = 0f;
                    var side = Vector3.Cross(Vector3.up, step);
                    if (!CanStep(origin, side)) side = -side;
                    step = CanStep(origin, side) ? side : Vector3.zero;
                }
                if (step.sqrMagnitude > 0.000001f)
                {
                    transform.position += step;
                    origin += step;
                    moved = step;
                    if (!sees && burstLeft == 0)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(step), Time.deltaTime * 210f);
                }
            }

            if (aiming) UpdateAttack(origin, playerAim, sees);
            else if (burstLeft > 0) UpdateBurst(origin);
            else if (sees && Time.time >= nextAttack)
            {
                lockedAim = playerAim;
                aiming = true;
                nextAttack = Time.time + windup;
                if (charge == null) charge = MakeBeam("Enemy aim warning");
                if (chargeGlow == null)
                {
                    var holder = new GameObject("Charge");
                    holder.transform.SetParent(transform, false);
                    chargeGlow = Ch2Fx.GlowQuad(holder.transform, BoltColor, 3.5f, 1f, shared: true);
                }
                chargeGlow.transform.parent.gameObject.SetActive(true);
                Ch2Audio.PlayAt(Ch2Sound.Charge, origin, IsCaptain ? 0.9f : 0.55f, 30f);
                UpdateAttack(origin, playerAim, sees);
            }
            AnimateBody(moved);
        }

        float patrolUntil;

        void PickPatrol(Vector3 origin)
        {
            patrolUntil = Time.time + Random.Range(2.5f, 4.5f);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var travel = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(2f, 6f);
                var destination = transform.position + travel;
                if ((destination - home).sqrMagnitude > 64f || !CanStep(origin, travel)) continue;
                patrol = destination;
                return;
            }
            patrol = home;
            patrolUntil = Time.time + 0.5f;
        }

        Vector3 lastSeen;
        bool hunting;

        /// <summary>No wall ahead at chest or knee height, and (for walkers) floor under the next spot.</summary>
        bool CanStep(Vector3 origin, Vector3 step)
        {
            float d = step.magnitude + 0.55f;
            if (Trace(origin, step, d, out _)) return false;
            if (drone || hover) return true;
            Vector3 knee = transform.position + Vector3.up * 0.45f;
            if (Trace(knee, step, d, out _)) return false;
            Vector3 ahead = transform.position + step.normalized * 0.6f + step + Vector3.up * 0.5f;
            return Trace(ahead, Vector3.down, 1.4f, out _);
        }

        bool CanSee(Vector3 origin, Vector3 point)
            => Trace(origin, point - origin, reach, out var sight) && sight.collider.GetComponentInParent<PlayerController>() == target;

        bool Trace(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
        {
            int count = Physics.RaycastNonAlloc(origin, direction.normalized, sightHits, distance, ~(1 << 2), QueryTriggerInteraction.Ignore);
            closest = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = sightHits[i];
                if (hit.collider.transform.IsChildOf(transform) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                closest = hit;
            }
            return closest.collider != null;
        }

        bool exploded, hadSight;
        public Vector3 BodyCenter => BodyBounds.center;
        Bounds BodyBounds
        {
            get
            {
                if (rends != null && rends.Length > 0 && rends[0] != null)
                {
                    var b = rends[0].bounds;
                    foreach (var r in rends) if (r != null && r.enabled) b.Encapsulate(r.bounds);
                    return b;
                }
                return new Bounds(transform.position + Vector3.up, Vector3.one);
            }
        }

        Color BoltColor => IsCaptain ? new Color(1f, 0.18f, 0.32f) : new Color(1f, 0.32f, 0.1f);
        MeshRenderer chargeGlow;
        int burstLeft;
        bool firstBolt;
        float nextBolt;

        /// <summary>
        /// Wind-up: the weapon glows brighter and a thin targeting laser tracks the player, then locks on just before
        /// the shot, so a moving player can sidestep. Then a burst of bolts that travel (and can miss).
        /// </summary>
        void UpdateAttack(Vector3 origin, Vector3 playerAim, bool sees)
        {
            float progress = 1f - Mathf.Clamp01((nextAttack - Time.time) / windup);
            if (sees && progress < 0.7f) lockedAim = Vector3.Lerp(lockedAim, playerAim, 1f - Mathf.Exp(-6f * Time.deltaTime));
            Vector3 direction = lockedAim - origin;
            bool blocked = Trace(origin, direction, reach, out var hit);
            Vector3 end = blocked ? hit.point : origin + direction.normalized * reach;
            if (Time.time < nextAttack)
            {
                float flicker = progress > 0.7f ? (Mathf.Repeat(Time.time * 22f, 1f) < 0.5f ? 1f : 0.35f) : 0.6f;
                var tint = new Color(BoltColor.r, BoltColor.g, BoltColor.b, Mathf.Lerp(0.25f, 0.8f, progress) * flicker);
                ShowBeam(charge, origin, end, Mathf.Lerp(0.006f, 0.014f, progress), tint);
                if (chargeGlow != null)
                {
                    var holder = chargeGlow.transform.parent;
                    holder.position = origin + direction.normalized * 0.35f;
                    var cam = Camera.main;
                    if (cam != null) holder.rotation = Quaternion.LookRotation(holder.position - cam.transform.position);
                    holder.localScale = Vector3.one * Mathf.Lerp(0.08f, IsCaptain ? 0.75f : 0.45f, progress * progress)
                                        * (0.9f + 0.1f * Mathf.Sin(Time.time * 40f));
                }
                return;
            }

            CancelAim();
            bool enraged = IsCaptain && Health <= maxHealth * 0.5f;
            nextAttack = Time.time + (enraged ? interval * 0.65f : interval) + 0.35f;
            burstLeft = IsCaptain ? (enraged ? 6 : 4) : drone ? 2 : 3;
            firstBolt = true;
            nextBolt = Time.time;
            UpdateBurst(origin);
        }

        void UpdateBurst(Vector3 origin)
        {
            if (Time.time < nextBolt) return;
            burstLeft--;
            nextBolt = Time.time + (IsCaptain ? 0.14f : 0.11f);
            Vector3 direction = (lockedAim - origin).normalized;
            float distance = Vector3.Distance(origin, lockedAim);
            // The first bolt follows the warning exactly. Later bolts fan out.
            Vector3 spread = firstBolt ? Vector3.zero : Random.insideUnitSphere * (0.12f + distance * 0.018f);
            firstBolt = false;
            Vector3 aimPoint = origin + direction * reach + spread * (reach / Mathf.Max(distance, 1f));
            Vector3 muzzlePos = Trace(origin, direction, 0.4f, out _) ? origin : origin + direction * 0.4f;
            recoil = 1f;
            float damagePerBolt = attackDamage * (IsCaptain ? 0.4f : 0.45f);
            var me = transform;
            var who = target;
            var owner = station;
            Ch2Fx.Bolt(muzzlePos, aimPoint, BoltColor, IsCaptain ? 52f : 60f, IsCaptain ? 1.6f : 1.1f, IsCaptain ? 0.11f : 0.075f,
                (hit, at) =>
                {
                    if (hit == null) return;
                    var h = hit.Value;
                    bool onPlayer = who != null && h.collider.GetComponentInParent<PlayerController>() == who;
                    if (onPlayer && owner != null) owner.Hurt(damagePerBolt, muzzlePos);
                    else
                    {
                        if (Ch2Destruction.Hit(h, direction)) return;
                        Ch2Fx.Impact(h.point, h.normal, BoltColor, false, IsCaptain ? 1.4f : 1f);
                        Ch2Audio.PlayAt(Ch2Sound.ImpactWall, h.point, 0.5f, 30f);
                    }
                }, me);
            var flashAt = new GameObject("EnemyMuzzle").transform;
            flashAt.position = muzzlePos;
            Destroy(flashAt.gameObject, 0.2f);
            Ch2Fx.MuzzleFlash(flashAt, direction, BoltColor, IsCaptain ? 0.35f : 0.22f, false);
            Ch2Audio.PlayAt(IsCaptain ? Ch2Sound.CaptainShot : Ch2Sound.EnemyShot, muzzlePos, IsCaptain ? 1f : 0.75f, 50f);
        }

        void CancelAim()
        {
            aiming = false;
            if (charge != null) charge.enabled = false;
            if (chargeGlow != null) chargeGlow.transform.parent.gameObject.SetActive(false);
        }

        void AnimateBody(Vector3 moved)
        {
            recoil = Mathf.MoveTowards(recoil, 0f, 7f * Time.deltaTime);
            flinch = Mathf.MoveTowards(flinch, 0f, 8f * Time.deltaTime);
            if (animatedBody == null) return;
            float travel = Mathf.Clamp(Vector3.Dot(transform.right, moved) / Mathf.Max(Time.deltaTime, 0.001f), -2f, 2f);
            float bob = hover ? Mathf.Sin(Time.time * 5.5f + phaseOffset) * 0.055f : 0f;
            float chargeLean = aiming ? 1f - Mathf.Clamp01((nextAttack - Time.time) / windup) : 0f;
            float stagger = Mathf.Clamp01((staggerUntil - Time.time) / 0.48f);
            Vector3 goal = visualRest + Vector3.up * (bob - stagger * 0.1f) - Vector3.forward * (recoil * 0.09f + stagger * 0.14f);
            Quaternion turn = visualRotation * Quaternion.Euler(recoil * -12f + chargeLean * 8f - stagger * 18f, 0f, -travel * 4f + flinch * 8f + stagger * 10f);
            float blend = 1f - Mathf.Exp(-20f * Time.deltaTime);
            animatedBody.localPosition = Vector3.Lerp(animatedBody.localPosition, goal, blend);
            animatedBody.localRotation = Quaternion.Slerp(animatedBody.localRotation, turn, blend);
            wheelAngle += moved.magnitude * 285f;
            for (int i = 0; i < wheels.Length; i++)
                wheels[i].localRotation = wheelRest[i] * Quaternion.AngleAxis(wheelAngle, Vector3.forward);
        }

        LineRenderer MakeBeam(string name)
        {
            var beam = new GameObject(name);
            beam.transform.SetParent(transform, false);
            var renderer = beam.AddComponent<LineRenderer>();
            renderer.sharedMaterial = Ch2Fx.CombatGlow(Ch2Fx.Streak, Color.white, 2.2f);
            renderer.alignment = LineAlignment.View;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.positionCount = 2;
            renderer.enabled = false;
            return renderer;
        }

        static void ShowBeam(LineRenderer beam, Vector3 from, Vector3 to, float width, Color color)
        {
            beam.startColor = beam.endColor = color;
            beam.widthMultiplier = width;
            beam.SetPosition(0, from);
            beam.SetPosition(1, to);
            beam.enabled = true;
        }

        void SetFlash(bool on)
        {
            foreach (var r in rends)
            {
                r.GetPropertyBlock(mpb);
                if (on) mpb.SetColor("_EmissionColor", new Color(1f, 0.35f, 0.2f) * 3f);
                else mpb.Clear();
                r.SetPropertyBlock(mpb);
            }
        }
    }
}

namespace BorrowGravity.Chapter2
{
    static class Ch2Effects
    {
        static Material surface;
        public static Material Surface
        {
            get
            {
                if (surface == null)
                {
                    var shader = Shader.Find("Sprites/Default");
                    if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                    surface = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                return surface;
            }
        }
    }
}
