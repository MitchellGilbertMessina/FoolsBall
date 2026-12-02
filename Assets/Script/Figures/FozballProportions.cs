using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// Put on the root of the FozballPlayer_v3 model (the object on the rod axis).
/// Scales Body / Head / Feet independently and keeps the head and feet attached.
/// Also measures the result against the rod spec (above <= 3.2 cm, below 6.0-6.5 cm, depth <= 3 cm).
[ExecuteAlways]
[DisallowMultipleComponent]
public class FozballProportions : MonoBehaviour
{
    [Header("Parts (auto-found by name)")]
    public Transform body;
    public Transform head;
    public Transform feet;

    [Header("Proportions (x = width along rod, y = height, z = thickness)")]
    public Vector3 bodyScale = Vector3.one;
    public Vector3 headScale = Vector3.one;
    public Vector3 feetScale = Vector3.one;

    [Header("Joints in metres on the unscaled body (from the model)")]
    public float headJointY = 0.0015f;   // neck, where the head's pivot sits
    public float feetJointY = -0.0545f;  // bottom of the legs, where the feet's pivot sits

    [Header("Spec (metres)")]
    public float maxAboveRod = 0.032f;
    public Vector2 belowRodRange = new Vector2(0.060f, 0.065f);
    public float maxThickness = 0.030f;

    // Measured in this object's local space; read-only in practice.
    [HideInInspector] public float aboveRod, belowRod, width, thickness;

    void Reset() => FindParts();
    void Awake() { FindParts(); Apply(); }
    void OnValidate() { FindParts(); Apply(); }
    void Update() { if (!Application.isPlaying) Apply(); }

    void FindParts()
    {
        if (!body) body = FindDeep(transform, "Body");
        if (!head) head = FindDeep(transform, "Head");
        if (!feet) feet = FindDeep(transform, "Feet");
    }

    static Transform FindDeep(Transform t, string name)
    {
        foreach (Transform c in t)
        {
            if (c.name == name) return c;
            var r = FindDeep(c, name);
            if (r) return r;
        }
        return null;
    }

    public void Apply()
    {
        if (!body || !head || !feet) return;
        body.localPosition = Vector3.zero;
        body.localScale = bodyScale;
        head.localScale = headScale;
        feet.localScale = feetScale;
        // Joints are points on the body mesh, so they move with the body's scale.
        // Parts are siblings of Body under the same parent; convert via that parent.
        head.localPosition = SiblingPoint(new Vector3(0, headJointY, 0));
        feet.localPosition = SiblingPoint(new Vector3(0, feetJointY, 0));
        Measure();
    }

    Vector3 SiblingPoint(Vector3 bodyLocal)
    {
        // body local -> body's parent local (body has no rotation)
        return Vector3.Scale(bodyLocal, bodyScale);
    }

    void Measure()
    {
        var min = Vector3.positiveInfinity; var max = Vector3.negativeInfinity;
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            var b = mf.sharedMesh.bounds;
            var m = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = m.MultiplyPoint3x4(c);
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
        }
        aboveRod = max.y; belowRod = -min.y; width = max.x - min.x; thickness = max.z - min.z;
    }

    public bool AboveOk => aboveRod <= maxAboveRod + 1e-5f;
    public bool BelowOk => belowRod >= belowRodRange.x - 1e-5f && belowRod <= belowRodRange.y + 1e-5f;
    public bool ThicknessOk => thickness <= maxThickness + 1e-5f;

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        float w = Mathf.Max(width, 0.04f) * 0.75f;
        Gizmos.color = AboveOk ? Color.green : Color.red;
        Gizmos.DrawLine(new Vector3(-w, maxAboveRod, 0), new Vector3(w, maxAboveRod, 0));
        Gizmos.color = BelowOk ? Color.green : Color.red;
        Gizmos.DrawLine(new Vector3(-w, -belowRodRange.x, 0), new Vector3(w, -belowRodRange.x, 0));
        Gizmos.DrawLine(new Vector3(-w, -belowRodRange.y, 0), new Vector3(w, -belowRodRange.y, 0));
        Gizmos.color = Color.yellow; // rod axis
        Gizmos.DrawLine(new Vector3(-w * 1.5f, 0, 0), new Vector3(w * 1.5f, 0, 0));
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(FozballProportions))]
class FozballProportionsEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var t = (FozballProportions)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Measured", EditorStyles.boldLabel);
        Row("Above rod", t.aboveRod, t.AboveOk, $"≤ {t.maxAboveRod * 100:0.0} cm");
        Row("Below rod", t.belowRod, t.BelowOk, $"{t.belowRodRange.x * 100:0.0}–{t.belowRodRange.y * 100:0.0} cm");
        Row("Thickness", t.thickness, t.ThicknessOk, $"≤ {t.maxThickness * 100:0.0} cm");
        EditorGUILayout.LabelField("Width along rod", $"{t.width * 100:0.00} cm");
        if (GUILayout.Button("Reset proportions"))
        {
            Undo.RecordObject(t, "Reset proportions");
            t.bodyScale = t.headScale = t.feetScale = Vector3.one; t.Apply();
        }
    }

    static void Row(string label, float v, bool ok, string spec)
    {
        var style = new GUIStyle(EditorStyles.label) { normal = { textColor = ok ? new Color(0.3f, 0.8f, 0.3f) : new Color(0.95f, 0.35f, 0.3f) } };
        EditorGUILayout.LabelField(label, $"{v * 100:0.00} cm   (spec {spec}){(ok ? "" : "  ✗")}", style);
    }
}
#endif
