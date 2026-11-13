using UnityEngine;

// Everything about how the truck drives that is meant to be tuned by hand: engine, gearbox,
// steering, weight, tyre grip per surface. One asset (Resources/DriveTuning) read live by
// CarController; the F3 tuning panel edits it while driving and "Lock in" saves the asset.
[CreateAssetMenu(menuName = "Truck Prototype/Drive Tuning", fileName = "DriveTuning")]
public class DriveTuning : ScriptableObject
{
    const string ResourceName = "DriveTuning";

    [Header("Engine and gearbox")]
    [Tooltip("Multiplies the real top speed of the current truck (its factory data: TruckSpecs).")]
    public float topSpeedScale = 1f;
    [Tooltip("Multiplies the engine power of the current truck.")]
    public float enginePowerScale = 1f;
    public float idleRpm = 900f;
    public float redlineRpm = 3800f;
    [Tooltip("The clutch slips up to this rpm when pulling away in first / reverse.")]
    public float launchRpm = 1800f;
    [Tooltip("Automatic upshift rpm with a light throttle.")]
    public float upshiftRpmLight = 2200f;
    [Tooltip("Automatic upshift rpm with the pedal on the floor.")]
    public float upshiftRpmFull = 3400f;
    public float downshiftRpm = 1200f;
    [Tooltip("A gear change (clutch in, neutral, clutch out) takes this long, s.")]
    public float shiftTime = 0.6f;
    [Tooltip("Multiplies the engine + flywheel inertia: spinning the engine up eats pull in the low gears, so more = the low gears last longer.")]
    public float engineInertia = 1f;
    [Tooltip("Reverse gear: speed at the redline as a fraction of the top speed.")]
    public float reverseSpeedFraction = 0.3f;
    [Tooltip("Engine braking per driven wheel in the top gear (lower gears brake harder), Nm.")]
    public float engineBrake = 160f;
    [Tooltip("Air drag, N per (m/s)^2.")]
    public float airDrag = 2f;

    [Header("Pedal feel")]
    [Tooltip("How fast the gas pedal goes down, full travel per second (2 = 0.5 s from 0 to 100%).")]
    public float throttleRise = 2f;
    public float throttleFall = 4f;
    [Tooltip("How fast the brake pedal goes down, full travel per second.")]
    public float brakeRise = 3f;
    public float brakeFall = 6f;
    [Tooltip("How fast the steering wheel input moves to a key press, full lock per second.")]
    public float steerInputRise = 3f;
    public float steerInputFall = 5f;
    [Tooltip("How fast the engine gains or loses revs while it is free of the wheels (clutch in during a shift, clutch slipping), rpm per second.")]
    public float revRate = 2600f;

    [Header("Steering")]
    public float maxSteerAngle = 30f;
    [Tooltip("Steering speed toward the target angle, deg/s.")]
    public float steerRate = 60f;
    [Tooltip("Steering speed when the wheel is released, deg/s.")]
    public float steerReturnRate = 100f;
    [Tooltip("Fraction of max steer angle still available at top speed.")]
    [Range(0.1f, 1f)] public float highSpeedSteerFraction = 0.3f;

    [Header("Stability (anti spin-out)")]
    [Tooltip("Limits the steering lock to what the tyres can hold at the current speed.")]
    public bool gripLimitedSteer = true;
    [Tooltip("Lateral acceleration (in g) the steering lock is sized for on grip 1.0.")]
    public float steerLateralG = 1.8f;
    [Tooltip("The steering lock never drops below this share of the full lock, so the truck always turns.")]
    [Range(0.1f, 1f)] public float minLockFraction = 0.35f;
    [Tooltip("Counter-torque against yaw that outruns the steering (0 = off).")]
    public float stabilityStrength = 1f;
    [Tooltip("Body slip angle (velocity vs heading) where the stabiliser starts to act, degrees.")]
    public float slipAngleLimitDeg = 12f;
    [Tooltip("Hard cap of the turning rate, rad/s (soft above 85%).")]
    public float maxYawRate = 3f;

    [Header("Weight")]
    [Tooltip("Multiplies the real curb weight of the current truck (upgrades and cargo are added on top).")]
    public float massScale = 1f;
    [Tooltip("Height of the centre of mass, truck-local m (lower = harder to flip).")]
    public float centerOfMassY = -0.7f;
    [Tooltip("The low centre of mass above keeps the truck from flipping, but puts it below the tyres, so braking lifted the nose. " +
             "Tyre forces get an extra pitch torque as if the mass sat this much higher, m (0 = off): brakes dip the nose, gas squats the tail.")]
    public float pitchTransferHeight = 1.6f;
    [Tooltip("The same for cornering, m: the body leans out of the turn (kept small so the truck still does not roll over).")]
    public float rollTransferHeight = 1.0f;

    [Header("Tyres")]
    [Tooltip("Multiplies the forward (traction / braking) grip of every wheel.")]
    public float gripForward = 0.65f;
    [Tooltip("Multiplies the sideways (cornering) grip of every wheel.")]
    public float gripSideways = 0.55f;
    [Tooltip("Rear sideways grip relative to the front: below 1 the tail steps out first.")]
    public float rearSideGripBias = 0.92f;
    [Tooltip("Rear sideways grip while the handbrake is held (a drift).")]
    public float handbrakeRearGrip = 0.45f;
    [Tooltip("Cuts the engine when the driven wheels spin (0 = off, 1 = full). Off lets you burn rubber.")]
    [Range(0f, 1f)] public float tractionControl = 0.6f;
    [Tooltip("Service brake, per wheel Nm.")]
    public float brakeTorque = 3000f;
    [Tooltip("Handbrake, per rear wheel Nm.")]
    public float handbrakeTorque = 6000f;
    [Tooltip("Holds the truck on slopes with no throttle, per wheel Nm.")]
    public float holdBrakeTorque = 700f;

    [Header("Surfaces (grip multiplier, rolling resistance)")]
    public float gripRoad = 1f;
    public float gripDirt = 0.78f;
    public float gripGrass = 0.62f;
    public float gripField = 0.52f;
    [Tooltip("Rolling resistance of the road, fraction of the weight.")]
    public float rollRoad = 0.012f;
    public float rollDirt = 0.03f;
    public float rollGrass = 0.045f;
    public float rollField = 0.065f;

    [Header("Chassis")]
    public float antiRollForce = 9000f;
    [Tooltip("Extra downward force per m/s of speed.")]
    public float downforcePerSpeed = 40f;

    [Header("Trailers (TRAILERS.md, experimental)")]
    [Tooltip("Multiplies the mass of every gun trailer (frame 450 kg, gun +220 kg).")]
    public float trailerMassScale = 1f;
    [Tooltip("Multiplies the rolling resistance the trailers put on the hook.")]
    public float trailerDragScale = 1f;
    [Tooltip("Steering lock lost per trailer, share of the lock (the truck turns wider with a train).")]
    [Range(0f, 0.3f)] public float trailerSteerPenalty = 0.08f;
    [Tooltip("Largest angle between a trailer and what pulls it before it jack-knifes (clamped), degrees.")]
    [Range(30f, 90f)] public float trailerMaxAngle = 75f;

    static DriveTuning instance;
    // Values as last locked in (what Revert goes back to).
    string lockedJson;

    public static DriveTuning Instance
    {
        get
        {
            if (instance != null) return instance;
            instance = Resources.Load<DriveTuning>(ResourceName);
            if (instance == null) instance = CreateInstance<DriveTuning>();
#if !UNITY_EDITOR
            // A tester's locked-in values (written by LockIn) override the shipped defaults.
            try { if (System.IO.File.Exists(PlayerFile)) JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(PlayerFile), instance); }
            catch (System.Exception e) { Debug.LogWarning("Could not read " + PlayerFile + ": " + e.Message); }
#endif
            instance.lockedJson = JsonUtility.ToJson(instance);
            return instance;
        }
    }

    public float GripOf(Surface s)
    {
        return BaseGripOf(s) * WeatherSystem.GripMultiplier;
    }

    // With a tire: its mastery pulls the surface toward the road's grip, and wetKeep cancels part of the rain loss.
    public float GripOf(Surface s, TireProfile tire)
    {
        if (tire == null) return GripOf(s);
        float grip = Mathf.Lerp(BaseGripOf(s), gripRoad, tire.mastery);
        return grip * tire.gripMul * Mathf.Lerp(WeatherSystem.GripMultiplier, 1f, tire.wetKeep);
    }

    public float RollOf(Surface s, TireProfile tire)
    {
        return tire == null ? RollOf(s) : Mathf.Lerp(RollOf(s), rollRoad, tire.mastery) * tire.rollMul;
    }

    float BaseGripOf(Surface s)
    {
        switch (s)
        {
            case Surface.Road: return gripRoad;
            case Surface.Dirt: return gripDirt;
            case Surface.Grass: return gripGrass;
            default: return gripField;
        }
    }

    public float RollOf(Surface s)
    {
        switch (s)
        {
            case Surface.Road: return rollRoad;
            case Surface.Dirt: return rollDirt;
            case Surface.Grass: return rollGrass;
            default: return rollField;
        }
    }

    // Where a player build keeps the locked-in values and exports.
    public static string PlayerFile => System.IO.Path.Combine(Application.persistentDataPath, "drive_tuning.json");
    public static string ExportFile => System.IO.Path.Combine(Application.persistentDataPath, "drive_tuning_export.json");

    // The current values as text to send around: a small JSON with a few lines of context. Also written to
    // ExportFile and put on the clipboard. Import takes the same text back.
    public string Export(string truckName)
    {
        string json = JsonUtility.ToJson(this, true);
        string text = $"// Truck Prototype drive tuning, truck: {truckName}, {System.DateTime.Now:yyyy-MM-dd HH:mm}\n" + json;
        try { System.IO.File.WriteAllText(ExportFile, text); } catch (System.Exception) { }
        GUIUtility.systemCopyBuffer = text;
        return $"Скопировано в буфер обмена и сохранено: {ExportFile}";
    }

    public bool Import(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        int brace = text.IndexOf('{');
        if (brace < 0) return false;
        try { JsonUtility.FromJsonOverwrite(text.Substring(brace), this); return true; }
        catch (System.Exception) { return false; }
    }

    // The factory values, shipped as a read-only text file (Resources/DriveTuningDefaults.json). Nothing in
    // the game writes it: lock-in, export and import only touch the live values and their own files.
    public bool ResetToDefaults()
    {
        var file = Resources.Load<TextAsset>("DriveTuningDefaults");
        if (file == null) return false;
        JsonUtility.FromJsonOverwrite(file.text, this);
        return true;
    }

    public void Revert()
    {
        if (!string.IsNullOrEmpty(lockedJson)) JsonUtility.FromJsonOverwrite(lockedJson, this);
    }

    // Remembers the current values as the locked ones; in the editor also writes the asset, so
    // they survive and ride along with the commit.
    public string LockIn()
    {
        lockedJson = JsonUtility.ToJson(this);
#if UNITY_EDITOR
        if (!UnityEditor.AssetDatabase.Contains(this))
        {
            const string folder = "Assets/Resources";
            if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) UnityEditor.AssetDatabase.CreateFolder("Assets", "Resources");
            UnityEditor.AssetDatabase.CreateAsset(this, folder + "/" + ResourceName + ".asset");
        }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssets();
        return "Saved Assets/Resources/" + ResourceName + ".asset";
#else
        try { System.IO.File.WriteAllText(PlayerFile, lockedJson); return "Сохранено: " + PlayerFile; }
        catch (System.Exception e) { return "Не удалось сохранить: " + e.Message; }
#endif
    }
}
