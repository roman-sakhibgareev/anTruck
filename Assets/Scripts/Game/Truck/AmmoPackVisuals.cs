using System.Collections.Generic;
using UnityEngine;

// Shows the installed ammo packs on the truck: four slots at the corners of the bed (front left,
// front right, rear left, rear right), one look per ammo kind:
//   explosive  olive crate with a yellow band,
//   piercing   steel crate with a belt of long rounds looped on top,
//   poison     upright green drum,
//   fire       red cylinder tank lying across the bed.
// Sizes come from the chassis' TruckSpec, so the same pack fits a GAZ-AA and a KrAZ. Blender models
// replace the placeholders: AP_<TruckId>_S<slot 1-4>_<Type> (one slot of one truck), else the shared
// AP_<Type> placed at the slot point (see Docs/Blender/AMMO_PACKS_BRIEF.md). Garage previews show
// through TruckAmmo.DisplayType. The packs weigh the truck down a little (SetPayload "ammo").
public class AmmoPackVisuals : MonoBehaviour
{
    [Tooltip("Lit material for the placeholders (tinted per piece); null = URP Lit.")]
    public Material material;
    [Tooltip("Blender models AP_...; placeholders where one is missing.")]
    public GameObject[] models = new GameObject[0];
    [Tooltip("Weight of one pack with its rounds, kg.")]
    public float kgPerPack = 18f;

    static readonly Color Olive = new Color(0.27f, 0.31f, 0.18f);
    static readonly Color Steel = new Color(0.36f, 0.38f, 0.4f);
    static readonly Color Dark = new Color(0.1f, 0.1f, 0.1f);
    static readonly Color Brass = new Color(0.78f, 0.6f, 0.22f);

    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    TruckEntity entity;
    GameObject built;
    string builtKey;
    float appliedKg = -1f;

    // Where a pack slot sits on the bed, truck-local. Garage hotspots use it too.
    public static Vector3 SlotPosition(TruckSpec spec, int slot)
    {
        float side = (slot & 1) == 0 ? -1f : 1f;
        if (TruckPlatforms.BedBox(spec.id, out float floor, out float front, out float rear, out float halfX))
        {
            // Sit on the measured bed floor, inside the side boards and clear of the headboard / tailgate.
            float s = BedScale(spec);
            float bx = Mathf.Max(0.1f, halfX - 0.28f - 0.3f * s);
            float bz = slot < 2 ? front - 0.2f - 0.4f * s : rear + 0.2f + 0.4f * s;
            return new Vector3(side * bx, floor, bz);
        }
        float x = side * (spec.halfWidth - 0.45f);
        float z = slot < 2 ? spec.cabRear - 0.65f : spec.zRear + 0.65f;
        return new Vector3(x, spec.platformHeight, z);
    }

    // The shared kit is modelled for the GAZ-AA bed (inner half width ~1.0): scale it to the chassis' bed, not the body width.
    public static float BedScale(TruckSpec spec)
    {
        if (TruckPlatforms.BedBox(spec.id, out _, out _, out _, out float halfX)) return Mathf.Clamp(halfX / 1.0f, 0.8f, 1.3f);
        return spec.halfWidth / 0.97f;
    }

    void LateUpdate()
    {
        if (entity == null) entity = GetComponent<TruckEntity>();
        if (entity == null || entity.Ammo == null) return;
        var ammo = entity.Ammo;
        string chassis = entity.Chassis != null && !string.IsNullOrEmpty(entity.Chassis.Current) ? entity.Chassis.Current : TruckSpecs.StartingTruck;
        string key = chassis;
        int packs = 0;
        for (int i = 0; i < AmmoInfo.Slots; i++)
        {
            key += ":" + (int)ammo.DisplayType(i);
            if (ammo.PackType(i) != AmmoType.Standard) packs++;
        }
        UpdatePayload(chassis, packs);
        if (key == builtKey) return;
        builtKey = key;
        if (built != null) Destroy(built);
        built = null;

        var spec = TruckSpecs.Get(chassis);
        for (int i = 0; i < AmmoInfo.Slots; i++)
        {
            var type = ammo.DisplayType(i);
            if (type == AmmoType.Standard) continue;
            if (built == null)
            {
                built = new GameObject("AmmoPacks");
                built.transform.SetParent(transform, false);
            }
            var slotRoot = new GameObject("Pack" + (i + 1) + "_" + type).transform;
            slotRoot.SetParent(built.transform, false);
            slotRoot.localPosition = SlotPosition(spec, i);
            // Face the bed's outside edge so labels and straps read from the side.
            if (!PlaceModel(slotRoot, spec, chassis, i, type)) BuildPlaceholder(slotRoot, spec, i, type);
        }
    }

    void UpdatePayload(string chassis, int packs)
    {
        float kg = packs * kgPerPack;
        if (Mathf.Approximately(kg, appliedKg) || entity.Car == null) return;
        appliedKg = kg;
        var spec = TruckSpecs.Get(chassis);
        entity.Car.SetPayload("ammo", kg, new Vector3(0f, spec.platformHeight + 0.3f, (spec.cabRear + spec.zRear) * 0.5f));
    }

    bool PlaceModel(Transform slotRoot, TruckSpec spec, string chassis, int slot, AmmoType type)
    {
        // A per-truck, per-slot model is built at the truck origin (like the fuel tanks), the shared one at the slot.
        var own = FindModel($"AP_{chassis}_S{slot + 1}_{type}");
        if (own != null)
        {
            var go = Instantiate(own, slotRoot.parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            return true;
        }
        var shared = FindModel($"AP_{type}");
        if (shared == null) return false;
        var inst = Instantiate(shared, slotRoot, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        // The shared kit is modelled for the GAZ-AA bed (halfWidth 0.97): scale it to the chassis.
        inst.transform.localScale = Vector3.one * BedScale(spec);
        return true;
    }

    GameObject FindModel(string name)
    {
        foreach (var m in models)
            if (m != null && m.name == name) return m;
        return null;
    }

    // ---------- Placeholders ----------

    void BuildPlaceholder(Transform root, TruckSpec spec, int slot, AmmoType type)
    {
        float s = BedScale(spec);
        float side = (slot & 1) == 0 ? -1f : 1f;
        Color tint = AmmoInfo.Tint(type);
        switch (type)
        {
            case AmmoType.Explosive:
                Part(root, PrimitiveType.Cube, "Crate", new Vector3(0f, 0.17f * s, 0f), new Vector3(0.5f * s, 0.34f * s, 0.36f * s), Olive);
                Part(root, PrimitiveType.Cube, "Band", new Vector3(0f, 0.17f * s, 0f), new Vector3(0.52f * s, 0.08f * s, 0.38f * s), tint);
                Part(root, PrimitiveType.Cube, "Handle", new Vector3(0f, 0.37f * s, 0f), new Vector3(0.22f * s, 0.04f * s, 0.05f * s), Dark);
                break;
            case AmmoType.Piercing:
                Part(root, PrimitiveType.Cube, "Crate", new Vector3(0f, 0.13f * s, 0f), new Vector3(0.5f * s, 0.26f * s, 0.3f * s), Steel);
                // A belt of long rounds draped over the front of the crate; it hangs from a pivot and swings with the truck (item 10).
                var pivot = new GameObject("BeltPivot").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(0f, 0.3f * s, 0.12f * s * side);
                pivot.gameObject.AddComponent<AmmoBeltSway>();
                for (int i = 0; i < 6; i++)
                {
                    var r = Part(pivot, PrimitiveType.Cylinder, "Round", new Vector3(-0.2f * s + i * 0.08f * s, -0.03f * s, 0f), new Vector3(0.045f * s, 0.07f * s, 0.045f * s), tint);
                    r.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
                Part(pivot, PrimitiveType.Cube, "Belt", new Vector3(0f, -0.03f * s, 0f), new Vector3(0.5f * s, 0.03f * s, 0.05f * s), Dark);
                break;
            case AmmoType.Poison:
                Part(root, PrimitiveType.Cylinder, "Drum", new Vector3(0f, 0.27f * s, 0f), new Vector3(0.34f * s, 0.27f * s, 0.34f * s), tint * 0.55f);
                Part(root, PrimitiveType.Cylinder, "Lid", new Vector3(0f, 0.55f * s, 0f), new Vector3(0.36f * s, 0.02f * s, 0.36f * s), Steel);
                Part(root, PrimitiveType.Cylinder, "Ring", new Vector3(0f, 0.3f * s, 0f), new Vector3(0.36f * s, 0.02f * s, 0.36f * s), Dark);
                break;
            case AmmoType.Electric:
                Part(root, PrimitiveType.Cube, "Case", new Vector3(0f, 0.15f * s, 0f), new Vector3(0.46f * s, 0.3f * s, 0.34f * s), Dark);
                Part(root, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.15f * s, 0f), new Vector3(0.48f * s, 0.06f * s, 0.36f * s), tint);
                Part(root, PrimitiveType.Cylinder, "TermL", new Vector3(-0.14f * s, 0.34f * s, 0f), new Vector3(0.05f * s, 0.04f * s, 0.05f * s), Brass);
                Part(root, PrimitiveType.Cylinder, "TermR", new Vector3(0.14f * s, 0.34f * s, 0f), new Vector3(0.05f * s, 0.04f * s, 0.05f * s), Brass);
                break;
            case AmmoType.Frozen:
                Part(root, PrimitiveType.Cube, "Box", new Vector3(0f, 0.16f * s, 0f), new Vector3(0.5f * s, 0.32f * s, 0.34f * s), tint * 0.6f);
                Part(root, PrimitiveType.Cube, "Lid", new Vector3(0f, 0.33f * s, 0f), new Vector3(0.52f * s, 0.03f * s, 0.36f * s), Steel);
                Part(root, PrimitiveType.Cube, "Latch", new Vector3(0f, 0.2f * s, 0.18f * s * side), new Vector3(0.08f * s, 0.06f * s, 0.02f * s), Dark);
                break;
            default:
                var tank = Part(root, PrimitiveType.Cylinder, "Tank", new Vector3(0f, 0.21f * s, 0f), new Vector3(0.3f * s, 0.3f * s, 0.3f * s), tint * 0.7f);
                tank.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var cap = Part(root, PrimitiveType.Cylinder, "Cap", new Vector3(0.3f * s * side, 0.21f * s, 0f), new Vector3(0.12f * s, 0.03f * s, 0.12f * s), Brass);
                cap.localRotation = Quaternion.Euler(0f, 0f, 90f);
                Part(root, PrimitiveType.Cube, "Strap", new Vector3(-0.12f * s, 0.21f * s, 0f), new Vector3(0.04f * s, 0.34f * s, 0.34f * s), Dark);
                Part(root, PrimitiveType.Cube, "Strap", new Vector3(0.12f * s, 0.21f * s, 0f), new Vector3(0.04f * s, 0.34f * s, 0.34f * s), Dark);
                break;
        }
    }

    Transform Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 size, Color color)
    {
        var go = Ps1Style.Primitive(type);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = MaterialFor(color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return go.transform;
    }

    Material MaterialFor(Color color)
    {
        if (materials.TryGetValue(color, out var m)) return m;
        m = material != null ? new Material(material) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.color = color;
        Ps1Style.Born(m, true);
        materials[color] = m;
        return m;
    }
}

// Swings a hanging piece like a pendulum from the world acceleration of its pivot (no physics, cheap).
public class AmmoBeltSway : MonoBehaviour
{
    Vector3 lastPos, lastVel, tilt, tiltVel;
    bool init;
    public bool yawOnly;   // hang under world gravity: only the parent's heading is followed, not its pitch

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 pos = transform.parent.TransformPoint(transform.localPosition);
        if (!init) { lastPos = pos; init = true; return; }
        Vector3 vel = (pos - lastPos) / dt;
        Vector3 acc = Vector3.ClampMagnitude((vel - lastVel) / dt, 40f);
        if (float.IsNaN(acc.x + acc.y + acc.z)) { lastVel = Vector3.zero; tilt = tiltVel = Vector3.zero; return; }
        lastPos = pos; lastVel = vel;
        Vector3 local = transform.parent.InverseTransformDirection(acc);
        // tilt.x pitches with forward accel, tilt.z rolls with sideways accel; spring + damping.
        Vector3 target = new Vector3(local.z, 0f, -local.x) * 1.2f;
        tiltVel += ((target - tilt) * 60f - tiltVel * 5f) * dt;
        tilt = Vector3.ClampMagnitude(tilt + tiltVel * dt, 35f);
        if (yawOnly) transform.rotation = Quaternion.Euler(0f, transform.parent.eulerAngles.y, 0f) * Quaternion.Euler(tilt.x, 0f, tilt.z);
        else transform.localRotation = Quaternion.Euler(tilt.x, 0f, tilt.z);
    }
}
