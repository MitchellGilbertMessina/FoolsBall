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
    [Tooltip("The goal becomes two goals, each EndWall.splitWidthScale of the full width.")]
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
    [Tooltip("Inner width of the wall, side wall to side wall. Measured from the 'Field' object when the game starts; this value is used only when the scene has no Field.")]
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
    [Tooltip("Width of each half of a split goal, as a fraction of the goal's width before the split.")]
    public float splitWidthScale = 2f / 3f;
    [Tooltip("Metres per second for goal centres and edges.")]
    public float speed = 0.5f;

    [Header("Prefabs")]
    [Tooltip("Unit cube, centred pivot, with a renderer and a BoxCollider.")]
    public GameObject segmentPrefab;
    [Tooltip("Unit cube, centred pivot, with a trigger BoxCollider and a GoalTrigger.")]
    public GoalTrigger goalMouthPrefab;
    [Tooltip("Optional. Pivot at its base. Placed at each edge of each goal. Leave it empty when you use a goal frame (the frame ends have posts).")]
    public GameObject postPrefab;

    [Header("Goal frame (optional; its front posts get colliders)")]
    [Tooltip("The tile of crossbar and net (Goal_Middle). It is repeated across each opening and stretched a little, so it fills the opening exactly.")]
    public GameObject goalMiddlePrefab;
    [Tooltip("One end of the goal, with its post (Goal_CornerL). The wall finds from the model which side it belongs to.")]
    public GameObject goalCornerLeftPrefab;
    [Tooltip("The other end of the goal (Goal_CornerR).")]
    public GameObject goalCornerRightPrefab;
    [Tooltip("Moves the goal frames out of the field (metres). At 0 the front posts' centre is on the wall's inner face.")]
    public float goalFrameDepth = 0f;

    [Header("Hole under the goal (optional, visual only)")]
    [Tooltip("Material for the pit under each goal mouth. Empty: no pit. An unlit black material gives a plain dark hole. A material that uses vertex colours (URP Particles/Unlit) fades the walls from Hole Rim Color to black.")]
    public Material holeMaterial;
    [Tooltip("How deep (m) the pit looks. A falling ball disappears through its bottom.")]
    public float holeDepth = 0.1f;
    [Tooltip("Colour at the top of the pit's walls. The bottom is black. Only a vertex-colour material shows it.")]
    public Color holeRimColor = new Color(0.12f, 0.12f, 0.12f);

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

    // The goal frame: the pieces as measured from their models, and the
    // placed copies (each copy sits in a holder that turns and stretches it).
    FramePiece frameMiddle, frameLeft, frameRight;
    readonly List<Transform> frameMiddles = new List<Transform>();
    readonly List<Transform> frameLefts = new List<Transform>();
    readonly List<Transform> frameRights = new List<Transform>();

    // The pits under the openings, and their shared unit mesh.
    readonly List<Transform> holes = new List<Transform>();
    Mesh holeMesh;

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

        float pitchWidth = Pitch.WidthAlong(transform.right);
        if (pitchWidth > 0f) span = pitchWidth;

        // The Field must end at this wall's inner face. Further out, it is a
        // floor under the goal: scored balls cannot fall, and it covers the pit.
        if (Pitch.TryGetBounds(out Bounds field))
        {
            float reach = Vector3.Dot(field.center - transform.position, transform.forward)
                        + Pitch.WidthAlong(transform.forward) / 2f;
            if (reach > 0.005f)
                Debug.LogWarning($"{name}: the 'Field' reaches {reach * 100f:0.#} cm past this wall's inner face, under the goal. Scored balls cannot fall through. Make the Field end at the end walls.", this);
        }

        MeasureFrame();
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

        // Two goals, each splitWidthScale of the width, with a block between
        // them. When the pair does not fit, both halves shrink by the same amount.
        float gap = Mathf.Max(splitGap, minSegmentWidth);
        width = Mathf.Min(width * splitWidthScale, (maxTotal - gap) / 2f);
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
        int seg = 0, post = 0, middle = 0;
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
            PlaceFrame(i, o, ref middle);
            if (holeMaterial != null) PlaceHole(i, o);
            x = o.right;
        }
        PlaceSegment(seg++, x, span / 2f);

        HideFrom(segments, seg);
        HideFrom(posts, post);
        HideFrom(frameMiddles, middle);
        HideFrom(frameLefts, current.Count);
        HideFrom(frameRights, current.Count);
        HideFrom(holes, current.Count);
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

    // ---------------- GOAL FRAME ----------------

    // A frame piece as measured from its model. `turn` points its net out of
    // the field (local +Z). minX and maxX are its extent along the wall after
    // the turn, at stretch 1. The ends have their pivot on the joint with the
    // middle tiles; the middle tile spans [minX, maxX].
    struct FramePiece
    {
        public GameObject prefab;
        public Quaternion turn;
        public float minX, maxX;
        public float frontZ, height; // the face toward the field, and the top
        public bool Valid => prefab != null;
        public float Width => maxX - minX;
        public float Center => (minX + maxX) / 2f;
    }

    void MeasureFrame()
    {
        TryMeasure(goalMiddlePrefab, out frameMiddle);
        if (frameMiddle.Valid && frameMiddle.Width < MinBuiltWidth)
        {
            Debug.LogWarning($"{name}: the Goal Middle Prefab has no width along the wall, so it is not used.", this);
            frameMiddle = default;
        }

        // Each end goes on the side its geometry is on. The FBX import can
        // turn or mirror a model's axes, so the slot names are only a hint.
        TryMeasure(goalCornerLeftPrefab, out FramePiece a);
        TryMeasure(goalCornerRightPrefab, out FramePiece b);
        bool swap = (a.Valid && a.Center > 0f) || (b.Valid && b.Center < 0f);
        frameLeft = swap ? b : a;
        frameRight = swap ? a : b;
        if ((frameLeft.Valid && frameLeft.Center > 0f) || (frameRight.Valid && frameRight.Center < 0f))
            Debug.LogWarning($"{name}: both goal corner prefabs reach out to the same side. Use one left and one right corner.", this);
    }

    static bool TryMeasure(GameObject prefab, out FramePiece piece)
    {
        piece = default;
        if (prefab == null) return false;

        // The space of the holder the piece is put in. The copy keeps the
        // prefab's own local position, rotation and scale there.
        Transform root = prefab.transform;
        Matrix4x4 holderFromRoot = Matrix4x4.TRS(root.localPosition, root.localRotation, root.localScale);

        Bounds b = default;
        bool any = false;
        foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = holderFromRoot * root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (any) b.Encapsulate(p);
                else { b = new Bounds(p, Vector3.zero); any = true; }
            }
        }
        if (!any)
        {
            Debug.LogWarning($"EndWall: goal frame prefab '{prefab.name}' has no mesh, so it is not used.");
            return false;
        }

        // The net goes back from the mouth. If it points into the field, turn
        // the piece round (this also swaps its left and right).
        bool turn = b.center.z < 0f;
        piece.prefab = prefab;
        piece.turn = turn ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
        piece.minX = turn ? -b.max.x : b.min.x;
        piece.maxX = turn ? -b.min.x : b.max.x;
        piece.frontZ = turn ? -b.max.z : b.min.z;
        piece.height = b.max.y;
        return true;
    }

    // One end on each edge of the opening, and middle tiles between them. The
    // number of tiles is the width over the tile width, rounded, and each tile
    // stretches a little so the tiles fill the opening exactly.
    void PlaceFrame(int index, Opening o, ref int middle)
    {
        if (frameLeft.Valid) PlacePiece(TakeFrame(frameLefts, index, frameLeft, "Goal End L", true), frameLeft, o.left, 1f);
        if (frameRight.Valid) PlacePiece(TakeFrame(frameRights, index, frameRight, "Goal End R", true), frameRight, o.right, 1f);

        if (!frameMiddle.Valid || o.Width <= MinBuiltWidth) return;
        float tile = frameMiddle.Width;
        int count = Mathf.Max(1, Mathf.RoundToInt(o.Width / tile));
        float stretch = o.Width / (count * tile);
        for (int j = 0; j < count; j++)
        {
            float x = o.left + (j * tile - frameMiddle.minX) * stretch;
            PlacePiece(TakeFrame(frameMiddles, middle++, frameMiddle, "Goal Middle"), frameMiddle, x, stretch);
        }
    }

    // The holder at `index` in the pool, made when needed, and shown. An end
    // piece gets a collider on its post, so the ball bounces off the post it
    // sees: the post is as thick as the end piece is wide, at its front.
    Transform TakeFrame(List<Transform> pool, int index, FramePiece piece, string label, bool post = false)
    {
        while (pool.Count <= index)
        {
            Transform holder = new GameObject(label).transform;
            holder.SetParent(transform, false);
            Instantiate(piece.prefab, holder, false);
            if (post)
            {
                float radius = piece.Width / 2f;
                var c = holder.gameObject.AddComponent<CapsuleCollider>();
                c.direction = 1; // up
                c.radius = radius;
                c.height = piece.height;
                c.center = Quaternion.Inverse(piece.turn) * new Vector3(piece.Center, piece.height / 2f, piece.frontZ + radius);
                if (segmentPrefab != null && segmentPrefab.TryGetComponent(out Collider wall)) c.sharedMaterial = wall.sharedMaterial;
            }
            pool.Add(holder);
        }

        Transform t = pool[index];
        if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
        return t;
    }

    // The turn is 0 or 180 degrees about Y, so a stretch of the holder's X
    // stays along the wall.
    void PlacePiece(Transform holder, FramePiece piece, float x, float stretch)
    {
        holder.localPosition = new Vector3(x, 0f, goalFrameDepth);
        holder.localRotation = piece.turn;
        holder.localScale = new Vector3(stretch, 1f, 1f);
    }

    // ---------------- HOLE ----------------

    // A pit under the opening: from the floor down holeDepth, across the
    // opening, and through the wall's thickness (where there is no floor).
    // No collider, so the ball still falls through.
    void PlaceHole(int index, Opening o)
    {
        while (holes.Count <= index)
        {
            var go = new GameObject("Goal Hole");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = HoleMesh();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = holeMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            holes.Add(go.transform);
        }

        Transform h = holes[index];
        if (!h.gameObject.activeSelf) h.gameObject.SetActive(true);
        h.localPosition = new Vector3(o.Center, 0f, 0f);
        h.localRotation = Quaternion.identity;
        h.localScale = new Vector3(Mathf.Max(o.Width, MinBuiltWidth), Mathf.Max(holeDepth, MinBuiltWidth), thickness);
    }

    // An open-top unit box, x [-0.5, 0.5], y [-1, 0], z [0, 1], seen from
    // inside: four walls and a floor. Vertex colours run from holeRimColor at
    // the top to black at the bottom; UV v runs from 1 at the top to 0.
    Mesh HoleMesh()
    {
        if (holeMesh != null) return holeMesh;

        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var colors = new List<Color>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            int i = verts.Count;
            foreach (Vector3 p in new[] { a, b, c, d })
            {
                verts.Add(p);
                normals.Add(normal);
                colors.Add(Color.Lerp(Color.black, holeRimColor, p.y + 1f)); // y 0 = rim, y -1 = bottom
                uvs.Add(new Vector2(p.x + 0.5f + p.z, p.y + 1f));
            }
            // Unity draws the side that the triangle's cross product points to.
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
            if (flip) tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            else tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        const float L = -0.5f, R = 0.5f, T = 0f, B = -1f, N = 0f, F = 1f;
        Quad(new Vector3(L, B, N), new Vector3(R, B, N), new Vector3(R, B, F), new Vector3(L, B, F), Vector3.up);    // floor
        Quad(new Vector3(L, T, F), new Vector3(R, T, F), new Vector3(R, B, F), new Vector3(L, B, F), Vector3.back);  // far wall
        Quad(new Vector3(L, T, N), new Vector3(R, T, N), new Vector3(R, B, N), new Vector3(L, B, N), Vector3.forward); // near wall
        Quad(new Vector3(L, T, N), new Vector3(L, T, F), new Vector3(L, B, F), new Vector3(L, B, N), Vector3.right); // left wall
        Quad(new Vector3(R, T, N), new Vector3(R, T, F), new Vector3(R, B, F), new Vector3(R, B, N), Vector3.left);  // right wall

        holeMesh = new Mesh { name = "Goal Hole" };
        holeMesh.SetVertices(verts);
        holeMesh.SetNormals(normals);
        holeMesh.SetColors(colors);
        holeMesh.SetUVs(0, uvs);
        holeMesh.SetTriangles(tris, 0);
        holeMesh.RecalculateBounds();
        return holeMesh;
    }

    void OnDestroy()
    {
        if (holeMesh != null) Destroy(holeMesh);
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
