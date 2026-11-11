using System.Collections.Generic;
using UnityEngine;

// Breakable bolt-on armor of the truck (ARMOR_PLATES.md). The garage "Броня" tiers stack: each tier adds plates,
// damage reduction and durability (counted in hits). Every hit the truck takes while plated is reduced and wears the
// plates; they come off one by one (the ones nearest the hit first) and when the last one is gone the armor is
// lost (the slot goes back to "Без брони") and has to be bought again. Base repairs never mend plates; the garage
// sells new ones ("Заменить плиты"). Plates are fitted to each chassis from its body mesh (BodyProfile).
public class TruckArmor : MonoBehaviour
{
    // Per tier (index = position in the catalog's Armor list, 0 = none): what that tier adds.
    public static readonly float[] ReductionInc = { 0f, 0.15f, 0.10f, 0.10f, 0.10f };   // totals 15 / 25 / 35 / 45 %
    public static readonly int[] HitsInc = { 0, 100, 100, 150, 200 };                       // totals 100 / 200 / 350 / 550
    // A hit wears the plates by damage / HitDamageRef hits (a soldier bite = 1, a giant up to MaxHitCost).
    public const float HitDamageRef = 10f, MaxHitCost = 8f;

    public static float ReductionOfTier(int tier)
    {
        float r = 0f;
        for (int i = 1; i <= tier && i < ReductionInc.Length; i++) r += ReductionInc[i];
        return r;
    }

    public static int MaxHitsOfTier(int tier)
    {
        int h = 0;
        for (int i = 1; i <= tier && i < HitsInc.Length; i++) h += HitsInc[i];
        return h;
    }

    public static float HitCost(float damage) => Mathf.Clamp(damage / HitDamageRef, 1f, MaxHitCost);

    TruckEntity entity;
    Transform kitRoot;
    string kitChassis;
    List<ArmorKit.Piece> pieces = new List<ArmorKit.Piece>();
    int shownTier = -1;
    bool dirty = true, animateNext;
    Vector3 lastHit;
    float lastHitTime = -10f;

    TruckLoadout Loadout => entity != null ? entity.Loadout : null;

    public int TierOf(TruckPart part)
    {
        var lo = Loadout;
        if (part == null || lo == null || lo.catalog == null) return 0;
        return Mathf.Max(0, lo.catalog.ForSlot(PartSlot.Armor).IndexOf(part));
    }

    public int CommittedTier => Loadout != null ? TierOf(Loadout.CommittedPart(PartSlot.Armor)) : 0;
    public int MaxHits => Mathf.RoundToInt(MaxHitsOfTier(CommittedTier) * (entity != null && entity.Stats != null ? entity.Stats.PlateDurabilityFactor : 1f));
    // Hits left (a negative saved value = old save / unset = full).
    public float Hits
    {
        get
        {
            int max = MaxHits;
            if (max <= 0) return 0f;
            float h = entity.State.armorHits;
            return h < 0f ? max : Mathf.Min(h, max);
        }
    }
    public float Fraction => MaxHits > 0 ? Hits / MaxHits : 0f;
    public float Reduction => Hits > 0f ? ReductionOfTier(CommittedTier) : 0f;

    // Price of new plates for the missing share of the committed tier (all tiers up to it).
    public int RefitPrice
    {
        get
        {
            int tier = CommittedTier;
            if (tier <= 0 || Fraction >= 0.999f) return 0;
            var tiers = Loadout.catalog.ForSlot(PartSlot.Armor);
            int sum = 0;
            for (int i = 1; i <= tier && i < tiers.Count; i++) sum += tiers[i].price;
            return Mathf.Max(1, Mathf.CeilToInt(sum * (1f - Fraction)));
        }
    }

    void Awake() { entity = GetComponent<TruckEntity>(); }

    void Start()
    {
        if (entity.Damage != null) entity.Damage.Hit += OnHit;
        if (entity.Loadout != null) entity.Loadout.Changed += MarkDirty;
        dirty = true;
    }

    void OnDestroy()
    {
        if (entity == null) return;
        if (entity.Damage != null) entity.Damage.Hit -= OnHit;
        if (entity.Loadout != null) entity.Loadout.Changed -= MarkDirty;
    }

    void MarkDirty() => dirty = true;

    void OnHit(TruckDamage.Zone zone, Vector3 point, float damage)
    {
        lastHit = transform.InverseTransformPoint(point);
        lastHitTime = Time.time;
    }

    // Called by TruckHealth for every hit: returns the damage after the plates, wears them.
    public float Absorb(float amount, int sourceId)
    {
        if (amount <= 0f || sourceId == 0) return amount;   // venom and other damage over time go past the plates
        var lo = Loadout;
        if (lo == null || lo.Previewing) return amount;
        int tier = CommittedTier;
        float hits = Hits;
        if (tier <= 0 || hits <= 0f) return amount;
        hits -= HitCost(amount);
        entity.State.armorHits = Mathf.Max(0f, hits);
        float left = amount * (1f - ReductionOfTier(tier));
        if (hits <= 0f) Break();
        else { dirty = true; animateNext = true; }
        return left;
    }

    // The last plate is gone: the armor part is lost.
    void Break()
    {
        entity.State.armorHits = 0f;
        ArmorKit.Sync(pieces, shownTier, 0f, RecentHit(), transform, entity.Velocity, true);
        var lo = Loadout;
        var none = lo.catalog.GetDefault(PartSlot.Armor);
        if (none != null) lo.Install(none);
        var game = GameManager.Instance;
        if (game != null && game.ui != null && entity == game.localTruck)
            game.ui.ShowToast(SovietUI.Rich.Bad("Броня разбита!") + " Плиты отвалились — новые в гараже");
    }

    // New plates: a purchase or "Заменить плиты".
    public void Refill()
    {
        entity.State.armorHits = MaxHits;
        dirty = true;
        animateNext = false;
    }

    Vector3? RecentHit() => Time.time - lastHitTime < 0.5f ? lastHit : (Vector3?)null;

    void LateUpdate()
    {
        if (!dirty || entity == null) return;
        dirty = false;
        var lo = Loadout;
        if (lo == null || lo.catalog == null || entity.Chassis == null) return;
        string chassis = entity.Chassis.Current;
        if (string.IsNullOrEmpty(chassis)) return;
        if (chassis != kitChassis) Rebuild(chassis);

        var shownPart = lo.Get(PartSlot.Armor);
        int tier = TierOf(shownPart);
        // A previewed tier shows new plates; the bought one shows what is left of them.
        float fraction = lo.Previewing && shownPart != lo.CommittedPart(PartSlot.Armor) ? 1f : (tier > 0 ? Fraction : 0f);
        if (tier > 0 && fraction <= 0f && !lo.Previewing) fraction = 1f;   // just bought / restored with no count
        bool animate = animateNext && tier == shownTier && !lo.Previewing;
        animateNext = false;
        ArmorKit.Sync(pieces, tier, fraction, RecentHit(), transform, entity.Velocity, animate);
        shownTier = tier;
    }

    void Rebuild(string chassis)
    {
        if (kitRoot != null) Destroy(kitRoot.gameObject);
        pieces = new List<ArmorKit.Piece>();
        kitChassis = chassis;
        shownTier = -1;
        TruckChassis.Variant variant = null;
        foreach (var v in entity.Chassis.variants) if (v.id == chassis) variant = v;
        if (variant == null) return;
        kitRoot = new GameObject("ArmorKit_" + chassis).transform;
        kitRoot.SetParent(transform, false);
        var b = new ArmorKit.Builder(kitRoot, transform);
        BuildTruckKit(b, variant, transform);
        pieces = b.pieces;
        foreach (var p in pieces) p.go.SetActive(false);
    }

    // ---------- The kit ----------

    struct Box3
    {
        public Vector3 c, s;
        public float X0 => c.x - s.x * 0.5f; public float X1 => c.x + s.x * 0.5f;
        public float Y0 => c.y - s.y * 0.5f; public float Y1 => c.y + s.y * 0.5f;
        public float Z0 => c.z - s.z * 0.5f; public float Z1 => c.z + s.z * 0.5f;
    }

    static bool FindBox(TruckChassis.Variant v, Transform root, string name, out Box3 box)
    {
        box = default;
        if (v.collidersRoot == null) return false;
        foreach (var col in v.collidersRoot.GetComponentsInChildren<BoxCollider>(true))
        {
            if (col.name != name) continue;
            box.c = root.InverseTransformPoint(col.transform.TransformPoint(col.center));
            box.s = Vector3.Scale(col.size, col.transform.lossyScale);
            return true;
        }
        return false;
    }

    // Builds every tier's plates for a chassis (owner space = the truck root). Public so the scene tools / eval can
    // render it in edit mode.
    public static void BuildTruckKit(ArmorKit.Builder b, TruckChassis.Variant v, Transform root)
    {
        var prof = BodyProfile.Of(v, root);
        var spec = TruckSpecs.Get(v.id);
        if (!FindBox(v, root, "Cab", out var cab)) { cab.c = new Vector3(0f, spec.cabRoof * 0.6f, (spec.cabRear + spec.windshield) * 0.5f); cab.s = new Vector3(spec.halfWidth * 1.8f, spec.cabRoof * 0.7f, spec.windshield - spec.cabRear); }
        bool hasHood = FindBox(v, root, "Hood", out var hood) && hood.s.z > 0.3f;
        bool hasBed = FindBox(v, root, "BedFloor", out var bed) & FindBox(v, root, "BedSideR", out var bedSide) & FindBox(v, root, "BedTail", out var tail);
        float cabH = cab.Y1 - cab.Y0;
        var rnd = new System.Random(v.id.GetHashCode());

        // ---- Tier 1: welded scrap on the doors and the radiator ----
        float dy0 = cab.Y0 + 0.25f, dy1 = cab.Y0 + cabH * 0.52f;
        float dz0 = cab.Z0 + 0.1f, dz1 = cab.Z1 - 0.1f;
        foreach (int side in new[] { -1, 1 })
        {
            float x = prof.X(dy0, dy1, dz0, dz1, cab.s.x * 0.5f) + 0.012f;
            float w = dz1 - dz0, h = dy1 - dy0;
            b.Begin(side < 0 ? "Door_L" : "Door_R", 1, new Vector3(side * x, (dy0 + dy1) * 0.5f, (dz0 + dz1) * 0.5f), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.4f, 0f));
            b.Plate(w, h, 0.03f, ArmorKit.Scrap, 5);
            b.Patch(-w * 0.18f, h * 0.08f, w * 0.42f, h * 0.45f, 0.03f, ArmorKit.ScrapB, (float)(rnd.NextDouble() * 8 - 4));
            b.Patch(w * 0.24f, -h * 0.15f, w * 0.3f, h * 0.35f, 0.03f, ArmorKit.Scrap * 0.92f, (float)(rnd.NextDouble() * 8 - 4));
            b.Box(new Vector3(w * 0.5f - 0.04f, 0f, 0.04f), new Vector3(0.03f, h * 0.9f, 0.025f), ArmorKit.Weld);   // hinge-side seam
            b.End();
        }
        {
            float gy0, gy1, gx, zFace;
            if (hasHood)
            {
                gy0 = hood.Y0 + 0.15f; gy1 = hood.Y1 - 0.06f; gx = hood.s.x * 0.32f;
                zFace = prof.Z(-gx, gx, gy0, gy1, hood.Z1) + 0.015f;
            }
            else
            {
                gy0 = cab.Y0 + 0.12f; gy1 = cab.Y0 + cabH * 0.36f; gx = cab.s.x * 0.38f;
                zFace = prof.Z(-gx, gx, gy0, gy1, cab.Z1) + 0.015f;
            }
            float h = gy1 - gy0;
            b.Begin("Grille", 1, new Vector3(0f, (gy0 + gy1) * 0.5f, zFace), Quaternion.identity, new Vector3(0f, 0.5f, 1f));
            b.Plate(gx * 2f, h, 0.03f, ArmorKit.Scrap, 4);
            int slots = Mathf.Clamp(Mathf.RoundToInt(h / 0.11f), 3, 6);
            for (int i = 0; i < slots; i++)
            {
                float y = -h * 0.5f + h * (i + 0.5f + 0.0f) / slots;
                b.Box(new Vector3(0f, y, 0.032f), new Vector3(gx * 1.5f, 0.035f, 0.01f), ArmorKit.Slit);
                b.Box(new Vector3(0f, y + 0.03f, 0.05f), new Vector3(gx * 1.55f, 0.018f, 0.05f), ArmorKit.ScrapB, new Vector3(30f, 0f, 0f));
            }
            b.End();
        }

        // ---- Tier 2: windshield shutters, hood plate, side window grilles ----
        {
            float wy0 = cab.Y1 - cabH * 0.38f, wy1 = cab.Y1 - 0.1f;
            float halfW = cab.s.x * 0.42f;
            // Only the cab itself (a hood or a cab-over's bumper would pull the shutters forward).
            float zFace = prof.Z(-cab.s.x * 0.3f, cab.s.x * 0.3f, wy0 + 0.1f, wy1, cab.Z1, 0.6f, cab.Z0, cab.Z1 + 0.1f) + 0.06f;
            float h = wy1 - wy0;
            foreach (int side in new[] { -1, 1 })
            {
                b.Begin(side < 0 ? "Shutter_L" : "Shutter_R", 2, new Vector3(side * cab.s.x * 0.215f, (wy0 + wy1) * 0.5f, zFace), Quaternion.Euler(-10f, 0f, 0f), new Vector3(side * 0.4f, 0.6f, 1f));
                b.Plate(halfW, h, 0.035f, ArmorKit.Olive, 3);
                b.Box(new Vector3(0f, h * 0.12f, 0.037f), new Vector3(halfW * 0.62f, 0.045f, 0.012f), ArmorKit.Slit);          // vision slit
                b.Box(new Vector3(0f, h * 0.12f + 0.045f, 0.055f), new Vector3(halfW * 0.7f, 0.02f, 0.05f), ArmorKit.OliveDark); // brow over it
                b.Box(new Vector3(0f, h * 0.5f + 0.015f, -0.01f), new Vector3(halfW * 0.9f, 0.04f, 0.05f), ArmorKit.Steel);    // hinge bar
                b.End();
            }
        }
        if (hasHood)
        {
            float hz0 = hood.Z0 + 0.1f, hz1 = hood.Z1 - 0.15f;
            float y = prof.Y(-0.4f, 0.4f, hz0, hz1, hood.Y1) + 0.008f;
            // As wide as the hood top itself (the GAZ-AA's is much narrower than its fenders).
            float top = prof.X(y - 0.1f, y + 0.05f, hz0, hz1, hood.s.x * 0.5f, 0.85f);
            float w = Mathf.Min(hood.s.x * 0.62f, top * 1.7f), l = hz1 - hz0;
            b.Begin("HoodPlate", 2, new Vector3(0f, y, (hz0 + hz1) * 0.5f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0f, 1f, 0.3f));
            b.Plate(w, l, 0.025f, ArmorKit.Olive, 4);
            b.Box(new Vector3(0f, 0f, 0.04f), new Vector3(0.08f, l * 0.92f, 0.03f), ArmorKit.OliveDark);   // centre rib
            b.End();
        }
        {
            float gy0 = cab.Y0 + cabH * 0.56f, gy1 = cab.Y1 - 0.15f;
            float gz0 = dz0 + 0.08f, gz1 = Mathf.Lerp(dz0, dz1, 0.7f);
            foreach (int side in new[] { -1, 1 })
            {
                float x = prof.X(gy0, gy1, gz0, gz1, cab.s.x * 0.5f) + 0.03f;
                float w = gz1 - gz0, h = gy1 - gy0;
                b.Begin(side < 0 ? "WinGrille_L" : "WinGrille_R", 2, new Vector3(side * x, (gy0 + gy1) * 0.5f, (gz0 + gz1) * 0.5f), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.3f, 0f));
                b.Box(new Vector3(0f, h * 0.5f, 0f), new Vector3(w, 0.04f, 0.03f), ArmorKit.Steel);
                b.Box(new Vector3(0f, -h * 0.5f, 0f), new Vector3(w, 0.04f, 0.03f), ArmorKit.Steel);
                b.Box(new Vector3(-w * 0.5f, 0f, 0f), new Vector3(0.04f, h, 0.03f), ArmorKit.Steel);
                b.Box(new Vector3(w * 0.5f, 0f, 0f), new Vector3(0.04f, h, 0.03f), ArmorKit.Steel);
                for (int i = 1; i <= 4; i++)
                    b.Box(new Vector3(-w * 0.5f + w * i / 5f, 0f, 0.01f), new Vector3(0.022f, h, 0.022f), ArmorKit.Steel);
                b.End();
            }
        }

        // ---- Tier 3: high bed sides, tail plate, roof plate ----
        if (hasBed)
        {
            float sx = Mathf.Abs(bedSide.c.x) + bedSide.s.x * 0.5f + 0.008f;
            float y0 = bedSide.Y0 - 0.05f, y1 = bedSide.Y1 + 0.5f, h = y1 - y0;
            float z0 = bed.Z0 + 0.08f, z1 = bed.Z1 - 0.08f, half = (z1 - z0) * 0.5f;
            foreach (int side in new[] { -1, 1 })
                for (int k = 0; k < 2; k++)
                {
                    float zc = z0 + half * (k + 0.5f);
                    b.Begin($"BedSide_{(side < 0 ? "L" : "R")}{k}", 3, new Vector3(side * sx, (y0 + y1) * 0.5f, zc), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.4f, 0f));
                    float w = half - 0.03f;
                    b.Plate(w, h, 0.035f, ArmorKit.Olive, 5);
                    for (int i = 0; i < 3; i++)
                        b.Box(new Vector3(-w * 0.5f + w * (i + 0.5f) / 3f, 0f, 0.055f), new Vector3(0.05f, h * 0.94f, 0.04f), ArmorKit.OliveDark);
                    b.Box(new Vector3(0f, h * 0.5f, 0.02f), new Vector3(w, 0.03f, 0.08f), ArmorKit.OliveDark);   // top lip
                    b.End();
                }
            {
                float w = bed.s.x * 0.94f, ty0 = tail.Y0 - 0.05f, ty1 = tail.Y1 + 0.45f, th = ty1 - ty0;
                b.Begin("TailPlate", 3, new Vector3(0f, (ty0 + ty1) * 0.5f, tail.Z0 - 0.008f), Quaternion.Euler(0f, 180f, 0f), new Vector3(0f, 0.4f, -1f));
                b.Plate(w, th, 0.035f, ArmorKit.Olive, 6);
                b.Box(new Vector3(0f, th * 0.15f, 0.037f), new Vector3(w * 0.5f, 0.04f, 0.012f), ArmorKit.Slit);   // firing slit
                b.Box(new Vector3(-w * 0.25f, 0f, 0.055f), new Vector3(0.05f, th * 0.9f, 0.04f), ArmorKit.OliveDark);
                b.Box(new Vector3(w * 0.25f, 0f, 0.055f), new Vector3(0.05f, th * 0.9f, 0.04f), ArmorKit.OliveDark);
                b.End();
            }
        }
        {
            float rz0 = cab.Z0 + 0.12f, rz1 = cab.Z1 - 0.12f;
            float y = Mathf.Min(prof.Y(-0.5f, 0.5f, rz0, rz1, cab.Y1, 0.8f), cab.Y1 + 0.03f) + 0.008f;   // roof lamps / horns stick out
            float w = cab.s.x * 0.74f, l = rz1 - rz0;
            b.Begin("RoofPlate", 3, new Vector3(0f, y, (rz0 + rz1) * 0.5f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(0f, 1f, 0f));
            b.Plate(w, l, 0.025f, ArmorKit.Olive, 4);
            b.Box(new Vector3(-w * 0.35f, 0f, 0.05f), new Vector3(0.04f, 0.1f, 0.06f), ArmorKit.Steel);   // lifting eyes
            b.Box(new Vector3(w * 0.35f, 0f, 0.05f), new Vector3(0.04f, 0.1f, 0.06f), ArmorKit.Steel);
            b.End();
        }

        // ---- Tier 4: wheel skirts, front glacis, slat cages on the bed ----
        var wheels = new List<(Vector3 pos, float r, bool steer)>();
        for (int i = 0; i < v.wheelMeshes.Length; i++)
        {
            var m = v.wheelMeshes[i];
            if (m == null) continue;
            float r = i < v.colliderRadius.Length ? v.colliderRadius[i] : 0.45f;
            wheels.Add((root.InverseTransformPoint(m.position), r, i < 2));
        }
        foreach (var e in v.extras)
            if (e != null && e.mesh != null)
                wheels.Add((root.InverseTransformPoint(e.mesh.position), e.source >= 0 && e.source < v.colliderRadius.Length ? v.colliderRadius[e.source] : 0.45f, e.source < 2));
        // Steering wheels are left open (a skirt would have to stand far out to clear them at full lock, and it
        // looked like a loose board beside the wheel). The driven wheels under the bed get one skirt per side hung
        // from the bed floor with arms, so it is visibly fixed to the truck.
        wheels.RemoveAll(wh => wh.steer);
        if (hasBed && wheels.Count > 0)
        {
            float bedOuter = Mathf.Abs(bedSide.c.x) + bedSide.s.x * 0.5f;
            foreach (int side in new[] { -1, 1 })
            {
                float zMin = float.MaxValue, zMax = float.MinValue, rMax = 0f, xMax = 0f, yLow = float.MaxValue;
                int count = 0;
                foreach (var wh in wheels)
                {
                    if ((wh.pos.x < 0f ? -1 : 1) != side) continue;
                    count++;
                    zMin = Mathf.Min(zMin, wh.pos.z - wh.r); zMax = Mathf.Max(zMax, wh.pos.z + wh.r);
                    rMax = Mathf.Max(rMax, wh.r); xMax = Mathf.Max(xMax, Mathf.Abs(wh.pos.x));
                    yLow = Mathf.Min(yLow, wh.pos.y);
                }
                if (count == 0) continue;
                zMin -= 0.12f; zMax += 0.12f;
                float y1 = bed.Y0 + 0.02f, y0 = yLow + rMax * 0.1f;
                if (y1 - y0 < 0.3f) y0 = y1 - 0.3f;
                float x = Mathf.Max(bedOuter - 0.02f, xMax + 0.22f);
                float w = zMax - zMin, h = y1 - y0, reach = x - (bedOuter - 0.25f);
                b.Begin($"Skirt_{(side < 0 ? "L" : "R")}", 4, new Vector3(side * x, (y0 + y1) * 0.5f, (zMin + zMax) * 0.5f), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.3f, 0f));
                b.Plate(w, h, 0.03f, ArmorKit.OliveDark, Mathf.Clamp(Mathf.RoundToInt(w / 0.35f), 3, 9));
                b.Box(new Vector3(0f, -h * 0.5f - 0.07f, 0.01f), new Vector3(w * 0.96f, 0.14f, 0.015f), ArmorKit.Slit);   // rubber flap
                b.Box(new Vector3(0f, h * 0.5f - 0.03f, -0.03f), new Vector3(w, 0.06f, 0.06f), ArmorKit.Steel);          // top angle iron
                int arms = Mathf.Max(2, Mathf.RoundToInt(w / 1.1f) + 1);
                for (int i = 0; i < arms; i++)
                {
                    float ax = -w * 0.5f + 0.1f + (w - 0.2f) * i / (arms - 1);
                    b.Box(new Vector3(ax, h * 0.5f - 0.03f, -reach * 0.5f), new Vector3(0.06f, 0.06f, reach), ArmorKit.Steel);   // arm under the bed
                    b.Box(new Vector3(ax, h * 0.5f - 0.2f, -0.12f), new Vector3(0.04f, 0.04f, 0.36f), ArmorKit.Steel, new Vector3(50f, 0f, 0f));   // brace
                }
                b.End();
            }
            wheels.Clear();
        }
        foreach (var wh in wheels)
        {
            int side = wh.pos.x < 0f ? -1 : 1;
            float r = wh.r, top = wh.pos.y + r;
            float y0 = wh.pos.y + r * 0.1f, y1 = top + 0.14f;
            float z0 = wh.pos.z - r * 1.08f, z1 = wh.pos.z + r * 1.08f;
            float x = Mathf.Max(prof.X(y0, y1, z0, z1, Mathf.Abs(wh.pos.x)) + 0.02f, Mathf.Abs(wh.pos.x) + (wh.steer ? 0.3f : 0.22f));
            float w = z1 - z0, h = y1 - y0;
            b.Begin($"Skirt_{(side < 0 ? "L" : "R")}{wh.pos.z:0.0}", 4, new Vector3(side * x, (y0 + y1) * 0.5f, wh.pos.z), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.3f, 0f));
            b.Plate(w, h, 0.03f, ArmorKit.OliveDark, 4);
            b.Box(new Vector3(0f, -h * 0.5f - 0.07f, 0.01f), new Vector3(w * 0.96f, 0.14f, 0.015f), ArmorKit.Slit);   // rubber flap
            b.End();
        }
        {
            float halfW = (hasHood ? hood.s.x : cab.s.x) * 0.44f;
            float zf = prof.Z(-halfW, halfW, 0.35f, 0.95f, spec.zFront) + 0.12f;
            b.Begin("Glacis", 4, new Vector3(0f, 0.62f, zf), Quaternion.Euler(-35f, 0f, 0f), new Vector3(0f, 0.3f, 1f));
            b.Plate(halfW * 2f, 0.5f, 0.04f, ArmorKit.OliveDark, 5);
            for (int i = -1; i <= 1; i++)
                b.Box(new Vector3(i * halfW * 0.6f, 0f, 0.06f), new Vector3(0.06f, 0.46f, 0.05f), ArmorKit.Steel);
            b.Box(new Vector3(0f, 0.25f, -0.12f), new Vector3(halfW * 1.6f, 0.05f, 0.22f), ArmorKit.Steel, new Vector3(35f, 0f, 0f));   // strut to the bumper
            b.End();
        }
        if (hasBed)
        {
            float sx = Mathf.Abs(bedSide.c.x) + bedSide.s.x * 0.5f + 0.2f;
            float y0 = bedSide.Y0 + 0.05f, y1 = bedSide.Y1 + 0.42f;
            float z0 = bed.Z0 + 0.2f, z1 = bed.Z1 - 0.2f, l = z1 - z0;
            foreach (int side in new[] { -1, 1 })
            {
                b.Begin(side < 0 ? "Slats_L" : "Slats_R", 4, new Vector3(side * sx, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), Quaternion.Euler(0f, 90f * side, 0f), new Vector3(side, 0.5f, 0f));
                float h = y1 - y0;
                for (int i = 0; i < 4; i++)
                    b.Box(new Vector3(0f, -h * 0.5f + h * i / 3f, 0f), new Vector3(l, 0.035f, 0.035f), ArmorKit.Steel);
                int posts = Mathf.Max(3, Mathf.RoundToInt(l / 0.9f));
                for (int i = 0; i < posts; i++)
                {
                    float x = -l * 0.5f + l * i / (posts - 1);
                    b.Box(new Vector3(x, 0f, 0f), new Vector3(0.04f, h, 0.04f), ArmorKit.Steel);
                    b.Box(new Vector3(x, -h * 0.25f, -0.1f), new Vector3(0.03f, 0.03f, 0.2f), ArmorKit.Steel);   // standoff to the plate
                }
                b.End();
            }
        }
    }
}

// Where the truck's body surface is, from its body mesh (truck-root space): the plates sit on it on every chassis.
// Percentiles (not maxima) so a mirror or a lamp does not push a plate off the body.
public class BodyProfile
{
    static readonly Dictionary<string, BodyProfile> cache = new Dictionary<string, BodyProfile>();
    Vector3[] verts = new Vector3[0];
    readonly List<float> tmp = new List<float>();

    public static BodyProfile Of(TruckChassis.Variant v, Transform root)
    {
        if (cache.TryGetValue(v.id, out var p) && p.verts.Length > 0) return p;
        p = new BodyProfile();
        var list = new List<Vector3>();
        if (v.model != null)
            foreach (var mf in v.model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                if (!mf.name.EndsWith("_Body") && !mf.name.EndsWith("_Glass")) continue;
                foreach (var vert in mf.sharedMesh.vertices) list.Add(root.InverseTransformPoint(mf.transform.TransformPoint(vert)));
            }
        p.verts = list.ToArray();
        cache[v.id] = p;
        return p;
    }

    float Pick(float fallback, float q)
    {
        if (tmp.Count < 4) return fallback;
        tmp.Sort();
        return tmp[Mathf.Clamp(Mathf.RoundToInt((tmp.Count - 1) * q), 0, tmp.Count - 1)];
    }

    // Outer |x| of the body in a y/z window.
    public float X(float y0, float y1, float z0, float z1, float fallback, float q = 0.93f)
    {
        tmp.Clear();
        foreach (var p in verts) if (p.y >= y0 && p.y <= y1 && p.z >= z0 && p.z <= z1) tmp.Add(Mathf.Abs(p.x));
        return Pick(fallback, q);
    }

    // Top of the body in an x/z window.
    public float Y(float x0, float x1, float z0, float z1, float fallback, float q = 0.93f)
    {
        tmp.Clear();
        foreach (var p in verts) if (p.x >= x0 && p.x <= x1 && p.z >= z0 && p.z <= z1) tmp.Add(p.y);
        return Pick(fallback, q);
    }

    // Front face of the body in an x/y window.
    public float Z(float x0, float x1, float y0, float y1, float fallback, float q = 0.95f, float zMin = float.MinValue, float zMax = float.MaxValue)
    {
        tmp.Clear();
        foreach (var p in verts) if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1 && p.z >= zMin && p.z <= zMax) tmp.Add(p.z);
        return Pick(fallback, q);
    }
}
