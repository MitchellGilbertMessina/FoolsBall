using UnityEngine;

/// <summary>
/// Tilted Table: the pitch tips toward the target team's goal, so loose balls
/// drift at their goalie. It only ever affects one team (Allow Both Teams is
/// off by default). The tilt adds to the field landscape (FieldForces).
/// </summary>
[CreateAssetMenu(fileName = "TiltedTable", menuName = "FoolsBall/Augments/Tilted Table")]
public class TiltedTableAugment : AugmentDefinition
{
    [Tooltip("Tilt (degrees) toward the target team's goal. 1.5 is the steepest rod valley; 2 makes balls drift clearly.")]
    [Range(0f, 10f)] public float angle = 2f;

    public TiltedTableAugment() { allowBothTeams = false; }

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        FieldForces.Instance != null && targets != TeamMask.Both;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        FoosTeam team = targets.Includes(FoosTeam.Red) ? FoosTeam.Red : FoosTeam.Blue;
        var run = new Run { field = FieldForces.Instance };
        run.field.SetTilt(run, TowardGoal(team) * Mathf.Tan(angle * Mathf.Deg2Rad));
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
