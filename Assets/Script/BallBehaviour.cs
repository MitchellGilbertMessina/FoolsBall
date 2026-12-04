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

    [Tooltip("The ball pops when a figure hits it this fast (m/s). 0 = it never pops. Only the figure's own speed counts, so a ball that flies into a still figure does not pop. Decoys get theirs from the Decoy Multiball augment.")]
    public float popSpeed = 0f;

    [Header("Leaving the table")]
    [Tooltip("Seconds a ball takes to fade after it goes into a goal, also when it bounces out again.")]
    public float goalFadeSeconds = 0.3f;
    [Tooltip("There is no floor under a goal, so a scored ball falls while it fades. It is removed at once when it is this far (metres) below where it scored.")]
    public float fallDepth = 0.3f;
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
        if (TryPop(collision)) return;
        if (hitSpeedScale == 1f || !InPlay || Body == null) return;
        if (collision.collider.GetComponentInParent<FoosballController>() != null)
            Body.linearVelocity *= hitSpeedScale;
    }

    // A ball that already touches the figure when the kick starts gets no new Enter.
    void OnCollisionStay(Collision collision) => TryPop(collision);

    bool TryPop(Collision collision)
    {
        if (popSpeed <= 0f || !InPlay || Body == null || collision.contactCount == 0) return false;
        if (collision.rigidbody == null || !collision.rigidbody.TryGetComponent(out FoosballController _)) return false;

        ContactPoint contact = collision.GetContact(0);
        float speed = Vector3.Dot(collision.rigidbody.GetPointVelocity(contact.point), contact.normal); // toward the ball
        if (speed < popSpeed) return false;

        InPlay = false;
        Body.detectCollisions = false;
        Body.useGravity = false;
        Body.linearVelocity = Body.angularVelocity = Vector3.zero;
        if (TryGetComponent(out BallAudio sound)) sound.PlayPop();
        StartCoroutine(Burst());
        return true;
    }

    // Swells and fades at the same time, very quickly.
    IEnumerator Burst()
    {
        const float Seconds = 0.12f, Swell = 1.6f;
        StartCoroutine(FadeUtil.Fade(gameObject, Seconds));
        Vector3 size = transform.localScale;
        for (float t = 0f; t < Seconds; t += Time.deltaTime)
        {
            transform.localScale = size * Mathf.Lerp(1f, Swell, t / Seconds);
            yield return null;
        }
    }

    /// <summary>
    /// Called once when the ball scores. The ball keeps its physics while it
    /// fades (goalFadeSeconds), so it drops into the hole, or fades on the
    /// pitch when it bounces out of the goal.
    /// InPlay is false from now on, so it cannot score again, and FieldForces,
    /// the serve limit and the fallen-ball check ignore it. Other balls play on.
    /// </summary>
    public void OnGoal() => Discard();

    /// <summary>
    /// Makes this ball light, whatever its type, so other balls knock it away
    /// easily. It also rolls and takes hits like the regular ball (a Heavy
    /// decoy would still be slow otherwise). Used for decoys.
    /// </summary>
    public void MakeLight(float mass, GameObject regularBall)
    {
        if (Body == null) return;
        Body.mass = mass;
        hitSpeedScale = 1f;
        if (regularBall != null && regularBall.TryGetComponent(out Rigidbody regular))
        {
            Body.linearDamping = regular.linearDamping;
            Body.angularDamping = regular.angularDamping;
        }
    }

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

    /// <summary>
    /// After this many seconds, if the ball is still in play, it leaves play
    /// and fades away where it is (FadeUtil). Used for decoys.
    /// </summary>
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

    /// <summary>
    /// Takes the ball out of play and fades it quickly. It keeps its physics
    /// meanwhile. Used for a scoring ball and for a decoy in a goal.
    /// </summary>
    public void Discard()
    {
        if (!InPlay) return;
        InPlay = false;
        float removeBelow = transform.position.y - fallDepth;
        StartCoroutine(FadeUtil.Fade(gameObject, goalFadeSeconds, () => transform.position.y < removeBelow));
    }
}
