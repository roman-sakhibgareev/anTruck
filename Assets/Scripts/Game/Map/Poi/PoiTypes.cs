using System.Collections.Generic;
using UnityEngine;

// Points of interest of the map (Docs/Design/MAP_POI.md): a small town or a walled complex (sanatorium, factory,
// research institute) that replaces a village. The scene builder picks the sites and bakes the fences, paving and
// props; PoiSystem builds the buildings at runtime from the same deterministic plan (PoiPlanner).

// Append-only: saved in AnthillSettings and used by the ants / future missions.
public enum PoiKind { Village = 0, Town = 1, Sanatorium = 2, Factory = 3, Institute = 4, City = 5 }

[System.Serializable]
public struct PoiSite
{
    public PoiKind kind;
    public Vector2 center;      // world x, z
    public Vector2 dir;         // local +Z (the front gate / main street faces the road to the base)
    public int seed;
    public long skip;           // bit i = building i is not built (a road of the map runs through it)
    public string name;         // shown on maps / missions later (Russian)
    public float radius;        // built-up area, m
    public int tier;            // size tier of a Town (0 = the original size, 1..2 = bigger, never smaller); 0 for the rest
    public int houses;          // Village only: house count (the planner lays them along the street)
    public float length;        // Village only: street length, m
    public int variant;         // Village only: 0 one street, 1 crossroads
    public bool church;         // Village only: the first house on the right is a church (baked by the scene builder)
}

// What a building is for (labels, future missions: "the upgrade is hidden in the boiler house").
public enum PoiRole
{
    Block = 0, MainBlock, Dormitory, Canteen, Club, Boiler, Chimney, WaterTower, Checkpoint, Garages,
    Admin, Workshop, Warehouse, Lab, Dome, Bunker, Watchtower, Khrushchevka, School, Shop, Council, CultureHouse, Fountain,
    House,  // a village house (single storey, gable roof)
    Church  // village church: nave + bell tower at the +x end
}

public enum PoiStyle { Plaster = 0, Brick, Panel, Silicate, Concrete, Industrial, Military, Clinical }
public enum PoiRoof { Flat = 0, Gable, Sawtooth }

// One building of a plan, in the site's local frame (x right, z forward). The building's own front is its local +Z.
[System.Serializable]   // stored by PoiShowcaseModel in the showcase scene
public struct PoiBuildingSpec
{
    public PoiRole role;
    public PoiStyle style;
    public PoiRoof roof;
    public Vector2 pos;
    public float yaw;           // degrees, relative to the site frame
    public float width, depth;  // footprint x, z
    public int floors;
    public float floorH;
    public bool portico;        // columns + pediment at the front entrance
    public string name;
    public byte tint;           // 0 = style default colours; >0 = village palette entry (PoiMaterials.Palette)

    public float Height => role == PoiRole.Chimney || role == PoiRole.WaterTower ? floorH : floors * floorH;
}

// A prop the scene builder places (FBX name from Assets/Models/Props, or a special token like "@tree").
public struct PoiProp
{
    public string name;
    public Vector2 pos;
    public float yaw;
    public float scale;
}

// A straight fence run with optional gate gaps (t0..t1 along the run, metres).
public struct PoiFence
{
    public Vector2 a, b;
    public string style;
    public List<Vector2> gaps;
}

public class PoiPlan
{
    public PoiSite site;
    public Vector2 half;                                    // local extents of the whole site
    public readonly List<PoiBuildingSpec> buildings = new List<PoiBuildingSpec>();
    public readonly List<PoiProp> props = new List<PoiProp>();
    public readonly List<PoiFence> fences = new List<PoiFence>();
    public readonly List<(Vector2 a, Vector2 b, float halfWidth)> roads = new List<(Vector2, Vector2, float)>();   // paved, local
    public readonly List<Vector2> entrances = new List<Vector2>();     // local points just outside the gates where map roads end
    public readonly List<(Vector2 center, Vector2 half)> plazas = new List<(Vector2, Vector2)>();  // paved squares, local

    float yawDeg;
    Quaternion rot;

    public void SetFrame()
    {
        yawDeg = Mathf.Atan2(site.dir.x, site.dir.y) * Mathf.Rad2Deg;
        rot = Quaternion.Euler(0f, yawDeg, 0f);
    }

    public float Yaw => yawDeg;
    public Vector2 World(Vector2 local)
    {
        Vector3 o = rot * new Vector3(local.x, 0f, local.y);
        return site.center + new Vector2(o.x, o.z);
    }
    public Vector2 Local(Vector2 world)
    {
        Vector3 o = Quaternion.Inverse(rot) * new Vector3(world.x - site.center.x, 0f, world.y - site.center.y);
        return new Vector2(o.x, o.z);
    }
    public float WorldYaw(float localYaw) => yawDeg + localYaw;

    // Is a world point within the site's rectangle (plus margin)?
    public bool Contains(Vector2 world, float margin)
    {
        Vector2 l = Local(world);
        return Mathf.Abs(l.x) <= half.x + margin && Mathf.Abs(l.y) <= half.y + margin;
    }

    // World corners of a building's footprint (grown by 'grow').
    public Vector2[] Corners(PoiBuildingSpec b, float grow)
    {
        var q = Quaternion.Euler(0f, b.yaw, 0f);
        var res = new Vector2[4];
        int i = 0;
        for (int sx = -1; sx <= 1; sx += 2)
        for (int sz = -1; sz <= 1; sz += 2)
        {
            Vector3 o = q * new Vector3(sx * (b.width * 0.5f + grow), 0f, sz * (b.depth * 0.5f + grow));
            res[i++] = World(b.pos + new Vector2(o.x, o.z));
        }
        // order: (-,-) (-,+) (+,-) (+,+) -> make it a loop
        return new[] { res[0], res[1], res[3], res[2] };
    }

    // Is a local point inside any building's footprint (grown by 'margin')?
    public bool InBuilding(Vector2 local, float margin)
    {
        foreach (var b in buildings)
        {
            var q = Quaternion.Euler(0f, -b.yaw, 0f);
            Vector3 o = q * new Vector3(local.x - b.pos.x, 0f, local.y - b.pos.y);
            float hw = b.width * 0.5f + margin, hd = b.depth * 0.5f + margin;
            if (b.role == PoiRole.Chimney || b.role == PoiRole.WaterTower || b.role == PoiRole.Fountain || b.role == PoiRole.Dome) { hw = Mathf.Max(hw, hd); hd = hw; }
            if (Mathf.Abs(o.x) <= hw && Mathf.Abs(o.z) <= hd) return true;
        }
        return false;
    }
}
