using UnityEngine;

/// <summary>
/// Match controls that live outside the game itself. The players keep score
/// and decide who wins; the game never pauses. The only control left:
///
///  - Restart: both players hold their serve buttons for restartHold seconds.
///    The score count resets, every ball is cleared and every augment ends
///    (FoosballGameManager.ResetMatch). A new hold counts only after both
///    buttons have been released, so a long hold restarts once.
///
/// Goals start augments at once (AugmentManager), and serving is always on.
/// </summary>
public class MatchFlow : MonoBehaviour
{
    [Tooltip("Both players holding their buttons this long (s) restarts the match.")]
    public float restartHold = 2f;

    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;

    float holdStart = -1f;
    bool latched;

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match == null)
        {
            Debug.LogError("MatchFlow: no FoosballGameManager in the scene. It is disabled.", this);
            enabled = false;
        }
    }

    void Update()
    {
        bool both = RodInputHub.GetButton(FoosTeam.Red) && RodInputHub.GetButton(FoosTeam.Blue);
        if (!both)
        {
            holdStart = -1f;
            latched = false;
            return;
        }
        if (latched) return;

        if (holdStart < 0f) holdStart = Time.time;
        if (Time.time - holdStart < restartHold) return;

        holdStart = -1f;
        latched = true;
        Debug.Log("Match restarted (both buttons held).");
        match.ResetMatch(); // score 0 : 0, balls cleared, augments ended (MatchReset)
    }
}
