using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the Arduino firmware sends, and which value in a line belongs to which rod.
/// Make one asset per hardware build and set it on SerialManager.
///
///  - SerialManager accepts a port only when its lines have at least
///    RequiredValueCount values.
///  - SerialRodSource turns the values into RodStates.
///
/// The asset is read-only at runtime: limit switches recalibrate a copy.
/// The serial protocol is described in Hardware/README.md. When the firmware
/// changes, change this asset in the same commit.
/// </summary>
[CreateAssetMenu(fileName = "RodHardwareProfile", menuName = "FoolsBall/Rod Hardware Profile")]
public class RodHardwareProfile : ScriptableObject
{
    [System.Serializable]
    public class RodMapping
    {
        [Tooltip("Matches FoosballController.rodId")]
        public int rodId;

        [Header("Value index in each line (-1 = not wired)")]
        public int rotationIndex;
        public int slideIndex;
        public int buttonIndex = -1;
        public int limitAIndex = -1;
        public int limitBIndex = -1;

        [Header("Slide calibration (raw units)")]
        [Tooltip("Start values. Limit switches recalibrate a runtime copy; this asset does not change.")]
        public float slideMin;
        public float slideMax = 1f;
        [Tooltip("If true, limit A = slideMax and limit B = slideMin")]
        public bool invertLimitMapping;

        public int[] Indices => new[] { rotationIndex, slideIndex, buttonIndex, limitAIndex, limitBIndex };
    }

    [Tooltip("Defaults match the two-rod jam build.")]
    public List<RodMapping> rods = new List<RodMapping>
    {
        new RodMapping { rodId = 0, rotationIndex = 0, slideIndex = 1, buttonIndex = 4, limitAIndex = 6, limitBIndex = 7, slideMin = 94.6f, slideMax = 990f },
        new RodMapping { rodId = 1, rotationIndex = 2, slideIndex = 3, buttonIndex = 5, limitAIndex = 8, limitBIndex = 9, slideMin = -671f, slideMax = -17f },
    };

    /// <summary>Each data line must have at least this many values: the highest index read, plus 1.</summary>
    public int RequiredValueCount
    {
        get
        {
            int highest = -1;
            foreach (RodMapping rod in rods)
                foreach (int index in rod.Indices)
                    highest = Mathf.Max(highest, index);
            return highest + 1;
        }
    }

    // Wiring mistakes that otherwise only show as rods that move together.
    void OnValidate()
    {
        var rodIds = new HashSet<int>();
        var indexOwner = new Dictionary<int, int>(); // value index -> rodId

        foreach (RodMapping rod in rods)
        {
            if (rod == null) continue;

            if (!rodIds.Add(rod.rodId))
                Debug.LogWarning($"{name}: rodId {rod.rodId} appears more than once.", this);

            foreach (int index in rod.Indices)
            {
                if (index < 0) continue;
                if (indexOwner.TryGetValue(index, out int owner))
                    Debug.LogWarning($"{name}: value index {index} is used twice (rod {owner} and rod {rod.rodId}).", this);
                else
                    indexOwner[index] = rod.rodId;
            }
        }
    }
}
