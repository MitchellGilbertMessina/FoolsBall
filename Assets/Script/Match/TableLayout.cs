using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The two table layouts. F3 changes between them during play, also in a build.
///
///  - Classic: the rods and figures as they are in the scene.
///  - Adapted: more figures on each rod, and the midfield rods swap places, so
///    each midfield stands in front of the other team's goal.
///
/// Augments keep running: they work on top of either layout.
/// </summary>
public class TableLayout : MonoBehaviour
{
    [Tooltip("The layout the game starts with. Off = classic.")]
    public bool adapted = true;

    [Header("Adapted layout, per team")]
    [Min(1)] public int goalkeepers = 2;
    [Min(1)] public int midfielders = 3;
    [Tooltip("Space (m) between the centres of two goalkeepers, also for one that an augment adds. Below 0.11, a big ball does not fit between wide keepers.")]
    [Min(0.01f)] public float goalkeeperSpacing = 0.12f;

    readonly Dictionary<RodFigures, FigureModifier> modifiers = new Dictionary<RodFigures, FigureModifier>();
    bool swapped;   // the midfields
    bool changed;   // a value changed in the Inspector during play

    void Start()
    {
        Apply(0f); // at once
    }

    void OnValidate() => changed = true;

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame) adapted = !adapted;
        else if (!changed) return;
        Apply(0.8f);
    }

    void Apply(float seconds)
    {
        changed = false;
        FoosballController red = null, blue = null;
        foreach (FoosballController rod in RodInputHub.Rods)
        {
            if (rod.row == FoosRow.Front)
            {
                if (rod.team == FoosTeam.Red) red = rod; else blue = rod;
            }

            if (!rod.TryGetComponent(out RodFigures figures)) continue;
            if (!modifiers.TryGetValue(figures, out FigureModifier m)) modifiers[figures] = m = new FigureModifier();
            bool goalie = rod.row == FoosRow.Back;
            m.countDelta = adapted ? (goalie ? goalkeepers : midfielders) - figures.BaseCount : 0;
            m.maxSpacing = adapted && goalie ? goalkeeperSpacing : 0f;
            figures.Add(m);
        }

        if (swapped == adapted) return;
        swapped = adapted;
        MidfieldSwitchAugment.Swap(red, blue, 0.15f, 0.15f, seconds);
    }
}
