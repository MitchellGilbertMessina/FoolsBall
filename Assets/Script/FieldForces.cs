using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The pitch as a gentle, invisible landscape. Each physics step, every ball
/// in play is pulled downhill with g × tan(slope), as on a real tilted table,
/// times the ball's fieldForceScale (1 for most types; higher for balls that
/// do not roll well). The landscape is three shapes:
///
///  - Rod valleys: each rod line is a shallow trough, with a crest halfway to
///    the next rod. A ball can rest on a rod line (in reach of a figure) but
///    never between rods. The rod lines are read every step, so the valleys
///    follow rods that move (Midfield Switch).
///  - Side ramps: a slope away from each side wall, within sideBand.
///  - Corner ramps: an extra slope out of each corner, within cornerBand.
///
/// Stall nudge: a ball that sits still for stallTime gets a small push
/// downhill. A ball on flat ground (on a rod line) is already in reach and is
/// not nudged.
///
/// It lives on the Systems prefab. If the scene has none, a default one is
/// created and a warning is logged. Select it to see downhill arrows.
/// Field axes: X runs along the rods (side wall to side wall), Z goal to goal.
/// </summary>
public class FieldForces : MonoBehaviour
{
    [Header("Field bounds")]
    [Tooltip("Object whose collider/renderer marks the playing surface. Found by name 'Field' if empty.")]
    public Transform field;
    [Tooltip("Shrink the bounds by this much on each side (to account for wall thickness).")]
    public float inset = 0.0f;

    [Header("Rod valleys")]
    [Tooltip("Steepest slope (degrees) of the rod valleys. All crests have the same height, so this slope is reached in the narrowest gap between rods; wider gaps are gentler. 0 on a rod line.")]
    [Range(0f, 10f)] public float rodSlope = 1.5f;

    [Header("Rolling resistance")]
    [Tooltip("Slows every rolling ball by this much (m/s²), as on a real table, so a ball settles in its valley instead of rolling to and fro. Small next to a shot.")]
    public float rollingResistance = 0.05f;

    [Header("Side ramps")]
    [Tooltip("Slope (degrees) at a side wall, falling to 0 at Side Band.")]
    [Range(0f, 20f)] public float sideSlope = 3f;
    [Tooltip("How far (m) from a side wall the ramp reaches.")]
    public float sideBand = 0.04f;

    [Header("Corner ramps")]
    [Tooltip("Extra slope (degrees) out of each corner.")]
    [Range(0f, 20f)] public float cornerSlope = 4f;
    [Tooltip("How far (m) from both a side wall and an end wall counts as the corner.")]
    public float cornerBand = 0.06f;

    [Header("Stall nudge")]
    [Tooltip("Below this speed (m/s) a ball counts as still.")]
    public float stallSpeed = 0.04f;
    [Tooltip("Seconds still before it gets nudged.")]
    public float stallTime = 3f;
    [Tooltip("Speed (m/s) of the nudge, downhill.")]
    public float stallNudge = 0.08f;

    [Header("Gizmo")]
    [Tooltip("Spacing (m) of the downhill arrows drawn when this object is selected.")]
    public float gizmoSpacing = 0.04f;

    Bounds bounds;
    bool hasBounds;
    readonly Dictionary<BallBehaviour, float> stalledSince = new Dictionary<BallBehaviour, float>();
    readonly List<float> rodLines = new List<float>();
    float crestHeight; // the same for every crest, so a ball cannot roll over one into the next valley

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnsureExists()
    {
        if (FindAnyObjectByType<FieldForces>() != null) return;
        Debug.LogWarning("FieldForces: the scene has none, so a default one was created. Add the Systems prefab to the scene.");
        new GameObject("FieldForces (auto)").AddComponent<FieldForces>();
    }

    // Two copies would push every ball twice, so only the first one runs.
    static FieldForces instance;

    /// <summary>The FieldForces in the scene, or null.</summary>
    public static FieldForces Instance => instance;

    // Extra tilts added by augments (Tilted Table): a downhill vector (x, z)
    // whose length is tan(angle), on the whole field or one half of it.
    struct Tilt { public Vector2 downhill; public float maxSpeed; public Vector2 stopPoint; public bool hasStop; public float lip; }
    readonly Dictionary<object, Tilt> tilts = new Dictionary<object, Tilt>();

    /// <summary>
    /// Adds (or replaces) a tilt. downhill is the world (x, z) direction a
    /// ball is pushed; its length is tan(angle).
    ///  - maxSpeed: the tilt only creeps a ball: its push fades to zero as the
    ///    ball's speed downhill reaches maxSpeed, so a ball never builds up
    ///    enough speed to coast over a rod valley (fast shots get no push).
    ///  - stopPoint: when set, the tilt stops at the line through this (x, z)
    ///    point across the downhill direction (for example a goalie's rod
    ///    line).
    ///  - lip: past that line the push turns round, lip times as strong, like
    ///    the table rising in front of the goal: a drifting ball stops there,
    ///    a real shot goes through. 0 = no push past the line.
    /// </summary>
    public void SetTilt(object owner, Vector2 downhill, float maxSpeed, Vector2? stopPoint = null, float lip = 0f) =>
        tilts[owner] = new Tilt
        {
            downhill = downhill,
            maxSpeed = maxSpeed,
            stopPoint = stopPoint ?? Vector2.zero,
            hasStop = stopPoint.HasValue,
            lip = lip,
        };

    // The tilts' push on one ball (acceleration / g): creeping only, and
    // only before each tilt's stop line.
    Vector2 TiltPush(Vector2 position, Vector2 velocity)
    {
        Vector2 push = Vector2.zero;
        foreach (Tilt t in tilts.Values)
        {
            float tan = t.downhill.magnitude;
            if (tan < 1e-6f) continue;
            Vector2 dir = t.downhill / tan;
            if (t.hasStop && Vector2.Dot(position - t.stopPoint, dir) >= 0f)
            {
                push -= t.downhill * t.lip; // past the line: the lip pushes back
                continue;
            }
            float along = Vector2.Dot(velocity, dir);
            float factor = t.maxSpeed > 0f ? Mathf.Clamp01(1f - along / t.maxSpeed) : 1f;
            push += t.downhill * factor;
        }
        return push;
    }

    public void RemoveTilt(object owner) => tilts.Remove(owner);

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning($"Two FieldForces: '{instance.name}' and '{name}'. The one on '{name}' is disabled.");
            enabled = false;
            return;
        }
        instance = this;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Start()
    {
        hasBounds = TryFindBounds(out bounds);
        if (!hasBounds)
            Debug.LogWarning("FieldForces: couldn't find the field's bounds; set 'field' in the Inspector.");
    }

    bool TryFindBounds(out Bounds b)
    {
        b = default;
        Transform f = field;
        if (f == null)
        {
            var go = GameObject.Find("Field");
            if (go != null) f = go.transform;
        }
        if (f == null) return false;
        if (f.TryGetComponent(out Collider col)) { b = col.bounds; return true; }
        if (f.TryGetComponent(out Renderer rend)) { b = rend.bounds; return true; }
        return false;
    }

    // ---------------- PHYSICS ----------------

    void FixedUpdate()
    {
        if (!hasBounds) return;
        CollectRodLines(RodInputHub.Rods);
        float g = Physics.gravity.magnitude;

        foreach (BallBehaviour ball in BallBehaviour.Active)
        {
            if (ball == null || !ball.InPlay) continue;
            Rigidbody rb = ball.Body;
            if (rb == null || rb.isKinematic) continue;

            Vector3 p = rb.position;
            Vector2 slope = SlopeAt(p.x, p.z);
            // A ball that does not roll well (Misshapen) gets a stronger pull,
            // so it does not stay stuck. Augment tilts stay the same for all.
            Vector2 push = slope * ball.fieldForceScale + TiltPush(new Vector2(p.x, p.z), new Vector2(rb.linearVelocity.x, rb.linearVelocity.z));
            if (push != Vector2.zero)
                rb.AddForce(new Vector3(push.x, 0f, push.y) * g, ForceMode.Acceleration);

            RollingResistance(rb);
            Stall(ball, rb, slope, stallNudge * ball.fieldForceScale);
        }
    }

    // Opposes the horizontal motion; never reverses it.
    void RollingResistance(Rigidbody rb)
    {
        if (rollingResistance <= 0f) return;
        Vector3 v = rb.linearVelocity;
        v.y = 0f;
        float speed = v.magnitude;
        if (speed < 1e-5f) return;

        float dv = Mathf.Min(speed, rollingResistance * Time.fixedDeltaTime);
        rb.AddForce(-v / speed * dv, ForceMode.VelocityChange);
    }

    void Stall(BallBehaviour ball, Rigidbody rb, Vector2 slope, float nudge)
    {
        Vector3 v = rb.linearVelocity;
        v.y = 0f;
        if (v.magnitude >= stallSpeed)
        {
            stalledSince.Remove(ball);
            return;
        }

        if (!stalledSince.TryGetValue(ball, out float since))
        {
            stalledSince[ball] = Time.time;
            return;
        }
        if (Time.time - since < stallTime) return;

        stalledSince.Remove(ball);

        // On flat ground (a rod line) the ball is in reach: leave it.
        if (slope.sqrMagnitude < 1e-8f) return;

        Vector2 down = slope.normalized;
        Vector2 side = new Vector2(-down.y, down.x) * Random.Range(-0.3f, 0.3f);
        Vector2 dir = (down + side).normalized;
        rb.AddForce(new Vector3(dir.x, 0f, dir.y) * nudge, ForceMode.VelocityChange);
    }

    void CollectRodLines(IEnumerable<FoosballController> rods)
    {
        rodLines.Clear();
        foreach (FoosballController rod in rods)
            if (rod != null) rodLines.Add(rod.transform.position.z);
        rodLines.Sort();

        // All crests get the same height. The narrowest half-gap (rod to
        // crest, or outermost rod to the end of the field) has the steepest
        // slope, rodSlope; with a sine profile the height is tan × D × 2/π.
        crestHeight = 0f;
        if (rodLines.Count == 0) return;
        float minZ = bounds.min.z + inset, maxZ = bounds.max.z - inset;
        float narrowest = Mathf.Min(rodLines[0] - minZ, maxZ - rodLines[rodLines.Count - 1]);
        for (int i = 0; i + 1 < rodLines.Count; i++)
            narrowest = Mathf.Min(narrowest, (rodLines[i + 1] - rodLines[i]) / 2f);
        if (narrowest > 1e-4f)
            crestHeight = Tan(rodSlope) * narrowest * 2f / Mathf.PI;
    }

    /// <summary>
    /// The downhill direction at (x, z) on the field, as an (x, z) vector
    /// whose length is tan(slope). Zero on flat ground.
    /// </summary>
    Vector2 SlopeAt(float x, float z)
    {
        float minX = bounds.min.x + inset, maxX = bounds.max.x - inset;
        float minZ = bounds.min.z + inset, maxZ = bounds.max.z - inset;
        Vector2 s = Vector2.zero;

        // ---- rod valleys (along z) ----
        if (crestHeight > 0f && rodLines.Count > 0)
        {
            int nearest = 0;
            for (int i = 1; i < rodLines.Count; i++)
                if (Mathf.Abs(z - rodLines[i]) < Mathf.Abs(z - rodLines[nearest])) nearest = i;

            float rod = rodLines[nearest];
            float d = z - rod;
            // Distance from this rod line to the crest on the ball's side:
            // half the gap to the next rod, or the end of the field.
            float crest = d >= 0f
                ? (nearest + 1 < rodLines.Count ? (rodLines[nearest + 1] - rod) / 2f : maxZ - rod)
                : (nearest > 0 ? (rod - rodLines[nearest - 1]) / 2f : rod - minZ);

            // Height h(d) = crestHeight × (1 − cos(90° × d / crest)): 0 on the
            // rod line, crestHeight at the crest. Its slope is the sine below.
            if (crest > 1e-4f && Mathf.Abs(d) > 1e-5f)
            {
                float t = Mathf.Clamp01(Mathf.Abs(d) / crest);
                float steepest = crestHeight * Mathf.PI / (2f * crest);
                s.y -= Mathf.Sign(d) * steepest * Mathf.Sin(0.5f * Mathf.PI * t);
            }
        }

        // ---- side ramps (along x) ----
        float dLow = x - minX, dHigh = maxX - x;
        if (sideBand > 0f)
        {
            if (dLow < sideBand) s.x += Tan(sideSlope) * (1f - Mathf.Clamp01(dLow / sideBand));
            if (dHigh < sideBand) s.x -= Tan(sideSlope) * (1f - Mathf.Clamp01(dHigh / sideBand));
        }

        // ---- corner ramps: near a side wall AND an end wall, out of the corner ----
        float dzLow = z - minZ, dzHigh = maxZ - z;
        if (cornerBand > 0f && Mathf.Min(dLow, dHigh) < cornerBand && Mathf.Min(dzLow, dzHigh) < cornerBand)
        {
            Vector2 away = new Vector2(dLow < dHigh ? 1f : -1f, dzLow < dzHigh ? 1f : -1f).normalized;
            s += away * Tan(cornerSlope);
        }

        return s;
    }

    static float Tan(float degrees) => Mathf.Tan(degrees * Mathf.Deg2Rad);

    // ---------------- EDITOR ----------------

    void OnDrawGizmosSelected()
    {
        // In edit mode the rods are not registered yet, so find them.
        if (!Application.isPlaying)
        {
            if (!TryFindBounds(out bounds)) return;
            CollectRodLines(FindObjectsByType<FoosballController>(FindObjectsSortMode.None));
        }
        else if (!hasBounds) return;

        float step = Mathf.Max(0.01f, gizmoSpacing);
        float steepest = Mathf.Max(Tan(rodSlope), Tan(sideSlope) + Tan(cornerSlope), 1e-4f);
        float y = bounds.max.y + 0.005f;

        for (float x = bounds.min.x + inset + step / 2f; x < bounds.max.x - inset; x += step)
        for (float z = bounds.min.z + inset + step / 2f; z < bounds.max.z - inset; z += step)
        {
            Vector2 s = SlopeAt(x, z) + TiltPush(new Vector2(x, z), Vector2.zero); // a resting ball
            float k = s.magnitude / steepest;
            if (k < 0.02f) continue;

            Gizmos.color = Color.Lerp(new Color(0f, 1f, 1f, 0.6f), new Color(1f, 0.4f, 0f, 0.9f), k);
            Vector3 from = new Vector3(x, y, z);
            Vector3 to = from + new Vector3(s.x, 0f, s.y).normalized * (step * 0.8f * Mathf.Clamp01(k));
            Gizmos.DrawLine(from, to);
            Gizmos.DrawSphere(to, step * 0.06f);
        }
    }
}
