using UnityEngine;

// Joke for an empty tank: a fishing rod sticks out of the front of the truck with a carrot on a line that
// sways in front of it (the truck "runs on the carrot"; see TruckFuel / CarController.crawlSpeedKmh).
// Built from primitives at runtime for every chassis, sized by its TruckSpec, shown only while the tank is dry.
// Placeholder: a proper model is requested in Docs/Blender/REQUESTS.md (CARROT_ROD).
[RequireComponent(typeof(TruckEntity))]
public class CarrotRod : MonoBehaviour
{
    static readonly Color Wood = new Color(0.42f, 0.28f, 0.14f);
    static readonly Color Line = new Color(0.9f, 0.9f, 0.85f);
    static readonly Color Orange = new Color(0.95f, 0.45f, 0.08f);
    static readonly Color Leaf = new Color(0.2f, 0.6f, 0.15f);

    TruckEntity entity;
    GameObject root;
    Transform swing;
    string builtChassis;
    float phase;

    void Awake() { phase = Random.value * 6.28f; }

    void LateUpdate()
    {
        if (entity == null) entity = GetComponent<TruckEntity>();
        var fuel = entity.Fuel;
        bool show = fuel != null && entity.IsAlive && fuel.IsEmpty && !(entity.Loadout != null && entity.Loadout.Previewing);
        string chassis = entity.Chassis != null && !string.IsNullOrEmpty(entity.Chassis.Current) ? entity.Chassis.Current : TruckSpecs.StartingTruck;
        if (!show)
        {
            if (root != null) root.SetActive(false);
            return;
        }
        if (root == null || chassis != builtChassis) Build(chassis);
        root.SetActive(true);
        // Gentle sway, a bit more with speed (the carrot trails and bobs).
        float speed = entity.Car != null ? Mathf.Clamp01(entity.Car.SpeedKmh / 6f) : 0f;
        float t = Time.time * 2.2f + phase;
        swing.localRotation = Quaternion.Euler(Mathf.Sin(t) * 7f - 6f * speed, 0f, Mathf.Sin(t * 0.73f + 1f) * 9f);
    }

    void Build(string chassis)
    {
        if (root != null) Destroy(root);
        builtChassis = chassis;
        var spec = TruckSpecs.Get(chassis);
        float s = spec.halfWidth / 0.97f;
        root = new GameObject("CarrotRod");
        root.transform.SetParent(transform, false);
        // Mount on the front of the hood, a little off-centre to the passenger side.
        var mount = new GameObject("Mount").transform;
        mount.SetParent(root.transform, false);
        mount.localPosition = new Vector3(spec.halfWidth * 0.45f, spec.height * 0.45f, spec.zFront - 0.25f * s);
        mount.localRotation = Quaternion.Euler(-38f, 0f, 0f);   // leans forward and up (local +Z becomes forward-up)

        float len = 2.3f * s;
        bool kitRod = KitModel.Spawn("CARROT_ROD", mount, Vector3.zero, Quaternion.identity, s) != null;
        if (!kitRod)
        {
        Part(mount, PrimitiveType.Cube, "Base", new Vector3(0f, -0.05f, -0.1f), new Vector3(0.22f, 0.12f, 0.3f) * s, Color.black);
        var rod = Part(mount, PrimitiveType.Cylinder, "Rod", new Vector3(0f, 0f, len * 0.5f), new Vector3(0.05f, len * 0.5f, 0.05f) * 1f, Wood);
        rod.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rod.localScale = new Vector3(0.05f * s, len * 0.5f, 0.05f * s);
        Part(mount, PrimitiveType.Sphere, "Reel", new Vector3(0.07f * s, 0.02f, 0.25f * s), Vector3.one * 0.12f * s, Color.black);
        }

        // Hanging line + carrot swing about the rod tip.
        var tip = new GameObject("Tip").transform;
        tip.SetParent(mount, false);
        tip.localPosition = new Vector3(0f, 0f, len);
        tip.localRotation = Quaternion.Inverse(mount.localRotation);   // hang straight down in truck space
        swing = new GameObject("Swing").transform;
        swing.SetParent(tip, false);
        float drop = 0.9f * s;
        if (KitModel.Spawn("CARROT", swing, Vector3.zero, Quaternion.identity, s) != null) return;
        var line = Part(swing, PrimitiveType.Cylinder, "Line", new Vector3(0f, -drop * 0.5f, 0f), new Vector3(0.012f, drop * 0.5f, 0.012f), Line);
        var carrot = Part(swing, PrimitiveType.Capsule, "Carrot", new Vector3(0f, -drop - 0.22f * s, 0f), new Vector3(0.16f * s, 0.2f * s, 0.16f * s), Orange);
        carrot.localRotation = Quaternion.identity;
        for (int i = 0; i < 3; i++)
        {
            var leaf = Part(swing, PrimitiveType.Cube, "Leaf", new Vector3((i - 1) * 0.04f * s, -drop + 0.1f * s, 0f), new Vector3(0.025f, 0.16f, 0.025f) * s, Leaf);
            leaf.localRotation = Quaternion.Euler(0f, 0f, (i - 1) * 25f);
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
        var src = GetComponent<FuelTankVisuals>();
        var m = src != null && src.material != null ? new Material(src.material) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.color = color;
        Ps1Style.Born(m, true);
        r.sharedMaterial = m;
        return go.transform;
    }
}
