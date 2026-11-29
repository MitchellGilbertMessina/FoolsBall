using TMPro;
using UnityEngine;

/// <summary>
/// Shows the score. It listens to FoosballGameManager and never changes the score.
/// </summary>
public class ScoreDisplay : MonoBehaviour
{
    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;

    public TMP_Text redText;
    public TMP_Text blueText;

    [Tooltip("{0} is the score.")]
    public string redFormat = "{0} :Red";
    [Tooltip("{0} is the score.")]
    public string blueFormat = "Blue: {0}";

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match == null)
        {
            Debug.LogWarning("ScoreDisplay: no FoosballGameManager in the scene.");
            return;
        }

        match.ScoreChanged += Show;
        Show(FoosTeam.Red, match.Score(FoosTeam.Red));
        Show(FoosTeam.Blue, match.Score(FoosTeam.Blue));
    }

    void OnDisable()
    {
        if (match != null) match.ScoreChanged -= Show;
    }

    void Show(FoosTeam team, int score)
    {
        TMP_Text text = team == FoosTeam.Red ? redText : blueText;
        string format = team == FoosTeam.Red ? redFormat : blueFormat;
        if (text != null) text.text = string.Format(format, score);
    }
}
