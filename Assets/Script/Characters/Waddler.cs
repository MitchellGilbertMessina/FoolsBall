using System;
using UnityEngine;

/// <summary>
/// Makes a one-body character stand, waddle to a target, tumble when
/// something hits it hard, and get back up. Put it on the root of a character
/// prefab with a non-kinematic Rigidbody; the model's colliders become one
/// compound collider. Any one-piece model works.
///
///  - Standing: it first turns on the spot to face its target (stepping in
///    place), then a force steers it there at `speed`. A torque keeps the body
///    upright; the centre of mass is low, like a weighted toy.
///  - Waddle: the model steps from one planted foot to the other. At each
///    step it pivots on one foot edge: that foot stays put while the body tips
///    toward it and swivels the other side forward. The bottom stays roughly
///    in place; the top tilts and turns.
///  - Down: a hit that changes its velocity by more than `tumbleSpeed`
///    switches walking and the upright torque off, so it flies and spins
///    freely. After lying still for `downTime`, it stands again.
///
/// The augment that owns it listens to ReachedTarget and LeftTable.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Waddler : MonoBehaviour
{
    /// <summary>A waddle look that an augment can put on the characters it spawns.</summary>
    [Serializable]
    public struct Style
    {
        [Tooltip("Tip toward the planted foot (degrees).")] public float rollAngle;
        [Tooltip("Swivel around the planted foot (degrees); shows most from the top-down camera.")] public float twistAngle;
        [Tooltip("Steps per second at full speed (and while turning on the spot).")] public float stepsPerSecond;
    }

    public void ApplyStyle(Style s)
    {
        waddleAngle = s.rollAngle;
        twistAngle = s.twistAngle;
        stepsPerSecond = s.stepsPerSecond;
    }

    [Header("Walk")]
    [Tooltip("Walking speed (m/s).")]
    public float speed = 0.1f;
    [Tooltip("Most it can change its velocity per second (m/s²).")]
    public float acceleration = 1f;
    [Tooltip("It stops this close (m) to its target and reports ReachedTarget.")]
    public float arriveDistance = 0.02f;

    [Header("Upright and waddle")]
    [Tooltip("Spring that keeps it upright (per unit of inertia).")]
    public float uprightStrength = 40f;
    [Tooltip("Damping of the upright spring.")]
    public float uprightDamping = 4f;
    [Tooltip("Fastest turn (degrees per second).")]
    public float turnSpeed = 720f;
    [Tooltip("Before walking, turn on the spot until it faces its target within faceAngle.")]
    public bool faceBeforeWalking = true;
    [Tooltip("Facing error (degrees) below which it walks.")]
    public float faceAngle = 15f;

    [Header("Waddle (model only; the physics body stays upright)")]
    [Tooltip("Tip toward the planted foot (degrees).")]
    public float waddleAngle = 20f;
    [Tooltip("Swivel around the planted foot (degrees). The camera looks straight down, so this shows most.")]
    public float twistAngle = 25f;
    [Tooltip("Where the planted foot is, as a fraction of half the model's width (1 = its outer edge).")]
    [Range(0f, 1f)] public float footSpread = 0.8f;
    [Tooltip("Steps per second at full walking speed (and while turning on the spot); slower walking steps slower.")]
    public float stepsPerSecond = 4f;
    [Tooltip("Height (m) of the centre of mass above the feet. Low = a weighted toy.")]
    public float centerOfMassHeight = 0.02f;

    [Header("Tumble")]
    [Tooltip("A hit that changes its velocity by more than this (m/s) knocks it over.")]
    public float tumbleSpeed = 0.8f;
    [Tooltip("Seconds lying still before it gets up.")]
    public float downTime = 1.5f;
    [Tooltip("Seconds the get-up takes: it is set back on its feet, like a toy.")]
    public float getUpSeconds = 0.4f;
    [Tooltip("With a target but no progress for this many seconds, it reports Stuck.")]
    public float stuckSeconds = 3f;
    [Tooltip("Below the field by this much (m), it has left the table.")]
    public float leftTableDepth = 0.1f;

    [Header("Fade")]
    public float fadeSeconds = 1f;

    /// <summary>Where it walks to (world position; only x and z matter).</summary>
    public Vector3 Target { get; private set; }
    public bool HasTarget { get; private set; }
    public bool IsDown { get; private set; }

    public event Action ReachedTarget;
    public event Action LeftTable;
    /// <summary>It has a target but made no progress for stuckSeconds (for example, a rod is in the way).</summary>
    public event Action Stuck;

    Rigidbody body;
    float phase;           // waddle phase, radians
    float stillSince = -1f;
    float fieldY;          // world height of the floor at spawn
    float pivotAboveFeet;  // standing: pivot height above the lowest collider/renderer point
    bool leftReported, fading, gettingUp;
    float bestDistance, progressSince;
    float holdUntil;       // dropping in: no walking and no tumbling before this time

    // The waddle animates the model's parts (the root's direct children)
    // around the feet. The physics body itself stays upright.
    Transform[] parts;
    Vector3[] partPos;
    Quaternion[] partRot;
    Vector3 feetLocal;     // the feet point in the root's local space
    float halfWidthLocal;  // half the model's width (local x), in the root's local space
    float waddleAmount;    // 0 standing still or down, 1 walking at full speed
    bool turningInPlace;   // facing its target before it walks

    /// <summary>
    /// Lifts the character (already placed with PlaceOn) by height, so it
    /// drops onto the pitch. Until settleSeconds have passed it stays upright
    /// but does not walk, and the landing does not knock it over.
    /// </summary>
    public void Drop(float height, float settleSeconds)
    {
        if (body == null) body = GetComponent<Rigidbody>();
        transform.position += Vector3.up * height;
        body.position = transform.position;
        holdUntil = Time.time + settleSeconds;
    }

    public void SetTarget(Vector3 worldPoint)
    {
        Target = worldPoint;
        HasTarget = true;
        bestDistance = float.MaxValue;
        progressSince = Time.time;
    }

    /// <summary>
    /// The lowest point of the model: renderers and colliders (a collider can
    /// reach below the mesh). Transforms are synced first, because collider
    /// bounds are not updated by themselves in this project.
    /// </summary>
    float FeetY()
    {
        Physics.SyncTransforms();
        float feet = float.MaxValue;
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) feet = Mathf.Min(feet, r.bounds.min.y);
        foreach (Collider c in GetComponentsInChildren<Collider>()) feet = Mathf.Min(feet, c.bounds.min.y);
        return feet;
    }

    public void ClearTarget() => HasTarget = false;

    /// <summary>
    /// Puts the character on the ground at a point, facing along rotation,
    /// with its feet (the lowest point of its model) on the ground. The ground
    /// height also sets where "left the table" starts.
    /// </summary>
    public void PlaceOn(Vector3 ground, Quaternion rotation)
    {
        transform.SetPositionAndRotation(ground, rotation);
        float feet = FeetY();
        if (feet < float.MaxValue)
            transform.position += Vector3.up * (ground.y - feet + 0.002f);

        if (body == null) body = GetComponent<Rigidbody>();
        body.position = transform.position;
        body.rotation = rotation;
        fieldY = ground.y;
    }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        // The feet are the lowest point of the colliders; the centre of mass
        // sits just above them (in local space, along the character's up).
        // The prefab stands upright here, so this is its standing shape.
        float feet = FeetY();
        if (feet < float.MaxValue)
        {
            fieldY = feet;
            pivotAboveFeet = transform.position.y - feet;
            // Rigidbody.centerOfMass is in the body's local frame WITHOUT
            // scale (physics bodies have no scale), so convert with position
            // and rotation only, not InverseTransformPoint.
            Vector3 worldCom = new Vector3(transform.position.x, feet + centerOfMassHeight, transform.position.z);
            body.centerOfMass = Quaternion.Inverse(transform.rotation) * (worldCom - transform.position);

            // Unlike the centre of mass, child positions ARE in the scaled
            // local space, so InverseTransformPoint is right here.
            feetLocal = transform.InverseTransformPoint(new Vector3(transform.position.x, feet, transform.position.z));
        }
        else fieldY = transform.position.y;

        // Half the model's width along its local x (the prefab is upright and
        // unturned here), for the planted-foot pivots.
        float half = 0f;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
            half = Mathf.Max(half, Mathf.Abs(r.bounds.max.x - transform.position.x), Mathf.Abs(r.bounds.min.x - transform.position.x));
        halfWidthLocal = half / Mathf.Max(1e-4f, Mathf.Abs(transform.lossyScale.x));

        int n = transform.childCount;
        parts = new Transform[n];
        partPos = new Vector3[n];
        partRot = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            parts[i] = transform.GetChild(i);
            partPos[i] = parts[i].localPosition;
            partRot[i] = parts[i].localRotation;
        }
    }

    // Steps from one planted foot to the other. While sin(phase) > 0 the right
    // foot (local +x) is planted: the model pivots on it, tipping toward it and
    // swivelling the left side forward; then the left foot. Both rotations are
    // zero when the phase crosses zero, so changing feet never jumps.
    // Fades in with walking (or turning on the spot) and out when it stops,
    // falls or fades.
    void Animate()
    {
        bool standing = !IsDown && !gettingUp && !fading && Time.time >= holdUntil;
        Vector3 v = body.linearVelocity;
        float flatSpeed = new Vector2(v.x, v.z).magnitude;
        float wanted = 0f;
        if (standing && turningInPlace) wanted = 1f;
        else if (standing && HasTarget && speed > 0f) wanted = Mathf.Clamp01(flatSpeed / speed);
        waddleAmount = Mathf.MoveTowards(waddleAmount, wanted, 4f * Time.fixedDeltaTime);

        float s = Mathf.Sin(phase);
        float side = s >= 0f ? 1f : -1f;
        Vector3 pivot = feetLocal + Vector3.right * (side * halfWidthLocal * footSpread);
        Quaternion tip = Quaternion.AngleAxis(-waddleAngle * waddleAmount * s, Vector3.forward); // toward the planted foot
        Quaternion swivel = Quaternion.AngleAxis(twistAngle * waddleAmount * s, Vector3.up);    // other side forward
        Quaternion step = swivel * tip;

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            parts[i].localPosition = pivot + step * (partPos[i] - pivot);
            parts[i].localRotation = step * partRot[i];
        }
    }

    void FixedUpdate()
    {
        Step();
        Animate();
    }

    void Step()
    {
        if (gettingUp) return;

        // While fading it stops walking but keeps standing, so it does not
        // topple as it disappears.
        if (fading)
        {
            if (!IsDown) StayUpright();
            return;
        }

        if (!leftReported && body.position.y < fieldY - leftTableDepth)
        {
            leftReported = true;
            LeftTable?.Invoke();
            return;
        }

        // Dropping in: upright, but not walking yet.
        if (Time.time < holdUntil)
        {
            StayUpright();
            return;
        }

        if (IsDown)
        {
            // Get up after lying still for downTime.
            if (body.linearVelocity.magnitude < 0.05f && body.angularVelocity.magnitude < 0.5f)
            {
                if (stillSince < 0f) stillSince = Time.time;
                else if (Time.time - stillSince >= downTime) StartCoroutine(GetUp());
            }
            else stillSince = -1f;
            return;
        }

        Walk();
        StayUpright();
        Turn();
    }

    // A lying character is set back on its feet over getUpSeconds, like a toy
    // figure stood up by hand. (A spring cannot lift it: lying flat is its
    // lowest-energy pose.) It keeps its heading and stands on the floor.
    System.Collections.IEnumerator GetUp()
    {
        gettingUp = true;
        stillSince = -1f;
        body.isKinematic = true;

        Vector3 heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (heading.sqrMagnitude < 1e-4f) heading = Vector3.ProjectOnPlane(-transform.up, Vector3.up);
        if (heading.sqrMagnitude < 1e-4f) heading = Vector3.forward;
        Quaternion fromRot = body.rotation, toRot = Quaternion.LookRotation(heading.normalized, Vector3.up);
        Vector3 fromPos = body.position;
        Vector3 toPos = new Vector3(fromPos.x, fieldY + pivotAboveFeet + 0.002f, fromPos.z);

        for (float t = 0f; t < 1f && !fading; t += Time.fixedDeltaTime / Mathf.Max(0.01f, getUpSeconds))
        {
            float e = Mathf.SmoothStep(0f, 1f, t);
            body.MovePosition(Vector3.Lerp(fromPos, toPos, e));
            body.MoveRotation(Quaternion.Slerp(fromRot, toRot, e));
            yield return new WaitForFixedUpdate();
        }

        body.isKinematic = false;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        IsDown = false;
        gettingUp = false;
        if (HasTarget) SetTarget(Target); // fresh progress timer
    }

    Vector3 heading; // where it wants to face (flat, normalised), or zero

    void Walk()
    {
        Vector3 v = body.linearVelocity;
        Vector3 flat = new Vector3(v.x, 0f, v.z);
        Vector3 desired = Vector3.zero;
        turningInPlace = false;
        heading = Vector3.zero;

        if (HasTarget)
        {
            Vector3 to = Target - body.position;
            to.y = 0f;
            float distance = to.magnitude;
            if (distance <= arriveDistance)
            {
                HasTarget = false;
                ReachedTarget?.Invoke();
            }
            else
            {
                heading = to / distance;

                // Face the target first: turn on the spot, then walk.
                Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                float error = facing.sqrMagnitude > 1e-6f ? Vector3.Angle(facing, heading) : 0f;
                turningInPlace = faceBeforeWalking && error > faceAngle;
                if (!turningInPlace) desired = heading * speed;
                else progressSince = Time.time; // turning on the spot is not being stuck

                // No progress (a rod in the way, a pile of streakers): report it.
                if (distance < bestDistance - 0.01f) { bestDistance = distance; progressSince = Time.time; }
                else if (stuckSeconds > 0f && Time.time - progressSince > stuckSeconds)
                {
                    progressSince = Time.time;
                    Stuck?.Invoke();
                }
            }
        }

        Vector3 change = Vector3.ClampMagnitude(desired - flat, acceleration * Time.fixedDeltaTime);
        body.AddForce(change, ForceMode.VelocityChange);

        // Half a cycle per step. Walking: the rhythm follows the real speed.
        // Turning on the spot: it steps in place at the full rhythm.
        float rhythm = turningInPlace ? 1f : (speed > 0f ? Mathf.Clamp01(flat.magnitude / speed) : 0f);
        phase += stepsPerSecond * rhythm * Mathf.PI * Time.fixedDeltaTime;
    }

    // Turns to face `heading` (the target, or else the way it moves), fast
    // and without overshoot: the turn rate is set directly, slowing down for
    // the last few degrees. With nothing to face, it stops turning.
    void Turn()
    {
        Vector3 face = heading;
        if (face == Vector3.zero)
        {
            Vector3 v = body.linearVelocity;
            face = new Vector3(v.x, 0f, v.z);
            if (face.sqrMagnitude < 0.0004f) face = Vector3.zero; // below 2 cm/s: hold
        }

        float rate = 0f;
        Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (face != Vector3.zero && facing.sqrMagnitude > 1e-6f)
        {
            float error = Vector3.SignedAngle(facing, face, Vector3.up);
            rate = Mathf.Clamp(error * 10f, -turnSpeed, turnSpeed); // reaches it in about 0.1 s at the end
        }

        Vector3 w = body.angularVelocity;
        w.y = rate * Mathf.Deg2Rad;
        body.angularVelocity = w;
    }

    void StayUpright()
    {
        // The body stays upright; the waddle is on the model (see Animate).
        Vector3 desiredUp = Vector3.up;

        // Spring-damper toward desiredUp (scaled by inertia, so mass and shape
        // do not change how it feels).
        Vector3 axis = Vector3.Cross(transform.up, desiredUp);
        // Upside down, the cross product is zero: roll over its own side.
        if (Vector3.Dot(transform.up, desiredUp) < -0.9f) axis = transform.right;
        Vector3 w = body.angularVelocity;
        Vector3 uprightTorque = axis * uprightStrength - Vector3.ProjectOnPlane(w, Vector3.up) * uprightDamping;

        // Turning about the vertical axis is Turn()'s job.
        body.AddTorque(uprightTorque, ForceMode.Acceleration);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (fading || body.mass <= 0f) return;
        if (Time.time < holdUntil) return; // the landing of a drop is not a hit
        float deltaV = collision.impulse.magnitude / body.mass;
        if (deltaV > tumbleSpeed)
        {
            IsDown = true;
            stillSince = -1f;
        }
    }

    /// <summary>Fades it away and destroys it. It stops walking and standing.</summary>
    public void FadeAndDestroy()
    {
        if (fading) return;
        fading = true;
        HasTarget = false;
        StartCoroutine(FadeUtil.Fade(gameObject, fadeSeconds));
    }
}
