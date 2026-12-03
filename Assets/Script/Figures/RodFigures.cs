using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One change to a rod's figures, added by an augment. RodFigures combines
/// all of them. Change the fields, then call RodFigures.Refresh().
/// </summary>
public sealed class FigureModifier
{
    [Tooltip("Figures added to the rod's original number (More Players: +1, Fewer Players: -1).")]
    public int countDelta;
    [Tooltip("Multiplies the width of each figure along the rod.")]
    public float widthScale = 1f;
    [Tooltip("Multiplies the thickness of each figure (toward the goals).")]
    public float thicknessScale = 1f;
    [Tooltip("The most space (m) between the centres of two figures. 0 = spread evenly over the table.")]
    public float maxSpacing;
}

/// <summary>
/// Owns the figures on one rod. Augments do not touch figures: they add
/// FigureModifiers, and this component combines them (count, then width),
/// lays the figures out evenly, and glides them into place.
///
/// Spacing rule: with the rod pushed fully to one side, the gap between
/// neighbouring figures equals the gap between the last figure and the far
/// wall. So each figure covers an equal slice of the table: centres are
/// (2 × wallHalfWidth) / n apart, whatever the figure width. Only when figures
/// are too wide for that do they close up to minGap. A modifier can keep them
/// closer together (maxSpacing); the rod then slides further.
///
/// It also sets the rod's slide range from the figures as they are now, so
/// the outermost figure never reaches into a side wall, also while figures
/// move or grow.
///
/// The figures are the rod's active children at Awake, except its Pole. Their size and the
/// axis to widen are measured from their colliders, so a new figure model
/// works with no code change. Original figures are never destroyed: a removed
/// one is hidden and comes back first when the count goes up again.
/// Positions are in world metres along the rod (its local Y axis).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(FoosballController))]
[DefaultExecutionOrder(-10)] // before FoosballController reads slideRange
public class RodFigures : MonoBehaviour
{
    [Tooltip("Distance (m) from the table's centre line to the side walls' inner faces. The figure spacing comes from this: each of n figures covers 2 × this / n. Measured from the 'Field' object when the game starts; this value is used only when the scene has no Field.")]
    public float wallHalfWidth = 0.25f;
    [Tooltip("Smallest space (m) between two figures, used only when figures are too wide for the even spacing.")]
    public float minGap = 0.01f;
    [Min(1)] public int maxFigures = 4;
    [Tooltip("Metres per second for figure positions; width-scale units per second.")]
    public float speed = 0.3f;
    [Tooltip("The rod's pole (the child with the capsule mesh and collider). It is not a figure. Empty: a child named 'Pole' is used if there is one.")]
    public Transform pole;

    class Figure
    {
        public Transform t;
        public float pos;          // metres along the rod, from the rod's origin
        public int widthAxis;      // the figure's local axis that runs along the rod
        public int thicknessAxis;  // the figure's local axis that points toward the goals
        public Vector3 baseScale;
        public bool original;
        public bool leaving;       // merging into a neighbour, then hidden or destroyed
        public bool hidden;        // an original that a Fewer augment removed
    }

    readonly List<FigureModifier> modifiers = new List<FigureModifier>();
    readonly List<Figure> figures = new List<Figure>();
    readonly List<float> targets = new List<float>();

    FoosballController rod;
    Figure template;
    float metresPerLocalY = 1f;
    float figureWidth;
    float baseCenter;
    int baseCount;
    float widthScale = 1f, targetWidthScale = 1f;
    float thicknessScale = 1f, targetThicknessScale = 1f;

    public FoosballController Rod => rod;

    /// <summary>The number of figures in the scene, without modifiers.</summary>
    public int BaseCount => baseCount;

    /// <summary>The number of figures the modifiers ask for now.</summary>
    public int TargetCount => targets.Count;

    // ---------------- SETUP ----------------

    void Awake()
    {
        rod = GetComponent<FoosballController>();
        metresPerLocalY = transform.TransformVector(Vector3.up).magnitude;
        if (metresPerLocalY <= 0f) metresPerLocalY = 1f;

        Vector3 axis = transform.up;
        float pitchWidth = Pitch.WidthAlong(axis);
        if (pitchWidth > 0f) wallHalfWidth = pitchWidth / 2f;
        if (pole == null) pole = transform.Find("Pole");
        foreach (Transform child in transform)
        {
            if (!child.gameObject.activeSelf || child == pole) continue;
            figures.Add(new Figure
            {
                t = child,
                pos = child.localPosition.y * metresPerLocalY,
                widthAxis = AxisAlongRod(child, axis),
                thicknessAxis = AxisAlongRod(child, transform.forward), // toward the goals at rest
                baseScale = child.localScale,
                original = true,
            });
            figureWidth = Mathf.Max(figureWidth, WidthAlong(child, axis));
        }

        if (figures.Count == 0)
        {
            Debug.LogWarning($"{name}: RodFigures found no figures (active children). It is disabled.", this);
            enabled = false;
            return;
        }

        figures.Sort((a, b) => a.pos.CompareTo(b.pos));
        template = figures[0];
        baseCount = figures.Count;
        foreach (Figure f in figures) baseCenter += f.pos;
        baseCenter /= baseCount;
        if (figureWidth <= 0f) figureWidth = 0.05f;

        ComputeTargets();

        // Start in the layout at once: no glide when the game starts.
        List<Figure> inPlay = InPlay();
        inPlay.Sort((a, b) => a.pos.CompareTo(b.pos));
        for (int i = 0; i < inPlay.Count && i < targets.Count; i++)
        {
            inPlay[i].pos = targets[i];
            Apply(inPlay[i]);
        }
        UpdateSlideRange();
    }

    /// <summary>The figure's local axis (0 = x, 1 = y, 2 = z) that is most nearly parallel to the rod.</summary>
    static int AxisAlongRod(Transform figure, Vector3 rodAxis)
    {
        int best = 0;
        float bestDot = -1f;
        for (int i = 0; i < 3; i++)
        {
            Vector3 local = Vector3.zero;
            local[i] = 1f;
            float dot = Mathf.Abs(Vector3.Dot(figure.TransformDirection(local), rodAxis));
            if (dot > bestDot) { bestDot = dot; best = i; }
        }
        return best;
    }

    /// <summary>The figure's extent (m) along the rod axis, from its colliders (renderers if it has none).</summary>
    static float WidthAlong(Transform figure, Vector3 axis)
    {
        float min = float.MaxValue, max = float.MinValue;

        void Add(Bounds b)
        {
            float centre = Vector3.Dot(b.center, axis);
            float half = Mathf.Abs(axis.x) * b.extents.x + Mathf.Abs(axis.y) * b.extents.y + Mathf.Abs(axis.z) * b.extents.z;
            min = Mathf.Min(min, centre - half);
            max = Mathf.Max(max, centre + half);
        }

        foreach (Collider c in figure.GetComponentsInChildren<Collider>()) Add(c.bounds);
        if (min > max)
            foreach (Renderer r in figure.GetComponentsInChildren<Renderer>()) Add(r.bounds);

        return min > max ? 0f : max - min;
    }

    // ---------------- MODIFIERS ----------------

    public void Add(FigureModifier m)
    {
        if (m != null && !modifiers.Contains(m)) modifiers.Add(m);
        Refresh();
    }

    public void Remove(FigureModifier m)
    {
        modifiers.Remove(m);
        Refresh();
    }

    public void Refresh()
    {
        if (!enabled) return;
        ComputeTargets();
    }

    // Fixed order: count, then width, then spacing.
    void ComputeTargets()
    {
        float scale = 1f, thick = 1f, maxSpacing = float.MaxValue;
        int delta = 0;
        foreach (FigureModifier m in modifiers)
        {
            delta += m.countDelta;
            scale *= m.widthScale;
            thick *= m.thicknessScale;
            if (m.maxSpacing > 0f) maxSpacing = Mathf.Min(maxSpacing, m.maxSpacing);
        }

        int count = Mathf.Clamp(baseCount + delta, 1, maxFigures);
        targetWidthScale = Mathf.Max(0.01f, scale);
        targetThicknessScale = Mathf.Max(0.01f, thick);

        // Even coverage: n figures, each with a slice of 2 × wallHalfWidth / n.
        // Pushed to one side, the gaps between figures then equal the gap to
        // the far wall. Figures too wide for that close up to minGap, and when
        // even that does not fit, they share the width with no travel.
        float width = figureWidth * targetWidthScale;
        float step = Mathf.Min(2f * wallHalfWidth / count, maxSpacing);
        if (step < width + minGap) step = width + minGap;
        if (count > 1 && (count - 1) * step + width > 2f * wallHalfWidth)
            step = Mathf.Max(0f, (2f * wallHalfWidth - width) / (count - 1));

        targets.Clear();
        float first = baseCenter - (count - 1) * step / 2f;
        for (int i = 0; i < count; i++) targets.Add(first + i * step);

        MatchCount(count);
    }

    // Brings the number of figures in play to count: hidden originals come
    // back first, then copies are made; extra figures merge into a neighbour.
    void MatchCount(int count)
    {
        List<Figure> inPlay = InPlay();

        while (inPlay.Count < count)
        {
            // A figure that is still merging away is on screen: keep it.
            Figure stay = figures.Find(x => x.leaving);
            if (stay != null)
            {
                stay.leaving = false;
                inPlay.Add(stay);
                continue;
            }

            float from = inPlay.Count > 0 ? NearestTo(inPlay, baseCenter).pos : baseCenter;
            Figure f = figures.Find(x => x.hidden) ?? MakeCopy();
            f.hidden = false;
            f.leaving = false;
            f.pos = from;
            f.t.gameObject.SetActive(true);
            Apply(f);
            inPlay.Add(f);
        }

        while (inPlay.Count > count)
        {
            // Copies go first, so the originals stay; among equals, the
            // outermost figure on the right.
            Figure leave = null;
            foreach (Figure f in inPlay)
                if (leave == null || (!f.original && leave.original) ||
                    (f.original == leave.original && f.pos > leave.pos))
                    leave = f;
            leave.leaving = true;
            inPlay.Remove(leave);
        }
    }

    Figure MakeCopy()
    {
        Transform copy = Instantiate(template.t, transform, false);
        copy.localRotation = template.t.localRotation;
        var f = new Figure
        {
            t = copy,
            widthAxis = template.widthAxis,
            thicknessAxis = template.thicknessAxis,
            baseScale = template.baseScale,
            original = false,
        };
        figures.Add(f);
        return f;
    }

    List<Figure> InPlay()
    {
        var list = new List<Figure>();
        foreach (Figure f in figures) if (!f.leaving && !f.hidden) list.Add(f);
        return list;
    }

    static Figure NearestTo(List<Figure> list, float pos)
    {
        Figure best = list[0];
        foreach (Figure f in list)
            if (Mathf.Abs(f.pos - pos) < Mathf.Abs(best.pos - pos)) best = f;
        return best;
    }

    // ---------------- MOTION ----------------

    void FixedUpdate()
    {
        float step = speed * Time.fixedDeltaTime;
        widthScale = Mathf.MoveTowards(widthScale, targetWidthScale, step);
        thicknessScale = Mathf.MoveTowards(thicknessScale, targetThicknessScale, step);

        // Figures and targets, both in order along the rod, matched by index:
        // equal speeds and ordered targets keep the order, so figures never cross.
        List<Figure> inPlay = InPlay();
        inPlay.Sort((a, b) => a.pos.CompareTo(b.pos));
        for (int i = 0; i < inPlay.Count && i < targets.Count; i++)
            inPlay[i].pos = Mathf.MoveTowards(inPlay[i].pos, targets[i], step);

        for (int i = figures.Count - 1; i >= 0; i--)
        {
            Figure f = figures[i];
            if (!f.leaving) continue;

            float into = inPlay.Count > 0 ? NearestTo(inPlay, f.pos).pos : baseCenter;
            f.pos = Mathf.MoveTowards(f.pos, into, step);
            if (Mathf.Abs(f.pos - into) > 0.001f) continue;

            f.leaving = false;
            if (f.original)
            {
                f.hidden = true;
                f.t.gameObject.SetActive(false);
            }
            else
            {
                // Deactivate first: Destroy runs at the end of the frame.
                f.t.gameObject.SetActive(false);
                Destroy(f.t.gameObject);
                figures.RemoveAt(i);
            }
        }

        foreach (Figure f in figures) if (!f.hidden) Apply(f);
        UpdateSlideRange();
    }

    void Apply(Figure f)
    {
        Vector3 p = f.t.localPosition;
        p.y = f.pos / metresPerLocalY;
        f.t.localPosition = p;

        Vector3 s = f.baseScale;
        s[f.widthAxis] *= widthScale;
        if (f.thicknessAxis != f.widthAxis) s[f.thicknessAxis] *= thicknessScale;
        f.t.localScale = s;
    }

    // From the figures as they are now (not the targets), so the rod never
    // slides a figure into a side wall while the layout changes.
    void UpdateSlideRange()
    {
        float reach = 0f;
        foreach (Figure f in figures)
            if (!f.hidden) reach = Mathf.Max(reach, Mathf.Abs(f.pos));

        reach += figureWidth * widthScale / 2f;
        rod.slideRange = Mathf.Max(0f, wallHalfWidth - reach);
    }
}
