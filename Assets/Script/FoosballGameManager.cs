using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

/// <summary>
/// A change to serving, added by an augment. FoosballGameManager combines all
/// of them when a team serves.
/// </summary>
public sealed class ServeModifier
{
    [Tooltip("The ball to fire instead of the normal one (null = keep). The newest modifier that sets one wins.")]
    public GameObject ballPrefab;
    [Tooltip("Extra balls that cannot score, fired with the next serve.")]
    public int decoys;
    [Tooltip("The real ball's look in a decoy serve (null = keep).")]
    public Material realBallMaterial;
    [Tooltip("Used up by the next serve.")]
    public bool oneShot;
    /// <summary>Called by a one-shot serve with the decoys it fired.</summary>
    public Action<List<BallBehaviour>> Served;
}

/// <summary>
/// Owns the match: the score of each team, serving balls, and reset.
/// Nothing else changes the score. Other scripts read it with Score() and
/// listen to ScoreChanged / MatchReset. Augments listen to TeamScored, which
/// fires only for a goal that counts. The score is not shown in the game (the
/// players keep score on the table); it is kept for augments and logs.
///
/// The balls in play are BallBehaviour.Active. There is no second ball list.
/// </summary>
public class FoosballGameManager : MonoBehaviour
{
    public static FoosballGameManager Instance { get; private set; }

    [Header("Serve")]
    public GameObject ballPrefab;

    [Tooltip("Where Red's balls are served from.")]
    [FormerlySerializedAs("spawnLeft")]
    public Transform redSpawn;
    public Vector3 redServeDirection = Vector3.right;

    [Tooltip("Where Blue's balls are served from.")]
    [FormerlySerializedAs("spawnRight")]
    public Transform blueSpawn;
    public Vector3 blueServeDirection = Vector3.left;

    [Tooltip("Speed of a served ball (m/s).")]
    [FormerlySerializedAs("spawnForce")]
    public float serveSpeed = 5f;

    [Tooltip("Random spread added to the serve direction.")]
    public float randomness = 0.3f;

    [Header("Out of bounds")]
    [Tooltip("A ball below this world height has left the table. It is removed.")]
    public float fallLimitY = -0.5f;

    [Header("Goals")]
    [Tooltip("On a goal, every other ball on the table fades away too. Off: only the scoring ball falls; the others play on.")]
    public bool fadeTableOnGoal = true;

    [Header("Serve limit and decoys")]
    [Tooltip("At most this many real balls on the table, as on a real table. Decoys do not count.")]
    [Min(1)] public int maxServes = 10;
    [Tooltip("Decoys leave in one go, in rows this long (m, each way from the real ball) along the serving side. Extra rows go toward the middle of the table.")]
    public float decoyLineHalfLength = 0.35f;
    [Tooltip("Space (m) between neighbouring balls in a decoy serve, on top of the ball's size.")]
    public float decoyGap = 0.01f;
    [Tooltip("Extra random spread of the decoys' directions.")]
    public float decoySpread = 0.6f;

    readonly List<ServeModifier> serveModifiers = new List<ServeModifier>();

    /// <summary>
    /// When false, the serve buttons do nothing. MatchFlow closes it outside
    /// play (waiting to start, the goal sequence). Default true.
    /// </summary>
    public bool ServingAllowed { get; set; } = true;

    /// <summary>A team served a ball (after the gate and the limit).</summary>
    public event Action<FoosTeam> Served;

    public void AddServeModifier(ServeModifier m)
    {
        if (m != null && !serveModifiers.Contains(m)) serveModifiers.Add(m);
    }

    public void RemoveServeModifier(ServeModifier m) => serveModifiers.Remove(m);

    /// <summary>Real balls (not decoys) that are still in play.</summary>
    public int RealBallsInPlay()
    {
        int n = 0;
        foreach (BallBehaviour b in BallBehaviour.Active)
            if (b != null && b.InPlay && b.canScore) n++;
        return n;
    }

    /// <summary>A team's score changed: (team, new score).</summary>
    public event Action<FoosTeam, int> ScoreChanged;

    /// <summary>A goal counted for this team. Not raised by a reset (ScoreChanged is).</summary>
    public event Action<FoosTeam> TeamScored;

    /// <summary>ResetMatch() has removed the balls and set the score to 0 : 0.</summary>
    public event Action MatchReset;

    readonly int[] scores = new int[2];

    public int Score(FoosTeam team) => scores[(int)team];

    // ---------------- LIFECYCLE ----------------

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Disable only this component. Destroy(gameObject) would also
            // remove every other component on the object.
            Debug.LogError($"Two FoosballGameManagers: '{Instance.name}' and '{name}'. '{name}' is disabled.");
            enabled = false;
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start() => CheckGoals();

    void Update()
    {
        // Rod buttons (Arduino) or Space / Q / P (mouse). RodInputHub decides
        // which. MatchFlow closes the gate outside play.
        if (ServingAllowed)
        {
            if (RodInputHub.GetButtonDown(FoosTeam.Red)) SpawnBall(FoosTeam.Red);
            if (RodInputHub.GetButtonDown(FoosTeam.Blue)) SpawnBall(FoosTeam.Blue);
        }

        RemoveFallenBalls();
    }

    // ---------------- SERVE ----------------

    public void SpawnBall(FoosTeam team)
    {
        Transform spawn = team == FoosTeam.Red ? redSpawn : blueSpawn;
        Vector3 direction = team == FoosTeam.Red ? redServeDirection : blueServeDirection;

        if (ballPrefab == null || spawn == null)
        {
            Debug.LogWarning($"Cannot serve for {team}: Ball Prefab or the {team} spawn is not set.");
            return;
        }

        if (RealBallsInPlay() >= maxServes)
        {
            Debug.Log($"Serve blocked: {maxServes} balls are on the table.");
            return;
        }

        // The newest modifier with a ball type wins (Different Ball).
        GameObject prefab = ballPrefab;
        for (int i = serveModifiers.Count - 1; i >= 0; i--)
            if (serveModifiers[i].ballPrefab != null) { prefab = serveModifiers[i].ballPrefab; break; }

        BallBehaviour real = Fire(prefab, spawn.position, direction, randomness);
        Served?.Invoke(team);

        // One-shot modifiers (Decoy Multiball) are used up by this serve.
        foreach (ServeModifier m in serveModifiers.ToArray())
        {
            if (!m.oneShot) continue;
            serveModifiers.Remove(m);

            if (m.realBallMaterial != null && real != null)
            {
                Renderer r = real.GetComponentInChildren<Renderer>();
                if (r != null) r.sharedMaterial = m.realBallMaterial;
            }

            // All decoys leave in one go, from a grid around the real ball.
            var decoys = new List<BallBehaviour>();
            foreach (Vector3 offset in DecoySlots(m.decoys, BallSize(real), direction))
            {
                BallBehaviour d = Fire(prefab, spawn.position + offset, direction, decoySpread);
                if (d == null) continue;
                d.canScore = false;
                decoys.Add(d);
            }
            m.Served?.Invoke(decoys);
        }
    }

    /// <summary>The ball's diameter (m), from its renderer (valid at once after Instantiate).</summary>
    static float BallSize(BallBehaviour ball)
    {
        Renderer r = ball != null ? ball.GetComponentInChildren<Renderer>() : null;
        if (r == null) return 0.036f;
        Vector3 s = r.bounds.size;
        return Mathf.Max(s.x, Mathf.Max(s.y, s.z));
    }

    /// <summary>
    /// Start offsets for count decoys around the real ball (at offset zero), so
    /// no two balls overlap: rows along the serving side (z), one ball size plus
    /// decoyGap apart, at most decoyLineHalfLength each way; further rows step
    /// toward the middle of the table (the serve direction). The real ball's
    /// slot is never used.
    /// </summary>
    List<Vector3> DecoySlots(int count, float ballSize, Vector3 serveDirection)
    {
        var slots = new List<Vector3>();
        float step = Mathf.Max(0.001f, ballSize + decoyGap);
        int each = Mathf.Max(0, Mathf.FloorToInt(decoyLineHalfLength / step)); // slots each way from the centre
        Vector3 along = Vector3.forward;
        Vector3 inward = new Vector3(serveDirection.x, 0f, serveDirection.z).normalized;

        for (int row = 0; slots.Count < count; row++)
        {
            // The centre first (except in row 0, the real ball), then outward.
            if (row > 0) slots.Add(inward * (row * step));
            for (int k = 1; k <= each && slots.Count < count; k++)
            {
                slots.Add(inward * (row * step) + along * (k * step));
                if (slots.Count < count) slots.Add(inward * (row * step) - along * (k * step));
            }
            if (each == 0 && row > count) break; // no room along the side at all
        }

        if (slots.Count > count) slots.RemoveRange(count, slots.Count - count);
        return slots;
    }

    BallBehaviour Fire(GameObject prefab, Vector3 position, Vector3 direction, float spreadAmount)
    {
        GameObject ball = Instantiate(prefab, position, Quaternion.identity);

        if (ball.TryGetComponent(out Rigidbody rb))
        {
            Vector3 spread = new Vector3(
                Random.Range(-spreadAmount, spreadAmount),
                0f,
                Random.Range(-spreadAmount, spreadAmount));

            rb.linearVelocity = (direction.normalized + spread).normalized * serveSpeed;
        }

        return ball.GetComponent<BallBehaviour>();
    }

    // ---------------- GOAL ----------------

    public void GoalScored(FoosTeam scoringTeam, BallBehaviour ball)
    {
        if (ball != null)
        {
            if (!ball.InPlay) return; // this ball has already scored
            ball.OnGoal();
        }

        // Optionally the whole table fades with the goal. This runs before
        // TeamScored, so augments start on an empty table.
        if (fadeTableOnGoal) DiscardBalls(ball);

        int t = (int)scoringTeam;
        scores[t]++;
        ScoreChanged?.Invoke(scoringTeam, scores[t]);

        Debug.Log($"Goal for {scoringTeam} → Red {scores[0]} : {scores[1]} Blue");
        TeamScored?.Invoke(scoringTeam);
    }

    /// <summary>
    /// Every ball in play (real or decoy), except one, leaves play and fades
    /// away. Used by a goal, and by the debug goal (Enter), so both look the same.
    /// </summary>
    public void DiscardBalls(BallBehaviour except = null)
    {
        // Backwards by index, as in ClearBalls. Discard does not change the
        // list today, but this stays safe if it ever does.
        var balls = BallBehaviour.Active;
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            BallBehaviour b = balls[i];
            if (b != null && b != except) b.Discard();
        }
    }

    // ---------------- RESET ----------------

    /// <summary>Removes all balls and sets the score to 0 : 0.</summary>
    [ContextMenu("Reset Match")]
    public void ResetMatch()
    {
        ClearBalls();

        for (int t = 0; t < scores.Length; t++)
        {
            scores[t] = 0;
            ScoreChanged?.Invoke((FoosTeam)t, 0);
        }

        MatchReset?.Invoke();
        Debug.Log("Match reset → balls removed, score 0 : 0");
    }

    /// <summary>Removes every ball. The score does not change.</summary>
    public void ClearBalls()
    {
        // Backwards by index: Destroy() can remove the ball from
        // BallBehaviour.Active at once (through its OnDisable). A foreach
        // then throws "Collection was modified".
        var balls = BallBehaviour.Active;
        for (int i = balls.Count - 1; i >= 0; i--)
            Destroy(balls[i].gameObject);
    }

    // ---------------- CHECKS ----------------

    void RemoveFallenBalls()
    {
        // Backwards by index, for the same reason as in ClearBalls().
        var balls = BallBehaviour.Active;
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            BallBehaviour ball = balls[i];
            if (ball.InPlay && ball.transform.position.y < fallLimitY)
            {
                Debug.Log($"A ball left the table at {ball.transform.position}. It is removed.");
                Destroy(ball.gameObject);
            }
        }
    }

    /// <summary>
    /// Each team must defend exactly one end wall, or goals score for the wrong
    /// team. (An end wall can have two goals, when it is split.)
    /// </summary>
    void CheckGoals()
    {
        var count = new int[2];
        foreach (EndWall wall in FindObjectsByType<EndWall>(FindObjectsSortMode.None))
            if (wall.enabled) count[(int)wall.team]++;

        for (int t = 0; t < count.Length; t++)
        {
            if (count[t] != 1)
                Debug.LogError($"Found {count[t]} end walls defended by {(FoosTeam)t}. Expected 1. Check 'Team' on each EndWall.");
        }
    }
}
