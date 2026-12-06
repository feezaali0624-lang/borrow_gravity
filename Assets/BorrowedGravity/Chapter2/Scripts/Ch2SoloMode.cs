using UnityEngine;

namespace BorrowGravity.Chapter2
{
    /// <summary>
    /// Chapter 2 is single-player for now: forces GameFlow to one astronaut before anything else starts,
    /// so the HUD, phone controls and mouse look use the whole screen for player A (no player B half).
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class Ch2SoloMode : MonoBehaviour
    {
        void Awake() => GameFlow.PlayerCount = 1;
    }
}
