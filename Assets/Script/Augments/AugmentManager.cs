using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Random = UnityEngine.Random;

/// <summary>
/// Starts an augment after each goal that counts, and ends augments.
///
/// On a goal: pick an augment and its target, end the augments in play that
/// conflict with it, end the oldest while the cap is full, then begin it.
/// A new match ends all augments.
///
/// An augment never runs twice on a team: a team that already has it (any
/// asset of the same class) cannot be its target. The exception is an
/// augment with CanReapply (Move Goalposts): that team gets it again on the
/// activation in play, with no new entry.
///
/// Conflict: the targets overlap, and one of the two augments lists the other
/// in incompatibleWith. The augment in play ends.
///
/// Block: one of the two lists the other in cannotRunWith. The new augment
/// cannot target the teams that have the other one.
///
/// The pick is random, in proportion to each augment's weight.
///
/// The manager also runs the motion for the augments (Glide) and remembers
/// where objects started (Home), because augment assets cannot run
/// coroutines or keep scene state.
/// </summary>
public class AugmentManager : MonoBehaviour
{
    [Tooltip("The augments that a goal can start.")]
    public List<AugmentDefinition> pool = new List<AugmentDefinition>();

    [Tooltip("The most augments in play at once. A new one ends the oldest.")]
    [Min(1)] public int maxActive = 4;

    [Tooltip("Chance that a one-team augment targets both teams.")]
    [Range(0f, 1f)] public float bothTeamsChance = 0.4f;

    [Header("Test keys (also in a build)")]
    [Tooltip("Acts as if a random team scored. The score does not change.")]
    public Key debugGoalKey = Key.Enter;
    [Tooltip("Ends all augments.")]
    public Key debugClearKey = Key.Backspace;

    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;

    readonly List<Activation> active = new List<Activation>();
    AugmentContext ctx;

    /// <summary>
    /// One line per augment in play, for the debug overlay: "Name → Red".
    /// </summary>
    public string DebugSummary()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"<b>Augments</b> {active.Count}/{maxActive}");
        if (active.Count == 0) sb.Append("\n   <color=#aaaaaa>none</color>");
        foreach (Activation a in active)
        {
            string name = a.Definition != null ? a.Definition.Name : a.GetType().Name;
            string who = a.Definition != null && a.Definition.scope == AugmentScope.Table ? "table"
                       : a.Targets == TeamMask.Both ? "both"
                       : a.Targets == TeamMask.Red ? "<color=#ff6b6b>Red</color>"
                       : a.Targets == TeamMask.Blue ? "<color=#6bb7ff>Blue</color>" : a.Targets.ToString();
            sb.Append($"\n   {name}  →  {who}");
        }
        return sb.ToString();
    }

    /// <summary>The augments in play, oldest first.</summary>
    public IReadOnlyList<Activation> Active => active;

    /// <summary>
    /// An augment started (false) or was applied again to one team (true).
    /// For display only (for example the planned decal images); the change has already happened.
    /// </summary>
    public event Action<Activation, bool> Announced;

    /// <summary>
    /// An augment took effect on these teams: (definition, the teams it
    /// affected this time, applied again). Unlike Announced, an augment that
    /// is applied again to one team reports only that team. For displays such
    /// as the augment projectors.
    /// </summary>
    public event Action<AugmentDefinition, TeamMask, bool> AugmentShown;

    // ---------------- LIFECYCLE ----------------

    void Awake() => ctx = new AugmentContext(this);

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match == null)
        {
            Debug.LogWarning("AugmentManager: no FoosballGameManager in the scene. Goals cannot start augments.", this);
            return;
        }
        match.TeamScored += HandleGoal;
        match.MatchReset += EndAll;
    }

    /// <summary>
    /// When true, every counted goal starts an augment at once. MatchFlow sets
    /// it false while it runs and calls OnGoal itself, at the reveal step.
    /// </summary>
    public bool AutoStartOnGoal { get; set; } = true;

    void HandleGoal(FoosTeam scoringTeam)
    {
        if (AutoStartOnGoal) OnGoal(scoringTeam);
    }

    void OnDisable()
    {
        if (match == null) return;
        match.TeamScored -= HandleGoal;
        match.MatchReset -= EndAll;
    }

    void Update()
    {
        EndFinished();

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (debugGoalKey != Key.None && kb[debugGoalKey].wasPressedThisFrame) DebugGoal();
        if (debugClearKey != Key.None && kb[debugClearKey].wasPressedThisFrame) EndAll();
    }

    /// <summary>
    /// Ends the augments that finished their job. Called every frame, and at
    /// the start of each goal: the goal that finishes an augment (its decoys
    /// fade) must not count it toward the cap.
    /// </summary>
    void EndFinished()
    {
        for (int i = active.Count - 1; i >= 0; i--)
        {
            bool finished;
            try { finished = active[i].Finished; }
            catch (Exception e)
            {
                Debug.LogError($"Augment: {active[i].Definition?.Name}.Finished failed; ending it.\n{e}");
                finished = true;
            }
            if (finished) EndAt(i, "finished");
        }
    }

    // ---------------- GOAL ----------------

    /// <summary>Starts one augment, as after a goal by scoringTeam.</summary>
    /// <param name="only">Optional: start this augment, whatever its weight.</param>
    /// <returns>True when an augment started or was applied again (and was announced).</returns>
    public bool OnGoal(FoosTeam scoringTeam, AugmentDefinition only = null)
    {
        int announcedBefore = announcements;
        // This goal may have just finished an augment (its decoys faded).
        EndFinished();

        if (!Pick(scoringTeam, only, out AugmentDefinition def, out TeamMask targets))
        {
            Debug.Log("Augment: none can start.");
            return false;
        }

        // Teams that already have it (only possible when CanReapply) get it
        // again on their activation. The other teams get a new activation.
        TeamMask again = targets & TeamsWith(def);
        foreach (FoosTeam team in new[] { FoosTeam.Red, FoosTeam.Blue })
            if (again.Includes(team)) ReapplyOn(def, team, scoringTeam);

        targets &= ~again;
        if (targets == TeamMask.None) return announcements > announcedBefore;

        // End conflicts first, newest first, so the new one begins on a table
        // that is on its way back home.
        for (int i = active.Count - 1; i >= 0; i--)
            if (Conflicts(active[i], def, targets)) EndAt(i, "replaced");

        while (active.Count >= maxActive) EndAt(0, "the cap is full");

        Activation activation;
        try { activation = def.Begin(ctx, targets); }
        catch (Exception e)
        {
            Debug.LogError($"Augment: {def.Name} failed to begin.\n{e}", def);
            return announcements > announcedBefore;
        }
        if (activation == null)
        {
            Debug.LogError($"Augment: {def.Name}.Begin returned null.", def);
            return announcements > announcedBefore;
        }

        activation.Definition = def;
        activation.Targets = targets;
        active.Add(activation);
        Debug.Log($"Augment: {def.Name} on {targets} (after a goal by {scoringTeam}). In play: {active.Count}/{maxActive}.");
        Announce(activation, false, targets);
        return true;
    }

    /// <summary>
    /// Picks the augment and its target. Random for now. A score-based version
    /// replaces this method later; it gets the scoring team for that.
    /// </summary>
    bool Pick(FoosTeam scoringTeam, AugmentDefinition only, out AugmentDefinition def, out TeamMask targets)
    {
        var candidates = new List<AugmentDefinition>();
        if (only != null) candidates.Add(only);
        else foreach (AugmentDefinition d in pool) if (d != null && d.weight > 0f) candidates.Add(d);

        // Random order, by weight: try each candidate once.
        while (candidates.Count > 0)
        {
            int i = WeightedIndex(candidates);
            def = candidates[i];
            candidates.RemoveAt(i);

            if (!RollTargets(def, out targets)) continue;
            bool canStart;
            try { canStart = def.CanStart(ctx, targets); }
            catch (Exception e)
            {
                Debug.LogError($"Augment: {def.Name}.CanStart failed.\n{e}", def);
                canStart = false;
            }
            if (canStart) return true;
        }

        def = null;
        targets = TeamMask.None;
        return false;
    }

    // An index with a chance in proportion to its weight (all weights are above 0).
    static int WeightedIndex(List<AugmentDefinition> candidates)
    {
        float total = 0f;
        foreach (AugmentDefinition d in candidates) total += d.weight;

        float r = Random.value * total;
        for (int i = 0; i < candidates.Count; i++)
        {
            r -= candidates[i].weight;
            if (r < 0f) return i;
        }
        return candidates.Count - 1;
    }

    /// <summary>
    /// Applies def again to the team's activation in play, and moves that
    /// activation to the end of the list: it is the newest change, so the cap
    /// ends it last.
    /// </summary>
    void ReapplyOn(AugmentDefinition def, FoosTeam team, FoosTeam scoringTeam)
    {
        for (int i = 0; i < active.Count; i++)
        {
            Activation a = active[i];
            if (!SameAugment(a, def) || !a.Targets.Includes(team)) continue;

            try { a.Reapply(team); }
            catch (Exception e)
            {
                Debug.LogError($"Augment: {def.Name} failed to apply again on {team}.\n{e}", def);
                return;
            }

            active.RemoveAt(i);
            active.Add(a);
            Debug.Log($"Augment: {def.Name} applied again on {team} (after a goal by {scoringTeam}). In play: {active.Count}/{maxActive}.");
            Announce(a, true, team.Mask());
            return;
        }
    }

    // A display listener must not break the augment flow.
    int announcements; // counts Announce calls, so OnGoal can tell whether anything was shown

    void Announce(Activation a, bool again, TeamMask teams)
    {
        announcements++;
        try { Announced?.Invoke(a, again); }
        catch (Exception e) { Debug.LogError($"Augment: an Announced listener failed.\n{e}", this); }
        try { AugmentShown?.Invoke(a.Definition, teams, again); }
        catch (Exception e) { Debug.LogError($"Augment: an AugmentShown listener failed.\n{e}", this); }
    }

    /// <summary>
    /// Rolls the target among the teams that do not have this augment yet
    /// (all teams when it can apply again). False when no team is free. A
    /// Table augment needs both teams free.
    /// </summary>
    bool RollTargets(AugmentDefinition def, out TeamMask targets)
    {
        TeamMask free = def.CanReapply ? TeamMask.Both : TeamMask.Both & ~TeamsWith(def);
        free &= ~TeamsBlocking(def);

        if (def.scope == AugmentScope.Table)
        {
            targets = TeamMask.Both;
            return free == TeamMask.Both;
        }

        if (free == TeamMask.Both)
        {
            if (def.allowBothTeams && Random.value < bothTeamsChance) targets = TeamMask.Both;
            else targets = Random.value < 0.5f ? TeamMask.Red : TeamMask.Blue;
            return true;
        }

        targets = free; // one team or none
        return free != TeamMask.None;
    }

    /// <summary>
    /// The teams that already have an augment of this class. Same class = same
    /// augment, also for two assets with different tuning: each run restores
    /// the values it saved, so two runs of one kind on the same rods would
    /// restore them in the wrong order.
    /// </summary>
    TeamMask TeamsWith(AugmentDefinition def)
    {
        TeamMask teams = TeamMask.None;
        foreach (Activation a in active)
            if (SameAugment(a, def)) teams |= a.Targets;
        return teams;
    }

    /// <summary>The teams where an augment in play forbids def (Cannot Run With, either way).</summary>
    TeamMask TeamsBlocking(AugmentDefinition def)
    {
        TeamMask teams = TeamMask.None;
        foreach (Activation a in active)
        {
            AugmentDefinition other = a.Definition;
            if (other == null) continue;
            if ((other.cannotRunWith != null && other.cannotRunWith.Contains(def)) ||
                (def.cannotRunWith != null && def.cannotRunWith.Contains(other)))
                teams |= a.Targets;
        }
        return teams;
    }

    static bool SameAugment(Activation a, AugmentDefinition def) =>
        a.Definition != null && a.Definition.GetType() == def.GetType();

    static bool Conflicts(Activation a, AugmentDefinition def, TeamMask targets)
    {
        if ((a.Targets & targets) == 0) return false;
        return Lists(a.Definition, def) || Lists(def, a.Definition);
    }

    static bool Lists(AugmentDefinition owner, AugmentDefinition other) =>
        owner != null && owner.incompatibleWith != null && owner.incompatibleWith.Contains(other);

    /// <summary>
    /// Acts as if a random team scored: an augment starts, and the balls play
    /// on, as after a real goal. The score does not change.
    /// </summary>
    [ContextMenu("Debug Goal")]
    public void DebugGoal()
    {
        if (!Application.isPlaying) return;
        OnGoal(Random.value < 0.5f ? FoosTeam.Red : FoosTeam.Blue);
    }

    /// <summary>Starts this augment now, with its current settings. One that is in play ends first.</summary>
    public void Try(AugmentDefinition def)
    {
        for (int i = active.Count - 1; i >= 0; i--)
            if (SameAugment(active[i], def)) EndAt(i, "tried again");
        OnGoal(Random.value < 0.5f ? FoosTeam.Red : FoosTeam.Blue, def);
    }

    // ---------------- END ----------------

    /// <summary>Ends every augment in play, newest first.</summary>
    [ContextMenu("End All")]
    public void EndAll()
    {
        for (int i = active.Count - 1; i >= 0; i--) EndAt(i, "end all");
    }

    void EndAt(int index, string reason)
    {
        Activation a = active[index];
        active.RemoveAt(index); // remove first: a failed End must not stay in play

        string label = a.Definition != null ? a.Definition.Name : a.GetType().Name;
        try { a.End(); }
        catch (Exception e) { Debug.LogError($"Augment: {label} failed to end.\n{e}", a.Definition); }

        Debug.Log($"Augment ended: {label} on {a.Targets} ({reason}).");
    }

    // ---------------- MOTION (for augments) ----------------

    // One glide per Transform. A new glide replaces the old one, so two
    // augments never move the same object in different directions.
    readonly Dictionary<Transform, Coroutine> glides = new Dictionary<Transform, Coroutine>();
    readonly Dictionary<Transform, Vector3> homes = new Dictionary<Transform, Vector3>();

    /// <summary>Moves t to target at speed (units per second), in world or local space.</summary>
    public void Glide(Transform t, Vector3 target, float speed, bool local)
    {
        if (t == null) return;
        if (glides.TryGetValue(t, out Coroutine running) && running != null) StopCoroutine(running);

        // An inactive object cannot run a coroutine, so jump there instead.
        if (!isActiveAndEnabled)
        {
            if (local) t.localPosition = target; else t.position = target;
            glides.Remove(t);
            return;
        }

        glides[t] = StartCoroutine(GlideRoutine(t, target, speed, local));
    }

    IEnumerator GlideRoutine(Transform t, Vector3 target, float speed, bool local)
    {
        while (t != null)
        {
            Vector3 p = local ? t.localPosition : t.position;
            if ((p - target).sqrMagnitude <= 0.000001f) break;

            p = Vector3.MoveTowards(p, target, speed * Time.deltaTime);
            if (local) t.localPosition = p; else t.position = p;
            yield return null;
        }

        if (t != null)
        {
            if (local) t.localPosition = target; else t.position = target;
        }

        // A destroyed Transform still has its instance ID, so Remove finds it.
        glides.Remove(t);
    }

    /// <summary>t's local position the first time anyone asked. Kept for the whole game.</summary>
    public Vector3 Home(Transform t)
    {
        if (!homes.TryGetValue(t, out Vector3 home))
            homes[t] = home = t.localPosition;
        return home;
    }
}
