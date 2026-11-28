using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem; // New Input System

/// <summary>
/// Pasang di Player.
/// - E (tidak membawa ayam)  : angkat ayam terdekat dalam jarak Pickup Radius -> ayam di atas kepala player
/// - E (sedang membawa ayam) : lempar melengkung (parabola) ke arah kamera
/// Selama membawa ayam, tidak bisa mengambil ayam lain.
/// PlayerAnimation memakai IsCarrying (set Carry Idle/Run/Jump) dan event OnThrow (animasi Throw).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ChickenCarrier : MonoBehaviour
{
    [Header("Pickup")]
    [SerializeField] private float pickupRadius = 1.8f;
    [Tooltip("Posisi ayam saat dibawa, relatif terhadap Player. Y=1.5 = tepat di atas kepala kapsul default.")]
    [SerializeField] private Vector3 holdOffset = new Vector3(0f, 1.5f, 0f);

    [Header("Throw")]
    [Tooltip("Kecepatan awal lemparan (m/s). Makin besar = makin jauh.")]
    [SerializeField] private float throwSpeed = 10f;
    [Tooltip("Sudut lemparan ke atas (derajat). 45 = paling jauh, 30-40 = seperti tendangan bola.")]
    [Range(5f, 80f)]
    [SerializeField] private float throwAngle = 40f;
    [Tooltip("Jeda (detik) antara menekan E dan ayam benar-benar dilempar. Default = 1 detik.")]
    [SerializeField] private float throwDelay = 1f;

    [Header("Audio (drag clip di sini)")]
    [Tooltip("Dimainkan 1x setiap melempar ayam.")]
    public AudioClip throwClip;
    [Range(0f, 1f)] public float throwVolume = 1f;

    /// <summary>Dipanggil setiap kali ayam dilempar (dipakai PlayerAnimation untuk animasi Throw).</summary>
    public event System.Action OnThrow;

    [Header("Debug")]
    [SerializeField] private bool showDebug = true;

    private Transform cam;
    private Transform holdPoint;
    private PlayerController playerController;
    private ChickenWander carried;
    private readonly Collider[] overlapBuffer = new Collider[32];
    private bool isThrowing;

    public bool IsCarrying => carried != null;

    private void Awake()
    {
        var go = new GameObject("ChickenHoldPoint");
        holdPoint = go.transform;
        holdPoint.SetParent(transform, false);
        holdPoint.localPosition = holdOffset;
        playerController = GetComponent<PlayerController>();
    }

    private void OnEnable()
    {
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (playerController != null) playerController.InteractPressed += HandleInteractPressed;
    }

    private void OnDisable()
    {
        if (playerController != null) playerController.InteractPressed -= HandleInteractPressed;
    }

    private void Start()
    {
        cam = Camera.main != null ? Camera.main.transform : null;
    }

    private void Update()
    {
        holdPoint.localPosition = holdOffset; // supaya perubahan di Inspector langsung terlihat
    }

    private void HandleInteractPressed()
    {
        if (IsCarrying)
        {
            if (!isThrowing)
            {
                isThrowing = true;
                // Animasi throw segera dimulai saat tombol E ditekan
                OnThrow?.Invoke();
                StartCoroutine(ThrowWithDelay());
            }
        }
        else
        {
            TryPickUp();
        }
    }

    private void TryPickUp()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, pickupRadius, overlapBuffer,
                                                  Physics.AllLayers, QueryTriggerInteraction.Ignore);

        ChickenWander best = null;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            var chicken = overlapBuffer[i].GetComponentInParent<ChickenWander>();
            if (chicken == null || !chicken.CanBePickedUp) continue;

            float sqr = (chicken.transform.position - transform.position).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = chicken; }
        }

        if (best == null) return;

        best.PickUp(holdPoint);
        carried = best;
    }

    private void ThrowChicken()
    {
        // Arah lempar = arah kamera (diratakan), seperti arah "maju" saat WASD
        Vector3 forward = cam != null ? cam.forward : transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = transform.forward;
        forward.Normalize();

        float rad = throwAngle * Mathf.Deg2Rad;
        Vector3 dir = forward * Mathf.Cos(rad) + Vector3.up * Mathf.Sin(rad);
        // Jarak lemparan TETAP: tidak dipengaruhi kecepatan lari Player
        Vector3 velocity = dir * throwSpeed;

        carried.Throw(velocity);
        carried = null;

        // Audio: lempar 1x
        if (AudioHelper.Instance != null)
            AudioHelper.Instance.PlaySFX(throwClip, throwVolume);
    }

    /// <summary>
    /// Jeda sebelum melempar ayam setelah tombol E ditekan.
    /// Selama jeda berlangsung, tombol E tidak memicu throw lagi (mencegah double throw).
    /// </summary>
    private IEnumerator ThrowWithDelay()
    {
        yield return new WaitForSeconds(throwDelay);
        if (carried != null) ThrowChicken();
        isThrowing = false;
    }

    public void DropChicken()
    {
        if (carried == null) return;

        carried.Drop();
        carried = null;
    }

    private void OnGUI()
    {
        if (!showDebug) return;
        GUI.Label(new Rect(10, 32, 400, 25), IsCarrying ? "Membawa ayam  -  [E] Lempar" : "[E] Ambil ayam terdekat");
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.TransformPoint(holdOffset), 0.25f);
    }
}
