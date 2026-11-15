using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Modal Pause. Pasang di GameObject PauseModal (HARUS aktif), bukan di Content.
/// Struktur:  PauseModal (script ini) > Content (default NONAKTIF) > Background + PausePanel (tombol Resume, Restart, Main Menu)
/// Alur: tekan ESC -> game pause + modal tampil -> tekan ESC lagi (atau tombol Resume) -> game lanjut.
/// </summary>
public class ModalPause : MonoBehaviour
{
    [Header("Referensi (kosongkan untuk dicari otomatis)")]
    [SerializeField] private GameHUD hud;

    [Header("Modal")]
    [Tooltip("Objek Content (anak PauseModal) yang berisi Background dan PausePanel. Default nonaktif.")]
    [SerializeField] private GameObject content;

    [Header("Scene")]
    [SerializeField] private string menuSceneName = "LevelSelect";

    public bool IsPaused { get; private set; }

    private bool gameEnded;

    // State sebelum pause, dikembalikan saat resume
    private PlayerController player;
    private ThirdPersonCamera cam;
    private bool prevPlayerMoving;
    private bool prevCamEnabled;
    private CursorLockMode prevLockState;
    private bool prevCursorVisible;

    private void Start()
    {
        if (content != null) content.SetActive(false);

        if (hud == null) hud = FindFirstObjectByType<GameHUD>();

        // Kalau game sudah selesai, ModalAlert yang tampil, jadi pause dinonaktifkan
        if (hud != null) hud.OnEndSequenceFinished += HandleEndSequenceFinished;
    }

    private void OnDestroy()
    {
        if (hud != null) hud.OnEndSequenceFinished -= HandleEndSequenceFinished;

        // Jaga-jaga: pastikan waktu normal kembali kalau object ini hancur saat pause
        Time.timeScale = 1f;
    }

    private void HandleEndSequenceFinished(PlayerStatistic.GameState result)
    {
        gameEnded = true;
        if (IsPaused) Resume();
    }

    private void Update()
    {
        if (gameEnded) return;

        if (IsEscapePressed())
        {
            if (IsPaused) Resume();
            else Pause();
        }
    }

    private bool IsEscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;

        // Simpan state lalu kunci gerakan dan kamera
        player = FindFirstObjectByType<PlayerController>();
        if (player != null)
        {
            prevPlayerMoving = player.isMoving;
            player.isMoving = false;
        }

        cam = FindFirstObjectByType<ThirdPersonCamera>();
        if (cam != null)
        {
            prevCamEnabled = cam.enabled;
            cam.enabled = false;
        }

        prevLockState = Cursor.lockState;
        prevCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Time.timeScale = 0f;

        if (content != null) content.SetActive(true);
    }

    // Dipanggil dari Button > OnClick() atau ESC kedua
    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;

        Time.timeScale = 1f;

        if (content != null) content.SetActive(false);

        // Kembalikan state seperti sebelum pause
        if (player != null) player.isMoving = prevPlayerMoving;
        if (cam != null) cam.enabled = prevCamEnabled;

        Cursor.lockState = prevLockState;
        Cursor.visible = prevCursorVisible;
    }

    // ---------------------------------------------------------------- Dipanggil dari Button > OnClick()

    public void RestartGame()
    {
        Time.timeScale = 1f; // wajib, kalau tidak scene baru ikut freeze
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void BackToMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(menuSceneName);
    }
}