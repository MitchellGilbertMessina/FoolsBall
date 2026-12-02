using UnityEngine;

/// <summary>
/// Splits the target team's goal into two goals, each EndWall.splitWidthScale
/// (2/3) of the full width, with a wall block between them, so scoring gets
/// easier. The block's width is EndWall.splitGap. Works with the other goal
/// augments.
/// </summary>
[CreateAssetMenu(fileName = "SplitGoal", menuName = "FoolsBall/Augments/Split Goal")]
public class SplitGoalAugment : EndWallAugment
{
    public override Activation Begin(AugmentContext ctx, TeamMask targets) =>
        Apply(ctx, targets, _ => new GoalModifier { split = true });
}
