using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Level 7 finale. Starts when <see cref="ReactorHub"/> has all 3 parts: the engine comes online and the reactor
    /// spins up. A countdown runs (HUD ring), the alarm lights pulse faster and turn red, and the screen shakes more as
    /// time runs out. Reaching the <see cref="LaunchPad"/> launches the ship and completes the level; running out of
    /// time sends the player back to the checkpoint and restarts the countdown.
    /// </summary>
    public class Level7Finale : MonoBehaviour
    {
        public static Level7Finale Instance { get; private set; }

        [Range(10f, 90f)] public float countdownSeconds = 25f;
        [Tooltip("Alarm lights in the hub and launch area. They turn red as time runs out.")]
        public Light[] alarmLights;
        public Color alertColor = new Color(1f, 0.1f, 0.1f);
        [Tooltip("Object turned on when the ship takes off (animation, particles, etc.).")]
        public GameObject shipTakeoff;
        [Tooltip("Shown on the launch pad once the countdown starts (a beacon / arrow).")]
        public GameObject padBeacon;

        public event System.Action Launched;
        public bool Running { get; private set; }
        public float TimeLeft => timeLeft;

        float timeLeft;
        float shakeTimer;
        bool started, done;

        void Awake()
        {
            Instance = this;
            if (padBeacon != null) padBeacon.SetActive(false);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            var hub = ReactorHub.Instance;
            if (hub == null) return;
            hub.AllPlaced += StartFinale;
            if (hub.AllInstalled) StartFinale();
        }

        public void StartFinale()
        {
            if (started || done) return;
            started = true;
            Running = true;
            timeLeft = countdownSeconds;
            if (padBeacon != null) padBeacon.SetActive(true);
            GameUI.ShowWarning(HudHazard.General, "ENGINE ONLINE! GET TO THE LAUNCH PAD!", 0f, 4f);
            GameUI.StartCountdown("LAUNCH IN", HudHazard.General, () => Mathf.Max(0f, timeLeft));
            GameUI.SetSideHint("Launch", "The engine is online! Run to the launch pad at the end of the deck (the light beam) before the timer ends.\nIf the Warden blocks the way, beat it first: Q to freeze, then E to hit.");
            Sfx.Play(SfxId.Riser, 1f);
            Sfx.SetLoop(LoopId.Alarm, true, 0.5f);
            CoopCamera.Shake(0.6f, 0.8f);
        }

        void Update()
        {
            if (!Running) return;
            var sm = StageManager.Instance;
            if (sm != null && sm.State != StageState.Playing) return;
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
            shakeTimer = Mathf.Lerp(6f, 1.5f, urgency);
            CoopCamera.Shake(Mathf.Lerp(0.2f, 0.7f, urgency), 0.4f);
        }

        /// <summary>Called by <see cref="LaunchPad"/> when the player reaches it.</summary>
        public void Launch()
        {
            if (!Running) return;
            Running = false;
            done = true;
            GameUI.StopCountdown();
            Sfx.SetLoop(LoopId.Alarm, false);
            GameUI.ShowWarning(HudHazard.General, "LAUNCH! THE SHIP IS AWAY.", 0f, 4f);
            if (shipTakeoff != null) shipTakeoff.SetActive(true);
            Launched?.Invoke();
            var sm = StageManager.Instance;
            if (sm != null && sm.State == StageState.Playing) sm.CompleteStage();
        }

        void Fail()
        {
            GameUI.ShowMessage("Too slow! Back to the checkpoint.", 2.5f);
            timeLeft = countdownSeconds;
            var sm = StageManager.Instance;
            if (sm != null) sm.ResetToCheckpoint();
            // a checkpoint reset clears the HUD timer: put it back
            GameUI.StartCountdown("LAUNCH IN", HudHazard.General, () => Mathf.Max(0f, timeLeft));
        }
    }
}
