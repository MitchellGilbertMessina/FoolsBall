using UnityEngine;

/// <summary>
/// Reverse Controls: the target team's slide is mirrored, so pushing the
/// handle in moves the rod out. The rod position mirrors at once, so each rod
/// glides to its mirrored spot when this starts (and back when it ends).
/// Works for the Arduino rods and the mouse alike (RodInputHub).
/// </summary>
[CreateAssetMenu(fileName = "ReverseControls", menuName = "FoolsBall/Augments/Reverse Controls")]
public class ReverseControlsAugment : AugmentDefinition
{
    [Tooltip("Mirror the spin as well as the slide.")]
    public bool reverseSpin;

    public override Activation Begin(AugmentContext ctx, TeamMask targets)
    {
        var run = new Run();
        RodInputHub.SetInputModifier(run, targets, -1f, reverseSpin ? -1f : 1f);
        return run;
    }

    class Run : Activation
    {
        public override void End() => RodInputHub.RemoveInputModifier(this);
    }
}
