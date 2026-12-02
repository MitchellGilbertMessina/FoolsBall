using UnityEngine;

/// <summary>
/// Confetti for a goal: a burst of paper pieces sprays out of the goal where
/// the ball went in, up and into the field, in the scoring team's colours.
/// The pieces fall under gravity with drag, spin and flutter, bounce off the
/// pitch, figures and walls, settle, and fade.
///
/// It builds its own particle system for each goal, so every setting is here;
/// only a particle material is needed (for example a material with the shader
/// "Universal Render Pipeline/Particles/Unlit"). Particle collisions are
/// one-way: confetti lands on the figures but never pushes a ball or a rod.
/// </summary>
public class GoalConfetti : MonoBehaviour
{
    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;
    [Tooltip("Particle material (shader 'Universal Render Pipeline/Particles/Unlit' works). Its colour is multiplied by the team colours.")]
    public Material material;

    [Header("Burst")]
    [Min(1)] public int count = 250;
    [Tooltip("Random launch speed (m/s): min and max.")]
    public Vector2 speed = new Vector2(1f, 2.5f);
    [Tooltip("Half-angle (degrees) of the spray cone.")]
    [Range(0f, 89f)] public float spreadAngle = 35f;
    [Tooltip("0 = straight into the field, 1 = straight up.")]
    [Range(0f, 1f)] public float upward = 0.6f;

    [Header("Pieces")]
    [Tooltip("Random piece size (m): min and max.")]
    public Vector2 size = new Vector2(0.006f, 0.014f);
    [Tooltip("Seconds a piece lives (it fades during the last part).")]
    public float lifetime = 3.5f;

    [Header("Physics")]
    [Tooltip("1 = full gravity. Paper falls slowly.")]
    public float gravity = 0.35f;
    [Tooltip("Air drag: higher = slows down sooner.")]
    public float drag = 1.5f;
    [Tooltip("Random flutter strength.")]
    public float flutter = 0.4f;
    [Tooltip("How much a piece bounces off what it hits (0 = none).")]
    [Range(0f, 1f)] public float bounce = 0.25f;
    [Tooltip("What the confetti collides with.")]
    public LayerMask collidesWith = ~0;

    [Header("Colours (random between the two)")]
    public Color redA = new Color(1f, 0.25f, 0.25f);
    public Color redB = new Color(1f, 0.82f, 0.3f);
    public Color blueA = new Color(0.25f, 0.55f, 1f);
    public Color blueB = new Color(0.95f, 0.95f, 1f);

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match != null) match.GoalScoredAt += Burst;
        else Debug.LogWarning($"{name}: GoalConfetti found no FoosballGameManager.", this);
        if (material == null) Debug.LogWarning($"{name}: GoalConfetti has no material; the confetti will not render.", this);
    }

    void OnDisable()
    {
        if (match != null) match.GoalScoredAt -= Burst;
    }

    [ContextMenu("Test Burst (Red, at the blue goal)")]
    void TestBurst()
    {
        if (!Application.isPlaying) return;
        EndWall wall = EndWall.For(FoosTeam.Blue);
        Burst(FoosTeam.Red, wall != null ? wall.transform.position : transform.position);
    }

    void Burst(FoosTeam scoringTeam, Vector3 where)
    {
        // Into the field from the goal that was scored in, tilted up.
        EndWall wall = EndWall.For(scoringTeam.Opponent());
        Vector3 intoField = wall != null ? -wall.transform.forward : Vector3.forward;
        intoField.y = 0f;
        intoField = intoField.sqrMagnitude > 1e-6f ? intoField.normalized : Vector3.forward;
        Vector3 direction = Vector3.Slerp(intoField, Vector3.up, upward);

        var go = new GameObject("Goal Confetti");
        go.transform.SetPositionAndRotation(where, Quaternion.LookRotation(direction));
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // configure before playing

        Configure(ps, scoringTeam == FoosTeam.Red ? redA : blueA, scoringTeam == FoosTeam.Red ? redB : blueB);
        ps.Play();
    }

    void Configure(ParticleSystem ps, Color a, Color b)
    {
        var main = ps.main;
        main.duration = 1f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.75f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count;
        main.stopAction = ParticleSystemStopAction.Destroy; // the object goes when the last piece has faded

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, short.MaxValue)) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone; // sprays along the object's forward (local +Z)
        shape.angle = spreadAngle;
        shape.radius = 0.02f;

        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.drag = drag;
        limit.multiplyDragByParticleSize = false;
        limit.multiplyDragByParticleVelocity = true;

        var spin = ps.rotationOverLifetime;
        spin.enabled = true;
        spin.separateAxes = true;
        float s = Mathf.PI * 4f; // up to two turns a second
        spin.x = new ParticleSystem.MinMaxCurve(-s, s);
        spin.y = new ParticleSystem.MinMaxCurve(-s, s);
        spin.z = new ParticleSystem.MinMaxCurve(-s, s);

        var noise = ps.noise;
        noise.enabled = flutter > 0f;
        noise.strength = flutter;
        noise.frequency = 1.5f;
        noise.scrollSpeed = 0.5f;
        noise.quality = ParticleSystemNoiseQuality.Medium;

        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.collidesWith = collidesWith;
        collision.dampen = 0.5f;
        collision.bounce = bounce;
        collision.lifetimeLoss = 0f;
        collision.radiusScale = 0.5f;

        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh; // flat paper pieces that tumble in 3D
        renderer.mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        renderer.alignment = ParticleSystemRenderSpace.World;
        if (material != null) renderer.sharedMaterial = material;
    }
}
