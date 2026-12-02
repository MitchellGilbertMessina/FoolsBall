using UnityEngine;

/// <summary>
/// A sound for each goal. Each goal picks a clip, a pitch and a volume at
/// random, and the pitch is always at least Min Pitch Step away from the last
/// goal's, so two goals in a row never sound the same. Two voices take turns,
/// so a quick second goal (multiball) does not cut the first.
/// </summary>
public class GoalSound : MonoBehaviour
{
    [Tooltip("Found automatically when empty.")]
    public FoosballGameManager match;
    [Tooltip("Each goal picks one at random.")]
    public AudioClip[] clips;

    [Range(0f, 1f)] public float volume = 0.9f;
    [Tooltip("Each goal plays up to this much quieter than Volume (0.2 = up to 20% quieter).")]
    [Range(0f, 0.5f)] public float volumeVariation = 0.15f;
    [Tooltip("Lowest and highest pitch. Below 1 sounds like a bigger balloon, above 1 a smaller one.")]
    public Vector2 pitchRange = new Vector2(0.8f, 1.2f);
    [Tooltip("The smallest pitch change from the last goal.")]
    [Range(0f, 0.2f)] public float minPitchStep = 0.06f;

    readonly AudioSource[] voices = new AudioSource[2];
    int nextVoice;
    float lastPitch = -1f;

    void OnEnable()
    {
        if (match == null) match = FindAnyObjectByType<FoosballGameManager>();
        if (match != null) match.GoalScoredAt += Play;
        else Debug.LogWarning($"{name}: GoalSound found no FoosballGameManager.", this);
    }

    void OnDisable()
    {
        if (match != null) match.GoalScoredAt -= Play;
    }

    [ContextMenu("Test Goal Sound")]
    void Test()
    {
        if (Application.isPlaying) Play(FoosTeam.Red, transform.position);
    }

    void Play(FoosTeam scoringTeam, Vector3 where)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;

        AudioSource v = voices[nextVoice];
        if (v == null)
        {
            v = voices[nextVoice] = gameObject.AddComponent<AudioSource>();
            v.playOnAwake = false;
            v.spatialBlend = 0f; // 2D
        }
        nextVoice = (nextVoice + 1) % voices.Length;

        v.clip = clip;
        v.pitch = PickPitch();
        v.volume = volume * (1f - Random.Range(0f, volumeVariation));
        v.Play();
    }

    // A random pitch in range, at least minPitchStep from the last one.
    float PickPitch()
    {
        float p = Random.Range(pitchRange.x, pitchRange.y);
        for (int i = 0; i < 8 && lastPitch > 0f && Mathf.Abs(p - lastPitch) < minPitchStep; i++)
            p = Random.Range(pitchRange.x, pitchRange.y);
        lastPitch = p;
        return p;
    }
}
