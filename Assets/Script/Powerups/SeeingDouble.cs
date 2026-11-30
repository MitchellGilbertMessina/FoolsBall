using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives each figure on the rods in one row a copy. The figure slides one way
/// along the rod and the copy slides the other way. The rod's slide range gets
/// smaller, so the outer figure stays on the table.
///
/// The figures are the active children of each rod. The rods come from
/// RodInputHub.Rods, so both teams get the effect and the power-up needs no
/// rod references. It is made for rods with one figure (the goalies). On a
/// rod with more figures, the copies can overlap.
/// </summary>
public class SeeingDouble : Powerup
{
    [Tooltip("Rods in this row get the copies. Back = goalies.")]
    public FoosRow row = FoosRow.Back;

    [Tooltip("How far each figure moves from its place, along the rod (rod local Y).")]
    public float spread = 0.25f;

    [Tooltip("Rod local units per second.")]
    public float speed = 0.33f;

    readonly List<GameObject> clones = new List<GameObject>();
    // The first place of each figure. Kept for the whole game, so a second
    // Apply during a Revert glide still uses the true place.
    readonly Dictionary<Transform, float> figureHomeY = new Dictionary<Transform, float>();
    readonly Dictionary<FoosballController, float> slideRangeHome = new Dictionary<FoosballController, float>();

    public override bool CanApply => !IsActive && RodsInRow().Count > 0;

    protected override void OnApply()
    {
        foreach (FoosballController rod in RodsInRow())
        {
            foreach (Transform figure in Figures(rod))
            {
                if (!figureHomeY.TryGetValue(figure, out float homeY))
                    figureHomeY[figure] = homeY = figure.localPosition.y;

                Transform clone = Instantiate(figure, figure.parent);
                clone.localPosition = figure.localPosition;
                clone.localRotation = figure.localRotation;
                clone.localScale = figure.localScale;
                clones.Add(clone.gameObject);

                Glide(figure, WithY(figure.localPosition, homeY + spread), speed, local: true);
                Glide(clone, WithY(figure.localPosition, homeY - spread), speed, local: true);
            }

            // Figure local Y runs along the rod; the rod's Y scale turns it into
            // the units of slideRange.
            slideRangeHome[rod] = rod.slideRange;
            rod.slideRange = Mathf.Max(0f, rod.slideRange - spread * rod.transform.localScale.y);
        }
    }

    protected override void OnRevert()
    {
        foreach (GameObject clone in clones)
        {
            if (clone == null) continue;
            // Destroy runs at the end of the frame. Deactivate now, so the
            // collider is gone at once and Figures() skips the clone.
            clone.SetActive(false);
            Destroy(clone);
        }
        clones.Clear();

        foreach (KeyValuePair<Transform, float> home in figureHomeY)
            if (home.Key != null)
                Glide(home.Key, WithY(home.Key.localPosition, home.Value), speed, local: true);

        foreach (KeyValuePair<FoosballController, float> range in slideRangeHome)
            if (range.Key != null)
                range.Key.slideRange = range.Value;
        slideRangeHome.Clear();
    }

    List<FoosballController> RodsInRow()
    {
        var result = new List<FoosballController>();
        foreach (FoosballController rod in RodInputHub.Rods)
            if (rod != null && rod.row == row) result.Add(rod);
        return result;
    }

    static List<Transform> Figures(FoosballController rod)
    {
        var result = new List<Transform>();
        foreach (Transform child in rod.transform)
            if (child.gameObject.activeSelf) result.Add(child);
        return result;
    }

    static Vector3 WithY(Vector3 v, float y) { v.y = y; return v; }
}
