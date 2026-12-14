using UnityEngine;

namespace BorrowGravity
{
    /// <summary>
    /// Jab player section mein aaye: section ka naam HUD mein, aur instruction ek chhoti notification
    /// ki tarah sirf 2-3 second ke liye (raaste mein board nahi).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class HintTrigger : MonoBehaviour
    {
        [TextArea] public string message;
        public float duration = 3f;
        public string sectionTitle;
        public bool once = true;
        [Tooltip("Show the message as a pop-up. Off: instructions are taught only by the Level 1 opening tutorial.")]
        public bool showMessage;
        [Tooltip("What to do at this hurdle: shown in the hint box on the right until the next hurdle's hint replaces it.")]
        [TextArea] public string sideHint;

        bool fired;

        void Awake() => GetComponent<Collider>().isTrigger = true;

        void OnTriggerEnter(Collider other)
        {
            if ((once && fired) || Players.From(other) == null) return;
            fired = true;
            if (!string.IsNullOrEmpty(sectionTitle)) GameUI.SetSection(sectionTitle);
            // no instruction pop-ups: the Level 1 opening tutorial teaches every control once; triggers only name the section now
            if (showMessage && !string.IsNullOrEmpty(message)) GameUI.ShowHint(message, duration);
            if (!string.IsNullOrEmpty(sideHint)) GameUI.SetSideHint(sectionTitle, sideHint);
        }
    }
}