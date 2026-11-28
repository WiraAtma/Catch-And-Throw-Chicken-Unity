using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Animasi Player tanpa Animator Controller (Playables).
/// Layer bawah  : Idle / Run / Jump  dan versi membawa ayam (Carry Idle / Carry Run / Carry Jump).
///                Set dipilih otomatis dari ChickenCarrier.IsCarrying.
/// Layer atas   : Throw (one-shot), dipicu ChickenCarrier.OnThrow. Bisa pakai Avatar Mask.
/// PASANG di GameObject model yang punya Animator (child dari Player).
/// </summary>
[RequireComponent(typeof(Animator))]
public class PlayerAnimation : MonoBehaviour
{
    [Header("Clips Normal")]
    [SerializeField] private AnimationClip idleClip;
    [SerializeField] private AnimationClip runClip;
    [SerializeField] private AnimationClip jumpClip;

    [Header("Clips Membawa Ayam")]
    [SerializeField] private AnimationClip carryIdleClip;
    [SerializeField] private AnimationClip carryRunClip;
    [SerializeField] private AnimationClip carryJumpClip;

    [Header("Throw")]
    [SerializeField] private AnimationClip throwClip;
    [Tooltip("Opsional: Avatar Mask badan atas. Kosong = throw menimpa seluruh badan.")]
    [SerializeField] private AvatarMask upperBodyMask;
    [SerializeField] private float throwSpeed = 1f;
    [SerializeField] private float throwFadeTime = 0.08f;

    [Header("Locomotion")]
    [SerializeField] private float fadeTime = 0.12f;
    [Tooltip("Kecepatan datar (m/s) di atas nilai ini = Run.")]
    [SerializeField] private float runThreshold = 0.5f;
    [Tooltip("Kecepatan di mana animasi Run diputar 1x. Kalau kaki meluncur, ubah nilai ini.")]
    [SerializeField] private float runReferenceSpeed = 6f;
    [SerializeField] private Vector2 runSpeedClamp = new Vector2(0.5f, 2.5f);
    [SerializeField] private float groundedGrace = 0.08f;

    // Index state: 0-2 normal, 3-5 carry
    private const int Idle = 0, Run = 1, Jump = 2, CarryOffset = 3, StateCount = 6;

    private PlayableGraph graph;
    private AnimationMixerPlayable locoMixer;
    private AnimationLayerMixerPlayable layerMixer;
    private AnimationClipPlayable[] locoP = new AnimationClipPlayable[StateCount];
    private AnimationClip[] locoClips;
    private AnimationClipPlayable throwP;

    private Rigidbody rb;
    private PlayerController controller;
    private ChickenCarrier carrier;

    private readonly float[] locoWeight = new float[StateCount];
    private readonly float[] locoTime = new float[StateCount];
    private int prevTarget = -1;
    private float lastGroundedTime;

    private bool throwActive;
    private float throwTime;
    private bool ready;

    private void Awake()
    {
        locoClips = new[] { idleClip, runClip, jumpClip, carryIdleClip, carryRunClip, carryJumpClip };
        foreach (var c in locoClips)
        {
            if (c == null)
            {
                Debug.LogWarning($"{name}: Ada clip locomotion yang belum diisi di PlayerAnimation.", this);
                enabled = false;
                return;
            }
        }
        if (throwClip == null)
        {
            Debug.LogWarning($"{name}: Throw clip belum diisi di PlayerAnimation.", this);
            enabled = false;
            return;
        }

        rb = GetComponentInParent<Rigidbody>();
        controller = GetComponentInParent<PlayerController>();
        carrier = GetComponentInParent<ChickenCarrier>();

        var animator = GetComponent<Animator>();
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("PlayerAnimation");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

        // Layer bawah
        locoMixer = AnimationMixerPlayable.Create(graph, StateCount);
        for (int i = 0; i < StateCount; i++)
        {
            locoP[i] = AnimationClipPlayable.Create(graph, locoClips[i]);
            locoP[i].SetSpeed(0); // waktu diatur manual
            graph.Connect(locoP[i], 0, locoMixer, i);
        }
        locoWeight[Idle] = 1f;
        ApplyLocoWeights();

        // Layer atas: Throw
        throwP = AnimationClipPlayable.Create(graph, throwClip);
        throwP.SetSpeed(0);

        layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);
        graph.Connect(locoMixer, 0, layerMixer, 0);
        graph.Connect(throwP, 0, layerMixer, 1);
        layerMixer.SetInputWeight(0, 1f);
        layerMixer.SetInputWeight(1, 0f);
        if (upperBodyMask != null) layerMixer.SetLayerMaskFromAvatarMask(1, upperBodyMask);

        var output = AnimationPlayableOutput.Create(graph, "Player", animator);
        output.SetSourcePlayable(layerMixer);

        graph.Play();
        ready = true;
    }

    private void OnEnable()  { if (carrier != null) carrier.OnThrow += PlayThrow; }
    private void OnDisable() { if (carrier != null) carrier.OnThrow -= PlayThrow; }

    public void PlayThrow()
    {
        if (!ready) return;
        throwTime = 0f;
        throwActive = true;
    }

    private void Update()
    {
        if (!ready) return;
        float dt = Time.deltaTime;

        // ---------- Status ----------
        float flatSpeed = 0f;
        if (rb != null)
        {
            Vector3 v = rb.linearVelocity;
            flatSpeed = new Vector2(v.x, v.z).magnitude;
        }
        if (controller == null || controller.IsGrounded) lastGroundedTime = Time.time;
        bool airborne = Time.time - lastGroundedTime > groundedGrace;
        bool carrying = carrier != null && carrier.IsCarrying;

        // ---------- Target state ----------
        int baseState = airborne ? Jump : (flatSpeed > runThreshold ? Run : Idle);
        int target = baseState + (carrying ? CarryOffset : 0);

        // Jump mulai dari frame awal saat masuk state jump (normal maupun carry)
        bool isJumpState = baseState == Jump;
        bool wasJumpState = prevTarget >= 0 && (prevTarget % CarryOffset) == Jump;
        if (isJumpState && !wasJumpState) locoTime[target] = 0f;
        // Ganti jump <-> carry jump di tengah udara: samakan posisi waktunya
        else if (isJumpState && wasJumpState && prevTarget != target)
            locoTime[target] = Mathf.Min(locoTime[prevTarget], locoClips[target].length);
        prevTarget = target;

        // ---------- Crossfade ----------
        float step = dt / Mathf.Max(0.01f, fadeTime);
        float sum = 0f;
        for (int i = 0; i < StateCount; i++)
        {
            locoWeight[i] = Mathf.MoveTowards(locoWeight[i], i == target ? 1f : 0f, step);
            sum += locoWeight[i];
        }
        if (sum > 0.0001f) for (int i = 0; i < StateCount; i++) locoWeight[i] /= sum;
        ApplyLocoWeights();

        // ---------- Waktu clip ----------
        float runMul = Mathf.Clamp(flatSpeed / Mathf.Max(0.01f, runReferenceSpeed), runSpeedClamp.x, runSpeedClamp.y);
        for (int i = 0; i < StateCount; i++)
        {
            int kind = i % CarryOffset;
            float len = locoClips[i].length;

            if (kind == Idle)      locoTime[i] = Mathf.Repeat(locoTime[i] + dt, len);
            else if (kind == Run)  locoTime[i] = Mathf.Repeat(locoTime[i] + dt * runMul, len);
            else if (i == target)  locoTime[i] = Mathf.Min(locoTime[i] + dt, len); // jump: tahan di frame akhir

            locoP[i].SetTime(locoTime[i]);
        }

        // ---------- Throw (layer atas) ----------
        float throwW = 0f;
        if (throwActive)
        {
            throwTime += dt * throwSpeed;
            float fade = Mathf.Max(0.01f, throwFadeTime);
            if (throwTime >= throwClip.length)
            {
                throwActive = false;
            }
            else
            {
                throwW = Mathf.Clamp01(Mathf.Min(throwTime / fade, (throwClip.length - throwTime) / fade));
                throwP.SetTime(throwTime);
            }
        }
        layerMixer.SetInputWeight(1, throwW);

        graph.Evaluate(0f);
    }

    private void ApplyLocoWeights()
    {
        for (int i = 0; i < StateCount; i++) locoMixer.SetInputWeight(i, locoWeight[i]);
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}