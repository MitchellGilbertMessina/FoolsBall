using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Keeps every rod's Arduino connected, in any USB socket. Each serial port has
/// its own thread, so one bad cable never slows another rod.
///
///  - A new port is listened to for 5 seconds. With no board name it is closed
///    and tried again later.
///  - A board that goes silent is closed and opened again until it works.
///
/// The Console gets one line when a board connects and one when it drops.
/// The protocol is in Hardware/README.md.
/// </summary>
[DefaultExecutionOrder(-300)]
public class SerialManager : MonoBehaviour
{
    public static SerialManager Instance { get; private set; }

    const int BaudRate = 115200;
    const double IdentifyTime = 5;      // seconds a new port has to send a board name
    const double StuckTime = 6;         // a board's thread that is silent this long hangs in the driver

    [Tooltip("Which Arduino drives which rod.")]
    public RodHardwareProfile profile;

    class Port
    {
        public string path;
        public RodBoard board;          // the last board on this port
        public object session;          // the thread that owns the port now, null = closed
        public double lastLine, retryAt;
        public bool warned;
    }

    readonly Dictionary<string, RodBoard> boards = new Dictionary<string, RodBoard>();
    readonly Dictionary<RodBoard, string> reported = new Dictionary<RodBoard, string>(); // main thread
    readonly List<Port> ports = new List<Port>();   // scanner thread only
    readonly List<Thread> threads = new List<Thread>();
    volatile bool running = true;

    /// <summary>Seconds, also readable from the serial threads.</summary>
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public ICollection<RodBoard> Boards => boards.Values;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Remove only this component, not the rest of the object.
            Debug.LogError($"Two SerialManagers: '{Instance.name}' and '{name}'. The one on '{name}' is removed.");
            Destroy(this);
            return;
        }
        Instance = this;

        if (profile == null)
        {
            Debug.LogError("SerialManager: no Rod Boards asset is set, so no Arduino can connect.", this);
            return;
        }

        Application.runInBackground = true; // the table keeps working when another window takes focus

        foreach (RodHardwareProfile.Board b in profile.boards)
            boards[b.name] = new RodBoard(b.name, b.rodId);

        StartThread(Scan);
    }

    void Update()
    {
        if (profile == null) return;
        double now = Now;
        foreach (RodHardwareProfile.Board b in profile.boards)
        {
            if (!boards.TryGetValue(b.name, out RodBoard board)) continue;
            board.InvertSlide = b.invertSlide;
            board.InvertRotation = b.invertRotation;

            string status = board.Status(now);
            if (reported.TryGetValue(board, out string before) ? before == status : !board.Seen) continue;
            reported[board] = status;
            if (board.Healthy(now)) Debug.Log($"Rod {b.name}: {status}");
            else Debug.LogWarning($"Rod {b.name}: {status}");
        }
    }

    /// <summary>Every connected rod is in the middle now, and its figures hang down.</summary>
    public void Recalibrate()
    {
        foreach (RodBoard board in boards.Values) board.Recalibrate(Now);
        Debug.Log("Rods recalibrated.");
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        running = false;

        // Free the ports for the next Play. A thread that hangs in a driver is left behind.
        double until = Now + 1.5;
        lock (threads)
            foreach (Thread t in threads) t.Join(TimeSpan.FromSeconds(Math.Max(0, until - Now)));
    }

    // ---------------- SERIAL THREADS ----------------

    void StartThread(Action body)
    {
        var thread = new Thread(() => body()) { IsBackground = true };
        lock (threads)
        {
            threads.RemoveAll(t => !t.IsAlive);
            thread.Start();
            threads.Add(thread);
        }
    }

    // Finds new ports, and opens closed ones again.
    void Scan()
    {
        while (running)
        {
            try
            {
                foreach (string path in PortNames())
                {
                    Port port = ports.Find(p => p.path == path);
                    if (port == null) ports.Add(port = new Port { path = path });

                    lock (port)
                    {
                        bool stuck = port.session != null && port.board != null && Now - port.lastLine > StuckTime;
                        if (port.session == null ? Now < port.retryAt : !stuck) continue;

                        var session = new object();
                        port.session = session;
                        port.lastLine = Now;
                        StartThread(() => Listen(port, session));
                    }
                }
            }
            catch (Exception e) { Debug.LogException(e); }

            for (int i = 0; i < 10 && running; i++) Thread.Sleep(100);
        }
    }

    static string[] PortNames()
    {
        // A Mac lists over 100 ports that are not real, and Bluetooth speakers.
        if (Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor)
            return Array.FindAll(Directory.GetFiles("/dev", "cu.*"), p => p.IndexOf("usb", StringComparison.OrdinalIgnoreCase) >= 0);
        return SerialPort.GetPortNames();
    }

    static SerialPort Open(string path)
    {
        // Without DTR the board does not send.
        var serial = new SerialPort(path, BaudRate) { DtrEnable = true, RtsEnable = true, ReadTimeout = 250 };
        try { serial.Open(); }
        catch { serial.Dispose(); throw; }
        return serial;
    }

    // Reads one port until it fails or goes silent.
    void Listen(Port port, object session)
    {
        bool identified = false;
        string problem = "no board name in its data. Is the sketch from Hardware/firmware on it?";
        try
        {
            using (SerialPort serial = Open(port.path))
            {
                var buffer = new byte[512];
                var line = new System.Text.StringBuilder();
                double started = Now, accepted = started;
                bool warnedDouble = false;

                while (running && port.session == session)
                {
                    int count = 0;
                    try { count = serial.Read(buffer, 0, buffer.Length); }
                    catch (TimeoutException) { }
                    if (count <= 0) Thread.Sleep(10); // an unplugged port can return at once

                    for (int i = 0; i < count; i++)
                    {
                        if (buffer[i] != '\n')
                        {
                            if (line.Length < 100) line.Append((char)buffer[i]);
                            continue;
                        }
                        RodBoard board = Read(line.ToString(), session, out bool taken);
                        line.Clear();
                        if (board == null) continue;

                        identified = true;
                        port.board = board;
                        port.lastLine = Now;
                        if (!taken) accepted = Now;
                        else if (!warnedDouble && Now - accepted > 2 * RodBoard.SilentAfter)
                        {
                            warnedDouble = true;
                            Debug.LogWarning($"Two Arduinos are named {board.Name}. The one on {port.path} is ignored.");
                        }
                    }

                    if (Now - port.lastLine > (identified ? RodBoard.SilentAfter : IdentifyTime)) break;
                }
            }
        }
        catch (Exception e)
        {
            problem = $"it does not open ({e.Message.Trim()}). Does another program use it, for example the Arduino Serial Monitor?";
        }

        lock (port)
        {
            if (port.session != session) return; // a newer thread has the port
            port.session = null;
            port.retryAt = port.board != null ? 0 : Now + IdentifyTime;
            if (identified) port.warned = false;
            else if (!port.warned && running && port.board == null)
            {
                port.warned = true;
                Debug.LogWarning($"Serial port {port.path}: {problem}");
            }
        }
    }

    // name,pos,hall,sensor,angle,button,millis. Null when the line is not valid.
    RodBoard Read(string line, object session, out bool taken)
    {
        taken = false;
        string[] v = line.Trim().Split(',');
        if (v.Length != 7 || !boards.TryGetValue(v[0], out RodBoard board)) return null;
        if (!Int(v[1], out int pos) || !Int(v[2], out int hall) || !Int(v[3], out int sensor) ||
            !Int(v[4], out int angle) || !Int(v[5], out int button) ||
            !uint.TryParse(v[6], NumberStyles.None, CultureInfo.InvariantCulture, out uint millis)) return null;

        taken = !board.Feed(session, Now, pos, hall == 1, sensor == 1, angle / 10f, button == 1, millis);
        return board;
    }

    static bool Int(string s, out int value) =>
        int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
}
