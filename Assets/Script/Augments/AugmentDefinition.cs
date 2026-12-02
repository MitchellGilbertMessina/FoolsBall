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

    [Tooltip("OneTeam augments only: may the roll pick both teams at once? Off: always one team.")]
    public bool allowBothTeams = true;

    [Tooltip("Shown by the augment projector of each affected player for a few seconds when this augment takes effect. A PNG with transparency works best. Empty: nothing is projected.")]
    public Texture projectedImage;

    [Tooltip("When one of these is in play on an overlapping team, it ends and this one starts. An augment never runs twice on a team: while it is in play there, it cannot target that team again.")]
    public List<AugmentDefinition> incompatibleWith = new List<AugmentDefinition>();

    [Tooltip("While one of these is in play on a team, this augment cannot start on that team (the other way round too: a listing on one of the two assets is enough). Unlike Incompatible With, nothing ends.")]
    public List<AugmentDefinition> cannotRunWith = new List<AugmentDefinition>();

    [Tooltip("How likely a goal picks this augment, compared with the others (1 = normal, 2.5 = two and a half times as likely, 0 = never).")]
    [Min(0f)] public float weight = 1f;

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

    Bounds? fieldBounds;

    /// <summary>
    /// The playing surface (the 'Field' object's collider, or its renderer),
    /// found once. Empty bounds at the origin when there is no Field.
    /// </summary>
    public Bounds FieldBounds
    {
        get
        {
            if (fieldBounds.HasValue) return fieldBounds.Value;
            GameObject f = GameObject.Find("Field");
            Bounds b = default;
            if (f != null)
            {
                if (f.TryGetComponent(out Collider c)) b = c.bounds;
                else if (f.TryGetComponent(out Renderer r)) b = r.bounds;
            }
            fieldBounds = b;
            return b;
        }
    }

    /// <summary>
    /// The usable z ranges ("strips") between rod lines, and between the outer
    /// rods and the end walls. The rod bars hang lower than a character is
    /// tall, so a character stays in its strip. endMargin is kept from the end
    /// walls, rodClearance from each rod line; strips narrower than minWidth
    /// after that are left out.
    /// </summary>
    public List<Vector2> RodStrips(float endMargin, float rodClearance, float minWidth)
    {
        Bounds b = FieldBounds;
        var lines = new List<float>();
        foreach (FoosballController rod in RodInputHub.Rods)
            if (rod != null) lines.Add(rod.transform.position.z);
        lines.Sort();

        var edges = new List<(float z, float clearance)> { (b.min.z, endMargin) };
        foreach (float z in lines) edges.Add((z, rodClearance));
        edges.Add((b.max.z, endMargin));

        var strips = new List<Vector2>();
        for (int i = 0; i + 1 < edges.Count; i++)
        {
            float lo = edges[i].z + edges[i].clearance, hi = edges[i + 1].z - edges[i + 1].clearance;
            if (hi - lo >= minWidth) strips.Add(new Vector2(lo, hi));
        }
        return strips;
    }

    /// <summary>A random point on the pitch surface, at least margin (m) from its edges.</summary>
    public Vector3 RandomPointOnField(float margin)
    {
        Bounds b = FieldBounds;
        float x = Random.Range(b.min.x + margin, Mathf.Max(b.min.x + margin, b.max.x - margin));
        float z = Random.Range(b.min.z + margin, Mathf.Max(b.min.z + margin, b.max.z - margin));
        return new Vector3(x, b.max.y, z);
    }
}
