using UnityEngine;

/// <summary>
/// Makes every figure of the target team wider along its rod. The rods
/// shorten their travel so the outer figures stay inside the side walls.
/// Works with the other figure augments.
/// </summary>
[CreateAssetMenu(fileName = "WiderPlayers", menuName = "FoolsBall/Augments/Wider Players")]
public class WiderPlayersAugment : RodFiguresAugment
{
    [Tooltip("Multiplies each figure's width along the rod.")]
    public float scale = 1.5f;

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        FiguresOn(ctx, targets).Count > 0;

    public override Activation Begin(AugmentContext ctx, TeamMask targets) =>
        Apply(FiguresOn(ctx, targets), () => new FigureModifier { widthScale = scale });
}
