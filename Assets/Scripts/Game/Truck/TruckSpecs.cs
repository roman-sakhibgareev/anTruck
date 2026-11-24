using UnityEngine;

// Static facts about the Blender trucks (blenderAgentDirectory/Props/trucks_dims.json, Tow/tow_geometry.json
// and weapons_mounts_spec.json; Blender -Y = Unity +Z): body box, cab, towing eyes and rear hitch
// (pintle), plus what the chassis adds to the truck's stats once it is unlocked. The list goes
// from the smallest truck to the biggest: the biggest hides the farthest on the map.
public class TruckSpec
{
    public string id;               // matches the FBX / prefab suffix
    public string name;             // display name
    public string file;             // Assets/Models/Trucks/<file>.fbx
    public char coverSize;          // S / M / L (Cover_<Type>_<size>)
    public float halfWidth, zFront, zRear, height;   // truck-local body box
    public float cabRoof, cabRear, windshield;       // cab walls along z, roof height
    public float platformHeight;    // mount height of the single weapon platform
    public Vector3 eyeMid;          // middle of the front tow eyes (x = half span)
    public float eyeSpan;
    public Vector3 pintle;          // rear hook
    public float barLength;         // A-frame length, apex to hooks
    public float rearAxleZ;         // centre of the rear axles (the towed truck pivots around it)

    // Chassis bonuses over the starting truck, as Percent modifiers.
    public float healthBonus, speedBonus, capacityBonus, gripBonus;
    public float antResist;         // share of ant damage this chassis ignores (secret vehicles); 0.35 = 35% less

    // The real truck (factory data): drives the engine, gearbox and weight (DriveProfile).
    public float massKg;            // curb weight
    public float topSpeedKmh;
    public float powerHp;
    public int gears;               // forward gears of the real gearbox (KamAZ: 5 x range splitter = 10)
    public float fuelLiters;        // factory fuel tank (all tanks together), litres
    // The real engine and running gear (DRIVING.md "Per-truck engines"): the tach, gear ratios, engine sound and traction.
    public int cylinders;           // engine sound: firing rate
    public bool diesel;             // engine sound: diesel knock; the petrol ones are smoother
    public float redlineRpm;        // governed max rpm of the real engine (rated power rpm + a little)
    public bool secret;             // a secret find (SecretVehicles): not in All, not a hidden-truck site, listed in the garage only once unlocked
    public bool tracked;            // crawler: tracked physics and track visuals whatever tires are fitted
    public float trackWidth;        // tracked: width of each belt, m
    public float ramSpeed;          // > 0: hull rams hit ants from this speed (m/s) instead of AntManager.roadkillSpeed (Killdozer)
    public int axles = 2;           // 3 = a rear tandem (more rubber on the driven end)
    public bool allWheelDrive;      // the front axle is driven too (4x4 / 6x6)
    // Factory engine data (ENGINE_SPECS.md): shown in the garage passport, shapes the torque curve (Drivetrain.CurveOf),
    // the sound (cylinder size, V or inline) and the fuel burn (efficiency at full load, displacement at idle).
    public string engineName;       // e.g. "ЗИЛ-130"
    public int year;                // production start of the truck
    public bool vee = true;         // V engine (false = inline)
    public float displacementL;     // litres
    public float torqueNm;          // peak torque
    public float torqueRpm;         // rpm of the peak torque
    public float ratedRpm;          // rpm of the rated power
    public float sfcLitresPerHpHour;   // real fuel use at full load (side-valve petrol ~0.40, OHV petrol ~0.33, diesel ~0.21)

    public string Layout => (vee ? "V" : "I") + cylinders;
    public string FuelKind => diesel ? "дизель" : "бензин";
    public string DriveFormula => axles >= 3 ? (allWheelDrive ? "6×6" : "6×4") : (allWheelDrive ? "4×4" : "4×2");
    // Cached torque curve (Drivetrain.CurveOf).
    [System.NonSerialized] public float[] torqueCurve;

    // Weapon payload, kg (WEAPON_PLATFORMS.md): real cargo ratings nudged to grow with the find order.
    // The guns on the truck's own mounts must fit in it together.
    public float PayloadKg
    {
        get
        {
            switch (id)
            {
                case "GAZ_AA": return 2000f;   // real rating 1500; raised so the starting truck takes a 30 mm or a 50 mm gun (2026-11-05)
                case "GAZ_53": return 2500f;
                case "GAZ_66": return 3000f;
                case "ZIL_130": return 4000f;
                case "ZIL_131": return 5000f;
                case "Ural_4320": return 6000f;
                case "KamAZ_5320": return 7500f;
                case "KrAZ_255": return 9000f;
                case "Killdozer": return 8000f;
                case "BMP2": return 4500f;
                default: return 3000f;
            }
        }
    }

    // Driving character on top of the factory numbers (DRIVING.md "Truck character"). Multipliers of the shared DriveTuning:
    // rev = how fast the engine gains / loses revs (flywheel), shift = shift duration (crash box vs synchro / splitter),
    // throttle = how fast the pedal reaches full power (diesel lag), steerRate = how fast the wheel turns (manual vs power
    // steering, truck weight), steerLock = reachable lock (short 4x4 vs long 6x6). The torque curve follows 'diesel'.
    public struct Feel { public float rev, shift, throttle, steerRate, steerLock; }

    public Feel DriveFeel
    {
        get
        {
            switch (id)
            {
                case "GAZ_AA":     return new Feel { rev = 0.70f, shift = 1.60f, throttle = 0.90f, steerRate = 1.10f, steerLock = 1.00f };
                case "GAZ_53":     return new Feel { rev = 1.30f, shift = 1.10f, throttle = 1.30f, steerRate = 1.10f, steerLock = 1.00f };
                case "GAZ_66":     return new Feel { rev = 1.30f, shift = 1.10f, throttle = 1.30f, steerRate = 1.15f, steerLock = 1.08f };
                case "ZIL_130":    return new Feel { rev = 1.15f, shift = 1.00f, throttle = 1.15f, steerRate = 1.05f, steerLock = 1.00f };
                case "ZIL_131":    return new Feel { rev = 1.00f, shift = 1.15f, throttle = 1.00f, steerRate = 0.95f, steerLock = 0.95f };
                case "Ural_4320":  return new Feel { rev = 0.75f, shift = 1.30f, throttle = 0.70f, steerRate = 0.85f, steerLock = 0.92f };
                case "KamAZ_5320": return new Feel { rev = 0.85f, shift = 1.00f, throttle = 0.80f, steerRate = 0.95f, steerLock = 0.95f };
                case "KrAZ_255":   return new Feel { rev = 0.60f, shift = 1.50f, throttle = 0.60f, steerRate = 0.70f, steerLock = 0.85f };
                default:           return new Feel { rev = 1f, shift = 1f, throttle = 1f, steerRate = 1f, steerLock = 1f };
            }
        }
    }

    // How many weapon mounts the bed has room for (WEAPON_PLATFORMS.md layouts).
    public int MaxMounts => id == "BMP2" ? 3 : secret || id == "GAZ_AA" ? 2 : (id == "GAZ_53" || id == "GAZ_66") ? 3 : 4;

    public Vector3 BoxCenter =>new Vector3(0f, height * 0.5f + 0.1f, (zFront + zRear) * 0.5f);
    public Vector3 BoxSize => new Vector3(halfWidth * 2f, height - 0.2f, zFront - zRear);
    public float Length => zFront - zRear;

    public StatModifier[] Modifiers()
    {
        var list = new System.Collections.Generic.List<StatModifier>();
        if (healthBonus != 0f) list.Add(new StatModifier(StatType.MaxHealth, ModifierKind.Multiply, 1f + healthBonus));   // multiplies, so cards and levels add a share of the current HP
        if (speedBonus != 0f) list.Add(new StatModifier(StatType.Speed, ModifierKind.Percent, speedBonus));
        if (capacityBonus != 0f) list.Add(new StatModifier(StatType.Capacity, ModifierKind.Percent, capacityBonus));
        if (gripBonus != 0f) list.Add(new StatModifier(StatType.Grip, ModifierKind.Percent, gripBonus));
        // The starting truck's tank (TruckDefinition.fuelCapacity) is the 100% mark.
        float fuelBonus = fuelLiters / TruckSpecs.All[0].fuelLiters - 1f;
        if (Mathf.Abs(fuelBonus) > 0.001f) list.Add(new StatModifier(StatType.FuelCapacity, ModifierKind.Percent, fuelBonus));
        return list.ToArray();
    }
}

public static class TruckSpecs
{
    public const string StartingTruck = "GAZ_AA";
    public const string ChassisSource = "chassis";

    // Index 0 is the starting truck, the rest are found on the map in this order (small → big).
    public static readonly TruckSpec[] All =
    {
        new TruckSpec { id = "GAZ_AA", engineName = "ГАЗ-А", year = 1932, vee = false, displacementL = 3.285f, torqueNm = 152f, torqueRpm = 1200f, ratedRpm = 2200f, sfcLitresPerHpHour = 0.40f, fuelLiters = 40, massKg = 1810f, topSpeedKmh = 70f, powerHp = 40f, gears = 4, cylinders = 4, diesel = false, redlineRpm = 2600f, name = "ГАЗ-АА", file = "01_GAZ_AA", coverSize = 'S',
            halfWidth = 0.97f, zFront = 2.25f, zRear = -2.96f, height = 1.95f, cabRoof = 1.953f, cabRear = -0.377f, windshield = 0.613f, platformHeight = 1.04f,
            eyeMid = new Vector3(0f, 0.50f, 2.55f), eyeSpan = 0.46f, pintle = new Vector3(0f, 0.55f, -3.26f), barLength = 2.6f, rearAxleZ = -1.67f },
        new TruckSpec { id = "GAZ_53", engineName = "ЗМЗ-53", year = 1961, displacementL = 4.25f, torqueNm = 284f, torqueRpm = 2250f, ratedRpm = 3200f, sfcLitresPerHpHour = 0.33f, fuelLiters = 90, massKg = 3250f, topSpeedKmh = 85f, powerHp = 115f, gears = 4, cylinders = 8, diesel = false, redlineRpm = 3400f, name = "ГАЗ-53", file = "02_GAZ_53", coverSize = 'S',
            halfWidth = 1.19f, zFront = 2.66f, zRear = -3.61f, height = 2.25f, cabRoof = 2.251f, cabRear = 0.264f, windshield = 1.44f, platformHeight = 1.18f,
            eyeMid = new Vector3(0f, 0.50f, 2.96f), eyeSpan = 0.49f, pintle = new Vector3(0f, 0.60f, -3.91f), barLength = 2.6f, rearAxleZ = -1.85f,
            healthBonus = 0.25f, capacityBonus = 0.3f },
        new TruckSpec { id = "GAZ_66", engineName = "ЗМЗ-66", year = 1964, displacementL = 4.25f, torqueNm = 284f, torqueRpm = 2250f, ratedRpm = 3200f, sfcLitresPerHpHour = 0.33f, fuelLiters = 210, massKg = 3440f, topSpeedKmh = 95f, powerHp = 115f, gears = 4, cylinders = 8, diesel = false, redlineRpm = 3400f, allWheelDrive = true, name = "ГАЗ-66", file = "03_GAZ_66", coverSize = 'S',
            halfWidth = 1.28f, zFront = 2.70f, zRear = -2.96f, height = 2.52f, cabRoof = 2.517f, cabRear = 0.961f, windshield = 2.109f, platformHeight = 1.30f,
            eyeMid = new Vector3(0f, 0.52f, 3.00f), eyeSpan = 0.52f, pintle = new Vector3(0f, 0.67f, -3.26f), barLength = 2.6f, rearAxleZ = -1.65f,
            healthBonus = 0.4f, capacityBonus = 0.2f, gripBonus = 0.1f },
        new TruckSpec { id = "ZIL_130", engineName = "ЗИЛ-130", year = 1962, displacementL = 6.0f, torqueNm = 402f, torqueRpm = 1900f, ratedRpm = 3200f, sfcLitresPerHpHour = 0.33f, fuelLiters = 170, massKg = 4300f, topSpeedKmh = 90f, powerHp = 150f, gears = 5, cylinders = 8, diesel = false, redlineRpm = 3400f, name = "ЗИЛ-130", file = "07_ZIL_130", coverSize = 'M',
            halfWidth = 1.28f, zFront = 3.15f, zRear = -3.53f, height = 2.21f, cabRoof = 2.208f, cabRear = 0.475f, windshield = 1.752f, platformHeight = 1.20f,
            eyeMid = new Vector3(0f, 0.50f, 3.45f), eyeSpan = 0.52f, pintle = new Vector3(0f, 0.62f, -3.83f), barLength = 2.6f, rearAxleZ = -1.70f,
            healthBonus = 0.5f, capacityBonus = 0.8f },
        new TruckSpec { id = "ZIL_131", engineName = "ЗИЛ-131", year = 1966, displacementL = 6.0f, torqueNm = 402f, torqueRpm = 1900f, ratedRpm = 3200f, sfcLitresPerHpHour = 0.33f, fuelLiters = 340, massKg = 6135f, topSpeedKmh = 80f, powerHp = 150f, gears = 5, cylinders = 8, diesel = false, redlineRpm = 3400f, axles = 3, allWheelDrive = true, name = "ЗИЛ-131", file = "06_ZIL_131", coverSize = 'M',
            halfWidth = 1.30f, zFront = 3.62f, zRear = -3.27f, height = 2.57f, cabRoof = 2.548f, cabRear = 0.788f, windshield = 2.185f, platformHeight = 1.28f,
            eyeMid = new Vector3(0f, 0.56f, 3.92f), eyeSpan = 0.53f, pintle = new Vector3(0f, 0.71f, -3.57f), barLength = 3.0f, rearAxleZ = -1.575f,
            healthBonus = 0.8f, capacityBonus = 0.9f, gripBonus = 0.15f },
        new TruckSpec { id = "Ural_4320", engineName = "ЯМЗ-236М2", year = 1977, displacementL = 11.15f, torqueNm = 667f, torqueRpm = 1350f, ratedRpm = 2100f, sfcLitresPerHpHour = 0.21f, fuelLiters = 300, massKg = 8400f, topSpeedKmh = 85f, powerHp = 180f, gears = 5, cylinders = 6, diesel = true, redlineRpm = 2300f, axles = 3, allWheelDrive = true, name = "Урал-4320", file = "05_Ural_4320", coverSize = 'M',
            halfWidth = 1.37f, zFront = 3.89f, zRear = -3.51f, height = 2.61f, cabRoof = 2.606f, cabRear = 1.026f, windshield = 2.194f, platformHeight = 1.51f,
            eyeMid = new Vector3(0f, 0.60f, 4.19f), eyeSpan = 0.58f, pintle = new Vector3(0f, 0.75f, -3.81f), barLength = 3.0f, rearAxleZ = -1.63f,
            healthBonus = 1.1f, capacityBonus = 1.2f, gripBonus = 0.2f },
        new TruckSpec { id = "KamAZ_5320", engineName = "КамАЗ-740.10", year = 1976, displacementL = 10.85f, torqueNm = 637f, torqueRpm = 1650f, ratedRpm = 2600f, sfcLitresPerHpHour = 0.20f, fuelLiters = 210, massKg = 7080f, topSpeedKmh = 80f, powerHp = 210f, gears = 10, cylinders = 8, diesel = true, redlineRpm = 2800f, axles = 3, name = "КамАЗ-5320", file = "08_KamAZ_5320", coverSize = 'L',
            halfWidth = 1.61f, zFront = 3.50f, zRear = -3.96f, height = 2.82f, cabRoof = 2.637f, cabRear = 1.826f, windshield = 3.305f, platformHeight = 1.38f,
            eyeMid = new Vector3(0f, 0.50f, 3.80f), eyeSpan = 0.59f, pintle = new Vector3(0f, 0.62f, -4.26f), barLength = 3.0f, rearAxleZ = -1.65f,
            healthBonus = 1.5f, capacityBonus = 2.0f },
        new TruckSpec { id = "KrAZ_255", engineName = "ЯМЗ-238", year = 1967, displacementL = 14.86f, torqueNm = 883f, torqueRpm = 1500f, ratedRpm = 2100f, sfcLitresPerHpHour = 0.21f, fuelLiters = 250, massKg = 11000f, topSpeedKmh = 71f, powerHp = 240f, gears = 5, cylinders = 8, diesel = true, redlineRpm = 2300f, axles = 3, allWheelDrive = true, name = "КрАЗ-255", file = "04_KrAZ_255", coverSize = 'L',
            halfWidth = 1.50f, zFront = 4.08f, zRear = -4.45f, height = 2.91f, cabRoof = 2.909f, cabRear = 0.715f, windshield = 2.136f, platformHeight = 1.64f,
            eyeMid = new Vector3(0f, 0.65f, 4.38f), eyeSpan = 0.62f, pintle = new Vector3(0f, 0.80f, -4.75f), barLength = 3.0f, rearAxleZ = -2.30f,
            healthBonus = 2.2f, capacityBonus = 2.5f, gripBonus = 0.2f },
    };

    // Secret finds (SecretVehicles.cs, Docs/Design/SECRET_VEHICLES.md): tracked, not hidden-truck sites. Boxes are in truck-local metres
    // (front +Z, origin = ground centre). The weapon deck / ring numbers live in TruckPlatforms.Bed.
    public static readonly TruckSpec[] Secret =
    {
        new TruckSpec { id = "Killdozer", secret = true, tracked = true, trackWidth = 1.1f, name = "Киллдозер", file = "Killdozer", engineName = "Komatsu SA6D155", year = 1974, vee = false, displacementL = 15.24f, torqueNm = 1350f, torqueRpm = 1400f, ratedRpm = 2000f, sfcLitresPerHpHour = 0.21f, fuelLiters = 600, massKg = 24000f, topSpeedKmh = 62f, powerHp = 320f, gears = 6, cylinders = 6, diesel = true, redlineRpm = 2200f, axles = 3, allWheelDrive = true, coverSize = 'L',
            halfWidth = 2.85f, zFront = 5.15f, zRear = -4.05f, height = 4.5f, cabRoof = 4.5f, cabRear = -3.0f, windshield = 2.57f, platformHeight = 4.45f,
            eyeMid = new Vector3(0f, 0.9f, 4.9f), eyeSpan = 1.2f, pintle = new Vector3(0f, 0.9f, -3.7f), barLength = 3.0f, rearAxleZ = -2.8f,
            healthBonus = 6.5f, antResist = 0.35f, ramSpeed = 2.5f, capacityBonus = 1.5f, gripBonus = 0.3f },
        new TruckSpec { id = "BMP2", secret = true, tracked = true, trackWidth = 0.62f, name = "БМП-2", file = "BMP2", engineName = "УТД-20", year = 1980, vee = false, displacementL = 15.8f, torqueNm = 1000f, torqueRpm = 1500f, ratedRpm = 2600f, sfcLitresPerHpHour = 0.22f, fuelLiters = 460, massKg = 14300f, topSpeedKmh = 95f, powerHp = 300f, gears = 6, cylinders = 6, diesel = true, redlineRpm = 2800f, axles = 3, allWheelDrive = true, coverSize = 'M',
            halfWidth = 1.8f, zFront = 3.5f, zRear = -3.6f, height = 2.4f, cabRoof = 3.28f, cabRear = -1.0f, windshield = 1.4f, platformHeight = 1.95f,
            eyeMid = new Vector3(0f, 0.5f, 3.6f), eyeSpan = 0.8f, pintle = new Vector3(0f, 0.6f, -3.6f), barLength = 3.0f, rearAxleZ = -2.5f,
            healthBonus = 0.75f, antResist = 0.20f, capacityBonus = 0.8f, gripBonus = 0.3f },
    };

    public static TruckSpec Get(string id)
    {
        if (id == SupaCardModels.EscapeId) return SupaCardModels.EscapeSpec;
        if (!string.IsNullOrEmpty(id))
        {
            foreach (var s in All)
                if (s.id == id) return s;
            foreach (var s in Secret)
                if (s.id == id) return s;
        }
        return All[0];
    }

    // Garage list: the normal trucks, then the secret finds the player has unlocked.
    public static System.Collections.Generic.List<TruckSpec> Listed(BaseController baseController)
    {
        var list = new System.Collections.Generic.List<TruckSpec>(All);
        foreach (var s in Secret)
            if (baseController != null && baseController.IsTruckUnlocked(s.id)) list.Add(s);
        return list;
    }

    public static int IndexOf(string id)
    {
        for (int i = 0; i < All.Length; i++)
            if (All[i].id == id) return i;
        return 0;
    }
}
