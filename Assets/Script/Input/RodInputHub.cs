using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Single point gameplay asks for rod input. Picks which source is active
/// (Arduino rods or mouse/keyboard), keeps the list of rods in the scene,
/// and turns per-rod buttons into per-team "pressed this frame" events.
///
/// It lives on the Systems prefab in the scene, next to SerialRodSource and
/// MouseRodSource. If the scene has no hub, a default one is created and a
/// warning is logged, so input still works.
/// </summary>
[DefaultExecutionOrder(-100)]
public class RodInputHub : MonoBehaviour
{
    public enum Mode { Auto, Serial, MouseKeyboard }

    public static RodInputHub Instance { get; private set; }

    [Tooltip("Auto = Arduino rods when connected, otherwise mouse/keyboard. F1 cycles modes in play.")]
    public Mode mode = Mode.Auto;

    public SerialRodSource serialSource;
    public MouseRodSource mouseSource;

    [Tooltip("When Arduinos are connected, the mouse/keyboard still drives every rod whose Arduino was never connected (for example one physical goalie, three mouse rods).")]
    public bool mouseFillsUnmappedRods = true;

    [Header("HUD")]
    [Tooltip("On-screen input info. H toggles it in play. Release builds start with it hidden.")]
    public bool showHud = true;

    // ---------------- ROD REGISTRY ----------------
    static readonly List<FoosballController> rods = new List<FoosballController>();
    public static IReadOnlyList<FoosballController> Rods => rods;

    public static void Register(FoosballController rod)
    {
        if (rods.Contains(rod)) return;

        foreach (var other in rods)
            if (other.rodId == rod.rodId)
                Debug.LogWarning($"Rods '{other.name}' and '{rod.name}' share rodId {rod.rodId}; they will move together.");

        rods.Add(rod);
        rods.Sort((a, b) => a.rodId.CompareTo(b.rodId));
    }

    public static void Unregister(FoosballController rod) => rods.Remove(rod);

    // ---------------- STATE ----------------
    RodInputSource active;
    RodInputSource fallback; // drives the rods the active source does not map
    readonly bool[] teamButton = new bool[2];
    readonly bool[] teamButtonPrev = new bool[2];
    GUIStyle hudStyle;
    AugmentManager augments; // for the augment list in the overlay
    TableLayout layout;      // for the layout in the overlay

    public RodInputSource ActiveSource => active;

    // ---------------- BOOTSTRAP ----------------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        rods.Clear();
        slideModifiers.Clear();
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnsureExists()
    {
        if (FindAnyObjectByType<RodInputHub>() != null) return;
        Debug.LogWarning("RodInputHub: the scene has no hub, so a default one was created. Add the Systems prefab to the scene.");
        new GameObject("RodInput (auto)").AddComponent<RodInputHub>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Remove only this component. Destroy(gameObject) would also
            // remove every other component on the object.
            Debug.LogError($"Two RodInputHubs: '{Instance.name}' and '{name}'. The one on '{name}' is removed.");
            Destroy(this);
            return;
        }
        Instance = this;

        // isDebugBuild is true in the editor and in development builds.
        if (!Debug.isDebugBuild) showHud = false;

        // (TryGetComponent rather than ??: Unity's fake-null objects don't work with ??)
        if (serialSource == null && !TryGetComponent(out serialSource))
            serialSource = gameObject.AddComponent<SerialRodSource>();
        if (mouseSource == null && !TryGetComponent(out mouseSource))
            mouseSource = gameObject.AddComponent<MouseRodSource>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------------- UPDATE ----------------
    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f1Key.wasPressedThisFrame) mode = (Mode)(((int)mode + 1) % 3);
            if (kb.hKey.wasPressedThisFrame) showHud = !showHud;
        }

        RodInputSource next = ResolveSource();
        if (next != active)
        {
            if (active != null) active.SetActive(false);
            active = next;
            if (active != null) active.SetActive(true);
        }

        // The mouse fills in the rods the Arduino does not map, and keeps
        // updating for them (a source only updates while it is active).
        RodInputSource nextFallback = mouseFillsUnmappedRods && active != mouseSource ? mouseSource : null;
        if (nextFallback != fallback)
        {
            if (fallback != null && fallback != active) fallback.SetActive(false);
            fallback = nextFallback;
            if (fallback != null) fallback.SetActive(true);
        }

        // Team buttons: any rod on a team pressing its button counts for that team.
        for (int t = 0; t < teamButton.Length; t++)
        {
            teamButtonPrev[t] = teamButton[t];
            teamButton[t] = false;
        }

        foreach (var rod in rods)
        {
            if (TryGetEffective(rod.rodId, out RodState s) && s.button)
                teamButton[(int)rod.team] = true;
        }

        // Keyboard: Q and P are the red and blue buttons, so two players can be
        // simulated at one keyboard, also next to a controller with no button.
        if (kb != null)
        {
            if (kb.qKey.isPressed) teamButton[(int)FoosTeam.Red] = true;
            if (kb.pKey.isPressed) teamButton[(int)FoosTeam.Blue] = true;
        }
    }

    RodInputSource ResolveSource()
    {
        switch (mode)
        {
            case Mode.Serial: return serialSource;
            case Mode.MouseKeyboard: return mouseSource;
            default:
                if (serialSource != null && serialSource.IsAvailable) return serialSource;
                return mouseSource;
        }
    }

    // ---------------- PUBLIC API ----------------

    // Changes to the input of whole teams, added by augments (Reverse
    // Controls): owner -> (teams, slide scale, angle scale).
    static readonly Dictionary<object, (TeamMask teams, float slide, float angle)> slideModifiers =
        new Dictionary<object, (TeamMask, float, float)>();

    /// <summary>Multiplies the slide (and angle) input of these teams' rods; -1 mirrors it.</summary>
    public static void SetInputModifier(object owner, TeamMask teams, float slideScale, float angleScale = 1f) =>
        slideModifiers[owner] = (teams, slideScale, angleScale);

    public static void RemoveInputModifier(object owner) => slideModifiers.Remove(owner);

    static RodState ApplyModifiers(int rodId, RodState s)
    {
        if (slideModifiers.Count == 0) return s;
        FoosballController rod = null;
        foreach (FoosballController r in rods) if (r != null && r.rodId == rodId) { rod = r; break; }
        if (rod == null) return s;

        foreach (var m in slideModifiers.Values)
        {
            if (!m.teams.Includes(rod.team)) continue;
            s.slide *= m.slide;
            s.angle *= m.angle;
        }
        return s;
    }

    public static RodState GetRod(int rodId)
    {
        var hub = Instance;
        if (hub != null && hub.TryGetEffective(rodId, out RodState s)) return ApplyModifiers(rodId, s);
        return RodState.Neutral;
    }

    /// <summary>True when a source other than `source` (for example the Arduino) drives this rod.</summary>
    public static bool IsDrivenByOtherSource(int rodId, RodInputSource source)
    {
        var hub = Instance;
        return hub != null && hub.active != null && hub.active != source && hub.active.TryGetRod(rodId, out _);
    }

    // The active source if it maps this rod, else the fallback (mouse).
    bool TryGetEffective(int rodId, out RodState state)
    {
        if (active != null && active.TryGetRod(rodId, out state)) return true;
        if (fallback != null && fallback.TryGetRod(rodId, out state)) return true;
        state = RodState.Neutral;
        return false;
    }

    /// <summary>True on the frame any rod of this team first presses its button.</summary>
    public static bool GetButtonDown(FoosTeam team)
    {
        var hub = Instance;
        if (hub == null) return false;
        int t = (int)team;
        return hub.teamButton[t] && !hub.teamButtonPrev[t];
    }

    /// <summary>True while any rod of this team holds its button (or Q/P in mouse mode).</summary>
    public static bool GetButton(FoosTeam team)
    {
        var hub = Instance;
        return hub != null && hub.teamButton[(int)team];
    }

    // ---------------- HUD ----------------
    void OnGUI()
    {
        if (!showHud) return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 13,
                richText = true,
                padding = new RectOffset(10, 10, 8, 8)
            };
        }

        var sb = new StringBuilder();
        string activeName = active != null ? active.DisplayName : "none";
        sb.Append($"<b>Input:</b> {activeName}   <color=#aaaaaa>[{mode} · F1]</color>");

        if (layout == null) layout = FindAnyObjectByType<TableLayout>();
        if (layout != null) sb.Append($"\n<b>Layout:</b> {(layout.adapted ? "adapted" : "classic")}   <color=#aaaaaa>[F3]</color>");
        if (serialSource != null) sb.Append(serialSource.StatusText);

        if (mouseSource != null && (active == mouseSource || fallback == mouseSource))
        {
            int selected = mouseSource.SelectedRodId;
            sb.Append("\n");
            foreach (var rod in mouseSource.ScreenOrder)
            {
                bool isSel = rod.rodId == selected;
                string col = rod.team == FoosTeam.Red ? "#ff6b6b" : "#6bb7ff";
                sb.Append(isSel ? "\n<b>> " : "\n   ");
                sb.Append($"<color={col}>{rod.name}  ({rod.team} {rod.row}, id {rod.rodId})</color>");
                if (isSel) sb.Append("</b>");
            }
            sb.Append("\n\n<color=#aaaaaa>mouse up/down: slide · scroll: spin (up = kick)\nclick or Left/Right: change rod\nSpace: ball · Q / P: red / blue button · Enter: test augment · Backspace: end augments\nTab: free cursor · F1: input mode · H: hide</color>");
            if (!mouseSource.CursorCaptured)
                sb.Append("\n<color=#ffd166>Click the game view to grab the rod</color>");
        }

        // The augments in play (debug).
        if (augments == null) augments = FindAnyObjectByType<AugmentManager>();
        if (augments != null) sb.Append("\n\n").Append(augments.DebugSummary());

        var content = new GUIContent(sb.ToString());
        Vector2 size = hudStyle.CalcSize(content);
        GUI.Box(new Rect(10, 10, size.x, size.y), content, hudStyle);
    }
}
