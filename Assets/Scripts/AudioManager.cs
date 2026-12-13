using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One-stop audio for Temporal Echo. Everything the prototype needs:
//
//   UI click        one 2D sound, used by every button
//   Footstep        one 3D sound, played at the player's feet
//   Record start    one-shot when Q begins a take
//   Record hum      loop while a take is recording
//   Rewind loop     loop while the echo is scrubbing backward
//   Ambient loop    background room tone
//   Music loop      background track
//
// The manager survives scene loads, so music and ambient keep playing when a
// chamber loads. Put it on one object in the Main Menu. If you test a chamber
// scene directly, add a copy there too (or tick DontDestroyOnLoad once by
// playing through the menu first).
//
// All clips are optional: an empty slot is simply silent.
// Volume: SettingsManager.Music drives the music bed; SettingsManager.Sfx
// drives ambient room tone, footsteps, UI clicks, record hum and rewind.
// Master (AudioListener.volume) sits on top of both, and the Audio tab
// changes all three live.
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("UI")]
    [Tooltip("One click sound shared by every button in the game.")]
    [SerializeField] private AudioClip uiClick;
    [Range(0f, 1f)] [SerializeField] private float uiClickVolume = 0.7f;

    [Header("Player")]
    [SerializeField] private AudioClip footstep;
    [Range(0f, 1f)] [SerializeField] private float footstepVolume = 0.5f;

    [Header("Temporal Echo")]
    [Tooltip("Plays when Q starts a take.")]
    [SerializeField] private AudioClip recordStart;
    [Range(0f, 1f)] [SerializeField] private float recordStartVolume = 0.8f;

    [Tooltip("Loops while a take is being recorded.")]
    [SerializeField] private AudioClip recordHum;
    [Range(0f, 1f)] [SerializeField] private float recordHumVolume = 0.35f;

    [Tooltip("Loops while the echo is scrubbing backward.")]
    [SerializeField] private AudioClip rewindLoop;
    [Range(0f, 1f)] [SerializeField] private float rewindVolume = 0.6f;

    [Header("Background")]
    [Tooltip("Room tone. Loops under everything.")]
    [SerializeField] private AudioClip ambientLoop;
    [Range(0f, 1f)] [SerializeField] private float ambientVolume = 0.4f;

    [Tooltip("Music bed. Loops under everything.")]
    [SerializeField] private AudioClip musicLoop;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.35f;

    [Header("Mix")]
    [Tooltip("Simultaneous one-shots (clicks, footsteps, record start).")]
    [SerializeField] private int poolSize = 8;

    [Tooltip("Automatically give every Button in every loaded scene the UI click sound.")]
    [SerializeField] private bool autoHookUiClicks = true;

    // One-shot pool: reused sources, so sounds never allocate at runtime.
    private AudioSource[] pool;
    private int next;

    // Looping channels, created once.
    private AudioSource recordHumSource;
    private AudioSource rewindSource;
    private AudioSource ambientSource;
    private AudioSource musicSource;

    // Buttons already given the click listener. Survives scene loads.
    private readonly HashSet<Button> hookedButtons = new HashSet<Button>();

    private void Awake()
    {
        // Only one manager may exist, and it must live across scenes.
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        BuildPool();
        BuildLoop(ambientVolume, out ambientSource);
        BuildLoop(musicVolume, out musicSource);
        BuildLoop(recordHumVolume, out recordHumSource);
        BuildLoop(rewindVolume, out rewindSource);

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        HookButtons();

        // Start the background beds immediately.
        PlayLoop(ambientSource, ambientLoop);
        PlayLoop(musicSource, musicLoop);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        // Keep the loops in step with the Audio settings tab.
        float musicScale = MusicScale();
        float sfxScale = SfxScale();

        if (musicSource != null) musicSource.volume = musicVolume * musicScale;
        if (ambientSource != null) ambientSource.volume = ambientVolume * sfxScale;
        if (recordHumSource != null) recordHumSource.volume = recordHumVolume * sfxScale;
        if (rewindSource != null) rewindSource.volume = rewindVolume * sfxScale;
    }

    // ---- public calls ---------------------------------------------------

    // Any UI button. Also wired automatically to every Button by default.
    public static void UiClick()
    {
        if (Instance == null) return;
        Instance.PlayOneShot(Instance.uiClick, Instance.uiClickVolume, false, Vector3.zero, 0.02f);
    }

    // One step, played where the player is.
    public static void Footstep(Vector3 position)
    {
        if (Instance == null) return;
        Instance.PlayOneShot(Instance.footstep, Instance.footstepVolume, true, position, 0.12f);
    }

    // Q pressed: one-shot plus the recording hum.
    public static void OnRecordStarted()
    {
        if (Instance == null) return;

        Instance.PlayOneShot(Instance.recordStart, Instance.recordStartVolume, false, Vector3.zero, 0.02f);

        // A new take always begins clean, even if a rewind sound got stuck on.
        StopLoop(Instance.rewindSource);
        PlayLoop(Instance.recordHumSource, Instance.recordHum);
    }

    // Recording stopped (finished, cancelled, or rewound).
    public static void OnRecordStopped()
    {
        if (Instance == null) return;
        StopLoop(Instance.recordHumSource);
    }

    // The reverse scrub began.
    public static void OnRewindStarted()
    {
        if (Instance == null) return;

        StopLoop(Instance.recordHumSource);
        PlayLoop(Instance.rewindSource, Instance.rewindLoop);
    }

    // The scrub finished and the echo spawned.
    public static void OnRewindFinished()
    {
        if (Instance == null) return;
        StopLoop(Instance.rewindSource);
    }

    public static void PlayMusic(AudioClip clip)
    {
        if (Instance == null) return;
        Instance.musicLoop = clip;
        PlayLoop(Instance.musicSource, clip);
    }

    public static void PlayAmbient(AudioClip clip)
    {
        if (Instance == null) return;
        Instance.ambientLoop = clip;
        PlayLoop(Instance.ambientSource, clip);
    }

    // ---- internals ------------------------------------------------------

    private void BuildPool()
    {
        pool = new AudioSource[Mathf.Max(1, poolSize)];

        for (int i = 0; i < pool.Length; i++)
        {
            AudioSource source = new GameObject($"Sfx{i}").AddComponent<AudioSource>();
            source.transform.SetParent(transform);
            source.playOnAwake = false;
            source.loop = false;
            pool[i] = source;
        }
    }

    private void BuildLoop(float volume, out AudioSource source)
    {
        source = new GameObject("Loop").AddComponent<AudioSource>();
        source.transform.SetParent(transform);
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f; // background: always 2D
        source.volume = volume;
    }

    private void PlayOneShot(AudioClip clip, float volume, bool spatial, Vector3 position, float pitchJitter)
    {
        if (clip == null || pool == null || pool.Length == 0)
        {
            return;
        }

        AudioSource source = pool[next];
        next = (next + 1) % pool.Length;

        source.transform.position = position;
        source.spatialBlend = spatial ? 1f : 0f;

        // The follow camera sits roughly 8m behind the player. At the default
        // 1m falloff distance a 3D footstep would be almost inaudible, so give
        // the positional sounds a wide near-field.
        source.minDistance = spatial ? 5f : 0f;
        source.maxDistance = 40f;

        source.clip = clip;
        source.volume = volume * SfxScale();
        source.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        source.Play();
    }

    private static void PlayLoop(AudioSource source, AudioClip clip)
    {
        if (source == null || clip == null)
        {
            return;
        }

        // Same clip already running: don't restart it.
        if (source.isPlaying && source.clip == clip)
        {
            return;
        }

        source.clip = clip;
        source.Play();
    }

    private static void StopLoop(AudioSource source)
    {
        if (source == null)
        {
            return;
        }

        source.Stop();
        source.clip = null;
    }

    // SettingsManager is optional: 1 = no scaling.
    private static float MusicScale()
    {
        return SettingsManager.Instance != null ? SettingsManager.Instance.Music : 1f;
    }

    private static float SfxScale()
    {
        return SettingsManager.Instance != null ? SettingsManager.Instance.Sfx : 1f;
    }

    // ---- UI clicks -------------------------------------------------------

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HookButtons();
    }

    private void HookButtons()
    {
        if (!autoHookUiClicks)
        {
            return;
        }

        // Include inactive: the pause / game over panels start switched off.
        foreach (Button button in FindObjectsOfType<Button>(true))
        {
            if (button == null || hookedButtons.Contains(button))
            {
                continue;
            }

            hookedButtons.Add(button);
            button.onClick.AddListener(PlayUiClick);
        }
    }

    // Instance method so it can be used as a UnityEvent listener.
    private void PlayUiClick()
    {
        PlayOneShot(uiClick, uiClickVolume, false, Vector3.zero, 0.02f);
    }
}
