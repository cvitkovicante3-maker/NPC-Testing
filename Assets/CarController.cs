using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    [Header("Enter / Exit")]
    [Tooltip("Optional empty child placed next to the driver's door.")]
    public Transform exitPoint;

    [Header("Driving")]
    public float acceleration = 25f;
    public float maxSpeed = 25f;
    public float turnSpeed = 90f;     // degrees per second
    public float sidewaysGrip = 8f;   // higher = less drifting
    public float brakeStrength = 20f;

    public bool IsDriving { get; private set; }

    private Rigidbody rb;
    private float throttle;
    private float steer;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.centerOfMass = new Vector3(0f, -0.5f, 0f);
    }

    /// <summary>Called by the player script when F is pressed.</summary>
    public void SetDriving(bool driving)
    {
        IsDriving = driving;
        throttle = 0f;
        steer = 0f;
    }

    private void Update()
    {
        throttle = 0f;
        steer = 0f;
        if (!IsDriving) return;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
        }

        Gamepad pad = Gamepad.current;
        if (pad != null)
        {
            Vector2 stick = pad.leftStick.ReadValue();
            if (Mathf.Abs(stick.y) > 0.1f) throttle = stick.y;
            if (Mathf.Abs(stick.x) > 0.1f) steer = stick.x;
        }
    }

    private void FixedUpdate()
    {
        Vector3 vel = rb.linearVelocity;   // rb.velocity on older Unity versions
        float forwardSpeed = Vector3.Dot(vel, transform.forward);

        if (IsDriving)
        {
            if (Mathf.Abs(forwardSpeed) < maxSpeed)
                rb.AddForce(transform.forward * throttle * acceleration, ForceMode.Acceleration);

            float speedFactor = Mathf.Clamp(forwardSpeed / 5f, -1f, 1f);
            float turn = steer * turnSpeed * speedFactor * Time.fixedDeltaTime;
            rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, turn, 0f));
        }

        // roll to a stop when there is no throttle (also when parked)
        if (Mathf.Approximately(throttle, 0f))
            rb.AddForce(-transform.forward * Mathf.Sign(forwardSpeed) * brakeStrength * Mathf.Min(1f, Mathf.Abs(forwardSpeed)),
                        ForceMode.Acceleration);

        // no sideways sliding
        Vector3 sideways = Vector3.Project(vel, transform.right);
        rb.AddForce(-sideways * sidewaysGrip, ForceMode.Acceleration);
    }
}