using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Moves the target team's goal to the Bottom or Top slot of its end wall.
/// The wall piece in that slot slides into the middle. On both teams, the red
/// goal takes the mirror slot of the blue goal.
///
/// It can apply again: a team that already has it gets its goal moved to the
/// other slot (Top ↔ Bottom). The wall in the middle slides home, and the
/// wall in the new slot slides to the middle.
///
/// Needs a GoalEnd (with both wall pieces) on each target goal.
/// </summary>
[CreateAssetMenu(fileName = "MoveGoalposts", menuName = "FoolsBall/Augments/Move Goalposts")]
public class MoveGoalpostsAugment : AugmentDefinition
{
    [Tooltip("Metres per second.")]
    public float speed = 6f;

    enum Slot { Bottom, Top }

    public override bool CanReapply => true;

    public override bool CanStart(AugmentContext ctx, TeamMask targets)
    {
        foreach (FoosTeam team in new[] { FoosTeam.Red, FoosTeam.Blue })
        {
            if (!targets.Includes(team)) continue;
            GoalEnd end = ctx.GoalEnd(team);
            if (end == null || !end.Valid) return false;
        }
        return true;
    }

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        Slot blueSlot = Random.value < 0.5f ? Slot.Bottom : Slot.Top;
        bool both = targets == TeamMask.Both;
        var run = new Run { ctx = ctx, speed = speed };

        foreach (FoosTeam team in new[] { FoosTeam.Red, FoosTeam.Blue })
        {
            if (!targets.Includes(team)) continue;
            GoalEnd end = ctx.GoalEnd(team);

            // One team only: it uses the slot as rolled. Both: red mirrors blue.
            Slot slot = both && team == FoosTeam.Red ? Other(blueSlot) : blueSlot;
            run.MoveTo(end, slot);
        }

        return run;
    }

    static Slot Other(Slot slot) => slot == Slot.Top ? Slot.Bottom : Slot.Top;

    static Vector3 WithX(Vector3 v, float x) { v.x = x; return v; }

    class Run : Activation
    {
        public AugmentContext ctx;
        public float speed;
        // The slot each moved goal is in. A goal at home has no entry.
        readonly Dictionary<GoalEnd, Slot> slots = new Dictionary<GoalEnd, Slot>();

        /// <summary>
        /// Moves the goal to the slot. The wall in that slot goes to the
        /// middle; the wall that was in the middle (if any) goes home.
        /// </summary>
        public void MoveTo(GoalEnd end, Slot slot)
        {
            if (slots.TryGetValue(end, out Slot old) && old != slot)
                ctx.Glide(Wall(end, old), Home(end, old), speed, local: false);

            Vector3 slotHome = Home(end, slot);
            ctx.Glide(end.Goal, WithX(end.GoalHome, slotHome.x), speed, local: false);
            ctx.Glide(Wall(end, slot), WithX(slotHome, end.GoalHome.x), speed, local: false);
            slots[end] = slot;
        }

        public override void Reapply(FoosTeam team)
        {
            GoalEnd end = ctx.GoalEnd(team);
            if (end == null || !slots.TryGetValue(end, out Slot current)) return;
            MoveTo(end, Other(current));
        }

        public override void End()
        {
            foreach (GoalEnd end in slots.Keys)
            {
                if (end == null) continue;
                ctx.Glide(end.Goal, end.GoalHome, speed, local: false);
                ctx.Glide(end.wallTop, end.WallTopHome, speed, local: false);
                ctx.Glide(end.wallBottom, end.WallBottomHome, speed, local: false);
            }
        }

        static Transform Wall(GoalEnd end, Slot slot) => slot == Slot.Top ? end.wallTop : end.wallBottom;
        static Vector3 Home(GoalEnd end, Slot slot) => slot == Slot.Top ? end.WallTopHome : end.WallBottomHome;
    }
}
