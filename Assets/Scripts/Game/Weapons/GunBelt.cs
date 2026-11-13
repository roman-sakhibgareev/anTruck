using UnityEngine;

// Hanging ammo belts on the belt-fed machine guns (ROADMAP_2026_11 item 10): a short chain of brass rounds on a link strip
// that hangs from an ammo box of the gun model and swings with the gun's own movement (AmmoBeltSway = pendulum from the
// anchor's acceleration, so turning, pitching and the truck's bumps all move it). One belt per barrel (x2 = 2, x4 = 4).
// Procedural; the belt anchors come from the same numbers the Blender generator uses for the boxes
// (Docs/Blender/scripts/gun_families_g.py: FAMILIES + build), so the belts start on the box surface.
public static class GunBelt
{
    // Per family: receiver (w, h, len), ammo box (w, h, len), jacket radius (0 = none), barrel radius, coax (wider columns).
    struct Fam { public float rw, rh, rl, bw, bh, bl, jr, r, gx, bxo; public bool coax; }   // gx / bxo: explicit gun column x and box offset from it (0 = derive)

    static bool TryFamily(string prefix, out Fam f, out int n)
    {
        f = default; n = 1;
        if (string.IsNullOrEmpty(prefix)) return false;
        // Rotary gun (W05 / W06 twin): box on the -x side of each gun, centre 0.135 from the barrel axis.
        if (prefix.StartsWith("W05_Minigun") || prefix.StartsWith("W06_Minigun"))
        {
            f = new Fam { rw = 0.17f, rh = 0.15f, rl = 0.31f, bw = 0.13f, bh = 0.15f, bl = 0.20f, jr = 0.075f, r = 0.05f, gx = prefix.StartsWith("W06") ? 0.16f : 0f, bxo = 0.135f };
            n = prefix.StartsWith("W06") ? 2 : 1;
            return true;
        }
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
    public static void Attach(string prefix, Transform pitch, TruckAmmo ammo = null, int mount = 0, GameObject bulletModel = null)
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
            float colX = n == 1 ? 0f : side * (f.gx > 0f ? f.gx : sx);
            float boxX = f.bxo > 0f ? colX + (n == 1 ? singleSide : side) * f.bxo : n == 1 ? singleSide * (f.rw / 2f + f.bw / 2f + 0.012f) : colX + side * (pitchW / 2f + f.bw / 2f + 0.012f);
            float boxH = f.bh * (n == 4 ? 1.6f : 1f);
            int rows = n == 4 ? 2 : 1;
            for (int row = 0; row < rows; row++)
            {
                // One belt per barrel: both belts of a 2x2 box leave the outer face side by side along its length.
                float fOff = rows == 1 ? 0f : (row == 0 ? 0.25f : -0.25f) * f.bl;
                Vector3 anchor = new Vector3(boxX + side * (f.bw / 2f + size * 0.15f), boxH / 2f - size * 0.6f, boxF + fOff);
                Build(pitch, ++id, anchor, side, size, brass, link, ammo, mount, bulletModel);
            }
        }
    }

    // A real disintegrating-link belt: a vertical strip of dark steel links with a round stuck sideways in each one, rounds
    // touching side by side (pitch = case diameter). Per round: link block at the rear, brass case, and the bullet = the
    // gun's own projectile model (WeaponDefinition.projectileModel) scaled to a bullet length, nose pointing outward.
    static void Build(Transform pitch, int id, Vector3 localAnchor, float side, float size, Material brass, Material link, TruckAmmo ammo, int mount, GameObject bulletModel)
    {
        var pivot = new GameObject("GunBelt_" + id).transform;
        pivot.SetParent(pitch, false);
        pivot.localPosition = localAnchor;
        var sway = pivot.gameObject.AddComponent<AmmoBeltSway>();
        sway.yawOnly = true;
        const int rounds = 16;
        float d = size * 0.8f;               // case diameter
        float step = d * 1.04f;              // pitch along the strip: rounds nearly touch
        float caseLen = d * 1.9f, linkLen = d * 1.3f, bulletLen = d * 2.1f;
        var bullets = new Renderer[rounds][];
        for (int i = 0; i < rounds; i++)
        {
            float y = -step * (i + 0.5f);
            // The strip leaves the box outward, then falls straight down; every round points along the barrel (+z).
            float bend = side * Mathf.Max(0f, 1f - i * 0.5f) * size * 0.35f;
            float z0 = -(linkLen + caseLen) * 0.5f;             // rear end of the round (link side)
            Piece(pivot, PrimitiveType.Cube, new Vector3(bend, y, z0 + linkLen * 0.5f), new Vector3(d * 1.3f, step * 0.97f, linkLen), link);
            var cs = Piece(pivot, PrimitiveType.Cylinder, new Vector3(bend, y, z0 + linkLen * 0.3f + caseLen * 0.5f), new Vector3(d * 0.96f, caseLen * 0.5f, d * 0.96f), brass);
            cs.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float zf = z0 + linkLen * 0.3f + caseLen;           // case mouth
            // The bullet sits inside the case: its rear half is hidden in the brass, the front half sticks out.
            bullets[i] = AddBullet(pivot, bulletModel, new Vector3(bend, y, zf - bulletLen * 0.5f), bulletLen, d * 0.8f, brass);
        }
        if (ammo != null)
        {
            var colors = pivot.gameObject.AddComponent<GunBeltRounds>();
            colors.Setup(ammo, mount, bullets);
        }
    }

    // One bullet: the projectile model rotated nose (+Y) outward and scaled to 'length'; a plain brass cylinder without a model.
    static Renderer[] AddBullet(Transform pivot, GameObject model, Vector3 basePos, float length, float width, Material brass)
    {
        if (model == null)
        {
            var b = Piece(pivot, PrimitiveType.Cylinder, basePos + new Vector3(0f, 0f, length * 0.5f), new Vector3(length * 0.3f, length * 0.5f, length * 0.3f), brass);
            b.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return new[] { b.GetComponent<Renderer>() };
        }
        var holder = new GameObject("Bullet").transform;
        holder.SetParent(pivot, false);
        var inst = Object.Instantiate(model, holder);
        WeaponStand.MakeMoving(inst);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);
        foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        float k = 1f, wk = 1f, baseOffset = 0f;
        if (LocalBounds(holder, out var b2) && b2.size.y > 0.0001f) { k = length / b2.size.y; wk = width / Mathf.Max(0.0001f, Mathf.Max(b2.size.x, b2.size.z)); baseOffset = b2.min.y * k; }
        holder.localScale = new Vector3(wk, k, wk);   // as long as asked, as thick as the case
        holder.localRotation = Quaternion.Euler(90f, 0f, 0f);   // +Y nose -> forward (+z, the barrel direction)
        holder.localPosition = basePos - new Vector3(0f, 0f, baseOffset);   // base of the model on the case mouth
        return inst.GetComponentsInChildren<Renderer>();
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
        var go = Ps1Style.Primitive(type);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = WeaponStand.Moving(mat);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }
}

// Colours the bullets of a hanging gun belt by the belt of its mount (TruckAmmo.Effective): round i shows belt slot i % 4,
// so a bought poison slot puts a green bullet in every fourth place. Standard bullets keep the model's own look.
public class GunBeltRounds : MonoBehaviour
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static MaterialPropertyBlock block;

    TruckAmmo ammo;
    int mount;
    Renderer[][] bullets;

    public void Setup(TruckAmmo ammo, int mount, Renderer[][] bullets)
    {
        this.ammo = ammo; this.mount = mount; this.bullets = bullets;
        ammo.Changed += Refresh;
        Refresh();
    }

    void OnDestroy() { if (ammo != null) ammo.Changed -= Refresh; }

    void Refresh()
    {
        if (ammo == null || bullets == null) return;
        if (block == null) block = new MaterialPropertyBlock();
        for (int i = 0; i < bullets.Length; i++)
        {
            var kind = ammo.Effective(mount, i % AmmoInfo.BeltSlots);
            Color c = kind == AmmoType.Standard ? Color.clear : AmmoInfo.Tint(kind);
            foreach (var r in bullets[i])
            {
                if (r == null) continue;
                if (kind == AmmoType.Standard) { r.SetPropertyBlock(null); continue; }
                block.Clear();
                block.SetColor(BaseColorId, c);
                block.SetColor(ColorId, c);
                block.SetColor(EmissionId, c * 0.8f);
                r.SetPropertyBlock(block);
            }
        }
    }
}
