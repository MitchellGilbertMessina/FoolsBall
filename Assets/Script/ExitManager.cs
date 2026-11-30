using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Quits the game when Escape is pressed twice within doublePressTime.</summary>
public class ExitManager : MonoBehaviour
{
    public float doublePressTime = 0.5f;
    private float lastEscTime = -10f;

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

        if (Time.time - lastEscTime < doublePressTime)
        {
            Debug.Log("Exiting game...");
            Application.Quit();
        }
        else
        {
            lastEscTime = Time.time;
            Debug.Log("Press ESC again to quit");
        }
    }
}
