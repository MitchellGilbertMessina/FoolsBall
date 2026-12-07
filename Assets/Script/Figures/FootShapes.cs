using UnityEngine;

/// <summary>
/// Which collider the figures' feet use, for every figure at once. Pick the
/// shape here; FootShape on each body prefab's Feet applies it when a figure is made.
///   Rounded: flat front, rounded corners. Most hits go straight.
///   Curved:  a gentle curve. Up to about 20 degrees off the edge.
///   Pointed: a tight curve with angled sides. Up to about 35-40 degrees.
/// </summary>
[CreateAssetMenu(fileName = "FootShapes", menuName = "FoolsBall/Foot Shapes")]
public class FootShapes : ScriptableObject
{
    public enum Shape { Rounded, Curved, Pointed }

    [Tooltip("The shape every figure's feet use. The settings panel (H) also changes it during play.")]
    public Shape shape = Shape.Pointed;

    public Mesh rounded;
    public Mesh curved;
    public Mesh pointed;

    public Mesh Current => shape == Shape.Rounded ? rounded : shape == Shape.Curved ? curved : pointed;
}
