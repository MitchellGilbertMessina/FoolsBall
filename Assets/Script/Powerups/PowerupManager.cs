using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Starts and clears power-ups. The power-ups are the Powerup components on
/// this object and its children: add a component to add a power-up, disable
/// it to take it out of the draw.
///
/// Anything can start one: call ActivateRandom() (a key here, an Arduino
/// button, a timer). ClearAll() reverts every active power-up. A new match
/// (FoosballGameManager.MatchReset) also clears them.
/// </summary>
public class PowerupManager : MonoBehaviour
{
    [Header("Keys")]
    public Key applyKey = Key.Enter;
    [Tooltip("Revert every active power-up.")]
    public Key clearAllKey = Key.Backspace;

    [Header("Duration")]
    [Tooltip("Seconds before active power-ups wear off by themselves. 0 = they last until cleared. A new power-up restarts the time.")]
    public float powerupDuration = 0f;

    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;

    readonly List<Powerup> powerups = new List<Powerup>();
    float expiresAt = -1f;

    public IReadOnlyList<Powerup> Powerups => powerups;

    void Awake()
    {
        GetComponentsInChildren(true, powerups);
        if (powerups.Count == 0)
            Debug.LogWarning($"{name}: PowerupManager has no Powerup components on this object or its children.", this);
    }

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match != null) match.MatchReset += ClearAll;
    }

    void OnDisable()
    {
        if (match != null) match.MatchReset -= ClearAll;
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (applyKey != Key.None && kb[applyKey].wasPressedThisFrame) ActivateRandom();
            if (clearAllKey != Key.None && kb[clearAllKey].wasPressedThisFrame) ClearAll();
        }

        if (expiresAt > 0f && Time.time >= expiresAt)
            ClearAll();
    }

    /// <summary>Applies one power-up, picked at random from those that can apply now.</summary>
    [ContextMenu("Activate Random")]
    public void ActivateRandom()
    {
        var available = new List<Powerup>();
        foreach (Powerup p in powerups)
            if (p != null && p.isActiveAndEnabled && p.CanApply) available.Add(p);

        if (available.Count == 0)
        {
            Debug.Log("Powerup: none can apply now.");
            return;
        }

        available[Random.Range(0, available.Count)].Apply();
        if (powerupDuration > 0f) expiresAt = Time.time + powerupDuration;
    }

    /// <summary>Reverts every active power-up.</summary>
    [ContextMenu("Clear All")]
    public void ClearAll()
    {
        expiresAt = -1f;
        foreach (Powerup p in powerups)
            if (p != null && p.IsActive) p.Revert();
        Debug.Log("Powerups cleared");
    }
}
