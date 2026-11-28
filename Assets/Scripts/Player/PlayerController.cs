using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 15f;
    [SerializeField] private float groundAcceleration = 80f;
    [SerializeField] private float groundDeceleration = 100f;
    [Range(0.1f, 1f)]
    [SerializeField] private float airSpeedMultiplier = 0.6f;
    [SerializeField] private float airAcceleration = 30f;
    [SerializeField] private float airDeceleration = 10f;
    [SerializeField] private float turnSpeed = 720f;

    [Header("Jump")]
    [SerializeField] private float jumpHeight = 2f;
    [SerializeField] private float fallGravityMultiplier = 2.5f;
    [SerializeField] private float coyoteTime = 0.1f;
    [SerializeField] private float jumpBufferTime = 0.1f;

    [Header("Ground")]
    [Range(0f, 1f)]
    [SerializeField] private float minGroundNormalY = 0.6f;

    [Header("Input")]
    public bool isMoving = true;

    [Header("Knockback")]
    [SerializeField] private Transform visual;
    [Range(0f, 1f)]
    [SerializeField] private float fallStrengthThreshold = 0.5f;
    [SerializeField] private float staggerAngleMin = 15f;
    [SerializeField] private float staggerAngleMax = 45f;
    [SerializeField] private float staggerTime = 0.45f;
    [SerializeField] private float lyingAngle = 88f;
    [SerializeField] private float springStiffness = 120f;
    [SerializeField] private float springDamping = 9f;
    [SerializeField] private float tipKick = 260f;
    [SerializeField] private float stunSlideDrag = 1.5f;
    [SerializeField] private float stunFriction = 0.35f;
    [SerializeField] private float settleSpeed = 1.5f;
    [SerializeField] private float maxExtraStun = 1f;
    [SerializeField] private float hitImmunityTime = 0.6f;

    [Header("Audio (drag clip di sini)")]
    public AudioClip jumpClip;
    [Range(0f, 1f)] public float jumpVolume = 1f;
    public AudioClip walkLoopClip;
    [Range(0f, 1f)] public float walkVolume = 0.6f;
    [SerializeField] private float walkSoundMinSpeed = 1f;

    [Header("Debug")]
    [SerializeField] private bool showDebug = true;

    private Rigidbody rb;
    private CapsuleCollider capsule;
    private Transform cam;

    private PhysicsMaterial groundMat;
    private PhysicsMaterial airMat;
    private PhysicsMaterial stunMat;
    private bool usingGroundMat;

    private Vector2 moveInput;
    private bool groundContact;
    private bool isGrounded;
    private float lastGroundedTime = -10f;
    private float lastJumpPressedTime = -10f;
    private float lastJumpTime = -10f;
    private bool walkSoundOn;

    private bool isStunned;
    private bool isFalling;
    private float stunEndTime;
    private float immuneUntil;

    private Vector3 visualBasePos;
    private Quaternion visualBaseRot;
    private Vector3 tipAxisLocal = Vector3.right;
    private float tipAngle;
    private float tipVelocity;
    private float tipTarget;

    public bool IsGrounded => isGrounded;
    public bool IsStunned => isStunned;
    public event System.Action InteractPressed;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();

        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        if (visual != null)
        {
            visualBasePos = visual.localPosition;
            visualBaseRot = visual.localRotation;
        }

        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.sleepThreshold = 0f;

        groundMat = new PhysicsMaterial("PlayerGround")
        {
            dynamicFriction = 0.6f, staticFriction = 0.6f,
            frictionCombine = PhysicsMaterialCombine.Average,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        airMat = new PhysicsMaterial("PlayerAir")
        {
            dynamicFriction = 0f, staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        stunMat = new PhysicsMaterial("PlayerStun")
        {
            dynamicFriction = stunFriction, staticFriction = stunFriction,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        capsule.sharedMaterial = airMat;
    }

    private void Start()
    {
        cam = Camera.main != null ? Camera.main.transform : transform;
    }

    private void OnDisable()
    {
        SetWalkSound(false);
    }

    private void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // Interaksi diproses terpisah dari gerakan agar tetap berfungsi saat diam,
        // stun, atau gerakan dikunci oleh UI.
        if (kb.eKey.wasPressedThisFrame)
            InteractPressed?.Invoke();

        if (!isMoving || isStunned)
        {
            moveInput = Vector2.zero;
            return;
        }

        float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        moveInput = Vector2.ClampMagnitude(new Vector2(x, y), 1f);

        if (kb.spaceKey.wasPressedThisFrame)
            lastJumpPressedTime = Time.time;
    }

    private void FixedUpdate()
    {
        if (isStunned)
        {
            isGrounded = groundContact;
            groundContact = false;

            Vector3 v = rb.linearVelocity;
            if (v.y < 0f)
                v += Vector3.up * Physics.gravity.y * (fallGravityMultiplier - 1f) * Time.fixedDeltaTime;
            if (isGrounded)
            {
                float k = Mathf.Max(0f, 1f - stunSlideDrag * Time.fixedDeltaTime);
                v.x *= k;
                v.z *= k;
            }
            rb.linearVelocity = v;

            bool timeUp = Time.time >= stunEndTime;
            if (isFalling)
            {
                float flatSpeed = new Vector2(v.x, v.z).magnitude;
                bool settled = flatSpeed < settleSpeed && isGrounded;
                if (timeUp && (settled || Time.time >= stunEndTime + maxExtraStun)) EndStun();
            }
            else if (timeUp)
            {
                EndStun();
            }
            return;
        }

        isGrounded = groundContact && Time.time - lastJumpTime > 0.15f;
        groundContact = false;
        if (isGrounded) lastGroundedTime = Time.time;
        SetFriction(isGrounded);

        Vector3 camForward = cam.forward; camForward.y = 0f; camForward.Normalize();
        Vector3 camRight = cam.right;     camRight.y = 0f;   camRight.Normalize();
        Vector3 moveDir = camForward * moveInput.y + camRight * moveInput.x;
        bool hasInput = moveDir.sqrMagnitude > 0.001f;

        Vector3 vel = rb.linearVelocity;
        Vector3 horizontal = new Vector3(vel.x, 0f, vel.z);
        float actualFlatSpeed = horizontal.magnitude;
        float accel = hasInput
            ? (isGrounded ? groundAcceleration : airAcceleration)
            : (isGrounded ? groundDeceleration : airDeceleration);
        float targetSpeed = isGrounded ? moveSpeed : moveSpeed * airSpeedMultiplier;
        horizontal = Vector3.MoveTowards(horizontal, moveDir * targetSpeed, accel * Time.fixedDeltaTime);
        vel.x = horizontal.x;
        vel.z = horizontal.z;

        bool canJump = Time.time - lastGroundedTime <= coyoteTime;
        bool wantsJump = Time.time - lastJumpPressedTime <= jumpBufferTime;
        if (canJump && wantsJump)
        {
            vel.y = Mathf.Sqrt(2f * -Physics.gravity.y * jumpHeight);
            vel.x *= airSpeedMultiplier;
            vel.z *= airSpeedMultiplier;
            lastJumpPressedTime = -10f;
            lastGroundedTime = -10f;
            lastJumpTime = Time.time;
            isGrounded = false;
            SetFriction(false);

            if (AudioHelper.Instance != null)
                AudioHelper.Instance.PlaySFX(jumpClip, jumpVolume);
        }

        if (vel.y < 0f)
            vel += Vector3.up * Physics.gravity.y * (fallGravityMultiplier - 1f) * Time.fixedDeltaTime;

        rb.linearVelocity = vel;

        bool walking = isGrounded && hasInput && actualFlatSpeed >= walkSoundMinSpeed;
        SetWalkSound(walking);

        if (hasInput)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
            rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, targetRot, turnSpeed * Time.fixedDeltaTime));
        }
    }

    private void LateUpdate()
    {
        if (visual == null) return;

        float target = isStunned ? tipTarget : 0f;
        float dt = Time.deltaTime;
        tipVelocity += (springStiffness * (target - tipAngle) - springDamping * tipVelocity) * dt;
        tipAngle += tipVelocity * dt;
        tipAngle = Mathf.Clamp(tipAngle, -15f, lyingAngle + 25f);

        Quaternion rot = Quaternion.AngleAxis(tipAngle, tipAxisLocal);
        Vector3 pivot = capsule.center + Vector3.down * (capsule.height * 0.5f);
        float lift = capsule.radius * Mathf.Sin(Mathf.Clamp(tipAngle, 0f, 90f) * Mathf.Deg2Rad);

        visual.localRotation = rot * visualBaseRot;
        visual.localPosition = pivot + rot * (visualBasePos - pivot) + Vector3.up * lift;
    }

    private void OnCollisionEnter(Collision c) => EvaluateContacts(c);
    private void OnCollisionStay(Collision c) => EvaluateContacts(c);

    private void EvaluateContacts(Collision c)
    {
        for (int i = 0; i < c.contactCount; i++)
        {
            if (c.GetContact(i).normal.y >= minGroundNormalY)
            {
                groundContact = true;
                return;
            }
        }
    }

    private void SetFriction(bool grounded)
    {
        if (grounded == usingGroundMat) return;
        usingGroundMat = grounded;
        capsule.sharedMaterial = grounded ? groundMat : airMat;
    }

    private void SetWalkSound(bool on)
    {
        if (on == walkSoundOn) return;
        walkSoundOn = on;

        if (AudioHelper.Instance == null) return;

        if (on) AudioHelper.Instance.PlayLoop(walkLoopClip, walkVolume, 0.05f);
        else    AudioHelper.Instance.StopLoop(walkLoopClip, 0.1f);
    }

    public bool ApplyKnockback(Vector3 launchVelocity, float stunDuration, float strength)
    {
        if (isStunned || Time.time < immuneUntil) return false;

        isStunned = true;
        isFalling = strength >= fallStrengthThreshold;
        lastJumpPressedTime = -10f;
        lastGroundedTime = -10f;
        moveInput = Vector2.zero;

        if (isFalling)
        {
            stunEndTime = Time.time + stunDuration;
            tipTarget = lyingAngle;
            tipVelocity = tipKick * (0.5f + Mathf.Clamp01(launchVelocity.magnitude / 20f));
        }
        else
        {
            float t = fallStrengthThreshold > 0f ? Mathf.Clamp01(strength / fallStrengthThreshold) : 1f;
            stunEndTime = Time.time + staggerTime;
            tipTarget = Mathf.Lerp(staggerAngleMin, staggerAngleMax, t);
            tipVelocity = tipKick * 0.4f;
        }

        SetWalkSound(false);
        usingGroundMat = false;
        capsule.sharedMaterial = stunMat;

        Vector3 flat = new Vector3(launchVelocity.x, 0f, launchVelocity.z);
        Vector3 dir = flat.sqrMagnitude > 0.001f ? flat.normalized : transform.forward;
        tipAxisLocal = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, dir)).normalized;

        rb.linearVelocity = launchVelocity;
        return true;
    }

    private void EndStun()
    {
        isStunned = false;
        isFalling = false;
        immuneUntil = Time.time + hitImmunityTime;
        usingGroundMat = true;
        SetFriction(false);
    }
}
