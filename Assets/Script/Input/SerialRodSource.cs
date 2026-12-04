using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Arduino rods as an input source. SerialManager connects the boards and
/// RodBoard reads them; this script hands the rods to RodInputHub, shows a symbol
/// at a rod with a connection problem, and recalibrates on F2.
///
/// A rod whose board drops holds still. The mouse does not take it over.
/// </summary>
[DefaultExecutionOrder(-200)]
public class SerialRodSource : RodInputSource
{
    [Header("Connection problem symbol")]
    public Texture2D problemSymbol;
    [Tooltip("Height of the symbol, as a part of the screen height.")]
    public float symbolSize = 0.07f;

    public override string DisplayName => "Arduino rods";

    public override bool IsAvailable
    {
        get
        {
            if (SerialManager.Instance == null) return false;
            foreach (RodBoard board in SerialManager.Instance.Boards)
                if (board.Seen) return true;
            return false;
        }
    }

    public override bool TryGetRod(int rodId, out RodState state)
    {
        if (SerialManager.Instance != null)
        {
            foreach (RodBoard board in SerialManager.Instance.Boards)
            {
                if (board.RodId != rodId || !board.Seen) continue;
                state = board.State(SerialManager.Now);
                return true;
            }
        }
        state = RodState.Neutral;
        return false;
    }

    /// <summary>One line per board, for the overlay.</summary>
    public string StatusText
    {
        get
        {
            if (!IsAvailable) return "";
            var sb = new StringBuilder();
            foreach (RodBoard board in SerialManager.Instance.Boards)
            {
                RodState s = board.State(SerialManager.Now);
                sb.Append($"\n   {board.Name}: {board.Status(SerialManager.Now)}");
                if (board.Seen) sb.Append($"   slide {s.slide:0.00}   angle {s.angle:0}{(s.button ? "   BUTTON" : "")}");
            }
            return sb.Append("\n   <color=#aaaaaa>F2: recalibrate (put every rod in the middle first)</color>").ToString();
        }
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f2Key.wasPressedThisFrame && SerialManager.Instance != null)
            SerialManager.Instance.Recalibrate();
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || problemSymbol == null || !IsAvailable) return;

        Camera cam = Camera.main;
        FoosballGameManager match = FoosballGameManager.Instance;
        if (cam == null || match == null) return;

        foreach (RodBoard board in SerialManager.Instance.Boards)
        {
            // In the editor, a board that was never plugged in is normal.
            if (board.Connected(SerialManager.Now) || (!board.Seen && Application.isEditor)) continue;

            foreach (FoosballController rod in RodInputHub.Rods)
            {
                if (rod.rodId != board.RodId) continue;

                // At the player's end of the rod.
                Transform side = rod.team == FoosTeam.Red ? match.redSpawn : match.blueSpawn;
                Vector3 at = rod.transform.position;
                if (side != null) at.x = side.position.x;
                Vector3 screen = cam.WorldToScreenPoint(at);

                float size = Screen.height * symbolSize;
                GUI.color = new Color(1f, 1f, 1f, 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f));
                GUI.DrawTexture(new Rect(screen.x - size / 2f, Screen.height - screen.y - size / 2f, size, size), problemSymbol);
            }
        }
        GUI.color = Color.white;
    }
}
