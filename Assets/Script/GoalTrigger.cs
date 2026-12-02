using UnityEngine;

/// <summary>
/// A goal mouth. When a ball goes in, the team that does not defend this goal scores.
/// </summary>
public class GoalTrigger : MonoBehaviour
{
    [Tooltip("The team whose goal this is. The other team scores when a ball goes in.")]
    public FoosTeam defendingTeam = FoosTeam.Red;

    void OnTriggerEnter(Collider other)
    {
        BallBehaviour ball = other.GetComponentInParent<BallBehaviour>();
        if (ball == null || !ball.InPlay) return;

        // A decoy cannot score: it fades away in the goal.
        if (!ball.canScore)
        {
            ball.Discard();
            return;
        }

        FoosballGameManager match = FoosballGameManager.Instance;
        if (match != null) match.GoalScored(defendingTeam.Opponent(), ball);
    }
}
