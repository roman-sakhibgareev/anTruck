using System;
using System.Collections.Generic;
using UnityEngine;

// The ten towers of the base (four corners, the middle of the east and west walls, two on each gated wall): a column
// with the weapon component of the trucks on top. They fire at ants on their own, also outside the walls, by
// priority: queens → workers at the walls → soldiers → anything else. A tower is a BaseStructure (ants bite it,
// a destroyed one is silent). Every tower has its own gun, any weapon part the trucks can mount, and one fixed
// ammo kind (BASE_REWORK.md); stats are the weapon's base values with the tower fire-rate factor.
public class BaseTowers : MonoBehaviour
{
    public class Tower
    {
        public BaseStructure structure;
        public WeaponController weapon;
        public Transform column;
        public Transform mount;
        public int index;
        public GameObject model;
        public GameObject intact, damaged, rubble;     // Blender tower models (null = box column)
        public TruckPart part;                          // the weapon part mounted (null only without a catalog)
        public WeaponDefinition def;                    // runtime copy of the part's definition (full elevation range)
        public AmmoType ammo = AmmoType.Standard;
        public int ammoOwned = 1;                       // bit per AmmoType bought for this tower (Standard is free)
        public GunStats stats;

        public string WeaponId => part != null ? part.id : (def != null ? def.id : "");
        public string WeaponName => part != null ? part.displayName : (def != null ? def.displayName : "—");
        public float Range => stats != null ? stats.Range : Mathf.Max(MinCoverRange, WeaponDefinition.CommonRange);
        // Abstract fire power (damage per second, the "accuracy" share of shots that hit a crowd of ants).
        public float Dps => stats == null || def == null ? 0f : stats.Damage * Mathf.Max(1, def.pellets) * (weapon != null ? weapon.BarrelCount : 1) * stats.FireRate * Settings.abstractHitChance;
        public BaseDefenseSettings Settings;
        public bool Owns(AmmoType a) => (ammoOwned & (1 << (int)a)) != 0;
    }

    // Weapon values of one tower gun: the definition's base stats, fire rate scaled by the tower factor.
    public class GunStats : IWeaponStats
    {
        readonly WeaponDefinition def;
        public GunStats(WeaponDefinition def) => this.def = def;
        // The player's damage cards and level bonus apply to the tower guns too.
        public float Damage => def.BaseStat(StatType.Damage) * PlayerDamageFactor;
        static float PlayerDamageFactor
        {
            get
            {
                var game = GameManager.Instance;
                var stats = game != null && game.LocalTruck != null ? game.LocalTruck.Stats : null;
                return stats != null ? Mathf.Max(0.1f, stats.AmmoDamageFactor) : 1f;
            }
        }
        public float FireRate => def.BaseStat(StatType.FireRate) * BaseUpgrades.TowerRateFactor * TownSystem.TowerRateMul;   // survivor tower crews (TOWNS.md)
        public float Range => Mathf.Max(MinCoverRange, def.BaseStat(StatType.Range));
        public float Spread => def.BaseStat(StatType.Spread);
        public float TurnSpeed => def.BaseStat(StatType.TurnSpeed);
    }

    public BaseDefenseSettings settings;
    public Material columnMaterial;
    [Header("Models (Assets/Models/Base/Towers); box column when missing")]
    public GameObject towerIntact, towerDamaged, towerRubble;
    [Range(0f, 1f)] public float damagedModelBelow = 0.5f;

    readonly List<Tower> towers = new List<Tower>();
    readonly Dictionary<string, WeaponDefinition> runtimeDefs = new Dictionary<string, WeaponDefinition>();
    // Wall towers must reach the whole base, the garage included (the inner guard towers were removed for this).
    public const float MinCoverRange = 110f;
    BaseDefense defense;
    PartCatalog catalog;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public IReadOnlyList<Tower> Towers => towers;
    public static bool HoldFire => DebugOptions.TowersHoldFire;
    public event Action GunsChanged;

    // The weapon parts a tower can mount (all truck weapons, twins included), cheapest first.
    public List<TruckPart> Weapons()
    {
        var list = new List<TruckPart>();
        var cat = Catalog;
        if (cat != null)
            foreach (var p in cat.parts)
                if (p != null && p.slot == PartSlot.Weapon && p.weapon != null && p.weapon.model != null) list.Add(p);
        list.Sort((a, b) => a.FullPrice.CompareTo(b.FullPrice));
        return list;
    }

    // Round each tower gun's half-price before crediting an installed ancestor.
    public static int GunCost(TruckPart installed, TruckPart target)
    {
        int price = (target.FullPrice + 1) / 2;
        var ancestor = target.upgradeOf;
        for (int i = 0; i < 4 && ancestor != null; i++, ancestor = ancestor.upgradeOf)
            if (ancestor == installed) return price - (ancestor.FullPrice + 1) / 2;
        return price;
    }

    PartCatalog Catalog
    {
        get
        {
            if (catalog != null) return catalog;
            var all = Resources.FindObjectsOfTypeAll<PartCatalog>();
            foreach (var c in all) if (c != null && c.parts != null && c.parts.Length > 0) { catalog = c; break; }
            return catalog;
        }
    }

    WeaponDefinition DefaultDef => settings.towerTiers[0].weapon;

    TruckPart PartFor(WeaponDefinition def)
    {
        var cat = Catalog;
        if (cat == null || def == null) return null;
        foreach (var p in cat.parts) if (p != null && p.slot == PartSlot.Weapon && p.weapon == def) return p;
        return null;
    }

    // Called by BaseDefense after the walls (towers stand on the corners).
    public void Build(BaseDefense owner)
    {
        defense = owner;
        float hx = defense.InnerHalfX, hz = defense.InnerHalfZ;
        float cx = hx + settings.wallThickness * 0.5f, cz = hz + settings.wallThickness * 0.5f;
        float q = hx * 0.5f;
        // Corners, the middle of the east and west walls, then two on each of the gated north / south walls.
        var spots = new[]
        {
            new Vector3(-cx, 0f, cz), new Vector3(cx, 0f, cz), new Vector3(cx, 0f, -cz), new Vector3(-cx, 0f, -cz),
            new Vector3(cx, 0f, 0f), new Vector3(-cx, 0f, 0f),
            new Vector3(-q, 0f, cz), new Vector3(q, 0f, cz), new Vector3(q, 0f, -cz), new Vector3(-q, 0f, -cz),
        };
        for (int i = 0; i < spots.Length; i++) towers.Add(BuildTower(i, spots[i]));
        owner.TowerVisual = ApplyVisual;
        owner.LayoutChanged += RefreshPaint;
    }

    void OnDestroy()
    {
        if (defense != null) defense.LayoutChanged -= RefreshPaint;
    }

    Tower BuildTower(int index, Vector3 local)
    {
        float size = settings.towerSize, h = settings.towerHeight;
        var root = new GameObject($"Tower_{index}").transform;
        root.SetParent(transform, false);
        root.localPosition = local;
        // Barrel rests pointing away from the base: diagonal at a corner, along the axis on a wall.
        bool corner = Mathf.Abs(local.x) > defense.InnerHalfX && Mathf.Abs(local.z) > defense.InnerHalfZ;
        Vector3 outward = corner ? new Vector3(Mathf.Sign(local.x), 0f, Mathf.Sign(local.z)).normalized
            : Mathf.Abs(local.x) > defense.InnerHalfX ? new Vector3(Mathf.Sign(local.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(local.z));
        root.localRotation = Quaternion.LookRotation(outward);

        var column = Ps1Style.Primitive(PrimitiveType.Cube);
        column.name = "Column";
        column.transform.SetParent(root, false);
        column.transform.localPosition = Vector3.up * h * 0.5f;
        column.transform.localScale = new Vector3(size, h, size);
        column.GetComponent<Renderer>().sharedMaterial = columnMaterial;

        // Models: the column stays as the collider only; the gun goes on the model's Tower_Mount.
        GameObject intact = null, damaged = null, rubble = null;
        Vector3 mountLocal = Vector3.up * h;
        if (towerIntact != null)
        {
            column.GetComponent<Renderer>().enabled = false;
            intact = TowerModel(towerIntact, root);
            var marker = TruckWeapons.FindDeep(intact.transform, "Tower_Mount");
            if (marker != null) mountLocal = root.InverseTransformPoint(marker.position);
            if (towerDamaged != null) { damaged = TowerModel(towerDamaged, root); damaged.SetActive(false); }
            if (towerRubble != null) { rubble = TowerModel(towerRubble, root); rubble.SetActive(false); }
        }

        var mount = new GameObject("Mount").transform;
        mount.SetParent(root, false);
        mount.localPosition = mountLocal;

        var s = new BaseStructure
        {
            kind = StructureKind.Tower,
            center = root.position,
            half = new Vector2(size, size) * 0.5f,
            right = root.right,
            forward = root.forward,
            height = h,
            maxHealth = settings.towerHealth,
            visual = root,
            collider = column.GetComponent<Collider>(),
            color = columnMaterial != null ? columnMaterial.color : Color.gray,
        };
        s.renderers = column.GetComponents<Renderer>();
        defense.AddStructure(s);

        var tower = new Tower { structure = s, column = column.transform, mount = mount, index = index, intact = intact, damaged = damaged, rubble = rubble, Settings = settings };
        var startDef = DefaultDef;
        tower.part = PartFor(startDef);
        BuildGun(tower, tower.part != null ? tower.part.weapon : startDef);
        return tower;
    }

    // Full-elevation copy of a definition (towers shoot down at ants at their feet).
    WeaponDefinition RuntimeDef(WeaponDefinition src)
    {
        if (runtimeDefs.TryGetValue(src.id, out var d) && d != null) return d;
        d = Instantiate(src);
        d.name = src.name + "_tower";
        d.hideFlags = HideFlags.DontSave;
        d.minElevation = -90f;
        runtimeDefs[src.id] = d;
        return d;
    }

    // (Re)builds the gun on the tower's mount for a definition; ammo outside what the gun accepts falls back to standard.
    void BuildGun(Tower t, WeaponDefinition src)
    {
        if (t.model != null) Destroy(t.model);
        var def = RuntimeDef(src);
        t.def = def;
        t.stats = new GunStats(def);
        if (!def.Accepts(t.ammo)) t.ammo = AmmoType.Standard;
        // The model is only the cradle and the gun: it turns on a short pedestal like the truck guns (WeaponStand).
        var stand = WeaponStand.Build(t.mount, def, 0.4f);
        var model = Instantiate(def.model, stand, false);
        model.name = def.id;
        WeaponStand.MakeMoving(model);
        string prefix = def.ModelPrefix;
        Transform yaw = TruckWeapons.FindDeep(model.transform, prefix + "_Yaw");
        Transform pitch = TruckWeapons.FindDeep(model.transform, prefix + "_Pitch");
        var muzzles = new List<Transform>();
        for (int m = 1; m <= 4; m++)
        {
            var mz = TruckWeapons.FindDeep(model.transform, $"{prefix}_Muzzle_{m}");
            if (mz != null) muzzles.Add(mz);
        }
        foreach (var r in model.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var controller = model.AddComponent<WeaponController>();
        controller.Stats = t.stats;
        controller.TargetSelector = SelectTarget;
        controller.fixedAmmo = t.ammo;
        controller.Initialize(def, yaw, pitch, muzzles.ToArray(), t.structure.id, 7919 + t.index);
        controller.enabled = !t.structure.destroyed && !HoldFire;
        t.model = stand.parent.gameObject;   // pedestal + gun: destroyed and hidden together
        t.weapon = controller;
        model.SetActive(!t.structure.destroyed);
    }

    static GameObject TowerModel(GameObject prefab, Transform root)
    {
        var go = Instantiate(prefab, root, false);
        go.name = prefab.name;
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        return go;
    }

    void Update()
    {
        bool hold = HoldFire;
        foreach (var t in towers)
        {
            bool on = !t.structure.destroyed && !hold;
            if (t.weapon.enabled != on) t.weapon.enabled = on;
        }
    }

    // Queens first, then workers at (or inside) the walls, then soldiers, then the rest;
    // the nearest one within each class.
    AntManager.Ant SelectTarget(Vector3 pivot, float range, Func<AntManager.Ant, bool> reachable)
    {
        var ants = AntManager.Instance;
        if (ants == null) return null;
        AntManager.Ant best = null;
        int bestClass = int.MaxValue;
        float bestSq = range * range;
        for (int i = 0; i < ants.Alive.Count; i++)
        {
            var a = ants.Alive[i];
            if (a.Hidden) continue;
            Vector3 d = a.position - pivot;
            float sq = d.x * d.x + d.z * d.z;
            if (sq > range * range) continue;
            int cls;
            if (a.Role == AntRoleType.Queen) cls = 0;
            else if (a.Role == AntRoleType.Worker && defense.NearBase(a.position, settings.wallThreatDistance)) cls = 1;
            else if (a.Role == AntRoleType.Soldier) cls = 2;
            else cls = 3;
            if (cls > bestClass || (cls == bestClass && sq >= bestSq)) continue;
            if (!reachable(a)) continue;
            best = a;
            bestClass = cls;
            bestSq = sq;
        }
        return best;
    }

    // Destroyed: short dark stump, no weapon.
    void ApplyVisual(BaseStructure s)
    {
        foreach (var t in towers)
        {
            if (t.structure != s) continue;
            float h = s.destroyed ? settings.towerHeight * 0.3f : settings.towerHeight;
            t.column.localScale = new Vector3(settings.towerSize, h, settings.towerSize);
            t.column.localPosition = Vector3.up * h * 0.5f;
            t.model.SetActive(!s.destroyed);
            if (t.intact != null)
            {
                bool hurt = t.damaged != null && s.Fraction <= damagedModelBelow;
                t.intact.SetActive(!s.destroyed && !hurt);
                if (t.damaged != null) t.damaged.SetActive(!s.destroyed && hurt);
                if (t.rubble != null) t.rubble.SetActive(s.destroyed);
                continue;
            }
            var r = t.column.GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            int paint = defense != null ? defense.Paint : 0;
            Color shade = paint > 0 ? Color.white : s.color;
            if (paint > 0) BasePaint.Fill(block, paint);
            block.SetColor(BaseColorId, Color.Lerp(shade * 0.35f, shade, s.destroyed ? 0f : s.Fraction));
            r.SetPropertyBlock(s.Fraction < 0.999f || paint > 0 ? block : null);
        }
    }

    // Camo paint on the tower bodies (the guns keep their own look).
    void RefreshPaint()
    {
        int paint = defense.Paint;
        foreach (var t in towers)
        {
            foreach (var model in new[] { t.intact, t.damaged, t.rubble })
            {
                if (model == null) continue;
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (paint == 0) { r.SetPropertyBlock(null, i); continue; }
                        var b = new MaterialPropertyBlock();
                        BasePaint.Fill(b, paint);
                        b.SetColor(BaseColorId, Color.white);
                        r.SetPropertyBlock(b, i);
                    }
                }
            }
            ApplyVisual(t.structure);
        }
    }

    // ---------- Guns ----------

    public void SetGun(Tower t, TruckPart part)
    {
        if (part == null || part.weapon == null || t.part == part) return;
        t.part = part;
        BuildGun(t, part.weapon);
        GunsChanged?.Invoke();
    }

    // Puts a tower back on the gun it had before a base preview. A tower on the default gun has no catalog part
    // (part == null): it goes back to the default weapon instead of keeping the previewed one.
    public void RestoreGun(Tower t, TruckPart part)
    {
        if (part != null) { SetGun(t, part); return; }
        if (t.part == null) return;
        t.part = null;
        BuildGun(t, DefaultDef);
        GunsChanged?.Invoke();
    }

    public void SetAmmo(Tower t, AmmoType ammo)
    {
        if (t.def != null && !t.def.Accepts(ammo)) return;
        t.ammo = ammo;
        if (t.weapon != null) t.weapon.fixedAmmo = ammo;
        GunsChanged?.Invoke();
    }

    public void GrantAmmo(Tower t, AmmoType ammo)
    {
        t.ammoOwned |= 1 << (int)ammo;
    }

    public bool AllStanding
    {
        get
        {
            foreach (var t in towers) if (t.structure.destroyed) return false;
            return true;
        }
    }

    // Combined abstract fire power of all standing towers (debug overlay).
    public float TotalDps
    {
        get
        {
            float sum = 0f;
            foreach (var t in towers) if (!t.structure.destroyed) sum += t.Dps;
            return sum;
        }
    }

    // ---------- Save ----------

    public void ResetAll()
    {
        foreach (var t in towers)
        {
            t.ammo = AmmoType.Standard;
            t.ammoOwned = 1;
            SetDefault(t);
        }
        GunsChanged?.Invoke();
    }

    void SetDefault(Tower t)
    {
        var def = DefaultDef;
        var part = PartFor(def);
        t.part = part;
        BuildGun(t, part != null ? part.weapon : def);
    }

    public void Capture(BaseState state)
    {
        int n = towers.Count;
        state.towerWeapon = new string[n];
        state.towerAmmo = new int[n];
        state.towerAmmoOwned = new int[n];
        for (int i = 0; i < n; i++)
        {
            state.towerWeapon[i] = towers[i].WeaponId;
            state.towerAmmo[i] = (int)towers[i].ammo;
            state.towerAmmoOwned[i] = towers[i].ammoOwned;
        }
    }

    public void Restore(BaseState state)
    {
        // Saves from before the guard towers hold only the wall towers' guns: the new ones keep the default gun.
        bool has = state.towerWeapon != null && state.towerWeapon.Length > 0;   // older saves also list the removed guard towers: extra entries are ignored
        // A save from before the rework had one shared tier: tier 2 (the twin gun) goes onto every tower.
        WeaponDefinition legacy = !has && state.towerTier >= 2 && settings.towerTiers.Length >= 2 ? settings.towerTiers[1].weapon : null;
        for (int i = 0; i < towers.Count; i++)
        {
            var t = towers[i];
            if (has && i < state.towerWeapon.Length)
            {
                var part = Catalog != null ? Catalog.Find(state.towerWeapon[i]) : null;
                if (part != null && part.weapon != null)
                {
                    t.part = part;
                    t.ammo = (AmmoType)Mathf.Clamp(state.towerAmmo != null && i < state.towerAmmo.Length ? state.towerAmmo[i] : 0, 0, Enum.GetValues(typeof(AmmoType)).Length - 1);
                    BuildGun(t, part.weapon);
                }
                t.ammoOwned = (state.towerAmmoOwned != null && i < state.towerAmmoOwned.Length ? state.towerAmmoOwned[i] : 0) | 1;
                if (t.weapon != null) t.weapon.fixedAmmo = t.ammo;
            }
            else if (legacy != null)
            {
                t.part = PartFor(legacy);
                BuildGun(t, t.part != null ? t.part.weapon : legacy);
            }
        }
        GunsChanged?.Invoke();
    }
}
