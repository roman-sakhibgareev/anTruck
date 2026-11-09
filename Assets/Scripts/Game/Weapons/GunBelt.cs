using UnityEngine;

// Hanging ammo belts on the belt-fed machine guns (ROADMAP_2026_11 item 10): a short chain of brass rounds on a link strip
// that hangs from an ammo box of the gun model and swings with the gun's own movement (AmmoBeltSway = pendulum from the
// anchor's acceleration, so turning, pitching and the truck's bumps all move it). One belt per barrel (x2 = 2, x4 = 4).
// Procedural; the belt anchors come from the same numbers the Blender generator uses for the boxes
// (Docs/Blender/scripts/gun_families_g.py: FAMILIES + build), so the belts start on the box surface.
public static class GunBelt
{
    // Per family: receiver (w, h, len), ammo box (w, h, len), jacket radius (0 = none), barrel radius, coax (wider columns).
    struct Fam { public float rw, rh, rl, bw, bh, bl, jr, r; public bool coax; }

    static bool TryFamily(string prefix, out Fam f, out int n)
    {
        f = default; n = 1;
        if (string.IsNullOrEmpty(prefix)) return false;
        int x = prefix.LastIndexOf("_x");
        if (x < 0 || !int.TryParse(prefix.Substring(x + 2), out n)) return false;
        string fam = prefix.Substring(0, x);
        switch (fam)
        {
            case "G01_Maxim": f = new Fam { rw = 0.13f, rh = 0.15f, rl = 0.30f, bw = 0.14f, bh = 0.20f, bl = 0.26f, jr = 0.042f, r = 0.016f }; return true;
            case "G02_DShK":  f = new Fam { rw = 0.14f, rh = 0.17f, rl = 0.36f, bw = 0.15f, bh = 0.22f, bl = 0.28f, jr = 0.034f, r = 0.020f }; return true;
            case "G03_72K":   f = new Fam { rw = 0.18f, rh = 0.20f, rl = 0.50f, bw = 0.18f, bh = 0.24f, bl = 0.30f, jr = 0f, r = 0.026f }; return true;
            case "G04_KPVT":  f = new Fam { rw = 0.15f, rh = 0.18f, rl = 0.40f, bw = 0.16f, bh = 0.24f, bl = 0.30f, jr = 0.036f, r = 0.024f }; return true;
            case "G05_61K":   f = new Fam { rw = 0.22f, rh = 0.24f, rl = 0.60f, bw = 0.20f, bh = 0.10f, bl = 0.40f, jr = 0f, r = 0.036f }; return true;
            case "G06_ZU23":  f = new Fam { rw = 0.18f, rh = 0.20f, rl = 0.50f, bw = 0.20f, bh = 0.26f, bl = 0.32f, jr = 0.040f, r = 0.030f, coax = true }; return true;
            case "G07_ZK453": f = new Fam { rw = 0.20f, rh = 0.22f, rl = 0.56f, bw = 0.20f, bh = 0.24f, bl = 0.34f, jr = 0f, r = 0.034f }; return true;
            case "G09_AZP23": f = new Fam { rw = 0.18f, rh = 0.20f, rl = 0.50f, bw = 0.22f, bh = 0.28f, bl = 0.34f, jr = 0.040f, r = 0.030f }; return true;
            case "G10_2A11":  f = new Fam { rw = 0.20f, rh = 0.22f, rl = 0.56f, bw = 0.22f, bh = 0.28f, bl = 0.36f, jr = 0f, r = 0.036f }; return true;
        }
        return false;
    }

    // prefix = the model's name ("G02_DShK_x2"); pitch = the node the barrels and boxes are children of.
    public static void Attach(string prefix, Transform pitch, TruckAmmo ammo = null, int mount = 0)
    {
        if (pitch == null || pitch.Find("GunBelt_1") != null || !TryFamily(prefix, out var f, out int n)) return;

        float jr = f.jr > 0f ? f.jr : f.r * 1.7f;
        float pitchW = Mathf.Max(f.rw, jr * 2f + 0.02f);
        float sx = pitchW / 2f + 0.03f + (f.coax ? 0.08f : 0f);
        float sz = Mathf.Max(f.rh, jr * 2f) / 2f + 0.03f;

        // Which side the single gun's box is on follows the mesh (the model's x may be mirrored on import).
        float singleSide = -1f;
        if (n == 1 && LocalBounds(pitch, out var lb)) singleSide = Mathf.Abs(lb.min.x) >= Mathf.Abs(lb.max.x) ? -1f : 1f;

        float boxF = -f.rl * 0.55f;                  // box centre along the barrel axis
        float size = Mathf.Clamp(f.bw * 0.34f, 0.04f, 0.07f);
        var brass = PoiMaterials.Get("Mat_GunBelt_Brass", new Color(0.72f, 0.55f, 0.2f), 0.4f);
        var link = PoiMaterials.Get("Mat_GunBelt_Link", new Color(0.18f, 0.18f, 0.17f), 0.2f);

        int id = 0;
        for (int col = 0; col < (n == 1 ? 1 : 2); col++)
        {
            float side = n == 1 ? singleSide : (col == 0 ? -1f : 1f);
            float colX = n == 1 ? 0f : side * sx;
            float boxX = n == 1 ? singleSide * (f.rw / 2f + f.bw / 2f + 0.012f) : colX + side * (pitchW / 2f + f.bw / 2f + 0.012f);
            float boxH = f.bh * (n == 4 ? 1.6f : 1f);
            int rows = n == 4 ? 2 : 1;
            for (int row = 0; row < rows; row++)
            {
                // One belt per barrel: both belts of a 2x2 box leave the outer face side by side along its length.
                float fOff = rows == 1 ? 0f : (row == 0 ? 0.25f : -0.25f) * f.bl;
                Vector3 anchor = new Vector3(boxX + side * (f.bw / 2f + size * 0.15f), boxH / 2f - size * 0.6f, boxF + fOff);
                Build(pitch, ++id, anchor, side, size, brass, link, ammo, mount);
            }
        }
    }

    static void Build(Transform pitch, int id, Vector3 localAnchor, float side, float size, Material brass, Material link, TruckAmmo ammo, int mount)
    {
        var pivot = new GameObject("GunBelt_" + id).transform;
        pivot.SetParent(pitch, false);
        pivot.localPosition = localAnchor;
        var sway = pivot.gameObject.AddComponent<AmmoBeltSway>();
        sway.yawOnly = true;
        const int rounds = 16;   // 2x+ longer than the first version (7)
        var renderers = new Renderer[rounds];
        for (int i = 0; i < rounds; i++)
        {
            float y = -size * 1.4f * (i + 0.5f);
            // The strip leaves the box outward, then falls straight down.
            float bend = side * Mathf.Max(0f, 1f - i * 0.5f) * size * 0.35f;
            Piece(pivot, PrimitiveType.Cube, new Vector3(bend, y, 0f), new Vector3(size * 0.45f, size * 1.1f, size * 0.9f), link);          // link strip
            var round = Piece(pivot, PrimitiveType.Cylinder, new Vector3(bend + side * size * 0.3f, y, 0f), new Vector3(size * 0.55f, size * 0.55f, size * 0.55f), brass);
            round.localRotation = Quaternion.Euler(0f, 0f, 90f);
            renderers[i] = round.GetComponent<Renderer>();
        }
        if (ammo != null)
        {
            var colors = pivot.gameObject.AddComponent<GunBeltRounds>();
            colors.Setup(ammo, mount, renderers, brass);
        }
    }

    // Combined bounds of the node's meshes in its own local space.
    static bool LocalBounds(Transform root, out Bounds b)
    {
        b = default; bool any = false;
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null || mf.transform.name.StartsWith("GunBelt")) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return any;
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

// Colours the rounds of a hanging gun belt by the belt of its mount (TruckAmmo.Effective): round i shows belt slot i % 4,
// so a bought poison slot puts a green round in every fourth place. Standard rounds stay brass.
public class GunBeltRounds : MonoBehaviour
{
    TruckAmmo ammo;
    int mount;
    Renderer[] rounds;
    Material brass;

    public void Setup(TruckAmmo ammo, int mount, Renderer[] rounds, Material brass)
    {
        this.ammo = ammo; this.mount = mount; this.rounds = rounds; this.brass = brass;
        ammo.Changed += Refresh;
        Refresh();
    }

    void OnDestroy() { if (ammo != null) ammo.Changed -= Refresh; }

    void Refresh()
    {
        if (ammo == null || rounds == null) return;
        for (int i = 0; i < rounds.Length; i++)
        {
            if (rounds[i] == null) continue;
            var kind = ammo.Effective(mount, i % AmmoInfo.BeltSlots);
            rounds[i].sharedMaterial = kind == AmmoType.Standard ? brass
                : PoiMaterials.Get("Mat_GunBelt_" + kind, AmmoInfo.Tint(kind), 0.5f);
        }
    }
}
