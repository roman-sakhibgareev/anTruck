using UnityEngine;

// Drives the wheel colliders from the truck's TruckCommands (filled by its input source —
// the local keyboard, the debug autopilot, later the network). Never reads input devices.
public class CarController : MonoBehaviour
{
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider rearLeft;
    public WheelCollider rearRight;

    // Pivots sitting exactly at each wheel mesh's true geometric center (imported
    // models are often not pivot-centered, so a plain empty at the mesh's rendered
    // center is used as the thing the script actually moves/rotates each frame).
    public Transform frontLeftMesh;
    public Transform frontRightMesh;
    public Transform rearLeftMesh;
    public Transform rearRightMesh;

    // Extra rest-pose rotation applied on top of WheelCollider.GetWorldPose(), for
    // meshes whose axle doesn't already lie along local X at identity rotation.
    public Vector3 meshAxisCorrectionEuler = Vector3.zero;

    public float maxMotorTorque = 1500f;
    public float maxSteerAngle = 30f;
    public float brakeTorque = 3000f;
    [Tooltip("Engine braking with no throttle: keeps the truck from rolling down slopes.")]
    public float idleBrakeTorque = 700f;
    [Tooltip("Top speed in m/s before speed upgrades.")]
    public float maxSpeed = 22f;

    [Header("Handling")]
    [Tooltip("Steering speed toward the target angle, deg/s.")]
    public float steerRate = 60f;
    [Tooltip("Steering speed when the wheel is released, deg/s.")]
    public float steerReturnRate = 100f;
    [Tooltip("Fraction of max steer angle still available at top speed.")]
    [Range(0.1f, 1f)] public float highSpeedSteerFraction = 0.3f;
    [Tooltip("Anti-roll bar stiffness (N per unit of normalised suspension travel difference).")]
    public float antiRollForce = 9000f;
    [Tooltip("Extra downward force per m/s of speed.")]
    public float downforcePerSpeed = 40f;

    float currentSteer;

    // Scales both motor torque and top speed; driven by the truck's Speed stat.
    [HideInInspector] public float powerMultiplier = 1f;
    // Off while the truck is dead or the garage window is open: no throttle, brakes on.
    [HideInInspector] public bool inputEnabled = true;

    Rigidbody rb;
    TruckEntity entity;
    WheelFrictionCurve baseForwardFriction;
    WheelFrictionCurve baseSidewaysFriction;
    bool frictionCaptured;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        entity = GetComponent<TruckEntity>();
        rb.centerOfMass = new Vector3(0f, -0.7f, 0f);
        rb.angularDamping = Mathf.Max(rb.angularDamping, 0.6f);
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        CaptureFriction();
    }

    void CaptureFriction()
    {
        if (frictionCaptured) return;
        frictionCaptured = true;
        baseForwardFriction = frontLeft.forwardFriction;
        baseSidewaysFriction = frontLeft.sidewaysFriction;
    }

    // Grip stat: scales tyre friction stiffness of all wheels.
    public void SetGrip(float grip)
    {
        CaptureFriction();
        var forward = baseForwardFriction;
        forward.stiffness *= grip;
        var sideways = baseSidewaysFriction;
        sideways.stiffness *= grip;
        foreach (var wheel in new[] { frontLeft, frontRight, rearLeft, rearRight })
        {
            wheel.forwardFriction = forward;
            wheel.sidewaysFriction = sideways;
        }
    }

    void FixedUpdate()
    {
        var commands = entity != null && inputEnabled ? entity.Commands : default;
        float vertical = Mathf.Clamp(commands.throttle, -1f, 1f);
        float horizontal = Mathf.Clamp(commands.steer, -1f, 1f);
        bool brake = commands.brake;

        float motor = vertical * maxMotorTorque * powerMultiplier;
        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        if (Mathf.Abs(forwardSpeed) > maxSpeed * powerMultiplier && Mathf.Sign(forwardSpeed) == Mathf.Sign(vertical))
            motor = 0f;
        // Steering: the angle chases the target at a limited rate, and the reachable lock
        // shrinks with speed so full-lock turns at speed don't flick the truck over.
        float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / Mathf.Max(1f, maxSpeed * powerMultiplier));
        float lockAtSpeed = Mathf.Lerp(maxSteerAngle, maxSteerAngle * highSpeedSteerFraction, speedFactor);
        float targetSteer = horizontal * lockAtSpeed;
        float rate = Mathf.Approximately(horizontal, 0f) ? steerReturnRate : steerRate;
        currentSteer = Mathf.MoveTowards(currentSteer, targetSteer, rate * Time.fixedDeltaTime);
        float steer = currentSteer;
        float brakeForce = brake || !inputEnabled ? brakeTorque : vertical == 0f ? idleBrakeTorque : 0f;

        frontLeft.steerAngle = steer;
        frontRight.steerAngle = steer;

        rearLeft.motorTorque = motor;
        rearRight.motorTorque = motor;

        frontLeft.brakeTorque = brakeForce;
        frontRight.brakeTorque = brakeForce;
        rearLeft.brakeTorque = brakeForce;
        rearRight.brakeTorque = brakeForce;

        ApplyAntiRoll(frontLeft, frontRight);
        ApplyAntiRoll(rearLeft, rearRight);
        rb.AddForce(-transform.up * (downforcePerSpeed * Mathf.Abs(forwardSpeed)));

        UpdateWheelVisual(frontLeft, frontLeftMesh);
        UpdateWheelVisual(frontRight, frontRightMesh);
        UpdateWheelVisual(rearLeft, rearLeftMesh);
        UpdateWheelVisual(rearRight, rearRightMesh);
    }

    // Anti-roll bar: the more one wheel of an axle is compressed relative to the other,
    // push the compressed side down / the extended side up.
    void ApplyAntiRoll(WheelCollider left, WheelCollider right)
    {
        float travelL = 1f, travelR = 1f;
        bool groundedL = left.GetGroundHit(out _), groundedR = right.GetGroundHit(out _);
        if (groundedL) travelL = (-left.transform.InverseTransformPoint(GroundPoint(left)).y - left.radius) / left.suspensionDistance;
        if (groundedR) travelR = (-right.transform.InverseTransformPoint(GroundPoint(right)).y - right.radius) / right.suspensionDistance;
        float force = (travelL - travelR) * antiRollForce;
        if (groundedL) rb.AddForceAtPosition(left.transform.up * -force, left.transform.position);
        if (groundedR) rb.AddForceAtPosition(right.transform.up * force, right.transform.position);
    }

    static Vector3 GroundPoint(WheelCollider w)
    {
        w.GetGroundHit(out WheelHit hit);
        return hit.point;
    }

    void UpdateWheelVisual(WheelCollider col, Transform mesh)
    {
        if (mesh == null) return;
        col.GetWorldPose(out Vector3 pos, out Quaternion rot);
        mesh.position = pos;
        mesh.rotation = rot * Quaternion.Euler(meshAxisCorrectionEuler);
    }
}
