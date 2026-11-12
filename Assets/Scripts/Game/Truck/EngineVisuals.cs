using System.Collections.Generic;
using UnityEngine;

// Placeholder look of the engine upgrades until a Blender kit exists (Docs/Blender/REQUESTS.md, "Engine upgrades"):
// stage 2 = an exhaust stack behind the cab, stage 3 = a turbo drum on the hood, engine swap = a bulging hood block.
// Plain primitives, parented to the truck. Added to the truck by TruckEntity.Awake.
public class EngineVisuals : MonoBehaviour
{
    TruckEngine engine;
    // Rebuilt only when the engine, stage or chassis changes (no per-frame string or GetComponent).
    int builtEngine = -1, builtStage = -1;
    string builtChassis;
    TruckChassis chassis;
    bool chassisLooked;
    readonly List<GameObject> built = new List<GameObject>();
    static Material steel, dark;

    void Awake() => engine = GetComponent<TruckEngine>();

    void LateUpdate()
    {
        if (engine == null) return;
        if (!chassisLooked) { chassis = GetComponent<TruckChassis>(); chassisLooked = true; }
        int index = engine.EngineIndex, stage = engine.Stage;
        string chassisName = chassis != null ? chassis.Current : null;
        if (index == builtEngine && stage == builtStage && chassisName == builtChassis) return;
        builtEngine = index; builtStage = stage; builtChassis = chassisName;
        Rebuild(TruckSpecs.Get(chassis != null ? chassis.Current : null));
    }

    void Rebuild(TruckSpec spec)
    {
        foreach (var go in built) if (go != null) Destroy(go);
        built.Clear();
        if (engine.EngineIndex == 0 && engine.Stage < 2) return;
        EnsureMaterials();
        float front = spec.zFront;
        float ks = spec.halfWidth / 0.97f;   // the Blender kit is GAZ-AA sized
        if (engine.EngineIndex > 0)
        {
            if (!Kit("ENG_Swap_Block", new Vector3(0f, spec.height * 0.62f - 0.14f, front - 0.9f), ks))
            Piece(PrimitiveType.Cube, dark, new Vector3(0f, spec.height * 0.62f, front - 0.9f), new Vector3(spec.halfWidth * 1.1f, 0.28f, 1.1f), Vector3.zero);
        }
        if (engine.Stage >= 2)
        {
            float x = spec.halfWidth + 0.05f;
            if (!Kit("ENG_Stage2_Exhaust", new Vector3(x, spec.cabRoof * 0.85f - 0.45f, spec.cabRear + 0.1f), ks))
            Piece(PrimitiveType.Cylinder, steel, new Vector3(x, spec.cabRoof * 0.85f, spec.cabRear + 0.1f), new Vector3(0.12f, 0.9f, 0.12f), Vector3.zero);
        }
        if (engine.Stage >= 3 && !Kit("ENG_Stage3_Turbo", new Vector3(-spec.halfWidth * 0.45f, spec.height * 0.72f - 0.1f, front - 0.9f), ks))
            Piece(PrimitiveType.Cylinder, steel, new Vector3(-spec.halfWidth * 0.45f, spec.height * 0.72f, front - 0.9f), new Vector3(0.3f, 0.2f, 0.3f), new Vector3(0f, 0f, 90f));
    }

    // The Blender kit piece (Assets/Resources/Kit), origin = mount point; false when the file is missing.
    bool Kit(string name, Vector3 position, float scale)
    {
        var go = KitModel.Spawn(name, transform, position, Quaternion.identity, scale);
        if (go == null) return false;
        built.Add(go);
        return true;
    }

    void Piece(PrimitiveType type, Material material, Vector3 position, Vector3 scale, Vector3 euler)
    {
        var go = Ps1Style.Primitive(type);
        go.name = "EnginePlaceholder";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        built.Add(go);
    }

    static void EnsureMaterials()
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (steel == null) steel = Make(shader, new Color(0.6f, 0.6f, 0.64f), 0.6f, 0.8f);
        if (dark == null) dark = Make(shader, new Color(0.14f, 0.15f, 0.12f), 0.2f, 0.3f);
    }

    static Material Make(Shader shader, Color color, float smooth, float metal)
    {
        var m = new Material(shader) { name = "EnginePlaceholder" };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return Ps1Style.Born(m, true);
    }
}
