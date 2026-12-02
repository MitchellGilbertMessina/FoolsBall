using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The match texts for ONE side of the table: a big headline, a subline, a
/// body for explanations, a prompt line, and an optional countdown bar.
/// Players stand on opposite sides, so the scene has one panel per side, each
/// turned to face its reader, and every message speaks to that reader
/// ("YOU SCORE!", "Affects YOU"). MatchFlow drives every panel; this only
/// shows. Every field may be empty.
/// </summary>
public class MatchHud : MonoBehaviour
{
    [Tooltip("The team that reads this panel (it is turned to face them).")]
    public FoosTeam reader = FoosTeam.Blue;

    [Tooltip("Big text: GOAL!, the augment's name, YOU WIN!")]
    public TMP_Text headline;
    [Tooltip("Under the headline: the score, or who the augment affects.")]
    public TMP_Text subline;
    [Tooltip("The augment's explanation.")]
    public TMP_Text body;
    [Tooltip("Bottom line: press your button, Serve!, Restarting...")]
    public TMP_Text prompt;
    [Tooltip("Optional: a UI Image (Image Type: Filled) that shows the time left in the augment explanation.")]
    public Image countdown;

    public Color redColor = new Color(1f, 0.42f, 0.42f);
    public Color blueColor = new Color(0.42f, 0.72f, 1f);
    public Color neutralColor = Color.white;
    public Color promptColor = new Color(1f, 0.82f, 0.4f);

    FoosTeam Opponent => reader.Opponent();

    void Awake()
    {
        ClearCentre();
        ClearPrompt();
    }

    public Color TeamColor(FoosTeam team) => team == FoosTeam.Red ? redColor : blueColor;

    static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

    static string Upper(FoosTeam team) => team.ToString().ToUpper();

    string Coloured(string text, FoosTeam team) => $"<color={Hex(TeamColor(team))}>{text}</color>";

    static void Set(TMP_Text text, string value, Color color)
    {
        if (text == null) return;
        text.text = value ?? "";
        text.color = color;
        text.gameObject.SetActive(!string.IsNullOrEmpty(value));
    }

    // "You 3  :  2 Red", from the reader's side.
    string Score(int red, int blue)
    {
        int mine = reader == FoosTeam.Red ? red : blue;
        int theirs = reader == FoosTeam.Red ? blue : red;
        return $"{Coloured($"You {mine}", reader)}  :  {Coloured($"{theirs} {Opponent}", Opponent)}";
    }

    // ---------------- CENTRE ----------------

    public void ShowGoal(FoosTeam team, int red, int blue)
    {
        Set(headline, team == reader ? "YOU SCORE!" : $"{Upper(team)} SCORES", TeamColor(team));
        Set(subline, Score(red, blue), neutralColor);
        Set(body, "", neutralColor);
    }

    public void ShowAugment(Activation a, bool again)
    {
        if (a == null || a.Definition == null) return;
        AugmentDefinition def = a.Definition;

        Set(headline, again ? def.Name + " (again)" : def.Name, neutralColor);

        string who;
        Color whoColor = neutralColor;
        if (def.scope == AugmentScope.Table) who = "Affects everyone";
        else if (a.Targets == TeamMask.Both) who = "Affects YOU and " + Opponent.ToString().ToUpper();
        else if (a.Targets.Includes(reader)) { who = "Affects YOU"; whoColor = TeamColor(reader); }
        else { who = $"Affects {Upper(Opponent)}"; whoColor = TeamColor(Opponent); }

        Set(subline, who, whoColor);
        Set(body, def.description, neutralColor);
    }

    public void ShowWin(FoosTeam winner, int red, int blue)
    {
        Set(headline, winner == reader ? "YOU WIN!" : $"{Upper(winner)} WINS", TeamColor(winner));
        Set(subline, Score(red, blue), neutralColor);
        Set(body, "", neutralColor);
    }

    public void ClearCentre()
    {
        Set(headline, "", neutralColor);
        Set(subline, "", neutralColor);
        Set(body, "", neutralColor);
        SetCountdown(-1f);
    }

    /// <summary>The fraction (1 → 0) of time left; below 0 hides the bar.</summary>
    public void SetCountdown(float fraction)
    {
        if (countdown == null) return;
        bool show = fraction >= 0f;
        if (countdown.gameObject.activeSelf != show) countdown.gameObject.SetActive(show);
        if (show) countdown.fillAmount = Mathf.Clamp01(fraction);
    }

    // ---------------- PROMPT ----------------

    public void ShowWaiting(bool redReady, bool blueReady, bool afterMatch)
    {
        bool meReady = reader == FoosTeam.Red ? redReady : blueReady;
        bool themReady = reader == FoosTeam.Red ? blueReady : redReady;
        string action = afterMatch ? "play again" : "start";

        string line = meReady
            ? $"You're ready. Waiting for {Coloured(Upper(Opponent), Opponent)}..."
            : $"Press your button to {action}";
        if (!meReady && themReady)
            line += $"\n{Coloured(Upper(Opponent), Opponent)} is ready!";

        Set(prompt, line, promptColor);
    }

    public void ShowServe() => Set(prompt, "Serve!", promptColor);

    public void ShowSkipHint(bool redPressed, bool bluePressed)
    {
        bool mePressed = reader == FoosTeam.Red ? redPressed : bluePressed;
        Set(prompt, mePressed
            ? $"Waiting for {Coloured(Upper(Opponent), Opponent)}..."
            : "Press your button to continue", promptColor);
    }

    public void ShowRestart(float progress) =>
        Set(prompt, $"Restarting...  {Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f)}%", promptColor);

    public void ClearPrompt() => Set(prompt, "", promptColor);
}
