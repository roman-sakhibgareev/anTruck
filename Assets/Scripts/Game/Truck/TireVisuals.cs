using System.Collections.Generic;
using UnityEngine;

// Placeholder look of the tire ladder until the Blender TIRE_T* shells arrive (Docs/Blender/TIRES_BRIEF.md):
// tread lugs around every wheel from tier 3, and a chain (cross links + side rings) at tier 5. Parented to
// the wheel pivots the CarController already spins, so it follows rotation and steering for free.
public class TireVisuals : MonoBehaviour
{
    CarController car;
    int tier;
    int signature;
    readonly List<GameObject> built = new List<GameObject>();
    static Material lugMaterial, chainMaterial;
    static Mesh cube;

    public void SetTier(int value)
    {
        tier = value;
        signature = 0;
    }

    void Awake() => car = GetComponent<CarController>();

    void LateUpdate()
    {
        if (car == null) return;
        int sig = tier;
        foreach (var w in Pivots()) sig = sig * 31 + (w.mesh != null ? w.mesh.GetHashCode() : 0);
        if (sig == signature) return;
        signature = sig;
        Rebuild();
    }

    struct Pivot
    {
        public Transform mesh;
        public float radius;
    }

    IEnumerable<Pivot> Pivots()
    {
        yield return new Pivot { mesh = car.frontLeftMesh, radius = car.frontLeft.radius * car.frontLeft.transform.lossyScale.y };
        yield return new Pivot { mesh = car.frontRightMesh, radius = car.frontRight.radius * car.frontRight.transform.lossyScale.y };
        yield return new Pivot { mesh = car.rearLeftMesh, radius = car.rearLeft.radius * car.rearLeft.transform.lossyScale.y };
        yield return new Pivot { mesh = car.rearRightMesh, radius = car.rearRight.radius * car.rearRight.transform.lossyScale.y };
        foreach (var extra in car.extraWheels)
            yield return new Pivot { mesh = extra.mesh, radius = car.rearLeft.radius * car.rearLeft.transform.lossyScale.y };
    }

    void Rebuild()
    {
        foreach (var go in built) if (go != null) Destroy(go);
        built.Clear();
        if (tier < 3) return;
        EnsureResources();
        foreach (var p in Pivots())
        {
            if (p.mesh == null) continue;
            var root = new GameObject("TirePlaceholder_T" + tier).transform;
            root.SetParent(p.mesh, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            // Counter the pivot's scale so sizes below are metres.
            var s = p.mesh.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.001f, s.x), 1f / Mathf.Max(0.001f, s.y), 1f / Mathf.Max(0.001f, s.z));
            built.Add(root.gameObject);
            float r = p.radius;
            float width = r * 0.7f;
            int lugs = tier == 3 ? 14 : tier == 4 ? 18 : 18;
            float lugSize = tier == 3 ? 0.14f : 0.2f;
            if (tier >= 3)
                for (int i = 0; i < lugs; i++)
                    Piece(root, lugMaterial, i * 360f / lugs, r, new Vector3(width, lugSize * r * 0.9f, lugSize * r * 1.2f));
            if (tier >= 5)
            {
                // Cross links over the tread, and a ring on each side.
                for (int i = 0; i < 24; i++)
                    Piece(root, chainMaterial, i * 15f, r * 1.04f, new Vector3(width * 1.1f, 0.03f * r, 0.12f * r));
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 24; i++)
                    {
                        var ring = Piece(root, chainMaterial, i * 15f + 7.5f, r * 1.0f, new Vector3(0.05f * r, 0.08f * r, 0.15f * r));
                        ring.localPosition += new Vector3(side * width * 0.52f, 0f, 0f);
                    }
            }
        }
    }

    // A box on the wheel circumference at 'angle' (axle along local X).
    static Transform Piece(Transform parent, Material material, float angle, float radius, Vector3 size)
    {
        var go = new GameObject("p");
        go.transform.SetParent(parent, false);
        float a = angle * Mathf.Deg2Rad;
        go.transform.localPosition = new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
        go.transform.localRotation = Quaternion.Euler(90f - angle, 0f, 0f);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = cube;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static void EnsureResources()
    {
        if (cube == null)
        {
            var prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
        }
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (lugMaterial == null) lugMaterial = Make(shader, new Color(0.08f, 0.08f, 0.08f), 0.1f, 0f);
        if (chainMaterial == null) chainMaterial = Make(shader, new Color(0.55f, 0.55f, 0.58f), 0.6f, 0.8f);
    }

    static Material Make(Shader shader, Color color, float smooth, float metal)
    {
        var m = new Material(shader) { name = "TirePlaceholder" };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return m;
    }
}
