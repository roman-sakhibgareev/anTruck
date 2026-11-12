using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// The Blender props (blenderAgentDirectory/Props, imported to Assets/Models/Props) for the countryside:
// houses with fenced yards and outbuildings, Soviet cars, trees, bushes, rocks, road furniture
// and ant-infested variants (the same dirt as the anthills). Every prop is baked into the chunk
// meshes of CountrysideBuilder (one submesh per material, material = the prop's colour).
public static partial class CountrysideBuilder
{
    const string PropFolder = "Assets/Models/Props";

    class PropPart
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<int> t = new List<int>();
    }

    class PropData
    {
        public string name;
        public readonly Dictionary<string, PropPart> parts = new Dictionary<string, PropPart>();
        public Bounds bounds;
        public Vector3 size => bounds.size;
    }

    static readonly Dictionary<string, PropData> propCache = new Dictionary<string, PropData>();
    static readonly Dictionary<string, float> Smoothness = new Dictionary<string, float>();
    static int propsMissing;
    static readonly string[] VarietyNames = { "Cow_Brown", "Cow_Spotted", "Crows_Flock", "Dog_Stray", "Geese_Group", "Goat_Pair", "Hens_Group", "Horse_Bay", "Sheep_Flock", "Ammo_Crates_Stack", "Campfire_Logs", "Jerrycans_Group", "Cable_Drum", "Fuel_Tank_Horizontal", "Pipe_Stack", "Radio_Mast", "Silo_Concrete", "Transformer_Substation", "Water_Tower", "Bathtub_Old", "Bed_Frame_Rusty", "Fridge_Abandoned", "Gas_Cylinders", "Scrap_Heap", "Sofa_Old", "Washing_Machine_Old", "Wheelbarrow_Rusty", "Billboard_Rusty", "Graveyard_Crosses", "Monument_Obelisk_Star", "Monument_Soldier", "Barbed_Wire_Roll", "Concrete_Barriers", "Hedgehog_Antitank", "Sandbag_Nest", "Sandbag_Wall", "Tent_Military", "Banya_Bathhouse", "Bicycle_Rusty", "Clothesline_Laundry", "Compost_Heap", "Greenhouse_Film", "Kiosk_Soviet", "Market_Stall", "Phone_Booth", "Pump_Kolonka", "Rain_Barrel", "Sandbox_Slide", "Swing_Set", "Dock_Wooden", "Footbridge_Plank", "Pond_Large", "Pond_Small", "Puddles_Set", "Rowboat_Wooden", "Stream_Straight", "Fern_Clump", "Leaf_Litter_Patch", "Meadow_Flowers_Patch", "Mushrooms_Cluster", "Path_Dirt_Straight", "Stepping_Stones", "Tank_Wreck", "Rock_Mossy_Large", "Tree_Maple_Autumn", "Combine_Harvester_Rusty" };
    static readonly Dictionary<string, int> placedCount = new Dictionary<string, int>();

    static void LogPropStats()
    {
        var list = new List<KeyValuePair<string, int>>();
        foreach (var kv in placedCount)
        {
            var p = Prop(kv.Key);
            int tris = 0;
            if (p != null) foreach (var part in p.parts.Values) tris += part.t.Count / 3;
            list.Add(new KeyValuePair<string, int>($"{kv.Key} x{kv.Value} ({tris} tris)", tris * kv.Value));
        }
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        var sb = new System.Text.StringBuilder("Props by triangles:" + System.Environment.NewLine);
        long total = 0;
        foreach (var e in list) total += e.Value;
        for (int i = 0; i < Mathf.Min(24, list.Count); i++) sb.Append($"  {list[i].Key} = {list[i].Value}" + System.Environment.NewLine);
        sb.Append($"  total {total}");
        Debug.Log(sb.ToString());
        var variety = new System.Text.StringBuilder("Variety props placed:");
        foreach (var n in VarietyNames) variety.Append($" {n}={(placedCount.TryGetValue(n, out int vc) ? vc : 0)}");
        Debug.Log(variety.ToString());
        placedCount.Clear();
    }

    // Set per village: chance that a house / yard prop is the infested variant.
    static float villageInfest;

    static PropData Prop(string name)
    {
        if (propCache.TryGetValue(name, out var cached)) return cached;
        PropData data = null;
        var guids = AssetDatabase.FindAssets(name + " t:Model", new[] { PropFolder });
        foreach (var guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetFileNameWithoutExtension(path) != name) continue;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) continue;
            data = Bake(name, go);
            break;
        }
        if (data == null)
        {
            propsMissing++;
            Debug.LogWarning("Prop not found: " + name);
        }
        propCache[name] = data;
        return data;
    }

    static PropData Bake(string name, GameObject go)
    {
        var data = new PropData { name = name };
        // Drop the root's position/rotation but KEEP its scale: some FBX exports put the unit scale on the
        // root node (Tree_Walnut: root x100, mesh in cm), and worldToLocalMatrix would bake them 100x too small
        // while the trunk collider stays full size (invisible obstacles).
        Matrix4x4 toRoot = Matrix4x4.TRS(go.transform.position, go.transform.rotation, Vector3.one).inverse;
        bool first = true;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>();
            var mesh = mf.sharedMesh;
            if (mr == null || mesh == null) continue;
            Matrix4x4 m = toRoot * mf.transform.localToWorldMatrix;
            var verts = mesh.vertices;
            var norms = mesh.normals;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var mat = s < mr.sharedMaterials.Length ? mr.sharedMaterials[s] : null;
                string key = mat != null ? BakedName.Replace(mat.name, "") : "P_Wood";
                if (mat != null) RegisterColor(key, mat);
                if (!data.parts.TryGetValue(key, out var part)) data.parts[key] = part = new PropPart();
                var tris = mesh.GetTriangles(s);
                // The FBX is flat shaded already (split vertices): keep its vertex sharing.
                var remap = new Dictionary<int, int>();
                for (int i = 0; i < tris.Length; i += 3)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int src = tris[i + k];
                        if (!remap.TryGetValue(src, out int dst))
                        {
                            dst = part.v.Count;
                            remap[src] = dst;
                            Vector3 p = m.MultiplyPoint3x4(verts[src]);
                            part.v.Add(p);
                            part.n.Add(norms.Length > src ? m.MultiplyVector(norms[src]).normalized : Vector3.up);
                            if (first) { data.bounds = new Bounds(p, Vector3.zero); first = false; }
                            else data.bounds.Encapsulate(p);
                        }
                        part.t.Add(dst);
                    }
                }
            }
        }
        return data;
    }

    // Late-Soviet Ukrainian countryside: dull greens, straw, rust, faded paint. The Blender kit ships candy colours
    // (red/orange maples, purple lilac, pink cherry, bright blue walls), so fun colours are remapped here and
    // everything else is desaturated and darkened a little.
    static readonly Dictionary<string, Color> SovietOverride = new Dictionary<string, Color>
    {
        { "P_LeafRed", new Color(0.36f, 0.38f, 0.17f) }, { "P_LeafOrange", new Color(0.42f, 0.38f, 0.16f) },
        { "P_LeafYellow", new Color(0.46f, 0.43f, 0.20f) }, { "P_LeafDry", new Color(0.42f, 0.38f, 0.22f) },
        { "P_AppleRed", new Color(0.30f, 0.38f, 0.17f) }, { "P_Berry", new Color(0.26f, 0.34f, 0.16f) },
        { "P_FlowerPurple", new Color(0.50f, 0.46f, 0.44f) }, { "P_FlowerPink", new Color(0.55f, 0.50f, 0.46f) },
        { "P_FlowerRed", new Color(0.52f, 0.34f, 0.28f) },
        { "P_WallBlue", new Color(0.50f, 0.56f, 0.56f) }, { "P_WoodBlue", new Color(0.30f, 0.40f, 0.42f) },
        { "P_SignBlue", new Color(0.22f, 0.34f, 0.46f) }, { "P_Plinth", new Color(0.46f, 0.47f, 0.46f) },
        { "P_WallYellow", new Color(0.66f, 0.62f, 0.46f) }, { "P_Pumpkin", new Color(0.58f, 0.40f, 0.18f) },
    };

    static Color SovietGrade(string name, Color c)
    {
        if (SovietOverride.TryGetValue(name, out var o)) return o;
        Color.RGBToHSV(c, out float h, out float s, out float v);
        if (name.Contains("Leaf") || name.Contains("Grass") || name.Contains("Pine") || name == "P_Moss" || name == "P_Fern") { s *= 0.7f; v *= 0.8f; }
        else { s *= 0.8f; v *= 0.92f; }
        return Color.HSVToRGB(h, s, v);
    }

    static readonly System.Text.RegularExpressions.Regex BakedName = new System.Text.RegularExpressions.Regex("_([0-9A-F]{8})(?:_[TEA].*)?$");

    static void RegisterColor(string name, Material mat)
    {
        if (Palette.ContainsKey(name)) return;
        // Baked model materials are named <source>_<RRGGBBAA>[..]: the source colour is in the name (the material colour is graded).
        Color c = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : mat.color;
        var bm = BakedName.Match(mat.name);
        if (bm.Success && ColorUtility.TryParseHtmlString("#" + bm.Groups[1].Value, out var src)) c = src;
        Palette[name] = SovietGrade(name, c);
        Smoothness[name] =mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness") : 0.08f;
    }

    // ---------- Placing ----------

    // Bakes the prop into the chunk at (x, z) on the ground. Returns false when it is missing.
    static bool Place(string name, float x, float z, float yaw, float scale = 1f, bool solid = false, float lift = 0f, float solidShrink = 1f)
    {
        var p = Prop(name);
        if (p == null) return false;
        var chunk = ChunkAt(x, z);
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        var kind = KindOf(name);
        float gy = Ground(x, z);
        if (kind == DestructKind.House || kind == DestructKind.Shed) gy = LowestGround(x, z, p, q, scale, gy);
        Vector3 origin = new Vector3(x, gy + lift, z);
        bool own = recChunk == null && kind != null;
        if (own) RecBegin(chunk, kind.Value);
        placedCount.TryGetValue(name, out int pc);
        placedCount[name] = pc + 1;
        foreach (var kv in p.parts)
        {
            var buf = Mat(chunk, kv.Key);
            var part = kv.Value;
            int offset = buf.v.Count;
            for (int i = 0; i < part.v.Count; i++)
            {
                buf.v.Add(origin + q * (part.v[i] * scale));
                buf.n.Add(q * part.n[i]);
            }
            for (int i = 0; i < part.t.Count; i++) buf.t.Add(part.t[i] + offset);
        }
        if (solid) AddSolid(chunk, p, origin, q, yaw, scale, solidShrink);
        if (own)
        {
            float h = p.size.y * scale;
            Vector3 c = origin + q * (p.bounds.center * scale);
            float hx = Mathf.Max(0.25f, 0.5f * p.size.x * scale), hz = Mathf.Max(0.25f, 0.5f * p.size.z * scale);
            RecEnd(new Vector3(c.x, origin.y + p.bounds.min.y * scale, c.z), Mathf.Max(hx, hz), h, hx, hz, yaw);
        }
        return true;
    }

    // Buildings on a slope: anchor on the lowest ground under the footprint (sampled on a 3x3 grid, at most 2.5 m below
    // the centre) so the downhill side never hangs in the air; the uphill side sinks into the slope instead.
    static float LowestGround(float x, float z, PropData p, Quaternion q, float scale, float centreY)
    {
        float hx = 0.5f * p.size.x * scale, hz = 0.5f * p.size.z * scale;
        Vector3 c = q * (p.bounds.center * scale);
        float low = centreY;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                Vector3 o = q * new Vector3(i * hx, 0f, j * hz);
                low = Mathf.Min(low, Ground(x + c.x + o.x, z + c.z + o.z));
            }
        return Mathf.Max(low, centreY - 2.5f);
    }

    // Which props can be broken (DESTRUCTIBLE_PROPS.md): everything except the skip list below. Ant-infested props
    // stay intact (their AntMound owns the health); ground decals, water, road pieces, hidden-truck covers, tow
    // gear and static livestock are not objects to break.
    static DestructKind? KindOf(string n)
    {
        // Infested props break like their clean twins (the ants' dirt goes with them); ground patches and holes are decals.
        if (n.StartsWith("Infest_Mound")) return DestructKind.DirtMound;
        if (n == "Infest_Twig_Pile") return DestructKind.Bush;
        if (n.StartsWith("Infest_")) return null;
        if (n == "BusStop_Infested") return DestructKind.Shed;
        if (n == "Tractor_Infested") return DestructKind.Vehicle;
        if (n == "Barn_Infested") return DestructKind.House;
        if (n.EndsWith("_Infested")) return KindOf(n.Substring(0, n.Length - "_Infested".Length).Replace("_Ruined", "_Brick"));
        if (n == "Mound") return DestructKind.DirtMound;
        if (n.StartsWith("Road_") || n.StartsWith("Cover_") || n.StartsWith("Tow") || n.StartsWith("W01_Mound") || n.StartsWith("P_Loot")) return null;
        switch (n)
        {
            case "Pond_Large": case "Pond_Small": case "Puddles_Set": case "Stream_Straight": case "Path_Dirt_Straight":
            case "Stepping_Stones": case "Leaf_Litter_Patch": case "Meadow_Flowers_Patch": case "Dock_Wooden":
            case "Footbridge_Plank": case "Wire_Span_Section":
            case "Cow_Brown": case "Cow_Spotted": case "Crows_Flock": case "Dog_Stray": case "Geese_Group": case "Goat_Pair":
            case "Hens_Group": case "Horse_Bay": case "Sheep_Flock":
                return null;
        }
        if (n.StartsWith("House_") || n.StartsWith("Barn_") || n == "Garage_Brick" || n == "Banya_Bathhouse" || n == "Silo_Concrete" || n == "Water_Tower") return DestructKind.House;
        if (n == "Shed_Small" || n == "Outhouse" || n == "Chicken_Coop" || n == "Dog_Kennel" || n == "Kiosk_Soviet" || n == "Phone_Booth" || n.StartsWith("Bus_Stop")
            || n == "Greenhouse_Film" || n == "Market_Stall" || n.StartsWith("Well_") || n == "Cellar_Pogrib" || n == "Beehives_Row" || n == "Transformer_Substation"
            || n == "Fuel_Tank_Horizontal" || n == "Radio_Mast" || n == "Billboard_Rusty" || n == "Swing_Set" || n == "Sandbox_Slide" || n == "Clothesline_Laundry"
            || n == "Tent_Military" || n == "Woodpile" || n == "Compost_Heap" || n == "Pump_Kolonka" || n == "Sandbag_Nest") return DestructKind.Shed;
        if (n.StartsWith("Car_") || n.StartsWith("Van_") || n.StartsWith("Motorcycle_") || n.StartsWith("Tractor_") || n.StartsWith("Trailer_")
            || n.StartsWith("Cart_") || n.StartsWith("Combine_") || n == "Tank_Wreck" || n == "Rowboat_Wooden") return DestructKind.Vehicle;
        if (n.StartsWith("Bush_") || n == "Reeds_Clump" || n == "Corn_Patch" || n == "Flowers_Bed" || n == "Flowers_Hollyhock" || n == "Grass_Tuft" || n == "Pumpkins"
            || n == "Sunflowers" || n == "Weeds_Burdock" || n == "Wheat_Patch" || n == "Fern_Clump" || n == "Mushrooms_Cluster" || n == "Barbed_Wire_Roll") return DestructKind.Bush;
        if (n.StartsWith("Gate_")) return DestructKind.Gate;
        if (n.StartsWith("Fence_Concrete") || n == "Concrete_Barriers" || n == "Fence_Stone_Wall_Low" || n == "Culvert_Pipe") return DestructKind.ConcreteWall;
        if (n.StartsWith("Concrete_") || n.StartsWith("Monument_")) return DestructKind.Rock;
        if (n.StartsWith("Fence_") || n.StartsWith("Guardrail_") || n == "Sandbag_Wall") return DestructKind.Fence;
        if (n.StartsWith("Barrels") || n == "Rain_Barrel" || n == "Jerrycans_Group" || n == "Gas_Cylinders") return DestructKind.Barrel;
        if (n == "Crates_Stack" || n == "Ammo_Crates_Stack" || n == "Pallets_Stack" || n == "Tires_Stack") return DestructKind.Crate;
        if (n.StartsWith("Haystack") || n.StartsWith("Hay_Bale")) return DestructKind.Haystack;
        if (n.StartsWith("Rock") || n.StartsWith("Boulder")) return DestructKind.Rock;
        if (n.StartsWith("Pole_")) return DestructKind.Pole;
        if (n.StartsWith("Tree_")) return DestructKind.Tree;
        if (n == "Bathtub_Old" || n == "Bed_Frame_Rusty" || n == "Fridge_Abandoned" || n == "Sofa_Old" || n == "Washing_Machine_Old" || n == "Wheelbarrow_Rusty"
            || n == "Bicycle_Rusty" || n == "Cable_Drum" || n == "Pipe_Stack" || n == "Scrap_Heap" || n == "Hedgehog_Antitank") return DestructKind.Junk;
        // Street furniture, signs, lamps, stumps, logs, crosses, scarecrow and anything else small.
        return DestructKind.Prop;
    }

    // ---------- Colliders (all baked into the chunk's single Solid mesh) ----------

    // Props lower than this are not given a collider: the truck rolls over them.
    const float MinSolidHeight = 0.75f;

    // Collider shape of one placed prop: tight per-prop shapes where the bounding box would be wrong
    // (rocks, heaps = sloped frustum the truck can climb a bit; tent, log pile = low gable), else a box.
    static void AddSolid(Chunk chunk, PropData p, Vector3 origin, Quaternion q, float yaw, float scale, float shrink)
    {
        float h = p.size.y * scale;
        if (h < MinSolidHeight) return;
        Vector3 c = origin + q * (p.bounds.center * scale);
        float baseY = origin.y + p.bounds.min.y * scale;
        string n = p.name;
        if (n == "Tent_Military")
        {
            // Canvas only (poles and guy lines stick out of the bounds): A-frame, ridge along local z.
            Gable(chunk.solid, new Vector3(origin.x, origin.y, origin.z), q, 2.0f * scale, 1.5f * scale, 1.55f * scale);
            return;
        }
        if (n == "Log_Pile_Fallen")
        {
            Quaternion qx = q * Quaternion.Euler(0f, 90f, 0f);   // ridge along the long (x) side
            Gable(chunk.solid, new Vector3(c.x, baseY, c.z), qx, 0.5f * p.size.z * scale, 0.5f * p.size.x * scale * 0.95f, p.size.y * scale * 0.9f);
            return;
        }
        if (n.StartsWith("Rock") || n.StartsWith("Boulder") || n == "Scrap_Heap" || n.StartsWith("Infest_Mound") || n == "Mound")
        {
            float r = 0.5f * Mathf.Min(p.size.x, p.size.z) * scale * 0.85f;
            Prism(chunk.solid, new Vector3(c.x, baseY, c.z), r, h * 0.85f, 8, r * 0.45f);
            return;
        }
        Vector3 sz = p.size * (scale * shrink);
        // Never thinner than 0.3 m (fence boards), so the truck cannot tunnel through.
        sz.x = Mathf.Max(sz.x, 0.3f); sz.z = Mathf.Max(sz.z, 0.3f);
        Box(chunk.solid, c, sz, yaw);
    }

    // Triangular prism (tent / low pile): base 2*halfW x 2*halfL on the ground at 'pos', ridge along local z at height h.
    static void Gable(Buf b, Vector3 pos, Quaternion q, float halfW, float halfL, float h)
    {
        Vector3 P(float x, float y, float z) => pos + q * new Vector3(x, y, z);
        Vector3 a = P(-halfW, 0f, -halfL), bb = P(halfW, 0f, -halfL), c = P(halfW, 0f, halfL), d = P(-halfW, 0f, halfL);
        Vector3 r0 = P(0f, h, -halfL), r1 = P(0f, h, halfL);
        Vector3 mid = P(0f, h * 0.4f, 0f);
        Quad(b, a, r0, r1, d, P(-1f, 1f, 0f) - pos);     // -x slope
        Quad(b, bb, c, r1, r0, P(1f, 1f, 0f) - pos);     // +x slope
        Tri(b, a, bb, r0, P(0f, 0.3f, -1f) - pos);       // -z end
        Tri(b, c, d, r1, P(0f, 0.3f, 1f) - pos);         // +z end
    }

    // Upright post / trunk collider (lamps, signs, stumps): a thin prism from the ground up.
    // Called right after Place(): the post's triangles join that object's destruction record (when it is the last one
    // in the chunk and sits at the same spot), else breaking the prop would leave an invisible collider behind.
    static void SolidPost(float x, float z, float radius, float height)
    {
        var chunk = ChunkAt(x, z);
        int before = chunk.solid.t.Count;
        Prism(chunk.solid, new Vector3(x, Ground(x, z), z), radius, height, 4);
        if (recChunk != null || chunk.recs.Count == 0) return;
        var last = chunk.recs[chunk.recs.Count - 1];
        var d = new Vector2(last.pos.x - x, last.pos.z - z);
        if (last.solidFrom + last.solidCount == before && d.sqrMagnitude < 2.5f * 2.5f)
            last.solidCount += chunk.solid.t.Count - before;
    }

    // Box collider for a small prop only when it is tall enough to matter for the truck.
    static bool SolidIfTall(string name, float minHeight = 0.7f)
    {
        var p = Prop(name);
        return p != null && p.size.y >= minHeight;
    }

    static string Pick(params string[] names) => names[rng.Next(names.Length)];

    static float YawOf(Vector2 dir) => Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

    // Is the footprint (rotated) clear of the roads and the base?
    static bool FootprintFree(float x, float z, float yaw, Vector2 half, float margin = 1.2f)
    {
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        for (int ix = -1; ix <= 1; ix += 2)
        for (int iz = -1; iz <= 1; iz += 2)
        {
            Vector3 c = q * new Vector3(ix * (half.x + margin), 0f, iz * (half.y + margin));
            if (Blocked(x + c.x, z + c.z)) return false;
        }
        return true;
    }

    // ---------- Replacements of the procedural objects ----------

    static bool PropTree(float x, float z, TreeKind kind, float scale)
    {
        if (Prop("Tree_Oak") == null) return false;
        if (Blocked(x, z)) return true;
        string name;
        float trunk;
        float r = R();
        switch (kind)
        {
            case TreeKind.Pine: name = r < 0.4f ? "Tree_Pine" : r < 0.8f ? "Tree_Spruce" : "Tree_Spruce_Small"; trunk = 0.4f; break;
            case TreeKind.Poplar: name = "Tree_Poplar"; trunk = 0.3f; break;
            case TreeKind.Birch: name = r < 0.22f ? "Tree_Birch_A" : "Tree_Birch_Small"; trunk = 0.3f; break;
            case TreeKind.Fruit: name = r < 0.5f ? "Tree_Apple" : "Tree_Cherry"; trunk = 0.3f; break;
            case TreeKind.Autumn: name = r < 0.12f ? "Tree_Dead" : "Tree_Maple_Autumn"; trunk = 0.45f; break;   // Norway maple, not walnut: no walnuts in a Soviet landscape
            default: name = r < 0.3f ? "Tree_Oak" : r < 0.75f ? "Tree_Birch_A" : "Tree_Willow"; trunk = 0.5f; break;   // oak, big birch, willow (walnut dropped)
        }
        // Infested village: a tree here and there.
        if (villageInfest > 0f && R() < villageInfest * 0.15f) name = r < 0.5f ? "Tree_Birch_Infested" : "Tree_Dead_Infested";
        float s = scale * R(0.85f, 1.25f);
        float yaw = R(0f, 360f);
        var treeChunk = ChunkAt(x, z);
        RecBegin(treeChunk, DestructKind.Tree);
        Place(name, x, z, yaw, s, false, -0.1f);
        Prism(treeChunk.solid, new Vector3(x, Ground(x, z) - 0.2f, z), trunk * s, 5f, 4);
        var tp = Prop(name);
        float tr = Mathf.Max(0.5f, trunk * s);
        RecEnd(new Vector3(x, Ground(x, z) - 0.2f, z), tr, tp != null ? tp.size.y * s : 6f, tr, tr, 0f);
        return true;
    }

    static bool PropBush(float x, float z)
    {
        if (Prop("Bush_Round") == null) return false;
        if (Blocked(x, z)) return true;
        float r = R();
        string name = r < 0.55f ? "Bush_Round" : r < 0.70f ? "Bush_Berry" : r < 0.80f ? "Bush_Lilac" : r < 0.90f ? "Bush_Dry_Tall" : r < 0.96f ? "Bush_Hedge_Row" : "Reeds_Clump";
        Place(name, x, z, R(0f, 360f), R(0.85f, 1.4f));
        return true;
    }

    static bool PropHaystack(float x, float z)
    {
        if (Prop("Haystack") == null) return false;
        if (Blocked(x, z)) return true;
        bool infested = villageInfest > 0f && R() < villageInfest * 0.25f;
        Place(infested ? "Haystack_Infested" : "Haystack", x, z, R(0f, 360f), 0.8f, true, 0f, 0.7f);
        return true;
    }

    static bool PropPole(float x, float z, float yaw)
    {
        if (Prop("Pole_Wood_Power") == null) return false;
        float r = R();
        string name = r < 0.62f ? "Pole_Wood_Power" : r < 0.72f ? "Pole_Wood_Leaning" : "Pole_Concrete_Power";
        if (R() < 0.04f) name = "Pole_Wood_Infested";
        RecBegin(ChunkAt(x, z), DestructKind.Pole);
        Place(name, x, z, yaw);
        SolidPost(x, z, 0.3f, 4f);
        RecEnd(new Vector3(x, Ground(x, z), z), 0.5f, 7f, 0.4f, 0.4f, 0f);
        return true;
    }

    static bool PropWell(float x, float z)
    {
        if (Prop("Well_Roofed") == null) return false;
        string name = villageInfest > 0f && R() < 0.5f ? "Well_Infested" : R() < 0.55f ? "Well_Roofed" : "Well_Crane";
        Place(name, x, z, R(0f, 360f), 1f, true, 0f, 0.6f);
        return true;
    }

    // A house of the village, front to +Z (towards the street).
    static bool PropHouse(float x, float z, float yaw, bool big)
    {
        if (Prop("House_Khata_Thatch") == null) return false;
        float r = R();
        string name;
        if (villageInfest > 0f && R() < villageInfest)
            name = r < 0.5f ? "House_Khata_Infested" : r < 0.8f ? "House_Brick_Infested" : "House_Ruined_Infested";
        else
            name = r < 0.30f ? "House_Khata_Thatch" : r < 0.55f ? "House_Khata_Slate" : r < 0.72f ? "House_Brick_Soviet" : r < 0.93f ? "House_Wooden_Izba" : "House_Ruined";
        var p = Prop(name);
        if (p == null) return false;
        if (!FootprintFree(x, z, yaw, new Vector2(p.size.x, p.size.z) * 0.5f, 1.5f)) return true;
        Place(name, x, z, yaw, 1f, true, -0.05f, 0.96f);
        if (name.Contains("Infested")) InfestAround(x, z, yaw, p.size, 0.9f);
        return true;
    }

    // Fence line from a to b made of sections (one style per line), with a gate gap.
    static bool PropFence(float x0, float z0, float x1, float z1, bool gate = false)
    {
        if (Prop("Fence_Picket_Section") == null) return false;
        Vector2 a = new Vector2(x0, z0), b = new Vector2(x1, z1);
        float len = Vector2.Distance(a, b);
        if (len < 1.5f) return true;
        float r = R();
        string style = r < 0.28f ? "Fence_Picket_Section" : r < 0.40f ? "Fence_Picket_Blue" : r < 0.62f ? "Fence_Wooden_Slats" : r < 0.78f ? "Fence_Wire_Mesh"
            : r < 0.81f ? "Fence_Wicker_Pletin" : r < 0.9f ? "Fence_Corrugated_Metal" : r < 0.96f ? "Fence_Picket_Broken" : "Fence_Concrete_Slab";
        if (villageInfest > 0f && R() < villageInfest * 0.2f) style = "Fence_Picket_Infested";
        var sec = Prop(style);
        if (sec == null) return true;
        float secLen = Mathf.Max(1.5f, sec.size.x);
        int n = Mathf.Max(1, Mathf.RoundToInt(len / secLen));
        Vector2 dir = (b - a) / len;
        float yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;
        float scaleX = len / (n * secLen);
        float gateAt = gate && n >= 3 ? 0.5f : -1f;
        string gateName = Pick("Gate_Wooden_Double", "Gate_Wicket", "Gate_Metal_Soviet");
        bool gatePlaced = false;
        for (int i = 0; i < n; i++)
        {
            float t = (i + 0.5f) / n;
            Vector2 p = a + dir * (len * t);
            if (Blocked(p.x, p.y)) continue;
            if (gateAt >= 0f && Mathf.Abs(t - gateAt) < 0.5f / n)
            {
                if (!gatePlaced) { Place(gateName, p.x, p.y, yaw, 1f); gatePlaced = true; }   // gates stay open (no collider)
                continue;
            }
            Place(style, p.x, p.y, yaw, scaleX, true, 0f, 1f);
        }
        // Posts at the ends.
        Place("Fence_Post_Wood", a.x, a.y, 0f, 1f, true);
        Place("Fence_Post_Wood", b.x, b.y, 0f, 1f, true);
        return true;
    }

    // ---------- Villages ----------

    // The yard around a house: side fences, an outbuilding, a parked car, a garden.
    static void PropYard(Village v, Vector2 houseCenter, float houseYaw, Vector2 dir, Vector2 normal, int side, float s)
    {
        if (Prop("Shed_Small") == null) return;
        Vector2 along = dir * 6f;
        Vector2 fenceLine = v.center + dir * s + normal * (side * 7.2f);
        Vector2 back = normal * (side * 9f);
        for (int e = -1; e <= 1; e += 2)
            if (R() < 0.4f)
            {
                Vector2 start = fenceLine + along * e;
                PropFence(start.x, start.y, start.x + back.x, start.y + back.y);
            }
        // Back fence behind the house, sometimes.
        if (R() < 0.4f)
        {
            Vector2 b0 = fenceLine + back * 1.9f - along, b1 = fenceLine + back * 1.9f + along;
            PropFence(b0.x, b0.y, b1.x, b1.y);
        }
        float yaw = YawOf(dir);
        // Outbuilding behind the house.
        float r = R();
        if (r < 0.75f)
        {
            string name = r < 0.14f ? "Barn_Wood" : r < 0.30f ? "Shed_Small" : r < 0.40f ? "Outhouse" : r < 0.50f ? "Chicken_Coop" : r < 0.58f ? "Dog_Kennel"
                : r < 0.66f ? "Woodpile" : r < 0.70f ? "Cellar_Pogrib" : r < 0.73f ? "Beehives_Row" : "Garage_Brick";
            if (villageInfest > 0f && R() < villageInfest * 0.5f && name == "Barn_Wood") name = "Barn_Infested";
            Vector2 p = v.center + dir * (s + R(-5f, 5f)) + normal * (side * (name.StartsWith("Barn") ? R(26f, 31f) : R(19f, 24f)));
            var pd = Prop(name);
            if (pd != null && FootprintFree(p.x, p.y, yaw, new Vector2(pd.size.x, pd.size.z) * 0.5f, 0.5f))
                Place(name, p.x, p.y, yaw + (R() < 0.5f ? 0f : 90f) + R(-10f, 10f), 1f, pd.size.y > 0.8f, 0f, 0.9f);
        }
        // Garden in front of the house.
        if (R() < 0.6f)
        {
            Vector2 p = v.center + dir * (s + R(-4f, 4f)) + normal * (side * R(8.3f, 9.6f));
            Place(Pick("Flowers_Bed", "Flowers_Hollyhock", "Pumpkins", "Sunflowers", "Corn_Patch"), p.x, p.y, houseYaw + R(-15f, 15f));
        }
        // Parked car between the street and the fence.
        if (R() < 0.3f)
        {
            Vector2 p = v.center + dir * (s + R(-3f, 3f)) + normal * (side * 5.7f);
            string car = Pick("Car_ZAZ965_Rusty", "Car_VAZ2101_Rusty", "Car_VAZ2101_Red", "Car_Moskvich412_Rusty", "Car_Volga_GAZ21", "Van_UAZ452_Bukhanka", "Motorcycle_Ural_Sidecar");
            if (villageInfest > 0f && R() < villageInfest * 0.7f) car = Pick("Car_VAZ_Infested", "Car_Volga_Infested", "Van_UAZ_Infested");
            var cd = Prop(car);
            if (cd != null && !Blocked(p.x, p.y)) Place(car, p.x, p.y, yaw + (R() < 0.5f ? 0f : 180f) + R(-6f, 6f), 1f, true, 0f, 0.95f);
        }
    }

    // Things a village has besides its houses.
    static void PropVillage(Village v, int index)
    {
        if (Prop("Bus_Stop_Soviet") == null) return;
        Vector2 dir = v.dir, normal = new Vector2(dir.y, -dir.x);
        float half = v.length * 0.5f;
        float yaw = YawOf(dir);
        // Village name sign and a bus stop at the ends of the street.
        for (int e = -1; e <= 1; e += 2)
        {
            Vector2 p = v.center + dir * (e * (half + 6f)) + normal * 5.4f;
            if (!Blocked(p.x, p.y)) { Place("Sign_Village_Name", p.x, p.y, YawOf(normal) + 180f + R(-8f, 8f), 1f, true, 0f, 0.5f); }
        }
        if (index % 2 == 0)
        {
            Vector2 p = v.center + dir * (half + 14f) - normal * 5.6f;
            if (!Blocked(p.x, p.y))
            {
                Place(villageInfest > 0f && R() < 0.5f ? "BusStop_Infested" : "Bus_Stop_Soviet", p.x, p.y, YawOf(normal), 1f, true, 0f, 0.8f);
                Place("Bus_Sign_Pole", p.x + dir.x * 3.5f, p.y + dir.y * 3.5f, YawOf(normal));
                SolidPost(p.x + dir.x * 3.5f, p.y + dir.y * 3.5f, 0.15f, 3f);
            }
        }
        // Street lamps and benches.
        for (float t = -half + 6f; t < half; t += 38f + R(0f, 14f))
        {
            int sd = R() < 0.5f ? -1 : 1;
            Vector2 p = v.center + dir * t + normal * (sd * 5.2f);
            if (!Blocked(p.x, p.y)) { Place(R() < 0.6f ? "Streetlamp_Farm_Wood" : "Streetlamp_Soviet", p.x, p.y, YawOf(normal) * 1f + (sd > 0 ? 0f : 180f)); SolidPost(p.x, p.y, 0.2f, 5f); }
        }
        for (int k = 0; k < 2; k++)
        {
            Vector2 p = v.center + dir * R(-half, half) + normal * (R() < 0.5f ? -5.3f : 5.3f);
            if (!Blocked(p.x, p.y)) { string st = Pick("Bench_Wooden", "Trash_Bin_Metal", "Mailbox_Post", "Km_Post"); Place(st, p.x, p.y, YawOf(normal) + R(-20f, 20f), 1f, true, 0f, 0.8f); }
        }
        // Weeds along the edges.
        for (int k = 0; k < 10; k++)
        {
            Vector2 p = v.center + dir * R(-half - 8f, half + 8f) + normal * (R() < 0.5f ? -1f : 1f) * R(5.5f, 9f);
            if (!Blocked(p.x, p.y)) Place(Pick("Weeds_Burdock", "Grass_Tuft", "Flowers_Hollyhock", "Weeds_Burdock"), p.x, p.y, R(0f, 360f), R(0.8f, 1.5f));
        }
        // Some villages have a collective farm: barns, tractor, trailers, hay.
        if (index % 3 == 1)
        {
            int sd = index % 2 == 0 ? 1 : -1;
            Vector2 farm = v.center + normal * (sd * R(62f, 78f)) + dir * R(-20f, 20f);
            float fy = YawOf(dir) + (R() < 0.5f ? 0f : 90f);
            if (!Blocked(farm.x, farm.y))
            {
                Place(villageInfest > 0f ? "Barn_Infested" : "Barn_Wood", farm.x, farm.y, fy, 1.15f, true, 0f, 0.9f);
                Vector2 o = farm + new Vector2(12f, -8f);
                if (!Blocked(o.x, o.y)) Place("Barn_Wood", o.x, o.y, fy + 90f, 1.15f, true, 0f, 0.9f);
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = farm + new Vector2(R(-18f, 18f), R(-22f, -10f));
                    if (Blocked(p.x, p.y)) continue;
                    string item = Pick("Tractor_Old", "Trailer_Farm", "Trailer_Tank_Rusty", "Cart_Horse_Wooden", "Hay_Bales_Stack", "Haystack", "Barrels_Rusty", "Tires_Stack", "Concrete_Slabs_Stack", "Crates_Stack", "Pallets_Stack");
                    var pd = Prop(item);
                    if (pd != null) Place(item, p.x, p.y, R(0f, 360f), 1f, pd.size.y > 0.8f, 0f, 0.9f);
                }
            }
        }
        PropVarietyVillage(v, index, dir, normal, half);
        // Infested village: mounds, holes and patches around.
        if (villageInfest > 0f)
        {
            int clusters = 2 + rng.Next(0, 3);
            for (int k = 0; k < clusters; k++)
            {
                Vector2 p = v.center + dir * R(-half, half) + normal * R(-30f, 30f);
                if (Blocked(p.x, p.y) || layout.Occupied(p.x, p.y) && layout.RoadAt(p.x, p.y) > 0.02f) continue;
                InfestSite(p.x, p.y, R(0.7f, 1.2f));
            }
        }
    }

    // The dirt of the anthills spreading around an infested object.
    static void InfestAround(float x, float z, float yaw, Vector3 size, float spread)
    {
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        Vector3 off = q * new Vector3(R(-0.5f, 0.5f) * size.x, 0f, size.z * 0.5f + 1.6f);
        Place("Infest_Ground_Patch", x + off.x, z + off.z, R(0f, 360f), spread);
        if (R() < 0.7f) Place("Infest_Hole_Entrance", x + off.x * 0.9f, z + off.z * 0.9f, R(0f, 360f));
        if (R() < 0.6f)
        {
            Vector3 o2 = q * new Vector3(R(-0.5f, 0.5f) * size.x, 0f, -size.z * 0.5f - 1.4f);
            if (!Blocked(x + o2.x, z + o2.z)) Place("Infest_Mound_Small", x + o2.x, z + o2.z, R(0f, 360f), 1f, true, 0f, 0.7f);
        }
    }

    // A small ant nest site: patch, mound(s), holes, twigs.
    static void InfestSite(float x, float z, float scale)
    {
        if (Prop("Infest_Mound_Small") == null || Blocked(x, z)) return;
        Place("Infest_Ground_Patch", x, z, R(0f, 360f), 1.3f * scale);
        bool medium = R() < 0.35f;
        Place(medium ? "Infest_Mound_Medium" : "Infest_Mound_Small", x + R(-1f, 1f), z + R(-1f, 1f), R(0f, 360f), scale, true, 0f, 0.7f);
        int extra = rng.Next(1, 4);
        for (int i = 0; i < extra; i++)
        {
            float a = R(0f, Mathf.PI * 2f), d = R(3f, 6.5f) * scale;
            float px = x + Mathf.Cos(a) * d, pz = z + Mathf.Sin(a) * d;
            if (Blocked(px, pz)) continue;
            float r = R();
            if (r < 0.4f) Place("Infest_Hole_Entrance", px, pz, R(0f, 360f), scale);
            else if (r < 0.7f) Place("Infest_Twig_Pile", px, pz, R(0f, 360f), scale);
            else if (r < 0.85f) Place("Infest_Mound_Small", px, pz, R(0f, 360f), scale * 0.8f, true, 0f, 0.7f);
            else Place("Rock_Large_Infested", px, pz, R(0f, 360f), 0.9f, true, 0f, 0.7f);
        }
    }

    // ---------- The rest of the map ----------

    static void PropScatter(Layout lay)
    {
        if (Prop("Rock_Large") == null) return;
        float half = lay.mapSize * 0.5f;

        // Boulders and rocks, more of them where it is wild.
        for (int i = 0; i < N(1100); i++)
        {
            float x = R(-half + 40f, half - 40f), z = R(-half + 40f, half - 40f);
            if (lay.Occupied(x, z) || Blocked(x, z)) continue;
            float r = R();
            if (r < 0.3f) { Place("Rock_Small", x, z, R(0f, 360f), R(0.6f, 1.2f), true, -0.05f, 0.7f); if (R() < 0.6f) Place("Rock_Small", x + R(-2f, 2f), z + R(-2f, 2f), R(0f, 360f), R(0.5f, 1f), true, -0.05f, 0.7f); continue; }
            r = (r - 0.3f) / 0.7f;
            if (r < 0.2f) { Place("Rock_Large", x, z, R(0f, 360f), R(0.8f, 1.4f), true, -0.1f, 0.75f); Place("Rock_Small", x + 3f, z + 1f, R(0f, 360f)); }
            else if (r < 0.4f) Place("Boulder_Tall", x, z, R(0f, 360f), R(0.8f, 1.3f), true, -0.1f, 0.7f);
            else if (r < 0.55f) Place("Rocks_Cluster", x, z, R(0f, 360f), R(0.9f, 1.4f), true, -0.05f, 0.7f);
            else if (r < 0.7f) Place("Rock_Flat_Slab", x, z, R(0f, 360f), R(0.9f, 1.5f), false);
            else if (r < 0.88f) Place("Rock_Medium", x, z, R(0f, 360f), R(0.8f, 1.5f), true, -0.05f, 0.7f);
            else Place("Rock_Small", x, z, R(0f, 360f), R(0.8f, 1.6f), true, -0.05f, 0.7f);
        }

        // Wild plants, stumps, logs, dead trees.
        for (int i = 0; i < N(1400); i++)
        {
            float x = R(-half + 40f, half - 40f), z = R(-half + 40f, half - 40f);
            if (lay.Occupied(x, z) || Blocked(x, z)) continue;
            float r = R();
            string name = r < 0.35f ? "Weeds_Burdock" : r < 0.55f ? "Grass_Tuft" : r < 0.7f ? "Flowers_Hollyhock" : r < 0.8f ? "Stump" : r < 0.9f ? "Log_Pile_Fallen" : "Tree_Dead";
            float ws = R(0.8f, 1.5f);
            Place(name, x, z, R(0f, 360f), ws, name == "Log_Pile_Fallen", -0.05f, 0.8f);
            if (name == "Tree_Dead") SolidPost(x, z, 0.3f * ws, 5f);
        }

        // Rubbish dumped in the open: small heaps of scrap, tyres, barrels and crates.
        for (int i = 0; i < N(420); i++)
        {
            float x = R(-half + 40f, half - 40f), z = R(-half + 40f, half - 40f);
            if (lay.Occupied(x, z) || Blocked(x, z)) continue;
            float r = R();
            string name = r < 0.4f ? "Scrap_Heap" : r < 0.6f ? "Tires_Stack" : r < 0.8f ? "Barrels_Rusty" : "Crates_Stack";
            Place(name, x, z, R(0f, 360f), R(0.8f, 1.2f), true, 0f, 0.8f);
            if (R() < 0.4f) Place(name == "Scrap_Heap" ? "Tires_Stack" : "Scrap_Heap", x + R(-3f, 3f), z + R(-3f, 3f), R(0f, 360f), R(0.7f, 1f), true, 0f, 0.8f);
        }

        // Infested sites out in the wild: the ants dragged their dirt over everything.
        int sites = 0;
        for (int i = 0; i < N(260) && sites < N(40); i++)
        {
            float x = R(-half + 60f, half - 60f), z = R(-half + 60f, half - 60f);
            if (lay.Occupied(x, z) || Blocked(x, z) || new Vector2(x, z).magnitude < 320f) continue;
            sites++;
            InfestSite(x, z, R(0.8f, 1.5f));
            float r = R();
            string host = r < 0.18f ? "Car_VAZ_Infested" : r < 0.32f ? "Car_Volga_Infested" : r < 0.44f ? "Van_UAZ_Infested" : r < 0.56f ? "Tractor_Infested"
                : r < 0.70f ? "Haystack_Infested" : r < 0.82f ? "Rock_Large_Infested" : r < 0.9f ? "Barn_Infested" : "House_Ruined_Infested";
            float hx = x + R(6f, 11f), hz = z + R(-6f, 6f);
            var hd = Prop(host);
            if (hd != null && !Blocked(hx, hz)) Place(host, hx, hz, R(0f, 360f), 1f, true, 0f, 0.85f);
        }

        // Abandoned old cars and trailers on the roadsides, signs and posts.
        foreach (var road in lay.roads)
        {
            float next = R(60f, 160f);
            for (int i = 0; i + 1 < road.points.Count; i++)
            {
                Vector2 a = road.points[i], b = road.points[i + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f), nrm = new Vector2(dir.y, -dir.x);
                for (float t = next; t < len; t = next)
                {
                    next += R(120f, 320f);
                    int sd = R() < 0.5f ? -1 : 1;
                    Vector2 p = a + dir * t + nrm * (sd * (road.halfWidth + 2.2f));
                    if (Blocked(p.x, p.y)) continue;
                    float r = R();
                    string car = r < 0.1f ? "Car_ZAZ965_Rusty" : r < 0.2f ? "Car_VAZ2101_Rusty" : r < 0.28f ? "Car_Moskvich412_Rusty" : r < 0.36f ? "Car_Volga_GAZ21"
                        : r < 0.44f ? "Van_UAZ452_Bukhanka" : r < 0.54f ? "Car_Wreck_Rusty" : r < 0.62f ? "Car_Wreck_Burnt" : r < 0.68f ? "Van_UAZ452_Wreck"
                        : r < 0.78f ? "Trailer_Farm" : r < 0.84f ? "Cart_Horse_Wooden" : r < 0.9f ? "Tractor_Old" : "Trailer_Tank_Rusty";
                    float yaw = YawOf(dir) + (R() < 0.5f ? 0f : 180f) + R(-14f, 14f);
                    Place(car, p.x, p.y, yaw, 1f, true, 0f, 0.95f);
                    if (R() < 0.3f) Place(Pick("Tires_Stack", "Barrels_Rusty", "Crates_Stack"), p.x + nrm.x * sd * 3f, p.y + nrm.y * sd * 3f, R(0f, 360f), 1f, true, 0f, 0.85f);
                }
                next -= len;
            }
            if (!road.main) continue;
            // Kilometre posts, signs and the odd culvert / guardrail along the main roads.
            float km = 80f;
            for (int i = 0; i + 1 < road.points.Count; i++)
            {
                Vector2 a = road.points[i], b = road.points[i + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a) / Mathf.Max(len, 0.01f), nrm = new Vector2(dir.y, -dir.x);
                for (float t = km; t < len; t = km)
                {
                    km += 160f;
                    Vector2 p = a + dir * t - nrm * (road.halfWidth + 1.4f);
                    if (!Blocked(p.x, p.y))
                    {
                        float r = R();
                        if (r < 0.35f) { Place("Km_Post", p.x, p.y, YawOf(nrm)); SolidPost(p.x, p.y, 0.2f, 1.6f); }
                        else if (r < 0.55f) { Place(Pick("Sign_Warning_Triangle", "Sign_Round_Blue", "Sign_Stop", "Sign_Direction_Post"), p.x, p.y, YawOf(-nrm) + R(-10f, 10f)); SolidPost(p.x, p.y, 0.15f, 2.5f); }
                        else if (r < 0.7f) Place("Guardrail_Section", p.x - dir.x * 2f, p.y - dir.y * 2f, Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg, 1f, true);
                        else if (r < 0.78f) Place("Guardrail_Broken", p.x, p.y, Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg, 1f, true);
                        else if (r < 0.86f) Place("Culvert_Pipe", p.x, p.y, YawOf(nrm), 1f, true, 0f, 0.8f);
                        else Place("Weeds_Burdock", p.x, p.y, R(0f, 360f), 1.3f);
                    }
                }
                km -= len;
            }
        }

        PropVarietyScatter(lay);
        PropTracks(lay);

        // Fields: hay bales, scarecrows, sunflower and corn patches along the edges.
        foreach (var f in lay.fields)
        {
            Quaternion q = Quaternion.Euler(0f, f.yaw, 0f);
            int bales = f.kind == 1 ? 6 : 2;
            for (int k = 0; k < bales; k++)
            {
                Vector3 w = q * new Vector3(R(-f.half.x, f.half.x) * 0.85f, 0f, R(-f.half.y, f.half.y) * 0.85f);
                if (Blocked(f.center.x + w.x, f.center.y + w.z)) continue;
                Place(R() < 0.7f ? "Hay_Bale_Round" : "Hay_Bales_Stack", f.center.x + w.x, f.center.y + w.z, R(0f, 360f), 1f, true, 0f, 0.85f);
            }
            if (R() < 0.45f)
            {
                Vector3 w = q * new Vector3(R(-f.half.x, f.half.x) * 0.6f, 0f, R(-f.half.y, f.half.y) * 0.6f);
                if (!Blocked(f.center.x + w.x, f.center.y + w.z)) { Place("Scarecrow", f.center.x + w.x, f.center.y + w.z, R(0f, 360f)); SolidPost(f.center.x + w.x, f.center.y + w.z, 0.3f, 2.4f); }
            }
            string crop = f.kind == 2 ? "Sunflowers" : f.kind == 1 ? "Wheat_Patch" : "Corn_Patch";
            for (int k = 0; k < 3; k++)
            {
                float side = R() < 0.5f ? -1f : 1f;
                Vector3 w = q * new Vector3(R(-f.half.x, f.half.x), 0f, side * (f.half.y - R(0.5f, 2.5f)));
                if (!Blocked(f.center.x + w.x, f.center.y + w.z)) Place(crop, f.center.x + w.x, f.center.y + w.z, R(0f, 360f), R(1.2f, 2f));
            }
        }
    }
}
