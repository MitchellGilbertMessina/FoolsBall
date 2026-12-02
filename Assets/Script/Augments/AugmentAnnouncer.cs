using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Shows the augment that a goal started, for example "Wider Goals: Red",
/// with its description below, then fades out. A new announcement replaces
/// the one on screen. A first, simple version of the display step in the
/// planned post-goal sequence.
/// </summary>
public class AugmentAnnouncer : MonoBehaviour
{
    [Tooltip("Found automatically when empty.")]
    public AugmentManager manager;

    [Tooltip("Shows the augment's name and its target.")]
    public TMP_Text title;
    [Tooltip("Optional. Shows the augment's description.")]
    public TMP_Text description;

    public float showSeconds = 3f;
    public float fadeSeconds = 0.5f;

    public Color redColor = new Color(1f, 0.42f, 0.42f);
    public Color blueColor = new Color(0.42f, 0.72f, 1f);
    public Color bothColor = Color.white;

    Coroutine showing;

    void OnEnable()
    {
        if (title == null)
        {
            Debug.LogWarning($"{name}: AugmentAnnouncer has no Title text, so it shows nothing.", this);
            return;
        }

        if (manager == null) manager = FindAnyObjectByType<AugmentManager>();
        if (manager == null)
        {
            Debug.LogWarning($"{name}: AugmentAnnouncer found no AugmentManager.", this);
            return;
        }

        manager.Announced += Show;
        SetAlpha(0f);
    }

    void OnDisable()
    {
        if (manager != null) manager.Announced -= Show;
    }

    void Show(Activation a, bool again)
    {
        if (title == null || a.Definition == null) return;

        string who = a.Definition.scope == AugmentScope.Table ? "" : ": " + TargetName(a.Targets);
        title.text = a.Definition.Name + who + (again ? " (again)" : "");
        title.color = TargetColor(a.Targets, a.Definition.scope);

        if (description != null)
        {
            description.text = a.Definition.description;
            description.color = Color.white;
        }

        if (showing != null) StopCoroutine(showing);
        showing = StartCoroutine(ShowThenFade());
    }

    IEnumerator ShowThenFade()
    {
        SetAlpha(1f);
        yield return new WaitForSeconds(showSeconds);

        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
        {
            SetAlpha(1f - t / fadeSeconds);
            yield return null;
        }
        SetAlpha(0f);
        showing = null;
    }

    void SetAlpha(float alpha)
    {
        if (title != null) title.alpha = alpha;
        if (description != null) description.alpha = alpha;
    }

    static string TargetName(TeamMask targets) =>
        targets == TeamMask.Both ? "Both teams" : targets == TeamMask.Red ? "Red" : "Blue";

    Color TargetColor(TeamMask targets, AugmentScope scope)
    {
        if (scope == AugmentScope.Table || targets == TeamMask.Both) return bothColor;
        return targets == TeamMask.Red ? redColor : blueColor;
    }
}
