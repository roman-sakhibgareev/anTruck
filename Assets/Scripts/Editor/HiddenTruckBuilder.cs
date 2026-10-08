using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Places the hidden trucks on the map (called by PrototypeSceneBuilder after the countryside):
// one truck per model except the starting one, under a cover that fits the surroundings. The
// models are ordered small → big and the distance from the base grows with the rank, so the
// biggest truck (KrAZ-255) hides the farthest. Run again = rebuilt from scratch.
public static class HiddenTruckBuilder
{
    const string CoverFolder = "Assets/Models/Props/Covers/";
    const string TruckFolder = "Assets/Models/Trucks/";
    const string TowFolder = "Assets/Models/Props/Tow/";
    const float NearestDistance = 450f;
    const float FarthestDistance = 2700f;   // the map is ±3200 m now (it was ±1600 m: 1330)
    const float MapLimit = 3080f;
    const float MinSiteSpacing = 320f;
    const int Seed = 51423;

    public static Transform Build(Terrain terrain, CountrysideBuilder.Layout layout)
    {
        var root = new GameObject("HiddenTrucks").transform;
        var rng = new System.Random(Seed);
        float R() => (float)rng.NextDouble();
        var placed = new List<Vector2>();
        Physics.SyncTransforms();

        int count = TruckSpecs.All.Length - 1;
        float baseAngle = R() * 360f;
        for (int i = 0; i < count; i++)
        {
            var spec = TruckSpecs.All[i + 1];
            float wantDist = Mathf.Lerp(NearestDistance, FarthestDistance, count > 1 ? i / (float)(count - 1) : 1f);
            float wantAngle = baseAngle + i * 137.5f;

            Vector3 pos = default;
            float yaw = 0f;
            bool found = false;
            for (int attempt = 0; attempt < 400 && !found; attempt++)
            {
                float spread = Mathf.Min(1f, attempt / 150f);
                float ang = (wantAngle + (R() - 0.5f) * 70f * (0.2f + spread * 2f)) * Mathf.Deg2Rad;
                float dist = wantDist + (R() - 0.5f) * (60f + attempt * 1.2f);
                var p = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                if (Mathf.Abs(p.x) > MapLimit || Mathf.Abs(p.y) > MapLimit) continue;
                if (layout.Occupied(p.x, p.y)) continue;
                bool apart = true;
                foreach (var q in placed) if ((q - p).magnitude < MinSiteSpacing) apart = false;
                if (!apart) continue;
                float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + terrain.transform.position.y;
                var wp = new Vector3(p.x, y, p.y);
                if (terrain.terrainData.GetSteepness((p.x + terrain.terrainData.size.x * 0.5f) / terrain.terrainData.size.x,
                        (p.y + terrain.terrainData.size.z * 0.5f) / terrain.terrainData.size.z) > 7f) continue;
                if (!MapLayers.IsFreeGround(terrain, wp, 8f)) continue;
                pos = wp;
                yaw = R() * 360f;
                placed.Add(p);
                found = true;
            }
            if (!found)
            {
                Debug.LogWarning($"HiddenTruckBuilder: no place for {spec.id}");
                continue;
            }
            BuildSite(root, terrain, spec, pos, yaw, PickCover(layout, new Vector2(pos.x, pos.z), spec, rng, i == count - 1));
            Debug.Log($"Hidden truck {spec.id} at ({pos.x:0}, {pos.z:0}), {new Vector2(pos.x, pos.z).magnitude:0} m from the base");
        }
        return root;
    }

    // The cover follows the surroundings: hay near fields, junk and sheds near villages, brush,
    // camouflage net and tents in the wild. The biggest truck gets the military tent.
    static string PickCover(CountrysideBuilder.Layout layout, Vector2 p, TruckSpec spec, System.Random rng, bool biggest)
    {
        string type;
        float field = float.MaxValue, village = float.MaxValue;
        foreach (var f in layout.fields) field = Mathf.Min(field, (f.center - p).magnitude - Mathf.Max(f.half.x, f.half.y));
        foreach (var v in layout.villages) village = Mathf.Min(village, (v.center - p).magnitude - v.length * 0.5f);
        if (biggest) type = "Tent";
        else if (field < 60f) type = "Hay";
        else if (village < 160f) type = rng.NextDouble() < 0.5 ? "Junk" : "Shed";
        else
        {
            string[] wild = { "Brush", "CamoNet", "Tent", "Brush" };
            type = wild[rng.Next(wild.Length)];
        }
        return $"Cover_{type}_{spec.coverSize}";
    }

    static void BuildSite(Transform root, Terrain terrain, TruckSpec spec, Vector3 pos, float yaw, string coverName)
    {
        var site = new GameObject("Site_" + spec.id).AddComponent<HiddenTruckSite>();
        site.transform.SetParent(root, false);
        Vector3 normal = terrain.terrainData.GetInterpolatedNormal(
            (pos.x + terrain.terrainData.size.x * 0.5f) / terrain.terrainData.size.x,
            (pos.z + terrain.terrainData.size.z * 0.5f) / terrain.terrainData.size.z);
        site.transform.SetPositionAndRotation(pos, Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f));
        site.truckId = spec.id;
        site.coverName = coverName;

        var truckPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TruckFolder + spec.file + ".fbx");
        var truck = (GameObject)PrefabUtility.InstantiatePrefab(truckPrefab, site.transform);
        truck.name = "Truck";
        truck.transform.localPosition = Vector3.zero;
        truck.transform.localRotation = Quaternion.identity;
        // Only the plain platform: no racks / sponsons on a rusty find.
        for (int i = truck.transform.childCount - 1; i >= 0; i--)
        {
            var child = truck.transform.GetChild(i);
            if (child.name.Contains("_Rack_") || child.name.Contains("_Sponson")) child.gameObject.SetActive(false);
        }
        var gear = AssetDatabase.LoadAssetAtPath<GameObject>(TowFolder + "TowGear_" + spec.id + ".fbx");
        if (gear != null)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(gear, truck.transform);
            g.transform.localPosition = Vector3.zero;
            g.transform.localRotation = Quaternion.identity;
        }
        site.truck = truck.transform;

        var coverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoverFolder + coverName + ".fbx");
        if (coverPrefab != null)
        {
            var cover = (GameObject)PrefabUtility.InstantiatePrefab(coverPrefab, site.transform);
            cover.name = "Cover";
            cover.transform.localPosition = Vector3.zero;
            cover.transform.localRotation = Quaternion.identity;
            site.cover = cover.transform;
        }
        else Debug.LogWarning("Cover missing: " + coverName);

        site.coverBox = Block(site.transform, "CoverBlock", spec, 0.5f);
        site.truckBox = Block(site.transform, "TruckBlock", spec, 0f);
        site.truckBox.enabled = false;
    }

    static BoxCollider Block(Transform parent, string name, TruckSpec spec, float grow)
    {
        var go = new GameObject(name, typeof(BoxCollider));
        go.transform.SetParent(parent, false);
        var box = go.GetComponent<BoxCollider>();
        box.center = spec.BoxCenter;
        box.size = spec.BoxSize + new Vector3(grow, grow, grow);
        return box;
    }

    // The TowBar prefabs by TruckSpecs index, for HiddenTruckSystem.
    public static GameObject[] LoadTowBars()
    {
        var bars = new GameObject[TruckSpecs.All.Length];
        for (int i = 0; i < bars.Length; i++)
            bars[i] = AssetDatabase.LoadAssetAtPath<GameObject>($"{TowFolder}TowBar_{TruckSpecs.All[i].id}.fbx");
        return bars;
    }
}
