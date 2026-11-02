using System.Collections.Generic;
using UnityEngine;

// Phase 5: outposts. A POI the ants do not hold (and that is not razed) can be fortified for bio at its
// checkpoint (or centre): sandbags, a lamp and one gun tower (a second one from the base window). Services
// around it: weak repair (up to 70% HP), refuelling and an ammo-only garage (E). No fast travel, no saving.
// Ants send raids at outposts (Director budget); a raid sitting on the outpost wears it down, and an
// overrun outpost is lost (the POI turns back to cleared and can be rebuilt cheaper).
public partial class TownSystem
{
    const float OutpostReach = 14f;         // E distance to the outpost spot
    const float ServiceRadius = 26f;
    const float RepairCap = 0.7f;
    const float RepairPerSecond = 0.015f;   // share of max HP
    const float RefuelPerSecond = 4f;       // litres
    const float DrainRadius = 22f;
    const float DrainPerAnt = 1.5f;         // HP/s (play test: 3 lost a 1200 HP outpost to 14 ants in ~30 s)
    const float OutpostRegen = 5f;
    const float AbstractKillRange = 40f;    // off-screen groups get shot only this close (play test: at 70 m a raid died before reaching the drain ring)
    const float AbstractKillPeriod = 6f;    // a tower kills one far-away (not materialized) ant this often

    public static int BuildCost(bool rebuild) => Balance.Price(rebuild ? 400 : 800);
    public static int UpgradeCost => Balance.Price(600);
    public static float OutpostMaxHp(Site st) => 1200f + 600f * Mathf.Max(0, st.s.outpostTier - 1);

    readonly List<(Raid raid, Site site)> outpostRaids = new List<(Raid, Site)>();
    readonly Dictionary<int, float> nextRaidAt = new Dictionary<int, float>();
    readonly Dictionary<int, float> abstractKillAt = new Dictionary<int, float>();
    readonly List<AntManager.Ant> antHits = new List<AntManager.Ant>();

    void BeginOutposts()
    {
        outpostRaids.Clear();
        nextRaidAt.Clear();
        foreach (var st in sites)
        {
            PoiBuilding gate = null;
            foreach (var b in st.buildings) if (b != null && b.Spec.role == PoiRole.Checkpoint) { gate = b; break; }
            Vector3 p = gate != null ? gate.transform.position + gate.transform.forward * (gate.Spec.depth * 0.5f + 16f) : st.center;
            p.y = PoiSystem.Height(new Vector2(p.x, p.z));
            st.outpostSpot = p;
            if (st.Owner == TownOwner.Outpost) MakeOutpostObjects(st);
        }
    }

    bool CanBuildOutpost(Site st) => st.poi.kind != PoiKind.Village && !st.Razed && (st.Owner == TownOwner.Neutral || st.Owner == TownOwner.Cleared);

    Site OutpostSiteNear(Vector3 p, float reach)
    {
        foreach (var st in sites)
            if (st.poi.kind != PoiKind.Village && Flat(st.outpostSpot - p) < reach) return st;
        return null;
    }

    string OutpostHint(Vector3 p)
    {
        var st = OutpostSiteNear(p, ServiceRadius);
        if (st == null) return null;
        if (st.Owner == TownOwner.Outpost)
        {
            string hp = $"застава {st.s.outpostHp / OutpostMaxHp(st):P0}";
            return Flat(st.outpostSpot - p) < OutpostReach
                ? SovietUI.Rich.Hi("E") + $" — боеприпасы ({hp}; ремонт до 70%, заправка)"
                : SovietUI.Rich.Ok($"Застава: ремонт до 70%, заправка ({hp})");
        }
        if (Flat(st.outpostSpot - p) > OutpostReach) return null;
        if (st.Owner == TownOwner.Infested) return SovietUI.Rich.Bad("Здесь муравьи — заставу не поставить, пока они тут");
        if (st.Razed) return SovietUI.Rich.Mute("Одни руины — заставу здесь не поставить");
        int cost = BuildCost(st.s.outpostLost);
        string what = st.s.outpostLost ? "восстановить заставу" : "построить заставу";
        return game.baseController.Storage >= cost
            ? SovietUI.Rich.Hi("E") + $" — {what}: {cost} био со склада базы"
            : SovietUI.Rich.Bad($"Застава: {cost} био, на складе {game.baseController.Storage}");
    }

    bool TryOutpost(TruckEntity truck, Vector3 p)
    {
        var st = OutpostSiteNear(p, OutpostReach);
        if (st == null) return false;
        if (st.Owner == TownOwner.Outpost)
        {
            if (game.garage != null) game.garage.OpenAmmoShop();
            return true;
        }
        if (!CanBuildOutpost(st)) return false;
        if (!game.baseController.TrySpend(BuildCost(st.s.outpostLost))) { Toast("Не хватает био на складе базы"); return true; }
        BuildOutpost(st, true);
        return true;
    }

    void BuildOutpost(Site st, bool paid)
    {
        st.s.owner = (int)TownOwner.Outpost;
        st.s.outpostTier = Mathf.Max(1, st.s.outpostTier);
        st.s.outpostLost = false;
        st.s.outpostHp = OutpostMaxHp(st);
        SyncInfestation(st);
        MakeOutpostObjects(st);
        nextRaidAt[st.index] = Now + Random.Range(300f, 480f);
        Sfx.Play2D(Sfx.Id.Unload, 0.8f);
        Toast($"Застава в {st.Name} построена: ремонт, заправка, боеприпасы");
        OnOutpostBuilt(st);
        if (paid) game.Save();
    }

    // Debug (F1 POI group): free outpost / instant loss / instant raid.
    public void DebugBuildOutpost(int site)
    {
        if (site < 0 || site >= sites.Count || sites[site].Owner == TownOwner.Outpost) return;
        BuildOutpost(sites[site], false);
    }

    public void DebugLoseOutpost(int site)
    {
        if (site < 0 || site >= sites.Count || sites[site].Owner != TownOwner.Outpost) return;
        sites[site].s.outpostHp = 0f;
    }

    public void DebugRaidOutpost(int site)
    {
        if (site < 0 || site >= sites.Count || sites[site].Owner != TownOwner.Outpost) return;
        nextRaidAt[site] = Now;
    }

    public bool TryUpgradeOutpost(int site)
    {
        if (site < 0 || site >= sites.Count) return false;
        var st = sites[site];
        if (st.Owner != TownOwner.Outpost || st.s.outpostTier >= 2) return false;
        if (!game.baseController.TrySpend(UpgradeCost)) return false;
        st.s.outpostTier = 2;
        st.s.outpostHp += 600f;
        MakeOutpostObjects(st);
        game.Save();
        return true;
    }

    void MakeOutpostObjects(Site st)
    {
        if (st.outpostRoot != null) Destroy(st.outpostRoot);
        st.towers.Clear();
        float yaw = 0f;
        Vector3 toCenter = st.center - st.outpostSpot; toCenter.y = 0f;
        if (toCenter.sqrMagnitude > 1f) yaw = Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg;
        st.outpostRoot = TownProps.Outpost(transform, st.outpostSpot, yaw);
        for (int i = 0; i < Mathf.Max(1, st.s.outpostTier); i++)
        {
            var turret = TownProps.Tower(st.outpostRoot.transform, new Vector3(i == 0 ? 6f : -6f, 0f, 5f), out var muzzle);
            var t = turret.gameObject.AddComponent<OutpostTower>();
            t.Init(this, st, muzzle);
            st.towers.Add(t);
        }
        if (st.s.outpostHp <= 0f) st.s.outpostHp = OutpostMaxHp(st);
    }

    public void LoseOutpost(Site st, string why)
    {
        if (st.outpostRoot != null)
        {
            NukeFx.SpawnPuff(st.outpostSpot + Vector3.up, Vector3.up * 3f, 3f, 12f, 2.5f, new Color(0.5f, 0.45f, 0.4f, 0.9f), new Color(0.2f, 0.2f, 0.2f, 0f), 1f, 1f);
            Destroy(st.outpostRoot);
        }
        st.outpostRoot = null;
        st.towers.Clear();
        st.s.owner = (int)TownOwner.Cleared;
        st.s.outpostLost = true;
        st.s.outpostHp = 0f;
        st.s.outpostTier = 0;
        st.s.clearedAt = Now;
        Toast($"Застава в {st.Name} потеряна: {why}");
        OnOutpostLost(st);
    }

    void TickOutposts(float dt)
    {
        var anthills = game.anthills;
        for (int i = outpostRaids.Count - 1; i >= 0; i--)
        {
            var (r, st) = outpostRaids[i];
            if (r == null || r.removed || st.Owner != TownOwner.Outpost) { outpostRaids.RemoveAt(i); continue; }
            if (r.state == RaidState.Roam) r.waypoint = st.outpostSpot + new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
        }
        foreach (var st in sites)
        {
            if (st.Owner != TownOwner.Outpost) continue;
            // Wear: ants on the outpost (materialized ones counted one by one, far groups by their numbers).
            int pressure = 0;
            if (game.ants != null)
            {
                antHits.Clear();
                game.ants.QueryRadius(st.outpostSpot, DrainRadius, antHits);
                foreach (var a in antHits) if (a.alive) pressure++;
            }
            if (anthills != null)
                foreach (var r in anthills.Raids)
                    if (r != null && !r.removed && r.Materialized == 0 && Flat(r.position - st.outpostSpot) < DrainRadius) pressure += r.Population;
            float max = OutpostMaxHp(st);
            if (pressure > 0)
            {
                st.s.outpostHp -= pressure * DrainPerAnt * dt;
                st.outpostHurtAt = Now;
                if (st.s.outpostHp <= 0f) { LoseOutpost(st, "муравьи прорвались"); continue; }
            }
            else st.s.outpostHp = Mathf.Min(max, st.s.outpostHp + OutpostRegen * dt);

            // Towers against groups that are not on screen (no ants to shoot at): one ant every few seconds.
            if (anthills != null && (!abstractKillAt.TryGetValue(st.index, out float k) || Now >= k))
            {
                abstractKillAt[st.index] = Now + AbstractKillPeriod / Mathf.Max(1, st.towers.Count);
                foreach (var r in anthills.Raids)
                {
                    if (r == null || r.removed || r.Materialized > 0 || r.Population <= 0 || Flat(r.position - st.outpostSpot) > AbstractKillRange) continue;
                    int role = r.Soldiers > 0 ? (int)AntRoleType.Soldier : (int)AntRoleType.Worker;
                    r.counts[role]--;
                    break;
                }
            }

            // Raids on the outpost.
            if (anthills != null)
            {
                if (!nextRaidAt.TryGetValue(st.index, out float at)) nextRaidAt[st.index] = at = Now + Random.Range(300f, 480f);
                if (Now >= at)
                {
                    nextRaidAt[st.index] = Now + Random.Range(360f, 600f);
                    var r = anthills.LaunchRaidAt(st.outpostSpot, 2200f);
                    if (r != null)
                    {
                        outpostRaids.Add((r, st));
                        if (st.Revealed) Toast($"Муравьи идут на заставу в {st.Name}");
                    }
                }
            }
        }
    }

    // Repair and fuel next to an outpost (every frame, smooth).
    void UpdateOutpostServices(float dt)
    {
        var truck = Truck;
        if (truck == null || !truck.IsAlive || dt <= 0f) return;
        Vector3 p = truck.transform.position;
        foreach (var st in sites)
        {
            if (st.Owner != TownOwner.Outpost || Flat(st.outpostSpot - p) > ServiceRadius) continue;
            var h = truck.Health;
            if (h.Current < h.Max * RepairCap) h.Heal(Mathf.Min(h.Max * RepairPerSecond * dt, h.Max * RepairCap - h.Current));
            if (truck.Fuel != null) truck.Fuel.Add(RefuelPerSecond * dt);
            return;
        }
    }

    // GarageUI keeps the ammo-only garage open while the truck stands at an outpost.
    public static bool AtOutpost(Vector3 p)
    {
        var t = Instance;
        if (t == null) return false;
        foreach (var st in t.sites)
            if (st.Owner == TownOwner.Outpost && Flat(st.outpostSpot - p) < ServiceRadius) return true;
        return false;
    }
}

// An outpost's gun: shoots the nearest materialized ant in range.
public class OutpostTower : MonoBehaviour
{
    const float Range = 70f;
    const float Period = 0.4f;
    const float Damage = 12f;     // ~30 DPS: holds off a few ants, not a raid

    TownSystem towns;
    TownSystem.Site site;
    Transform muzzle;
    LineRenderer tracer;
    float timer, tracerOff;
    readonly System.Collections.Generic.List<AntManager.Ant> hits = new System.Collections.Generic.List<AntManager.Ant>();

    public void Init(TownSystem towns, TownSystem.Site site, Transform muzzle)
    {
        this.towns = towns;
        this.site = site;
        this.muzzle = muzzle;
        tracer = gameObject.AddComponent<LineRenderer>();
        tracer.positionCount = 2;
        tracer.startWidth = tracer.endWidth = 0.08f;
        tracer.sharedMaterial = PoiMaterials.Get("Mat_Town_Tracer", new Color(1f, 0.85f, 0.4f), 0.9f);
        tracer.enabled = false;
    }

    void Update()
    {
        if (tracer.enabled && Time.time > tracerOff) tracer.enabled = false;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Period;
        var gm = GameManager.Instance;
        if (gm == null || gm.ants == null) return;
        hits.Clear();
        gm.ants.QueryRadius(transform.position, Range, hits);
        AntManager.Ant best = null;
        float bd = float.MaxValue;
        foreach (var a in hits)
        {
            if (!a.alive) continue;
            float d = (a.position - transform.position).sqrMagnitude;
            if (d < bd) { bd = d; best = a; }
        }
        if (best == null) return;
        Vector3 aim = best.AimPoint;
        Vector3 dir = aim - transform.position; dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
        WorldActions.ApplyDamage(best.id, Damage, 0);
        tracer.SetPosition(0, muzzle.position);
        tracer.SetPosition(1, aim);
        tracer.enabled = true;
        tracerOff = Time.time + 0.05f;
        Sfx.Play(Sfx.Id.ShotAuto, muzzle.position, 0.35f, 1.1f);
    }
}
