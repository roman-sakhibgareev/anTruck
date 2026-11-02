using UnityEngine;

// A POI building in the model showcase scene (ModelShowcaseBuilder). The buildings have no model files: their meshes
// come from PoiGeometry at runtime, so this rebuilds the mesh in edit and play mode from the stored spec. The mesh,
// materials and child object are never saved into the scene.
[ExecuteAlways]
public class PoiShowcaseModel : MonoBehaviour
{
    public PoiBuildingSpec spec;
    public int seed;
    public int stage;           // 0-3 = damage stages, 4 = rubble
    public float plinth = 0.6f;

    GameObject view;
    Mesh mesh;

    void OnEnable() => Rebuild();
    void OnDisable() => Free();   // (no OnValidate rebuild: DestroyImmediate is not allowed there; toggle the component instead)

    public void Rebuild()
    {
        Free();
        if (spec.width <= 0f && spec.floorH <= 0f) return;
        var data = stage >= 4
            ? PoiGeometry.Rubble(spec, seed, plinth, new Vector3(PoiGeometry.Hash(seed, 77) - 0.5f, 0f, PoiGeometry.Hash(seed, 78) - 0.5f))
            : PoiGeometry.Build(spec, seed, plinth);
        mesh = data.ToMesh("PoiShowcase", stage >= 4 ? -1 : stage);
        mesh.hideFlags = HideFlags.DontSave;
        view = new GameObject("View") { hideFlags = HideFlags.DontSave };
        view.transform.SetParent(transform, false);
        view.AddComponent<MeshFilter>().sharedMesh = mesh;
        view.AddComponent<MeshRenderer>().sharedMaterials = PoiMaterials.For(spec);
    }

    void Free()
    {
        if (view != null) { if (Application.isPlaying) Destroy(view); else DestroyImmediate(view); }
        if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
        view = null;
        mesh = null;
    }
}
