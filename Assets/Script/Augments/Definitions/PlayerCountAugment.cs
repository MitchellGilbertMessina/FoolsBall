using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Adds or removes figures on the target team's rods in one row. The row is
/// picked at random each time it starts (the same row for both teams).
///
/// Make one asset per direction: "More Players" (delta +1) and "Fewer Players"
/// (delta -1). Both are this class, so only one of them runs on a team at a
/// time and they never cancel each other out.
/// </summary>
[CreateAssetMenu(fileName = "MorePlayers", menuName = "FoolsBall/Augments/Player Count")]
public class PlayerCountAugment : RodFiguresAugment
{
    [Tooltip("Figures added (positive) or removed (negative) on each affected rod.")]
    public int delta = 1;

    static readonly FoosRow[] Rows = { FoosRow.Back, FoosRow.Front };

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        RowsThatCanChange(ctx, targets).Count > 0;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        List<FoosRow> rows = RowsThatCanChange(ctx, targets);
        FoosRow row = rows[Random.Range(0, rows.Count)];
        return Apply(FiguresOn(ctx, targets, row), () => new FigureModifier { countDelta = delta });
    }

    // A row qualifies when every affected rod in it can take the change: a
    // removal needs more than one figure, an addition needs room for one more.
    List<FoosRow> RowsThatCanChange(AugmentContext ctx, TeamMask targets)
    {
        var result = new List<FoosRow>();
        foreach (FoosRow row in Rows)
        {
            List<RodFigures> rods = FiguresOn(ctx, targets, row);
            if (rods.Count == 0) continue;

            bool ok = true;
            foreach (RodFigures f in rods)
            {
                if (delta < 0 && f.TargetCount + delta < 1) ok = false;
                if (delta > 0 && f.TargetCount >= f.maxFigures) ok = false;
            }
            if (ok) result.Add(row);
        }
        return result;
    }
}
