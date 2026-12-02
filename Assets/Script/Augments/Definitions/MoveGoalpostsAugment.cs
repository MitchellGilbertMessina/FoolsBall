using UnityEngine;

/// <summary>
/// Moves the target team's goal to a random place along its end wall.
/// On both teams, both goals get the same local offset. The red end is turned
/// 180°, so this is a mirror layout (point symmetry).
///
/// It can apply again: a team that already has it gets its goal moved to a
/// new place, at least minShift from where it is now.
/// </summary>
[CreateAssetMenu(fileName = "MoveGoalposts", menuName = "FoolsBall/Augments/Move Goalposts")]
public class MoveGoalpostsAugment : EndWallAugment
{
    [Tooltip("A new place is at least this far (metres) from the current one.")]
    public float minShift = 0.1f;

    public override bool CanReapply => true;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        // One offset for all targets, inside the narrowest range.
        Vector2 range = new Vector2(float.MinValue, float.MaxValue);
        foreach (FoosTeam team in Teams)
        {
            if (!targets.Includes(team)) continue;
            Vector2 r = ctx.EndWall(team).OffsetRange();
            range = new Vector2(Mathf.Max(range.x, r.x), Mathf.Min(range.y, r.y));
        }
        if (range.x > range.y) range = Vector2.zero;

        float offset = Roll(range, 0f, minShift);
        var run = new Run { minShift = minShift };
        Apply(ctx, targets, _ => new GoalModifier { offset = offset }, run);
        return run;
    }

    /// <summary>
    /// A random value in range, at least minShift from current. When no such
    /// value exists, the end of the range furthest from current.
    /// </summary>
    static float Roll(Vector2 range, float current, float minShift)
    {
        // Measure from where the goal really is: the wall clamps the offset
        // into the range (for example after Wider Goals starts).
        current = Mathf.Clamp(current, range.x, range.y);
        minShift = Mathf.Max(0f, minShift);

        // Both parts stay inside the range, so the result does too.
        float below = Mathf.Max(0f, (current - minShift) - range.x);
        float above = Mathf.Max(0f, range.y - (current + minShift));

        if (below + above <= 0f)
            return Mathf.Abs(range.x - current) > Mathf.Abs(range.y - current) ? range.x : range.y;

        float r = Random.Range(0f, below + above);
        return r < below ? range.x + r : current + minShift + (r - below);
    }

    class Run : EndWallRun
    {
        public float minShift;

        public override void Reapply(FoosTeam team)
        {
            foreach (var pair in Modifiers)
            {
                EndWall wall = pair.Key;
                if (wall == null || wall.team != team) continue;

                GoalModifier m = pair.Value;
                // The range is for the goal's offset as a whole (width before
                // any split). This modifier is the only one that moves the
                // goal, so it is the same range.
                m.offset = Roll(wall.OffsetRange(), m.offset, minShift);
                wall.Refresh();
                return;
            }
        }
    }
}
