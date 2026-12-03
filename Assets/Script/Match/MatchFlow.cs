using UnityEngine;

/// <summary>
/// Match controls that live outside the game itself. The players keep score
/// and decide who wins; the game never pauses. The only control left:
///
///  - Restart: both players hold their serve buttons for holdSeconds, inside
///    one window of windowSeconds. They do not have to start or stop together.
///    The score count resets, every ball is cleared and every augment ends
///    (FoosballGameManager.ResetMatch). Both must let go before the next
///    restart, so a long hold restarts once.
///
/// Goals start augments at once (AugmentManager), and serving is always on.
/// </summary>
public class MatchFlow : MonoBehaviour
{
    [Tooltip("Each player holds their button this long (s), without letting go, to restart the match.")]
    public float holdSeconds = 3f;
    [Tooltip("Both holds must fit in this time (s).")]
    public float windowSeconds = 5f;

    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;

    // Per team.
    readonly float[] pressedAt = new float[2];
    readonly float[] readyUntil = new float[2];
    bool waitForRelease;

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
        float now = Time.unscaledTime;
        bool anyHeld = false;
        for (int t = 0; t < 2; t++)
        {
            bool held = RodInputHub.GetButton((FoosTeam)t);
            anyHeld |= held;
            if (!held || waitForRelease) pressedAt[t] = now;
            else if (now - pressedAt[t] >= holdSeconds) readyUntil[t] = now + windowSeconds - holdSeconds;
        }
        if (!anyHeld) waitForRelease = false;

        if (now >= readyUntil[0] || now >= readyUntil[1]) return;

        readyUntil[0] = readyUntil[1] = 0f;
        waitForRelease = true;
        Debug.Log("Match restarted (both buttons held).");
        match.ResetMatch(); // score 0 : 0, balls cleared, augments ended (MatchReset)
    }
}
