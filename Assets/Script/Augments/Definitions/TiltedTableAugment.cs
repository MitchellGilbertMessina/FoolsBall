using UnityEngine;

/// <summary>
/// Tilted Table: the pitch tips toward the target team's goal, so loose balls
/// flow toward their goalie and gather there. It never rolls a loose ball
/// into the goal: loose balls only reach Drift Speed, and behind the target's
/// goalie rod line a lip pushes back. Shots are not affected. One team only
/// (Allow Both Teams is off by default). It adds to the field landscape.
/// </summary>
[CreateAssetMenu(fileName = "TiltedTable", menuName = "FoolsBall/Augments/Tilted Table")]
public class TiltedTableAugment : AugmentDefinition
{
    [Tooltip("Tilt (degrees) toward the target team's goal. Steeper than the rod valleys (1.5) makes balls flow over the rod lines.")]
    [Range(0f, 10f)] public float angle = 2.5f;
    [Tooltip("Loose balls roll toward the goal at up to this speed (m/s); the push fades out at it. Shots are not affected.")]
    public float driftSpeed = 0.3f;
    [Tooltip("Behind the target's goalie rod line the push turns round, this many times as strong, so a drifting ball stops in front of the goal (in the goalie's reach) while a real shot goes through.")]
    public float lip = 1f;

    public TiltedTableAugment() { allowBothTeams = false; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        FieldForces.Instance != null && targets != TeamMask.Both;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        FoosTeam team = targets.Includes(FoosTeam.Red) ? FoosTeam.Red : FoosTeam.Blue;
        var run = new Run { field = FieldForces.Instance };

        // The tilt stops at the target's goalie rod line; behind it the lip
        // pushes back, so loose balls gather at the goalie, not in the goal.
        Vector2? stop = null;
        var goalies = ctx.Rods(team.Mask(), FoosRow.Back);
        if (goalies.Count > 0)
        {
            Vector3 g = goalies[0].transform.position;
            stop = new Vector2(g.x, g.z);
        }

        run.field.SetTilt(run, TowardGoal(team) * Mathf.Tan(angle * Mathf.Deg2Rad), driftSpeed, stop, lip);
        return run;
    }

    // Downhill (x, z) toward the goal this team defends.
    static Vector2 TowardGoal(FoosTeam team)
    {
        EndWall wall = EndWall.For(team);
        Vector3 toGoal = wall != null ? wall.transform.forward : (team == FoosTeam.Blue ? Vector3.forward : Vector3.back);
        Vector2 flat = new Vector2(toGoal.x, toGoal.z);
        return flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector2.zero;
    }

    class Run : Activation
    {
        public FieldForces field;

        public override void End()
        {
            if (field != null) field.RemoveTilt(this);
        }
    }
}
