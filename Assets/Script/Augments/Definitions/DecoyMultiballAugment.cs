using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Decoy Multiball: the next serve (by either team) fires the real ball and
/// all the decoys in one go. Decoys are the current ball type (Heavy,
/// Bouncy, ...), tinted darker and always light; they cannot score and do not
/// count toward the serve limit. Later presses fire normal real balls.
///
/// It ends by itself when its serve has happened and all its decoys are gone:
/// a decoy drops away when it rolls into a goal, and fades by itself after
/// decoyLifetime seconds. If the cap or a reset ends it before the serve,
/// nothing is fired. It acts on the whole table (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "DecoyMultiball", menuName = "FoolsBall/Augments/Decoy Multiball")]
public class DecoyMultiballAugment : AugmentDefinition
{
    [Tooltip("Decoys fired with the real ball.")]
    [Min(0)] public int decoys = 19;
    [Tooltip("Seconds before each decoy fades away by itself (0 = never). A decoy that rolls into a goal first drops away at once.")]
    public float decoyLifetime = 45f;
    [Tooltip("Multiplies each decoy's colour: decoys look clearly darker than the real ball, so a sharp eye can find it (white = no change).")]
    public Color decoyTint = new Color(0.6f, 0.6f, 0.6f, 1f);
    [Tooltip("Mass (kg) of each decoy, whatever the ball type. The regular ball is 0.03. Lower: other balls knock decoys away more easily.")]
    [Min(0.001f)] public float decoyMass = 0.01f;
    [Tooltip("A decoy pops when a figure hits it this fast (m/s). 0 = never. A ball type that is harder to pop (Big Ball) stays harder.")]
    [Min(0f)] public float decoyPopSpeed = 0.8f;

    public DecoyMultiballAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) => ctx.Match != null;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { match = ctx.Match };
        run.modifier = new ServeModifier
        {
            decoys = decoys,
            decoyLifetime = decoyLifetime,
            decoyTint = decoyTint,
            decoyMass = decoyMass,
            decoyPopSpeed = decoyPopSpeed,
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
