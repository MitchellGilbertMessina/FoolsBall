using System.Collections;
using UnityEngine;

/// <summary>
/// Runs a match: waiting for both players, play, the sequence after each
/// goal, the win, and the restart.
///
///  - Waiting (at launch and after a win): serving is off. Both players press
///    their serve button within startWindow seconds of each other to start a
///    match at 0 : 0.
///  - Playing: serving is on. "Serve!" shows until the first serve.
///  - Goal sequence: serving is off. GOAL! and the score; then, at winScore,
///    the win (back to Waiting); otherwise the augment starts and is explained
///    (name, who it affects, description) with a countdown. After
///    skipAfterSeconds, both players pressing their button skips the rest.
///  - Restart: in a match, both players hold their buttons for restartHold
///    seconds; the match restarts at 0 : 0 at once.
///
/// While it runs, goals no longer start augments by themselves
/// (AugmentManager.AutoStartOnGoal is false); this component starts them at
/// the reveal step, so their effect plays while the text is on screen.
/// Without a MatchFlow, serving and augments work as before.
/// </summary>
public class MatchFlow : MonoBehaviour
{
    public enum State { Waiting, Playing, GoalSequence }

    [Header("Rules")]
    [Min(1)] public int winScore = 10;

    [Header("Timing (seconds)")]
    public float goalSeconds = 2f;
    [Tooltip("How long the augment explanation stays. New players read it every time.")]
    public float augmentSeconds = 8f;
    [Tooltip("After this long, both players pressing their button skips the rest of the explanation.")]
    public float skipAfterSeconds = 1.5f;
    [Tooltip("Both players must press within this many seconds of each other to start a match.")]
    public float startWindow = 4f;
    [Tooltip("Both players holding their buttons this long restarts the match.")]
    public float restartHold = 2f;

    [Header("References (found when empty)")]
    public FoosballGameManager match;
    public AugmentManager augments;
    [Tooltip("The match texts, one per side of the table (each with its Reader). Found when empty.")]
    public MatchHud[] huds;

    public State Current { get; private set; } = State.Waiting;

    float redPressedAt = -999f, bluePressedAt = -999f;
    float holdStart = -1f;
    Coroutine sequence;
    bool servePrompt, openGate, afterMatch;
    // After a restart (or a start), a new restart hold counts only once both
    // buttons have been released; otherwise a long hold restarts again and again.
    bool restartLatched;
    bool skipRed, skipBlue;

    // ---------------- LIFECYCLE ----------------

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (augments == null) augments = FindAnyObjectByType<AugmentManager>();
        if (huds == null || huds.Length == 0) huds = FindObjectsByType<MatchHud>(FindObjectsSortMode.None);

        if (match == null)
        {
            Debug.LogError("MatchFlow: no FoosballGameManager in the scene. It is disabled.", this);
            enabled = false;
            return;
        }

        match.TeamScored += OnGoal;
        match.Served += OnServed;
        if (augments != null)
        {
            augments.AutoStartOnGoal = false;
            augments.Announced += OnAnnounced;
        }

        EnterWaiting();
    }

    void OnDisable()
    {
        StopSequence();
        if (match != null)
        {
            match.TeamScored -= OnGoal;
            match.Served -= OnServed;
            match.ServingAllowed = true; // without a MatchFlow, serving is always on
        }
        if (augments != null)
        {
            augments.AutoStartOnGoal = true;
            augments.Announced -= OnAnnounced;
        }
    }

    void Update()
    {
        if (Current == State.Waiting) UpdateStart();
        else UpdateRestart();
    }

    // Opening the serving gate waits until every Update of this frame has run,
    // so the press that started the match (or skipped the explanation) does
    // not also serve a ball.
    void LateUpdate()
    {
        if (!openGate) return;
        openGate = false;
        if (Current == State.Playing) match.ServingAllowed = true;
    }

    // ---------------- WAITING ----------------

    void EnterWaiting()
    {
        Current = State.Waiting;
        openGate = false;
        match.ServingAllowed = false;
        servePrompt = false;
        holdStart = -1f;
        redPressedAt = bluePressedAt = -999f;
        Hud(h => h.ShowWaiting(false, false, afterMatch));
    }

    void UpdateStart()
    {
        if (RodInputHub.GetButtonDown(FoosTeam.Red)) redPressedAt = Time.time;
        if (RodInputHub.GetButtonDown(FoosTeam.Blue)) bluePressedAt = Time.time;

        bool red = Time.time - redPressedAt <= startWindow;
        bool blue = Time.time - bluePressedAt <= startWindow;
        Hud(h => h.ShowWaiting(red, blue, afterMatch));

        if (red && blue) StartMatch();
    }

    void StartMatch()
    {
        afterMatch = false;
        restartLatched = true; // the start presses may still be held
        match.ResetMatch(); // 0 : 0, balls cleared, augments ended (MatchReset)
        Hud(h => h.ClearCentre());
        EnterPlaying();
    }

    // ---------------- PLAYING ----------------

    void EnterPlaying()
    {
        Current = State.Playing;
        openGate = true;
        servePrompt = true;
        Hud(h => h.ShowServe());
    }

    void OnServed(FoosTeam team)
    {
        if (!servePrompt) return;
        servePrompt = false;
        Hud(h => h.ClearPrompt());
    }

    // ---------------- GOAL SEQUENCE ----------------

    void OnGoal(FoosTeam team)
    {
        // One sequence at a time. (Goals while waiting or during a sequence
        // are rare: every ball fades on a goal and serving is off.)
        if (Current != State.Playing) return;

        Current = State.GoalSequence;
        openGate = false;
        match.ServingAllowed = false;
        servePrompt = false;
        Hud(h => h.ClearPrompt());
        sequence = StartCoroutine(GoalSequence(team));
    }

    IEnumerator GoalSequence(FoosTeam team)
    {
        int red = match.Score(FoosTeam.Red), blue = match.Score(FoosTeam.Blue);
        Hud(h => h.ShowGoal(team, red, blue));
        yield return new WaitForSeconds(goalSeconds);

        if (match.Score(team) >= winScore)
        {
            GameOver(team);
            yield break;
        }

        // The augment starts now, so its effect plays while it is explained.
        bool shown = augments != null && augments.OnGoal(team);
        if (shown && augmentSeconds > 0f)
        {
            skipRed = skipBlue = false;
            for (float t = 0f; t < augmentSeconds; t += Time.deltaTime)
            {
                Hud(h => h.SetCountdown(1f - t / augmentSeconds));

                if (t >= skipAfterSeconds)
                {
                    if (RodInputHub.GetButtonDown(FoosTeam.Red)) skipRed = true;
                    if (RodInputHub.GetButtonDown(FoosTeam.Blue)) skipBlue = true;
                    if (holdStart < 0f) Hud(h => h.ShowSkipHint(skipRed, skipBlue));
                    if (skipRed && skipBlue) break;
                }
                yield return null;
            }
        }

        sequence = null;
        Hud(h => h.ClearCentre());
        EnterPlaying();
    }

    void OnAnnounced(Activation a, bool again)
    {
        if (Current == State.GoalSequence) Hud(h => h.ShowAugment(a, again));
    }

    void GameOver(FoosTeam winner)
    {
        sequence = null;
        if (augments != null) augments.EndAll();
        match.DiscardBalls();
        Hud(h => h.ShowWin(winner, match.Score(FoosTeam.Red), match.Score(FoosTeam.Blue)));
        afterMatch = true;
        EnterWaiting(); // the win text stays in the centre until the next start
    }

    // ---------------- RESTART ----------------

    void UpdateRestart()
    {
        bool both = RodInputHub.GetButton(FoosTeam.Red) && RodInputHub.GetButton(FoosTeam.Blue);
        if (!both) restartLatched = false;
        if (restartLatched) return;

        if (!both)
        {
            if (holdStart >= 0f)
            {
                holdStart = -1f;
                if (servePrompt) Hud(h => h.ShowServe());
                else Hud(h => h.ClearPrompt());
            }
            return;
        }

        if (holdStart < 0f) holdStart = Time.time;
        float progress = restartHold > 0f ? (Time.time - holdStart) / restartHold : 1f;
        if (progress > 0.15f) Hud(h => h.ShowRestart(progress)); // not for a quick tap
        if (progress >= 1f) Restart();
    }

    void Restart()
    {
        holdStart = -1f;
        restartLatched = true;
        StopSequence();
        match.ResetMatch(); // 0 : 0, balls cleared, augments ended (MatchReset)
        Hud(h => h.ClearCentre());
        EnterPlaying();
    }

    // Every HUD shows the same moment (one per side of the table).
    void Hud(System.Action<MatchHud> show)
    {
        if (huds == null) return;
        foreach (MatchHud h in huds)
            if (h != null) show(h);
    }

    void StopSequence()
    {
        if (sequence != null) StopCoroutine(sequence);
        sequence = null;
        Hud(h => h.SetCountdown(-1f));
    }
}
