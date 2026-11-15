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
    [Tooltip("Waktu dari diinjak sampai animasi meledak + knockback terjadi. Contoh: 3 = detik ke-3.")]
    [SerializeField] private float fuseTime = 3f;

    [Header("Ledakan")]
    [SerializeField] private float explosionRadius = 4f;
    [Tooltip("Kalau aktif, semua player di dalam radius pasti kena. Kalau tidak, kekuatan menurun menuju tepi.")]
    [SerializeField] private bool guaranteedHitInRadius = true;
    [SerializeField] private float maxKnockSpeed = 24f;  // di dekat pusat
    [SerializeField] private float minKnockSpeed = 12f;  // di tepi radius
    [SerializeField] private float upRatio = 0.7f;
    [SerializeField] private float minStun = 1.2f;
    [SerializeField] private float maxStun = 2.0f;

    [Header("Respawn")]
    [SerializeField] private float respawnDelay = 20f;

    private Collider triggerCollider;
    private PlayableGraph graph;
    private State state = State.Idle;
    private Vector3 visualStartLocalPos;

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

        StartCoroutine(BombRoutine());
    }

    private IEnumerator BombRoutine()
    {
        state = State.Armed;

        // Hitungan dimulai dari sini (saat diinjak)
        float countdownStart = Time.time;

        // 1) Naik sambil tetap idle
        Vector3 start = visualStartLocalPos;
        Vector3 end = start + Vector3.up * riseHeight;
        float riseTime = Mathf.Min(riseDuration, fuseTime);

        float t = 0f;
        while (t < riseTime)
        {
            t += Time.deltaTime;
            visual.localPosition = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, t / riseTime));
            yield return null;
        }
        visual.localPosition = end;

        // 2) Tunggu sampai detik fuseTime (bom tetap idle di atas)
        float explodeTime = countdownStart + fuseTime;
        while (Time.time < explodeTime)
            yield return null;

        // 3) Animasi meledak + knockback di saat yang sama
        Play(explodeClip);
        Explode();

        // 4) Tunggu animasi ledakan selesai
        float explodeDuration = explodeClip != null ? explodeClip.length : 0.5f;
        yield return new WaitForSeconds(explodeDuration);

        // 5) Hilang sementara: stop animasi dulu, lalu scale 0
        state = State.Cooldown;
        triggerCollider.enabled = false;
        if (graph.IsValid()) graph.Destroy();
        visual.localScale = Vector3.zero;

        yield return new WaitForSeconds(respawnDelay);

        // 6) Muncul lagi: posisi awal, scale 1, idle
        visual.localPosition = visualStartLocalPos;
        visual.localScale = Vector3.one;
        triggerCollider.enabled = true;
        Play(idleClip);
        state = State.Idle;
    }

    private void Explode()
    {
        Vector3 center = visual.position;
        var hitPlayers = new HashSet<PlayerController>();

        foreach (var col in Physics.OverlapSphere(center, explosionRadius))
        {
            var player = col.GetComponentInParent<PlayerController>();
            if (player == null || !hitPlayers.Add(player)) continue;

            Vector3 dir = player.transform.position - center;
            float dist = dir.magnitude;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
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