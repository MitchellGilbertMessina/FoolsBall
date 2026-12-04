using UnityEngine;

public enum FoosRow { Back = 0, Front = 1 }

/// <summary>
/// One foosball rod. Reads a RodState from RodInputHub (Arduino rods or
/// mouse/keyboard; it doesn't know or care which) and moves/rotates itself.
///
/// The rod is driven as a kinematic Rigidbody in FixedUpdate, so the physics
/// engine knows how fast the figures are moving: a fast flick hits the ball
/// hard, a slow push nudges it. Interpolation keeps it visually smooth.
/// Hardware mapping and calibration live in SerialRodSource.
/// </summary>
public class FoosballController : MonoBehaviour
{
    [Header("Identity")]
    [Tooltip("Unique per rod. Input sources look rods up by this id.")]
    public int rodId = 0;
    public FoosTeam team = FoosTeam.Red;
    [Tooltip("Back = goalie row (nearest your own goal), Front = strikers.")]
    public FoosRow row = FoosRow.Back;

    [Header("Motion")]
    [Tooltip("Half-width of the rod's travel (m). When the rod has RodFigures, RodFigures sets this every physics step from the figures, so the outer figure stops at the side wall.")]
    public float slideRange = 0.3f;

    [Tooltip("1 or -1. Flips spin for rods that face the other way.")]
    public float rotationDirection = 1f;

    [Header("Smoothing")]
    [Tooltip("Seconds to catch up with the input. 0 = raw; ~0.02–0.05 = buttery; higher = floaty.")]
    public float slideSmoothTime = 0.025f;
    public float spinSmoothTime = 0.015f;

    /// <summary>The input this rod used this frame.</summary>
    public RodState Current { get; private set; }

    Rigidbody body;
    float baseY, baseZ;           // the rod's resting local position (it only slides on X)
    float slide, slideVel;        // smoothed local X
    float angle, angleVel;        // smoothed spin, degrees; keeps counting past 360

    // The last two inputs. Physics runs at another rate than the frames, so each
    // physics step takes its target from between them. Without this, a steady
    // turn speeds up and slows down on screen.
    float fromSlide, toSlide, fromAngle, toAngle;
    double fromTime, toTime;

    // A jump to a new rest position (Midfield Switch).
    bool jumping;
    float jumpFromZ, jumpToZ, jumpHeight, jumpStart, jumpDuration;
    float jumpFromLift;           // the height when the jump started (a jump can start mid-air)
    float lift;                   // extra height during a jump

    /// <summary>The rest position along the table (local z) that the rod is at, or is jumping to.</summary>
    public float HomeZ => jumping ? jumpToZ : baseZ;

    /// <summary>
    /// Moves the rod's rest position to homeZ along an arc: it rises by
    /// height at the middle of the jump. The rod keeps reading its input.
    /// A jump during a jump starts from where the rod is.
    /// </summary>
    public void JumpTo(float homeZ, float height, float duration)
    {
        if (duration <= 0f)
        {
            jumping = false;
            baseZ = homeZ;
            lift = 0f;
            return;
        }

        jumpFromZ = baseZ;
        jumpFromLift = lift;
        jumpToZ = homeZ;
        jumpHeight = height;
        jumpStart = Time.fixedTime;
        jumpDuration = duration;
        jumping = true;
    }

    void StepJump()
    {
        if (!jumping) return;

        float t = Mathf.Clamp01((Time.fixedTime - jumpStart) / jumpDuration);
        float ease = Mathf.SmoothStep(0f, 1f, t);
        baseZ = Mathf.Lerp(jumpFromZ, jumpToZ, ease);
        // A jump that starts mid-air comes down smoothly from that height.
        lift = Mathf.Lerp(jumpFromLift, 0f, ease) + jumpHeight * Mathf.Sin(Mathf.PI * t);

        if (t >= 1f)
        {
            baseZ = jumpToZ;
            lift = 0f;
            jumping = false;
        }
    }

    void Awake()
    {
        Vector3 p = transform.localPosition;
        baseY = p.y;
        baseZ = p.z;
        slide = p.x;

        // Kinematic: we drive it, physics just reads its motion. Child colliders
        // (the figures) become one compound collider on this body.
        if (!TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    void OnEnable() => RodInputHub.Register(this);
    void OnDisable() => RodInputHub.Unregister(this);

    void Update()
    {
        Current = RodInputHub.GetRod(rodId);

        fromTime = toTime;
        fromSlide = toSlide;
        fromAngle = toAngle;
        toTime = Time.timeAsDouble;
        toSlide = Current.slide;
        toAngle += Mathf.DeltaAngle(toAngle, Current.angle * rotationDirection);

        // Take off whole turns now and then, so the numbers stay small and exact.
        if (Mathf.Abs(toAngle) > 3600f)
        {
            float turns = 360f * Mathf.Round(toAngle / 360f);
            toAngle -= turns;
            fromAngle -= turns;
            angle -= turns;
        }
    }

    void FixedUpdate()
    {
        StepJump();

        float dt = Time.fixedDeltaTime;

        double frame = toTime - fromTime;
        float t = frame > 0 ? Mathf.Clamp01((float)((Time.fixedTimeAsDouble - toTime) / frame)) : 1f;
        float targetSlide = Mathf.Lerp(fromSlide, toSlide, t) * slideRange;
        float targetAngle = Mathf.Lerp(fromAngle, toAngle, t);

        slide = slideSmoothTime > 0f
            ? Mathf.SmoothDamp(slide, targetSlide, ref slideVel, slideSmoothTime, Mathf.Infinity, dt)
            : targetSlide;

        // The smoothing trails its target. When slideRange shrinks (RodFigures
        // adds or widens figures), keep the rod inside it at once, so the outer
        // figure never enters a side wall.
        if (Mathf.Abs(slide) > slideRange)
        {
            slide = Mathf.Clamp(slide, -slideRange, slideRange);
            slideVel = 0f;
        }

        angle = spinSmoothTime > 0f
            ? Mathf.SmoothDamp(angle, targetAngle, ref angleVel, spinSmoothTime, Mathf.Infinity, dt)
            : targetAngle;

        Vector3 localPos = new Vector3(slide, baseY + lift, baseZ);
        Quaternion localRot = Quaternion.Euler(-angle, 0, 90);

        Transform parent = transform.parent;
        Vector3 worldPos = parent != null ? parent.TransformPoint(localPos) : localPos;
        Quaternion worldRot = parent != null ? parent.rotation * localRot : localRot;

        body.MovePosition(worldPos);
        body.MoveRotation(worldRot);
    }
}
