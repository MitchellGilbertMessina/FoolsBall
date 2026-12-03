using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Different Ball: the next serves (by either team) fire this ball type. After
/// Serves of them it ends by itself, and serves fire the regular ball again.
/// Balls already on the table stay as they are.
/// Make one asset per type (Big Ball, Small Ball, Bouncy Ball, Heavy Ball,
/// Misshapen Ball), each with a prefab variant of the ball. Random Balls lists
/// the other types in Other Types. They share this class, so only one of them
/// is in play at a time. It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "BallType", menuName = "FoolsBall/Augments/Different Ball")]
public class BallTypeAugment : AugmentDefinition
{
    [Tooltip("A prefab variant of the ball (with BallBehaviour) that serves fire while this is in play.")]
    public GameObject ballPrefab;
    [Tooltip("Optional. Each ball fired picks at random among Ball Prefab and these, for a type with several looks (Misshapen Ball: one prefab per shape).")]
    public GameObject[] otherBallPrefabs;
    [Tooltip("Optional, for Random Balls. Each ball fired picks at random among this ball type and these, with equal chances.")]
    public BallTypeAugment[] otherTypes;
    [Tooltip("Serves this ball type lasts, both teams together (0 = until the cap or a reset ends it).")]
    [Min(0)] public int serves = 6;

    public BallTypeAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        ballPrefab != null && ctx.Match != null;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run
        {
            match = ctx.Match,
            modifier = MakeModifier(),
            limit = serves,
        };
        run.match.AddServeModifier(run.modifier);
        run.match.Served += run.CountServe;
        return run;
    }

    // The other types give only their own balls, so two assets that list each
    // other cannot loop.
    ServeModifier MakeModifier()
    {
        ServeModifier own = OwnBalls();
        if (otherTypes == null) return own;
        own.otherTypes = new List<ServeModifier>();
        foreach (BallTypeAugment type in otherTypes)
            if (type != null && type.ballPrefab != null) own.otherTypes.Add(type.OwnBalls());
        return own;
    }

    ServeModifier OwnBalls() => new ServeModifier { ballPrefab = ballPrefab, otherBallPrefabs = otherBallPrefabs };

    class Run : Activation
    {
        public FoosballGameManager match;
        public ServeModifier modifier;
        public int limit;
        int served;

        public override bool Finished => limit > 0 && served >= limit;

        // The last serve takes the ball type away at once: both teams can
        // serve in one frame, before the manager ends this augment.
        public void CountServe(FoosTeam team)
        {
            served++;
            if (Finished) match.RemoveServeModifier(modifier);
        }

        public override void End()
        {
            if (match == null) return;
            match.Served -= CountServe;
            match.RemoveServeModifier(modifier);
        }
    }
}
