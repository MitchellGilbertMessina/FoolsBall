using UnityEngine;

/// <summary>
/// The two midfield (Front) rods jump over each other and swap places. Each
/// team keeps its own rod, controls and figures, facing the same way. When it
/// ends, the rods swap again, also when the table layout (TableLayout) changed
/// in between.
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

        Swap(red, blue, height, extraHeight, duration);
        return new Run { red = red, blue = blue, height = height, extraHeight = extraHeight, duration = duration };
    }

    /// <summary>The two rods jump to each other's place, from wherever they are now.</summary>
    public static void Swap(FoosballController red, FoosballController blue, float height, float extraHeight, float duration)
    {
        if (red == null || blue == null) return;
        float redHome = red.HomeZ;
        red.JumpTo(blue.HomeZ, height + extraHeight, duration);
        blue.JumpTo(redHome, height, duration);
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
        public float height, extraHeight, duration;

        public override void End() => Swap(red, blue, height, extraHeight, duration);
    }
}
