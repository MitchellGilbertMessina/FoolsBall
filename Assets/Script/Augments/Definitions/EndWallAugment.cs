using System;
using System.Collections.Generic;

/// <summary>
/// Base for augments that change goals. Each one adds one GoalModifier to the
/// end wall of each target team, and End() removes it again. The end wall
/// combines all modifiers, so goal augments work together in any order.
/// </summary>
public abstract class EndWallAugment : AugmentDefinition
{
    public override bool CanStart(AugmentContext ctx, TeamMask targets)
    {
        foreach (FoosTeam team in Teams)
            if (targets.Includes(team) && ctx.EndWall(team) == null) return false;
        return true;
    }

    protected static readonly FoosTeam[] Teams = { FoosTeam.Red, FoosTeam.Blue };

    /// <summary>
    /// Adds the modifier that make() returns to each target team's end wall,
    /// and records it in run (a new EndWallRun when run is null).
    /// </summary>
    protected EndWallRun Apply(AugmentContext ctx, TeamMask targets, Func<EndWall, GoalModifier> make, EndWallRun run = null)
    {
        run ??= new EndWallRun();
        foreach (FoosTeam team in Teams)
        {
            if (!targets.Includes(team)) continue;
            EndWall wall = ctx.EndWall(team);
            if (wall == null) continue;

            GoalModifier m = make(wall);
            run.Modifiers[wall] = m;
            wall.Add(m);
        }
        return run;
    }

    protected class EndWallRun : Activation
    {
        public readonly Dictionary<EndWall, GoalModifier> Modifiers = new Dictionary<EndWall, GoalModifier>();

        public override void End()
        {
            foreach (KeyValuePair<EndWall, GoalModifier> pair in Modifiers)
                if (pair.Key != null) pair.Key.Remove(pair.Value);
        }
    }
}
