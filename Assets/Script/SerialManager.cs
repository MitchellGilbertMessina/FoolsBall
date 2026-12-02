using UnityEngine;
using System.Collections.Generic;
using System.IO.Ports;
using System.Globalization;
using System.Threading;

public class SerialManager : MonoBehaviour
{
    public static SerialManager Instance { get; private set; }

    [Header("Connection Settings")]
    public int baudRate = 115200;

    [Tooltip("What the firmware sends. A port is accepted only when its lines have at least the values this profile reads. See Hardware/README.md.")]
    public RodHardwareProfile profile;

    [Header("Debug")]
    [Tooltip("Log every line received from the Arduino (very noisy)")]
    public bool logRawLines = false;
    [Tooltip("Log at most one raw line per this many seconds (0 = every line, which floods the Console).")]
    public float logInterval = 0.25f;

    // The serial thread cannot read Unity's clock, so it keeps its own.
    readonly System.Diagnostics.Stopwatch logClock = System.Diagnostics.Stopwatch.StartNew();
    double lastLogSeconds = -1.0;

    private SerialPort serial;
    private Thread serialThread;
    private volatile bool keepReading = true;

    private readonly object dataLock = new object();
    // The most values a line may have. The profile's highest index must fit.
    private const int ValueCapacity = 64;
    private float[] parsedValues = new float[ValueCapacity];

    // Copied from the profile in Awake. The serial thread must not touch
    // Unity objects, so it reads this number, not the asset.
    private volatile int requiredValues = 1;

    // Ports already warned about (serial thread only), so a rescan every
    // second does not repeat the same warning.
    private readonly HashSet<string> warnedPorts = new HashSet<string>();

    // Commands that must run on Unity's main thread (Destroy etc. can't run on the serial thread)
    private volatile bool resetRequested = false;

    private long linesReceived;
    private long connectionCount;

    // ---------------- STATE ----------------
    public bool IsConnected { get; private set; }
    public string ConnectedPort { get; private set; }

    /// <summary>Data lines parsed since the current connection was made.</summary>
    public long LinesReceived => Interlocked.Read(ref linesReceived);

    /// <summary>Increments every time a (re)connection is made.</summary>
    public long ConnectionCount => Interlocked.Read(ref connectionCount);

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Remove only this component. Destroy(gameObject) would also
            // remove every other component on the object.
            Debug.LogError($"Two SerialManagers: '{Instance.name}' and '{name}'. The one on '{name}' is removed.");
            Destroy(this);
            return;
        }

        Instance = this;
        // No DontDestroyOnLoad: the game has one scene. If a second scene is
        // added, make the whole Systems object persistent, not this component.

        if (profile == null)
        {
            Debug.LogWarning("SerialManager: no Rod Hardware Profile is set. A port that sends numbers is accepted, but no rod reads the values.");
        }
        else
        {
            requiredValues = Mathf.Max(1, profile.RequiredValueCount);
            if (requiredValues > ValueCapacity)
                Debug.LogError($"SerialManager: profile '{profile.name}' reads {requiredValues} values. The maximum is {ValueCapacity}.");
        }

        serialThread = new Thread(SerialLoop);
        serialThread.IsBackground = true;
        serialThread.Start();
    }

    // ---------------- PUBLIC API ----------------

    public float GetValue(int index)
    {
        lock (dataLock)
        {
            if (index < 0 || index >= parsedValues.Length)
                return 0f;

            return parsedValues[index];
        }
    }

    // ---------------- SCANNING ----------------

    string ScanForArduino()
    {
        string[] ports = SerialPort.GetPortNames();

        foreach (string port in ports)
        {
            if (TryHandshake(port))
                return port;
        }

        return null;
    }

    bool TryHandshake(string port)
    {
        SerialPort probe = null;

        try
        {
            probe = new SerialPort(port, baudRate)
            {
                DtrEnable = true,
                RtsEnable = true,
                ReadTimeout = 1000
            };

            probe.Open();

            // Discard partial/startup lines
            try { probe.ReadLine(); } catch (System.TimeoutException) { return false; }

            // Validate a real data line
            string line = probe.ReadLine().Trim();
            int count = CountNumericValues(line);

            if (count >= requiredValues && count <= ValueCapacity)
            {
                // This is our Arduino — adopt the connection
                probe.ReadTimeout = 50;
                serial = probe;
                return true;
            }

            // The port sends numbers, but not the number the profile reads:
            // most likely firmware and profile do not match.
            if (count > 0 && warnedPorts.Add(port))
                Debug.LogWarning($"Serial: {port} sends {count} values per line, but the hardware profile needs {requiredValues} (max {ValueCapacity}). Check the profile against the firmware.");
        }
        catch (System.Exception) { }

        // Not the right port — clean up
        try
        {
            if (probe != null && probe.IsOpen)
                probe.Close();

            probe?.Dispose();
        }
        catch { }

        return false;
    }

    /// <summary>The number of comma-separated values, or -1 when the line is not all numbers.</summary>
    static int CountNumericValues(string line)
    {
        if (string.IsNullOrEmpty(line)) return -1;

        string[] parts = line.Split(',');
        foreach (string part in parts)
        {
            if (!float.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                return -1;
        }

        return parts.Length;
    }

    // ---------------- THREAD ----------------

    void SerialLoop()
    {
        while (keepReading)
        {
            if (serial == null || !serial.IsOpen)
            {
                IsConnected = false;
                ConnectedPort = null;

                string found = ScanForArduino();

                if (found != null)
                {
                    Interlocked.Exchange(ref linesReceived, 0);
                    Interlocked.Increment(ref connectionCount);
                    ConnectedPort = found;
                    IsConnected = true;
                    Debug.Log("Arduino found on: " + found);
                }
                else
                {
                    // Wait before rescanning to avoid busy-loop
                    Thread.Sleep(1000);
                    continue;
                }
            }

            // ---------------- READ LOOP ----------------
            try
            {
                string line = serial.ReadLine();
                ParseLine(line);
            }
            catch (System.TimeoutException) { }
            catch (System.Exception)
            {
                // Connection lost — close and let the outer loop rescan
                ClosePort();
            }
        }
    }

    // ---------------- PARSING ----------------

    void ParseLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        if (logRawLines)
        {
            double now = logClock.Elapsed.TotalSeconds;
            if (logInterval <= 0f || now - lastLogSeconds >= logInterval)
            {
                lastLogSeconds = now;
                Debug.Log("RX: " + line);
            }
        }

        line = line.Trim();

        // ---------------- COMMANDS ----------------
        if (line == "GAME_RESET")
        {
            // Handled in Update: ResetMatch() destroys objects, which Unity only
            // allows on the main thread. Calling it from here threw, and the
            // catch in SerialLoop then closed the port.
            resetRequested = true;
            return;
        }

        if (line == "ARDUINO_RESET")
        {
            Debug.Log("Arduino reboot detected");
            return;
        }

        // ---------------- DATA ----------------
        string[] parts = line.Split(',');

        lock (dataLock)
        {
            for (int i = 0; i < parsedValues.Length && i < parts.Length; i++)
            {
                if (float.TryParse(parts[i],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out float val))
                {
                    parsedValues[i] = val;
                }
            }
        }

        Interlocked.Increment(ref linesReceived);
    }

    // ---------------- UPDATE ----------------

    void Update()
    {
        if (resetRequested)
        {
            resetRequested = false;
            // Explicit null check: ?. does not see Unity's destroyed-object null.
            FoosballGameManager match = FoosballGameManager.Instance;
            if (match != null) match.ResetMatch();
        }
    }

    // ---------------- CLEANUP ----------------

    void ClosePort()
    {
        try
        {
            if (serial != null)
            {
                serial.DtrEnable = false;
                serial.RtsEnable = false;

                if (serial.IsOpen)
                    serial.Close();

                serial.Dispose();
            }
        }
        catch { }

        serial = null;
        IsConnected = false;
        ConnectedPort = null;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        keepReading = false;

        if (serialThread != null && serialThread.IsAlive)
            serialThread.Join(2000);

        ClosePort();
    }
}