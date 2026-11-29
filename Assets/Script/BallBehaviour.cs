using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BallBehaviour : MonoBehaviour
{
    // Every ball in the scene, scored or not. This is the only ball list:
    // FoosballGameManager and FieldForces both read it.
    static readonly List<BallBehaviour> active = new List<BallBehaviour>();
    public static IReadOnlyList<BallBehaviour> Active => active;

    [Tooltip("Seconds the ball takes to shrink away after a goal.")]
    public float vanishTime = 0.4f;

    public Rigidbody Body { get; private set; }

    /// <summary>False after the ball has scored.</summary>
    public bool InPlay { get; private set; } = true;

    void Awake() => Body = GetComponent<Rigidbody>();
    void OnEnable() => active.Add(this);
    void OnDisable() => active.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => active.Clear();

    public void OnGoal()
    {
        if (!InPlay) return;
        InPlay = false;
        StartCoroutine(Vanish());
    }

    // Shrinks the ball, then destroys it. A colour fade does not work here:
    // Ball.mat is opaque, so URP ignores alpha and the ball only went black.
    IEnumerator Vanish()
    {
        if (Body != null)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.isKinematic = true;
        }

        if (TryGetComponent(out Collider col))
            col.enabled = false;

        Vector3 startScale = transform.localScale;
        for (float t = 0f; t < vanishTime; t += Time.deltaTime)
        {
            transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t / vanishTime);
            yield return null;
        }

        Destroy(gameObject);
    }
}
