using UnityEngine;

/// <summary>
/// Hit sounds for one ball. On each new contact it plays one short clip:
/// a clack for rods, figures and other balls, a thud for walls, goal frames
/// and the floor. The volume follows the impact speed, and the pitch varies a
/// little, so no two hits sound the same.
///
/// All balls share a few voices (Max Voices), so a decoy serve never plays
/// twenty hits at once: when all are busy, the oldest sound stops. Each ball
/// also waits Cooldown between two sounds.
///
/// While the ball touches the floor and moves, it also plays a rolling loop
/// on its own AudioSource. The volume and pitch follow the ball's speed. When
/// many balls roll at once, each is quieter, so the sum stays near one ball.
///
/// Put it on the base ball prefab with the clips. Variants change Pitch and
/// Volume for their ball type (for example lower for the heavy ball).
/// </summary>
[DisallowMultipleComponent]
public class BallAudio : MonoBehaviour
{
    [Header("Clips")]
    [Tooltip("Hard hits: rods, figures and other balls.")]
    public AudioClip[] clacks;
    [Tooltip("Soft hits: walls, goal frames and the floor.")]
    public AudioClip[] thuds;
    [Tooltip("The ball pops (BallBehaviour: Pop Speed).")]
    public AudioClip pop;
    [Tooltip("Pitch of the pop, multiplied by Pitch. Higher than the goal's pop, so nobody takes it for a goal.")]
    public float popPitch = 1.6f;
    [Range(0f, 1f)] public float popVolume = 0.6f;

    [Header("This ball type")]
    [Tooltip("Below 1 sounds heavier, above 1 lighter.")]
    public float pitch = 1f;
    [Tooltip("Random change of pitch per hit, each way (0.06 = ±6%).")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.06f;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Impact")]
    [Tooltip("Impacts slower than this (m/s, into the surface) make no sound.")]
    public float minImpactSpeed = 0.03f;
    [Tooltip("Impacts this fast (m/s) or faster play at full volume.")]
    public float fullImpactSpeed = 1.2f;
    [Tooltip("How the volume rises with impact speed. 1 = in proportion. Lower = soft hits louder (0.5: a hit at a quarter of Full Impact Speed plays at half volume).")]
    [Range(0.2f, 1f)] public float loudnessCurve = 0.5f;
    [Tooltip("Bounces on the floor play at this part of the volume.")]
    [Range(0f, 1f)] public float floorVolume = 0.5f;
    [Tooltip("Hits on another ball play at this part of the volume.")]
    [Range(0f, 1f)] public float ballVolume = 0.7f;
    [Tooltip("Shortest time (s) between two sounds of this ball.")]
    public float cooldown = 0.05f;

    [Header("Shared by all balls")]
    [Tooltip("The most hit sounds at once. Read when the first sound plays.")]
    [Min(1)] public int maxVoices = 8;

    [Header("Rolling")]
    [Tooltip("Seamless loops. Each time the ball starts to roll, it picks one at random and starts at a random point.")]
    public AudioClip[] rollLoops;
    [Range(0f, 1f)] public float rollVolume = 0.4f;
    [Tooltip("Rolling slower than this (m/s) is silent.")]
    public float minRollSpeed = 0.04f;
    [Tooltip("Rolling this fast (m/s) or faster plays at full Roll Volume.")]
    public float fullRollSpeed = 1.5f;
    [Tooltip("Pitch at the slowest and at the fastest roll. Multiplied by Pitch.")]
    public Vector2 rollPitch = new Vector2(0.75f, 1.25f);
    [Tooltip("Seconds to fade from silent to full or back. Short bounces do not cut the sound.")]
    public float rollFade = 0.1f;

    [Header("Debug")]
    [Tooltip("Writes each hit to the Console: what the ball hit, how fast, and the volume. For tuning.")]
    public bool logHits;

    float lastPlayed = -1f;

    // ---------------- ROLLING ----------------

    const float FloorNormal = 0.7f;    // a contact this flat is the floor
    const float GroundedFor = 0.06f;   // seconds after the last floor contact that still count as rolling

    static int rollingBalls; // balls whose roll source plays now

    Rigidbody body;
    AudioSource roll;
    bool rollCounted;
    float lastOnFloor = -1f;

    void Awake() => body = GetComponent<Rigidbody>();

    void OnCollisionStay(Collision collision)
    {
        if (collision.contactCount > 0 && Mathf.Abs(collision.GetContact(0).normal.y) > FloorNormal)
            lastOnFloor = Time.time;
    }

    void Update()
    {
        if (rollLoops == null || rollLoops.Length == 0 || body == null) return;

        Vector3 v = body.linearVelocity;
        float speed = new Vector2(v.x, v.z).magnitude;
        bool onFloor = Time.time - lastOnFloor < GroundedFor;
        float t = onFloor ? Mathf.InverseLerp(minRollSpeed, fullRollSpeed, speed) : 0f;
        float target = t > 0f ? rollVolume * Mathf.Sqrt(t) / Mathf.Sqrt(Mathf.Max(1, rollingBalls)) : 0f;

        if (roll == null)
        {
            if (target <= 0f) return;
            roll = gameObject.AddComponent<AudioSource>();
            roll.playOnAwake = false;
            roll.loop = true;
            roll.spatialBlend = 0f;
            roll.priority = 160; // below the hit voices (128) when Unity runs out of voices
            roll.volume = 0f;
        }

        if (!roll.isPlaying)
        {
            if (target <= 0f) return;
            AudioClip clip = rollLoops[Random.Range(0, rollLoops.Length)];
            if (clip == null) return;
            roll.clip = clip;
            roll.time = Random.Range(0f, clip.length * 0.95f); // balls never play in step
            roll.volume = 0f;
            roll.Play();
            SetCounted(true);
        }

        roll.volume = Mathf.MoveTowards(roll.volume, target, Time.deltaTime / Mathf.Max(0.01f, rollFade));
        roll.pitch = pitch * Mathf.Lerp(rollPitch.x, rollPitch.y, t);

        if (target <= 0f && roll.volume <= 0f)
        {
            roll.Stop();
            SetCounted(false);
        }
    }

    void OnDisable()
    {
        if (roll != null) roll.Stop();
        SetCounted(false);
    }

    void SetCounted(bool on)
    {
        if (on == rollCounted) return;
        rollCounted = on;
        rollingBalls += on ? 1 : -1;
    }

    // ---------------- HITS ----------------

    void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount > 0 && Mathf.Abs(collision.GetContact(0).normal.y) > FloorNormal)
            lastOnFloor = Time.time;
        if (collision.contactCount == 0 || Time.time - lastPlayed < cooldown) return;

        ContactPoint contact = collision.GetContact(0);
        float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
        if (speed < minImpactSpeed) return;

        float gain = volume * Mathf.Pow(Mathf.InverseLerp(minImpactSpeed, fullImpactSpeed, speed), loudnessCurve);
        AudioClip[] set;
        Collider other = collision.collider;

        if (other.GetComponentInParent<FoosballController>() != null)
        {
            set = clacks;
        }
        else if (other.GetComponentInParent<BallBehaviour>() != null)
        {
            // Both balls get this collision. Only one of them plays it.
            BallAudio otherAudio = other.GetComponentInParent<BallAudio>();
            if (otherAudio != null && otherAudio.GetInstanceID() < GetInstanceID()) return;
            set = clacks;
            gain *= ballVolume;
        }
        else
        {
            set = thuds;
            if (Mathf.Abs(contact.normal.y) > FloorNormal) gain *= floorVolume; // a flat surface: the floor
        }

        if (gain <= 0.001f || set == null || set.Length == 0) return;
        AudioClip clip = set[Random.Range(0, set.Length)];
        if (clip == null) return;

        lastPlayed = Time.time;
        if (logHits)
            Debug.Log($"{name} hit '{other.name}' at {speed:0.00} m/s: {(set == clacks ? "clack" : "thud")}, volume {gain:0.00}", this);
        Play(clip, gain, pitch * (1f + Random.Range(-pitchVariation, pitchVariation)), maxVoices);
    }

    public void PlayPop()
    {
        if (pop != null) Play(pop, popVolume, pitch * popPitch * (1f + Random.Range(-pitchVariation, pitchVariation)), maxVoices);
    }

    // ---------------- SHARED VOICES ----------------

    static GameObject voiceHost;
    static AudioSource[] voices;
    static float[] voiceStarted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        voiceHost = null;
        voices = null;
        voiceStarted = null;
        rollingBalls = 0;
    }

    // A free voice, or else the one that started first.
    static void Play(AudioClip clip, float volume, float pitch, int count)
    {
        if (voiceHost == null) MakeVoices(count); // also after a scene change destroyed them

        int pick = 0;
        for (int i = 0; i < voices.Length; i++)
        {
            if (!voices[i].isPlaying) { pick = i; break; }
            if (voiceStarted[i] < voiceStarted[pick]) pick = i;
        }

        AudioSource v = voices[pick];
        v.Stop();
        v.clip = clip;
        v.volume = volume;
        v.pitch = pitch;
        v.Play();
        voiceStarted[pick] = Time.time;
    }

    static void MakeVoices(int count)
    {
        voiceHost = new GameObject("Ball Audio Voices");
        voices = new AudioSource[count];
        voiceStarted = new float[count];
        for (int i = 0; i < count; i++)
        {
            AudioSource v = voiceHost.AddComponent<AudioSource>();
            v.playOnAwake = false;
            v.spatialBlend = 0f; // 2D: no position, no pan
            voices[i] = v;
        }
    }
}
