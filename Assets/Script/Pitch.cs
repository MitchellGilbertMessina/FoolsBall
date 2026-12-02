using UnityEngine;

/// <summary>
/// The playing surface: the scene object named 'Field' (its renderer, or its
/// collider). The rods and the end walls measure the pitch from it, so a
/// table of a new size needs only the Field and the walls changed.
/// </summary>
public static class Pitch
{
    /// <summary>The Field's world bounds. False when the scene has no Field.</summary>
    public static bool TryGetBounds(out Bounds bounds)
    {
        bounds = default;
        GameObject field = GameObject.Find("Field");
        if (field == null) return false;

        // The renderer first: its bounds are valid in any Awake. A collider's
        // bounds can be empty before its object is enabled.
        if (field.TryGetComponent(out Renderer r)) bounds = r.bounds;
        if (bounds.size == Vector3.zero && field.TryGetComponent(out Collider c)) bounds = c.bounds;
        return bounds.size != Vector3.zero;
    }

    /// <summary>The pitch's width (m) along a world direction, or 0 when there is no Field.</summary>
    public static float WidthAlong(Vector3 direction)
    {
        if (!TryGetBounds(out Bounds b)) return 0f;
        Vector3 d = direction.normalized;
        return Mathf.Abs(d.x) * b.size.x + Mathf.Abs(d.y) * b.size.y + Mathf.Abs(d.z) * b.size.z;
    }
}
