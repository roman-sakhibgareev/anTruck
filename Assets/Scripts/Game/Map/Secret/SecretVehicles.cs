using System.Collections.Generic;
using UnityEngine;

// The two drivable secret finds, the Killdozer (research facility) and the BMP-2 (military base): Docs/Design/SECRET_VEHICLES.md.
// Their specs are TruckSpecs.Secret. The chassis variants are built into the player's TruckChassis at runtime (the scene has
// no variant for them): model from the SecretKit, body colliders, four wheel colliders under the tracks. The tracks themselves are
// the procedural ones of TireVisuals (forced by TruckSpec.tracked), so the model's own flat track meshes are hidden.
public static class SecretVehicles
{
    // Adds a variant for every secret spec whose model the kit has.
    public static void AppendVariants(TruckChassis chassis)
    {
        var list = new List<TruckChassis.Variant>(chassis.variants);
        foreach (var spec in TruckSpecs.Secret)
        {
            bool have = false;
            foreach (var v in list) if (v.id == spec.id) have = true;
            if (have) continue;
            var prefab = SecretKit.Get(spec.file);
            if (prefab == null) continue;
            list.Add(Build(chassis, spec, prefab));
        }
        chassis.variants = list.ToArray();
    }

    static TruckChassis.Variant Build(TruckChassis chassis, TruckSpec spec, GameObject prefab)
    {
        var car = chassis.transform;
        var model = Object.Instantiate(prefab, car, false);
        model.name = "Model_" + spec.id;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        model.layer = car.gameObject.layer;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = car.gameObject.layer;
            // The procedural tracks (TireVisuals) replace the flat track meshes of the model.
            if (t.name.Contains("_Track_")) foreach (var rend in t.GetComponentsInChildren<Renderer>(true)) rend.enabled = false;
        }
        model.SetActive(false);

        var colliders = new GameObject("Colliders_" + spec.id).transform;
        colliders.SetParent(car, false);
        colliders.gameObject.SetActive(false);

        var v = new TruckChassis.Variant { id = spec.id, model = model, collidersRoot = colliders, cabRoofHeight = spec.cabRoof };
        v.wheelMeshes = new Transform[4];
        v.extras = new CarController.ExtraWheel[0];
        v.mountSets = new TruckWeapons.MountSet[0];

        // x = centre of each belt, z = sprocket / idler axle, r = belt half height.
        float x, z, r;
        switch (spec.id)
        {
            case "Killdozer":
                x = 2.13f; z = 2.8f; r = 0.8f;
                Box(colliders, "Hull", new Vector3(0f, 1.63f, -0.05f), new Vector3(3.06f, 1.85f, 6.7f));
                Box(colliders, "Cab", new Vector3(0f, 3.3f, -0.2f), new Vector3(3.62f, 2.2f, 5.57f));
                Box(colliders, "TrackL", new Vector3(-x, 0.82f, 0.03f), new Vector3(1.16f, 1.63f, 7.14f));
                Box(colliders, "TrackR", new Vector3(x, 0.82f, 0.03f), new Vector3(1.16f, 1.63f, 7.14f));
                Box(colliders, "Blade", new Vector3(0f, 1.4f, 4.2f), new Vector3(5.7f, 1.95f, 1.9f));
                v.hullCenter = new Vector3(0f, 2.4f, 0.4f);
                v.hullSize = new Vector3(5.4f, 4.0f, 8.5f);
                break;
            default:    // BMP2
                x = 1.28f; z = 2.5f; r = 0.5f;
                Box(colliders, "Hull", new Vector3(0f, 1.15f, 0f), new Vector3(3.2f, 1.6f, 7.0f));
                Box(colliders, "Turret", new Vector3(0f, 2.6f, 0.2f), new Vector3(2.3f, 1.33f, 2.3f));
                Box(colliders, "TrackL", new Vector3(-1.36f, 0.55f, 0f), new Vector3(0.9f, 1.1f, 6.3f));   // belt + side skirt
                Box(colliders, "TrackR", new Vector3(1.36f, 0.55f, 0f), new Vector3(0.9f, 1.1f, 6.3f));
                v.hullCenter = new Vector3(0f, 1.7f, 0f);
                v.hullSize = new Vector3(3.2f, 3.0f, 7.0f);
                break;
        }
        // FL, FR, RL, RR (front is +Z); the same lift above the axle as the truck chassis builder.
        const float lift = 0.15f;
        v.colliderPositions = new[]
        {
            new Vector3(-x, r + lift, z), new Vector3(x, r + lift, z),
            new Vector3(-x, r + lift, -z), new Vector3(x, r + lift, -z),
        };
        v.colliderRadius = new[] { r, r, r, r };
        return v;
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

// A secret vehicle parked at its site: E climbs in. The chassis is unlocked for good (BaseState.unlockedTrucks, so it is in the
// garage from then on), the truck switches to it on the spot with a full tank, and the parked model goes away.
// Deliberately free of the garage rule (chassis swaps are normally base-only).
public class SecretVehicle : MonoBehaviour
{
    public string vehicleId;
    public GameObject model;
    public const float BoardRange = 11f;

    static readonly List<SecretVehicle> all = new List<SecretVehicle>();
    static int hintFrame = -10;
    static string hint;

    // HUD prompt while a parked vehicle is in reach (null = none).
    public static string Hint => Time.frameCount - hintFrame <= 1 ? hint : null;

    float poll;

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    bool Unlocked()
    {
        var g = GameManager.Instance;
        return g != null && g.baseController != null && g.baseController.IsTruckUnlocked(vehicleId);
    }

    void Update()
    {
        var g = GameManager.Instance;
        if (g == null || !g.IsStarted) return;
        poll -= Time.deltaTime;
        if (poll <= 0f)
        {
            poll = 0.5f;
            bool show = !Unlocked();
            if (model != null && model.activeSelf != show) model.SetActive(show);   // a new game / loaded save brings it back or removes it
        }
        if (model == null || !model.activeSelf || g.IsPaused) return;
        var truck = g.LocalTruck;
        if (truck == null || !truck.IsAlive) return;
        if (Flat(truck.transform.position - transform.position).magnitude > BoardRange) return;
        hintFrame = Time.frameCount;
        hint = $"<b>E</b> — сесть в {TruckSpecs.Get(vehicleId).name}";
    }

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

    // E pressed: board the nearest parked vehicle in reach. True = the key was used.
    public static bool TryBoard(GameManager game, TruckEntity truck)
    {
        if (game == null || truck != game.LocalTruck || !truck.IsAlive || truck.Chassis == null || truck.Loadout.Previewing) return false;
        SecretVehicle best = null;
        float bestD = BoardRange;
        foreach (var s in all)
        {
            if (s.model == null || !s.model.activeSelf) continue;
            float d = Flat(truck.transform.position - s.transform.position).magnitude;
            if (d < bestD) { bestD = d; best = s; }
        }
        if (best == null) return false;
        best.Board(game, truck);
        return true;
    }

    void Board(GameManager game, TruckEntity truck)
    {
        var spec = TruckSpecs.Get(vehicleId);
        game.baseController.UnlockTruck(vehicleId);
        Vector3 at = transform.position;
        Quaternion rot = Quaternion.Euler(0f, model.transform.eulerAngles.y, 0f);
        model.SetActive(false);
        truck.Chassis.Select(vehicleId);
        var body = truck.Body;
        if (body != null)
        {
            body.position = at + Vector3.up * 1.0f;
            body.rotation = rot;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            truck.transform.SetPositionAndRotation(body.position, body.rotation);
        }
        if (truck.Fuel != null) truck.Fuel.Fill();
        game.ui.ShowToast($"{spec.name}: ты за рулём, бак полный");
        Sfx.Play2D(Sfx.Id.Click);
        game.Save();
    }
}
