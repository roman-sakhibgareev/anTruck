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
    // Torque as a fraction of the peak over rpm / redline: diesel-like, strong in the middle.
    static readonly float[] CurveX = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
    static readonly float[] CurveY = { 0.45f, 0.8f, 1f, 0.95f, 0.78f, 0.5f };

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

    float shiftTimer, sinceShift = 10f;
    bool limiterCut;
    float shiftDuration = 0.3f;

    public static float TorqueFraction(float rpmFraction)
    {
        rpmFraction = Mathf.Clamp01(rpmFraction);
        for (int i = 1; i < CurveX.Length; i++)
            if (rpmFraction <= CurveX[i])
                return Mathf.Lerp(CurveY[i - 1], CurveY[i], Mathf.InverseLerp(CurveX[i - 1], CurveX[i], rpmFraction));
        return CurveY[CurveY.Length - 1];
    }

    // The engine / gearbox / weight of the truck model that is driving, from its factory data.
    public struct Profile
    {
        public float topSpeed;   // m/s at the redline in the top gear, before the Speed stat
        public float torque;     // engine torque in the game's relative units
        public float mass;       // curb weight, kg
        public int gears;

        // Game power is the real power times this: real trucks of the period are too sluggish to be fun.
        const float ArcadePower = 2.2f;

        public static Profile Of(TruckSpec spec, DriveTuning t)
        {
            float omega = t.redlineRpm * Mathf.PI / 30f;
            return new Profile
            {
                topSpeed = spec.topSpeedKmh / 3.6f * t.topSpeedScale,
                torque = spec.powerHp * 735.5f / (omega * 0.83f) * ArcadePower * t.enginePowerScale,
                mass = spec.massKg * t.massScale,
                gears = spec.gears,
            };
        }
    }

    // Speed reached at the redline in each gear, as a fraction of the top speed.
    static readonly float[] Fractions4 = { 0.27f, 0.52f, 0.77f, 1f };
    static readonly float[] Fractions5 = { 0.22f, 0.4f, 0.6f, 0.8f, 1f };

    // Total ratio engine → wheel of a gear (negative for reverse).
    public static float RatioOf(DriveTuning t, Profile p, int gear, float wheelRadius, float power)
    {
        float top = Mathf.Max(1f, p.topSpeed * Mathf.Max(0.05f, power));
        float omega = t.redlineRpm * Mathf.PI / 30f;
        var table = p.gears <= 4 ? Fractions4 : Fractions5;
        float fraction = gear < 0 ? t.reverseSpeedFraction : table[Mathf.Clamp(gear - 1, 0, table.Length - 1)];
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
    public Output Step(float dt, DriveTuning t, Profile profile, float power, float wheelRadius, float throttle, bool reverse, float speedAlong, float drivenOmega, float groundOmega, float torqueScale = 1f, float shiftScale = 1f)
    {
        GearCount = Mathf.Clamp(profile.gears, 1, 5);
        var p = profile;
        shiftDuration = t.shiftTime / Mathf.Max(0.2f, shiftScale);
        sinceShift += dt;
        shiftTimer = Mathf.Max(0f, shiftTimer - dt);

        // Direction: only switch while (almost) standing still.
        float standing = 0.8f;
        if (reverse && Gear > 0 && speedAlong < standing) Gear = -1;
        else if (!reverse && Gear < 0 && speedAlong > -standing) Gear = 1;

        float ratio = RatioOf(t, p, Gear, wheelRadius, power);
        float absRatio = Mathf.Abs(ratio);
        float mechRpm = drivenOmega * absRatio * 30f / Mathf.PI;
        float groundRpm = groundOmega * absRatio * 30f / Mathf.PI;

        // Revs: wheel-driven, with the clutch slipping in first / reverse, and a flare while shifting.
        float slipRpm = Mathf.Lerp(t.idleRpm, t.launchRpm, throttle);
        bool launching = Mathf.Abs(Gear) == 1 && mechRpm < slipRpm;
        float target = launching ? slipRpm : Mathf.Max(t.idleRpm, mechRpm);
        // The engine has inertia: it gains revs at revRate (a little less during a shift), loses them a bit faster.
        float rate = shiftTimer > 0f ? t.revRate * 0.8f : target > Rpm ? t.revRate : t.revRate * 1.3f;
        Rpm = Mathf.MoveTowards(Rpm, target, rate * dt);
        Rpm = Mathf.Clamp(Rpm, t.idleRpm * 0.7f, t.redlineRpm * 1.08f);

        // Rev limiter with a little hysteresis.
        // Judged on the road-speed revs plus a little spin allowance: wheelspin flares the displayed revs but must not
        // trip the limiter (heavy trucks hunted at the limiter in 2nd gear while the tyres slipped).
        float limiterRpm = Mathf.Min(Rpm, Mathf.Max(groundRpm * 1.15f + 150f, t.idleRpm));
        if (limiterRpm >= t.redlineRpm) limiterCut = true;
        else if (limiterRpm < t.redlineRpm - 250f) limiterCut = false;
        if (NoLimiter) limiterCut = false;
        Limiting = limiterCut;

        if (Gear > 0 && !reverse) AutoShift(t, p, power, wheelRadius, throttle, groundRpm);

        IsNeutral = throttle < 0.02f && Mathf.Abs(speedAlong) < 0.3f;

        float torque = 0f;
        if (shiftTimer <= 0f && !limiterCut)
        {
            // The torque comes back over a moment after a shift instead of slamming into the tyres.
            float comeback = Mathf.Clamp01((sinceShift - shiftDuration) / 0.25f);
            float fraction = TorqueFraction(Rpm / t.redlineRpm);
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
            o.engineBrake = t.engineBrake * Mathf.Clamp(absRatio / topRatio, 1f, 6f) * Mathf.Clamp01(Rpm / t.redlineRpm + 0.2f);
        }
        return o;
    }

    void AutoShift(DriveTuning t, Profile p, float power, float wheelRadius, float throttle, float mechRpm)
    {
        if (shiftTimer > 0f || sinceShift < shiftDuration + ShiftRecovery) return;
        // The pedal moves both thresholds: a floored pedal holds a gear longer and drops one sooner (kickdown).
        float upRpm = Mathf.Lerp(t.upshiftRpmLight, t.upshiftRpmFull, Mathf.Clamp01(throttle * 1.2f));
        float downRpm = t.downshiftRpm + 300f * throttle;
        float cur = Mathf.Abs(RatioOf(t, p, Gear, wheelRadius, power));
        if (Gear < GearCount && mechRpm > upRpm)
        {
            float next = Mathf.Abs(RatioOf(t, p, Gear + 1, wheelRadius, power));
            // Only if the next gear can still pull: its revs must stay clear of the downshift point (no hunting).
            if (mechRpm * next / cur > downRpm + 300f) Shift(Gear + 1);
        }
        else if (Gear > 1 && mechRpm < downRpm)
        {
            float lower = Mathf.Abs(RatioOf(t, p, Gear - 1, wheelRadius, power));
            if (mechRpm * lower / cur < t.redlineRpm * 0.85f) Shift(Gear - 1);
        }
    }

    void Shift(int gear)
    {
        Gear = gear;
        shiftTimer = shiftDuration;
        sinceShift = 0f;
    }
}
