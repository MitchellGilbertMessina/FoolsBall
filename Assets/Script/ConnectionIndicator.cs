using UnityEngine;
using TMPro;

/// <summary>Shows whether the Arduino is connected, in a UI text.</summary>
public class ConnectionIndicator : MonoBehaviour
{
    [Header("UI")]
    public TMP_Text statusText;

    void Start()
    {
        // Without a text there is nothing to show. Warn once and stop, so a
        // deleted UI object does not throw an exception every frame.
        if (statusText == null)
        {
            Debug.LogWarning($"{name}: ConnectionIndicator has no Status Text, so it is disabled. Set a TextMeshPro text in the Inspector.", this);
            enabled = false;
        }
    }

    void Update()
    {
        if (SerialManager.Instance == null || statusText == null) return;

        if (SerialManager.Instance.IsConnected)
        {
            statusText.text = "Connected: " + SerialManager.Instance.ConnectedPort;
            statusText.color = Color.green;
        }
        else
        {
            statusText.text = "Scanning for Arduino...";
            statusText.color = Color.yellow;
        }
    }
}
