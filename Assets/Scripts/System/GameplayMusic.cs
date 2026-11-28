using UnityEngine;
using System.Collections;

/// <summary>
/// Taruh di MainCamera. Drag mp3 ke slot "Gameplay Music" di Inspector.
/// Musik otomatis diputar dan di-loop saat scene mulai.
/// </summary>
public class GameplayMusic : MonoBehaviour
{
    [Header("Musik Gameplay")]
    [SerializeField] private AudioClip gameplayMusic;

    [Tooltip("0 - 100. Default 50.")]
    [SerializeField, Range(0, 100)] private int volume = 50;

    [Tooltip("Durasi fade-in (detik). Isi 0 kalau tidak mau fade.")]
    [SerializeField] private float fadeDuration = 1f;

    private AudioSource audioSource;
    private Coroutine fadeRoutine;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = true;
        audioSource.spatialBlend = 0f;
    }

    private void Start()
    {
        PlayGameplayMusic();
    }

    /// <summary>Bisa dipanggil ulang dari script lain, misal setelah balik dari menu.</summary>
    public void PlayGameplayMusic()
    {
        if (gameplayMusic == null)
        {
            Debug.LogWarning("[GameplayMusic] Musik belum di-drag di Inspector.");
            return;
        }

        if (fadeRoutine != null) StopCoroutine(fadeRoutine);

        audioSource.Stop();
        audioSource.clip = gameplayMusic;
        audioSource.loop = true;

        float targetVolume = volume / 100f;
        if (fadeDuration <= 0f)
        {
            audioSource.volume = targetVolume;
            audioSource.Play();
            return;
        }

        audioSource.volume = 0f;
        audioSource.Play();
        fadeRoutine = StartCoroutine(FadeIn(targetVolume));
    }

    /// <summary>Ubah volume musik saat runtime (0-100).</summary>
    public void SetVolume(int newVolume)
    {
        volume = Mathf.Clamp(newVolume, 0, 100);
        audioSource.volume = volume / 100f;
    }

    private IEnumerator FadeIn(float targetVolume)
    {
        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            audioSource.volume = Mathf.Lerp(0f, targetVolume, elapsed / fadeDuration);
            yield return null;
        }

        audioSource.volume = targetVolume;
        fadeRoutine = null;
    }
}
