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
    // Flat engine torque factor while the bed is over capacity (TruckCargo): a fixed penalty, not extra mass.
    [HideInInspector] public float overloadTorque = 1f;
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
    // Tyre + rim + hub of the real truck grow with it (KrAZ-255 wheel ~250 kg): ~2.5% of the curb weight, at least WheelMass.
    static float WheelMassFor(float truckMass) => Mathf.Max(WheelMass, truckMass * 0.025f);

    public float PayloadMass { get; private set; }
    // Weight transfer (DriveTuning.pitchTransferHeight): smoothed truck-local acceleration from the tyres, m/s^2.
    Vector3 lastVelocity, tyreAccel;
    bool hasLastVelocity;
    public Vector3 TyreAcceleration => tyreAccel;
    // Model (authored) height of every wheel mesh, truck-local: a wheel is never drawn above it, so it cannot sink into
    // the fender (TruckChassis.RideGap leaves the room for the travel below it).
    readonly System.Collections.Generic.Dictionary<Transform, float> wheelRestY = new System.Collections.Generic.Dictionary<Transform, float>();
    const float WheelArchMargin = 0.01f;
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
    // The real engine of the model on the chassis (TruckSpec.redlineRpm, DRIVING.md "Per-truck engines").
    public float RedlineRpm => Profile.redline;
    public float IdleRpm => Profile.idle;
    public TruckSpec Spec => TruckSpecs.Get(chassis != null ? chassis.Current : null);
    // Absolute top speed (m/s) of any build = 151 km/h; nitro may overshoot to 173 km/h. Soft caps on the card sums are in TruckStats.
    public const float MaxSpeedMs = 42f, NitroMaxSpeedMs = 48f;
    // Extra deceleration with the pedal released, m/s^2.
    public const float CoastDecel = 0.8f;
    public float TopSpeedKmh => Profile.topSpeed * 3.6f * Mathf.Max(0.05f, powerMultiplier * cardTopSpeed * (entity != null ? entity.SlowFactor : 1f));
    public Surface SurfaceUnder(int wheel) => surfaces[wheel];
    public float SlipForward(int wheel) => slipForward[wheel];
    public float SlipSide(int wheel) => slipSide[wheel];
    public float GripOn(int wheel) => surfaceGrip[wheel];
    public bool Grounded(int wheel) => grounded[wheel];
    public DriveTuning Tuning => tuning != null ? tuning : tuning = DriveTuning.Instance;

    // Factory data of the truck model currently on the chassis, with the tuning scales applied.
    public Drivetrain.Profile Profile => Drivetrain.Profile.Of(Spec, Tuning);

    // Garage figures (GarageView): 0-60 km/h time and the top speed this build really reaches, from a quick
    // off-screen run of the same drivetrain on a flat road at full throttle (air drag + road rolling resistance,
    // payload included, trailers and wheelspin not). Cached until something that matters changes.
    public struct Performance { public float accel60, topKmh; }
    Performance perfCache;
    Vector4 perfKey = new Vector4(-1f, 0f, 0f, 0f);
    string perfSpec;
    public Performance EstimatePerformance()
    {
        var t = Tuning;
        var p = Profile;
        float radius = rearLeft != null ? rearLeft.radius : 0.5f;
        float power = Mathf.Min(powerMultiplier * cardTopSpeed, MaxSpeedMs / Mathf.Max(1f, p.topSpeed)) * Tire.topSpeedMul;
        float torqueScale = cardTorque * Tire.torqueMul * overloadTorque;
        float mass = p.mass + PayloadMass;
        var key = new Vector4(power, torqueScale, mass, radius + cardShift * 0.001f);
        if (key == perfKey && perfSpec == Spec.id) return perfCache;
        perfKey = key;
        perfSpec = Spec.id;

        var dt_ = new Drivetrain();
        float roll = t.RollOf(Surface.Road, Tire);
        dt_.LoadMass = mass;
        dt_.RollResistance = roll;
        float rise = t.throttleRise * Spec.DriveFeel.throttle;
        const float dt = 0.02f;
        float v = 0f, pedal = 0f, time = 0f, accel60 = -1f, vMax = 0f, still = 0f;
        while (time < 120f)
        {
            pedal = Mathf.MoveTowards(pedal, 1f, rise * dt);
            float omega = v / radius;
            var o = dt_.Step(dt, t, p, power, radius, pedal, false, v, omega, omega, torqueScale, cardShift);
            float force = o.wheelTorque / radius - t.airDrag * v * v - mass * 9.81f * roll * Mathf.Clamp01(v);
            v = Mathf.Max(0f, v + force / mass * dt);
            time += dt;
            if (accel60 < 0f && v >= 60f / 3.6f) accel60 = time;
            if (v > vMax + 0.01f) { vMax = v; still = 0f; }
            else if ((still += dt) > 8f) break;   // no longer gaining: that is the top speed
        }
        perfCache = new Performance { accel60 = accel60, topKmh = Mathf.Min(vMax, MaxSpeedMs) * 3.6f };
        return perfCache;
    }
    public string ModelName => Spec.name;

    public string GearLabel => drivetrain.IsNeutral ? "N" : drivetrain.Gear < 0 ? "R" : drivetrain.Gear.ToString();

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        entity = GetComponent<TruckEntity>();
        chassis = GetComponent<TruckChassis>();
        tuning = DriveTuning.Instance;
        // A heavier wheel (tyre + rim + brake) spins up less abruptly under torque: calmer wheelspin.
        foreach (var w in Wheels) w.mass = Mathf.Max(w.mass, WheelMass);
        // Heavy trucks put 25-30 kN on a wheel: at one step per physics frame the tyre friction overshoots and the wheel
        // speed flips sign every step (the 6x6s showed "БУКСУЕТ" at 20-40 km/h on dry road). Substeps keep it stable.
        frontLeft.ConfigureVehicleSubsteps(5f, 12, 15);
        rb.angularDamping = Mathf.Max(rb.angularDamping, 0.6f);
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        CaptureFriction();
        CapturePayloadBase();
        ApplyPayload(0f, Vector3.zero);
        CaptureWheelRest();
    }

    // Every chassis variant's wheels still stand where the model put them (nothing has moved them yet).
    void CaptureWheelRest()
    {
        if (chassis == null) return;
        foreach (var v in chassis.variants)
        {
            foreach (var m in v.wheelMeshes)
                if (m != null) wheelRestY[m] = transform.InverseTransformPoint(m.position).y;
            foreach (var e in v.extras)
                if (e.mesh != null) wheelRestY[e.mesh] = transform.InverseTransformPoint(e.mesh.position).y;
        }
    }

    // Model height of a wheel mesh, truck-local (false when unknown).
    public bool WheelRestY(Transform mesh, out float y) => wheelRestY.TryGetValue(mesh, out y);

    Vector3 ClampToArch(Transform mesh, Vector3 world)
    {
        if (!wheelRestY.TryGetValue(mesh, out float rest)) return world;
        Vector3 local = transform.InverseTransformPoint(world);
        if (local.y <= rest - WheelArchMargin) return world;
        local.y = rest - WheelArchMargin;
        return transform.TransformPoint(local);
    }

    // Weight transfer. centerOfMassY sits below the tyre contacts (anti-flip), so the tyre forces alone pitch the body
    // the wrong way: nose up under braking, down under throttle. Add the torque those forces would make about a centre
    // of mass 'pitchTransferHeight' higher (and 'rollTransferHeight' for cornering): braking now dives the nose onto
    // the front springs, throttle squats the rear, a turn leans the body out. The tyre force comes from the measured
    // acceleration minus gravity (truck-local x / z only); spikes (a crash, a ram) are clipped.
    void ApplyWeightTransfer(DriveTuning t, float dt)
    {
        Vector3 v = rb.linearVelocity;
        if (!hasLastVelocity || rb.isKinematic || dt <= 0f)
        {
            lastVelocity = v;
            hasLastVelocity = true;
            tyreAccel = Vector3.zero;
            return;
        }
        Vector3 accel = (v - lastVelocity) / dt - Physics.gravity;
        lastVelocity = v;
        // Measured in the ground plane (not the body frame): a body tilted on its springs alone must read zero.
        int onGround = 0;
        Vector3 normal = Vector3.zero;
        var wheels = Wheels;
        for (int i = 0; i < 4; i++)
            if (wheels[i].GetGroundHit(out WheelHit hit)) { onGround++; normal += hit.normal; }
        Vector3 a = Vector3.zero;
        Vector3 fwd = transform.forward, side = transform.right;
        if (onGround > 0)
        {
            normal.Normalize();
            fwd = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
            side = Vector3.Cross(normal, fwd);
            a = new Vector3(Vector3.Dot(accel, side), 0f, Vector3.Dot(accel, fwd));
        }
        const float MaxAccel = 12f;   // ~1.2 g: harder than any tyre pulls, so the rest is a collision
        a.x = Mathf.Clamp(a.x, -MaxAccel, MaxAccel);
        a.z = Mathf.Clamp(a.z, -MaxAccel, MaxAccel);
        a.y = 0f;
        tyreAccel = Vector3.Lerp(tyreAccel, a, 1f - Mathf.Exp(-dt * 12f));
        float share = onGround / 4f;
        // Torque of the tyre force F (at the contacts) about a centre of mass raised by h: (-up * h) x F.
        // Pitch: -h * Fz about right (braking, Fz < 0, tips the nose down). Roll: h * Fx about forward (leans out).
        float m = rb.mass * share;
        Vector3 torque = side * (-t.pitchTransferHeight * m * tyreAccel.z)
                       + fwd * (t.rollTransferHeight * m * tyreAccel.x);
        rb.AddTorque(torque, ForceMode.Force);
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
        foreach (var w in wheels) w.mass = WheelMassFor(baseMass) + Tire.massAdd;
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
        foreach (var w in Wheels) if (w != null) w.mass = WheelMassFor(Profile.mass) + Tire.massAdd;
        // Tracks (TRACKED_WHEELS.md): the track units weigh the truck down (and so raise the ram / crush mass).
        SetPayload("tracks", Tire.bodyMass, new Vector3(0f, 0.35f, 0f));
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

    float frontDriveShare;     // share of the drive torque on the front colliders (0 = rear drive, 0.5 = 4x4 / tracks, 1/3 = 6x6)
    bool rearTandem;           // three axles: the rear colliders stand for a tandem, more rubber on the ground
    // Traction of a rear tandem over a single rear axle (two pairs of tyres share the load and dig in).
    const float TandemForwardGrip = 1.2f;
    // Tracks: ground contact is probed along the whole belt (the hull's flat track boxes carry the weight on slopes and
    // bumps while the four road wheel colliders hang in the air), not through the wheel colliders.
    const int BeltProbesPerSide = 5;
    readonly RaycastHit[] beltHits = new RaycastHit[8];
    float lastThrust;
    int beltTouch;             // probes that found ground, 0..2*BeltProbesPerSide
    Vector3 beltNormal = Vector3.up;
    float beltGrip = 1f;
    PhysicsMaterial trackSlick;
    bool trackSlickOn;
    float trackPivot;          // tracks: 0..1, how much the tracks are counter-rotating (wheel brakes let go)
    float trackSideMul = 1f;   // tracks: sideways grip eased while pivoting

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
            float tandem = rearTandem && i >= 2 ? TandemForwardGrip : 1f;
            forward.stiffness = Mathf.Max(0.05f, forward.stiffness * gripStat * dmgGrip * t.gripForward * surfaceGrip[i] * tandem);
            var sideways = baseSidewaysFriction;
            float axle = i >= 2 ? Mathf.Lerp(t.rearSideGripBias, t.handbrakeRearGrip, handbrakeBlend) * (1f + 0.25f * stabilityActive * (1f - handbrakeBlend)) : 1f;
            sideways.stiffness = Mathf.Max(0.05f, sideways.stiffness * gripStat * dmgGrip * t.gripSideways * surfaceGrip[i] * axle * trackSideMul);
            w.forwardFriction = forward;
            w.sidewaysFriction = sideways;
        }
    }

    // Tracks: probe the ground under both belts (ray down from above the belt, own colliders skipped).
    void ProbeBelts(DriveTuning t)
    {
        beltTouch = 0;
        Vector3 nSum = Vector3.zero;
        float gSum = 0f;
        float lift = 0.9f, reach = lift + 0.4f;
        float x = rearLeft.transform.localPosition.x;
        for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k < BeltProbesPerSide; k++)
            {
                float z = Mathf.Lerp(-3.4f, 3.4f, k / (BeltProbesPerSide - 1f));
                Vector3 from = transform.TransformPoint(new Vector3(side * Mathf.Abs(x), lift, z));
                int n = Physics.RaycastNonAlloc(from, -transform.up, beltHits, reach, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                RaycastHit pick = default;
                for (int i = 0; i < n; i++)
                {
                    var h = beltHits[i];
                    if (h.collider == null || h.collider.transform.IsChildOf(transform) || h.distance >= best) continue;
                    best = h.distance; pick = h;
                }
                if (best == float.MaxValue) continue;
                beltTouch++;
                nSum += pick.normal;
                gSum += t.GripOf(Surfaces.At(pick.point), Tire);
            }
        beltNormal = beltTouch > 0 ? nSum.normalized : Vector3.up;
        beltGrip = beltTouch > 0 ? gSum / beltTouch : 1f;
        // The belts slide over the ground: the flat hull boxes must not add their own dry friction on top.
        if (!trackSlickOn)
        {
            if (trackSlick == null)
            {
                trackSlick = new PhysicsMaterial("TrackSlick") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            }
            foreach (var c in GetComponentsInChildren<Collider>(true)) if (!(c is WheelCollider)) c.sharedMaterial = trackSlick;
            trackSlickOn = true;
        }
    }

    void FixedUpdate()
    {
        var t = Tuning;
        float dt = Time.fixedDeltaTime;
        var profile = Profile;
        var spec = Spec;
        frontDriveShare = Tire.yawRate > 0f ? 0.5f : spec.allWheelDrive ? (spec.axles >= 3 ? 1f / 3f : 0.5f) : 0f;
        rearTandem = spec.axles >= 3;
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
        // Hard cap on the gearing's top speed whatever the cards / engine / garage stack up (DRIVING_FIXES.md).
        power = Mathf.Min(power, MaxSpeedMs / Mathf.Max(1f, Profile.topSpeed));
        power *= Tire.topSpeedMul;   // tracks: lower top speed on every surface
        // Nitro: 'power' is the gearing's top speed and the torque curve squared, so x1.3 = 30% more at the wheels.
        nitroBlend = Mathf.MoveTowards(nitroBlend, nitro ? 1f : 0f, dt / 0.4f);
        if (nitroBlend > 0f) power *= 1f + (SkillInfo.NitroPower - 1f) * nitroBlend;
        power = Mathf.Min(power, NitroMaxSpeedMs / Mathf.Max(1f, Profile.topSpeed));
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
        // Releasing the pedal is fast (at least 10/s): no lingering drive torque tail that grows with the power cards.
        var feel = spec.DriveFeel;   // truck character: diesel lag, steering weight (DRIVING.md "Truck character")
        float pedalRate = throttle > pedalPosition ? t.throttleRise * feel.throttle : (throttle <= 0.01f ? Mathf.Max(t.throttleFall, 10f) : t.throttleFall);
        throttle = Mathf.MoveTowards(pedalPosition, throttle, pedalRate * dt);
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
        // What the driver is hauling and over what ground: he picks gears by it (Drivetrain.Decide).
        float hauled = rb.mass;
        if (entity != null && entity.Trailers != null && entity.Trailers.Count > 0)
            hauled += (entity.Trailers.IsHeavy ? TruckTrailers.MassOf(TruckTrailers.Kind.Heavy) : entity.Trailers.Count * TruckTrailers.MassOf(TruckTrailers.Kind.Small)) * t.trailerMassScale;
        drivetrain.LoadMass = hauled;
        drivetrain.RollResistance = (t.RollOf(surfaces[2], Tire) + t.RollOf(surfaces[3], Tire)) * 0.5f;
        var drive = drivetrain.Step(dt, t, profile, power, radius, throttle, reverse, forwardSpeed, drivenOmega, groundOmega, cardTorque * Tire.torqueMul * overloadTorque, cardShift, Mathf.Clamp(transform.forward.y, -1f, 1f));

        float motor = drive.wheelTorque * 0.5f;
        // Traction control: the more the driven wheels spin past the grip, the more the engine is cut.
        float spin = Mathf.Max(Mathf.Abs(slipForward[2]), Mathf.Abs(slipForward[3]));
        if (frontDriveShare > 0f) spin = Mathf.Max(spin, Mathf.Abs(slipForward[0]), Mathf.Abs(slipForward[1]));
        // Loose ground (dirt, grass, field) or heavy rain: a weaker cut, so the drive wheels can keep spinning while rolling.
        float rain = WeatherSystem.Instance != null ? WeatherSystem.Instance.Rain : 0f;
        float tc = t.tractionControl * (surfaces[2] != Surface.Road || rain > 0.5f ? looseTractionControl : 1f);
        motor *= Mathf.Lerp(1f, Mathf.Clamp01(1f - (spin - 0.45f) * 2.5f) * 0.65f + 0.35f * Mathf.Clamp01(1f - (spin - 0.45f)), tc);
        if (throttle <= 0.01f) motor = 0f;   // a released pedal never drives
        float cap = profile.topSpeed * power * 1.03f;
        if (!nitro && nitroBlend <= 0f && Mathf.Abs(forwardSpeed) > cap && Mathf.Sign(forwardSpeed) == Mathf.Sign(motor)) motor = 0f;
        if (crawl && Mathf.Abs(forwardSpeed) > crawlSpeedKmh / 3.6f && Mathf.Sign(forwardSpeed) == Mathf.Sign(motor)) motor = 0f;

        // Steering: the angle chases the target at a limited rate, and the reachable lock
        // shrinks with speed so full-lock turns at speed don't flick the truck over.
        // Judged against the stock top speed at most: cards that raise the top speed must not widen the lock at the same speed.
        float speedFactor = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / Mathf.Max(1f, profile.topSpeed * Mathf.Min(power, 1f)));
        float lockAtSpeed = Mathf.Lerp(t.maxSteerAngle, t.maxSteerAngle * t.highSpeedSteerFraction, speedFactor);
        if (t.gripLimitedSteer) lockAtSpeed = Mathf.Min(lockAtSpeed, GripLimitedLock(t, Mathf.Abs(forwardSpeed)));
        // Gun trailers: a train turns wider (TRAILERS.md).
        if (entity != null && entity.Trailers != null && entity.Trailers.Count > 0)
            lockAtSpeed *= Mathf.Max(0.5f, 1f - t.trailerSteerPenalty * (entity.Trailers.IsHeavy ? 2 : entity.Trailers.Count));   // the heavy trailer steers like two
        lockAtSpeed *= Tire.steerMul * feel.steerLock;
        if (Tire.yawRate > 0f) lockAtSpeed = 0f;   // tracks turn by yaw (below), not by steering the road wheels
        float targetSteer = horizontal * lockAtSpeed;
        float rate = (Mathf.Approximately(horizontal, 0f) ? t.steerReturnRate : t.steerRate) * feel.steerRate;
        currentSteer = Mathf.MoveTowards(currentSteer, targetSteer, rate * dt);
        frontLeft.steerAngle = currentSteer;
        frontRight.steerAngle = currentSteer;
        // Tracks, skid steer: the front wheels stay straight and the hull is yawed directly. At a crawl the tracks
        // counter-rotate (pivot turn on the spot, even with the pedal released); with speed the turn becomes a gentle
        // arc, as when the inner track slows down. Sideways grip is eased while pivoting so the hull can swing round.
        trackSideMul = 1f;
        trackPivot = 0f;
        if (Tire.yawRate > 0f)
        {
            frontLeft.steerAngle = frontRight.steerAngle = 0f;
            ProbeBelts(t);
            int down = (grounded[0] ? 1 : 0) + (grounded[1] ? 1 : 0) + (grounded[2] ? 1 : 0) + (grounded[3] ? 1 : 0);
            if (beltTouch >= 3) down = 4;
            float fast = Mathf.Clamp01(Mathf.Abs(forwardSpeed) / 10f);
            trackPivot = Mathf.Abs(horizontal) * (1f - fast);
            trackSideMul = Mathf.Lerp(1f, 0.05f, trackPivot);
            if (down >= 3 && !Mathf.Approximately(horizontal, 0f))
            {
                float turnRate = Tire.yawRate * Mathf.Deg2Rad * Mathf.Lerp(1f, 0.4f, fast);
                float wanted = horizontal * turnRate * (forwardSpeed < -1f ? -1f : 1f);
                float yaw = Vector3.Dot(rb.angularVelocity, transform.up);
                // AddTorque is swallowed by the wheel colliders at a standstill (the hull never yaws), so the yaw rate is set directly.
                float newYaw = Mathf.MoveTowards(yaw, wanted, 25f * dt);
                rb.angularVelocity += transform.up * (newYaw - yaw);
            }
        }

        else if (trackSlickOn)
        {
            foreach (var c in GetComponentsInChildren<Collider>(true)) if (!(c is WheelCollider)) c.sharedMaterial = null;
            trackSlickOn = false;
        }

        handbrakeBlend = Mathf.MoveTowards(handbrakeBlend, handbrakeNow && Tire.yawRate <= 0f ? 1f : 0f, dt * 8f);   // tracks do not drift: Space brakes
        ApplyFriction(t, dt);

        // 4x4 / 6x6 (and tracks) drive the front colliders too: the four colliders stand for every axle, so a 6x6
        // sends a third to the front and two thirds to the rear pair (the tandem). Rear-drive trucks keep it all at the back.
        float frontMotor = motor * frontDriveShare;
        float rearMotor = motor * (1f - frontDriveShare);
        if (Tire.yawRate > 0f)
        {
            // Tracks: the drive does not go through the four road wheel colliders (they spin in soft ground, on mounds or
            // when the hull is propped on debris). The whole drive torque pushes the hull as a force at the ground contact,
            // limited by a track grip (weight x ground grip, a long belt keeps most of it down on any single contact).
            lastThrust = 0f;
            if (beltTouch > 0 && Mathf.Abs(motor) > 0f)
            {
                float mu = Mathf.Max(0.8f, beltGrip) * gripStat * DamageGrip;
                float limit = rb.mass * 9.81f * mu * Mathf.Lerp(0.6f, 1f, beltTouch / (2f * BeltProbesPerSide));
                float thrust = Mathf.Clamp(motor * 2f / radius, -limit, limit);
                // Along the ground, not the hull: on a slope the belts push up the slope.
                Vector3 dir = Vector3.ProjectOnPlane(transform.forward, beltNormal);
                if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
                rb.AddForce(dir.normalized * thrust, ForceMode.Force);
                lastThrust = thrust;
            }
            // A wheel collider that gets no drive torque at a standstill locks the hull in place (PhysX "sticky" tyre friction).
            // The drive is the hull force above; this token torque (negligible, 1 Nm) only keeps the wheels out of that lock.
            frontMotor = rearMotor = motor != 0f ? Mathf.Sign(motor) : 0f;
        }
        if (Tire.yawRate > 0f && beltTouch > 0)
        {
            // Tracks brake as a hull force along the ground against the travel (the wheel brakes alone barely bite on the
            // frictionless hull boxes): pedal / Space up to weight x grip, a gentle drag when the pedal is released.
            Vector3 alongGround = Vector3.ProjectOnPlane(transform.forward, beltNormal).normalized;
            float vAlong = Vector3.Dot(rb.linearVelocity, alongGround);
            float want = Mathf.Max(service, handbrakeNow ? 1f : 0f);
            if (!inputEnabled) want = 1f;
            else if (want <= 0.01f && throttle <= 0.01f) want = 0.25f;   // coasting: engine drag + belt friction
            if (want > 0.01f && Mathf.Abs(vAlong) > 0.02f)
            {
                float mu = Mathf.Max(0.8f, beltGrip) * gripStat * DamageGrip;
                float f = Mathf.Min(rb.mass * 9.81f * mu * want, rb.mass * Mathf.Abs(vAlong) / dt);
                rb.AddForce(-Mathf.Sign(vAlong) * alongGround * f, ForceMode.Force);
            }
        }
        rearLeft.motorTorque = rearMotor;
        rearRight.motorTorque = rearMotor;
        frontLeft.motorTorque = frontMotor;
        frontRight.motorTorque = frontMotor;

        // Brakes: service on all wheels, handbrake on the rear, engine braking on the driven axle,
        // and a light hold so a parked truck does not roll down a slope.
        float brakeAll = !inputEnabled ? t.brakeTorque : service * t.brakeTorque;
        float hold = throttle <= 0.01f && service <= 0.01f && !handbrakeNow ? t.holdBrakeTorque * Mathf.Clamp01(1.5f - Mathf.Abs(forwardSpeed)) * (1f - trackPivot) : 0f;
        // Space also bites with the front axle a little, so it still stops the truck, not only slides it.
        float front = brakeAll + hold + (handbrakeNow ? t.brakeTorque * 0.5f : 0f);
        float rear = brakeAll + hold + (handbrakeNow ? t.handbrakeTorque : 0f) + drive.engineBrake * Mathf.Clamp(power * cardTorque, 1f, 3f) * (1f - trackPivot) * (Tire.yawRate > 0f && throttle > 0.01f ? 0f : 1f);   // tracks: the wheels carry no motor torque now, so engine braking must not lock them under the pedal
        frontLeft.brakeTorque = front;
        frontRight.brakeTorque = front;
        rearLeft.brakeTorque = rear;
        rearRight.brakeTorque = rear;

        ApplyAntiRoll(t, frontLeft, frontRight);
        ApplyAntiRoll(t, rearLeft, rearRight);
        rb.AddForce(-transform.up * (t.downforcePerSpeed * Mathf.Abs(forwardSpeed)));
        ApplyResistance(t);
        // Closed throttle always slows the truck: a fixed coast-down on top of drag / engine braking.
        if (inputEnabled && throttle <= 0.01f && grounded[2] && grounded[3] && Mathf.Abs(forwardSpeed) > 2f)
            rb.AddForce(-transform.forward * (Mathf.Sign(forwardSpeed) * CoastDecel * rb.mass), ForceMode.Force);
        ApplyStability(t, dt, forwardSpeed);
        ApplyWeightTransfer(t, dt);

        for (int i = 0; i < 4; i++) StampTrack(i, t);
        for (int i = frontDriveShare > 0f ? 0 : 2; i < 4; i++) EmitWheelSpin(i);
        EmitExhaust();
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
            extra.mesh.SetPositionAndRotation(ClampToArch(extra.mesh, pos + transform.TransformVector(extra.offset)), rot * Quaternion.Euler(meshAxisCorrectionEuler));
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

    // Spinning drive wheels (stuck, towing a load, launching on loose ground) throw smoke on the road and dust and dirt
    // chips off the ground, so the player sees the truck is slipping.
    [Header("Wheel spin effect")]
    [Tooltip("Longitudinal slip above which a driven wheel counts as spinning.")]
    public float wheelSpinSlip = 0.55f;
    [Tooltip("Share of the traction control left on loose ground / in heavy rain (1 = same as road).")]
    [Range(0f, 1f)] public float looseTractionControl = 0.4f;
    [Tooltip("Ground speed (m/s) above which the wheelspin effect stops.")]
    public float wheelSpinMaxSpeed = 18f;
    readonly float[] nextSpinFx = new float[4];

    void EmitWheelSpin(int i)
    {
        if (Time.time < nextSpinFx[i] || !grounded[i] || throttleNow < 0.4f) return;
        float slip = Mathf.Abs(slipForward[i]);
        if (slip < wheelSpinSlip || Mathf.Abs(ForwardSpeed) > wheelSpinMaxSpeed) return;
        if (!Wheels[i].GetGroundHit(out WheelHit hit)) return;
        float k = Mathf.Clamp01((slip - wheelSpinSlip) / 0.8f);
        nextSpinFx[i] = Time.time + Mathf.Lerp(0.14f, 0.05f, k);
        // Each ground throws its own stuff (DRIVING.md "Wheelspin effects"); rain turns dust into mud spray.
        float wet = WeatherSystem.Instance != null ? WeatherSystem.Instance.Rain : 0f;
        Vector3 back = -transform.forward * (slipForward[i] >= 0f ? 1f : -1f);
        Vector3 at = hit.point + Vector3.up * 0.2f + back * 0.4f;
        Vector3 fling = back * Mathf.Lerp(3f, 6f, k) + Vector3.up * 2f;
        switch (surfaces[i])
        {
            case Surface.Road:
                // Burning rubber: thick pale-grey smoke that hangs and rolls up; in the rain only a thin wet haze.
                ImpactFx.Puff(at, Mathf.Lerp(1.1f, 2.2f, k) * Mathf.Lerp(1f, 0.6f, wet), Color.Lerp(new Color(0.86f, 0.86f, 0.88f), new Color(0.7f, 0.72f, 0.75f), wet),
                    1 + (int)(k * 2f), 0.9f, 1.4f, 2.6f);
                break;
            case Surface.Dirt:
                // Dry dirt road: a brown dust cloud and gravel; wet: dark mud flung back, little dust.
                ImpactFx.Puff(at, Mathf.Lerp(1f, 2f, k) * Mathf.Lerp(1f, 0.4f, wet), new Color(0.55f, 0.43f, 0.3f), 1 + (int)(k * 2f * (1f - wet)), 1.3f, 0.8f, 1.6f);
                ImpactFx.Spray(hit.point + Vector3.up * 0.1f, fling, 1.2f, Color.Lerp(new Color(0.42f, 0.34f, 0.26f), new Color(0.2f, 0.15f, 0.1f), wet), 3 + (int)(k * 4f), 0.07f);
                break;
            case Surface.Grass:
                // Grass: hardly any dust, torn green clippings and dark earth clods.
                ImpactFx.Puff(at, Mathf.Lerp(0.6f, 1.1f, k), new Color(0.48f, 0.5f, 0.34f), 1, 0.8f, 0.5f, 0.9f);
                ImpactFx.Spray(hit.point + Vector3.up * 0.1f, fling, 1.4f, new Color(0.3f, 0.5f, 0.18f), 3 + (int)(k * 3f), 0.06f);
                ImpactFx.Spray(hit.point + Vector3.up * 0.1f, fling * 0.8f, 1f, new Color(0.22f, 0.16f, 0.1f), 1 + (int)(k * 2f), 0.09f);
                break;
            default:
                // Ploughed field: a heavy, low cloud of light soil and big clods; wet: a spray of mud.
                ImpactFx.Puff(at, Mathf.Lerp(1.4f, 2.6f, k) * Mathf.Lerp(1f, 0.4f, wet), new Color(0.66f, 0.55f, 0.36f), 2 + (int)(k * 2f * (1f - wet)), 0.6f, 1f, 2f);
                ImpactFx.Spray(hit.point + Vector3.up * 0.1f, fling, 1.3f, Color.Lerp(new Color(0.4f, 0.3f, 0.2f), new Color(0.18f, 0.13f, 0.08f), wet), 4 + (int)(k * 5f), 0.1f);
                break;
        }
    }

    // Exhaust: a thin puff from the pipe, darker and thicker when the pedal goes down (diesels smoke more),
    // faster with the revs. The pipe sits under the cab's left rear corner (no socket in the models yet).
    float nextExhaust;

    void EmitExhaust()
    {
        if (!inputEnabled || OutOfFuel || Time.time < nextExhaust || entity != null && !entity.IsAlive) return;
        var spec = Spec;
        float rpm01 = Mathf.Clamp01((Rpm - IdleRpm) / Mathf.Max(1f, RedlineRpm - IdleRpm));
        nextExhaust = Time.time + Mathf.Lerp(0.35f, 0.12f, rpm01);
        float load = throttleNow;
        float soot = spec.diesel ? Mathf.Lerp(0.25f, 0.85f, load) : Mathf.Lerp(0.1f, 0.35f, load);
        Color c = Color.Lerp(new Color(0.75f, 0.76f, 0.78f), new Color(0.12f, 0.12f, 0.12f), soot);
        // The tailpipe tip is a marker in the truck model (TRUCK_UNDERSIDE.md); old models fall back to a point under the cab.
        var tip = chassis != null ? chassis.Marker("ExhaustTip") : null;
        Vector3 pipe = tip != null ? tip.position : transform.TransformPoint(new Vector3(-spec.halfWidth + 0.25f, 0.45f, spec.cabRear - 0.2f));
        ImpactFx.Puff(pipe, Mathf.Lerp(0.25f, 0.6f, Mathf.Max(load, rpm01)), c, 1, 0.8f, 0.6f, 1.2f + soot);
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
        float markWidth = Tire.markWidthMul;
        if (markWidth > 1f && surfaces[i] != Surface.Road) heavy = true;   // tracks: always the wide dark rut off the road
        if (tracks.AddSegment(lastMark[i], hit.point, hit.normal, surfaces[i], heavy, markWidth)) lastMark[i] = hit.point;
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
        mesh.position = ClampToArch(mesh, pos);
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
             + $" surf {surfaces[2]}/{surfaces[3]} slipF {slipForward[2]:0.00}/{slipForward[3]:0.00} slipS {slipSide[0]:0.00}/{slipSide[2]:0.00} mass {rb.mass:0} tire T{Tire.tier} grip {surfaceGrip[0]:0.00}/{surfaceGrip[2]:0.00} yaw {Vector3.Dot(rb.angularVelocity, transform.up):0.00} esc {stabilityActive:0.00}" + (Tire.yawRate > 0f ? $" belt {beltTouch} thrust {lastThrust:0} wheels {(grounded[0]?1:0)}{(grounded[1]?1:0)}{(grounded[2]?1:0)}{(grounded[3]?1:0)} wbrake {rearLeft.brakeTorque:0}/{frontLeft.brakeTorque:0}" : "");
    }
}
