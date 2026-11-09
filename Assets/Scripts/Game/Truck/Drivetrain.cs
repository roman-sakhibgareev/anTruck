using UnityEngine;

// Engine + automatic gearbox of the truck. Pure logic (no scene access): CarController feeds it
// the pedals and the rear wheels' speed every physics step and applies the torque it returns.
//
//  - The engine speed follows the driven wheels through the current gear, so wheelspin shows up as
//    revs flaring and a locked wheel drops them. Pulling away in first the clutch slips instead.
//  - Gear ratios come from the speed each gear reaches at the redline (DriveTuning), scaled by the
//    truck's speed stat; engine torque is scaled so the wheel torque grows with that stat too.
//  - Shifts cut the torque for a moment and the revs settle to the new gear; the rev limiter cuts
//    fuel at the redline; kickdown drops a gear when the pedal is floored at low revs.
public class Drivetrain
{
    // Torque as a fraction of the peak over rpm / redline (DRIVING.md "Truck character").
    // Petrol: weak at the bottom, peaks high, wants revs. Diesel: pulls hard from idle, flat, falls at the governor.
    static readonly float[] CurveX = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
    static readonly float[] PetrolY = { 0.38f, 0.68f, 0.93f, 1f, 0.9f, 0.62f };
    static readonly float[] DieselY = { 0.72f, 0.92f, 1f, 0.98f, 0.88f, 0.6f };

    const float TransmissionEfficiency = 0.92f;
    // Minimum time between two shifts = the shift itself + this recovery (torque comes back over 0.25 s), so a
    // longer shift time never leaves the gearbox hunting before the torque is back.
    const float ShiftRecovery = 0.5f;

    // 1..N forward, -1 reverse. Neutral is only a display state (see IsNeutral).
    public int Gear { get; private set; } = 1;
    public float Rpm { get; private set; }
    public bool Shifting => shiftTimer > 0f;
    // 0 at the start of a shift, 1 at its end (0 when not shifting): the engine sound dips in step with it.
    public float ShiftProgress => shiftTimer > 0f ? 1f - shiftTimer / Mathf.Max(0.01f, shiftDuration) : 0f;
    public bool Limiting { get; private set; }
    // Nitro skill: the rev limiter never cuts the fuel.
    public bool NoLimiter { get; set; }
    public bool IsNeutral { get; private set; }
    public int GearCount { get; private set; } = 5;

    float shiftTimer, sinceShift = 10f, noUpshiftUntil;
    float accel, lastSpeed, curSlope, curTorqueScale = 1f, curSpeed;
    bool limiterCut;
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
        Rpm = 0f;
        shiftTimer = 0f;
        sinceShift = 10f;
    }

    public struct Output
    {
        public float wheelTorque;   // total at the driven wheels, Nm (negative = reverse)
        public float engineBrake;   // braking per driven wheel from the engine on a closed throttle, Nm
        public float ratio;         // current total ratio (signed)
    }

    // throttle: 0..1 in the wanted direction. reverse: the driver wants to go backwards.
    // speedAlong: signed forward speed, m/s. drivenOmega: driven wheel speed, rad/s (>= 0; above groundOmega when
    // the tyres spin). groundOmega: the wheel speed the road speed implies — the gearbox decides on this one.
    public Output Step(float dt, DriveTuning t, Profile profile, float power, float wheelRadius, float throttle, bool reverse, float speedAlong, float drivenOmega, float groundOmega, float torqueScale = 1f, float shiftScale = 1f, float slope = 0f)
    {
        curSlope = slope; curTorqueScale = torqueScale; curSpeed = Mathf.Abs(speedAlong);
        GearCount = Mathf.Clamp(profile.gears, 1, MaxGears);
        if (Gear > GearCount) Gear = GearCount;   // chassis swapped from a box with more speeds
        var p = profile;
        float k = p.rpmScale > 0f ? p.rpmScale : 1f;
        float idleRpm = p.idle, redlineRpm = p.redline;
        // Close-ratio boxes (splitter) shift quicker: the cut shrinks with the number of speeds past 5.
        shiftDuration = t.shiftTime * (p.shiftMul > 0f ? p.shiftMul : 1f) / Mathf.Max(0.2f, shiftScale) * Mathf.Sqrt(5f / Mathf.Max(5, GearCount));
        sinceShift += dt;
        shiftTimer = Mathf.Max(0f, shiftTimer - dt);

        // Direction: only switch while (almost) standing still.
        // The window must reach past CarController's pedal rule (a pedal against the travel direction only drives below
        // 1 m/s the other way): with 0.8 here, the 0.8..1 m/s band applied throttle in the old gear, so a truck that had
        // been reversing was pushed backwards by the forward pedal and stayed at reverse speed. Rolling back faster than
        // the window (a slope) is braked by the service brake until it slows into it.
        const float standing = 1.3f;
        if (reverse && Gear > 0 && speedAlong < standing) Gear = -1;
        else if (!reverse && Gear < 0 && speedAlong > -standing) Gear = 1;

        float ratio = RatioOf(t, p, Gear, wheelRadius, power);
        float absRatio = Mathf.Abs(ratio);
        float mechRpm = drivenOmega * absRatio * 30f / Mathf.PI;
        float groundRpm = groundOmega * absRatio * 30f / Mathf.PI;

        // Revs: wheel-driven, with the clutch slipping in first / reverse, and a flare while shifting.
        // With the pedal down the clutch slips at a launch rpm that grows with the load (a climb at full throttle revs
        // the engine up towards the power band instead of holding it at the launch rpm, mid-range, while crawling).
        float fullSlip = Mathf.Max(t.launchRpm * k, redlineRpm * 0.75f);
        float slipRpm = Mathf.Lerp(idleRpm, Mathf.Lerp(t.launchRpm * k, fullSlip, Mathf.Clamp01((throttle - 0.6f) / 0.4f)), throttle);
        bool launching = Mathf.Abs(Gear) == 1 && mechRpm < slipRpm;
        float target = launching ? slipRpm : Mathf.Max(idleRpm, mechRpm);
        // The engine has inertia: it gains revs at revRate (a little less during a shift), loses them a bit faster.
        float revRate = t.revRate * k * (p.revMul > 0f ? p.revMul : 1f);
        float rate = shiftTimer > 0f ? revRate * 0.8f : target > Rpm ? revRate : revRate * 1.3f;
        Rpm = Mathf.MoveTowards(Rpm, target, rate * dt);
        Rpm = Mathf.Clamp(Rpm, idleRpm * 0.7f, redlineRpm * 1.08f);

        // Rev limiter with a little hysteresis.
        // Judged on the road-speed revs plus a little spin allowance: wheelspin flares the displayed revs but must not
        // trip the limiter (heavy trucks hunted at the limiter in 2nd gear while the tyres slipped).
        float limiterRpm = Mathf.Min(Rpm, Mathf.Max(groundRpm * 1.15f + 150f * k, idleRpm));
        if (limiterRpm >= redlineRpm) limiterCut = true;
        else if (limiterRpm < redlineRpm - 250f * k) limiterCut = false;
        if (NoLimiter) limiterCut = false;
        Limiting = limiterCut;

        // Spinning wheels hold the road-speed revs below the shift point forever (heavy truck stuck in 2nd, engine screaming):
        // when the engine sits near the redline with the wheels well past the road speed, shift on the engine revs.
        float shiftRpm = groundRpm;
        // Flat ground only: on a grade the spin revs are no sign that a taller gear pulls (the truck bogs down in it and
        // hunts back, 1-2-1-2 up the whole ramp), the road-speed revs decide there.
        if (curSlope < 0.03f && throttle > 0.5f && Rpm > redlineRpm * 0.85f && drivenOmega > groundOmega * 1.25f + 0.5f) shiftRpm = Mathf.Max(groundRpm, Rpm);
        // Smoothed road acceleration: a truck that is slowing with the pedal down is lugging up a slope.
        accel = Mathf.Lerp(accel, (speedAlong - lastSpeed) / Mathf.Max(0.0001f, dt), 1f - Mathf.Exp(-dt / 0.4f));
        lastSpeed = speedAlong;
        // A truck that has (almost) stopped is back in first: the box would otherwise step down one gear per second
        // and launch a standing start (a ramp foot, a stop after braking) in 3rd or 4th.
        if (Gear > 1 && !reverse && speedAlong < 0.6f) { Gear = 1; shiftTimer = 0f; sinceShift = 10f; }
        if (Gear > 0 && !reverse) AutoShift(t, p, power, wheelRadius, throttle, shiftRpm);

        IsNeutral = throttle < 0.02f && Mathf.Abs(speedAlong) < 0.3f;

        float torque = 0f;
        if (shiftTimer <= 0f && !limiterCut)
        {
            // The torque comes back over a moment after a shift instead of slamming into the tyres.
            float comeback = Mathf.Clamp01((sinceShift - shiftDuration) / 0.25f);
            float fraction = p.curve != null ? Sample(p.curve, Rpm / redlineRpm) : TorqueFraction(Rpm / redlineRpm, p.diesel);
            // A slipping clutch passes a bit less.
            float clutch = launching ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(mechRpm / Mathf.Max(1f, slipRpm))) : 1f;
            torque = p.torque * power * power * torqueScale * fraction * throttle * clutch * Mathf.Lerp(0.3f, 1f, comeback);
        }

        var o = new Output();
        o.ratio = ratio;
        o.wheelTorque = torque * ratio * TransmissionEfficiency;
        // Closed throttle: the engine drags the wheels, harder in the low gears.
        if (throttle < 0.02f && shiftTimer <= 0f && !IsNeutral)
        {
            float topRatio = Mathf.Abs(RatioOf(t, p, GearCount, wheelRadius, power));
            o.engineBrake = t.engineBrake * Mathf.Clamp(absRatio / topRatio, 1f, 6f) * Mathf.Clamp01(Rpm / redlineRpm + 0.2f);
        }
        return o;
    }

    void AutoShift(DriveTuning t, Profile p, float power, float wheelRadius, float throttle, float mechRpm)
    {
        if (shiftTimer > 0f || sinceShift < shiftDuration + ShiftRecovery) return;
        // The pedal moves both thresholds: a floored pedal holds a gear longer and drops one sooner (kickdown).
        float k = p.rpmScale > 0f ? p.rpmScale : 1f;
        float upRpm = Mathf.Lerp(t.upshiftRpmLight, t.upshiftRpmFull, Mathf.Clamp01(throttle * 1.2f)) * k;
        float downRpm = (t.downshiftRpm + 300f * throttle) * k;
        float cur = Mathf.Abs(RatioOf(t, p, Gear, wheelRadius, power));
        // Climbing: with the pedal down and the truck not gaining speed, a taller gear would stall it. Hold the gear
        // until the revs reach the redline (limiter) instead of upshifting into a gear that cannot pull the slope.
        bool lugging = throttle > 0.7f && accel < 0.15f && mechRpm < p.redline * 0.97f;
        // On a grade the redline is no reason to shift: 1st gear tops out at ~11 km/h, and the limiter holds it there
        // better than a taller gear that cannot climb. Shift only when the next gear really pulls and the truck is gaining speed.
        if (Gear < GearCount && mechRpm > upRpm && !lugging && curSlope >= 0.03f
            && (Time.time < noUpshiftUntil || !CanPullNext(t, p, power, wheelRadius, throttle, mechRpm, cur) || (throttle > 0.7f && accel < 0.3f)))
            lugging = true;
        if (Gear < GearCount && mechRpm > upRpm && !lugging)
        {
            float next = Mathf.Abs(RatioOf(t, p, Gear + 1, wheelRadius, power));
            // Only if the next gear can still pull: its revs must stay clear of the downshift point (no hunting).
            // Splitter boxes (more than 6 speeds): with the pedal floored the driver skips a gear when that one still pulls.
            if (GearCount > 6 && throttle > 0.7f && Gear + 2 <= GearCount)
            {
                float skip = Mathf.Abs(RatioOf(t, p, Gear + 2, wheelRadius, power));
                if (mechRpm * skip / cur > downRpm + 300f * k) { Shift(Gear + 2); return; }
            }
            if (mechRpm * next / cur > downRpm + 150f * k) Shift(Gear + 1);
        }
        else if (Gear > 1 && (mechRpm < downRpm || (throttle > 0.7f && accel < -0.2f && mechRpm < p.redline * 0.6f)))
        {
            float lower = Mathf.Abs(RatioOf(t, p, Gear - 1, wheelRadius, power));
            if (mechRpm * lower / cur < p.redline * 0.85f)
            {
                Shift(Gear - 1);
                if (curSlope >= 0.03f) noUpshiftUntil = Time.time + 6f;   // a downshift on a grade means the taller gear failed: no 1-2-1-2 hunting
            }
        }
    }


    // Slope + speed check before an upshift: would the next gear still have a pulling surplus on this grade at this
    // speed? Wheel force = engine torque at the revs the next gear gives x its ratio / wheel radius; the load is the
    // grade (sin of pitch), rolling resistance and air drag. Without a surplus the box stays in the gear, so a truck that
    // climbs nicely in 1st is not shifted into a gear that lets it roll back.
    bool CanPullNext(DriveTuning t, Profile p, float power, float wheelRadius, float throttle, float mechRpm, float curRatio)
    {
        if (curSlope < 0.03f) return true;   // flat or downhill: normal rev-based shifting
        float next = Mathf.Abs(RatioOf(t, p, Gear + 1, wheelRadius, power));
        // The torque is cut (and then eases back in) for the shift while the grade keeps braking the truck: judge the next
        // gear at the speed it will really have afterwards, not at today's (else 1-2-1-2 hunting up a gentle ramp).
        float lost = 9.81f * curSlope * (shiftDuration + 0.3f) * 0.35f;   // measured: the drive line and wheel inertia carry about a third of the grade's braking
        float keep = curSpeed > 0.1f ? Mathf.Clamp01((curSpeed - lost) / curSpeed) : 0f;
        float rpmNext = mechRpm * keep * next / curRatio;
        if (rpmNext < p.idle * 1.15f) return false;
        float fraction = p.curve != null ? Sample(p.curve, rpmNext / p.redline) : TorqueFraction(rpmNext / p.redline, p.diesel);
        float force = p.torque * power * power * curTorqueScale * fraction * Mathf.Max(0.6f, throttle) * next * TransmissionEfficiency / Mathf.Max(0.1f, wheelRadius);
        float need = p.mass * 9.81f * (curSlope + 0.05f) + t.airDrag * curSpeed * curSpeed;
        return force * 0.85f > need * 1.5f;
    }

    void Shift(int gear)
    {
        Gear = gear;
        shiftTimer = shiftDuration;
        sinceShift = 0f;
    }
}
