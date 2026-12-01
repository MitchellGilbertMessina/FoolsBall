using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives each figure on the target team's rods in one row a copy. The figure
/// slides one way along the rod and the copy slides the other way. The rod's
/// slide range gets smaller, so the outer figure stays on the table.
///
/// The figures are the active children of each rod. It is made for rods with
/// one figure (the goalies). On a rod with more figures, the copies can overlap.
/// </summary>
[CreateAssetMenu(fileName = "SeeingDouble", menuName = "FoolsBall/Augments/Seeing Double")]
public class SeeingDoubleAugment : AugmentDefinition
{
    [Tooltip("Rods in this row get the copies. Back = goalies.")]
    public FoosRow row = FoosRow.Back;

    [Tooltip("How far each figure moves from its place, along the rod (rod local Y).")]
    public float spread = 0.25f;

    [Tooltip("Rod local units per second.")]
    public float speed = 0.33f;

    public override bool CanStart(AugmentContext ctx, TeamMask targets) =>
        ctx.Rods(targets, row).Count > 0;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run { ctx = ctx, speed = speed };

        foreach (FoosballController rod in ctx.Rods(targets, row))
        {
            foreach (Transform figure in Figures(rod))
            {
                Vector3 home = ctx.Home(figure);

                Transform copy = Instantiate(figure, figure.parent);
                copy.localPosition = figure.localPosition;
                copy.localRotation = figure.localRotation;
                copy.localScale = figure.localScale;
                run.copies.Add(copy.gameObject);
                run.figures.Add(figure);

                ctx.Glide(figure, WithY(figure.localPosition, home.y + spread), speed, local: true);
                ctx.Glide(copy, WithY(figure.localPosition, home.y - spread), speed, local: true);
            }

            // Figure local Y runs along the rod; the rod's Y scale turns it into
            // the units of slideRange.
            run.slideRanges[rod] = rod.slideRange;
            rod.slideRange = Mathf.Max(0f, rod.slideRange - spread * rod.transform.localScale.y);
        }

        return run;
    }

    // A snapshot, taken before any copy is made. Inactive children are skipped,
    // which also skips copies that an earlier run deactivated but did not yet destroy.
    static List<Transform> Figures(FoosballController rod)
    {
        var result = new List<Transform>();
        foreach (Transform child in rod.transform)
            if (child.gameObject.activeSelf) result.Add(child);
        return result;
    }

    static Vector3 WithY(Vector3 v, float y) { v.y = y; return v; }

    class Run : Activation
    {
        public AugmentContext ctx;
        public float speed;
        public readonly List<GameObject> copies = new List<GameObject>();
        public readonly List<Transform> figures = new List<Transform>();
        public readonly Dictionary<FoosballController, float> slideRanges = new Dictionary<FoosballController, float>();

        public override void End()
        {
            foreach (GameObject copy in copies)
            {
                if (copy == null) continue;
                // Destroy runs at the end of the frame. Deactivate now, so the
                // collider is gone at once and a new run does not copy it.
                copy.SetActive(false);
                Destroy(copy);
            }

            foreach (Transform figure in figures)
                if (figure != null)
                    ctx.Glide(figure, WithY(figure.localPosition, ctx.Home(figure).y), speed, local: true);

            foreach (KeyValuePair<FoosballController, float> range in slideRanges)
                if (range.Key != null) range.Key.slideRange = range.Value;
        }
    }
}
