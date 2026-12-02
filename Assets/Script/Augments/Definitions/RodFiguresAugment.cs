using System;
using System.Collections.Generic;

/// <summary>
/// Base for augments that change figures. Each one adds one FigureModifier to
/// the RodFigures of each affected rod, and End() removes it again. RodFigures
/// combines all modifiers, so figure augments work together in any order.
/// </summary>
public abstract class RodFiguresAugment : AugmentDefinition
{
    /// <summary>The RodFigures on the rods of these teams (optionally one row). Rods without one are skipped.</summary>
    protected static List<RodFigures> FiguresOn(AugmentContext ctx, TeamMask teams, FoosRow? row = null)
    {
        var result = new List<RodFigures>();
        foreach (FoosballController rod in ctx.Rods(teams, row))
            if (rod.TryGetComponent(out RodFigures figures) && figures.enabled)
                result.Add(figures);
        return result;
    }

    /// <summary>Adds the modifier that make() returns to each rod, and returns the run that removes them.</summary>
    protected static FiguresRun Apply(List<RodFigures> rods, Func<FigureModifier> make)
    {
        var run = new FiguresRun();
        foreach (RodFigures figures in rods)
        {
            FigureModifier m = make();
            run.Modifiers[figures] = m;
            figures.Add(m);
        }
        return run;
    }

    protected class FiguresRun : Activation
    {
        public readonly Dictionary<RodFigures, FigureModifier> Modifiers = new Dictionary<RodFigures, FigureModifier>();

        public override void End()
        {
            foreach (KeyValuePair<RodFigures, FigureModifier> pair in Modifiers)
                if (pair.Key != null) pair.Key.Remove(pair.Value);
        }
    }
}
