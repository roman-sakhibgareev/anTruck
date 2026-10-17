using System;
using System.Collections.Generic;
using UnityEngine;

// The six towers of the base (four corners, two on the middle of the long walls): a column with the weapon component of the trucks
// (WeaponController + the 12.7 mm model) on top. They fire at ants on their own, also outside
// the walls, by priority: queens → workers at the walls → soldiers → anything else. A tower
// is a BaseStructure (ants bite it, a destroyed one is silent). All four share one upgrade
// gun tier (1..2, BaseDefenseSettings.towerTiers): tier 1 the single 12.7 mm, tier 2 the twin
// 12.7 mm (the truck's twin definition); stats are the weapon's base values with the tier's
// modifiers, the same formula as the truck stats.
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
    }

    // Weapon stats of the towers at the current level (the same for all four).
    public class TowerStats : IWeaponStats
    {
        public BaseTowers owner;
        public int tierOverride;        // > 0: stats of that tier (garage preview)
        int Tier => tierOverride > 0 ? tierOverride : owner.Tier;
        float Get(StatType stat) => owner.StatAt(Tier, stat);
        public float Damage => Get(StatType.Damage);
        public float FireRate => Get(StatType.FireRate);
        public float Range => Get(StatType.Range);
        public float Spread => Get(StatType.Spread);
        public float TurnSpeed => Get(StatType.TurnSpeed);
    }

    public BaseDefenseSettings settings;
    public Material columnMaterial;
    [Header("Models (Assets/Models/Base/Towers); box column when missing")]
    public GameObject towerIntact, towerDamaged, towerRubble;
    [Range(0f, 1f)] public float damagedModelBelow = 0.5f;

    readonly List<Tower> towers = new List<Tower>();
    BaseDefense defense;
    int tier = 1;

    public IReadOnlyList<Tower> Towers => towers;
    public int Tier => tier;
    public int MaxTier => settings.towerTiers.Length;
    public WeaponDefinition WeaponAt(int t) => settings.towerTiers[Mathf.Clamp(t, 1, MaxTier) - 1].weapon;
    public TowerStats Stats { get; private set; }
    public static bool HoldFire => DebugOptions.TowersHoldFire;

    public event Action TierChanged;

    // Called by BaseDefense after the walls (towers stand on the corners).
    public void Build(BaseDefense owner)
    {
        defense = owner;
        Stats = new TowerStats { owner = this };
        float cx = defense.InnerHalfX + settings.wallThickness * 0.5f, cz = defense.InnerHalfZ + settings.wallThickness * 0.5f;
        // Corners, then the middle of the east and west walls (the long walls would be out of the corner guns' reach).
        var corners = new[] { new Vector3(-cx, 0f, cz), new Vector3(cx, 0f, cz), new Vector3(cx, 0f, -cz), new Vector3(-cx, 0f, -cz), new Vector3(cx, 0f, 0f), new Vector3(-cx, 0f, 0f) };
        for (int i = 0; i < corners.Length; i++) towers.Add(BuildTower(i, corners[i]));
        owner.TowerVisual = ApplyVisual;
    }

    Tower BuildTower(int index, Vector3 local)
    {
        float size = settings.towerSize, h = settings.towerHeight;
        var root = new GameObject($"Tower_{index}").transform;
        root.SetParent(transform, false);
        root.localPosition = local;
        // Barrel rests pointing away from the base.
        Vector3 outward = new Vector3(Mathf.Sign(local.x), 0f, Mathf.Abs(local.z) < 0.01f ? 0f : Mathf.Sign(local.z)).normalized;
        root.localRotation = Quaternion.LookRotation(outward);

        var column = GameObject.CreatePrimitive(PrimitiveType.Cube);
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

        var tower = new Tower { structure = s, column = column.transform, mount = mount, index = index, intact = intact, damaged = damaged, rubble = rubble };
        BuildGun(tower);
        return tower;
    }

    // The gun of the current tier on the tower's mount (replaces the previous one on a tier change).
    void BuildGun(Tower t)
    {
        if (t.model != null) Destroy(t.model);
        var def = WeaponAt(tier);
        var model = Instantiate(def.model, t.mount, false);
        model.name = def.id;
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
        controller.Stats = Stats;
        controller.TargetSelector = SelectTarget;
        controller.Initialize(def, yaw, pitch, muzzles.ToArray(), t.structure.id, 7919 + t.index);
        controller.enabled = !t.structure.destroyed && !HoldFire;
        t.model = model;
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
        float wallZone = defense.OuterHalf + settings.wallThreatDistance;   // cheap pre-check; NearBase below is exact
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
            block.SetColor("_BaseColor", Color.Lerp(s.color * 0.35f, s.color, s.destroyed ? 0f : s.Fraction));
            r.SetPropertyBlock(s.Fraction < 0.999f ? block : null);
        }
    }

    // ---------- Tier ----------

    public void SetTier(int newTier)
    {
        int clamped = Mathf.Clamp(newTier, 1, MaxTier);
        bool gunChanged = WeaponAt(clamped) != WeaponAt(tier);
        tier = clamped;
        if (gunChanged)
            foreach (var t in towers) BuildGun(t);
        TierChanged?.Invoke();
    }

    // Stat value at a tier (for "now → next" in the garage).
    public float StatAt(int t, StatType stat)
    {
        var tt = settings.towerTiers[Mathf.Clamp(t, 1, MaxTier) - 1];
        return Evaluate(tt.weapon.BaseStat(stat), stat, tt.modifiers);
    }

    public bool AllStanding
    {
        get
        {
            foreach (var t in towers) if (t.structure.destroyed) return false;
            return true;
        }
    }

    static float Evaluate(float baseValue, StatType stat, StatModifier[] mods)
    {
        float flat = 0f, percent = 0f, multiply = 1f;
        if (mods != null)
            foreach (var m in mods)
            {
                if (m.stat != stat) continue;
                switch (m.kind)
                {
                    case ModifierKind.Flat: flat += m.value; break;
                    case ModifierKind.Percent: percent += m.value; break;
                    case ModifierKind.Multiply: multiply *= m.value; break;
                }
            }
        return (baseValue + flat) * Mathf.Max(0f, 1f + percent) * multiply;
    }

    // Abstract fire power of one tower at the current level, damage per second (the
    // "accuracy" share of shots that hit a crowd of ants).
    public float DamagePerSecond => Stats.Damage * Mathf.Max(1, WeaponAt(tier).pellets) * Stats.FireRate * settings.abstractHitChance;
}
