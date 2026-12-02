using System;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

/// <summary>
/// Owns the match: the score of each team, serving balls, and reset.
/// Nothing else changes the score. Other scripts read it with Score() and
/// listen to ScoreChanged / MatchReset (see ScoreDisplay). Augments listen
/// to TeamScored, which fires only for a goal that counts.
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
        // Rod buttons (Arduino) or Space (mouse). RodInputHub decides which.
        if (RodInputHub.GetButtonDown(FoosTeam.Red)) SpawnBall(FoosTeam.Red);
        if (RodInputHub.GetButtonDown(FoosTeam.Blue)) SpawnBall(FoosTeam.Blue);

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

        GameObject ball = Instantiate(ballPrefab, spawn.position, Quaternion.identity);

        if (ball.TryGetComponent(out Rigidbody rb))
        {
            Vector3 spread = new Vector3(
                Random.Range(-randomness, randomness),
                0f,
                Random.Range(-randomness, randomness));

            rb.linearVelocity = (direction.normalized + spread).normalized * serveSpeed;
        }
    }

    // ---------------- GOAL ----------------

    public void GoalScored(FoosTeam scoringTeam, BallBehaviour ball)
    {
        if (ball != null)
        {
            if (!ball.InPlay) return; // this ball has already scored
            ball.OnGoal();
        }

        int t = (int)scoringTeam;
        scores[t]++;
        ScoreChanged?.Invoke(scoringTeam, scores[t]);

        Debug.Log($"Goal for {scoringTeam} → Red {scores[0]} : {scores[1]} Blue");
        TeamScored?.Invoke(scoringTeam);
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
