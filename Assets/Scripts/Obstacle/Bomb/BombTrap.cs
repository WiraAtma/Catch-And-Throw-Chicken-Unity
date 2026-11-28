using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Bom injak. Pasang di GameObject induk yang punya Collider (isTrigger).
/// Struktur: Bomb (script + Collider trigger) > Visual (model + Animator)
/// Alur: player masuk trigger -> Visual naik (idle) -> tunggu fuseTime
///       -> animasi meledak + knockback di saat yang sama -> Visual scale 0 -> scale 1 lagi setelah respawnDelay.
/// </summary>
[RequireComponent(typeof(Collider))]
public class BombTrap : MonoBehaviour
{
    private enum State { Idle, Armed, Cooldown }

    [Header("Visual & Animasi (drag)")]
    [Tooltip("Child berisi model bom. Inilah yang naik dan di-scale 0 saat cooldown.")]
    [SerializeField] private Transform visual;
    [SerializeField] private Animator animator;          // Animator di Visual (controller boleh kosong)
    public AnimationClip idleClip;                       // aktifkan Loop Time di clip ini
    public AnimationClip explodeClip;                    // matikan Loop Time di clip ini

    [Header("Hitungan Sebelum Meledak")]
    [SerializeField] private float riseHeight = 1.2f;
    [SerializeField] private float riseDuration = 0.6f;  // lama animasi naik
    [Tooltip("Durasi animasi siap siap meledak berjalan sebelum knockback. Default = 1 detik.")]
    [SerializeField] private float fuseTime = 1f;

    [Header("Ledakan")]
    [SerializeField] private float explosionRadius = 4f;
    [Tooltip("Kalau aktif, semua player di dalam radius pasti kena. Kalau tidak, kekuatan menurun menuju tepi.")]
    [SerializeField] private bool guaranteedHitInRadius = true;
    [SerializeField] private float maxKnockSpeed = 12f;  // di dekat pusat (diturunkan agar tidak terlalu kuat)
    [SerializeField] private float minKnockSpeed = 6f;   // di tepi radius (diturunkan agar tidak terlalu kuat)
    [SerializeField] private float upRatio = 0.5f;       // sedikit diturunkan agar lemparan tidak terlalu tinggi
    [SerializeField] private float minStun = 1.2f;
    [SerializeField] private float maxStun = 2.0f;

    [Tooltip("Jeda (detik) antara animasi meledak diputar dan fungsi knockback dijalankan. Default = 1 detik.")]
    [SerializeField] private float knockbackDelay = 1f;

    [Header("Respawn")]
    [SerializeField] private float respawnDelay = 20f;
    [Tooltip("Jeda (detik) setelah bom respawn sebelum bisa meledak lagi. Mencegah bom meledak berkali-kali saat player masih berdiri di atasnya. Default = 1 detik.")]
    [SerializeField] private float rearmCooldown = 1f;

    private Collider triggerCollider;
    private PlayableGraph graph;
    private State state = State.Idle;
    private Vector3 visualStartLocalPos;
    private float lastExplodeTime = -10f;

    private void Awake()
    {
        triggerCollider = GetComponent<Collider>();
        triggerCollider.isTrigger = true;

        if (visual == null) visual = transform;
        if (animator == null) animator = visual.GetComponentInChildren<Animator>();

        visualStartLocalPos = visual.localPosition;
        visual.localScale = Vector3.one;
    }

    private void Start()
    {
        Play(idleClip);
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    private void OnTriggerEnter(Collider other) => TryArm(other);
    private void OnTriggerStay(Collider other) => TryArm(other); // jaga-jaga kalau player sudah berdiri di sini saat bom respawn

    private void TryArm(Collider other)
    {
        if (state != State.Idle) return;
        if (other.GetComponentInParent<PlayerController>() == null) return;
        // Mencegah bom meledak berkali-kali saat player masih berdiri di atasnya setelah respawn
        if (Time.time - lastExplodeTime < rearmCooldown) return;

        StartCoroutine(BombRoutine());
    }

    private IEnumerator BombRoutine()
    {
        state = State.Armed;

        // 1) Naik sambil tetap idle
        Vector3 start = visualStartLocalPos;
        Vector3 end = start + Vector3.up * riseHeight;
        float riseTime = Mathf.Min(riseDuration, 1f); // naik cepat, tidak menunggu fuseTime

        float t = 0f;
        while (t < riseTime)
        {
            t += Time.deltaTime;
            visual.localPosition = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, t / riseTime));
            yield return null;
        }
        visual.localPosition = end;

        // 2) Animasi siap siap meledak dimulai segera setelah naik
        Play(explodeClip);

        // 3) Tunggu fuseTime (animasi siap meledak berjalan, default 1 detik)
        yield return new WaitForSeconds(fuseTime);

        // 4) Tunggu knockbackDelay sebelum knockback benar-benar jalan (default 1 detik)
        yield return new WaitForSeconds(knockbackDelay);
        Explode();

        // Bom langsung masuk cooldown saat ledakan diproses. Jangan tunggu animasi
        // selesai untuk mematikan trigger, supaya tidak bisa meng-arm ulang.
        state = State.Cooldown;
        triggerCollider.enabled = false;

        // 5) Tunggu sisa animasi ledakan selesai (kalau clip lebih lama dari delay)
        float explodeDuration = explodeClip != null ? explodeClip.length : 0.5f;
        float remainingDelay = explodeDuration - knockbackDelay;
        if (remainingDelay > 0f)
            yield return new WaitForSeconds(remainingDelay);

        // 6) Hilang sementara: stop animasi dulu, lalu scale 0
        if (graph.IsValid()) graph.Destroy();
        visual.localScale = Vector3.zero;

        yield return new WaitForSeconds(respawnDelay);

        // 7) Muncul lagi: posisi awal, scale 1, idle
        visual.localPosition = visualStartLocalPos;
        visual.localScale = Vector3.one;
        triggerCollider.enabled = true;
        Play(idleClip);
        state = State.Idle;
    }

    private void Explode()
    {
        lastExplodeTime = Time.time;

        Vector3 center = visual.position;
        var hitPlayers = new HashSet<PlayerController>();

        foreach (var col in Physics.OverlapSphere(center, explosionRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            var player = col.GetComponentInParent<PlayerController>();
            if (player == null || !hitPlayers.Add(player)) continue;

            // Arah knockback selalu menjauh dari pusat bom
            Vector3 dir = player.transform.position - center;
            dir.y = 0f;
            float dist = dir.magnitude;

            // OverlapSphere bisa menemukan collider karakter meski titik tengah
            // Player sudah di luar radius. Pastikan jarak Player sendiri masih masuk.
            if (dist > explosionRadius) continue;

            // Jika player tepat di pusat bom, gunakan arah default yang menjauh
            if (dist < 0.01f)
            {
                dir = Vector3.forward; // arah default world-space, konsisten
                dist = 0f;
            }
            dir.Normalize();

            float falloff = 1f - Mathf.Clamp01(dist / explosionRadius); // 1 = pusat, 0 = tepi
            float strength = guaranteedHitInRadius ? Mathf.Max(falloff, 0.35f) : falloff;
            float speed = Mathf.Lerp(minKnockSpeed, maxKnockSpeed, strength);
            float stun = Mathf.Lerp(minStun, maxStun, strength);
            Vector3 launch = dir * speed + Vector3.up * (speed * upRatio);

            if (player.ApplyKnockback(launch, stun, strength))
                player.GetComponent<ChickenCarrier>()?.DropChicken();
        }
    }

    // Memutar AnimationClip langsung di Animator tanpa perlu Animator Controller
    private void Play(AnimationClip clip)
    {
        if (graph.IsValid()) graph.Destroy();
        if (clip == null || animator == null) return;

        AnimationPlayableUtilities.PlayClip(animator, clip, out graph);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.3f, 0f, 0.4f);
        Gizmos.DrawWireSphere(visual != null ? visual.position : transform.position, explosionRadius);
    }
}
