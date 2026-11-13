using System.Collections.Generic;
using UnityEngine;

// Shows the installed fuel tank part on the truck. Three tiers, every one built for each chassis
// (sizes and positions come from the chassis' TruckSpec, so the same part looks right on a GAZ-AA
// and on a KrAZ):
//   T1  one big steel saddle tank on the left frame rail (next to the stock tank),
//   T2  a saddle tank on each side of the frame,
//   T3  large saddle tanks both sides, a cross-mounted tank under the rear of the bed and two
//       jerrycans strapped to the left side of the bed.
// A Blender model named FT_<TruckId>_T<tier> (origin = truck origin, so it drops in unrotated and
// unscaled) replaces the placeholder of that chassis and tier; see Docs/Blender/FUEL_BRIEF.md.
public class FuelTankVisuals : MonoBehaviour
{
    [Tooltip("Lit material for the placeholders (tinted per piece).")]
    public Material material;
    [Tooltip("Blender models FT_<TruckId>_T<tier>; placeholders where one is missing.")]
    public GameObject[] models = new GameObject[0];

    static readonly Color TankSteel = new Color(0.30f, 0.33f, 0.28f);
    static readonly Color TankDark = new Color(0.14f, 0.15f, 0.14f);
    static readonly Color Strap = new Color(0.10f, 0.10f, 0.10f);
    static readonly Color Brass = new Color(0.72f, 0.55f, 0.2f);
    static readonly Color Jerrycan = new Color(0.36f, 0.4f, 0.2f);

    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    TruckEntity entity;
    GameObject built;
    string builtKey;

    public int Tier { get; private set; }

    void LateUpdate()
    {
        if (entity == null) entity = GetComponent<TruckEntity>();
        if (entity == null || entity.Loadout == null) return;
        var part = entity.Loadout.Get(PartSlot.Fuel);
        int tier = part == null ? 0 : part.visual == PartVisual.FuelTank1 ? 1 : part.visual == PartVisual.FuelTank2 ? 2 : part.visual == PartVisual.FuelTank3 ? 3 : 0;
        string chassis = entity.Chassis != null && !string.IsNullOrEmpty(entity.Chassis.Current) ? entity.Chassis.Current : TruckSpecs.StartingTruck;
        string key = chassis + ":" + tier;
        if (key == builtKey) return;
        builtKey = key;
        Tier = tier;
        if (built != null) Destroy(built);
        built = null;
        if (tier == 0) return;

        built = new GameObject("FuelTanks");
        built.transform.SetParent(transform, false);
        var model = FindModel(chassis, tier);
        if (model != null)
        {
            var go = Instantiate(model, built.transform, false);
            WeaponStand.MakeMoving(go);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            return;
        }
        BuildPlaceholder(built.transform, TruckSpecs.Get(chassis), tier);
    }

    GameObject FindModel(string chassis, int tier)
    {
        string name = $"FT_{chassis}_T{tier}";
        foreach (var m in models)
            if (m != null && m.name == name) return m;
        return null;
    }

    // ---------- Placeholders ----------

    void BuildPlaceholder(Transform root, TruckSpec spec, int tier)
    {
        float s = spec.halfWidth / 0.97f;          // size scale against the GAZ-AA
        float y = 0.62f * s;
        float z = (spec.cabRear + spec.rearAxleZ) * 0.5f + 0.15f * s;
        float x = spec.halfWidth - 0.44f * s;
        float len = (tier >= 2 ? 1.25f : 1.0f) * s + (tier == 3 ? 0.15f * s : 0f);
        var size = new Vector3(0.30f * s, (tier >= 2 ? 0.52f : 0.44f) * s, len);

        Saddle(root, "Left", new Vector3(-x, y, z), size, s);
        if (tier >= 2) Saddle(root, "Right", new Vector3(x, y, z), size, s);
        if (tier < 3) return;

        // Cross tank under the rear of the bed, on two brackets.
        float rz = spec.zRear + 0.95f * s;
        float ry = 0.52f * s;
        float span = (spec.halfWidth - 0.35f * s) * 2f;
        var drum = Part(root, PrimitiveType.Cylinder, "CrossTank", new Vector3(0f, ry, rz), new Vector3(0.5f * s, span * 0.5f, 0.5f * s), TankSteel);
        drum.localRotation = Quaternion.Euler(0f, 0f, 90f);
        foreach (var bx in new[] { -0.25f, 0.25f })
        {
            Part(root, PrimitiveType.Cube, "Bracket", new Vector3(bx * span, ry, rz), new Vector3(0.06f * s, 0.7f * s, 0.62f * s), Strap);
        }
        Part(root, PrimitiveType.Cylinder, "Filler", new Vector3(span * 0.5f - 0.08f * s, ry + 0.27f * s, rz), new Vector3(0.12f * s, 0.04f * s, 0.12f * s), Brass);

        // Two jerrycans strapped to the left side of the bed behind the cab.
        float jy = spec.platformHeight - 0.05f * s;
        for (int i = 0; i < 2; i++)
        {
            float jz = spec.cabRear - (0.45f + i * 0.4f) * s;
            Part(root, PrimitiveType.Cube, "Jerrycan", new Vector3(-(spec.halfWidth + 0.1f * s), jy, jz), new Vector3(0.14f * s, 0.46f * s, 0.34f * s), Jerrycan);
            Part(root, PrimitiveType.Cube, "JerrycanCap", new Vector3(-(spec.halfWidth + 0.1f * s), jy + 0.26f * s, jz + 0.08f * s), new Vector3(0.08f * s, 0.06f * s, 0.08f * s), Strap);
        }
    }

    // A rectangular steel saddle tank with two straps, a filler cap and a fuel line stub.
    void Saddle(Transform root, string side, Vector3 center, Vector3 size, float s)
    {
        var tank = new GameObject("SaddleTank_" + side).transform;
        tank.SetParent(root, false);
        tank.localPosition = center;
        float outward = Mathf.Sign(center.x);
        Part(tank, PrimitiveType.Cube, "Body", Vector3.zero, size, TankSteel);
        foreach (var f in new[] { -0.3f, 0.3f })
            Part(tank, PrimitiveType.Cube, "Strap", new Vector3(0f, -0.02f * s, f * size.z), new Vector3(size.x + 0.03f * s, size.y + 0.04f * s, 0.05f * s), Strap);
        Part(tank, PrimitiveType.Cylinder, "Cap", new Vector3(outward * (size.x * 0.5f + 0.01f * s), size.y * 0.2f, size.z * 0.3f), new Vector3(0.1f * s, 0.02f * s, 0.1f * s), Brass).localRotation = Quaternion.Euler(0f, 0f, 90f);
        Part(tank, PrimitiveType.Cylinder, "Line", new Vector3(-outward * 0.02f * s, -size.y * 0.5f - 0.05f * s, -size.z * 0.4f), new Vector3(0.05f * s, 0.07f * s, 0.05f * s), TankDark);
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
