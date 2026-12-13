using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioSource runningSource;

    [Header("Music")]
    public AudioClip backgroundMusic;
    public AudioClip chaseMusic;
    [SerializeField] private float defaultFadeDuration = 0f;
    private float defaultMusicVolume;
    private Coroutine musicFadeCoroutine;
    private AudioClip targetMusicClip;

    [Header("SFX")]
    public AudioClip runningSFX;
    public AudioClip cameraSFX;
    public AudioClip screamSFX;
    public AudioClip collectedSFX;
    public AudioClip collectibleIdleSFX;

    [Header("Snail - Scream Variations")]
    public AudioClip[] audioClips;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (musicSource != null)
        {
            defaultMusicVolume = musicSource.volume;
        }
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void Start()
    {
        if (backgroundMusic != null)
        {
            PlayMusic(backgroundMusic);
        }
    }

    // looping bgm, you can give it a fade time
    public void PlayMusic(AudioClip musicClip, float fadeDuration = -1f)
    {
        if (musicClip == null) return;
        if (targetMusicClip == musicClip && musicSource.isPlaying) return;

        targetMusicClip = musicClip;

        if (fadeDuration < 0f) fadeDuration = defaultFadeDuration;

        if (musicFadeCoroutine != null)
        {
            StopCoroutine(musicFadeCoroutine);
        }

        musicFadeCoroutine = StartCoroutine(FadeMusicCoroutine(musicClip, fadeDuration));
    }

    private IEnumerator FadeMusicCoroutine(AudioClip newClip, float fadeDuration)
    {
        float halfDuration = fadeDuration * 0.5f;

        // Fade out current track
        if (musicSource.isPlaying && halfDuration > 0f)
        {
            float startVolume = musicSource.volume;
            float t = 0f;
            while (t < halfDuration)
            {
                t += Time.deltaTime;
                musicSource.volume = Mathf.Lerp(startVolume, 0f, t / halfDuration);
                yield return null;
            }
        }

        // new clip
        musicSource.clip = newClip;
        musicSource.loop = true;
        musicSource.volume = 0f;
        musicSource.Play();

        // Fade in new one
        if (halfDuration > 0f)
        {
            float t = 0f;
            while (t < halfDuration)
            {
                t += Time.deltaTime;
                musicSource.volume = Mathf.Lerp(0f, defaultMusicVolume, t / halfDuration);
                yield return null;
            }
        }

        musicSource.volume = defaultMusicVolume;
        musicFadeCoroutine = null;
    }

    public void PlaySFX(AudioClip sfxClip)
    {
        sfxSource.PlayOneShot(sfxClip);
    }

    // SNAIL SCREAM VARIATIONS
    public void PlayRandomScreams()
    {
        if (audioClips == null || audioClips.Length == 0) return;

        AudioClip clip = audioClips[Random.Range(0, audioClips.Length)]; // use a random scream audio clip
        sfxSource.PlayOneShot(clip);
    }

    // player running
    public void PlayPlayerRunning(AudioClip clip)
    {
        if (runningSource.isPlaying) return;
        runningSource.clip = clip;
        runningSource.loop = true;
        runningSource.Play();
    }

    public void StopPlayerRunning()
    {
        if (runningSource.isPlaying)
        {
            runningSource.Stop();
        }
    }

}
