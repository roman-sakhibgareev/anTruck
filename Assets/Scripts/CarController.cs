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

    // Wheels beyond the four driven ones (6-wheel trucks): they follow a collider's pose with an offset.
    [System.Serializable]
    public class ExtraWheel
    {
        public Transform mesh;
        [Tooltip("0 front left, 1 front right, 2 rear left, 3 rear right")]
        public int source;
        public Vector3 offset;
    }
    public ExtraWheel[] extraWheels = new ExtraWheel[0];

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

    [Header("Payload (upgrade pieces, cargo)")]
    [Tooltip("Extra rest compression of a wheel per kg of payload it carries, m. WheelColliders balance any mass at their target position, so the sag is set explicitly.")]
    public float sagPerKg = 0.0003f;
    [Tooltip("Most a wheel sags under payload, m (keeps some travel before the bump stop).")]
    public float maxSag = 0.08f;
    [Tooltip("How far the payload pulls the centre of mass toward itself (1 = physical). The stock centre of mass is held artificially low for stability, so a real-sized shift makes a loaded truck flip too easily.")]
    [Range(0f, 1f)] public float payloadComInfluence = 0.5f;

    public float PayloadMass { get; private set; }
    float baseMass;
    Vector3 baseCenterOfMass;
    JointSpring[] baseSprings;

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
        CapturePayloadBase();
    }

    WheelCollider[] Wheels => new[] { frontLeft, frontRight, rearLeft, rearRight };

    void CapturePayloadBase()
    {
        if (baseSprings != null) return;
        baseMass = rb.mass;
        baseCenterOfMass = rb.centerOfMass;
        var wheels = Wheels;
        baseSprings = new JointSpring[wheels.Length];
        for (int i = 0; i < wheels.Length; i++) baseSprings[i] = wheels[i].suspensionSpring;
    }

    // Extra mass carried by the truck, one entry per source (bolted-on upgrade pieces, biomass
    // in the bed), centred at 'center' (truck-local). The truck gets heavier (slower to
    // accelerate and stop), its centre of mass moves toward the load (top-heavy in turns), and
    // every wheel sags by the share of the load it carries, so a front ram dips the nose and a
    // loaded bed squats the rear.
    public void SetPayload(string source, float mass, Vector3 center)
    {
        if (mass > 0f) payloads[source] = new Vector4(center.x, center.y, center.z, mass);
        else payloads.Remove(source);
        float total = 0f;
        Vector3 moment = Vector3.zero;
        foreach (var p in payloads.Values)
        {
            total += p.w;
            moment += new Vector3(p.x, p.y, p.z) * p.w;
        }
        ApplyPayload(total, total > 0f ? moment / total : Vector3.zero);
    }

    public float PayloadOf(string source) => payloads.TryGetValue(source, out var p) ? p.w : 0f;

    readonly System.Collections.Generic.Dictionary<string, Vector4> payloads = new System.Collections.Generic.Dictionary<string, Vector4>();

    void ApplyPayload(float mass, Vector3 center)
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        CapturePayloadBase();
        PayloadMass = mass;
        float total = baseMass + mass;
        rb.mass = total;
        Vector3 physical = (baseCenterOfMass * baseMass + center * mass) / total;
        rb.centerOfMass = Vector3.Lerp(baseCenterOfMass, physical, payloadComInfluence);

        var wheels = Wheels;
        float frontZ = (frontLeft.transform.localPosition.z + frontRight.transform.localPosition.z) * 0.5f;
        float rearZ = (rearLeft.transform.localPosition.z + rearRight.transform.localPosition.z) * 0.5f;
        float rearShare = Mathf.Abs(frontZ - rearZ) > 0.1f ? Mathf.Clamp01((frontZ - center.z) / (frontZ - rearZ)) : 0.5f;
        for (int i = 0; i < wheels.Length; i++)
        {
            var w = wheels[i];
            bool front = i < 2, right = i % 2 == 1;
            float halfTrack = Mathf.Max(0.3f, Mathf.Abs(w.transform.localPosition.x));
            float rightShare = Mathf.Clamp01(0.5f + center.x / (2f * halfTrack));
            float load = mass * (front ? 1f - rearShare : rearShare) * (right ? rightShare : 1f - rightShare);
            float sag = Mathf.Min(maxSag, load * sagPerKg);

            var spring = baseSprings[i];
            spring.targetPosition = Mathf.Clamp(spring.targetPosition + sag / Mathf.Max(0.01f, w.suspensionDistance), 0f, 0.95f);
            // Same spring on a heavier body: damp it in proportion so it doesn't bounce forever.
            spring.damper *= Mathf.Sqrt(total / baseMass);
            w.suspensionSpring = spring;
        }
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

        float power = powerMultiplier * (entity != null ? entity.SlowFactor : 1f);
        float motor = vertical * maxMotorTorque * power;
        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        if (Mathf.Abs(forwardSpeed) > maxSpeed * power && Mathf.Sign(forwardSpeed) == Mathf.Sign(vertical))
            motor = 0f;
        // Steering: the angle chases the target at a limited rate, and the reachable lock
        // shrinks with speed so full-lock turns at speed don't flick the truck over.
        float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / Mathf.Max(1f, maxSpeed * power));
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
        foreach (var extra in extraWheels)
        {
            if (extra.mesh == null) continue;
            var source = extra.source == 0 ? frontLeft : extra.source == 1 ? frontRight : extra.source == 2 ? rearLeft : rearRight;
            source.GetWorldPose(out Vector3 pos, out Quaternion rot);
            extra.mesh.SetPositionAndRotation(pos + transform.TransformVector(extra.offset), rot * Quaternion.Euler(meshAxisCorrectionEuler));
        }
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
