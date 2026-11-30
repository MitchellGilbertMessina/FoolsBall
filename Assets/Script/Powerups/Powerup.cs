using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Base class for one power-up. To add a power-up, make a subclass and put it
/// on the PowerupManager object (or a child). The manager finds it there.
///
///  - OnApply starts the effect. It can run again while the power-up is active.
///  - OnRevert puts the table back the way it was. It must be safe to call
///    when nothing is applied.
///  - CanApply is false when another Apply would do nothing (for example, the
///    figures are already doubled). The manager then picks another power-up.
///
/// Find rods through RodInputHub.Rods (filter by team and row), not through
/// Inspector references. Then the power-up works with any number of rods.
/// </summary>
public abstract class Powerup : MonoBehaviour
{
    [Tooltip("Name in logs. The class name is used when empty.")]
    public string displayName;

    public bool IsActive { get; private set; }

    public string Name => string.IsNullOrEmpty(displayName) ? GetType().Name : displayName;

    public virtual bool CanApply => true;

    public void Apply()
    {
        Debug.Log($"Powerup: {Name}");
        IsActive = true;
        OnApply();
    }

    public void Revert()
    {
        OnRevert();
        IsActive = false;
    }

    protected abstract void OnApply();
    protected abstract void OnRevert();

    // ---------------- MOTION ----------------

    // One glide per Transform. A new glide replaces the old one, so two
    // coroutines never move the same object in different directions.
    readonly Dictionary<Transform, Coroutine> glides = new Dictionary<Transform, Coroutine>();

    /// <summary>Moves t to target at speed (units per second), in world or local space.</summary>
    protected void Glide(Transform t, Vector3 target, float speed, bool local)
    {
        if (t == null) return;
        if (glides.TryGetValue(t, out Coroutine running) && running != null) StopCoroutine(running);

        // An inactive object cannot run a coroutine, so jump there instead.
        if (!gameObject.activeInHierarchy)
        {
            if (local) t.localPosition = target; else t.position = target;
            glides.Remove(t);
            return;
        }

        glides[t] = StartCoroutine(GlideRoutine(t, target, speed, local));
    }

    IEnumerator GlideRoutine(Transform t, Vector3 target, float speed, bool local)
    {
        while (t != null)
        {
            Vector3 p = local ? t.localPosition : t.position;
            if ((p - target).sqrMagnitude <= 0.000001f) break;

            p = Vector3.MoveTowards(p, target, speed * Time.deltaTime);
            if (local) t.localPosition = p; else t.position = p;
            yield return null;
        }

        if (t != null)
        {
            if (local) t.localPosition = target; else t.position = target;
        }

        // A destroyed Transform still has its instance ID, so Remove finds it.
        glides.Remove(t);
    }
}
