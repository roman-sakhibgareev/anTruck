using UnityEngine;

// A hanging ammo belt on a belt-fed machine gun (ROADMAP_2026_11 item 10): a short chain of brass rounds on a link strip
// that hangs from the receiver side and swings with the gun's own movement (AmmoBeltSway = pendulum from the anchor's
// acceleration, so turning, pitching and the truck's bumps all move it). Procedural; no Blender model needed.
public static class GunBelt
{
    static bool BeltFed(string id) => id != null && (id.StartsWith("maxim") || id.StartsWith("dshk") || id.StartsWith("kpvt") || id.StartsWith("zu23"));

    public static void Attach(string weaponId, Transform pitch)
    {
        if (pitch == null || !BeltFed(weaponId) || pitch.Find("GunBelt") != null) return;
        // Anchor: left side of the gun's mesh, mid height, a little behind the centre.
        Bounds b = default; bool any = false;
        foreach (var r in pitch.GetComponentsInChildren<MeshRenderer>())
        {
            var lb = r.bounds;
            if (!any) { b = lb; any = true; } else b.Encapsulate(lb);
        }
        if (!any) return;
        Vector3 anchorWorld = new Vector3(b.min.x, b.center.y, b.center.z - b.extents.z * 0.2f);
        float size = Mathf.Clamp(b.size.magnitude * 0.05f, 0.03f, 0.09f);

        var pivot = new GameObject("GunBelt").transform;
        pivot.SetParent(pitch, false);
        pivot.position = anchorWorld;
        var sway = pivot.gameObject.AddComponent<AmmoBeltSway>();
        sway.yawOnly = true;
        var brass = PoiMaterials.Get("Mat_GunBelt_Brass", new Color(0.72f, 0.55f, 0.2f), 0.4f);
        var link = PoiMaterials.Get("Mat_GunBelt_Link", new Color(0.18f, 0.18f, 0.17f), 0.2f);
        for (int i = 0; i < 9; i++)
        {
            float y = -size * 1.4f * (i + 0.5f);
            float bend = Mathf.Sin(i * 0.5f) * size * 0.2f;
            Piece(pivot, PrimitiveType.Cube, new Vector3(bend, y, 0f), new Vector3(size * 0.45f, size * 1.1f, size * 0.9f), link);          // link strip
            var round = Piece(pivot, PrimitiveType.Cylinder, new Vector3(bend, y, size * 0.15f), new Vector3(size * 0.55f, size * 0.55f, size * 0.55f), brass);
            round.localRotation = Quaternion.Euler(0f, 0f, 90f);
        }
    }

    static Transform Piece(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }
}
