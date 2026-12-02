using UnityEngine;

/// <summary>
/// Different Ball: while it is in play, every serve fires this ball type.
/// Make one asset per type (Big Ball, Small Ball, Bouncy Ball, Heavy Ball,
/// Misshapen Ball), each with a prefab variant of the ball. They share this
/// class, so only one ball type is in play at a time. It acts on the whole
/// table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "BallType", menuName = "FoolsBall/Augments/Different Ball")]
public class BallTypeAugment : AugmentDefinition
{
    [Tooltip("A prefab variant of the ball (with BallBehaviour) that serves fire while this is in play.")]
    public GameObject ballPrefab;
    [Tooltip("Optional. Each ball fired picks at random among Ball Prefab and these, for a type with several looks (Misshapen Ball: one prefab per shape).")]
    public GameObject[] otherBallPrefabs;

    public BallTypeAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        ballPrefab != null && ctx.Match != null;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { match = ctx.Match, modifier = new ServeModifier { ballPrefab = ballPrefab, otherBallPrefabs = otherBallPrefabs } };
        run.match.AddServeModifier(run.modifier);
        return run;
    }

    class Run : Activation
    {
        public FoosballGameManager match;
        public ServeModifier modifier;

        public override void End()
        {
            if (match != null) match.RemoveServeModifier(modifier);
        }
    }
}
