using System.Collections.Generic;
using UnityEngine;

// Procedural geometry of the POI buildings (Docs/Design/MAP_POI.md). Local frame: origin at the footprint centre on
// the ground-floor level minus the plinth (y = 0 is the plinth's top minus Y0), front = +Z.
// Walls are real: every window is a hole (pier + sill + lintel round a recessed pane), so a dropped bay leaves a gap.
public static class PoiGeometry
{
    public const float Y0 = 0.3f;     // plinth top = ground floor level
    const float T = 0.35f;            // wall thickness

    public static float Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)a * 374761393u + (uint)b * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    static bool IsTower(PoiRole r) => r == PoiRole.Chimney || r == PoiRole.WaterTower || r == PoiRole.Watchtower;
    static bool IsHall(PoiRole r) => r == PoiRole.Workshop || r == PoiRole.Warehouse;

    // Long buildings are split along their width into independently destructible sections (1 = a single piece).
    public const float SectionTarget = 15f;
    public static int SectionCount(PoiBuildingSpec s)
    {
        switch (s.role)
        {
            case PoiRole.Chimney: case PoiRole.WaterTower: case PoiRole.Watchtower: case PoiRole.Fountain: case PoiRole.Dome: case PoiRole.Bunker: return 1;
        }
        if (s.width < 26f) return 1;
        return Mathf.Clamp(Mathf.RoundToInt(s.width / SectionTarget), 2, 6);
    }

    // Rubble heap of one section (x range, local) without the plinth: wall stubs along its front and back.
    public static PoiMesh RubbleSection(PoiBuildingSpec s, int seed, float xa, float xb, Vector3 fallDir)
    {
        var m = new PoiMesh();
        var rng = new System.Random(seed ^ 0x5bd1e995 ^ (int)(xa * 131f));
        float R() => (float)rng.NextDouble();
        float hd = s.depth * 0.5f, H = TopOf(s);
        float xc = (xa + xb) * 0.5f, hl = Mathf.Max(1f, (xb - xa) * 0.5f);
        int count = Mathf.Clamp(Mathf.RoundToInt((xb - xa) * s.depth / 7f), 14, 130);
        float peak = Mathf.Clamp(H * 0.16f, 1f, 4.5f);
        float sizeK = IsHall(s.role) ? 1.4f : 1f;
        for (int i = 0; i < count; i++)
        {
            float x = xc + (R() * 2f - 1f) * hl * 0.97f, z = (R() * 2f - 1f) * hd * 0.95f;
            float d = Mathf.Max(Mathf.Abs(x - xc) / hl, Mathf.Abs(z) / Mathf.Max(1f, hd));
            float y = Y0 + R() * peak * (1f - d * d);
            float sx = (0.5f + R() * 1.8f) * sizeK, sy = 0.25f + R() * 0.7f, sz = (0.5f + R() * 1.6f) * sizeK;
            float rr = R();
            int mat = rr < 0.6f ? PoiMesh.MatWall : rr < 0.9f ? PoiMesh.MatTrim : PoiMesh.MatDark;
            m.Begin(mat, PoiPart.Detail);
            m.Box(new Vector3(x, y, z), new Vector3(sx, sy, sz) * 0.5f, Quaternion.Euler((R() - 0.5f) * 50f, R() * 360f, (R() - 0.5f) * 50f));
            m.End();
        }
        int stubs = Mathf.Clamp(Mathf.RoundToInt((xb - xa) / 5f), 2, 8);
        float stubH = Mathf.Clamp(H * 0.3f, 1f, 5f);
        for (int i = 0; i < stubs; i++)
        {
            float x = xa + 0.5f + R() * (xb - xa - 1f);
            float z = (R() < 0.5f ? 1f : -1f) * (hd - T * 0.5f);
            float w = 0.8f + R() * 2.2f, h = 0.6f + R() * stubH;
            m.Begin(PoiMesh.MatWall, PoiPart.Wall);
            m.Box(new Vector3(x, Y0 + h * 0.5f, z), new Vector3(w * 0.5f, h * 0.5f, T * 0.5f), Quaternion.identity);
            m.End();
        }
        return m;
    }

    // Total height above the floor level (for HP, colliders, rubble).
    public static float TopOf(PoiBuildingSpec s)
    {
        switch (s.role)
        {
            case PoiRole.Chimney:
            case PoiRole.WaterTower:
            case PoiRole.Watchtower: return s.floorH;
            case PoiRole.Fountain: return 2.6f;
            case PoiRole.Dome: return s.floorH + s.width * 0.5f * 0.8f;
            case PoiRole.Church: return ChurchTowerH + 3.4f;
        }
        float h = s.floors * s.floorH;
        if (s.roof == PoiRoof.Gable) h += Mathf.Min(6f, Mathf.Min(s.width, s.depth) * 0.28f);
        else if (s.roof == PoiRoof.Sawtooth) h += 2.6f;
        else h += 0.7f;
        return h;
    }

    // ---------- detailed mesh ----------

    public static PoiMesh Build(PoiBuildingSpec s, int seed, float plinthDepth)
    {
        var m = new PoiMesh();
        float hw = s.width * 0.5f, hd = s.depth * 0.5f;
        bool round = s.role == PoiRole.Chimney || s.role == PoiRole.WaterTower || s.role == PoiRole.Fountain || s.role == PoiRole.Dome;
        m.Begin(PoiMesh.MatTrim, PoiPart.Plinth);
        float pg = round ? 0.6f : 0.4f;
        m.BoxMinMax(new Vector3(-hw - pg, -plinthDepth, -hd - pg), new Vector3(hw + pg, Y0, hd + pg));
        switch (s.role)
        {
            case PoiRole.Chimney: Chimney(m, s); break;
            case PoiRole.WaterTower: WaterTower(m, s); break;
            case PoiRole.Dome: Dome(m, s); break;
            case PoiRole.Watchtower: Watchtower(m, s); break;
            case PoiRole.Fountain: Fountain(m, s); break;
            case PoiRole.Workshop:
            case PoiRole.Warehouse: Hall(m, s); break;
            case PoiRole.Garages: Garages(m, s); break;
            case PoiRole.Church: Block(m, s, plinthDepth); ChurchTower(m, s); break;
            default: Block(m, s, plinthDepth); break;
        }
        m.End();
        AssignDrops(m, s, seed);
        int secs = SectionCount(s);
        if (secs > 1)
        {
            float sw = s.width / secs;
            for (int i = 0; i < m.pieces.Count; i++)
            {
                var p = m.pieces[i];
                if (p.part == PoiPart.Plinth) continue;
                p.sec = (byte)Mathf.Clamp(Mathf.FloorToInt((p.Center.x + s.width * 0.5f) / sw), 0, secs - 1);
                m.pieces[i] = p;
            }
        }
        return m;
    }

    // A wall face: outward normal n, 'along' = local right of the face (seen from outside), length L, outer surface at
    // distance 'off' from the centre.
    struct Wall
    {
        public Vector3 n, along;
        public float L, off;
        public Quaternion rot;
        public Vector3 Point(float u, float y, float depth) => n * (off - depth) + along * u + Vector3.up * y;
    }

    static Wall[] Faces(float W, float D)
    {
        var f = new Wall[4];
        f[0] = new Wall { n = Vector3.forward, along = Vector3.right, L = W, off = D * 0.5f };
        f[1] = new Wall { n = Vector3.right, along = Vector3.back, L = D - 2f * T, off = W * 0.5f };
        f[2] = new Wall { n = Vector3.back, along = Vector3.left, L = W, off = D * 0.5f };
        f[3] = new Wall { n = Vector3.left, along = Vector3.forward, L = D - 2f * T, off = W * 0.5f };
        for (int i = 0; i < 4; i++) f[i].rot = Quaternion.LookRotation(f[i].n);
        return f;
    }

    // Box in a face's frame: u0..u1 along it, y0..y1, depth from the outer surface inward 0..thick.
    static void WallBox(PoiMesh m, Wall w, float u0, float u1, float y0, float y1, float thick = T, float outset = 0f)
    {
        if (u1 - u0 < 0.01f || y1 - y0 < 0.01f) return;
        Vector3 c = w.Point((u0 + u1) * 0.5f, (y0 + y1) * 0.5f, thick * 0.5f - outset);
        m.Box(c, new Vector3((u1 - u0) * 0.5f, (y1 - y0) * 0.5f, thick * 0.5f), w.rot);
    }

    static void Pane(PoiMesh m, Wall w, float u0, float u1, float y0, float y1, float depth)
    {
        Vector3 c = w.Point((u0 + u1) * 0.5f, (y0 + y1) * 0.5f, depth);
        m.Face(c, w.n, Vector3.up, (u1 - u0) * 0.5f, (y1 - y0) * 0.5f);
    }

    static bool PublicDoor(PoiRole r) => r != PoiRole.Khrushchevka && r != PoiRole.Garages;

    // ---- village church ----

    public const float ChurchTowerH = 11f, ChurchTowerW = 4.2f;
    public static float ChurchTowerX(PoiBuildingSpec s) => s.width * 0.5f - ChurchTowerW * 0.5f;

    // Bell tower at the +x end of the nave: shaft, belfry openings, a trim-coloured onion dome and a cross.
    static void ChurchTower(PoiMesh m, PoiBuildingSpec s)
    {
        float tx = ChurchTowerX(s), hw = ChurchTowerW * 0.5f, y0 = Y0, y1 = Y0 + ChurchTowerH;
        m.Begin(PoiMesh.MatWall, PoiPart.Wall);
        m.BoxMinMax(new Vector3(tx - hw, y0, -hw), new Vector3(tx + hw, y1, hw));
        m.End();
        m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
        m.BoxMinMax(new Vector3(tx - hw - 0.15f, y1 - 0.3f, -hw - 0.15f), new Vector3(tx + hw + 0.15f, y1 + 0.1f, hw + 0.15f));   // cornice
        m.End();
        m.Begin(PoiMesh.MatDark, PoiPart.Detail);
        float yb = y1 - 3.2f;
        m.BoxMinMax(new Vector3(tx - 0.6f, yb, -hw - 0.08f), new Vector3(tx + 0.6f, yb + 2f, hw + 0.08f));   // belfry openings (both axes)
        m.BoxMinMax(new Vector3(tx - hw - 0.08f, yb, -0.6f), new Vector3(tx + hw + 0.08f, yb + 2f, 0.6f));
        m.End();
        m.Begin(PoiMesh.MatTrim, PoiPart.Roof);
        var c = new Vector3(tx, 0f, 0f);
        m.Prism(c, y1 + 0.1f, y1 + 1.5f, hw * 0.7f, hw * 0.5f, 8);
        m.Prism(c, y1 + 1.5f, y1 + 2.4f, hw * 0.5f, hw * 1.0f, 8);
        m.Cone(c, y1 + 2.4f, hw * 1.0f, y1 + 3.4f, 8);
        m.End();
        m.Begin(PoiMesh.MatDark, PoiPart.Detail);
        m.BoxMinMax(new Vector3(tx - 0.07f, y1 + 3.3f, -0.07f), new Vector3(tx + 0.07f, y1 + 4.9f, 0.07f));
        m.BoxMinMax(new Vector3(tx - 0.45f, y1 + 4.2f, -0.06f), new Vector3(tx + 0.45f, y1 + 4.35f, 0.06f));
        m.End();
    }

    // ---- storey buildings ----

    static void Block(PoiMesh m, PoiBuildingSpec s, float plinthDepth)
    {
        float W = s.width, D = s.depth, fh = s.floorH;
        int F = s.floors;
        float H = F * fh;
        bool solid = s.role == PoiRole.Bunker;
        bool bigGround = s.role == PoiRole.Shop || s.role == PoiRole.Canteen || s.role == PoiRole.Checkpoint;
        float bayTarget = s.role == PoiRole.Khrushchevka ? 3.1f : s.role == PoiRole.Checkpoint ? 2.4f : 3.6f;
        var faces = Faces(W, D);

        for (int k = 0; k < 4; k++)
        {
            var w = faces[k];
            int n = Mathf.Max(1, Mathf.RoundToInt(w.L / bayTarget));
            float bw = w.L / n;
            var doors = new HashSet<int>();
            if (k == 0 && PublicDoor(s.role)) doors.Add(n / 2);
            if (k == 2 && s.role == PoiRole.Khrushchevka) for (int i = 2; i < n - 1; i += 4) doors.Add(i);
            if (k == 2 && s.role == PoiRole.Dormitory) doors.Add(n / 2);
            for (int f = 0; f < F; f++)
            {
                float yb = Y0 + f * fh;
                for (int i = 0; i < n; i++)
                {
                    float u0 = -w.L * 0.5f + i * bw, u1 = u0 + bw, uc = (u0 + u1) * 0.5f;
                    bool corner = i == 0 || i == n - 1;
                    bool door = f == 0 && doors.Contains(i);
                    m.Begin(PoiMesh.MatWall, corner ? PoiPart.Corner : PoiPart.Wall);
                    if (solid && !door) { WallBox(m, w, u0, u1, yb, yb + fh); m.End(); continue; }
                    float ww, wh, sill;
                    if (door) { ww = Mathf.Min(bw - 0.8f, s.role == PoiRole.Bunker ? 2.6f : 2.2f); sill = 0f; wh = Mathf.Min(2.6f, fh - 0.4f); }
                    else if (bigGround && f == 0) { ww = bw - 0.7f; sill = 0.5f; wh = fh - 1.3f; }
                    else if (fh > 4.2f) { ww = Mathf.Min(bw * 0.55f, bw - 0.8f); sill = 1.1f; wh = fh - 2.3f; }
                    else { ww = Mathf.Min(bw * 0.5f, bw - 0.8f); sill = 0.9f; wh = Mathf.Min(1.6f, fh - 1.3f); }
                    ww = Mathf.Max(0.6f, ww);
                    float pp = (bw - ww) * 0.5f;
                    WallBox(m, w, u0, u0 + pp, yb, yb + fh);
                    WallBox(m, w, u1 - pp, u1, yb, yb + fh);
                    if (sill > 0f) WallBox(m, w, uc - ww * 0.5f, uc + ww * 0.5f, yb, yb + sill);
                    WallBox(m, w, uc - ww * 0.5f, uc + ww * 0.5f, yb + sill + wh, yb + fh);
                    m.End();
                    m.Begin(door ? PoiMesh.MatDark : PoiMesh.MatGlass, door ? PoiPart.Detail : PoiPart.Glass);
                    Pane(m, w, uc - ww * 0.5f, uc + ww * 0.5f, yb + sill, yb + sill + wh, door ? 0.25f : 0.18f);
                    m.End();
                }
            }
            // Cornice band at the top of the wall.
            if (s.roof == PoiRoof.Flat)
                for (float u = -w.L * 0.5f; u < w.L * 0.5f - 0.01f; u += 6f)
                {
                    m.Begin(PoiMesh.MatTrim, PoiPart.Parapet);
                    WallBox(m, w, u, Mathf.Min(u + 6f, w.L * 0.5f), Y0 + H, Y0 + H + 0.7f, 0.4f, 0.08f);
                    m.End();
                }
        }

        Slabs(m, W, D, F, fh, s.roof == PoiRoof.Flat);
        Roof(m, s, W, D, Y0 + H);
        Details(m, s, faces, W, D, F, fh, H);
        if (s.portico) Portico(m, s, W, D, H, plinthDepth);
        else if (PublicDoor(s.role) && s.role != PoiRole.Bunker && s.role != PoiRole.Checkpoint) Canopy(m, D);
        if (s.role == PoiRole.Bunker)
        {
            m.Begin(PoiMesh.MatDark, PoiPart.Detail);
            m.BoxMinMax(new Vector3(-W * 0.3f - 0.6f, Y0 + H, -0.6f), new Vector3(-W * 0.3f + 0.6f, Y0 + H + 1.6f, 0.6f));
            m.BoxMinMax(new Vector3(W * 0.3f - 0.6f, Y0 + H, -0.6f), new Vector3(W * 0.3f + 0.6f, Y0 + H + 1.2f, 0.6f));
            m.End();
        }
    }

    // 60s-80s Soviet detailing (ROADMAP_2026_11 item 1): balconies on the rear of panel blocks, door canopies, a stair head,
    // roof vents and a TV antenna, a shop / club sign board on posts. All Detail parts, so they fall off with the damage stages.
    static void Details(PoiMesh m, PoiBuildingSpec s, Wall[] faces, float W, float D, int F, float fh, float H)
    {
        bool panel = s.role == PoiRole.Khrushchevka || s.role == PoiRole.Block || s.role == PoiRole.Dormitory;
        float h1 = Hash(Mathf.RoundToInt(s.pos.x * 10f), Mathf.RoundToInt(s.pos.y * 10f));
        float top = Y0 + H;
        if (panel && F >= 2 && fh <= 3.4f)
        {
            // Balconies: every second bay of the rear face above the ground floor; slab, front rail, side cheeks.
            var w = faces[2];
            int n = Mathf.Max(1, Mathf.RoundToInt(w.L / 3.1f));
            float bw = w.L / n;
            for (int i = 1; i < n - 1; i += 2)
            {
                float uc = -w.L * 0.5f + (i + 0.5f) * bw;
                for (int f = 1; f < F; f++)
                {
                    float yb = Y0 + f * fh;
                    m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
                    WallBox(m, w, uc - 1.1f, uc + 1.1f, yb - 0.05f, yb + 0.12f, 1.1f, 1.1f);                    // slab
                    WallBox(m, w, uc - 1.1f, uc + 1.1f, yb + 0.12f, yb + 1.05f, 0.1f, 1.1f);                    // front rail panel
                    WallBox(m, w, uc - 1.1f, uc - 1.0f, yb + 0.12f, yb + 1.05f, 1.1f, 1.1f);                    // cheeks
                    WallBox(m, w, uc + 1.0f, uc + 1.1f, yb + 0.12f, yb + 1.05f, 1.1f, 1.1f);
                    m.End();
                }
            }
        }
        // Door canopies over the rear doors of a khrushchyovka (a thin slab on two short posts).
        if (s.role == PoiRole.Khrushchevka)
        {
            var w = faces[2];
            int n = Mathf.Max(1, Mathf.RoundToInt(w.L / 3.1f));
            float bw = w.L / n;
            for (int i = 2; i < n - 1; i += 4)
            {
                float uc = -w.L * 0.5f + (i + 0.5f) * bw;
                m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
                WallBox(m, w, uc - 1.3f, uc + 1.3f, Y0 + 2.75f, Y0 + 2.95f, 1.4f, 1.4f);
                m.End();
            }
        }
        if (s.roof == PoiRoof.Flat && (panel || s.role == PoiRole.School || s.role == PoiRole.Admin || s.role == PoiRole.Council))
        {
            float sx = (h1 - 0.5f) * W * 0.5f;
            m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
            if (W > 10f && D > 8f)
            {
                m.BoxMinMax(new Vector3(sx - 1.6f, top + 0.7f, -1.4f), new Vector3(sx + 1.6f, top + 2.9f, 1.4f));              // stair / lift head
                m.BoxMinMax(new Vector3(-W * 0.3f - 0.5f, top + 0.7f, D * 0.2f), new Vector3(-W * 0.3f + 0.5f, top + 1.5f, D * 0.2f + 0.8f));   // vents
                m.BoxMinMax(new Vector3(W * 0.3f - 0.5f, top + 0.7f, -D * 0.2f - 0.8f), new Vector3(W * 0.3f + 0.5f, top + 1.5f, -D * 0.2f));
            }
            m.End();
            if (panel)
            {
                // TV antenna: mast and three crossbars at the end of the roof.
                float ax = W * 0.5f - 1.5f;
                m.Begin(PoiMesh.MatDark, PoiPart.Detail);
                m.BoxMinMax(new Vector3(ax - 0.04f, top + 0.7f, -0.04f), new Vector3(ax + 0.04f, top + 4.2f, 0.04f));
                for (int k = 0; k < 3; k++)
                    m.BoxMinMax(new Vector3(ax - 0.03f, top + 2.6f + k * 0.5f, -0.6f + k * 0.1f), new Vector3(ax + 0.03f, top + 2.66f + k * 0.5f, 0.6f - k * 0.1f));
                m.End();
            }
        }
        // Sign board over the entrance (a long board on two posts at the roof edge): shops, clubs, canteens, culture houses.
        if ((s.role == PoiRole.Shop || s.role == PoiRole.Club || s.role == PoiRole.Canteen || s.role == PoiRole.CultureHouse) && s.roof == PoiRoof.Flat)
        {
            float bwid = Mathf.Min(W * 0.6f, 9f), z = D * 0.5f - 0.5f;
            m.Begin(PoiMesh.MatDark, PoiPart.Detail);
            m.BoxMinMax(new Vector3(-bwid * 0.5f, top + 1.0f, z - 0.15f), new Vector3(bwid * 0.5f, top + 2.3f, z + 0.15f));
            m.End();
            m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
            m.BoxMinMax(new Vector3(-bwid * 0.5f + 0.2f, top + 0.7f, z - 0.1f), new Vector3(-bwid * 0.5f + 0.35f, top + 1.0f, z + 0.1f));
            m.BoxMinMax(new Vector3(bwid * 0.5f - 0.35f, top + 0.7f, z - 0.1f), new Vector3(bwid * 0.5f - 0.2f, top + 1.0f, z + 0.1f));
            m.End();
        }
    }

    // Floor slabs (tiles, so they can break in parts). The top one is the roof when 'roofTop'.
    static void Slabs(PoiMesh m, float W, float D, int F, float fh, bool roofTop)
    {
        float iw = W - 2f * T, id = D - 2f * T;
        int nx = Mathf.Max(1, Mathf.CeilToInt(iw / 7f)), nz = Mathf.Max(1, Mathf.CeilToInt(id / 7f));
        float tx = iw / nx, tz = id / nz;
        for (int f = 1; f <= F; f++)
        {
            float y = Y0 + f * fh;
            bool top = f == F;
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                m.Begin(top && roofTop ? PoiMesh.MatRoof : PoiMesh.MatTrim, top ? PoiPart.Roof : PoiPart.Slab);
                float x0 = -iw * 0.5f + ix * tx, z0 = -id * 0.5f + iz * tz;
                m.BoxMinMax(new Vector3(x0, y - 0.25f, z0), new Vector3(x0 + tx, y, z0 + tz));
                m.End();
            }
        }
    }

    static void Roof(PoiMesh m, PoiBuildingSpec s, float W, float D, float top)
    {
        if (s.roof == PoiRoof.Gable) Gable(m, W, D, top);
        else if (s.roof == PoiRoof.Sawtooth) Sawtooth(m, W, D, top);
    }

    // Pitched roof, ridge along the longer side; panels in segments, gable triangles at the ends.
    static void Gable(PoiMesh m, float W, float D, float top)
    {
        bool alongX = W >= D;
        float len = alongX ? W : D, span = alongX ? D : W;
        float rise = Mathf.Min(6f, span * 0.28f), over = 0.5f;
        Vector3 P(float a, float b, float y) => alongX ? new Vector3(a, y, b) : new Vector3(b, y, a);
        int segs = Mathf.Max(1, Mathf.RoundToInt(len / 7f));
        float sl = (len + 2f * over) / segs;
        for (int i = 0; i < segs; i++)
        {
            float a0 = -len * 0.5f - over + i * sl, a1 = a0 + sl;
            for (int side = -1; side <= 1; side += 2)
            {
                float be = side * (span * 0.5f + over);
                Vector3 e0 = P(a0, be, top - over * rise / (span * 0.5f)), e1 = P(a1, be, top - over * rise / (span * 0.5f));
                Vector3 r0 = P(a0, 0f, top + rise), r1 = P(a1, 0f, top + rise);
                Vector3 outward = P(0f, side * rise, span * 0.5f).normalized;
                m.Begin(PoiMesh.MatRoof, PoiPart.Roof);
                m.Quad(e0, e1, r1, r0, outward);
                m.Quad(e0, e1, r1, r0, -outward);
                m.End();
            }
        }
        for (int end = -1; end <= 1; end += 2)
        {
            float a = end * len * 0.5f;
            Vector3 b0 = P(a, -span * 0.5f, top), b1 = P(a, span * 0.5f, top), apex = P(a, 0f, top + rise);
            Vector3 outward = P(end, 0f, 0f);
            m.Begin(PoiMesh.MatWall, PoiPart.Parapet);
            m.Quad(b0, b1, apex, apex, outward);
            m.Quad(b0, b1, apex, apex, -outward);
            m.End();
        }
    }

    // Factory saw-tooth roof: sloped panels facing back, glazed north-light strips facing front.
    static void Sawtooth(PoiMesh m, float W, float D, float top)
    {
        const float rise = 2.6f;
        int teeth = Mathf.Max(1, Mathf.RoundToInt(D / 8f));
        float step = D / teeth;
        int segs = Mathf.Max(1, Mathf.RoundToInt(W / 8f));
        float sw = W / segs;
        for (int t = 0; t < teeth; t++)
        {
            float z0 = -D * 0.5f + t * step, z1 = z0 + step;
            for (int i = 0; i < segs; i++)
            {
                float x0 = -W * 0.5f + i * sw, x1 = x0 + sw;
                m.Begin(PoiMesh.MatRoof, PoiPart.Roof);
                Vector3 a = new Vector3(x0, top, z0), b = new Vector3(x1, top, z0), c = new Vector3(x1, top + rise, z1), d = new Vector3(x0, top + rise, z1);
                Vector3 up = new Vector3(0f, step, -rise).normalized;
                m.Quad(a, b, c, d, up);
                m.Quad(a, b, c, d, -up);
                m.End();
                m.Begin(PoiMesh.MatGlass, PoiPart.Glass);
                m.Face(new Vector3((x0 + x1) * 0.5f, top + rise * 0.5f, z1), Vector3.forward, Vector3.up, sw * 0.5f, rise * 0.5f);
                m.End();
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * W * 0.5f;
                m.Begin(PoiMesh.MatWall, PoiPart.Parapet);
                Vector3 a = new Vector3(x, top, z0), b = new Vector3(x, top, z1), c = new Vector3(x, top + rise, z1);
                m.Quad(a, b, c, c, Vector3.right * side);
                m.Quad(a, b, c, c, -Vector3.right * side);
                m.End();
            }
        }
    }

    // Columned portico with a pediment in front of the entrance (sanatorium, culture house, offices).
    static void Portico(PoiMesh m, PoiBuildingSpec s, float W, float D, float H, float plinthDepth)
    {
        float pw = Mathf.Min(W * 0.45f, 20f), depth = 4.2f;
        float colH = Mathf.Min(H, s.floorH * 2f);
        int nc = Mathf.Clamp(Mathf.RoundToInt(pw / 3.2f) + 1, 4, 8);
        float zc = D * 0.5f + depth - 0.8f;
        m.Begin(PoiMesh.MatTrim, PoiPart.Plinth);
        m.BoxMinMax(new Vector3(-pw * 0.5f - 0.6f, -plinthDepth, D * 0.5f), new Vector3(pw * 0.5f + 0.6f, Y0, D * 0.5f + depth + 1.2f));
        m.End();
        for (int i = 0; i < nc; i++)
        {
            float x = -pw * 0.5f + i * pw / (nc - 1);
            m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
            m.BoxMinMax(new Vector3(x - 0.45f, Y0, zc - 0.45f), new Vector3(x + 0.45f, Y0 + 0.4f, zc + 0.45f));
            m.Box(new Vector3(x, Y0 + colH * 0.5f, zc), new Vector3(0.32f, colH * 0.5f, 0.32f), Quaternion.Euler(0f, 45f, 0f));
            m.Box(new Vector3(x, Y0 + colH * 0.5f, zc), new Vector3(0.32f, colH * 0.5f, 0.32f), Quaternion.identity);
            m.End();
        }
        float ty = Y0 + colH;
        m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
        m.BoxMinMax(new Vector3(-pw * 0.5f - 0.6f, ty, D * 0.5f), new Vector3(pw * 0.5f + 0.6f, ty + 0.9f, zc + 0.7f));
        m.End();
        float rise = Mathf.Min(2.4f, pw * 0.14f), y = ty + 0.9f, hx = pw * 0.5f + 0.6f;
        Vector3 b0 = new Vector3(-hx, y, zc + 0.7f), b1 = new Vector3(hx, y, zc + 0.7f), apex = new Vector3(0f, y + rise, zc + 0.7f);
        m.Begin(PoiMesh.MatWall, PoiPart.Detail);
        m.Quad(b0, b1, apex, apex, Vector3.forward);
        m.End();
        Vector3 r0 = new Vector3(0f, y + rise, D * 0.5f), l0 = new Vector3(-hx, y, D * 0.5f), q0 = new Vector3(hx, y, D * 0.5f);
        m.Begin(PoiMesh.MatRoof, PoiPart.Detail);
        m.Quad(b0, apex, r0, l0, new Vector3(-rise, hx, 0f));
        m.Quad(apex, b1, q0, r0, new Vector3(rise, hx, 0f));
        m.End();
    }

    static void Canopy(PoiMesh m, float D)
    {
        m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
        m.BoxMinMax(new Vector3(-2.2f, Y0 + 2.9f, D * 0.5f), new Vector3(2.2f, Y0 + 3.15f, D * 0.5f + 2.2f));
        m.BoxMinMax(new Vector3(-2f, Y0, D * 0.5f + 1.8f), new Vector3(-1.8f, Y0 + 2.9f, D * 0.5f + 2f));
        m.BoxMinMax(new Vector3(1.8f, Y0, D * 0.5f + 1.8f), new Vector3(2f, Y0 + 2.9f, D * 0.5f + 2f));
        m.End();
    }

    // ---- industrial halls ----

    // One tall storey: solid lower wall, a ribbon of glazing, a solid band on top; big gates on the front.
    static void Hall(PoiMesh m, PoiBuildingSpec s)
    {
        float W = s.width, D = s.depth, H = s.floorH;
        float low = Mathf.Min(4f, H * 0.35f), band = H - 1.6f;
        var faces = Faces(W, D);
        for (int k = 0; k < 4; k++)
        {
            var w = faces[k];
            int n = Mathf.Max(1, Mathf.RoundToInt(w.L / 6f));
            float bw = w.L / n;
            var gates = new HashSet<int>();
            if (k == 0) { gates.Add(n / 2); if (n >= 7) { gates.Add(1); gates.Add(n - 2); } }
            if (k == 2 && s.role == PoiRole.Workshop) gates.Add(n / 2);
            for (int i = 0; i < n; i++)
            {
                float u0 = -w.L * 0.5f + i * bw, u1 = u0 + bw;
                bool corner = i == 0 || i == n - 1;
                bool gate = gates.Contains(i) && bw >= 4.5f;
                float gateH = Mathf.Min(5.5f, band - 1f);
                m.Begin(PoiMesh.MatWall, corner ? PoiPart.Corner : PoiPart.Wall);
                float pier = gate ? 0.6f : 0.5f;
                WallBox(m, w, u0, u0 + pier, gate ? Y0 : Y0 + low, Y0 + band);
                WallBox(m, w, u1 - pier, u1, gate ? Y0 : Y0 + low, Y0 + band);
                if (!gate) WallBox(m, w, u0, u1, Y0, Y0 + low);
                else WallBox(m, w, u0 + pier, u1 - pier, Y0 + gateH, Y0 + gateH + 0.5f);
                WallBox(m, w, u0, u1, Y0 + band, Y0 + H);
                m.End();
                float g0 = gate ? gateH + 0.5f : low;
                if (band - g0 > 0.4f)
                {
                    m.Begin(PoiMesh.MatGlass, PoiPart.Glass);
                    Pane(m, w, u0 + pier, u1 - pier, Y0 + g0, Y0 + band, 0.2f);
                    m.End();
                }
                if (gate)
                {
                    m.Begin(PoiMesh.MatDark, PoiPart.Detail);
                    Pane(m, w, u0 + pier, u1 - pier, Y0, Y0 + gateH, 0.3f);
                    m.End();
                }
            }
            if (s.roof == PoiRoof.Flat)
                for (float u = -w.L * 0.5f; u < w.L * 0.5f - 0.01f; u += 6f)
                {
                    m.Begin(PoiMesh.MatTrim, PoiPart.Parapet);
                    WallBox(m, w, u, Mathf.Min(u + 6f, w.L * 0.5f), Y0 + H, Y0 + H + 0.7f, 0.4f, 0.08f);
                    m.End();
                }
        }
        Slabs(m, W, D, 1, H, s.roof == PoiRoof.Flat);
        Roof(m, s, W, D, Y0 + H);
    }

    // A row of lock-up garages: a door per bay on the front, solid elsewhere.
    static void Garages(PoiMesh m, PoiBuildingSpec s)
    {
        float W = s.width, D = s.depth, H = s.floorH;
        var faces = Faces(W, D);
        for (int k = 0; k < 4; k++)
        {
            var w = faces[k];
            int n = Mathf.Max(1, Mathf.RoundToInt(w.L / 3.5f));
            float bw = w.L / n;
            for (int i = 0; i < n; i++)
            {
                float u0 = -w.L * 0.5f + i * bw, u1 = u0 + bw;
                m.Begin(PoiMesh.MatWall, i == 0 || i == n - 1 ? PoiPart.Corner : PoiPart.Wall);
                if (k != 0) { WallBox(m, w, u0, u1, Y0, Y0 + H); m.End(); continue; }
                float dh = Mathf.Min(2.4f, H - 0.5f);
                WallBox(m, w, u0, u0 + 0.35f, Y0, Y0 + H);
                WallBox(m, w, u1 - 0.35f, u1, Y0, Y0 + H);
                WallBox(m, w, u0 + 0.35f, u1 - 0.35f, Y0 + dh, Y0 + H);
                m.End();
                m.Begin(PoiMesh.MatDark, PoiPart.Detail);
                Pane(m, w, u0 + 0.35f, u1 - 0.35f, Y0, Y0 + dh, 0.12f);
                m.End();
            }
        }
        // Slightly overhanging flat roof.
        int segs = Mathf.Max(1, Mathf.RoundToInt(W / 7f));
        float sw = (W + 1f) / segs;
        for (int i = 0; i < segs; i++)
        {
            m.Begin(PoiMesh.MatRoof, PoiPart.Roof);
            float x0 = -W * 0.5f - 0.5f + i * sw;
            m.BoxMinMax(new Vector3(x0, Y0 + H, -D * 0.5f - 0.3f), new Vector3(x0 + sw, Y0 + H + 0.25f, D * 0.5f + 0.6f));
            m.End();
        }
    }

    // ---- towers and special shapes ----

    static void Chimney(PoiMesh m, PoiBuildingSpec s)
    {
        float H = s.floorH;
        float r0 = Mathf.Max(1.3f, H * 0.05f), r1 = r0 * 0.55f;
        m.Begin(PoiMesh.MatWall, PoiPart.Ring);
        m.BoxMinMax(new Vector3(-r0 - 0.4f, 0f, -r0 - 0.4f), new Vector3(r0 + 0.4f, Y0 + 2.4f, r0 + 0.4f));
        m.End();
        int rings = Mathf.Max(3, Mathf.CeilToInt((H - 2.4f) / 3f));
        float rh = (H - 2.4f) / rings;
        for (int i = 0; i < rings; i++)
        {
            float y0 = Y0 + 2.4f + i * rh, y1 = y0 + rh;
            float ra = Mathf.Lerp(r0, r1, (float)i / rings), rb = Mathf.Lerp(r0, r1, (float)(i + 1) / rings);
            bool band = i % 5 == 3 || i >= rings - 1;
            m.Begin(band ? PoiMesh.MatTrim : PoiMesh.MatWall, PoiPart.Ring);
            m.Prism(Vector3.zero, y0, y1, ra, rb, 10);
            if (i == rings - 1)
            {
                m.Annulus(Vector3.zero, y1, rb * 0.7f, rb, 10);
                m.Prism(Vector3.zero, y1 - 1.5f, y1, rb * 0.7f, rb * 0.7f, 10, 0f, 360f, true);
            }
            m.End();
        }
    }

    static void WaterTower(PoiMesh m, PoiBuildingSpec s)
    {
        float H = s.floorH;
        float shaftTop = H * 0.68f, tankTop = H * 0.9f;
        const float rs = 2.1f, rt = 3.8f;
        int parts = 3;
        for (int i = 0; i < parts; i++)
        {
            float y0 = Y0 + i * (shaftTop - Y0) / parts, y1 = Y0 + (i + 1) * (shaftTop - Y0) / parts;
            m.Begin(PoiMesh.MatWall, PoiPart.Ring);
            m.Prism(Vector3.zero, y0, y1, rs + 0.25f * (parts - i) / parts, rs + 0.25f * (parts - i - 1) / parts, 8);
            m.End();
        }
        m.Begin(PoiMesh.MatDark, PoiPart.Ring);
        m.Face(new Vector3(0f, Y0 + 1.2f, rs + 0.2f), Vector3.forward, Vector3.up, 0.5f, 1.1f);
        m.End();
        for (int half = 0; half < 2; half++)
        {
            m.Begin(PoiMesh.MatTrim, PoiPart.Ring);
            m.Prism(Vector3.zero, shaftTop + 0.6f, tankTop, rt, rt, 6, half * 180f, half * 180f + 180f);
            m.Prism(Vector3.zero, shaftTop, shaftTop + 0.6f, rs, rt, 6, half * 180f, half * 180f + 180f);
            m.End();
        }
        m.Begin(PoiMesh.MatRoof, PoiPart.Ring);
        m.Cone(Vector3.zero, tankTop, rt + 0.3f, H, 12);
        m.End();
    }

    static void Dome(PoiMesh m, PoiBuildingSpec s)
    {
        float R = s.width * 0.5f, drum = s.floorH;
        const int sides = 16;
        float step = 360f / sides;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * step, a1 = a0 + step;
            bool glass = i % 2 == 1;
            m.Begin(PoiMesh.MatWall, PoiPart.Wall);
            if (glass)
            {
                m.Prism(Vector3.zero, Y0, Y0 + 1.2f, R, R, 1, a0, a1);
                m.Prism(Vector3.zero, Y0 + drum - 1.2f, Y0 + drum, R, R, 1, a0, a1);
                m.Prism(Vector3.zero, Y0, Y0 + 1.2f, R - T, R - T, 1, a0, a1, true);
                m.Prism(Vector3.zero, Y0 + drum - 1.2f, Y0 + drum, R - T, R - T, 1, a0, a1, true);
            }
            else
            {
                m.Prism(Vector3.zero, Y0, Y0 + drum, R, R, 1, a0, a1);
                m.Prism(Vector3.zero, Y0, Y0 + drum, R - T, R - T, 1, a0, a1, true);
            }
            m.End();
            if (glass)
            {
                m.Begin(PoiMesh.MatGlass, PoiPart.Glass);
                m.Prism(Vector3.zero, Y0 + 1.2f, Y0 + drum - 1.2f, R - 0.15f, R - 0.15f, 1, a0, a1);
                m.End();
            }
        }
        // Dome: latitude bands, each in four quarters.
        const int bands = 5;
        float rise = R * 0.8f;
        for (int b = 0; b < bands; b++)
        {
            float p0 = b * 90f / bands * Mathf.Deg2Rad, p1 = (b + 1) * 90f / bands * Mathf.Deg2Rad;
            float ra = R * Mathf.Cos(p0), rb = R * Mathf.Cos(p1);
            float ya = Y0 + drum + rise * Mathf.Sin(p0), yb = Y0 + drum + rise * Mathf.Sin(p1);
            for (int q = 0; q < 4; q++)
            {
                m.Begin(PoiMesh.MatTrim, b == bands - 1 ? PoiPart.Ring : PoiPart.Roof);
                if (rb < 0.2f) m.Cone(Vector3.zero, ya, ra, yb, 4);
                else
                {
                    m.Prism(Vector3.zero, ya, yb, ra, rb, 4, q * 90f, q * 90f + 90f);
                    m.Prism(Vector3.zero, ya, yb, ra - 0.2f, rb - 0.2f, 4, q * 90f, q * 90f + 90f, true);
                }
                m.End();
                if (rb < 0.2f) break;
            }
        }
        // Entrance block.
        m.Begin(PoiMesh.MatWall, PoiPart.Wall);
        m.BoxMinMax(new Vector3(-4f, Y0, R - 1f), new Vector3(4f, Y0 + 4.5f, R + 4f));
        m.End();
        m.Begin(PoiMesh.MatDark, PoiPart.Detail);
        m.Face(new Vector3(0f, Y0 + 1.5f, R + 4.02f), Vector3.forward, Vector3.up, 1.6f, 1.5f);
        m.End();
        m.Begin(PoiMesh.MatTrim, PoiPart.Roof);
        m.Annulus(Vector3.zero, Y0 + drum - 0.25f, 0f, R - T, sides);
        m.End();
    }

    static void Watchtower(PoiMesh m, PoiBuildingSpec s)
    {
        float H = s.floorH, hw = s.width * 0.5f;
        float deck = H - 2.6f;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            m.Begin(PoiMesh.MatTrim, PoiPart.Ring);
            m.BoxMinMax(new Vector3(sx * hw - 0.18f, Y0, sz * hw - 0.18f), new Vector3(sx * hw + 0.18f, Y0 + deck, sz * hw + 0.18f));
            m.End();
        }
        m.Begin(PoiMesh.MatTrim, PoiPart.Ring);
        m.BoxMinMax(new Vector3(-hw - 0.5f, Y0 + deck - 0.25f, -hw - 0.5f), new Vector3(hw + 0.5f, Y0 + deck, hw + 0.5f));
        m.End();
        m.Begin(PoiMesh.MatWall, PoiPart.Ring);
        foreach (var w in Faces(s.width + 1f, s.width + 1f)) WallBox(m, w, -w.L * 0.5f, w.L * 0.5f, Y0 + deck, Y0 + deck + 1.1f, 0.15f);
        m.End();
        m.Begin(PoiMesh.MatDark, PoiPart.Ring);
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
            m.BoxMinMax(new Vector3(sx * (hw + 0.4f) - 0.08f, Y0 + deck, sz * (hw + 0.4f) - 0.08f), new Vector3(sx * (hw + 0.4f) + 0.08f, Y0 + H - 0.2f, sz * (hw + 0.4f) + 0.08f));
        m.End();
        m.Begin(PoiMesh.MatRoof, PoiPart.Ring);
        m.BoxMinMax(new Vector3(-hw - 0.8f, Y0 + H - 0.2f, -hw - 0.8f), new Vector3(hw + 0.8f, Y0 + H, hw + 0.8f));
        m.End();
    }

    static void Fountain(PoiMesh m, PoiBuildingSpec s)
    {
        float R = s.width * 0.5f;
        const int sides = 12;
        for (int i = 0; i < sides; i++)
        {
            float a = (i + 0.5f) * 360f / sides;
            float seg = 2f * R * Mathf.Sin(Mathf.PI / sides) + 0.1f;
            Vector3 d = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            m.Begin(PoiMesh.MatTrim, PoiPart.Parapet);
            m.Box(d * (R - 0.25f) + Vector3.up * (Y0 + 0.35f), new Vector3(seg * 0.5f, 0.35f, 0.25f), Quaternion.Euler(0f, a, 0f));
            m.End();
        }
        m.Begin(PoiMesh.MatGlass, PoiPart.Glass);
        m.Annulus(Vector3.zero, Y0 + 0.45f, 0f, R - 0.4f, sides);
        m.End();
        m.Begin(PoiMesh.MatTrim, PoiPart.Detail);
        m.BoxMinMax(new Vector3(-0.5f, Y0, -0.5f), new Vector3(0.5f, Y0 + 1.6f, 0.5f));
        m.BoxMinMax(new Vector3(-1.4f, Y0 + 1.6f, -1.4f), new Vector3(1.4f, Y0 + 1.9f, 1.4f));
        m.BoxMinMax(new Vector3(-0.25f, Y0 + 1.9f, -0.25f), new Vector3(0.25f, Y0 + 2.6f, 0.25f));
        m.End();
    }

    // ---------- damage stages ----------

    // stage 1 (<=75% HP): glass, some bays and parapets; 2 (<=45%): a top corner collapses with the roof above it;
    // 3 (<=15%): the upper half and the whole roof are gone, the lower floors are full of holes; 4: rubble.
    static void AssignDrops(PoiMesh m, PoiBuildingSpec s, int seed)
    {
        float H = Mathf.Max(1f, s.role == PoiRole.Dome ? TopOf(s) : IsTower(s.role) ? s.floorH : s.floors * s.floorH);
        float hw = s.width * 0.5f, hd = s.depth * 0.5f;
        Vector2 corner = new Vector2(Hash(seed, 9001) < 0.5f ? -hw : hw, Hash(seed, 9002) < 0.5f ? -hd : hd);
        float cornerR = Mathf.Min(s.width, s.depth) * 0.5f + 3f;
        bool tower = IsTower(s.role);
        for (int i = 0; i < m.pieces.Count; i++)
        {
            var p = m.pieces[i];
            float r = Hash(seed, i);
            Vector3 c = p.Center;
            float hf = Mathf.Clamp01((c.y - Y0) / H);
            int drop;
            switch (p.part)
            {
                case PoiPart.Plinth: drop = 4; break;
                case PoiPart.Glass: drop = r < 0.7f ? 1 : 2; break;
                case PoiPart.Corner: drop = WallDrop(0.4f + 0.6f * r, hf); break;
                case PoiPart.Wall: drop = WallDrop(r, hf); break;
                case PoiPart.Slab: drop = r < 0.15f ? 2 : r < 0.4f ? 3 : 4; break;
                case PoiPart.Roof: drop = r < 0.2f ? 2 : 3; break;
                case PoiPart.Parapet: drop = r < 0.25f ? 1 : r < 0.6f ? 2 : 3; break;
                case PoiPart.Ring: drop = hf > 0.85f ? 1 : hf > 0.6f ? 2 : hf > 0.3f ? 3 : 4; break;
                default: drop = r < 0.3f ? 2 : 3; break;
            }
            if (!tower && p.part != PoiPart.Plinth && p.part != PoiPart.Ring)
            {
                if (hf > 0.5f && new Vector2(c.x - corner.x, c.z - corner.y).magnitude < cornerR) drop = Mathf.Min(drop, 2);
                if (hf > 0.55f) drop = Mathf.Min(drop, 3);
            }
            p.drop = (byte)drop;
            m.pieces[i] = p;
        }
    }

    static int WallDrop(float r, float hf) => r < 0.10f + 0.15f * hf ? 1 : r < 0.30f + 0.30f * hf ? 2 : r < 0.55f + 0.40f * hf ? 3 : 4;

    // ---------- far shell (cheap stand-in beyond the detail range) ----------

    public static PoiMesh Shell(PoiBuildingSpec s)
    {
        var m = new PoiMesh();
        float hw = s.width * 0.5f, hd = s.depth * 0.5f;
        switch (s.role)
        {
            case PoiRole.Chimney:
            {
                float r0 = Mathf.Max(1.3f, s.floorH * 0.05f);
                m.Begin(PoiMesh.MatWall, PoiPart.Ring);
                m.Prism(Vector3.zero, 0f, Y0 + s.floorH, r0, r0 * 0.55f, 6);
                m.End();
                break;
            }
            case PoiRole.WaterTower:
                m.Begin(PoiMesh.MatWall, PoiPart.Ring);
                m.Prism(Vector3.zero, 0f, s.floorH * 0.68f, 2.3f, 2.1f, 6);
                m.End();
                m.Begin(PoiMesh.MatTrim, PoiPart.Ring);
                m.Prism(Vector3.zero, s.floorH * 0.68f, s.floorH * 0.9f, 3.8f, 3.8f, 8);
                m.End();
                m.Begin(PoiMesh.MatRoof, PoiPart.Ring);
                m.Cone(Vector3.zero, s.floorH * 0.9f, 4.1f, s.floorH, 8);
                m.End();
                break;
            case PoiRole.Dome:
                m.Begin(PoiMesh.MatWall, PoiPart.Wall);
                m.Prism(Vector3.zero, 0f, Y0 + s.floorH, hw, hw, 12);
                m.End();
                m.Begin(PoiMesh.MatTrim, PoiPart.Roof);
                m.Prism(Vector3.zero, Y0 + s.floorH, Y0 + s.floorH + hw * 0.5f, hw, hw * 0.7f, 12);
                m.Cone(Vector3.zero, Y0 + s.floorH + hw * 0.5f, hw * 0.7f, Y0 + s.floorH + hw * 0.8f, 12);
                m.End();
                break;
            case PoiRole.Fountain:
            case PoiRole.Watchtower:
                m.Begin(PoiMesh.MatTrim, PoiPart.Wall);
                m.BoxMinMax(new Vector3(-hw, 0f, -hd), new Vector3(hw, Y0 + TopOf(s), hd));
                m.End();
                break;
            default:
            {
                float H = Y0 + s.floors * s.floorH;
                m.Begin(PoiMesh.MatWall, PoiPart.Wall);
                m.BoxMinMax(new Vector3(-hw, 0f, -hd), new Vector3(hw, H, hd));
                m.End();
                m.Begin(PoiMesh.MatRoof, PoiPart.Roof);
                if (s.roof == PoiRoof.Gable)
                {
                    bool alongX = s.width >= s.depth;
                    float rise = Mathf.Min(6f, Mathf.Min(s.width, s.depth) * 0.28f);
                    if (alongX)
                    {
                        m.Quad(new Vector3(-hw, H, -hd), new Vector3(hw, H, -hd), new Vector3(hw, H + rise, 0f), new Vector3(-hw, H + rise, 0f), new Vector3(0f, 1f, -1f));
                        m.Quad(new Vector3(-hw, H, hd), new Vector3(hw, H, hd), new Vector3(hw, H + rise, 0f), new Vector3(-hw, H + rise, 0f), new Vector3(0f, 1f, 1f));
                        m.Quad(new Vector3(-hw, H, -hd), new Vector3(-hw, H, hd), new Vector3(-hw, H + rise, 0f), new Vector3(-hw, H + rise, 0f), Vector3.left);
                        m.Quad(new Vector3(hw, H, -hd), new Vector3(hw, H, hd), new Vector3(hw, H + rise, 0f), new Vector3(hw, H + rise, 0f), Vector3.right);
                    }
                    else
                    {
                        m.Quad(new Vector3(-hw, H, -hd), new Vector3(-hw, H, hd), new Vector3(0f, H + rise, hd), new Vector3(0f, H + rise, -hd), new Vector3(-1f, 1f, 0f));
                        m.Quad(new Vector3(hw, H, -hd), new Vector3(hw, H, hd), new Vector3(0f, H + rise, hd), new Vector3(0f, H + rise, -hd), new Vector3(1f, 1f, 0f));
                        m.Quad(new Vector3(-hw, H, -hd), new Vector3(hw, H, -hd), new Vector3(0f, H + rise, -hd), new Vector3(0f, H + rise, -hd), Vector3.back);
                        m.Quad(new Vector3(-hw, H, hd), new Vector3(hw, H, hd), new Vector3(0f, H + rise, hd), new Vector3(0f, H + rise, hd), Vector3.forward);
                    }
                }
                else m.Face(new Vector3(0f, H + 0.02f, 0f), Vector3.up, Vector3.forward, hw, hd);
                m.End();
                if (s.role == PoiRole.Church)
                {
                    float tx = ChurchTowerX(s), th = ChurchTowerW * 0.5f;
                    m.Begin(PoiMesh.MatWall, PoiPart.Wall);
                    m.BoxMinMax(new Vector3(tx - th, 0f, -th), new Vector3(tx + th, Y0 + ChurchTowerH, th));
                    m.End();
                    m.Begin(PoiMesh.MatTrim, PoiPart.Roof);
                    m.Cone(new Vector3(tx, 0f, 0f), Y0 + ChurchTowerH, th, Y0 + ChurchTowerH + 3.4f, 8);
                    m.End();
                }
                // Dark window bands so the shell does not read as a blank box.
                m.Begin(PoiMesh.MatGlass, PoiPart.Glass);
                if (!IsHall(s.role) && s.role != PoiRole.Garages && s.role != PoiRole.Bunker)
                    for (int f = 0; f < s.floors; f++)
                    {
                        float y = Y0 + f * s.floorH + s.floorH * 0.55f, bh = Mathf.Min(0.8f, s.floorH * 0.25f);
                        m.Face(new Vector3(0f, y, hd + 0.03f), Vector3.forward, Vector3.up, hw - 0.6f, bh);
                        m.Face(new Vector3(0f, y, -hd - 0.03f), Vector3.back, Vector3.up, hw - 0.6f, bh);
                        m.Face(new Vector3(hw + 0.03f, y, 0f), Vector3.right, Vector3.up, hd - 0.6f, bh);
                        m.Face(new Vector3(-hw - 0.03f, y, 0f), Vector3.left, Vector3.up, hd - 0.6f, bh);
                    }
                else if (IsHall(s.role))
                {
                    float y = Y0 + s.floorH * 0.6f, bh = s.floorH * 0.18f;
                    m.Face(new Vector3(0f, y, hd + 0.03f), Vector3.forward, Vector3.up, hw - 0.6f, bh);
                    m.Face(new Vector3(0f, y, -hd - 0.03f), Vector3.back, Vector3.up, hw - 0.6f, bh);
                    m.Face(new Vector3(hw + 0.03f, y, 0f), Vector3.right, Vector3.up, hd - 0.6f, bh);
                    m.Face(new Vector3(-hw - 0.03f, y, 0f), Vector3.left, Vector3.up, hd - 0.6f, bh);
                }
                m.End();
                break;
            }
        }
        return m;
    }

    // ---------- rubble (stage 4) ----------

    // A heap of broken slabs and bricks on the plinth, jagged wall stubs round the edge. Towers fall over: their
    // rubble lies in a line in 'fallDir' (local).
    public static PoiMesh Rubble(PoiBuildingSpec s, int seed, float plinthDepth, Vector3 fallDir)
    {
        var m = new PoiMesh();
        var rng = new System.Random(seed ^ 0x5bd1e995);
        float R() => (float)rng.NextDouble();
        float hw = s.width * 0.5f, hd = s.depth * 0.5f;
        float H = TopOf(s);
        bool tower = IsTower(s.role);
        m.Begin(PoiMesh.MatTrim, PoiPart.Plinth);
        m.BoxMinMax(new Vector3(-hw - 0.4f, -plinthDepth, -hd - 0.4f), new Vector3(hw + 0.4f, Y0, hd + 0.4f));
        m.End();
        fallDir.y = 0f;
        fallDir = fallDir.sqrMagnitude > 1e-4f ? fallDir.normalized : Vector3.forward;
        Vector3 side = new Vector3(fallDir.z, 0f, -fallDir.x);
        float area = s.width * s.depth;
        int count = tower ? Mathf.Clamp(Mathf.RoundToInt(H * 1.2f), 10, 60) : Mathf.Clamp(Mathf.RoundToInt(area / 7f), 18, 260);
        float peak = tower ? 1.2f : Mathf.Clamp(H * 0.16f, 1f, 4.5f);
        float sizeK = IsHall(s.role) ? 1.4f : 1f;
        for (int i = 0; i < count; i++)
        {
            Vector3 pos;
            float d;
            if (tower)
            {
                float along = R() * H * 0.85f;
                pos = fallDir * along + side * (R() - 0.5f) * Mathf.Max(2f, s.width) * 1.2f;
                d = along / (H * 0.85f);
            }
            else
            {
                float x = (R() * 2f - 1f) * hw * 0.95f, z = (R() * 2f - 1f) * hd * 0.95f;
                pos = new Vector3(x, 0f, z);
                d = Mathf.Max(Mathf.Abs(x) / Mathf.Max(1f, hw), Mathf.Abs(z) / Mathf.Max(1f, hd));
            }
            float y = Y0 + R() * peak * (1f - d * d) * (tower ? 0.6f : 1f);
            float sx = (0.5f + R() * 1.8f) * sizeK, sy = 0.25f + R() * 0.7f, sz = (0.5f + R() * 1.6f) * sizeK;
            float rr = R();
            int mat = rr < 0.6f ? PoiMesh.MatWall : rr < 0.9f ? PoiMesh.MatTrim : PoiMesh.MatDark;
            m.Begin(mat, PoiPart.Detail);
            m.Box(pos + Vector3.up * y, new Vector3(sx, sy, sz) * 0.5f, Quaternion.Euler((R() - 0.5f) * 50f, R() * 360f, (R() - 0.5f) * 50f));
            m.End();
        }
        // Wall stubs along the perimeter (or the tower's base).
        if (tower)
        {
            m.Begin(PoiMesh.MatWall, PoiPart.Wall);
            float r0 = Mathf.Max(1.2f, s.width * 0.4f);
            m.Prism(Vector3.zero, Y0, Y0 + 1.5f + R() * 2.5f, r0, r0 * 0.95f, 8);
            m.End();
        }
        else
        {
            float perim = 2f * (s.width + s.depth);
            int stubs = Mathf.Clamp(Mathf.RoundToInt(perim / 9f), 4, 28);
            float stubH = Mathf.Clamp(H * 0.3f, 1f, 5f);
            for (int i = 0; i < stubs; i++)
            {
                float t = R() * perim;
                Vector3 p; float yaw;
                if (t < s.width) { p = new Vector3(-hw + t, 0f, hd - T * 0.5f); yaw = 0f; }
                else if (t < s.width + s.depth) { p = new Vector3(hw - T * 0.5f, 0f, hd - (t - s.width)); yaw = 90f; }
                else if (t < 2f * s.width + s.depth) { p = new Vector3(hw - (t - s.width - s.depth), 0f, -hd + T * 0.5f); yaw = 0f; }
                else { p = new Vector3(-hw + T * 0.5f, 0f, -hd + (t - 2f * s.width - s.depth)); yaw = 90f; }
                float w = 0.8f + R() * 2.2f, h = 0.6f + R() * stubH;
                m.Begin(PoiMesh.MatWall, PoiPart.Wall);
                m.Box(p + Vector3.up * (Y0 + h * 0.5f), new Vector3(w * 0.5f, h * 0.5f, T * 0.5f), Quaternion.Euler(0f, yaw, 0f));
                float w2 = w * (0.3f + R() * 0.4f), h2 = h * (0.3f + R() * 0.5f);
                Vector3 off = Quaternion.Euler(0f, yaw, 0f) * new Vector3((R() - 0.5f) * (w - w2), 0f, 0f);
                m.Box(p + off + Vector3.up * (Y0 + h + h2 * 0.5f), new Vector3(w2 * 0.5f, h2 * 0.5f, T * 0.5f), Quaternion.Euler(0f, yaw, (R() - 0.5f) * 10f));
                m.End();
            }
        }
        return m;
    }
}
