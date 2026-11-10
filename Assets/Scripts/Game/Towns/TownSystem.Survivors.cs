using System.Collections.Generic;
using UnityEngine;

// Phase 4: survivors. Now and then (mostly at night) a flare goes up over a roof in a POI the ants do not
// hold. Drive up, stand still next to the building while they climb in (RescueTime s; the ants around come
// for the truck), then bring them into the base: each group gives a base perk. Truck death loses them.
public partial class TownSystem
{
    const float FirstSignal = 900f;
    const float SignalLife = 600f;
    const float RescueTime = 25f;
    const float RescueReach = 22f;
    const float NightWait = 300f;           // a due signal waits up to this long for the night
    const float MechanicPeriod = 10f;

    float survivorNextAt = FirstSignal;
    int survivorSite = -1;
    float survivorEndsAt;
    int survivorsAboard;
    int survivorPerk;
    float rescueProgress;
    bool rescueAmbushed;
    Vector3 flarePos;
    GameObject flare;
    int survivorPlanned = 3;
    SurvivorRescueFx flareFx;
    float mechanicTimer;

    public int SurvivorsAboard => survivorsAboard;
    public int Perk(TownPerk p) => perks[(int)p];

    // ---- perk effects (read by BaseTowers, AmmoInfo, FogOfWar) ----
    public static float TowerRateMul => Instance != null ? 1f + 0.15f * Mathf.Min(4, Instance.perks[(int)TownPerk.TowerCrew]) : 1f;
    public static float TowerAmmoPriceMul => Instance != null ? Mathf.Max(0.55f, 1f - 0.15f * Instance.perks[(int)TownPerk.Quartermaster]) : 1f;
    public static float ScoutMul => Instance != null ? 1f + 0.2f * Mathf.Min(4, Instance.perks[(int)TownPerk.Scout]) : 1f;

    public static string PerkName(TownPerk p)
    {
        switch (p)
        {
            case TownPerk.TowerCrew: return "Расчёт башен";
            case TownPerk.Mechanic: return "Механик";
            case TownPerk.Quartermaster: return "Интендант";
            default: return "Разведчик";
        }
    }

    public static string PerkText(TownPerk p)
    {
        switch (p)
        {
            case TownPerk.TowerCrew: return "башни базы стреляют на 15% быстрее (до 4 раз)";
            case TownPerk.Mechanic: return "грузовик сам чинится на 1% за 10 с (до 3 раз)";
            case TownPerk.Quartermaster: return "боеприпасы для башен на 15% дешевле (до 45%)";
            default: return "туман войны раскрывается на 20% дальше (до 4 раз)";
        }
    }

    void BeginSurvivors(TownSave saved)
    {
        if (flare != null) Destroy(flare);
        flare = null;
        rescueProgress = 0f;
        rescueAmbushed = false;
        survivorNextAt = saved != null ? saved.survivorNextAt : FirstSignal;
        survivorSite = saved != null ? saved.survivorSite : -1;
        survivorEndsAt = saved != null ? saved.survivorEndsAt : 0f;
        survivorsAboard = saved != null ? saved.survivorsAboard : 0;
        survivorPerk = saved != null ? saved.survivorPerk : 0;
        if (survivorSite >= sites.Count) survivorSite = -1;
        if (survivorSite >= 0) PlaceFlare(sites[survivorSite]);
    }

    void CaptureSurvivors(TownSave save)
    {
        save.survivorNextAt = survivorNextAt;
        save.survivorSite = survivorSite;
        save.survivorEndsAt = survivorEndsAt;
        save.survivorsAboard = survivorsAboard;
        save.survivorPerk = survivorPerk;
    }

    // Rescued survivors sit on the cab roof until delivered (placeholder figures, cleaned up when none are aboard).
    readonly List<GameObject> roofFigures = new List<GameObject>();
    string roofChassis;

    void SyncRoofFigures(TruckEntity truck)
    {
        int want = survivorsAboard > 0 && truck != null && truck.IsAlive ? survivorsAboard : 0;
        string chassisId = want > 0 && truck.Chassis != null ? truck.Chassis.Current : null;
        if (roofFigures.Count == want && (want == 0 || chassisId == roofChassis)) return;
        foreach (var f in roofFigures) if (f != null) Destroy(f);
        roofFigures.Clear();
        roofChassis = chassisId;
        if (want == 0) return;
        var spec = TruckSpecs.Get(chassisId);
        float roofY = spec.cabRoof + 0.05f, z = (spec.cabRear + spec.windshield) * 0.5f;
        for (int i = 0; i < want; i++)
        {
            // two abreast, rows going back along the roof
            float x = (i % 2 == 0 ? -1f : 1f) * spec.halfWidth * 0.35f;
            if (want % 2 == 1 && i == want - 1) x = 0f;
            float zz = z - 0.2f - (i / 2) * 0.6f;
            roofFigures.Add(TownProps.Survivor(truck.transform, new Vector3(x, roofY, zz), Random.Range(-25f, 25f), i));
        }
    }

    void TickSurvivors(float dt)
    {
        var truck = Truck;
        SyncRoofFigures(truck);
        if (survivorsAboard > 0)
        {
            if (truck == null || !truck.IsAlive)
            {
                survivorsAboard = 0;
                Toast("Выжившие погибли вместе с грузовиком");
            }
            else if (game.baseController.IsInside(truck.transform.position))
            {
                // One bonus per survivor: the group's own perk first, the rest rolled; one message each, shown in turn.
                int count = Mathf.Max(1, survivorsAboard);
                var lines = new List<string>();
                for (int i = 0; i < count; i++)
                {
                    int idx = i == 0 ? survivorPerk : Random.Range(0, perks.Length);
                    perks[idx]++;
                    var perk = (TownPerk)idx;
                    lines.Add(count == 1 ? $"Выжившие на базе! {PerkName(perk)}: {PerkText(perk)}" : $"Выживший {i + 1}/{count} на базе! {PerkName(perk)}: {PerkText(perk)}");
                }
                survivorsAboard = 0;
                Sfx.Play2D(Sfx.Id.LevelUp, 0.8f);
                if (game != null && game.ui != null) game.ui.ShowToastQueue(lines, 7f);
                OnSurvivorsDelivered();
                game.Save();
            }
            return;
        }

        if (survivorSite >= 0)
        {
            var st = sites[survivorSite];
            // The signal only ends by its own timer (or a rescue): ants taking the town do not cancel it.
            if (Now > survivorEndsAt)
            {
                Toast($"Сигнал из {st.Name} погас");
                EndSignal();
                return;
            }
            bool there = truck != null && truck.IsAlive && Flat(truck.transform.position - flarePos) < RescueReach && truck.Speed < 3f;
            if (there)
            {
                if (!rescueAmbushed)
                {
                    rescueAmbushed = true;
                    if (game.anthills != null)
                    {
                        game.anthills.RouseNear(st.center, 450f, truck);
                        var r = game.anthills.LaunchRaidAt(st.center, 1400f);
                        if (r != null) { r.aggro = true; r.targetTruckId = truck.Id; }
                    }
                    Toast("Выжившие выбираются из здания — держитесь!");
                }
                rescueProgress += dt;
                if (flareFx != null) flareFx.SetProgress(rescueProgress / RescueTime, truck.transform);
                if (rescueProgress >= RescueTime)
                {
                    survivorsAboard = survivorPlanned;
                    survivorPerk = Random.Range(0, perks.Length);
                    Toast($"Выжившие в кузове ({survivorsAboard} чел.)! Довезите их на базу");
                    if (flareFx != null) { flareFx.Release(truck.transform); flare = null; flareFx = null; }   // the scene finishes itself
                    EndSignal();
                }
            }
            else
            {
                rescueProgress = Mathf.Max(0f, rescueProgress - dt * 0.5f);
                if (flareFx != null) flareFx.SetProgress(rescueProgress / RescueTime, truck != null ? truck.transform : null);
            }
            return;
        }

        if (Now < survivorNextAt) return;
        bool night = DayNightCycle.Instance == null || DayNightCycle.Instance.IsNight;
        if (!night && Now < survivorNextAt + NightWait) return;
        StartSignal();
    }

    void StartSignal()
    {
        survivorNextAt = Now + Random.Range(1500f, 2400f);
        Vector3 basePos = game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
        var pool = new List<Site>();
        foreach (var st in sites)
        {
            if (st.poi.kind == PoiKind.Village || st.Owner == TownOwner.Infested || st.Razed) continue;
            if (!HasSurvivorRoof(st)) continue;
            float d = Flat(st.center - basePos);
            if (d < 400f || d > 2800f) continue;
            pool.Add(st);
        }
        if (pool.Count == 0) return;
        var pick = pool[Random.Range(0, pool.Count)];
        survivorSite = pick.index;
        survivorEndsAt = Now + SignalLife;
        rescueProgress = 0f;
        rescueAmbushed = false;
        PlaceFlare(pick);
        FogOfWar.RevealDisc(pick.center, 160f);
        Toast($"Сигнальная ракета над: {pick.Name}. Выжившие ждут помощи ({SignalLife / 60f:0} мин)");
        OnSignalStarted(pick);
    }

    // Survivors can only wait on a standing building with a flat roof (gable and sawtooth roofs are sloped).
    static bool SurvivorRoof(PoiBuilding b) =>
        b != null && !b.Ruined && b.Spec.roof == PoiRoof.Flat && b.Spec.role != PoiRole.Chimney && b.Spec.role != PoiRole.WaterTower;

    static bool HasSurvivorRoof(Site st)
    {
        foreach (var b in st.buildings) if (SurvivorRoof(b)) return true;
        return false;
    }

    void PlaceFlare(Site st)
    {
        PoiBuilding top = null;
        foreach (var b in st.buildings)
            if (SurvivorRoof(b) && (top == null || b.Spec.Height > top.Spec.Height)) top = b;
        flarePos = top != null ? top.Center + Vector3.up * (top.Spec.Height * 0.5f) : st.center + Vector3.up * 3f;
        survivorPlanned = 2 + Random.Range(0, 4);
        // the rope hangs from the roof edge on the side where the truck waits (the building's front)
        Vector3 edgeDir = top != null ? top.transform.forward : Vector3.forward;
        edgeDir.y = 0f; edgeDir.Normalize();
        flare = TownProps.Flare(transform, flarePos, top != null ? top.Spec.width * 0.5f : 2f, top != null ? top.Spec.depth * 0.5f : 2f,
            survivorPlanned, edgeDir, top != null ? top.Spec.depth * 0.5f : 2f);
        flareFx = flare.GetComponent<SurvivorRescueFx>();
        // the truck waits at the foot of the building
        flarePos = top != null ? top.transform.position + top.transform.forward * (top.Spec.depth * 0.5f + 5f) : st.center;
    }

    void EndSignal()
    {
        survivorSite = -1;
        rescueProgress = 0f;
        if (flare != null) Destroy(flare);
        flare = null;
        flareFx = null;
    }

    string SurvivorHint(Vector3 p)
    {
        if (survivorsAboard > 0)
            return Flat(p - (game.anthills != null ? game.anthills.BaseCenter : Vector3.zero)) < 400f
                ? SovietUI.Rich.Hi($"Выжившие в кузове ({survivorsAboard})") + " — въезжайте на базу"
                : null;
        if (survivorSite < 0 || Flat(p - flarePos) > RescueReach * 2f) return null;
        if (Flat(p - flarePos) > RescueReach) return SovietUI.Rich.Hi("Выжившие") + " — подъедьте к зданию с ракетой";
        if (Truck.Speed >= 3f) return SovietUI.Rich.Hi("Выжившие") + " — остановитесь, чтобы они забрались";
        return SovietUI.Rich.Hi("Выжившие забираются") + $": {Mathf.FloorToInt(rescueProgress / RescueTime * 100f)}%";
    }

    void AddSurvivorMarks(List<Mark> list, float pulse)
    {
        if (survivorSite < 0) return;
        var st = sites[survivorSite];
        list.Add(new Mark { pos = st.center, px = 44f, color = new Color(1f, 0.3f, 0.2f, 0.4f + 0.6f * pulse), icon = MapIcon.Ring, always = true });
        list.Add(new Mark { pos = st.center, px = 16f, color = new Color(1f, 0.35f, 0.25f, 1f), icon = MapIcon.Flare, always = true });
    }

    void TickPerks(float dt)
    {
        int n = Mathf.Min(3, perks[(int)TownPerk.Mechanic]);
        var truck = Truck;
        if (n <= 0 || truck == null || !truck.IsAlive) return;
        mechanicTimer += dt;
        if (mechanicTimer < MechanicPeriod) return;
        mechanicTimer = 0f;
        if (truck.Health.Current < truck.Health.Max) truck.Health.Heal(truck.Health.Max * 0.01f * n);
    }

    public void DebugSignalNow() { survivorNextAt = Now; EndSignal(); StartSignal(); }
    public void DebugGrantPerk(TownPerk p) => perks[(int)p]++;
    public void DebugClearPerks() => perks = new int[4];
}
