using System;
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

    [Tooltip("After the ball hits a rod or figure, its speed is multiplied by this. Below 1 makes the ball feel heavy (the rods ignore mass).")]
    public float hitSpeedScale = 1f;

    [Header("Leaving the table")]
    [Tooltip("Seconds a ball takes to fade away after a goal.")]
    public float fadeSeconds = 1f;
    [Tooltip("There is no floor under a goal, so a scored ball falls. It is removed early when it is this far (metres) below where it scored.")]
    public float fallDepth = 0.3f;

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
    /// on into the goal pocket, falls through the gap under the goal and fades.
    /// InPlay is false from now on, so it cannot score again, and FieldForces,
    /// the serve limit and the fallen-ball check ignore it.
    /// </summary>
    public void OnGoal()
    {
        if (!InPlay) return;
        InPlay = false;
        StartCoroutine(FadeOut(falling: true));
    }

    /// <summary>
    /// Takes the ball out of play: it keeps rolling where it is and fades away.
    /// Used for every other ball after a goal, and for a decoy in a goal.
    /// </summary>
    public void Discard()
    {
        if (!InPlay) return;
        InPlay = false;
        StartCoroutine(FadeOut(falling: false));
    }

    // Fades every renderer (FadeUtil), then destroys the ball. A falling ball
    // is removed early when it is out of sight under the table.
    IEnumerator FadeOut(bool falling)
    {
        float removeBelow = transform.position.y - fallDepth;
        Func<bool> stopEarly = falling ? () => transform.position.y < removeBelow : null;
        return FadeUtil.Fade(gameObject, fadeSeconds, stopEarly);
    }
}
