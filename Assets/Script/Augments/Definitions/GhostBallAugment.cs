using System.Collections;
using UnityEngine;

/// <summary>
/// Ghost Ball: every real ball in play (also balls served during the effect)
/// pulses between visible and invisible. Decoys stay solid unless
/// includeDecoys is on. Lasts `duration` seconds, then ends by itself; the
/// balls get their normal materials back.
/// It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "GhostBall", menuName = "FoolsBall/Augments/Ghost Ball")]
public class GhostBallAugment : AugmentDefinition
{
    [Tooltip("Seconds the effect lasts (0 = until the cap or a reset ends it).")]
    public float duration = 30f;
    [Tooltip("Seconds for one pulse (visible → invisible → visible).")]
    public float period = 2f;
    [Tooltip("Part of each pulse (0..1) a ball is fully invisible.")]
    [Range(0f, 0.9f)] public float hiddenFraction = 0.3f;
    [Tooltip("Decoys pulse too.")]
    public bool includeDecoys;

    public GhostBallAugment() { scope = AugmentScope.Table; }

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { ctx = ctx, def = this, startTime = Time.time };
        run.routine = ctx.Host.StartCoroutine(run.Haunt());
        return run;
    }

    class Run : Activation
    {
        public AugmentContext ctx;
        public GhostBallAugment def;
        public Coroutine routine;
        public float startTime;
        bool ended;

        public override bool Finished => def.duration > 0f && Time.time - startTime >= def.duration;

        // Every frame: any ball in play without a ghost gets one (new serves).
        public IEnumerator Haunt()
        {
            while (!ended)
            {
                foreach (BallBehaviour ball in BallBehaviour.Active)
                {
                    if (ball == null || !ball.InPlay) continue;
                    if (!ball.canScore && !def.includeDecoys) continue;
                    if (ball.TryGetComponent(out BallGhost _)) continue;
                    BallGhost g = ball.gameObject.AddComponent<BallGhost>();
                    g.period = def.period;
                    g.hiddenFraction = def.hiddenFraction;
                }
                yield return null;
            }
        }

        public override void End()
        {
            ended = true;
            if (routine != null) ctx.Host.StopCoroutine(routine);
            foreach (BallBehaviour ball in BallBehaviour.Active)
                if (ball != null && ball.TryGetComponent(out BallGhost g)) Object.Destroy(g); // restores its materials
        }
    }
}
