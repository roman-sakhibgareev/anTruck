using UnityEngine;

// The models the secret sites dress themselves with (trees, fences, gates, sandbags, the larva...). The FBX files live in
// Assets/Models, which are not loaded at runtime, so one asset (Resources/Secret/SecretKit.asset, made by
// Editor/SecretKitBuilder) keeps the references. Missing entries are skipped.
public class SecretKit : ScriptableObject
{
    [System.Serializable]
    public struct Entry { public string name; public GameObject prefab; }

    public Entry[] entries;
    static SecretKit inst;
    static bool tried;

    public static readonly string[] Names =
    {
        "Tree_Spruce", "Tree_Spruce_Small", "Tree_Birch_A", "Tree_Birch_Small", "Tree_Oak", "Tree_Willow", "Tree_Maple_Autumn", "Tree_Pine", "Tree_Dead", "Stump", "Log_Pile_Fallen",
        "Fence_Concrete_Slab", "Fence_Corrugated_Metal", "Fence_Wire_Mesh", "Gate_Metal_Soviet", "Barbed_Wire_Roll", "Sandbag_Nest", "Sandbag_Wall",
        "Hedgehog_Antitank", "Concrete_Barriers", "Tent_Military", "Streetlamp_Soviet", "A04_Larva",
        "Radio_Mast", "Transformer_Substation", "Fuel_Tank_Horizontal", "Pipe_Stack", "Cable_Drum", "Gas_Cylinders", "Silo_Concrete",
        "SX_Kit", "BMP2", "Killdozer", "Ammo_Crates_Stack", "Jerrycans_Group", "Campfire_Logs", "Van_UAZ452_Bukhanka", "Trailer_Tank_Rusty", "Tractor_Old",
    };

    public static GameObject Get(string name)
    {
        if (!tried) { tried = true; inst = Resources.Load<SecretKit>("Secret/SecretKit"); }
        if (inst == null || inst.entries == null) return null;
        if (name.StartsWith("SX_") && name != "SX_Kit")       // a part of the Blender secret-sites FBX
        {
            var kit = Get("SX_Kit");
            var part = kit == null ? null : kit.transform.Find(name);
            return part == null ? null : part.gameObject;
        }
        foreach (var e in inst.entries) if (e.name == name) return e.prefab;
        return null;
    }

    // Instance of a kit model (null when the kit lacks it).
    public static GameObject Spawn(string name, Transform parent, Vector3 pos, float yaw, float scale = 1f)
    {
        var p = Get(name);
        if (p == null) return null;
        var go = Instantiate(p, parent, false);
        go.name = name;
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = Vector3.one * scale;
        return go;
    }

    // Size of a kit model (its renderers' bounds at identity), for fitting fences.
    public static Vector3 Size(string name)
    {
        var g = Spawn(name, null, new Vector3(0f, -5000f, 0f), 0f);
        if (g == null) return Vector3.one;
        bool any = false; Bounds b = default;
        foreach (var r in g.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        Destroy(g);
        return any ? b.size : Vector3.one;
    }

    // Box collider fitted to an instance (in its own space), on the Scenery layer.
    public static BoxCollider AddBox(GameObject go, float shrink = 0f)
    {
        bool any = false;
        Bounds b = default;
        var inv = go.transform.worldToLocalMatrix;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            var mb = mf.sharedMesh.bounds;
            var m = inv * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var q = m.MultiplyPoint3x4(c);
                if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q);
            }
        }
        if (!any) return null;
        var holder = new GameObject("Col") { layer = MapLayers.Scenery };
        holder.transform.SetParent(go.transform, false);
        var bc = holder.AddComponent<BoxCollider>();
        bc.center = b.center;
        bc.size = b.size - new Vector3(shrink, 0f, shrink);
        return bc;
    }
}
