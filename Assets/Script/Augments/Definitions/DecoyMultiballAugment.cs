using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Decoy Multiball: the next serve (by either team) fires the real ball and
/// all the decoys in one go. Decoys look like the real ball (they use the
/// current ball type), cannot score, and do not count toward the serve limit.
/// The real ball gets a slightly different material. Later presses fire
/// normal real balls.
///
/// It ends by itself when its serve has happened and all its decoys are gone
/// (after a goal, every ball fades). If the cap or a reset ends it before the
/// serve, nothing is fired. It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "DecoyMultiball", menuName = "FoolsBall/Augments/Decoy Multiball")]
public class DecoyMultiballAugment : AugmentDefinition
{
    [Tooltip("Decoys fired with the real ball.")]
    [Min(0)] public int decoys = 19;
    [Tooltip("The real ball's look, so a sharp eye can find it.")]
    public Material realBallMaterial;

    public DecoyMultiballAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) => ctx.Match != null;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { match = ctx.Match };
        run.modifier = new ServeModifier
        {
            decoys = decoys,
            realBallMaterial = realBallMaterial,
            oneShot = true,
            Served = fired => run.fired = fired,
        };
        run.match.AddServeModifier(run.modifier);
        return run;
    }

    class Run : Activation
    {
        public FoosballGameManager match;
        public ServeModifier modifier;
        public List<BallBehaviour> fired; // null until the serve

        public override bool Finished
        {
            get
            {
                if (fired == null) return false;
                foreach (BallBehaviour b in fired)
                    if (b != null && b.InPlay) return false;
                return true;
            }
        }

        // Before the serve: take the modifier back, so nothing is fired.
        // After it: the decoys are already on their own; a goal fades them.
        public override void End()
        {
            if (match != null) match.RemoveServeModifier(modifier);
        }
    }
}
