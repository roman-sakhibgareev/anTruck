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
        rb.centerOfMass = new Vector3(0f, -0.5f, 0f);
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
        float steer = horizontal * maxSteerAngle;
        float brakeForce = brake || !inputEnabled ? brakeTorque : vertical == 0f ? idleBrakeTorque : 0f;

        frontLeft.steerAngle = steer;
        frontRight.steerAngle = steer;

        rearLeft.motorTorque = motor;
        rearRight.motorTorque = motor;

        frontLeft.brakeTorque = brakeForce;
        frontRight.brakeTorque = brakeForce;
        rearLeft.brakeTorque = brakeForce;
        rearRight.brakeTorque = brakeForce;

        UpdateWheelVisual(frontLeft, frontLeftMesh);
        UpdateWheelVisual(frontRight, frontRightMesh);
        UpdateWheelVisual(rearLeft, rearLeftMesh);
        UpdateWheelVisual(rearRight, rearRightMesh);
    }

    void UpdateWheelVisual(WheelCollider col, Transform mesh)
    {
        if (mesh == null) return;
        col.GetWorldPose(out Vector3 pos, out Quaternion rot);
        mesh.position = pos;
        mesh.rotation = rot * Quaternion.Euler(meshAxisCorrectionEuler);
    }
}
