using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One change to a goal, added by an augment. The EndWall combines all of
/// them. Change the fields, then call EndWall.Refresh().
/// </summary>
public sealed class GoalModifier
{
    [Tooltip("Added to the goal's centre, in metres along the wall.")]
    public float offset;
    [Tooltip("Multiplies the goal's width.")]
    public float widthScale = 1f;
    [Tooltip("The goal becomes two goals of the full width.")]
    public bool split;
}

/// <summary>
/// The wall across one end of the table. Goals are openings in it. The wall
/// segments, the goal mouths (triggers) and the posts are built around the
/// openings from prefabs, so models can replace them later.
///
/// Augments do not set the openings. They add GoalModifiers, and the wall
/// combines them in a fixed order: width, then centre, then split. When an
/// augment removes its modifier, only its change goes away.
///
/// Axes: local X runs along the wall, local Z points out of the field, local
/// Y is up. The transform sits in the middle of the wall's inner face, at
/// floor height. The wall fills local z [0, thickness] and y [0, height].
///
/// Prefabs: the segment and the goal mouth are unit cubes with a centred
/// pivot (they are scaled). The post has its pivot at its base (not scaled).
/// </summary>
public class EndWall : MonoBehaviour
{
    [Tooltip("The team that defends this end.")]
    public FoosTeam team = FoosTeam.Blue;

    [Header("Size (metres)")]
    [Tooltip("Inner width of the wall, side wall to side wall.")]
    public float span = 0.5f;
    public float thickness = 0.1f;
    public float height = 0.13f;

    [Header("Goal")]
    [Tooltip("Centre of the goal with no augments, along the wall.")]
    public float baseCenter = 0f;
    public float baseWidth = 0.2f;
    public float minOpeningWidth = 0.08f;
    [Tooltip("The narrowest wall piece next to a side wall.")]
    public float minSegmentWidth = 0.03f;
    [Tooltip("Width of the wall block between the two halves of a split goal.")]
    public float splitGap = 0.04f;
    [Tooltip("Metres per second for goal centres and edges.")]
    public float speed = 0.5f;

    [Header("Prefabs")]
    [Tooltip("Unit cube, centred pivot, with a renderer and a BoxCollider.")]
    public GameObject segmentPrefab;
    [Tooltip("Unit cube, centred pivot, with a trigger BoxCollider and a GoalTrigger.")]
    public GoalTrigger goalMouthPrefab;
    [Tooltip("Optional. Pivot at its base. Placed at each edge of each goal.")]
    public GameObject postPrefab;

    // An opening is its two edges. Each edge glides straight to its target,
    // so it never overshoots, and two edges that start in order stay in order
    // (two openings never overlap, an edge never passes a side wall).
    struct Opening
    {
        public float left, right;
        public float Center => (left + right) / 2f;
        public float Width => right - left;
        public static Opening Of(float center, float width) =>
            new Opening { left = center - width / 2f, right = center + width / 2f };
    }

    readonly List<GoalModifier> modifiers = new List<GoalModifier>();
    readonly List<Opening> target = new List<Opening>();
    readonly List<Opening> current = new List<Opening>();

    // The goal's width before a split. Move Goalposts uses it for its range,
    // so a split (which fills the wall) does not pin the offset to 0.
    float unsplitWidth;

    // Set when the openings changed without a glide (a split starts or ends
    // where the target already is). FixedUpdate then rebuilds anyway.
    bool dirty;

    readonly List<Transform> segments = new List<Transform>();
    readonly List<GoalTrigger> mouths = new List<GoalTrigger>();
    readonly List<Transform> posts = new List<Transform>();

    // Thinner than this, a segment is not shown (for example the middle block
    // in the first step of a split).
    const float MinBuiltWidth = 0.001f;

    // The goal trigger starts this far behind the inner face. A ball that
    // only touches the wall line (for example while a goal slides past it)
    // does not count; it must go into the gap.
    const float MouthInset = 0.01f;

    // ---------------- REGISTRY ----------------

    static readonly List<EndWall> walls = new List<EndWall>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => walls.Clear();

    /// <summary>The end wall that this team defends, or null.</summary>
    public static EndWall For(FoosTeam team)
    {
        foreach (EndWall wall in walls)
            if (wall != null && wall.team == team) return wall;
        return null;
    }

    // ---------------- LIFECYCLE ----------------

    void Awake()
    {
        if (!TryGetComponent(out Rigidbody body)) body = gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        if (segmentPrefab == null || goalMouthPrefab == null)
        {
            Debug.LogError($"{name}: EndWall needs a Segment Prefab and a Goal Mouth Prefab. It is disabled, so this end has no wall and no goal.", this);
            enabled = false;
            return;
        }

        ComputeTargets();
        current.Clear();
        current.AddRange(target);
        Rebuild();
    }

    // Registered only while enabled, so augments never find a wall that
    // disabled itself in Awake.
    void OnEnable() { if (!walls.Contains(this)) walls.Add(this); }
    void OnDisable() => walls.Remove(this);

    void FixedUpdate()
    {
        float step = speed * Time.fixedDeltaTime;
        bool moved = dirty;
        dirty = false;

        for (int i = 0; i < current.Count; i++)
        {
            Opening c = current[i], t = target[i];
            if (c.left == t.left && c.right == t.right) continue;

            c.left = Mathf.MoveTowards(c.left, t.left, step);
            c.right = Mathf.MoveTowards(c.right, t.right, step);
            current[i] = c;
            moved = true;
        }

        if (moved) Rebuild();
    }

    // ---------------- MODIFIERS ----------------

    public void Add(GoalModifier m)
    {
        if (m != null && !modifiers.Contains(m)) modifiers.Add(m);
        Refresh();
    }

    public void Remove(GoalModifier m)
    {
        modifiers.Remove(m);
        Refresh();
    }

    /// <summary>Recomputes the goal after a modifier changed.</summary>
    public void Refresh()
    {
        if (!enabled) return;
        ComputeTargets();
        MatchOpeningCount();
        dirty = true;
    }

    /// <summary>
    /// The offsets (relative to baseCenter) that keep the goal inside the wall,
    /// for its width before any split. A split pair is clamped further by the
    /// wall itself, and the offset still applies when the split ends.
    /// </summary>
    public Vector2 OffsetRange()
    {
        float half = Mathf.Max(0f, span / 2f - minSegmentWidth - unsplitWidth / 2f);
        return new Vector2(-half - baseCenter, half - baseCenter);
    }

    // Fixed order: width, then centre, then split. The result does not depend
    // on the order the augments started.
    void ComputeTargets()
    {
        float scale = 1f, offset = 0f;
        bool split = false;
        foreach (GoalModifier m in modifiers)
        {
            scale *= m.widthScale;
            offset += m.offset;
            split |= m.split;
        }

        float maxTotal = span - 2f * minSegmentWidth;
        float width = Mathf.Clamp(baseWidth * scale, minOpeningWidth, maxTotal);
        float center = baseCenter + offset;
        unsplitWidth = width;

        target.Clear();
        if (!split)
        {
            target.Add(Opening.Of(ClampCenter(center, width), width));
            return;
        }

        // Two goals of the full width with a block between them. When the pair
        // does not fit, both halves shrink by the same amount.
        float gap = Mathf.Max(splitGap, minSegmentWidth);
        width = Mathf.Min(width, (maxTotal - gap) / 2f);
        float total = 2f * width + gap;
        center = ClampCenter(center, total);
        float apart = (width + gap) / 2f;
        target.Add(Opening.Of(center - apart, width));
        target.Add(Opening.Of(center + apart, width));
    }

    float ClampCenter(float center, float totalWidth)
    {
        float half = Mathf.Max(0f, span / 2f - minSegmentWidth - totalWidth / 2f);
        return Mathf.Clamp(center, -half, half);
    }

    // When a goal splits or joins, the new openings start where the old ones
    // are, so no wall piece appears in one step in front of a ball.
    void MatchOpeningCount()
    {
        if (current.Count == target.Count) return;

        if (current.Count == 1 && target.Count == 2)
        {
            // The two halves of the old opening, with no block between them yet.
            Opening o = current[0];
            float mid = o.Center;
            current.Clear();
            current.Add(new Opening { left = o.left, right = mid });
            current.Add(new Opening { left = mid, right = o.right });
        }
        else if (current.Count == 2 && target.Count == 1)
        {
            // One opening over both halves: only wall is removed in this step.
            float left = current[0].left, right = current[1].right;
            current.Clear();
            current.Add(new Opening { left = left, right = right });
        }
        else
        {
            current.Clear();
            current.AddRange(target);
        }
    }

    // ---------------- BUILD ----------------

    void Rebuild()
    {
        // Openings are kept in order (left to right), so no sort is needed.
        int seg = 0, post = 0;
        float x = -span / 2f;

        for (int i = 0; i < current.Count; i++)
        {
            Opening o = current[i];
            PlaceSegment(seg++, x, o.left);
            PlaceMouth(i, o);
            if (postPrefab != null)
            {
                PlacePost(post++, o.left);
                PlacePost(post++, o.right);
            }
            x = o.right;
        }
        PlaceSegment(seg++, x, span / 2f);

        HideFrom(segments, seg);
        HideFrom(posts, post);
        for (int i = current.Count; i < mouths.Count; i++) mouths[i].gameObject.SetActive(false);
    }

    void PlaceSegment(int index, float from, float to)
    {
        while (segments.Count <= index)
            segments.Add(Instantiate(segmentPrefab, transform, false).transform);

        Transform s = segments[index];
        float w = to - from;
        bool show = w > MinBuiltWidth;
        if (s.gameObject.activeSelf != show) s.gameObject.SetActive(show);
        if (!show) return;

        s.localPosition = new Vector3((from + to) / 2f, height / 2f, thickness / 2f);
        s.localRotation = Quaternion.identity;
        s.localScale = new Vector3(w, height, thickness);
    }

    void PlaceMouth(int index, Opening o)
    {
        while (mouths.Count <= index)
            mouths.Add(Instantiate(goalMouthPrefab, transform, false));

        GoalTrigger m = mouths[index];
        if (!m.gameObject.activeSelf) m.gameObject.SetActive(true);
        m.defendingTeam = team;

        Transform t = m.transform;
        float depth = Mathf.Max(thickness - MouthInset, MinBuiltWidth);
        t.localPosition = new Vector3(o.Center, height / 2f, thickness - depth / 2f);
        t.localRotation = Quaternion.identity;
        t.localScale = new Vector3(Mathf.Max(o.Width, MinBuiltWidth), height, depth);
    }

    void PlacePost(int index, float x)
    {
        while (posts.Count <= index)
            posts.Add(Instantiate(postPrefab, transform, false).transform);

        Transform p = posts[index];
        if (!p.gameObject.activeSelf) p.gameObject.SetActive(true);
        p.localPosition = new Vector3(x, 0f, thickness / 2f);
        p.localRotation = Quaternion.identity;
    }

    static void HideFrom(List<Transform> pool, int first)
    {
        for (int i = first; i < pool.Count; i++)
            if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
    }

    // ---------------- EDITOR ----------------

    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.6f, 0.6f, 0.6f, 0.5f);
        Gizmos.DrawWireCube(new Vector3(0f, height / 2f, thickness / 2f), new Vector3(span, height, thickness));
        Gizmos.color = team == FoosTeam.Red ? new Color(1f, 0.3f, 0.3f, 0.8f) : new Color(0.3f, 0.6f, 1f, 0.8f);
        Gizmos.DrawWireCube(new Vector3(baseCenter, height / 2f, thickness / 2f), new Vector3(baseWidth, height, thickness));
    }
}
