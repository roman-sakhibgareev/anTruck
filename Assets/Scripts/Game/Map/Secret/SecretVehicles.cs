using System.Collections.Generic;
using UnityEngine;

// The two drivable secret finds, the Killdozer (research facility) and the BMP-2 (military base): Docs/Design/SECRET_VEHICLES.md.
// Their specs are TruckSpecs.Secret. The chassis variants are built into the player's TruckChassis at runtime (the scene has
// no variant for them): model from the SecretKit, body colliders, four wheel colliders under the tracks. The tracks themselves are
// the procedural ones of TireVisuals (forced by TruckSpec.tracked), so the model's own flat track meshes are hidden.
public static partial class SecretVehicles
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
        WeaponStand.MakeMoving(model);
        model.name = "Model_" + spec.id;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;
        model.layer = car.gameObject.layer;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = car.gameObject.layer;
            // The procedural tracks (TireVisuals) replace the flat track meshes of the model.
            if (t.name.Contains("_Track_")) foreach (var rend in t.GetComponentsInChildren<Renderer>(true)) KeepHidden.Hide(rend);
        }
        if (spec.id == "BMP2") model.AddComponent<BmpTurret>();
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
    public HiddenTruckSite origin;   // left trucks: the wild-truck site this chassis was boarded from (null = player's own / secret)
    public static HiddenTruckSite CurrentOrigin;   // origin site of the chassis the player drives now
    public bool left;           // the truck the player climbed out of: stays where it was left, E climbs back in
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
            bool show = left ? CurrentChassis(g) != vehicleId : !Unlocked();
            if (model != null && model.activeSelf != show) model.SetActive(show);   // a new game / loaded save brings it back or removes it
        }
        if (model == null || !model.activeSelf || g.IsPaused) return;
        var truck = g.LocalTruck;
        if (truck == null || !truck.IsAlive) return;
        if (Flat(truck.transform.position - transform.position).magnitude > BoardRange) return;
        hintFrame = Time.frameCount;
        hint = $"<b>E</b> — сесть в {TruckSpecs.Get(vehicleId).name}";
    }

    static string CurrentChassis(GameManager g) => g.LocalTruck != null && g.LocalTruck.Chassis != null ? g.LocalTruck.Chassis.Current : null;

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
        if (!left) game.baseController.UnlockTruck(vehicleId);
        Vector3 at = transform.position;
        Quaternion rot = Quaternion.Euler(0f, model.transform.eulerAngles.y, 0f);
        var leaving = CurrentOrigin;
        if (leaving != null)
        {
            // The truck being left was a found one: it goes back to its site as a towable wild truck.
            leaving.RestoreRevealed(truck.transform.position, truck.transform.eulerAngles.y);
        }
        else LeaveBehind(truck, at);            // the truck being left stays where it stood (before the chassis switches)
        CurrentOrigin = left ? origin : null;
        if (left) Destroy(gameObject);
        else model.SetActive(false);
        truck.Chassis.Select(vehicleId);
        var body = truck.Body;
        if (body != null)
        {
            body.position = at + Vector3.up * (left ? 0.15f : 1.0f);   // a left truck stands at ride height already: +1 m per swap climbed into the sky
            body.rotation = rot;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            truck.transform.SetPositionAndRotation(body.position, body.rotation);
        }
        if (!left && truck.Fuel != null) truck.Fuel.Fill();
        game.ui.ShowToast(left ? $"{spec.name}: ты снова за рулём" : $"{spec.name}: ты за рулём, бак полный");
        Sfx.Play2D(Sfx.Id.Click);
        game.Save();
    }

    // Leaves a visual copy of the player's current chassis where it stands (solid box, E climbs back in). Not saved.
    // `newAt` is where the boarded vehicle will appear: a truck parked too close is pushed clear of it.
    public static void LeaveBehind(TruckEntity truck, Vector3 newAt)
    {
        var ch = truck.Chassis;
        if (ch == null) return;
        TruckChassis.Variant cur = null;
        foreach (var v in ch.variants) if (v != null && v.id == ch.Current) cur = v;
        if (cur == null || cur.model == null) return;
        var spec = TruckSpecs.Get(cur.id);
        Vector3 pos = truck.transform.position;
        Vector3 away = Flat(pos - newAt);
        const float clear = 9f;
        if (away.magnitude < clear)
        {
            if (away.sqrMagnitude < 0.01f) away = -truck.transform.forward;
            Vector3 moved = newAt + Flat(away).normalized * clear;
            pos.x = moved.x; pos.z = moved.z;
        }
        var src = cur.model.transform;
        var holder = new GameObject("Left_" + cur.id);
        holder.layer = MapLayers.Scenery;
        holder.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, src.eulerAngles.y, 0f));
        var clone = Object.Instantiate(cur.model, holder.transform, false);
        WeaponStand.MakeMoving(clone);
        clone.name = "Parked_" + cur.id;
        clone.transform.localPosition = new Vector3(0f, src.position.y - truck.transform.position.y, 0f);
        clone.transform.localRotation = Quaternion.identity;
        clone.transform.localScale = src.localScale;
        clone.SetActive(true);
        foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>(true)) Object.Destroy(mb);
        foreach (var c in clone.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        foreach (var rb in clone.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(rb);

        Vector3 size = cur.hullSize.sqrMagnitude > 0.01f ? cur.hullSize : new Vector3(spec.halfWidth * 2f, Mathf.Max(spec.height, 2f), spec.zFront - spec.zRear);
        Vector3 centre = cur.hullSize.sqrMagnitude > 0.01f ? cur.hullCenter : new Vector3(0f, size.y * 0.5f, (spec.zFront + spec.zRear) * 0.5f);
        var box = holder.AddComponent<BoxCollider>();
        box.center = centre;
        box.size = size;

        var sv = holder.AddComponent<SecretVehicle>();
        sv.vehicleId = cur.id;
        sv.model = clone;
        sv.left = true;
        sv.origin = CurrentOrigin;
        var gm = GameManager.Instance;
        if (gm != null && gm.hiddenTrucks != null) gm.hiddenTrucks.AddParked(holder, cur.id, box, sv);
    }
}

// The BMP-2's built-in armament (SECRET_VEHICLES.md): 2A42 30 mm cannon (340 rounds) paired with the PKT 7.62 mm (2000 rounds) on the
// roof of the turret, and a 9K111 Fagot launcher (4 missiles). The player gets all three on entering; no platform pieces are added.
// The parts are runtime clones of the catalog guns (the weapon ids stay, so ammo ownership, weights and sounds follow the originals).
public static partial class SecretVehicles
{
    public const string BmpCannonId = "bmp_2a42", BmpMgId = "bmp_pkt", BmpAtgmId = "bmp_fagot";
    static readonly string[] BmpParts = { BmpCannonId, BmpMgId, BmpAtgmId };

    static TruckPart FindGun(PartCatalog catalog, string weaponId)
    {
        foreach (var p in catalog.parts)
            if (p != null && p.slot == PartSlot.Weapon && p.weapon != null && p.weapon.id == weaponId && p.upgradeOf == null && !p.secretOnly) return p;
        return null;
    }

    static TruckPart Clone(PartCatalog catalog, string baseWeapon, string id, string name, System.Action<WeaponDefinition> tune)
    {
        var src = FindGun(catalog, baseWeapon);
        if (src == null) return null;
        var part = Object.Instantiate(src);
        part.name = id;
        part.id = id;
        part.displayName = name;
        part.basePrice = 0;
        part.isDefault = false;
        part.secretOnly = true;
        part.weapon = Object.Instantiate(src.weapon);
        part.weapon.name = id;
        part.weapon.displayName = name;
        tune(part.weapon);
        return part;
    }

    // Adds the three guns to the catalog (once). The garage shop skips them (TruckPart.secretOnly).
    public static void EnsureParts(PartCatalog catalog)
    {
        if (catalog == null || catalog.Find(BmpCannonId) != null) return;
        var made = new List<TruckPart>();
        var cannon = Clone(catalog, "gun2a11", BmpCannonId, "2А42 30 мм", w => { w.magazine = 340; w.reloadTime = 7f; w.weightKg = 450f; w.caliberMm = 30f; });
        var mg = Clone(catalog, "dshk", BmpMgId, "ПКТ 7,62 мм", w =>
        {
            w.damage *= 0.4f; w.fireRate = 11f; w.range *= 0.9f; w.spread = 2.5f; w.magazine = 2000; w.reloadTime = 8f;
            w.weightKg = 120f; w.caliberMm = 7.62f; w.tracerWidth *= 0.7f; w.muzzleFlashSize *= 0.6f; w.recoil *= 0.5f;
        });
        var atgm = Clone(catalog, "atgm_fagot", BmpAtgmId, "9К111 «Фагот»", w => { w.magazine = 4; w.reloadTime = 12f; w.weightKg = 200f; });
        if (cannon != null) made.Add(cannon);
        if (mg != null) made.Add(mg);
        if (atgm != null) made.Add(atgm);
        if (made.Count == 0) return;
        var all = new List<TruckPart>(catalog.parts);
        all.AddRange(made);
        catalog.parts = all.ToArray();
    }

    // Called after every chassis refit: on the BMP-2 the three-mount set is active and the guns stand on it. A mount that already holds
    // a gun the player chose (not empty, not the default machine gun, not a BMP gun) is left alone.
    public static void FitArmament(TruckLoadout loadout, TruckEntity truck)
    {
        if (loadout == null || truck == null || truck.Chassis == null || truck.Chassis.Current != "BMP2" || loadout.catalog == null) return;
        EnsureParts(loadout.catalog);
        if (loadout.weapons == null || loadout.weapons.mountSets.Length < 3) return;
        if (loadout.weapons.ActiveSet != 2) loadout.SetMountSet(2, false);
        for (int m = 0; m < BmpParts.Length; m++)
        {
            var want = loadout.catalog.Find(BmpParts[m]);
            if (want == null) continue;
            var have = loadout.GetWeapon(m);
            if (have == want) continue;
            if (have == null || have.isDefault || have.secretOnly) loadout.InstallWeapon(m, want);
        }
    }
}

// The BMP-2 model's own turret, 30 mm gun and PKT turn with the cannon's aim (a real rotating tower). The mounted weapons are the
// fire control only: their models stay hidden, so the original BMP-2 turret is all that shows.
public class BmpTurret : MonoBehaviour
{
    static readonly string[] Rotating = { "BMP2_Turret", "BMP2_Gun", "BMP2_PKT", "BMP2_Muzzle", "BMP2_PKT_Muzzle", "BMP2_ATGM_Muzzle" };
    static readonly int[] MuzzleNode = { 3, 4, 5 };      // Rotating index of the muzzle marker of mount 0, 1, 2
    Transform[] nodes;
    Vector3[] restPos;
    Quaternion[] restRot;
    readonly Vector3 pivot = new Vector3(0f, 2.6f, 0.12f);    // turret centre in the model's frame
    TruckWeapons weapons;
    readonly GameObject[] hidden = new GameObject[3];

    void Awake()
    {
        nodes = new Transform[Rotating.Length];
        restPos = new Vector3[nodes.Length];
        restRot = new Quaternion[nodes.Length];
        foreach (var t in GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < Rotating.Length; i++)
                if (t.name == Rotating[i]) { nodes[i] = t; restPos[i] = t.localPosition; restRot[i] = t.localRotation; }
        weapons = GetComponentInParent<TruckWeapons>();
    }

    // Which built-in mount (0 main gun, 1 PKT, 2 Fagot) holds a player's own weapon instead: its model node is removed.
    static readonly int[][] MountNodes = { new[] { 0, 1, 3 }, new[] { 2, 4 }, new[] { 5 } };   // Rotating indices hidden per replaced mount
    readonly bool[] replaced = new bool[3];
    TruckLoadout loadout;

    static bool IsBmpGun(TruckPart p) => p != null && (p.id == SecretVehicles.BmpCannonId || p.id == SecretVehicles.BmpMgId || p.id == SecretVehicles.BmpAtgmId);

    void LateUpdate()
    {
        if (weapons == null || weapons.ActiveSet != 2) return;
        if (loadout == null) loadout = GetComponentInParent<TruckLoadout>();
        for (int m = 0; m < hidden.Length && m < weapons.TruckMountCount; m++)
        {
            var root = weapons.GetSlot(m).root;
            if (root == null) continue;
            bool own = loadout != null && loadout.GetWeapon(m) != null && !IsBmpGun(loadout.GetWeapon(m));
            if (root == hidden[m] && own == replaced[m]) continue;
            hidden[m] = root;
            if (own != replaced[m]) { replaced[m] = own; ShowMountNodes(m, !own); }
            // The built-in gun is fire control only (its model stays hidden); a player's own weapon shows and the model's gun goes away.
            if (!own) foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            else foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            // Shots and muzzle flashes come out of the model's own barrels, not the hidden weapon's.
            var ctrl = weapons.GetSlot(m).controller;
            if (!own && ctrl != null && nodes[MuzzleNode[m]] != null) ctrl.muzzles = new[] { nodes[MuzzleNode[m]] };
        }
        var c = weapons.Primary;
        if (c == null) return;
        var rot = Quaternion.Euler(0f, c.Yaw, 0f);
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i] == null) continue;
            nodes[i].localRotation = rot * restRot[i];
            nodes[i].localPosition = pivot + rot * (restPos[i] - pivot);
        }
    }

    // Hides / shows the model's renderers of one built-in mount (the turret body goes with the main gun; nodes of mounts that are still built-in stay).
    void ShowMountNodes(int mount, bool show)
    {
        foreach (int i in MountNodes[mount])
        {
            if (nodes[i] == null) continue;
            foreach (var r in nodes[i].GetComponentsInChildren<Renderer>(true))
            {
                bool underOther = false;
                for (int j = 0; j < nodes.Length && !underOther; j++)
                    if (nodes[j] != null && nodes[j] != nodes[i] && System.Array.IndexOf(MountNodes[mount], j) < 0 && r.transform.IsChildOf(nodes[j])) underOther = true;
                if (!underOther) r.enabled = show;
            }
        }
    }
}
