using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BallBehaviour : MonoBehaviour
{
    // Every ball in the scene, scored or not. This is the only ball list:
    // FoosballGameManager and FieldForces both read it.
    static readonly List<BallBehaviour> active = new List<BallBehaviour>();
    public static IReadOnlyList<BallBehaviour> Active => active;

    [Header("After a goal")]
    [Tooltip("There is no floor under a goal, so a scored ball falls. It is removed when it is this far (metres) below where it scored.")]
    public float fallDepth = 0.3f;
    [Tooltip("Seconds before a scored ball is removed anyway (for example when it lands on something).")]
    public float maxFallTime = 2f;

    [Tooltip("Fastest speed (m/s) at which physics pushes the ball out of an overlap, for example when a goal wall grows into it. Unity's default is 10.")]
    public float maxPushOutSpeed = 1f;

    public Rigidbody Body { get; private set; }

    /// <summary>False after the ball has scored.</summary>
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

    /// <summary>
    /// Called once when the ball scores. The ball keeps its physics: it goes
    /// on into the goal pocket and falls through the gap under the goal (the
    /// field ends at the wall line). InPlay is false from now on, so it cannot
    /// score again, and FieldForces and the fallen-ball check ignore it.
    /// </summary>
    public void OnGoal()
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
