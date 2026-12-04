using System;

/// <summary>
/// One rod's Arduino. It turns the board's lines into a RodState and keeps the
/// rod calibrated by itself, so a restarted or swapped board needs no setup.
/// The serial threads feed it and the game reads it (all under one lock).
/// It uses no Unity code, so it can be tested alone.
///
/// Slide: the board counts millimetres from wherever it started, and its Hall
/// sensor reads 1 at both ends. Near an end, the rod is set to that end at once.
/// When the place is not known yet (after a start in the middle), the side the rod
/// moves to after a magnet tells which end it was. The distance between the ends
/// is learned.
///
/// Angle: only the turning counts. The figures hang down at first, then turn with
/// the rod.
///
/// A board that restarts counts from zero again. It also makes a new connection,
/// so after every new connection the rod carries on from where it was.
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
    bool lastHomed;
    float rawAngle, downAngle;      // the board's angle now, and when the figures hang down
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

    public bool Connected(double now) { lock (gate) return Live(now); }

    /// <summary>The connection in words, for the Console and the overlay.</summary>
    public string Status(double now)
    {
        lock (gate)
            return owner == null ? "not found" : Live(now) ? "connected" : "disconnected";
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
            downAngle = rawAngle;
            travel = DefaultTravel;
            fraction = 0.5f;
            state.angle = state.slide = 0f;
            restartSlide = true;
        }
    }

    /// <summary>One line from the board. False when another connection already feeds this rod.</summary>
    public bool Feed(object from, double now, float pos, bool hall, bool homed, float angle, bool button)
    {
        lock (gate)
        {
            if (owner != from && Live(now)) return false;

            // A new connection, or the board moved its zero because it found both
            // magnets (homed): the rod carries on from where it was.
            bool connected = owner != from;
            if (connected || homed != lastHomed || restartSlide) StartSlide(pos);
            owner = from;
            lastHomed = homed;
            lastLine = now;

            TrackSlide(pos, hall);
            fraction = Math.Max(0f, Math.Min(1f, (pos - low) / travel));
            state.slide = 2f * fraction - 1f;

            if (connected) downAngle = angle - state.angle;
            rawAngle = angle;
            state.angle = (float)Math.IEEERemainder(angle - downAngle, 360.0);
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
            float at = (pos - low) / travel;
            if (at > 0.25f && at < 0.75f && lowEnd != null && highEnd != null) return; // no magnet there: a false signal

            if (!leavingMagnet)
            {
                if (at <= 0.25f) low = pos;
                else if (at >= 0.75f) low = pos - travel;
            }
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
