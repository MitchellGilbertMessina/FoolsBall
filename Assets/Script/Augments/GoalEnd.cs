using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One end of the table: the goal (this object) and the two wall pieces next
/// to it. Augments that move the goal or the walls find them here, because an
/// augment asset cannot reference scene objects.
///
/// The home positions are read in Awake, before any augment moves anything.
/// </summary>
[RequireComponent(typeof(GoalTrigger))]
public class GoalEnd : MonoBehaviour
{
    [Tooltip("The wall piece in the Top slot next to this goal.")]
    public Transform wallTop;
    [Tooltip("The wall piece in the Bottom slot next to this goal.")]
    public Transform wallBottom;

    public FoosTeam Team => GetComponent<GoalTrigger>().defendingTeam;
    public Transform Goal => transform;

    /// <summary>World positions at Awake.</summary>
    public Vector3 GoalHome { get; private set; }
    public Vector3 WallTopHome { get; private set; }
    public Vector3 WallBottomHome { get; private set; }

    public bool Valid => wallTop != null && wallBottom != null;

    static readonly List<GoalEnd> ends = new List<GoalEnd>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => ends.Clear();

    /// <summary>The goal end that this team defends, or null.</summary>
    public static GoalEnd For(FoosTeam team)
    {
        foreach (GoalEnd end in ends)
            if (end != null && end.Team == team) return end;
        return null;
    }

    void Awake()
    {
        GoalHome = transform.position;
        if (wallTop != null) WallTopHome = wallTop.position;
        if (wallBottom != null) WallBottomHome = wallBottom.position;

        if (!Valid)
            Debug.LogWarning($"{name}: GoalEnd needs both wall pieces. Augments that move the goal skip this end.", this);
    }

    void OnEnable() { if (!ends.Contains(this)) ends.Add(this); }
    void OnDisable() => ends.Remove(this);
}
