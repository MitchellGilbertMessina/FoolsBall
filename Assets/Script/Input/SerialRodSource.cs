using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns the Arduino's comma-separated values (via SerialManager) into RodStates.
/// Which value belongs to which rod comes from the RodHardwareProfile set on
/// SerialManager. This script does the interpretation: slide calibration,
/// limit-switch recalibration and rotation zeroing.
/// </summary>
[DefaultExecutionOrder(-200)]
public class SerialRodSource : RodInputSource
{
    // Runtime state for one rod. The calibration is a copy: limit switches
    // change it, and the profile asset must not change.
    class RodRuntime
    {
        public RodHardwareProfile.RodMapping map;
        public float slideMin, slideMax;
        public bool rotationOffsetSet;
        public float rotationOffset;
        public bool prevLimitA, prevLimitB;
        public bool windowStarted, prevEnd; // travel window (relative slide)
        public RodState state;
    }

    [Tooltip("Treat each rod's angle at the first reading after connecting as upright (0°).")]
    public bool zeroRotationOnConnect = true;

    readonly List<RodRuntime> rods = new List<RodRuntime>();
    RodHardwareProfile loadedProfile;
    long connectionId = -1;

    public override string DisplayName =>
        SerialManager.Instance != null && SerialManager.Instance.IsConnected
            ? "Arduino rods (" + SerialManager.Instance.ConnectedPort + ")"
            : "Arduino rods (not connected)";

    public override bool IsAvailable =>
        SerialManager.Instance != null && SerialManager.Instance.IsConnected;

    public override bool TryGetRod(int rodId, out RodState state)
    {
        foreach (RodRuntime rod in rods)
        {
            if (rod.map.rodId == rodId)
            {
                state = rod.state;
                return true;
            }
        }
        state = RodState.Neutral;
        return false;
    }

    // Runs every frame (not only when active) so calibration keeps tracking
    // even while you're playing with the mouse.
    void Update()
    {
        SerialManager serial = SerialManager.Instance;
        if (serial == null) return;

        if (serial.profile != loadedProfile) LoadProfile(serial.profile);

        if (!serial.IsConnected) return;
        if (serial.LinesReceived == 0) return; // connected but no data yet

        // New connection → re-zero rotation.
        if (serial.ConnectionCount != connectionId)
        {
            connectionId = serial.ConnectionCount;
            foreach (RodRuntime rod in rods)
            {
                rod.rotationOffsetSet = false;
                rod.windowStarted = false; // the slide count restarts with the controller
            }
        }

        foreach (RodRuntime rod in rods) UpdateRod(serial, rod);
    }

    void LoadProfile(RodHardwareProfile profile)
    {
        loadedProfile = profile;
        rods.Clear();
        if (profile == null) return;

        foreach (RodHardwareProfile.RodMapping map in profile.rods)
        {
            rods.Add(new RodRuntime
            {
                map = map,
                slideMin = map.slideMin,
                slideMax = map.slideMax,
            });
        }
    }

    /// <summary>
    /// A slide value that counts from wherever the controller powered up, with
    /// one end sensor that fires at BOTH ends. The sensor cannot tell which
    /// end; the slide value can: low in the window = the low end. The window
    /// is `travel` wide: centred on the first reading, moved along when the
    /// value passes an edge, and snapped to an end each time the sensor fires.
    /// This removes the power-up offset and any drift of the count.
    /// </summary>
    void TrackTravelWindow(SerialManager serial, RodRuntime rod, float raw)
    {
        RodHardwareProfile.RodMapping m = rod.map;
        float travel = m.travel;

        if (!rod.windowStarted)
        {
            rod.slideMin = raw - travel / 2f;
            rod.slideMax = raw + travel / 2f;
            rod.windowStarted = true;
        }

        if (raw < rod.slideMin) { rod.slideMin = raw; rod.slideMax = raw + travel; }
        else if (raw > rod.slideMax) { rod.slideMax = raw; rod.slideMin = raw - travel; }

        bool end = m.endSensorIndex >= 0 && serial.GetValue(m.endSensorIndex) == 1f;
        if (end && !rod.prevEnd)
        {
            bool low = raw < (rod.slideMin + rod.slideMax) / 2f;
            if (low) { rod.slideMin = raw; rod.slideMax = raw + travel; }
            else { rod.slideMax = raw; rod.slideMin = raw - travel; }
            Debug.Log($"Rod {m.rodId} | end sensor at the {(low ? "low" : "high")} end → window {rod.slideMin:0} to {rod.slideMax:0}");
        }
        rod.prevEnd = end;
    }

    void UpdateRod(SerialManager serial, RodRuntime rod)
    {
        RodHardwareProfile.RodMapping m = rod.map;

        // ---------------- ROTATION ----------------
        float rawRotation = serial.GetValue(m.rotationIndex) * m.rotationScale;

        if (!rod.rotationOffsetSet)
        {
            rod.rotationOffset = zeroRotationOnConnect ? rawRotation : 0f;
            rod.rotationOffsetSet = true;
        }

        rod.state.angle = Mathf.DeltaAngle(0f, rawRotation - rod.rotationOffset);

        // ---------------- SLIDE + LIMIT CALIBRATION ----------------
        // Not homed yet: the slide reading is not trusted, so stay centred.
        if (m.homedIndex >= 0 && serial.GetValue(m.homedIndex) != 1f)
        {
            rod.state.slide = 0f;
            rod.state.button = m.buttonIndex >= 0 && serial.GetValue(m.buttonIndex) == 1f;
            return;
        }

        float rawSlide = serial.GetValue(m.slideIndex);

        if (m.travel > 0f) TrackTravelWindow(serial, rod, rawSlide);

        bool limitA = m.limitAIndex >= 0 && serial.GetValue(m.limitAIndex) == 1f;
        bool limitB = m.limitBIndex >= 0 && serial.GetValue(m.limitBIndex) == 1f;

        if (limitA && !rod.prevLimitA)
        {
            if (m.invertLimitMapping) rod.slideMax = rawSlide; else rod.slideMin = rawSlide;
            Debug.Log($"Rod {m.rodId} | calibrated limit A → raw {rawSlide}");
        }

        if (limitB && !rod.prevLimitB)
        {
            if (m.invertLimitMapping) rod.slideMin = rawSlide; else rod.slideMax = rawSlide;
            Debug.Log($"Rod {m.rodId} | calibrated limit B → raw {rawSlide}");
        }

        rod.prevLimitA = limitA;
        rod.prevLimitB = limitB;

        float t = Mathf.InverseLerp(rod.slideMin, rod.slideMax, rawSlide);
        if (m.invertSlide) t = 1f - t;
        rod.state.slide = Mathf.Lerp(-1f, 1f, t);

        // ---------------- BUTTON ----------------
        rod.state.button = m.buttonIndex >= 0 && serial.GetValue(m.buttonIndex) == 1f;
    }
}
