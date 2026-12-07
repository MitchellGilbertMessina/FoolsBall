using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives this foot's MeshCollider the shape chosen in the FootShapes asset.
/// After a change in play (the settings panel), ApplyAll updates every foot.
/// </summary>
[RequireComponent(typeof(MeshCollider))]
public class FootShape : MonoBehaviour
{
    public FootShapes shapes;

    static readonly List<FootShape> all = new List<FootShape>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void OnEnable()
    {
        all.Add(this);
        Apply();
    }

    void OnDisable() => all.Remove(this);

    void Apply()
    {
        if (shapes != null && shapes.Current != null) GetComponent<MeshCollider>().sharedMesh = shapes.Current;
    }

    /// <summary>Every foot in play takes the shape chosen now.</summary>
    public static void ApplyAll()
    {
        foreach (FootShape foot in all) foot.Apply();
    }
}
