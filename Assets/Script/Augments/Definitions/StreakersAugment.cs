using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Streakers: one by one, streakers drop in next to the top or bottom side
/// wall (picked at random for each one), into a random strip between the
/// rods, and run across to the opposite side wall, where they fade. Each runs
/// at its own random speed. They collide with rods and balls on the way, and a
/// hard hit knocks them flying.
///
/// The augment ends by itself when all streakers have dropped in and gone;
/// the cap or a reset ends it early and fades every streaker.
/// It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "Streakers", menuName = "FoolsBall/Augments/Streakers")]
public class StreakersAugment : AugmentDefinition
{
    [Tooltip("The streaker prefab: a model with a Rigidbody and a Waddler.")]
    public Waddler prefab;

    [Tooltip("Streakers in one effect.")]
    [Min(1)] public int count = 20;
    [Tooltip("About this many on screen at once, on average. The time between two streakers is worked out from it: one streaker's visible time (drop, landing, run, fade) divided by this. It sets only the timing; nothing limits how many appear.")]
    [Min(0.1f)] public float visibleAtOnce = 3f;
    [Tooltip("Random spread of the time between two streakers (0 = even, 0.4 = ±40%).")]
    [Range(0f, 0.9f)] public float intervalSpread = 0.4f;
    [Tooltip("Random running speed (m/s) of each streaker: min and max.")]
    public Vector2 speed = new Vector2(0.9f, 1.4f);
    [Tooltip("How fast (m/s²) a streaker reaches its running speed.")]
    public float acceleration = 6f;
    [Tooltip("The streakers' waddle, put on each one when it spawns (overrides the prefab).")]
    public Waddler.Style waddle = new Waddler.Style
    {
        rollAngle = 25f, twistAngle = 30f, stepsPerSecond = 6f,
    };

    [Header("Drop in")]
    [Tooltip("Height (m) above the pitch they drop from.")]
    public float dropHeight = 0.15f;
    [Tooltip("Seconds after the drop before it runs (the landing is not a hit).")]
    public float settleSeconds = 0.35f;

    [Header("Layout")]
    [Tooltip("They drop in this far (m) inside the side wall.")]
    public float wallInset = 0.04f;
    [Tooltip("They run this far (m) past the far side wall before they fade. Put the Streaker prefab on a layer that does not collide with the walls (Layer Collision Matrix), so they run straight through.")]
    public float exitDistance = 0.05f;
    [Tooltip("They keep this far (m) from rod lines (half a streaker's width plus half a figure's depth, with room to spare).")]
    public float rodClearance = 0.05f;
    [Tooltip("They keep this far (m) from the end walls.")]
    public float endMargin = 0.05f;
    [Tooltip("A strip narrower than this (m) after the clearances is not used.")]
    public float minStripWidth = 0.03f;
    [Tooltip("A streaker that has not reached the far side after this many seconds fades anyway (for example, trapped behind a figure).")]
    public float maxLifetime = 6f;

    public StreakersAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        prefab != null && ctx.FieldBounds.size != Vector3.zero &&
        ctx.RodStrips(endMargin, rodClearance, minStripWidth).Count > 0;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { ctx = ctx, def = this };
        run.routine = ctx.Host.StartCoroutine(run.DropIn());
        return run;
    }

    class Run : Activation
    {
        public AugmentContext ctx;
        public StreakersAugment def;
        public Coroutine routine;
        readonly Dictionary<Waddler, float> alive = new Dictionary<Waddler, float>(); // streaker -> spawn time
        readonly List<Waddler> expired = new List<Waddler>();
        bool ended, done;

        public override bool Finished => done;

        public IEnumerator DropIn()
        {
            float meanInterval = VisibleSeconds() / def.visibleAtOnce;
            for (int i = 0; i < def.count && !ended; i++)
            {
                SpawnOne();
                float spread = Random.Range(-def.intervalSpread, def.intervalSpread);
                float next = Time.time + meanInterval * (1f + spread);
                while (Time.time < next && !ended) { FadeExpired(); yield return null; }
            }

            // Wait for the last ones to cross (or time out).
            while (!ended && alive.Count > 0) { FadeExpired(); yield return null; }
            done = true;
            routine = null;
        }

        /// <summary>
        /// How long one streaker is on screen, on average: the fall, the
        /// settle, speeding up, the run across at the average speed, and the fade.
        /// </summary>
        float VisibleSeconds()
        {
            Bounds b = ctx.FieldBounds;
            float fall = Mathf.Sqrt(2f * Mathf.Max(0f, def.dropHeight) / Mathf.Max(0.1f, Physics.gravity.magnitude));
            float v = Mathf.Max(0.05f, (def.speed.x + def.speed.y) / 2f);
            float distance = b.size.x - def.wallInset + def.exitDistance;
            float speedUp = def.acceleration > 0f ? v / def.acceleration : 0f;
            float run = distance / v + speedUp / 2f; // speeding up costs about half its time
            float fade = def.prefab != null ? def.prefab.fadeSeconds : 1f;
            return fall + def.settleSeconds + run + fade;
        }

        void SpawnOne()
        {
            List<Vector2> strips = ctx.RodStrips(def.endMargin, def.rodClearance, def.minStripWidth);
            if (strips.Count == 0) return;

            Bounds b = ctx.FieldBounds;
            bool fromLow = Random.value < 0.5f; // the "bottom" or "top" side wall
            float startX = fromLow ? b.min.x + def.wallInset : b.max.x - def.wallInset;
            float endX = fromLow ? b.max.x + def.exitDistance : b.min.x - def.exitDistance;
            Vector3 facing = fromLow ? Vector3.right : Vector3.left;

            Vector2 strip = strips[Random.Range(0, strips.Count)];
            float z = Random.Range(strip.x, strip.y);
            float runSpeed = Random.Range(def.speed.x, def.speed.y);

            Waddler s = Object.Instantiate(def.prefab);
            s.speed = runSpeed;
            s.acceleration = def.acceleration;
            s.ApplyStyle(def.waddle);
            s.PlaceOn(new Vector3(startX, b.max.y, z), Quaternion.LookRotation(facing));
            s.Drop(def.dropHeight, def.settleSeconds);
            s.SetTarget(new Vector3(endX, b.max.y, z));
            s.ReachedTarget += () => Fade(s);
            s.LeftTable += () => Fade(s);
            s.Stuck += () => Fade(s); // for example, blocked by a wall that still collides
            alive[s] = Time.time;
        }

        // Drops streakers that are gone or too old. Reuses one list (no
        // allocation every frame).
        void FadeExpired()
        {
            expired.Clear();
            foreach (var pair in alive)
                if (pair.Key == null || (def.maxLifetime > 0f && Time.time - pair.Value > def.maxLifetime))
                    expired.Add(pair.Key);
            foreach (Waddler s in expired) Fade(s);
        }

        void Fade(Waddler s)
        {
            alive.Remove(s);
            if (s != null) s.FadeAndDestroy();
        }

        public override void End()
        {
            ended = true;
            if (routine != null) { ctx.Host.StopCoroutine(routine); routine = null; }
            foreach (Waddler s in new List<Waddler>(alive.Keys))
                Fade(s);
        }
    }
}
