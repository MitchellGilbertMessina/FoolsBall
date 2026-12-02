using UnityEngine;

/// <summary>
/// The two midfield (Front) rods jump over each other and swap places. Each
/// team keeps its own rod, controls and figures, facing the same way, so red's
/// midfielders now stand in front of the blue goal. When it ends, the rods
/// jump back.
///
/// It always acts on both teams (scope Table).
/// </summary>
[CreateAssetMenu(fileName = "MidfieldSwitch", menuName = "FoolsBall/Augments/Midfield Switch")]
public class MidfieldSwitchAugment : AugmentDefinition
{
    [Tooltip("How high (m) the blue rod rises at the middle of the jump.")]
    public float height = 0.15f;
    [Tooltip("The red rod rises this much (m) higher, so the rods pass over each other instead of meeting in the middle.")]
    public float extraHeight = 0.15f;
    [Tooltip("Seconds the jump takes.")]
    public float duration = 0.8f;

    // New assets act on the whole table. (An asset can still be set to
    // OneTeam in the Inspector, but Begin switches both rods anyway.)
    public MidfieldSwitchAugment() { scope = AugmentScope.Table; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        Midfield(ctx, FoosTeam.Red) != null && Midfield(ctx, FoosTeam.Blue) != null;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        FoosballController red = Midfield(ctx, FoosTeam.Red);
        FoosballController blue = Midfield(ctx, FoosTeam.Blue);

        var run = new Run
        {
            red = red, blue = blue,
            redHome = red.HomeZ, blueHome = blue.HomeZ,
            redHeight = height + extraHeight, blueHeight = height,
            duration = duration,
        };
        red.JumpTo(run.blueHome, run.redHeight, duration);
        blue.JumpTo(run.redHome, run.blueHeight, duration);
        return run;
    }

    /// <summary>The team's only Front rod, or null when it has none or more than one.</summary>
    static FoosballController Midfield(AugmentContext ctx, FoosTeam team)
    {
        var rods = ctx.Rods(team.Mask(), FoosRow.Front);
        return rods.Count == 1 ? rods[0] : null;
    }

    class Run : Activation
    {
        public FoosballController red, blue;
        public float redHome, blueHome, redHeight, blueHeight, duration;

        // Back to the homes recorded at Begin, from wherever the rods are now
        // (also in the middle of the first jump). The same heights keep the
        // rods apart on the way back.
        public override void End()
        {
            if (red != null) red.JumpTo(redHome, redHeight, duration);
            if (blue != null) blue.JumpTo(blueHome, blueHeight, duration);
        }
    }
}
