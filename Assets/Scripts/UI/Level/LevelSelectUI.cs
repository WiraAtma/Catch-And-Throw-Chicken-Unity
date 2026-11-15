using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// UI pilih level (data-driven). Membaca bintang tersimpan dan menampilkannya
/// sebagai sprite bintang: sprite terang kalau diraih, sprite burem kalau belum.
/// </summary>
public class LevelSelectUI : MonoBehaviour
{
    private const int MaxStars = 3;

    [Serializable]
    public class LevelEntry
    {
        public string sceneName;                         // contoh: "Level1"
        public Image[] stars = new Image[MaxStars];      // urut dari kiri
    }

    [Header("Daftar Level (urutan = nomor level, mulai dari 1)")]
    [SerializeField] private LevelEntry[] levels = new LevelEntry[4];

    [Header("Sprite Bintang")]
    [SerializeField] private Sprite starOnSprite;   // bintang terang (diraih)
    [SerializeField] private Sprite starOffSprite;  // bintang burem (belum diraih)

    private void Start()
    {
        Refresh();
    }

    private void Refresh()
    {
        for (int i = 0; i < levels.Length; i++)
        {
            int levelNumber = i + 1;
            ApplyStars(levels[i].stars, SaveData.GetScore(levelNumber));
        }
    }

    private void ApplyStars(Image[] stars, int earnedCount)
    {
        if (stars == null) return;

        for (int i = 0; i < stars.Length; i++)
        {
            if (stars[i] == null) continue;

            stars[i].sprite = i < earnedCount ? starOnSprite : starOffSprite;
        }
    }

    // Dipanggil dari Button > OnClick(), isi parameter int dengan nomor level (1-4)
    public void PlayLevel(int levelNumber)
    {
        int index = levelNumber - 1;

        if (index < 0 || index >= levels.Length)
        {
            Debug.LogWarning($"Level {levelNumber} tidak ada di daftar.");
            return;
        }

        SceneManager.LoadScene(levels[index].sceneName);
    }

    [ContextMenu("Reset Semua Bintang")]
    private void ResetStars()
    {
        SaveData.ResetAll();
        Refresh();
    }
}