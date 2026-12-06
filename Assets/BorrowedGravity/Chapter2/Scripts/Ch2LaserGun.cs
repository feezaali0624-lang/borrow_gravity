using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// The AUG "Gravity Blaster": a first-person laser rifle held in front of the camera.
    /// Fire: hold Left Mouse or F (phone: FIRE button). Reload: R (tap) — also reloads by itself when empty.
    /// Shots are instant lasers from the screen centre: a glowing beam from the muzzle, a muzzle flash, a spark at
    /// the hit point and damage to any <see cref="Ch2Enemy"/>. Limited ammo per the GDD: magazine + reserve,
    /// refilled by ammo pickups (see <see cref="AddAmmo"/>).
    /// </summary>
    public class Ch2LaserGun : MonoBehaviour
    {
        [Header("Parts")]
        public Transform model;          // the AUG mesh (child of this viewmodel)
        public Transform muzzle;         // where the laser leaves the barrel
        public Camera view;

        [Header("Shooting")]
        public float shotsPerSecond = 7f;
        public float damage = 25f;
        public float range = 150f;
        public int magazineSize = 30;
        public int reserveAmmo = 150;
        public float reloadTime = 1.4f;
        public LayerMask hitMask = ~0;

        [Header("Laser look")]
        public Color laserColor = new Color(0.25f, 0.95f, 1f);
        public float beamWidth = 0.035f;
        public float beamTime = 0.06f;

        [Header("Feel")]
        public Vector3 hipPosition = new Vector3(0.17f, -0.17f, 0.38f);
        public float recoilKick = 0.05f;
        public float viewRecoil = 0.8f;

        public int Ammo { get; private set; }
        public int Reserve => reserveAmmo;
        public bool Reloading => reloadEnd > 0f;

        float nextShot, reloadEnd, kick, bobPhase;
        PlayerController player;
        Ch2FirstPersonCamera fpCam;
        Light flash;
        Material beamMat;
        readonly List<(LineRenderer line, float until)> beams = new List<(LineRenderer, float)>();
        readonly List<(Transform spark, float until)> sparks = new List<(Transform, float)>();
        bool touchFire;

        void Start()
        {
            Ammo = magazineSize;
            if (view == null) view = GetComponentInParent<Camera>();
            fpCam = GetComponentInParent<Ch2FirstPersonCamera>();
            player = fpCam != null ? fpCam.player : FindAnyObjectByType<PlayerController>();
            beamMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            beamMat.SetColor("_BaseColor", laserColor * 2.5f);
            var fl = new GameObject("MuzzleFlash");
            fl.transform.SetParent(muzzle != null ? muzzle : transform, false);
            flash = fl.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.range = 4f;
            flash.color = laserColor;
            flash.intensity = 0f;
            // the gun never casts shadows or collides
            foreach (var r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach (var c in GetComponentsInChildren<Collider>()) Destroy(c);
        }

        static bool Playing => StageManager.Instance == null || (StageManager.Instance.State == StageState.Playing && !StageManager.Instance.MissionShowing);

        void Update()
        {
            float t = Time.time;
            if (Reloading && t >= reloadEnd) FinishReload();

            if (Playing)
            {
                var kb = Keyboard.current; var mouse = Mouse.current;
                bool fire = touchFire || (mouse != null && mouse.leftButton.isPressed) || (kb != null && kb.fKey.isPressed);
                bool reload = kb != null && kb.rKey.wasPressedThisFrame;
                if (reload) StartReload();
                if (fire && !Reloading && t >= nextShot)
                {
                    if (Ammo > 0) Shoot();
                    else StartReload();
                    nextShot = t + 1f / shotsPerSecond;
                }
            }

            // beams and sparks fade
            for (int i = beams.Count - 1; i >= 0; i--)
            {
                var (line, until) = beams[i];
                float left = (until - t) / beamTime;
                if (left <= 0f) { Destroy(line.gameObject); beams.RemoveAt(i); continue; }
                line.widthMultiplier = beamWidth * left;
            }
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var (s, until) = sparks[i];
                if (t >= until) { Destroy(s.gameObject); sparks.RemoveAt(i); continue; }
                s.localScale = Vector3.one * Mathf.Max(0.01f, (until - t) * 1.6f);
            }
            if (flash != null) flash.intensity = Mathf.MoveTowards(flash.intensity, 0f, Time.deltaTime * 120f);
            Animate();
        }

        void Shoot()
        {
            Ammo--;
            Vector3 origin = view.transform.position;
            Vector3 dir = view.transform.forward;
            Vector3 end = origin + dir * range;
            if (Physics.Raycast(origin, dir, out var hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                var enemy = hit.collider.GetComponentInParent<Ch2Enemy>();
                if (enemy != null) enemy.TakeDamage(damage, hit.point);
                Spark(hit.point + hit.normal * 0.03f, enemy != null);
            }
            Beam(muzzle != null ? muzzle.position : origin, end);
            if (flash != null) flash.intensity = 6f;
            kick = 1f;
            if (fpCam != null) fpCam.AddRecoil(viewRecoil);
        }

        void Beam(Vector3 from, Vector3 to)
        {
            var go = new GameObject("Laser");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            lr.sharedMaterial = beamMat;
            lr.widthMultiplier = beamWidth;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            beams.Add((lr, Time.time + beamTime));
        }

        void Spark(Vector3 at, bool onEnemy)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(s.GetComponent<Collider>());
            s.name = "LaserHit";
            s.transform.position = at;
            s.transform.localScale = Vector3.one * 0.15f;
            var r = s.GetComponent<Renderer>();
            r.sharedMaterial = beamMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var l = s.AddComponent<Light>();
            l.type = LightType.Point; l.range = onEnemy ? 3f : 1.6f; l.intensity = onEnemy ? 5f : 2.5f;
            l.color = onEnemy ? new Color(1f, 0.4f, 0.2f) : laserColor;
            sparks.Add((s.transform, Time.time + 0.12f));
        }

        public void StartReload()
        {
            if (Reloading || Ammo >= magazineSize || reserveAmmo <= 0) return;
            reloadEnd = Time.time + reloadTime;
        }

        void FinishReload()
        {
            reloadEnd = 0f;
            int need = magazineSize - Ammo;
            int take = Mathf.Min(need, reserveAmmo);
            Ammo += take;
            reserveAmmo -= take;
        }

        /// <summary>Ammo pickup.</summary>
        public void AddAmmo(int amount) => reserveAmmo += amount;

        // ---------- viewmodel motion: recoil kick, walk bob, reload dip ----------
        void Animate()
        {
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 12f);
            float speed = 0f;
            if (player != null)
            {
                var rb = player.GetComponent<Rigidbody>();
                if (rb != null) speed = Vector3.ProjectOnPlane(rb.linearVelocity, player.Up).magnitude;
            }
            bobPhase += Time.deltaTime * Mathf.Lerp(2f, 10f, Mathf.Clamp01(speed / 6f));
            float bob = Mathf.Clamp01(speed / 6f);
            Vector3 pos = hipPosition
                          + new Vector3(Mathf.Sin(bobPhase) * 0.012f * bob, Mathf.Abs(Mathf.Cos(bobPhase)) * 0.012f * bob, 0f)
                          + Vector3.back * recoilKick * kick;
            float reloadDip = 0f;
            if (Reloading)
            {
                float k = 1f - (reloadEnd - Time.time) / reloadTime;
                reloadDip = Mathf.Sin(k * Mathf.PI);
            }
            pos += Vector3.down * 0.18f * reloadDip;
            transform.localPosition = Vector3.Lerp(transform.localPosition, pos, Time.deltaTime * 20f);
            transform.localRotation = Quaternion.Euler(-kick * 4f + reloadDip * 35f, 0f, reloadDip * -20f);
        }

        // ---------- HUD: crosshair, ammo, phone FIRE / RELOAD buttons ----------
        void OnGUI()
        {
            if (!Playing) { touchFire = false; return; }
            float s = Screen.height / 720f;
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var old = GUI.color;
            GUI.color = laserColor;
            float g = 4f * s, len = 9f * s, th = Mathf.Max(1f, 2f * s);
            GUI.DrawTexture(new Rect(c.x - g - len, c.y - th / 2, len, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x + g, c.y - th / 2, len, th), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - th / 2, c.y - g - len, th, len), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - th / 2, c.y + g, th, len), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(28 * s), alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
            string ammo = Reloading ? "RELOADING..." : $"{Ammo} <size={Mathf.RoundToInt(18 * s)}>/ {reserveAmmo}</size>";
            style.richText = true;
            GUI.Label(new Rect(Screen.width - 420 * s, Screen.height - 330 * s, 390 * s, 50 * s), ammo, style);
            GUI.color = old;

            // phone: FIRE (hold) and RELOAD buttons on the right, above Chapter 1's jump button
            if (Application.isMobilePlatform || Touchscreen.current != null && Mouse.current == null)
            {
                float r = 70f * s;
                var fireRect = new Rect(Screen.width - 2.6f * r - 20 * s, Screen.height - 5.2f * r, r * 1.6f, r * 1.6f);
                var relRect = new Rect(Screen.width - 1.0f * r - 20 * s, Screen.height - 5.0f * r, r, r);
                touchFire = false;
                var ts = Touchscreen.current;
                if (ts != null)
                    foreach (var tch in ts.touches)
                    {
                        if (!tch.press.isPressed) continue;
                        var p = tch.position.ReadValue(); p.y = Screen.height - p.y;
                        if (fireRect.Contains(p)) touchFire = true;
                        if (relRect.Contains(p) && tch.press.wasPressedThisFrame) StartReload();
                    }
                GUI.Box(fireRect, "FIRE");
                GUI.Box(relRect, "R");
            }
        }

        void OnDestroy()
        {
            foreach (var (line, _) in beams) if (line != null) Destroy(line.gameObject);
            foreach (var (s, _) in sparks) if (s != null) Destroy(s.gameObject);
        }
    }
}
