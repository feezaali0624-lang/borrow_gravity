using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Level 7 finale. Starts when ReactorHub reports all 3 parts installed.
    /// Runs a countdown (HUD ring), pulses the alarm lights faster and turns them red, and shakes the screen
    /// more as time runs out. Reaching the LaunchPad ends the level. Running out of time sends the player
    /// back to the checkpoint and restarts the countdown.
    /// </summary>
    public class Level7Finale : MonoBehaviour
    {
        public static Level7Finale Instance { get; private set; }

        [Range(60f, 90f)] public float countdownSeconds = 75f;
        [Tooltip("Alarm lights in the hub and launch area. They turn red as time runs out.")]
        public Light[] alarmLights;
        public Color alertColor = new Color(1f, 0.1f, 0.1f);
        [Tooltip("Object turned on when the ship takes off (animation, particles, etc.).")]
        public GameObject shipTakeoff;

        public event System.Action Launched;

        public bool Running { get; private set; }
        public float TimeLeft => timeLeft;

        float timeLeft;
        float shakeTimer;
        bool started, done;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            var hub = ReactorHub.Instance;
            if (hub == null) return;
            hub.AllPlaced += StartFinale;
            if (hub.AllInstalled) StartFinale(); // parts already installed (saved progress)
        }

        void OnDestroy()
        {
            if (ReactorHub.Instance != null) ReactorHub.Instance.AllPlaced -= StartFinale;
        }

        public void StartFinale()
        {
            if (started || done) return;
            started = true;
            Running = true;
            timeLeft = countdownSeconds;

            GameUI.ShowWarning(HudHazard.General, "REACTOR OVERLOAD — GET TO THE LAUNCH PAD!", 0f, 4f);
            GameUI.StartCountdown("LAUNCH IN", HudHazard.General, () => timeLeft);
            Sfx.Play(SfxId.Riser, 1f);
            Sfx.SetLoop(LoopId.Alarm, true, 0.5f);
        }

        void Update()
        {
            if (!Running) return;

            timeLeft -= Time.deltaTime;
            float urgency = 1f - Mathf.Clamp01(timeLeft / countdownSeconds); // 0 at start, 1 at zero

            UpdateLights(urgency);
            UpdateShake(urgency);

            if (timeLeft <= 0f) Fail();
        }

        void UpdateLights(float urgency)
        {
            if (alarmLights == null) return;
            float pulse = Mathf.PingPong(Time.time * Mathf.Lerp(1f, 6f, urgency), 1f);
            foreach (var l in alarmLights)
            {
                if (l == null) continue;
                l.color = Color.Lerp(Color.white, alertColor, urgency);
                l.intensity = Mathf.Lerp(0.5f, 3f, pulse) * (0.5f + urgency);
            }
        }

        void UpdateShake(float urgency)
        {
            shakeTimer -= Time.deltaTime;
            if (shakeTimer > 0f) return;
            // the closer to zero, the more often the screen shakes
            shakeTimer = Mathf.Lerp(12f, 2f, urgency);
            CoopCamera.Shake(Mathf.Lerp(0.2f, 0.9f, urgency), 0.4f);
        }

        /// <summary>Called by LaunchPad when the player reaches it.</summary>
        public void Launch()
        {
            if (!Running) return;
            Running = false;
            done = true;

            GameUI.StopCountdown();
            Sfx.SetLoop(LoopId.Alarm, false);
            GameUI.ShowWarning(HudHazard.General, "LAUNCH! THE SHIP IS AWAY.", 0f, 4f);
            if (shipTakeoff != null) shipTakeoff.SetActive(true);
            Launched?.Invoke(); // connect your level-complete logic here
        }

        void Fail()
        {
            GameUI.ShowMessage("Too slow! Back to the checkpoint.", 2.5f);
            // checkpoint is the start of the countdown; restart the timer when the player is back
            timeLeft = countdownSeconds;
            var sm = StageManager.Instance;
            if (sm != null) sm.ResetToCheckpoint();
        }
    }

    /// <summary>Trigger at the launch pad. Put it on a trigger collider.</summary>
}