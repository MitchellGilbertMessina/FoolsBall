using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Wandering Referee: one referee walks on from a side wall and waddles to
/// random points on the pitch, with short pauses. The ball bounces off it; a
/// hard hit (a spinning rod) knocks it flying, and it gets up again.
///
/// It is gone for good when it leaves the table (kicked into a goal hole; the
/// walls and lid keep it in otherwise) or after `lifetime` seconds. Then it
/// fades and the augment ends by itself. The cap or a reset also fades it.
/// It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "Referee", menuName = "FoolsBall/Augments/Referee")]
public class RefereeAugment : AugmentDefinition
{
    [Tooltip("The referee prefab: a model with a Rigidbody and a Waddler.")]
    public Waddler prefab;
    [Tooltip("Walking speed (m/s); set on the referee's Waddler.")]
    public float speed = 0.3f;
    [Tooltip("Seconds before the referee fades for good and the augment ends.")]
    public float lifetime = 60f;
    [Tooltip("The referee's waddle, put on it when it spawns (overrides the prefab).")]
    public Waddler.Style waddle = new Waddler.Style
    {
        rollAngle = 25f, twistAngle = 35f, stepsPerSecond = 3f,
    };
    [Tooltip("Targets anywhere on the pitch, across rod lines. Needs the rod bars on a layer that does not collide with the referee's layer (Layer Collision Matrix). Off: it stays in the strip between two rods.")]
    public bool crossRods = true;
    [Tooltip("Random pause (s) at each point: min and max.")]
    public Vector2 pauseSeconds = new Vector2(0.5f, 2f);
    [Tooltip("Targets stay at least this far (m) from the walls.")]
    public float targetMargin = 0.05f;
    [Tooltip("It walks on this far (m) inside a side wall.")]
    public float spawnInset = 0.04f;
    [Tooltip("It keeps this far (m) from rod lines. The rod bars hang lower than the referee is tall, so they cut the pitch into strips; it stays in its strip.")]
    public float rodClearance = 0.05f;
    [Tooltip("A strip narrower than this (m) after the clearances is not used (for example, behind a goalie).")]
    public float minStripWidth = 0.03f;

    public RefereeAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        prefab != null && ctx.FieldBounds.size != Vector3.zero;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { ctx = ctx, def = this };
        run.Spawn();
        return run;
    }

    class Run : Activation
    {
        public AugmentContext ctx;
        public RefereeAugment def;
        Waddler referee;
        Coroutine pause;
        bool ended, gone;
        float startTime = Time.time;

        // Kicked into a goal, or its time is up: the manager then ends the
        // augment, and End fades the referee.
        public override bool Finished => gone || (def.lifetime > 0f && Time.time - startTime >= def.lifetime);

        public void Spawn()
        {
            Bounds b = ctx.FieldBounds;
            bool fromLeft = Random.value < 0.5f;
            float x = fromLeft ? b.min.x + def.spawnInset : b.max.x - def.spawnInset;
            Vector3 inward = fromLeft ? Vector3.right : Vector3.left;

            // A random strip between rod lines, so it never starts inside a rod bar.
            List<Vector2> strips = Strips();
            Vector2 strip = strips.Count > 0 ? strips[Random.Range(0, strips.Count)] : new Vector2(b.center.z, b.center.z);
            float z = Random.Range(strip.x, strip.y);

            referee = Object.Instantiate(def.prefab);
            referee.speed = def.speed;
            referee.ApplyStyle(def.waddle);
            referee.PlaceOn(new Vector3(x, b.max.y, z), Quaternion.LookRotation(inward));
            referee.ReachedTarget += OnReached;
            referee.LeftTable += OnLeftTable;
            referee.Stuck += NewTarget;
            NewTarget();
        }

        /// <summary>
        /// The usable z ranges between rod lines (and between the outer rods
        /// and the end walls), with the clearances taken off. Narrow ones are left out.
        /// </summary>
        List<Vector2> Strips() => ctx.RodStrips(def.targetMargin, def.rodClearance, def.minStripWidth);

        // Crossing rods: anywhere on the pitch (it still spawns in a strip, so
        // it never starts inside a figure). Otherwise a target in the strip it
        // stands in (or the nearest strip), because a solid rod bar stops it.
        void NewTarget()
        {
            if (ended || referee == null) return;
            if (def.crossRods)
            {
                referee.SetTarget(ctx.RandomPointOnField(def.targetMargin));
                return;
            }

            Bounds b = ctx.FieldBounds;
            float z = referee.transform.position.z;

            Vector2 best = new Vector2(z, z);
            float bestDistance = float.MaxValue;
            foreach (Vector2 s in Strips())
            {
                float d = z < s.x ? s.x - z : z > s.y ? z - s.y : 0f;
                if (d < bestDistance) { bestDistance = d; best = s; }
            }

            float x = Random.Range(b.min.x + def.targetMargin, b.max.x - def.targetMargin);
            referee.SetTarget(new Vector3(x, b.max.y, Random.Range(best.x, best.y)));
        }

        void OnReached()
        {
            if (ended) return;
            if (pause != null) ctx.Host.StopCoroutine(pause);
            pause = ctx.Host.StartCoroutine(PauseThenWalk());
        }

        IEnumerator PauseThenWalk()
        {
            yield return new WaitForSeconds(Random.Range(def.pauseSeconds.x, def.pauseSeconds.y));
            pause = null;
            NewTarget();
        }

        // Off the table (kicked into a goal hole): gone for good.
        void OnLeftTable()
        {
            if (ended) return;
            gone = true;
            Release();
        }

        void Release()
        {
            if (pause != null) { ctx.Host.StopCoroutine(pause); pause = null; }
            if (referee == null) return;
            referee.ReachedTarget -= OnReached;
            referee.LeftTable -= OnLeftTable;
            referee.Stuck -= NewTarget;
            referee.FadeAndDestroy();
            referee = null;
        }

        public override void End()
        {
            ended = true;
            Release();
        }
    }
}
