using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Builds one TruckChassis variant per Blender truck under the player's CarRoot: the model with
// the tow gear, body boxes (hand-fitted for the GAZ-AA, generated from the spec numbers for
// the others), the wheel layout for the four wheel colliders (+ extra wheels of 6-wheel
// trucks) and the weapon platforms.
public static class TruckChassisBuilder
{
    const string TruckFolder = "Assets/Models/Trucks/";
    const string TowFolder = "Assets/Models/Props/Tow/";
    // Suspension top sits this far above the wheel centre (keeps the old ride height offset).
    const float WheelColliderLift = 0.15f;

    public static TruckChassis Build(GameObject car)
    {
        foreach (var name in new[] { "TruckBody", "FL_WheelPivot", "FR_WheelPivot", "RL_WheelPivot", "RR_WheelPivot", "Model", "Colliders", "TowGear" })
        {
            var old = car.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        for (int i = car.transform.childCount - 1; i >= 0; i--)
        {
            var child = car.transform.GetChild(i);
            if (child.name.StartsWith("Model_") || child.name.StartsWith("Colliders_")) Object.DestroyImmediate(child.gameObject);
        }
        var rootBox = car.GetComponent<BoxCollider>();
        if (rootBox != null) Object.DestroyImmediate(rootBox);

        var chassis = car.GetComponent<TruckChassis>();
        if (chassis == null) chassis = car.AddComponent<TruckChassis>();
        chassis.variants = new TruckChassis.Variant[TruckSpecs.All.Length];
        for (int i = 0; i < chassis.variants.Length; i++)
            chassis.variants[i] = BuildVariant(car, TruckSpecs.All[i], i == 0);

        var controller = car.GetComponent<CarController>();
        controller.meshAxisCorrectionEuler = Vector3.zero;
        var entity = car.GetComponent<TruckEntity>();
        if (entity == null) entity = car.AddComponent<TruckEntity>();
        chassis.ApplyBody(chassis.variants[0]);
        return chassis;
    }

    static TruckChassis.Variant BuildVariant(GameObject car, TruckSpec spec, bool starting)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TruckFolder + spec.file + ".fbx");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, car.transform);
        model.name = "Model_" + spec.id;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        var gear = AssetDatabase.LoadAssetAtPath<GameObject>(TowFolder + "TowGear_" + spec.id + ".fbx");
        if (gear != null)
        {
            var g = (GameObject)PrefabUtility.InstantiatePrefab(gear, model.transform);
            g.name = "TowGear";
            g.transform.localPosition = Vector3.zero;
            g.transform.localRotation = Quaternion.identity;
        }

        var v = new TruckChassis.Variant { id = spec.id, model = model, cabRoofHeight = spec.cabRoof };
        MapWheels(model.transform, spec.id, v);
        v.mountSets = BuildMountSets(model.transform, spec.id);

        var colliders = new GameObject("Colliders_" + spec.id).transform;
        colliders.SetParent(car.transform, false);
        v.collidersRoot = colliders;
        if (starting) StartingColliders(colliders);
        else GeneratedColliders(colliders, spec);

        if (starting)
        {
            v.hullCenter = new Vector3(0f, 1.25f, -0.35f);
            v.hullSize = new Vector3(2f, 1.4f, 5.2f);
        }
        else
        {
            float k = spec.height / TruckSpecs.All[0].height;
            v.hullCenter = new Vector3(0f, 1.25f * k, (spec.zFront + spec.zRear) * 0.5f);
            v.hullSize = new Vector3(spec.halfWidth * 2f + 0.06f, 1.4f * k, spec.Length);
        }
        return v;
    }

    // Wheels are separate objects (<Truck>_Wheel_<n><L|R>); map them by position (front is +Z).
    // Four wheels: one per collider. Six: the rear bogie shares the rear colliders (placed
    // between its two axles) and both rear wheels follow them as extras.
    static void MapWheels(Transform model, string id, TruckChassis.Variant v)
    {
        var left = new List<Transform>();
        var right = new List<Transform>();
        foreach (Transform t in model)
        {
            if (!t.name.StartsWith(id + "_Wheel_")) continue;
            (t.localPosition.x < 0f ? left : right).Add(t);
        }
        left.Sort((a, b) => b.localPosition.z.CompareTo(a.localPosition.z));
        right.Sort((a, b) => b.localPosition.z.CompareTo(a.localPosition.z));

        var extras = new List<CarController.ExtraWheel>();
        for (int side = 0; side < 2; side++)
        {
            var list = side == 0 ? left : right;
            var front = list[0];
            v.wheelMeshes[side] = front;
            v.colliderPositions[side] = front.localPosition + Vector3.up * WheelColliderLift;
            v.colliderRadius[side] = front.GetComponent<MeshFilter>().sharedMesh.bounds.extents.y;

            var rears = list.GetRange(1, list.Count - 1);
            Vector3 mean = Vector3.zero;
            foreach (var r in rears) mean += r.localPosition / rears.Count;
            v.colliderPositions[2 + side] = mean + Vector3.up * WheelColliderLift;
            v.colliderRadius[2 + side] = rears[0].GetComponent<MeshFilter>().sharedMesh.bounds.extents.y;
            if (rears.Count == 1)
            {
                v.wheelMeshes[2 + side] = rears[0];
                continue;
            }
            foreach (var r in rears)
                extras.Add(new CarController.ExtraWheel { mesh = r, source = 2 + side, offset = r.localPosition - mean });
        }
        v.extras = extras.ToArray();
    }

    // Single platform and racks with 2..4 mounts (sponsons are not used). Only the active one is
    // visible; the garage switches them.
    static TruckWeapons.MountSet[] BuildMountSets(Transform model, string id)
    {
        var defs = new[]
        {
            // Edit-mode fallback only: in play TruckPlatforms replaces these with generated layouts (prices TruckPlatforms.SetPrices).
            ("Platform_Single", "Одиночная платформа", 0, new[] { "WeaponMount" }),
            ("Rack_2", "Рама на 2 орудия", 400, new[] { "Rack_2_Mount_1", "Rack_2_Mount_2" }),
            ("Rack_3", "Рама на 3 орудия", 1500, new[] { "Rack_3_Mount_1", "Rack_3_Mount_2", "Rack_3_Mount_3" }),
            ("Rack_4", "Рама на 4 орудия", 4000, new[] { "Rack_4_Mount_1", "Rack_4_Mount_2", "Rack_4_Mount_3", "Rack_4_Mount_4" }),
        };
        var sets = new TruckWeapons.MountSet[defs.Length];
        for (int i = 0; i < defs.Length; i++)
        {
            var (node, name, price, mounts) = defs[i];
            var root = model.Find(id + "_" + node);
            var set = new TruckWeapons.MountSet { name = name, price = price, root = root, mounts = new Transform[mounts.Length] };
            for (int m = 0; m < mounts.Length; m++)
                set.mounts[m] = root.Find(id + "_" + mounts[m]);
            root.gameObject.SetActive(i == 0);
            sets[i] = set;
        }
        // Sponsons of the big trucks stay off.
        foreach (Transform t in model)
            if (t.name.Contains("_Sponson")) t.gameObject.SetActive(false);
        return sets;
    }

    // Cab, hood, open bed (floor, side rails, front board, tailgate) and frame of the GAZ-AA.
    static void StartingColliders(Transform colliders)
    {
        Box(colliders, "Cab", new Vector3(0f, 1.25f, 0.15f), new Vector3(1.8f, 1.4f, 1.2f));
        Box(colliders, "Hood", new Vector3(0f, 0.95f, 1.5f), new Vector3(1.8f, 0.8f, 1.5f));
        Box(colliders, "BedFloor", new Vector3(0f, 0.8f, -1.68f), new Vector3(2f, 0.26f, 2.54f));
        Box(colliders, "BedSideL", new Vector3(-0.96f, 1.1f, -1.68f), new Vector3(0.08f, 0.36f, 2.54f));
        Box(colliders, "BedSideR", new Vector3(0.96f, 1.1f, -1.68f), new Vector3(0.08f, 0.36f, 2.54f));
        Box(colliders, "BedFront", new Vector3(0f, 1.2f, -0.5f), new Vector3(2f, 0.56f, 0.2f));
        Box(colliders, "BedTail", new Vector3(0f, 1.1f, -2.87f), new Vector3(2f, 0.36f, 0.16f));
        Box(colliders, "Frame", new Vector3(0f, 0.62f, -0.35f), new Vector3(1.2f, 0.3f, 5.2f));
    }

    // The same layout scaled to the truck: cab and hood between the cab walls and the bumper,
    // the bed behind the cab at the height of the weapon platform.
    static void GeneratedColliders(Transform colliders, TruckSpec s)
    {
        float width = s.halfWidth * 2f - 0.2f;
        float cabLen = s.windshield - s.cabRear;
        Box(colliders, "Cab", new Vector3(0f, (0.65f + s.cabRoof) * 0.5f, (s.cabRear + s.windshield) * 0.5f), new Vector3(width, s.cabRoof - 0.65f, cabLen));
        float hoodTop = s.cabRoof * 0.65f;
        float hoodFront = s.zFront - 0.15f;
        Box(colliders, "Hood", new Vector3(0f, (0.55f + hoodTop) * 0.5f, (s.windshield + hoodFront) * 0.5f), new Vector3(width, hoodTop - 0.55f, hoodFront - s.windshield));

        float floorTop = s.platformHeight - 0.11f;
        float bedBack = s.zRear + 0.1f;
        float bedLen = s.cabRear - 0.1f - bedBack;
        float bedMid = (bedBack + s.cabRear - 0.1f) * 0.5f;
        Box(colliders, "BedFloor", new Vector3(0f, floorTop - 0.13f, bedMid), new Vector3(width, 0.26f, bedLen));
        Box(colliders, "BedSideL", new Vector3(-(s.halfWidth - 0.1f), floorTop + 0.2f, bedMid), new Vector3(0.08f, 0.4f, bedLen));
        Box(colliders, "BedSideR", new Vector3(s.halfWidth - 0.1f, floorTop + 0.2f, bedMid), new Vector3(0.08f, 0.4f, bedLen));
        Box(colliders, "BedFront", new Vector3(0f, floorTop + 0.27f, s.cabRear - 0.1f), new Vector3(width, 0.56f, 0.2f));
        Box(colliders, "BedTail", new Vector3(0f, floorTop + 0.17f, bedBack), new Vector3(width, 0.36f, 0.16f));
        Box(colliders, "Frame", new Vector3(0f, 0.62f, (s.zFront + s.zRear) * 0.5f), new Vector3(1.2f, 0.3f, s.Length));
    }

    static void Box(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name, typeof(BoxCollider));
        go.transform.SetParent(parent, false);
        var box = go.GetComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }
}
