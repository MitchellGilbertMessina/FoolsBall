using System.Collections.Generic;
using UnityEngine;

/// <summary>OneTeam augments target one team (or both, by chance). Table augments act on the whole table.</summary>
public enum AugmentScope { OneTeam, Table }

/// <summary>
/// One augment: its settings and its logic. Make a subclass with a
/// CreateAssetMenu, create an asset from it and add the asset to the
/// AugmentManager's pool.
///
/// The asset never changes at runtime. A change to a ScriptableObject in
/// Play mode stays in the editor. All runtime state goes in the Activation
/// that Begin() returns.
/// </summary>
public abstract class AugmentDefinition : ScriptableObject
{
    [Tooltip("Name in logs. The asset name is used when empty.")]
    public string displayName;

    [TextArea]
    public string description;

    public AugmentScope scope = AugmentScope.OneTeam;

    [Tooltip("When one of these is in play on an overlapping team, it ends and this one starts. An augment never runs twice on a team: while it is in play there, it cannot target that team again.")]
    public List<AugmentDefinition> incompatibleWith = new List<AugmentDefinition>();

    public string Name => string.IsNullOrEmpty(displayName) ? name : displayName;

    /// <summary>
    /// True when a team that already has this augment can get it again. The
    /// manager then calls Reapply on the activation in play for that team, and
    /// adds no new entry. False: a team never gets the augment twice.
    /// </summary>
    public virtual bool CanReapply => false;

    /// <summary>False when the augment has nothing to act on now. The manager then picks another one.</summary>
    public virtual bool CanStart(AugmentContext ctx, TeamMask targets) => true;

    /// <summary>Applies the change to the targets and returns the object that undoes it.</summary>
    public abstract Activation Begin(AugmentContext ctx, TeamMask targets);
}

/// <summary>
/// One run of an augment. It holds the runtime state and undoes the change in
/// End(). The manager calls End() once.
/// </summary>
public abstract class Activation
{
    public AugmentDefinition Definition { get; internal set; }
    public TeamMask Targets { get; internal set; }

    public abstract void End();

    /// <summary>
    /// True when the augment has done its job and can end by itself (for
    /// example, all its decoys are gone). The manager checks this every frame
    /// and then ends the activation, which frees its place in the tracker.
    /// </summary>
    public virtual bool Finished => false;

    /// <summary>
    /// Applies the augment again to one team that this activation already
    /// targets. Called only when the definition's CanReapply is true.
    /// </summary>
    public virtual void Reapply(FoosTeam team) { }
}

/// <summary>
/// What an augment can use. Assets cannot reference scene objects, so they
/// get the rods, goals and the motion helper from here.
/// </summary>
public sealed class AugmentContext
{
    public AugmentManager Host { get; }
    public FoosballGameManager Match => Host.match;

    public AugmentContext(AugmentManager host) { Host = host; }

    /// <summary>The rods of these teams, optionally only one row.</summary>
    public List<FoosballController> Rods(TeamMask teams, FoosRow? row = null)
    {
        var result = new List<FoosballController>();
        foreach (FoosballController rod in RodInputHub.Rods)
        {
            if (rod == null || !teams.Includes(rod.team)) continue;
            if (row.HasValue && rod.row != row.Value) continue;
            result.Add(rod);
        }
        return result;
    }

    /// <summary>The end wall this team defends, or null when the scene has none.</summary>
    public EndWall EndWall(FoosTeam team) => global::EndWall.For(team);

    /// <summary>Moves t to target over time. One glide per Transform, across all augments.</summary>
    public void Glide(Transform t, Vector3 target, float speed, bool local) =>
        Host.Glide(t, target, speed, local);

    /// <summary>t's local position the first time any augment asked. Use it to put things back.</summary>
    public Vector3 Home(Transform t) => Host.Home(t);
}
