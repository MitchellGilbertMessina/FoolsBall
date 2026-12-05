using UnityEngine;

/// <summary>
/// A goal mouth. When a ball goes in, the team that does not defend this goal scores.
///
/// As in real foosball, the whole ball must be over the goal line: the inner
/// face of the end wall (the parent), where the front posts stand. Touching
/// the mouth is not enough, or a ball that is still mostly in the field counts.
/// </summary>
public class GoalTrigger : MonoBehaviour
{
    [Tooltip("The team whose goal this is. The other team scores when a ball goes in.")]
    public FoosTeam defendingTeam = FoosTeam.Red;

    [Tooltip("How far the ball must be over the goal line, in ball sizes: 1 = all of it (real foosball), 0.5 = its centre.")]
    [Range(0f, 1f)] public float overTheLine = 1f;

    void OnTriggerStay(Collider other)
    {
        BallBehaviour ball = other.GetComponentInParent<BallBehaviour>();
        if (ball == null || !ball.InPlay || !OverTheLine(other)) return;

        // A decoy cannot score: it fades away in the goal.
        if (!ball.canScore)
        {
            ball.Discard();
            return;
        }

        FoosballGameManager match = FoosballGameManager.Instance;
        if (match != null) match.GoalScored(defendingTeam.Opponent(), ball);
    }

    // The end wall's local +z points into the goal, and z = 0 is the goal line.
    bool OverTheLine(Collider ball)
    {
        Transform wall = transform.parent;
        if (wall == null) return true;
        Bounds b = ball.bounds;
        float depth = wall.InverseTransformPoint(b.center).z;
        return depth >= (2f * overTheLine - 1f) * b.extents.y; // a ball is round: its height is its size
    }
}
