using UnityEngine;

/// <summary>
/// Makes one ball pulse between visible and almost invisible (Ghost Ball). It swaps
/// the ball's materials for transparent copies while it is on the ball, and
/// puts the original materials back when it is removed, so the ball is opaque
/// again (and catches the projected images again).
/// </summary>
public class BallGhost : MonoBehaviour
{
    [Tooltip("Seconds for one pulse (visible → invisible → visible).")]
    public float period = 2f;
    [Tooltip("Part of each pulse (0..1) the ball is at its faintest.")]
    [Range(0f, 0.9f)] public float hiddenFraction = 0.3f;
    [Tooltip("Opacity of the ball at its faintest (0 = invisible).")]
    [Range(0f, 1f)] public float hiddenOpacity = 0.08f;

    Renderer[] renderers;
    Material[][] originals;
    UnityEngine.Rendering.ShadowCastingMode[] originalShadows;
    Material[][] copies;
    string[][] colourProps;
    Color[][] startColours;
    float phase;

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        originalShadows = new UnityEngine.Rendering.ShadowCastingMode[renderers.Length];
        originals = new Material[renderers.Length][];
        copies = new Material[renderers.Length][];
        colourProps = new string[renderers.Length][];
        startColours = new Color[renderers.Length][];
        phase = Random.value; // balls do not all blink together

        for (int i = 0; i < renderers.Length; i++)
        {
            originals[i] = renderers[i].sharedMaterials;
            int n = originals[i].Length;
            copies[i] = new Material[n];
            colourProps[i] = new string[n];
            startColours[i] = new Color[n];
            for (int k = 0; k < n; k++)
            {
                if (originals[i][k] == null) continue;
                var m = new Material(originals[i][k]);
                FadeUtil.TryMakeTransparent(m);
                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                colourProps[i][k] = prop;
                if (prop != null) startColours[i][k] = m.GetColor(prop);
                copies[i][k] = m;
            }
            renderers[i].sharedMaterials = copies[i];

            // No shadow while ghosted: it would give the hidden ball away.
            originalShadows[i] = renderers[i].shadowCastingMode;
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void Update()
    {
        // A cosine pulse, pushed past the edges so it holds fully hidden for
        // hiddenFraction of the time and fully visible for a while too.
        float t = (Time.time / Mathf.Max(0.1f, period) + phase) * Mathf.PI * 2f;
        float wave = 0.5f + 0.5f * Mathf.Cos(t);                      // 1 → 0 → 1
        // Hidden while wave < hiddenFraction, fully visible while
        // wave > 1 - hiddenFraction, a smooth fade between.
        float alpha = Mathf.Clamp01((wave - hiddenFraction) / Mathf.Max(0.01f, 1f - 2f * hiddenFraction));
        alpha = Mathf.Lerp(hiddenOpacity, 1f, alpha);

        for (int i = 0; i < renderers.Length; i++)
            for (int k = 0; k < copies[i].Length; k++)
            {
                if (copies[i][k] == null || colourProps[i][k] == null) continue;
                Color c = startColours[i][k];
                c.a *= alpha;
                copies[i][k].SetColor(colourProps[i][k], c);
            }
    }

    void OnDestroy()
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].sharedMaterials = originals[i];
                renderers[i].shadowCastingMode = originalShadows[i];
            }
            foreach (Material m in copies[i]) if (m != null) Destroy(m);
        }
    }
}
