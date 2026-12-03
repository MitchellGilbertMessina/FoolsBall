using System;

/// <summary>
/// One rod's Arduino. It turns the board's lines into a RodState and keeps the
/// rod calibrated by itself, so a restarted or swapped board needs no setup.
/// The serial threads feed it and the game reads it (all under one lock).
/// It uses no Unity code, so it can be tested alone.
///
/// Slide: the board counts millimetres from wherever it started. The Hall
/// sensor reads 1 at both ends. Once the rod has moved away from a magnet, the
/// side it moved to is the inside, so that magnet's end is known. Until then the
/// limits move along with the rod. The distance between the ends is learned.
///
/// Angle: the figures hang down at the first reading, then turn with the rod. The
/// sensor is absolute, so they do not jump when a board restarts.
/// </summary>
public sealed class RodBoard
{
    /// <summary>Seconds without a line before the board counts as dropped.</summary>
    public const double SilentAfter = 2;

    const float DefaultTravel = 184f;                   // mm between the two ends, until it is learned
    const float MinTravel = 100f, MaxTravel = 260f;     // a learned travel outside this is a bad reading
    const float ClearOfMagnet = 25f;                    // mm; more than a rod can move between a magnet and its end

    public readonly string Name;
    public readonly int RodId;
    public volatile bool InvertSlide, InvertRotation;   // can change during play

    readonly object gate = new object();
    object owner;                   // the connection that feeds this board
    double lastLine = double.NegativeInfinity;
    uint lastMillis;
    bool sensorOk = true;
    float rawAngle;
    float? startAngle;              // the figures hang down at this angle
    RodState state;

    float low, travel = DefaultTravel, fraction = 0.5f;  // the slide: 0 = low end, 1 = high end
    float magnet;                                        // where the Hall sensor last read 1
    bool leavingMagnet, restartSlide;
    float? lowEnd, highEnd;

    public RodBoard(string name, int rodId)
    {
        Name = name;
        RodId = rodId;
    }

    /// <summary>The board has sent data since the game started.</summary>
    public bool Seen { get { lock (gate) return owner != null; } }

    /// <summary>Connected, and its angle sensor answers.</summary>
    public bool Healthy(double now) { lock (gate) return Live(now) && sensorOk; }

    /// <summary>The connection in words, for the Console and the overlay.</summary>
    public string Status(double now)
    {
        lock (gate)
            return owner == null ? "not found"
                : !Live(now) ? "disconnected"
                : !sensorOk ? "angle sensor does not answer"
                : "connected";
    }

    bool Live(double now) => now - lastLine < SilentAfter;

    /// <summary>The rod now. A dropped board's rod holds still, with its button released.</summary>
    public RodState State(double now)
    {
        lock (gate)
        {
            RodState s = state;
            if (InvertSlide) s.slide = -s.slide;
            if (InvertRotation) s.angle = -s.angle;
            if (!Live(now)) s.button = false;
            return s;
        }
    }

    /// <summary>Starts over: the rod is in the middle now, and the figures hang down.</summary>
    public void Recalibrate(double now)
    {
        lock (gate)
        {
            if (!Live(now)) return;
            startAngle = rawAngle;
            travel = DefaultTravel;
            fraction = 0.5f;
            state.angle = state.slide = 0f;
            restartSlide = true;
        }
    }

    /// <summary>One line from the board. False when another connection already feeds this rod.</summary>
    public bool Feed(object from, double now, float pos, bool hall, bool sensor, float angle, bool button, uint millis)
    {
        lock (gate)
        {
            if (owner != from && Live(now)) return false;
            owner = from;

            // The board ran on if its clock moved as far as ours. If not, it
            // restarted and counts from a new place: the rod carries on from
            // where it was.
            bool ranOn = Math.Abs(unchecked(millis - lastMillis) / 1000.0 - (now - lastLine)) < 1.5;
            if (!ranOn || restartSlide) StartSlide(pos);
            lastLine = now;
            lastMillis = millis;

            TrackSlide(pos, hall);
            fraction = Math.Max(0f, Math.Min(1f, (pos - low) / travel));
            state.slide = 2f * fraction - 1f;

            sensorOk = sensor;
            if (sensor)
            {
                rawAngle = angle;
                if (startAngle == null) startAngle = angle;
                state.angle = (float)Math.IEEERemainder(angle - startAngle.Value, 360.0);
            }
            state.button = button;
            return true;
        }
    }

    void StartSlide(float pos)
    {
        low = pos - fraction * travel;
        restartSlide = leavingMagnet = false;
        lowEnd = highEnd = null;
    }

    void TrackSlide(float pos, bool hall)
    {
        if (hall)
        {
            magnet = pos;
            leavingMagnet = true;
        }
        else if (leavingMagnet && Math.Abs(pos - magnet) > ClearOfMagnet)
        {
            leavingMagnet = false;
            bool isLow = pos > magnet;
            if (isLow) lowEnd = magnet; else highEnd = magnet;

            float learned = highEnd - lowEnd ?? 0f;
            if (learned >= MinTravel && learned <= MaxTravel) travel = learned;
            low = isLow ? magnet : magnet - travel;
        }

        // Past a limit: it moves along. A known end has some room behind it.
        float slack = lowEnd != null || highEnd != null ? ClearOfMagnet : 0f;
        if (pos < low - slack) low = pos + slack;
        else if (pos > low + travel + slack) low = pos - travel - slack;
    }
}
