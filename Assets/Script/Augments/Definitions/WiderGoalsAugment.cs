using UnityEngine;

/// <summary>Makes the target team's goal wider. Works with the other goal augments.</summary>
[CreateAssetMenu(fileName = "WiderGoals", menuName = "FoolsBall/Augments/Wider Goals")]
public class WiderGoalsAugment : EndWallAugment
{
    [Tooltip("Multiplies the goal's width. The end wall keeps a short wall piece at each side.")]
    [Min(0.5f)] public float scale = 1.6f;

    public override Activation Begin(AugmentContext ctx, TeamMask targets) =>
        Apply(ctx, targets, _ => new GoalModifier { widthScale = scale });
}
