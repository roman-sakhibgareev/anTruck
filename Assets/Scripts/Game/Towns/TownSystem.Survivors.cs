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
    bool roadsideRescue;
    int rescueShelter;
    float rescueDeliveryDeadline;
    int rescueRewardsUsed;
    int lastRescueReward;
    static readonly int[] RescuePerkCaps = { 3, 2, 3, 2, 2 };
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
    public static float TowerRateMul => Instance != null ? 1f + Instance.PercentagePerk(0, 0.05f, 0.15f, 4) : 1f;
    public static float TowerAmmoPriceMul => Instance != null ? Mathf.Max(0.55f, 1f - Instance.PercentagePerk(2, 0.05f, 0.15f, 3)) : 1f;
    public static float ScoutMul => Instance != null ? 1f + Instance.PercentagePerk(3, 0.1f, 0.2f, 4) : 1f;

    float PercentagePerk(int i, float step, float legacyStep, int legacyCap)
    {
        int old = Mathf.Min(legacyCap, i < legacyPerks.Length ? legacyPerks[i] : 0);
        return Mathf.Min(old * legacyStep + Mathf.Max(0, perks[i] - old) * step,
            Mathf.Max(old * legacyStep, RescuePerkCaps[i] * step));
    }

    public static float RefuelSpeedMul => Instance != null ? 1f + 0.05f * Instance.perks[(int)TownPerk.FuelTechnician] : 1f;

    public static string PerkName(TownPerk p)
    {
        switch (p)
        {
            case TownPerk.FuelTechnician: return "Топливщик";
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
            case TownPerk.TowerCrew: return "башни базы стреляют на 5% быстрее (до 3 раз)";
            case TownPerk.FuelTechnician: return "заправка в ангаре на 5% быстрее (до 2 раз)";
            case TownPerk.Mechanic: return "грузовик сам чинится на 1 HP за 10 с (до 2 раз)";
            case TownPerk.Quartermaster: return "боеприпасы для башен на 5% дешевле (до 15%)";
            default: return "туман войны раскрывается на 10% дальше (до 2 раз)";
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
        roadsideRescue = saved != null && saved.roadsideRescue;
        rescueShelter = saved != null ? saved.rescueShelter : 0;
        rescueDeliveryDeadline = saved != null && saved.rescueDeliveryDeadline > 0f ? saved.rescueDeliveryDeadline : Now + 900f;
        rescueRewardsUsed = saved != null ? saved.rescueRewardsUsed : 0;
        lastRescueReward = saved != null && rescueRewardsUsed != 0 ? saved.lastRescueReward : -1;
        if (survivorSite >= sites.Count || survivorSite < -1 || survivorsAboard > 0 || Now > survivorEndsAt) survivorSite = -1;
        if (survivorSite >= 0) PlaceFlare(sites[survivorSite]);
    }

    void CaptureSurvivors(TownSave save)
    {
        save.survivorNextAt = survivorNextAt;
        save.survivorSite = survivorSite;
        save.survivorEndsAt = survivorEndsAt;
        save.survivorsAboard = survivorsAboard;
        save.roadsideRescue = roadsideRescue;
        save.rescueShelter = rescueShelter;
        save.rescueDeliveryDeadline = rescueDeliveryDeadline;
        save.rescueRewardsUsed = rescueRewardsUsed;
        save.lastRescueReward = lastRescueReward;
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
            if (Now > rescueDeliveryDeadline)
            {
                survivorsAboard = 0;
                Toast("Истекло время доставки выживших");
            }
            else if (truck == null || !truck.IsAlive)
            {
                survivorsAboard = 0;
                Toast("Выжившие погибли вместе с грузовиком");
            }
            else if (game.baseController.IsInside(truck.transform.position))
            {
                string reward = GrantRescueReward(truck);
                survivorsAboard = 0;
                OnSurvivorsDelivered();
                if (game.ui != null) game.ui.ShowToastQueue(new List<string> { $"Выжившие на базе. {reward}" }, 7f);
                game.Save();
            }
            return;
        }

        if (survivorSite >= 0)
        {
            var st = sites[survivorSite];
            // The signal only ends by its own timer (or a rescue): ants taking the town do not cancel it.
            if (Now > survivorEndsAt || (!roadsideRescue && (st.Razed || rescueShelter <= 0 || rescueShelter > st.buildings.Count || !SurvivorRoof(st.buildings[rescueShelter - 1]))))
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
                    Toast(roadsideRescue ? "Путники идут к грузовику — держитесь!" : "Выжившие выбираются из здания — держитесь!");
                }
                rescueProgress += dt;
                if (flareFx != null) flareFx.SetProgress(rescueProgress / RescueTime, truck.transform);
                if (rescueProgress >= RescueTime)
                {
                    survivorsAboard = survivorPlanned;
                    OnSurvivorsBoarded();
                    rescueDeliveryDeadline = Now + 900f;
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

    string GrantRescueReward(TruckEntity truck)
    {
        var mission = missions.Find(m => m.kind == (int)TownMissionKind.Rescue);
        int bonusBio = Mathf.Max(1, (mission?.rewardBio ?? 120) / 2);
        int bonusXp = Mathf.Max(1, (mission?.rewardXp ?? 10) / 2);
        var report = sites.Find(st => !st.Revealed);
        int eligible = (1 << 5) | (1 << 6);
        var towers = game.baseController.defense != null ? game.baseController.defense.Towers : null;
        (TruckPart part, AmmoType ammo) truckAmmo = default;
        (BaseTowers.Tower tower, AmmoType ammo) towerAmmo = default;
        foreach (AmmoType ammo in System.Enum.GetValues(typeof(AmmoType)))
        {
            if (ammo == AmmoType.Standard) continue;
            if (truck.Ammo != null && truck.Loadout != null && truckAmmo.part == null)
                for (int i = 0; i < TruckAmmo.MaxMounts; i++)
                {
                    var part = truck.Loadout.GetWeapon(i);
                    if (part?.weapon == null || !part.weapon.Accepts(ammo) || AmmoInfo.Price(ammo, part) > bonusBio
                        || truck.Ammo.OwnedSlots(part, ammo) >= AmmoInfo.BeltSlots) continue;
                    truckAmmo = (part, ammo);
                    break;
                }
            if (towers != null && towerAmmo.tower == null && AmmoInfo.TowerPrice(ammo) <= bonusBio)
                foreach (var tower in towers.Towers)
                {
                    if (tower.def == null || tower.structure.destroyed || tower.Owns(ammo) || !tower.def.Accepts(ammo)) continue;
                    towerAmmo = (tower, ammo);
                    break;
                }
        }
        if (truckAmmo.part != null) eligible |= 1 << 10;
        if (towerAmmo.tower != null) eligible |= 1 << 11;
        for (int i = 0; i < RescuePerkCaps.Length; i++)
            if (perks[i] < RescuePerkCaps[i]) eligible |= 1 << i;
        if (truck.Fuel != null && truck.Fuel.Fraction < 0.99f) eligible |= 1 << 7;
        if (truck.Health.Current < truck.Health.Max) eligible |= 1 << 8;
        if (report != null) eligible |= 1 << 9;
        int options = eligible & ~rescueRewardsUsed;
        if (options == 0)
        {
            rescueRewardsUsed = 0;
            options = eligible & ~(1 << lastRescueReward);
        }
        var choices = new List<int>(12);
        for (int i = 0; i < 12; i++) if ((options & (1 << i)) != 0) choices.Add(i);
        int reward = choices[Random.Range(0, choices.Count)];
        lastRescueReward = reward;
        rescueRewardsUsed |= 1 << reward;
        if (reward < RescuePerkCaps.Length)
        {
            perks[reward]++;
            return $"Новый специалист: {PerkName((TownPerk)reward)}";
        }
        switch (reward)
        {
            case 5:
                game.baseController.Storage += bonusBio;
                return $"+{bonusBio} био";
            case 6:
                truck.Experience?.Add(bonusXp);
                return $"+{bonusXp} опыта";
            case 7:
                return $"Топливо: +{truck.Fuel.Add(truck.Fuel.Capacity * 0.25f):0.0} л";
            case 8:
                float hp = Mathf.Min(truck.Health.Max - truck.Health.Current, truck.Health.Max * 0.25f);
                truck.Health.Heal(hp);
                return $"Полевой ремонт: +{hp:0} ОЗ";
            case 10:
                truck.Ammo.GrantSlot(truckAmmo.part, truckAmmo.ammo);
                return $"Боеприпасы для грузовика: {AmmoInfo.Name(truckAmmo.ammo)}";
            case 11:
                towers.GrantAmmo(towerAmmo.tower, towerAmmo.ammo);
                return $"Боеприпасы для башни: {AmmoInfo.Name(towerAmmo.ammo)}";
            default:
                FogOfWar.RevealDisc(report.center, 160f);
                return $"На карту нанесён объект: {report.Name}";
        }
    }

    void StartSignal()
    {
        survivorNextAt = Now + Random.Range(1500f, 2400f);
        Vector3 basePos = game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
        var roofs = new List<Site>();
        var roadside = new List<Site>();
        foreach (var st in sites)
        {
            if (st.poi.kind == PoiKind.Village) continue;
            float d = Flat(st.center - basePos);
            if (d < 400f || d > 2800f) continue;
            if (st.Razed) { if (HasRuinStops(st, 1)) roadside.Add(st); }
            else if (st.Owner != TownOwner.Infested && HasSurvivorRoof(st)) roofs.Add(st);
        }
        if (roofs.Count == 0 && roadside.Count == 0) return;
        roadsideRescue = roadside.Count > 0 && (roofs.Count == 0 || Random.value < 0.25f);
        var pool = roadsideRescue ? roadside : roofs;
        var pick = pool[Random.Range(0, pool.Count)];
        rescueShelter = 0;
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
        if (roadsideRescue)
        {
            flarePos = RuinStop(st, 0);
            survivorPlanned = 2 + Random.Range(0, 4);
            flare = TownProps.Flare(transform, flarePos, 5f, 5f, survivorPlanned, Vector3.forward, 0f, true);
            flareFx = null;
            return;
        }
        PoiBuilding top = null;
        if (rescueShelter > 0 && rescueShelter <= st.buildings.Count)
            top = st.buildings[rescueShelter - 1];
        else
            foreach (var b in st.buildings)
                if (SurvivorRoof(b) && (top == null || b.Spec.Height > top.Spec.Height)) top = b;
        rescueShelter = top != null ? st.buildings.IndexOf(top) + 1 : 0;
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
        if (survivorSite < 0 || Flat(p - flarePos) > 250f) return null;
        if (Flat(p - flarePos) > RescueReach) return SovietUI.Rich.Hi("Выжившие") + " — " + LocationText(p, flarePos) + " · к красному маяку у здания";
        if (Truck.Speed >= 3f) return SovietUI.Rich.Hi("Выжившие") + " — остановитесь, чтобы они забрались";
        return SovietUI.Rich.Hi("Выжившие забираются") + $": {Mathf.FloorToInt(rescueProgress / RescueTime * 100f)}%";
    }

    void AddSurvivorMarks(List<Mark> list, float pulse)
    {
        if (survivorSite < 0) return;
        list.Add(new Mark { pos = flarePos, px = 44f, color = new Color(1f, 0.3f, 0.2f, 0.4f + 0.6f * pulse), icon = MapIcon.Ring, always = true });
        list.Add(new Mark { pos = flarePos, px = 16f, color = new Color(1f, 0.35f, 0.25f, 1f), icon = MapIcon.Flare, always = true });
    }

    void TickPerks(float dt)
    {
        int n = Mathf.Min(Mathf.Max(2, legacyPerks.Length > 1 ? Mathf.Min(3, legacyPerks[1]) : 0), perks[(int)TownPerk.Mechanic]);
        var truck = Truck;
        if (n <= 0 || truck == null || !truck.IsAlive) return;
        mechanicTimer += dt;
        if (mechanicTimer < MechanicPeriod) return;
        mechanicTimer = 0f;
        if (truck.Health.Current < truck.Health.Max) truck.Health.Heal(1f * n);
    }

    public void DebugSignalNow() { survivorNextAt = Now; EndSignal(); StartSignal(); }
    public void DebugGrantPerk(TownPerk p) => perks[(int)p]++;
    public void DebugClearPerks() => perks = new int[5];
}
