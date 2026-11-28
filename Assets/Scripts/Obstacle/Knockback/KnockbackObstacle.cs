using System.Collections;
using UnityEngine;

public class KnockbackObstacle : MonoBehaviour
{
    public enum DirectionMode
    {
        AwayFromObstacle,
        SurfaceVelocity,
        ObstacleForward
    }

    [SerializeField] private DirectionMode mode = DirectionMode.SurfaceVelocity;
    [SerializeField] private float fixedKnockSpeed = 10f;
    [SerializeField] private float velocityTransfer = 1.2f;
    [SerializeField] private float minKnockSpeed = 5f;
    [SerializeField] private float maxKnockSpeed = 18f;
    [SerializeField] private float upRatio = 0.25f;
    [SerializeField] private float minStun = 0.8f;
    [SerializeField] private float maxStun = 1.6f;

    [Header("Delay Knockback")]
    [Tooltip("Jeda (detik) antara trigger dan fungsi knockback berjalan. Default = 1 detik.")]
    [SerializeField] private float knockbackDelay = 1f;

    private Vector3 lastPos;
    private Quaternion lastRot;
    private Vector3 linearVel;
    private Vector3 angularVel;

    private void Start()
    {
        lastPos = transform.position;
        lastRot = transform.rotation;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        linearVel = (transform.position - lastPos) / dt;

        Quaternion delta = transform.rotation * Quaternion.Inverse(lastRot);
        delta.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        angularVel = axis * (angle * Mathf.Deg2Rad / dt);

        lastPos = transform.position;
        lastRot = transform.rotation;
    }

    private void OnCollisionEnter(Collision c)
    {
        Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : c.transform.position;
        StartCoroutine(HitWithDelay(c.collider, point));
    }

    private void OnTriggerEnter(Collider other)
    {
        StartCoroutine(HitWithDelay(other, other.ClosestPoint(transform.position)));
    }

    /// <summary>
    /// Menunda eksekusi knockback sesuai knockbackDelay.
    /// Animasi / efek visual boleh diputar sebelum menunggu ini selesai.
    /// </summary>
    private IEnumerator HitWithDelay(Collider col, Vector3 point)
    {
        yield return new WaitForSeconds(knockbackDelay);
        TryHit(col, point);
    }

    private void TryHit(Collider col, Vector3 point)
    {
        var player = col.GetComponentInParent<PlayerController>();
        if (player == null) return;

        Vector3 playerPos = player.transform.position;
        Vector3 playerVel = col.attachedRigidbody != null ? col.attachedRigidbody.linearVelocity : Vector3.zero;

        Vector3 dir;
        float speed;

        switch (mode)
        {
            case DirectionMode.SurfaceVelocity:
                Vector3 surfaceVel = linearVel + Vector3.Cross(angularVel, point - transform.position);
                Vector3 relative = surfaceVel - playerVel;
                relative.y = 0f;
                dir = relative;
                speed = Mathf.Clamp(relative.magnitude * velocityTransfer, minKnockSpeed, maxKnockSpeed);
                break;
            case DirectionMode.ObstacleForward:
                dir = transform.forward;
                speed = fixedKnockSpeed;
                break;
            default:
                dir = playerPos - transform.position;
                speed = fixedKnockSpeed;
                break;
        }

        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f)
        {
            dir = playerPos - transform.position;
            dir.y = 0f;
        }
        dir.Normalize();

        float strength = Mathf.InverseLerp(minKnockSpeed, maxKnockSpeed, speed);
        float stun = Mathf.Lerp(minStun, maxStun, strength);
        Vector3 launch = dir * speed + Vector3.up * (speed * upRatio);
        if (player.ApplyKnockback(launch, stun, strength))
            player.GetComponent<ChickenCarrier>()?.DropChicken();
    }
}