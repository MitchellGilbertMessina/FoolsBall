using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// One player's projection point: a URP Decal Projector that shows the image
/// of an augment that has just taken effect on this player. Place and angle
/// it toward that player's side of the table, so the image falls over the
/// pitch and figures facing them.
///
/// When an augment affects this team (alone, both teams, or the whole table),
/// its Projected Image fades in, stays for showSeconds, and fades out. A new
/// augment replaces the image and starts the time again. An augment with no
/// image shows nothing.
///
/// Needs the Decal renderer feature on the URP renderer, and a decal material
/// on the projector (shader "Shader Graphs/Decal"). The projector works on its
/// own copy of that material, so the asset never changes.
/// </summary>
[RequireComponent(typeof(DecalProjector))]
public class AugmentProjector : MonoBehaviour
{
    [Tooltip("The player this projector shows augments for.")]
    public FoosTeam team = FoosTeam.Blue;

    [Tooltip("Seconds the image stays at full strength.")]
    public float showSeconds = 6f;
    [Tooltip("Seconds to fade in, and again to fade out.")]
    public float fadeSeconds = 0.3f;

    [Tooltip("The decal material's image property. 'Base_Map' for URP's default decal shader.")]
    public string textureProperty = "Base_Map";

    [Tooltip("Found automatically when empty.")]
    public AugmentManager augments;

    DecalProjector projector;
    Material material;
    Coroutine showing;

    void Awake()
    {
        projector = GetComponent<DecalProjector>();
        projector.fadeFactor = 0f; // dark until an augment takes effect

        if (projector.material == null)
        {
            Debug.LogWarning($"{name}: AugmentProjector needs a decal material on its Decal Projector.", this);
            return;
        }

        material = new Material(projector.material) { name = projector.material.name + " (" + team + ")" };
        projector.material = material;

        if (!material.HasProperty(textureProperty))
            Debug.LogWarning($"{name}: the decal material has no '{textureProperty}' property. Set Texture Property to its image property.", this);
    }

    void OnEnable()
    {
        if (augments == null) augments = FindAnyObjectByType<AugmentManager>();
        if (augments != null) augments.AugmentShown += OnAugmentShown;
        else Debug.LogWarning($"{name}: AugmentProjector found no AugmentManager.", this);
    }

    void OnDisable()
    {
        if (augments != null) augments.AugmentShown -= OnAugmentShown;
        if (showing != null) StopCoroutine(showing);
        showing = null;
        if (projector != null) projector.fadeFactor = 0f;
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }

    void OnAugmentShown(AugmentDefinition def, TeamMask teams, bool again)
    {
        if (def == null || def.projectedImage == null || material == null) return;
        if (!teams.Includes(team)) return;

        material.SetTexture(textureProperty, def.projectedImage);
        if (showing != null) StopCoroutine(showing);
        showing = StartCoroutine(Show());
    }

    // Fade in from where it is now (so a replacement does not flicker), hold,
    // then fade out.
    IEnumerator Show()
    {
        float from = projector.fadeFactor;
        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
        {
            projector.fadeFactor = Mathf.Lerp(from, 1f, t / fadeSeconds);
            yield return null;
        }
        projector.fadeFactor = 1f;

        yield return new WaitForSeconds(showSeconds);

        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
        {
            projector.fadeFactor = Mathf.Lerp(1f, 0f, t / fadeSeconds);
            yield return null;
        }
        projector.fadeFactor = 0f;
        showing = null;
    }
}
