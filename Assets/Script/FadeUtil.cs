using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Fades an object away, then destroys it. Every renderer and every material
/// slot fades. Run it on a component of the object itself:
/// StartCoroutine(FadeUtil.Fade(gameObject, 1f)).
///
/// Transparent materials fade by alpha, on per-object copies, so the shared
/// material assets never change. If any material is opaque (it ignores alpha),
/// the whole object shrinks instead, so the fade works either way.
/// </summary>
public static class FadeUtil
{
    /// <param name="stopEarly">Optional: when it returns true, the object is destroyed at once (for example, out of sight under the table).</param>
    public static IEnumerator Fade(GameObject target, float seconds, Func<bool> stopEarly = null)
    {
        if (target == null) yield break;

        // TryGetComponent, not ??: a missing component is a "fake null" in the Editor.
        if (!target.TryGetComponent(out FadeCleanup cleanup)) cleanup = target.AddComponent<FadeCleanup>();
        var faded = new List<(Material mat, string prop, Color start)>();
        bool shrink = false;

        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            foreach (Material m in r.materials) // per-renderer copies of every slot
            {
                cleanup.copies.Add(m);
                // An opaque URP Lit / Simple Lit / Unlit copy becomes
                // transparent now, so the object can stay opaque during play
                // (decals only draw on opaque surfaces) and still fade out.
                if (m.renderQueue < 3000) TryMakeTransparent(m);

                string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
                if (prop != null && m.renderQueue >= 3000) faded.Add((m, prop, m.GetColor(prop)));
                else shrink = true;
            }
        }

        Transform root = target.transform;
        Vector3 startScale = root.localScale;
        float startTime = Time.time;

        while (target != null)
        {
            float t = seconds > 0f ? Mathf.Clamp01((Time.time - startTime) / seconds) : 1f;

            if (shrink)
            {
                root.localScale = startScale * (1f - t);
            }
            else
            {
                foreach (var f in faded)
                {
                    Color c = f.start;
                    c.a = f.start.a * (1f - t);
                    f.mat.SetColor(f.prop, c);
                }
            }

            if (t >= 1f || (stopEarly != null && stopEarly())) break;
            yield return null;
        }

        if (target != null) Object.Destroy(target);
    }

    /// <summary>
    /// Switches a URP material (one with a _Surface setting: Lit, Simple Lit,
    /// Unlit) from opaque to alpha-blended transparent at runtime. Other
    /// shaders are left alone (the object then shrinks instead).
    /// </summary>
    public static void TryMakeTransparent(Material m)
    {
        if (!m.HasProperty("_Surface")) return;

        m.SetFloat("_Surface", 1f); // Transparent
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f); // Alpha
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }
}

/// <summary>Destroys the material copies a fade made, however the object is destroyed.</summary>
public class FadeCleanup : MonoBehaviour
{
    public readonly List<Material> copies = new List<Material>();

    void OnDestroy()
    {
        foreach (Material m in copies)
            if (m != null) Destroy(m);
    }
}
