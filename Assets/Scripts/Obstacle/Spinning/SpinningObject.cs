using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class SpinningObject : MonoBehaviour
{
    [Tooltip("Derajat per detik. Makin kecil makin pelan.")]
    [SerializeField] private float spinSpeed = 45f;

    [SerializeField] private Vector3 spinAxis = Vector3.up;

    private Rigidbody rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    private void FixedUpdate()
    {
        Quaternion delta = Quaternion.AngleAxis(spinSpeed * Time.fixedDeltaTime, spinAxis.normalized);
        rb.MoveRotation(rb.rotation * delta);
    }
}