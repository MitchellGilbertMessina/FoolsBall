using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One ball. Ball types (Big, Bouncy, Heavy, ...) are prefab variants of the
/// ball with different settings; decoys are balls with canScore false.
/// </summary>
public class BallBehaviour : MonoBehaviour
{
    // Every ball in the scene, scored or not. This is the only ball list:
    // FoosballGameManager and FieldForces both read it.
    static readonly List<BallBehaviour> active = new List<BallBehaviour>();
    public static IReadOnlyList<BallBehaviour> Active => active;

    [Tooltip("False for a decoy: it cannot score, and fades away when it enters a goal. It does not count toward the serve limit.")]
    public bool canScore = true;

    [Tooltip("Extra tint for decoys of THIS ball type, on top of the Decoy Multiball tint (white = none). For example darker for the Heavy ball, whose decoys otherwise look too much like it.")]
    public Color decoyTint = Color.white;

    [Tooltip("After the ball hits a rod or figure, its speed is multiplied by this. Below 1 makes the ball feel heavy (the rods ignore mass).")]
    public float hitSpeedScale = 1f;

    [Tooltip("Multiplies the pitch landscape's pull and the stall nudge (FieldForces) on this ball. Above 1 for a ball that does not roll well (Misshapen), so it does not stay stuck.")]
    public float fieldForceScale = 1f;

    [Header("Leaving the table")]
    [Tooltip("There is no floor under a goal, so a scored ball falls. It is removed when it is this far (metres) below where it scored.")]
    public float fallDepth = 0.3f;
    [Tooltip("Seconds before a ball that left play is removed anyway (for example when it lands on something).")]
    public float maxFallTime = 2f;
    [Tooltip("Seconds a ball takes to fade when it times out (decoys).")]
    public float fadeAwaySeconds = 1f;

    [Tooltip("Fastest speed (m/s) at which physics pushes the ball out of an overlap, for example when a goal wall grows into it. Unity's default is 10.")]
    public float maxPushOutSpeed = 1f;

    public Rigidbody Body { get; private set; }

    /// <summary>False after the ball has scored or was discarded.</summary>
    public bool InPlay { get; private set; } = true;

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        if (Body != null) Body.maxDepenetrationVelocity = maxPushOutSpeed;
    }

    void OnEnable() => active.Add(this);
    void OnDisable() => active.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => active.Clear();

    void OnCollisionEnter(Collision collision)
    {
        if (hitSpeedScale == 1f || !InPlay || Body == null) return;
        if (collision.collider.GetComponentInParent<FoosballController>() != null)
            Body.linearVelocity *= hitSpeedScale;
    }

    /// <summary>
    /// Called once when the ball scores. The ball keeps its physics: it goes
    /// on into the goal pocket and drops through the gap under the goal (no
    /// fade). It is removed once it is out of sight under the table.
    /// InPlay is false from now on, so it cannot score again, and FieldForces,
    /// the serve limit and the fallen-ball check ignore it. Other balls play on.
    /// </summary>
    public void OnGoal() => Discard();

    /// <summary>
    /// Takes the ball out of play: it keeps its physics (in a goal it drops
    /// through the hole) and is removed once it has fallen fallDepth, or after
    /// maxFallTime. Used for a scoring ball and for a decoy in a goal.
    /// </summary>
    /// <summary>
    /// After this many seconds, if the ball is still in play, it leaves play
    /// and fades away where it is (FadeUtil). Used for decoys.
    /// </summary>
    /// <summary>
    /// Multiplies the ball's colour (every renderer and material slot) by
    /// tint, on per-ball material copies; the shared materials never change.
    /// Used to make decoys a little darker than the real ball.
    /// </summary>
    public void Tint(Color tint)
    {
        if (tint == Color.white) return;
        if (!TryGetComponent(out FadeCleanup cleanup)) cleanup = gameObject.AddComponent<FadeCleanup>();

        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            foreach (Material m in r.materials) // per-renderer copies
            {
                if (!cleanup.copies.Contains(m)) cleanup.copies.Add(m);
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop == null) continue;
                Color c = m.GetColor(prop);
                m.SetColor(prop, new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, c.a));
            }
        }
    }

    public void FadeAfter(float seconds)
    {
        if (seconds > 0f) StartCoroutine(FadeAfterRoutine(seconds));
    }

    IEnumerator FadeAfterRoutine(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (!InPlay) yield break; // already scored or dropped into a goal
        InPlay = false;
        yield return FadeUtil.Fade(gameObject, fadeAwaySeconds);
    }

    public void Discard()
    {
        if (!InPlay) return;
        InPlay = false;
        StartCoroutine(FallAway());
    }

    IEnumerator FallAway()
    {
        float removeBelow = transform.position.y - fallDepth;
        float removeAt = Time.time + maxFallTime;
        while (transform.position.y > removeBelow && Time.time < removeAt)
            yield return null;
        Destroy(gameObject);
    }
}
