using UnityEngine;

/// <summary>
/// Invisible walls from the top of each table wall up to the lid. Without them
/// there is a gap above the walls, and a ball kicked hard and high flies out
/// through it and is lost. Lobs over the figures still work: only the gap
/// above the walls is closed.
///
/// Made when the game starts, from the walls and the lid in the scene.
/// </summary>
public class TableGlass : MonoBehaviour
{
    [Tooltip("The parent of the table walls. Empty: the object named 'Wall'.")]
    public Transform walls;
    [Tooltip("The lid over the table. Empty: the object named 'Lid'.")]
    public Collider lid;

    void Start()
    {
        if (walls == null && GameObject.Find("Wall") is GameObject w) walls = w.transform;
        if (lid == null && GameObject.Find("Lid") is GameObject l) l.TryGetComponent(out lid);
        if (walls == null || lid == null)
        {
            Debug.LogWarning("TableGlass: no walls or no lid found, so the gap above the walls stays open.", this);
            return;
        }

        float top = lid.bounds.min.y;
        foreach (BoxCollider wall in walls.GetComponentsInChildren<BoxCollider>())
        {
            if (wall.isTrigger) continue;
            Bounds b = wall.bounds; // the walls are square to the table, so their bounds are their shape
            if (b.max.y >= top) continue;

            var glass = new GameObject(wall.name + " (glass)"); // in world space, so a moved Systems object cannot move it
            glass.transform.position = new Vector3(b.center.x, (b.max.y + top) / 2f, b.center.z);
            var box = glass.AddComponent<BoxCollider>();
            box.size = new Vector3(b.size.x, top - b.max.y, b.size.z);
            box.sharedMaterial = wall.sharedMaterial;
        }
    }
}
