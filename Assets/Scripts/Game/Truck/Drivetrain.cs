using UnityEngine;

// Engine + automatic gearbox of the truck. Pure logic (no scene access): CarController feeds it
// the pedals and the rear wheels' speed every physics step and applies the torque it returns.
//
//  - A manual gearbox worked by an imaginary driver (DRIVING.md "Manual gearbox driver", 2026-11-12).
//  - Clutch engaged: the engine speed IS the driven wheels' speed through the gear (no lag), so the needle climbs
//    exactly as the truck gains speed, wheelspin flares the revs and a locked wheel drops them. Below the launch
//    revs the clutch slips instead (pulling away, or a gear too tall for the speed).
//  - A shift is a clutch sequence: lift + clutch in, neutral (the engine is free: revs fall for an upshift, the
//    driver blips them up for a downshift), the lever goes in, clutch out (revs pulled to the new gear, torque
//    eases back).
//  - The governor fades the torque out around the redline (no fuel-cut banging): held at the redline the truck
//    just keeps its speed, which is how a gear is held on a climb.
//  - The driver shifts up near the redline only into a gear that can still pull the load (grade, ground, weight),
//    drops straight to the gear that fits when the engine lugs or cannot hold the speed, kicks down when floored
//    at low revs, and pulls away in 2nd when the truck is light enough.
//  - Gear ratios come from the speed each gear reaches at the redline (DriveTuning), scaled by the
//    truck's speed stat; engine torque is scaled so the wheel torque grows with that stat too.
public class Drivetrain
{
    // Torque as a fraction of the peak over rpm / redline (DRIVING.md "Truck character").
    // Petrol: weak at the bottom, peaks high, wants revs. Diesel: pulls hard from idle, flat, falls at the governor.
    static readonly float[] CurveX = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
    static readonly float[] PetrolY = { 0.38f, 0.68f, 0.93f, 1f, 0.9f, 0.62f };
    static readonly float[] DieselY = { 0.72f, 0.92f, 1f, 0.98f, 0.88f, 0.6f };

    const float TransmissionEfficiency = 0.92f;
    // Shift phases as shares of the shift time: clutch going in (torque fades), neutral, lever in (the gear number
    // changes), clutch coming out (revs pulled to the new gear, torque eases in).
    const float ClutchInEnd = 0.2f, LeverIn = 0.5f, ClutchOutStart = 0.6f;
    // Share of the torque at the moment the clutch is fully out; the rest returns over TorqueReturn seconds.
    const float TorqueAtEngage = 0.7f, TorqueReturn = 0.2f;
    // The driver stays in a gear at least this long after a shift (the governor holds the revs meanwhile).
    const float MinTimeInGear = 0.45f;
    // The governor fades the torque from full to nothing over this band around the redline (share of the redline).
    const float GovernorFrom = 0.98f, GovernorTo = 1.02f;
    // Engine + flywheel + clutch inertia, kg m^2 per Nm of (game) engine torque: a ZIL-130 V8 is about 1 kg m^2.
    // Spinning it up eats most of the pull in the low gears, which is why they do not snap past in an instant.
    const float InertiaPerTorque = 0.0011f;
    // Pulling away in a gear above 1st needs at least this much wheel force to spare, N per kg hauled. With hysteresis.
    const float TallLaunchSurplus = 5f;

    // 1..N forward, -1 reverse. Neutral is only a display state (see IsNeutral).
    public static int DebugLockGear;   // tests: > 0 keeps the forward gear fixed (0 = automatic)
    public int Gear { get; private set; } = 1;
    public float Rpm { get; private set; }
    public bool Shifting => shiftTimer > 0f;
    // 0 at the start of a shift, 1 at its end (0 when not shifting): the engine sound dips in step with it.
    public float ShiftProgress => shiftTimer > 0f ? 1f - shiftTimer / Mathf.Max(0.01f, shiftDuration) : 0f;
    // The governor is holding the engine at the redline.
    public bool Limiting { get; private set; }
    // Nitro skill: no governor.
    public bool NoLimiter { get; set; }
    public bool IsNeutral { get; private set; }
    public int GearCount { get; private set; } = 5;
    // What the driver feels he is hauling: total mass (truck + payload, kg; 0 = the bare truck) and the rolling
    // resistance of the ground under the wheels (share of the weight; < 0 = road). Set by CarController before Step.
    public float LoadMass { get; set; }
    public float RollResistance { get; set; } = -1f;

    float clock;                       // own time: the same logic runs off-screen (garage figures), where Time.time stands still
    float shiftTimer, sinceShift = 10f, noUpshiftUntil;
    int shiftTo;
    float accel, lastSpeed, curSlope, curTorqueScale = 1f, curSpeed, curPower = 1f, curRadius = 0.5f;
    int launchGear = 1;
    float shiftDuration = 0.3f;

    public static float TorqueFraction(float rpmFraction, bool diesel)
    {
        var curveY = diesel ? DieselY : PetrolY;
        rpmFraction = Mathf.Clamp01(rpmFraction);
        for (int i = 1; i < CurveX.Length; i++)
            if (rpmFraction <= CurveX[i])
                return Mathf.Lerp(curveY[i - 1], curveY[i], Mathf.InverseLerp(CurveX[i - 1], CurveX[i], rpmFraction));
        return curveY[curveY.Length - 1];
    }

    // The truck's own torque curve (ENGINE_SPECS.md), sampled at CurveSamples even steps of rpm / redline. Built from the
    // factory data: rises to the peak at torqueRpm (a diesel almost flat, a petrol steeply), falls to peak / backup at the rated-power rpm (backup = peak torque over
    // the torque at rated power), then falls to the governor / redline. It is then scaled so its mean over the driving range
    // (30..100% rpm) equals the generic petrol / diesel curve: the real data moves *where* an engine pulls (the GAZ-AA and the
    // diesels low, the GAZ V8 high), not how fast the truck is overall (that stays power-to-weight, see Profile).
    public const int CurveSamples = 21;

    public static float[] CurveOf(TruckSpec spec)
    {
        if (spec.torqueCurve != null) return spec.torqueCurve;
        var y = new float[CurveSamples];
        float redline = spec.redlineRpm > 0f ? spec.redlineRpm : ReferenceRpmFallback;
        bool real = spec.torqueNm > 0f && spec.torqueRpm > 0f && spec.ratedRpm > 0f && spec.powerHp > 0f;
        float xp = real ? Mathf.Clamp(spec.torqueRpm / redline, 0.25f, 0.8f) : 0.5f;
        float xr = real ? Mathf.Clamp(spec.ratedRpm / redline, xp + 0.1f, 0.98f) : 0.9f;
        float backup = real ? Mathf.Clamp(spec.torqueNm / (spec.powerHp * 735.5f / (spec.ratedRpm * Mathf.PI / 30f)), 1.02f, 1.6f) : 1.15f;
        float atRated = 1f / backup;
        float start = spec.diesel ? 0.70f : 0.40f;
        float end = atRated * (spec.diesel ? 0.65f : 0.8f);   // a diesel's governor cuts harder than a petrol falls off
        float sumNew = 0f, sumOld = 0f;
        for (int i = 0; i < CurveSamples; i++)
        {
            float x = i / (float)(CurveSamples - 1);
            float v;
            if (!real) v = TorqueFraction(x, spec.diesel);
            else if (x <= xp) { float t = 1f - x / xp; v = start + (1f - start) * (1f - (spec.diesel ? t * t * t : t * t)); }   // a diesel is flatter below the peak
            else if (x <= xr) { float t = (x - xp) / (xr - xp); v = Mathf.Lerp(1f, atRated, t * t); }
            else v = Mathf.Lerp(atRated, end, (x - xr) / (1f - xr));
            y[i] = v;
            if (x >= 0.3f) { sumNew += v; sumOld += TorqueFraction(x, spec.diesel); }
        }
        float k = real && sumNew > 0f ? sumOld / sumNew : 1f;
        for (int i = 0; i < CurveSamples; i++) y[i] *= k;
        return spec.torqueCurve = y;
    }

    const float ReferenceRpmFallback = 3800f;

    public static float Sample(float[] curve, float rpmFraction)
    {
        if (curve == null) return 1f;
        float f = Mathf.Clamp01(rpmFraction) * (curve.Length - 1);
        int i = Mathf.Min((int)f, curve.Length - 2);
        return Mathf.Lerp(curve[i], curve[i + 1], f - i);
    }

    // The engine / gearbox / weight of the truck model that is driving, from its factory data.
    public struct Profile
    {
        public float topSpeed;   // m/s at the redline in the top gear, before the Speed stat
        public float torque;     // engine torque in the game's relative units
        public float mass;       // curb weight, kg
        public int gears;
        // Per-truck engine speed (TruckSpec.redlineRpm): every rpm of DriveTuning (idle, launch, shift points, rev rate)
        // is written for a ReferenceRpm engine and scaled by rpmScale, so a 2300 rpm diesel shifts at the same share
        // of its range as a 3400 rpm petrol V8. The wheel torque does not depend on the redline (the ratios scale with it).
        public float rpmScale;
        public float redline, idle;
        // Truck character (TruckSpec.DriveFeel): torque curve, engine inertia, shift duration.
        public bool diesel;
        public float[] curve;    // Drivetrain.CurveOf(spec)
        public float revMul, shiftMul;

        // Game power is the real power times this: real trucks of the period are too sluggish to be fun.
        const float ArcadePower = 2.2f;
        public const float ReferenceRpm = 3800f;
        // Power-to-weight spread: the real trucks sit within 21-35 hp/t, which drove too much alike. The torque is
        // scaled by (hp per tonne / ReferenceHpPerTonne)^PowerSpread, so the light petrol trucks pull clearly harder
        // than the heavy 6x6 diesels (DRIVING.md "Truck character").
        const float ReferenceHpPerTonne = 28f, PowerSpread = 0.5f;

        public static Profile Of(TruckSpec spec, DriveTuning t)
        {
            float scale = spec.redlineRpm > 0f ? spec.redlineRpm / ReferenceRpm : 1f;
            float redline = t.redlineRpm * scale;
            float omega = redline * Mathf.PI / 30f;
            float hpPerTonne = spec.massKg > 0f ? spec.powerHp / (spec.massKg / 1000f) : ReferenceHpPerTonne;
            float spread = Mathf.Pow(hpPerTonne / ReferenceHpPerTonne, PowerSpread);
            var feel = spec.DriveFeel;
            return new Profile
            {
                topSpeed = spec.topSpeedKmh / 3.6f * t.topSpeedScale,
                torque = spec.powerHp * 735.5f / (omega * 0.83f) * ArcadePower * spread * t.enginePowerScale,
                mass = spec.massKg * t.massScale,
                gears = Mathf.Clamp(spec.gears, 1, MaxGears),
                rpmScale = scale,
                redline = redline,
                idle = t.idleRpm * scale,
                diesel = spec.diesel,
                curve = CurveOf(spec),
                revMul = feel.rev > 0f ? feel.rev : 1f,
                shiftMul = feel.shift > 0f ? feel.shift : 1f,
            };
        }
    }

    public const int MaxGears = 12;

    // Speed reached at the redline in each gear, as a fraction of the top speed.
    // Real truck boxes (ZIL-130 7.44/4.10/2.29/1.47/1.0, GAZ-53 6.55/3.09/1.71/1.0): a deep crawler first gear so a loaded
    // truck can climb a slope, not the old near-even steps (0.22 first) that left 1st-2nd with half the real pulling force.
    static readonly float[] Fractions4 = { 0.155f, 0.325f, 0.585f, 1f };
    static readonly float[] Fractions5 = { 0.135f, 0.245f, 0.44f, 0.68f, 1f };

    // Gearboxes with more speeds (KamAZ range splitter): even steps from a slightly deeper first gear to the top one.
    static float Fraction(int gears, int gear)
    {
        if (gears <= 4) return Fractions4[Mathf.Clamp(gear - 1, 0, 3)];
        if (gears == 5) return Fractions5[Mathf.Clamp(gear - 1, 0, 4)];
        const float first = 0.09f;   // KamAZ: low range first gear ~ 0.09 of the top speed
        return Mathf.Pow(first, (gears - Mathf.Clamp(gear, 1, gears)) / (float)(gears - 1));
    }

    // Total ratio engine → wheel of a gear (negative for reverse).
    public static float RatioOf(DriveTuning t, Profile p, int gear, float wheelRadius, float power)
    {
        float top = Mathf.Max(1f, p.topSpeed * Mathf.Max(0.05f, power));
        float omega = p.redline * Mathf.PI / 30f;
        float fraction = gear < 0 ? t.reverseSpeedFraction : Fraction(p.gears, gear);
        float ratio = omega * wheelRadius / (top * fraction);
        return gear < 0 ? -ratio : ratio;
    }

    public void Reset()
    {
        Gear = 1;
        launchGear = 1;
        Rpm = 0f;
        shiftTimer = 0f;
        sinceShift = 10f;
        noUpshiftUntil = 0f;
        wantedGear = 0;
    }

    public struct Output
    {
        public float wheelTorque;   // total at the driven wheels, Nm (negative = reverse)
        public float engineBrake;   // braking per driven wheel from the engine on a closed throttle, Nm
        public float ratio;         // current total ratio (signed)
    }

    // throttle: 0..1 in the wanted direction. reverse: the driver wants to go backwards.
    // speedAlong: signed forward speed, m/s. drivenOmega: driven wheel speed, rad/s (>= 0; above groundOmega when
    // the tyres spin): the engine turns with it. groundOmega: the wheel speed the road speed implies: what a gear
    // would give after a shift is judged on this one.
    public Output Step(float dt, DriveTuning t, Profile profile, float power, float wheelRadius, float throttle, bool reverse, float speedAlong, float drivenOmega, float groundOmega, float torqueScale = 1f, float shiftScale = 1f, float slope = 0f)
    {
        clock += dt;
        curSlope = slope; curTorqueScale = torqueScale; curSpeed = Mathf.Abs(speedAlong); curPower = power; curRadius = wheelRadius;
        GearCount = Mathf.Clamp(profile.gears, 1, MaxGears);
        if (Gear > GearCount) Gear = GearCount;   // chassis swapped from a box with more speeds
        var p = profile;
        float k = p.rpmScale > 0f ? p.rpmScale : 1f;
        float idleRpm = p.idle, redlineRpm = p.redline;
        // Close-ratio boxes (splitter) shift quicker: the shift shrinks with the number of speeds past 5.
        shiftDuration = t.shiftTime * (p.shiftMul > 0f ? p.shiftMul : 1f) / Mathf.Max(0.2f, shiftScale) * Mathf.Sqrt(5f / Mathf.Max(5, GearCount));
        if (shiftTimer <= 0f) sinceShift += dt;

        // Direction: only switch while (almost) standing still.
        // The window must reach past CarController's pedal rule (a pedal against the travel direction only drives below
        // 1 m/s the other way): with 0.8 here, the 0.8..1 m/s band applied throttle in the old gear, so a truck that had
        // been reversing was pushed backwards by the forward pedal and stayed at reverse speed. Rolling back faster than
        // the window (a slope) is braked by the service brake until it slows into it.
        const float standing = 1.3f;
        if (reverse && Gear > 0 && speedAlong < standing) { Gear = -1; shiftTimer = 0f; }
        else if (!reverse && Gear < 0 && speedAlong > -standing) { Gear = 1; shiftTimer = 0f; }

        // Smoothed road acceleration: a truck that is not gaining speed with the pedal down is overloaded in this gear.
        accel = Mathf.Lerp(accel, (speedAlong - lastSpeed) / Mathf.Max(0.0001f, dt), 1f - Mathf.Exp(-dt / 0.4f));
        lastSpeed = speedAlong;

        // Standing (or rolling back): the driver has the pull-away gear in, whatever he was in before.
        if (Gear > 0 && !reverse && speedAlong < 0.6f)
        {
            Gear = PickLaunchGear(t, p);
            shiftTimer = 0f; sinceShift = 10f; wantedGear = 0;
        }
        if (DebugLockGear > 0 && Gear > 0 && !reverse) { Gear = Mathf.Min(DebugLockGear, GearCount); shiftTimer = 0f; }

        // The shift in progress: the lever goes into the new gear in the middle of it.
        float phase = 1f;
        if (shiftTimer > 0f)
        {
            shiftTimer = Mathf.Max(0f, shiftTimer - dt);
            phase = 1f - shiftTimer / Mathf.Max(0.01f, shiftDuration);
            if (phase >= LeverIn) Gear = shiftTo;
            if (shiftTimer <= 0f) sinceShift = 0f;
        }
        bool shifting = shiftTimer > 0f;
        bool clutchOpen = shifting && phase >= ClutchInEnd;   // engine free of the wheels (or the clutch biting again)

        float ratio = RatioOf(t, p, Gear, wheelRadius, power);
        float absRatio = Mathf.Abs(ratio);
        float mechRpm = drivenOmega * absRatio * 30f / Mathf.PI;
        float groundRpm = groundOmega * absRatio * 30f / Mathf.PI;

        // Revs. The engine has inertia (revRate) only while it is free of the wheels.
        float revRate = t.revRate * k * (p.revMul > 0f ? p.revMul : 1f);
        // Below these revs the driver slips the clutch rather than let the engine bog: pulling away, crawling.
        float slipRpm = Mathf.Lerp(idleRpm, t.launchRpm * k, throttle);
        bool slipping = !clutchOpen && mechRpm < slipRpm;
        if (clutchOpen)
        {
            // Neutral: the revs fall on their own towards what the next gear needs (upshift), or the driver blips
            // them up to it (downshift). Clutch coming out: the wheels pull the engine the rest of the way.
            float sync = Mathf.Clamp(drivenOmega * Mathf.Abs(RatioOf(t, p, shiftTo, wheelRadius, power)) * 30f / Mathf.PI, idleRpm, redlineRpm * 1.02f);
            Rpm = Mathf.MoveTowards(Rpm, sync, (sync > Rpm ? revRate * 1.5f : revRate) * dt);
            if (phase >= ClutchOutStart) Rpm = Mathf.Lerp(Rpm, sync, Mathf.Clamp01(dt / Mathf.Max(dt, shiftTimer)));
        }
        else if (slipping) Rpm = Mathf.MoveTowards(Rpm, slipRpm, (slipRpm > Rpm ? revRate : revRate * 1.3f) * dt);
        else Rpm = Mathf.Lerp(Rpm, mechRpm, 1f - Mathf.Exp(-dt / 0.05f));   // locked to the wheels
        Rpm = Mathf.Clamp(Rpm, idleRpm * 0.7f, redlineRpm * 1.08f);

        // Governor: full torque below the band, none above it. Held against it the truck keeps a steady speed.
        float governor = NoLimiter ? 1f : Mathf.Clamp01((redlineRpm * GovernorTo - Rpm) / (redlineRpm * (GovernorTo - GovernorFrom)));
        Limiting = !shifting && governor < 0.6f && throttle > 0.1f;

        if (Gear > 0 && !reverse && !shifting && DebugLockGear <= 0) Decide(t, p, throttle, mechRpm, groundRpm);

        IsNeutral = throttle < 0.02f && Mathf.Abs(speedAlong) < 0.3f;

        // How much of the engine reaches the wheels through the clutch pedal work of a shift.
        float drive = 1f;
        if (shifting)
            drive = phase < ClutchInEnd ? 1f - phase / ClutchInEnd
                  : phase < ClutchOutStart ? 0f
                  : TorqueAtEngage * Mathf.SmoothStep(0f, 1f, (phase - ClutchOutStart) / (1f - ClutchOutStart));
        else if (sinceShift < TorqueReturn) drive = Mathf.Lerp(TorqueAtEngage, 1f, sinceShift / TorqueReturn);

        float fraction = p.curve != null ? Sample(p.curve, Rpm / redlineRpm) : TorqueFraction(Rpm / redlineRpm, p.diesel);
        // A slipping clutch passes a bit less.
        float clutch = slipping ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(mechRpm / Mathf.Max(1f, slipRpm))) : 1f;
        float torque = p.torque * power * power * torqueScale * fraction * throttle * clutch * governor * drive;
        // Part of it spins up the engine itself, most of all in the low gears. Not while the clutch slips: the engine
        // holds its revs then and the wheels get all the clutch passes (a standing start on a slope needs it).
        float inertia = InertiaFactor(t, p, absRatio);
        torque /= slipping ? Mathf.Lerp(1f, inertia, Mathf.Clamp01(mechRpm / Mathf.Max(1f, slipRpm))) : inertia;

        var o = new Output();
        o.ratio = ratio;
        o.wheelTorque = torque * ratio * TransmissionEfficiency;
        // Closed throttle with the clutch engaged: the engine drags the wheels, harder in the low gears.
        if (throttle < 0.02f && !shifting && !IsNeutral && mechRpm > idleRpm)
        {
            float topRatio = Mathf.Abs(RatioOf(t, p, GearCount, wheelRadius, power));
            o.engineBrake = t.engineBrake * Mathf.Clamp(absRatio / topRatio, 1f, 6f) * Mathf.Clamp01(Rpm / redlineRpm + 0.2f);
        }
        return o;
    }

    float Mass(Profile p) => LoadMass > 0f ? LoadMass : p.mass;

    // Effective-mass factor of a gear: 1 + engine inertia seen at the wheels / truck mass.
    float InertiaFactor(DriveTuning t, Profile p, float absRatio)
    {
        float perRadius = absRatio / Mathf.Max(0.1f, curRadius);
        return 1f + t.engineInertia * InertiaPerTorque * p.torque * perRadius * perRadius / Mathf.Max(100f, Mass(p));
    }

    // Wheel force a gear gives at full throttle at these revs, N.
    float Pull(DriveTuning t, Profile p, int gear, float rpm)
    {
        float ratio = Mathf.Abs(RatioOf(t, p, gear, curRadius, curPower));
        float fraction = p.curve != null ? Sample(p.curve, rpm / p.redline) : TorqueFraction(rpm / p.redline, p.diesel);
        return p.torque * curPower * curPower * curTorqueScale * fraction * ratio * TransmissionEfficiency / Mathf.Max(0.1f, curRadius);
    }

    // What holds the truck back right now, N: the grade, the ground under the wheels, the air.
    float Load(DriveTuning t, Profile p, float speed)
    {
        float roll = RollResistance >= 0f ? RollResistance : t.rollRoad;
        return Mass(p) * 9.81f * (curSlope + roll) + t.airDrag * speed * speed;
    }

    // Light truck on easy ground: pull away in 2nd, as drivers do; 1st is for a load, a climb or soft ground.
    // Boxes with many speeds (splitter): the tallest gear up to a quarter of the top speed.
    int PickLaunchGear(DriveTuning t, Profile p)
    {
        float need = Load(t, p, 0f), mass = Mass(p);
        float launchRpm = t.launchRpm * (p.rpmScale > 0f ? p.rpmScale : 1f);
        int best = 1;
        for (int g = 2; g <= GearCount; g++)
        {
            float fraction = Fraction(GearCount, g);
            if (fraction > (GearCount <= 4 ? 0.34f : 0.26f)) break;
            // Pull to spare per kg of what is hauled (engine inertia left out: it would rule the deep gears out by itself).
            float a = (Pull(t, p, g, launchRpm) * 0.75f - need) / mass;
            // Hysteresis around the gear already chosen, so the number does not flicker on a bumpy stop.
            if (a < TallLaunchSurplus * (g <= launchGear ? 0.9f : 1.1f)) break;
            best = g;
        }
        return launchGear = best;
    }

    // The driver. Up: the engine is near the redline (earlier on a light pedal) and the next gear lands at usable
    // revs with pull to spare for this load: otherwise he holds the gear against the governor. Down: the engine lugs,
    // or cannot hold the speed, or the pedal is floored at low revs: straight to the gear that fits.
    int wantedGear; float wantedSince, pedalLowAt = -10f;
    void Decide(DriveTuning t, Profile p, float throttle, float engineRpm, float groundRpm)
    {
        if (sinceShift < MinTimeInGear) { wantedGear = 0; return; }
        float k = p.rpmScale > 0f ? p.rpmScale : 1f;
        float upRpm = Mathf.Lerp(t.upshiftRpmLight, t.upshiftRpmFull, Mathf.Clamp01(throttle * 1.2f)) * k;
        float downRpm = t.downshiftRpm * k;
        float cur = Mathf.Abs(RatioOf(t, p, Gear, curRadius, curPower));
        float need = Load(t, p, curSpeed), mass = Mass(p);
        // Kickdown is for a pedal that has just been stamped on, not for low revs after an upshift on a climb.
        if (throttle < 0.6f) pedalLowAt = clock;
        bool stamped = throttle > 0.9f && clock - pedalLowAt < 1.2f;
        int want = Gear;
        float reaction = 0f;

        if (Gear < GearCount && engineRpm >= upRpm && clock >= noUpshiftUntil)
        {
            // The torque is gone for the shift while the load keeps braking the truck: judge the next gear at the
            // speed it will really have afterwards.
            float lost = Mathf.Max(0f, need) / mass * shiftDuration * 0.6f;
            float keep = curSpeed > 0.1f ? Mathf.Clamp01((curSpeed - lost) / curSpeed) : 0f;
            // A splitter box under a heavy foot goes by two: the half steps are for hauling a load.
            int reach = GearCount > 6 && throttle > 0.7f ? 2 : 1;
            for (int g = Mathf.Min(GearCount, Gear + reach); g > Gear; g--)
            {
                float rpmNext = groundRpm * keep * Mathf.Abs(RatioOf(t, p, g, curRadius, curPower)) / cur;
                float land = g > Gear + 1 ? Mathf.Max(downRpm + 60f * k, p.redline * 0.45f) : downRpm + 60f * k;
                if (rpmNext < land) continue;                                       // would lug straight away
                if (Pull(t, p, g, rpmNext) < need * 1.25f + mass * 0.25f) continue;   // could not pull this load
                want = g;
                break;
            }
        }
        if (want == Gear && Gear > 1)
        {
            // In the pull-away gear low revs are the clutch slipping, not a reason to change down: only a load does that.
            bool aboveLaunch = Gear > launchGear;
            bool lug = aboveLaunch && engineRpm < downRpm;
            bool cannotPull = throttle > 0.5f && engineRpm < p.redline * 0.8f && accel < 0.05f && Pull(t, p, Gear, engineRpm) < need * 1.05f;
            bool kick = aboveLaunch && stamped && engineRpm < p.redline * 0.5f;
            if (lug || cannotPull || kick)
            {
                bool forced = lug || cannotPull;
                // Coasting down, the driver does not bother with the crawler gear.
                int lowest = cannotPull || throttle > 0.5f ? 1 : Mathf.Max(1, launchGear);
                for (int g = Gear - 1; g >= lowest; g--)
                {
                    float rpmLower = groundRpm * Mathf.Abs(RatioOf(t, p, g, curRadius, curPower)) / cur;
                    if (rpmLower > p.redline * (forced ? 0.93f : 0.8f)) break;      // would over-rev
                    want = g;
                    bool enough = cannotPull ? Pull(t, p, g, rpmLower) >= need * 1.25f
                                : lug ? rpmLower >= downRpm + 350f * k
                                : rpmLower >= p.redline * 0.55f;
                    if (enough) break;
                }
                reaction = forced ? 0.3f : 0.15f;
            }
        }
        if (want == Gear) { wantedGear = 0; return; }
        if (want != wantedGear) { wantedGear = want; wantedSince = clock; }
        if (clock - wantedSince < reaction) return;
        // The taller gear failed here: stay low for a while.
        if (want < Gear && throttle > 0.5f && reaction >= 0.3f) noUpshiftUntil = clock + shiftDuration + 2.5f;
        shiftTo = want;
        shiftTimer = shiftDuration;
        wantedGear = 0;
    }
}
