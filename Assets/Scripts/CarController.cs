using UnityEngine;

// Drives the wheel colliders from the truck's TruckCommands (filled by its input source —
// the local keyboard, the debug autopilot, later the network). Never reads input devices.
// Engine / gearbox: Drivetrain. Handling numbers: DriveTuning (F3 panel). Grip: per wheel from
// the surface under it (Surfaces). Soft-ground marks: TyreTracks.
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

    float currentSteer;

    // Scales both motor torque and top speed; driven by the truck's Speed stat.
    [HideInInspector] public float powerMultiplier = 1f;
    // Level-up cards: engine torque (horsepower), top speed, gearbox shift speed. 1 = no cards.
    [HideInInspector] public float cardTorque = 1f, cardTopSpeed = 1f, cardShift = 1f;
    // Nitro skill (TruckSkills): +30% torque, no rev limiter and no speed cap while true.
    [HideInInspector] public bool nitro;
    float nitroBlend;   // 0..1, eases the +30% in and out so the gearing does not jump
    // Off while the truck is dead or the garage window is open: no throttle, brakes on.
    [HideInInspector] public bool inputEnabled = true;

    [Header("Payload (upgrade pieces, cargo)")]
    [Tooltip("Extra rest compression of a wheel per kg of payload it carries, m. WheelColliders balance any mass at their target position, so the sag is set explicitly.")]
    public float sagPerKg = 0.0003f;
    [Tooltip("Most a wheel sags under payload, m (keeps some travel before the bump stop).")]
    public float maxSag = 0.08f;
    [Tooltip("How far the payload pulls the centre of mass toward itself (1 = physical). The stock centre of mass is held artificially low for stability, so a real-sized shift makes a loaded truck flip too easily.")]
    [Range(0f, 1f)] public float payloadComInfluence = 0.5f;

    // The springs in the scene were authored for a truck of this mass; a heavier / lighter bare truck scales them.
    const float SpringReferenceMass = 3500f;
    const float WheelMass = 120f;

    public float PayloadMass { get; private set; }
    Vector3 payloadCenter;
    JointSpring[] baseSprings;
    float appliedMass = -1f, appliedComY = float.NaN;

    Rigidbody rb;
    TruckEntity entity;
    TruckChassis chassis;
    WheelFrictionCurve baseForwardFriction;
    WheelFrictionCurve baseSidewaysFriction;
    bool frictionCaptured;
    float gripStat = 1f;

    readonly Drivetrain drivetrain = new Drivetrain();
    DriveTuning tuning;

    // Per wheel (FL, FR, RL, RR) state read back from the colliders.
    readonly Surface[] surfaces = { Surface.Grass, Surface.Grass, Surface.Grass, Surface.Grass };
    readonly float[] surfaceGrip = { 1f, 1f, 1f, 1f };
    readonly float[] slipForward = new float[4];
    readonly float[] slipSide = new float[4];
    readonly bool[] grounded = new bool[4];
    readonly Vector3[] lastMark = new Vector3[4];
    readonly bool[] hasMark = new bool[4];
    float handbrakeBlend, pedalPosition, brakePedal, steerPedal, wheelOmega;
    float throttleNow, brakeNow;
    bool handbrakeNow;

    // ----- Telemetry (HUD, tuning panel, tests) -----
    public float ForwardSpeed { get; private set; }
    public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
    public float Rpm => drivetrain.Rpm;
    public int Gear => drivetrain.Gear;
    public bool IsNeutral => drivetrain.IsNeutral;
    public bool Shifting => drivetrain.Shifting;
    public float ShiftProgress => drivetrain.ShiftProgress;
    public bool RevLimiter => drivetrain.Limiting;
    public float Throttle => throttleNow;
    public float Brake => brakeNow;
    public bool Handbrake => handbrakeNow;
    // Empty tank: the truck crawls (see crawlSpeedKmh), no fuel is burnt.
    [Tooltip("Out of fuel: the truck still creeps forward / back at up to this speed, km/h.")]
    public float crawlSpeedKmh = 4f;
    [Tooltip("Out of fuel: pedal travel allowed while crawling (0-1).")]
    public float crawlThrottle = 0.35f;
    public bool OutOfFuel => entity != null && entity.Fuel != null && entity.Fuel.IsEmpty;
    public float RedlineRpm => Tuning.redlineRpm;
    public float TopSpeedKmh => Profile.topSpeed * 3.6f * Mathf.Max(0.05f, powerMultiplier * cardTopSpeed * (entity != null ? entity.SlowFactor : 1f));
    public Surface SurfaceUnder(int wheel) => surfaces[wheel];
    public float SlipForward(int wheel) => slipForward[wheel];
    public float SlipSide(int wheel) => slipSide[wheel];
    public float GripOn(int wheel) => surfaceGrip[wheel];
    public bool Grounded(int wheel) => grounded[wheel];
    public DriveTuning Tuning => tuning != null ? tuning : tuning = DriveTuning.Instance;

    // Factory data of the truck model currently on the chassis, with the tuning scales applied.
    public Drivetrain.Profile Profile => Drivetrain.Profile.Of(TruckSpecs.Get(chassis != null ? chassis.Current : null), Tuning);
    public string ModelName => TruckSpecs.Get(chassis != null ? chassis.Current : null).name;

    public string GearLabel => drivetrain.IsNeutral ? "N" : drivetrain.Gear < 0 ? "R" : drivetrain.Gear.ToString();

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        entity = GetComponent<TruckEntity>();
        chassis = GetComponent<TruckChassis>();
        tuning = DriveTuning.Instance;
        // A heavier wheel (tyre + rim + brake) spins up less abruptly under torque: calmer wheelspin.
        foreach (var w in Wheels) w.mass = Mathf.Max(w.mass, WheelMass);
        rb.angularDamping = Mathf.Max(rb.angularDamping, 0.6f);
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        CaptureFriction();
        CapturePayloadBase();
        ApplyPayload(0f, Vector3.zero);
    }

    void Start()
    {
        var terrain = FindAnyObjectByType<Terrain>();
        if (terrain != null) StartCoroutine(Surfaces.Build(terrain));
    }

    WheelCollider[] Wheels => new[] { frontLeft, frontRight, rearLeft, rearRight };

    void CapturePayloadBase()
    {
        if (baseSprings != null) return;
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
        var t = Tuning;
        PayloadMass = mass;
        payloadCenter = center;
        float baseMass = Profile.mass;
        appliedMass = baseMass;
        appliedComY = t.centerOfMassY;

        float total = baseMass + mass;
        rb.mass = total;
        Vector3 baseCom = new Vector3(0f, t.centerOfMassY, 0f);
        Vector3 physical = (baseCom * baseMass + center * mass) / total;
        rb.centerOfMass = Vector3.Lerp(baseCom, physical, payloadComInfluence);

        var wheels = Wheels;
        float massRatio = baseMass / SpringReferenceMass;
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

            // A heavier bare truck gets stiffer springs so it keeps its ride height.
            var spring = baseSprings[i];
            spring.spring *= massRatio;
            spring.damper *= massRatio;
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

    // Installed tire (garage Wheels slot): soft-ground mastery, wet grip, slide recovery, mass, road top speed.
    public TireProfile Tire { get; private set; } = TireProfile.None;

    public void SetTire(TireProfile tire)
    {
        Tire = tire ?? TireProfile.None;
        foreach (var w in Wheels) if (w != null) w.mass = WheelMass + Tire.massAdd;
    }

    // Grip stat: scales tyre friction stiffness of all wheels (applied every step with the surface).
    public void SetGrip(float grip)
    {
        CaptureFriction();
        gripStat = grip;
    }

    // Tyre friction of every wheel: the Grip stat, the tuning, the surface under the wheel, and the
    // handbrake (rear wheels lose side grip, so the tail slides).
    // Body damage (TRUCK_DAMAGE.md): mild power and grip penalty, 1 when undamaged.
    float DamagePower => entity != null && entity.Damage != null ? entity.Damage.PowerFactor : 1f;
    float DamageGrip => entity != null && entity.Damage != null ? entity.Damage.GripFactor : 1f;

    void ApplyFriction(DriveTuning t, float dt)
    {
        var tire = Tire;
        float dmgGrip = DamageGrip;
        var wheels = Wheels;
        for (int i = 0; i < 4; i++)
        {
            var w = wheels[i];
            if (w.GetGroundHit(out WheelHit hit))
            {
                grounded[i] = true;
                surfaces[i] = Surfaces.At(hit.point);
                slipForward[i] = hit.forwardSlip;
                slipSide[i] = hit.sidewaysSlip;
            }
            else
            {
                grounded[i] = false;
                slipForward[i] = slipSide[i] = 0f;
            }
            surfaceGrip[i] = Mathf.MoveTowards(surfaceGrip[i], t.GripOf(surfaces[i], tire), dt * 4f * tire.easeMul);

            var forward = baseForwardFriction;
            forward.stiffness = Mathf.Max(0.05f, forward.stiffness * gripStat * dmgGrip * t.gripForward * surfaceGrip[i]);
            var sideways = baseSidewaysFriction;
            float axle = i >= 2 ? Mathf.Lerp(t.rearSideGripBias, t.handbrakeRearGrip, handbrakeBlend) * (1f + 0.25f * stabilityActive * (1f - handbrakeBlend)) : 1f;
            sideways.stiffness = Mathf.Max(0.05f, sideways.stiffness * gripStat * dmgGrip * t.gripSideways * surfaceGrip[i] * axle);
            w.forwardFriction = forward;
            w.sidewaysFriction = sideways;
        }
    }

    void FixedUpdate()
    {
        var t = Tuning;
        float dt = Time.fixedDeltaTime;
        var profile = Profile;
        if (!Mathf.Approximately(appliedMass, profile.mass) || !Mathf.Approximately(appliedComY, t.centerOfMassY))
            ApplyPayload(PayloadMass, payloadCenter);

        var commands = entity != null && inputEnabled ? entity.Commands : default;
        float pedal = Mathf.Clamp(commands.throttle, -1f, 1f);
        float horizontal = Mathf.Clamp(commands.steer, -1f, 1f);
        handbrakeNow = commands.brake && inputEnabled;

        // 'power' sets the gearing's top speed (and the torque curve); the cards scale the top speed and the torque on top.
        float power = powerMultiplier * cardTopSpeed * (entity != null ? entity.SlowFactor : 1f) * DamagePower;
        if (Tire.roadSpeedMul != 1f)
        {
            int onRoad = (grounded[2] && surfaces[2] == Surface.Road ? 1 : 0) + (grounded[3] && surfaces[3] == Surface.Road ? 1 : 0);
            power *= Mathf.Lerp(1f, Tire.roadSpeedMul, onRoad * 0.5f);
        }
        // Nitro: 'power' is the gearing's top speed and the torque curve squared, so x1.3 = 30% more at the wheels.
        nitroBlend = Mathf.MoveTowards(nitroBlend, nitro ? 1f : 0f, dt / 0.4f);
        if (nitroBlend > 0f) power *= 1f + (SkillInfo.NitroPower - 1f) * nitroBlend;
        float forwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
        ForwardSpeed = forwardSpeed;

        // Pedals: pushing against the direction of travel brakes; from a standstill it drives.
        float throttle = 0f, service = 0f;
        bool reverse = drivetrain.Gear < 0 && pedal == 0f;
        if (pedal > 0.01f)
        {
            if (forwardSpeed < -1f) service = pedal;
            else throttle = pedal;
            reverse = false;
        }
        else if (pedal < -0.01f)
        {
            if (forwardSpeed > 1f) service = -pedal;
            else
            {
                throttle = -pedal;
                reverse = true;
            }
        }
        // Empty tank: no real engine, the truck only crawls (a push by hand / the last fumes). Steering and brakes work as usual.
        bool crawl = inputEnabled && OutOfFuel;
        if (!inputEnabled) throttle = 0f;
        else if (crawl) throttle = Mathf.Min(throttle, crawlThrottle);
        // Pedals and the wheel are not instant (DriveTuning pedal feel).
        throttle = Mathf.MoveTowards(pedalPosition, throttle, (throttle > pedalPosition ? t.throttleRise : t.throttleFall) * dt);
        pedalPosition = throttle;
        throttleNow = throttle;
        service = Mathf.MoveTowards(brakePedal, service, (service > brakePedal ? t.brakeRise : t.brakeFall) * dt);
        brakePedal = service;
        brakeNow = service;
        horizontal = Mathf.MoveTowards(steerPedal, horizontal, (Mathf.Abs(horizontal) > Mathf.Abs(steerPedal) ? t.steerInputRise : t.steerInputFall) * dt);
        steerPedal = horizontal;

        // The wheels' own speed drives the engine; a stalled / airborne axle just reads what it has.
        // Wheel speed, low-passed (the tyre model rings a little); never below what the road speed implies,
        // so wheelspin flares the revs but a hopping wheel does not confuse the gearbox.
        float radius = rearLeft.radius;
        float wheelNow = (Mathf.Abs(rearLeft.rpm) + Mathf.Abs(rearRight.rpm)) * 0.5f * Mathf.PI / 30f;
        wheelOmega = Mathf.Lerp(wheelOmega, wheelNow, 1f - Mathf.Exp(-dt / 0.15f));
        float groundOmega = Mathf.Abs(forwardSpeed) / radius;
        float drivenOmega = Mathf.Max(groundOmega, wheelOmega);
        drivetrain.NoLimiter = nitro || nitroBlend > 0f;
        var drive = drivetrain.Step(dt, t, profile, power, radius, throttle, reverse, forwardSpeed, drivenOmega, groundOmega, cardTorque, cardShift);

        float motor = drive.wheelTorque * 0.5f;
        // Traction control: the more the driven wheels spin past the grip, the more the engine is cut.
        float spin = Mathf.Max(Mathf.Abs(slipForward[2]), Mathf.Abs(slipForward[3]));
        motor *= Mathf.Lerp(1f, Mathf.Clamp01(1f - (spin - 0.45f) * 2.5f) * 0.65f + 0.35f * Mathf.Clamp01(1f - (spin - 0.45f)), t.tractionControl);
        float cap = profile.topSpeed * power * 1.03f;
        if (!nitro && nitroBlend <= 0f && Mathf.Abs(forwardSpeed) > cap && Mathf.Sign(forwardSpeed) == Mathf.Sign(motor)) motor = 0f;
        if (crawl && Mathf.Abs(forwardSpeed) > crawlSpeedKmh / 3.6f && Mathf.Sign(forwardSpeed) == Mathf.Sign(motor)) motor = 0f;

        // Steering: the angle chases the target at a limited rate, and the reachable lock
        // shrinks with speed so full-lock turns at speed don't flick the truck over.
        float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / Mathf.Max(1f, profile.topSpeed * power));
        float lockAtSpeed = Mathf.Lerp(t.maxSteerAngle, t.maxSteerAngle * t.highSpeedSteerFraction, speedFactor);
        if (t.gripLimitedSteer) lockAtSpeed = Mathf.Min(lockAtSpeed, GripLimitedLock(t, Mathf.Abs(forwardSpeed)));
        // Gun trailers: a train turns wider (TRAILERS.md).
        if (entity != null && entity.Trailers != null && entity.Trailers.Count > 0)
            lockAtSpeed *= Mathf.Max(0.5f, 1f - t.trailerSteerPenalty * entity.Trailers.Count);
        float targetSteer = horizontal * lockAtSpeed;
        float rate = Mathf.Approximately(horizontal, 0f) ? t.steerReturnRate : t.steerRate;
        currentSteer = Mathf.MoveTowards(currentSteer, targetSteer, rate * dt);
        frontLeft.steerAngle = currentSteer;
        frontRight.steerAngle = currentSteer;

        handbrakeBlend = Mathf.MoveTowards(handbrakeBlend, handbrakeNow ? 1f : 0f, dt * 8f);
        ApplyFriction(t, dt);

        rearLeft.motorTorque = motor;
        rearRight.motorTorque = motor;
        frontLeft.motorTorque = 0f;
        frontRight.motorTorque = 0f;

        // Brakes: service on all wheels, handbrake on the rear, engine braking on the driven axle,
        // and a light hold so a parked truck does not roll down a slope.
        float brakeAll = !inputEnabled ? t.brakeTorque : service * t.brakeTorque;
        float hold = throttle <= 0.01f && service <= 0.01f && !handbrakeNow ? t.holdBrakeTorque * Mathf.Clamp01(1.5f - Mathf.Abs(forwardSpeed)) : 0f;
        // Space also bites with the front axle a little, so it still stops the truck, not only slides it.
        float front = brakeAll + hold + (handbrakeNow ? t.brakeTorque * 0.5f : 0f);
        float rear = brakeAll + hold + (handbrakeNow ? t.handbrakeTorque : 0f) + drive.engineBrake;
        frontLeft.brakeTorque = front;
        frontRight.brakeTorque = front;
        rearLeft.brakeTorque = rear;
        rearRight.brakeTorque = rear;

        ApplyAntiRoll(t, frontLeft, frontRight);
        ApplyAntiRoll(t, rearLeft, rearRight);
        rb.AddForce(-transform.up * (t.downforcePerSpeed * Mathf.Abs(forwardSpeed)));
        ApplyResistance(t);
        ApplyStability(t, dt, forwardSpeed);

        for (int i = 0; i < 4; i++) StampTrack(i, t);
        if (LogDrive && ++logStep % 5 == 0)
        {
            driveLog.Add($"{Time.time:0.0}s {SpeedKmh:0.0}km/h g{GearLabel} rpm{Rpm:0} thr{throttle:0.0} motor{motor:0} brk{front:0}/{rear:0} slipF{slipForward[2]:0.00} slipS{slipSide[2]:0.00} {(Shifting ? "S" : "")}{(RevLimiter ? "L" : "")}");
            if (driveLog.Count > 400) driveLog.RemoveAt(0);
        }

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

    float Wheelbase()
    {
        float frontZ = (frontLeft.transform.localPosition.z + frontRight.transform.localPosition.z) * 0.5f;
        float rearZ = (rearLeft.transform.localPosition.z + rearRight.transform.localPosition.z) * 0.5f;
        return Mathf.Max(1.5f, Mathf.Abs(frontZ - rearZ));
    }

    // The steering lock the front tyres can actually hold at this speed: tan(angle) = wheelbase * lateral accel / v^2.
    // Never below minLockFraction of the full lock, so the truck still turns at speed.
    float GripLimitedLock(DriveTuning t, float speed)
    {
        float grip = (surfaceGrip[0] + surfaceGrip[1]) * 0.5f * gripStat;
        float lateral = Mathf.Max(0.5f, t.steerLateralG * 9.81f * grip);
        float limit = Mathf.Atan(Wheelbase() * lateral / Mathf.Max(1f, speed * speed)) * Mathf.Rad2Deg;
        return Mathf.Max(limit, t.maxSteerAngle * t.minLockFraction);
    }

    // ESC-like layer. Yaw that outruns what the steering asks for, a body that slides sideways past the
    // slip limit, or any spin above the hard cap is pushed back, so a fast turn drifts wide instead of
    // spinning the truck round. Off on the handbrake (drifts), in the air and at crawling speed.
    void ApplyStability(DriveTuning t, float dt, float forwardSpeed)
    {
        stabilityActive = 0f;
        int contact = 0;
        for (int i = 0; i < 4; i++) if (grounded[i]) contact++;
        if (contact < 2) return;

        Vector3 up = transform.up;
        float yaw = Vector3.Dot(rb.angularVelocity, up);
        float speed = Mathf.Abs(forwardSpeed);
        float fade = Mathf.Clamp01((speed - 4f) / 4f) * (1f - handbrakeBlend);
        float accel = 0f;

        if (t.stabilityStrength > 0f && fade > 0f)
        {
            Vector3 local = transform.InverseTransformDirection(rb.linearVelocity);
            float slip = Mathf.Atan2(local.x, Mathf.Max(0.1f, Mathf.Abs(local.z)));
            float limit = t.slipAngleLimitDeg * Mathf.Deg2Rad;
            float slipExcess = Mathf.Max(0f, Mathf.Abs(slip) - limit);
            // Turn the nose toward where the truck is actually going.
            if (slipExcess > 0f) accel += Mathf.Sign(slip) * Mathf.Sign(forwardSpeed) * slipExcess * 14f;

            // Expected turning rate from the steering angle (bicycle model); extra rotation is damped.
            float expected = forwardSpeed * Mathf.Tan(currentSteer * Mathf.Deg2Rad) / Wheelbase();
            float excess = yaw - expected;
            float tolerance = 0.6f;
            if (Mathf.Abs(excess) > tolerance && Mathf.Sign(excess) == Mathf.Sign(yaw))
                accel -= Mathf.Sign(excess) * (Mathf.Abs(excess) - tolerance) * 6f;

            accel *= t.stabilityStrength * fade;
            if (Mathf.Abs(accel) > 0.01f) stabilityActive = Mathf.Clamp01(Mathf.Abs(accel) / 3f);
        }

        // Hard cap of the turning rate, soft above 85%, a bit looser for deliberate handbrake drifts.
        float cap = t.maxYawRate * (1f + 0.5f * handbrakeBlend);
        float soft = cap * 0.85f;
        if (Mathf.Abs(yaw) > soft) accel -= Mathf.Sign(yaw) * (Mathf.Abs(yaw) - soft) * 25f;

        if (accel != 0f) rb.AddTorque(up * accel, ForceMode.Acceleration);
        yaw = Vector3.Dot(rb.angularVelocity, up);
        if (Mathf.Abs(yaw) > cap) rb.angularVelocity += up * (Mathf.Sign(yaw) * cap - yaw);
    }

    float stabilityActive;
    public float StabilityActive => stabilityActive;

    // Air drag and the rolling resistance of the ground (soft ground drags: fields most).
    void ApplyResistance(DriveTuning t)
    {
        Vector3 v = rb.linearVelocity;
        float speed = v.magnitude;
        if (speed < 0.05f) return;
        float roll = 0f;
        int n = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!grounded[i]) continue;
            roll += t.RollOf(surfaces[i], Tire);
            n++;
        }
        float resistance = t.airDrag * speed * speed;
        if (n > 0) resistance += rb.mass * 9.81f * (roll / n) * Mathf.Clamp01(speed);
        rb.AddForce(-v / speed * resistance);
    }

    // Lays a segment of track behind a wheel (dark ruts in soft ground, a faint trace on the road).
    void StampTrack(int i, DriveTuning t)
    {
        var tracks = TyreTracks.Instance;
        if (tracks == null) return;
        var wheel = Wheels[i];
        if (!grounded[i] || Mathf.Abs(ForwardSpeed) < 0.4f || !wheel.GetGroundHit(out WheelHit hit))
        {
            hasMark[i] = false;
            return;
        }
        bool heavy = Mathf.Abs(hit.forwardSlip) > 0.45f || Mathf.Abs(hit.sidewaysSlip) > 0.4f;
        if (!hasMark[i])
        {
            lastMark[i] = hit.point;
            hasMark[i] = true;
            return;
        }
        if (tracks.AddSegment(lastMark[i], hit.point, hit.normal, surfaces[i], heavy)) lastMark[i] = hit.point;
    }

    // Anti-roll bar: the more one wheel of an axle is compressed relative to the other,
    // push the compressed side down / the extended side up.
    void ApplyAntiRoll(DriveTuning t, WheelCollider left, WheelCollider right)
    {
        float travelL = 1f, travelR = 1f;
        bool groundedL = left.GetGroundHit(out _), groundedR = right.GetGroundHit(out _);
        if (groundedL) travelL = (-left.transform.InverseTransformPoint(GroundPoint(left)).y - left.radius) / left.suspensionDistance;
        if (groundedR) travelR = (-right.transform.InverseTransformPoint(GroundPoint(right)).y - right.radius) / right.suspensionDistance;
        float force = (travelL - travelR) * t.antiRollForce * (rb.mass - PayloadMass) / SpringReferenceMass;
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

    // Test aid: with LogDrive on, every 5th physics step is written to driveLog (CLI eval reads it).
    public static bool LogDrive;
    public readonly System.Collections.Generic.List<string> driveLog = new System.Collections.Generic.List<string>();
    int logStep;

    // One line for tests and the tuning panel.
    public string Report()
    {
        return $"{ModelName} {SpeedKmh:0}/{TopSpeedKmh:0} km/h gear {GearLabel} rpm {Rpm:0} thr {throttleNow:0.0} brk {brakeNow:0.0}{(handbrakeNow ? " HB" : "")}{(Shifting ? " shift" : "")}{(RevLimiter ? " LIM" : "")}"
             + $" surf {surfaces[2]}/{surfaces[3]} slipF {slipForward[2]:0.00}/{slipForward[3]:0.00} slipS {slipSide[0]:0.00}/{slipSide[2]:0.00} mass {rb.mass:0} tire T{Tire.tier} grip {surfaceGrip[0]:0.00}/{surfaceGrip[2]:0.00} yaw {Vector3.Dot(rb.angularVelocity, transform.up):0.00} esc {stabilityActive:0.00}";
    }
}
