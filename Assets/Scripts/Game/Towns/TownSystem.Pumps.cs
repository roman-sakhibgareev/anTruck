using UnityEngine;

// Phase 3: fuel pumps in towns and factories. E next to one fills the tank from the pump's daily stock
// (PumpLitres, refilled once per game day). Not while ants hold the POI. Shots and blasts break it; a broken
// pump explodes (hurts ants, props and a truck close by) and is gone for good.
public partial class TownSystem
{
    const float PumpLitres = 200f;
    const float PumpRefill = 1200f;         // s = one game day
    const float PumpReach = 8f;
    const float PumpHp = 90f;
    const float PumpBlastRadius = 14f;
    const float PumpBlastDamage = 260f;

    void BeginPumps()
    {
        foreach (var st in sites)
        {
            if (st.poi.kind != PoiKind.Town && st.poi.kind != PoiKind.City && st.poi.kind != PoiKind.Factory) continue;
            PoiBuilding garage = null;
            foreach (var b in st.buildings) if (b != null && b.Spec.role == PoiRole.Garages) { garage = b; break; }
            Vector3 pos;
            float yaw;
            if (garage != null)
            {
                pos = garage.transform.position + garage.transform.forward * (garage.Spec.depth * 0.5f + 6f);
                yaw = garage.transform.eulerAngles.y;
            }
            else
            {
                pos = st.center + new Vector3(8f, 0f, 8f);
                yaw = 0f;
            }
            pos.y = PoiSystem.Height(new Vector2(pos.x, pos.z));
            if (st.s.pumpDestroyed)
            {
                var wreck = TownProps.PumpWreck(transform, pos, yaw);
                st.pump = wreck.AddComponent<TownPump>();
                st.pump.Init(this, st, 0f);
                continue;
            }
            var go = TownProps.Pump(transform, pos, yaw);
            st.pump = go.AddComponent<TownPump>();
            st.pump.Init(this, st, PumpHp);
        }
    }

    void TickPumps()
    {
        foreach (var st in sites)
            if (st.pump != null && !st.s.pumpDestroyed && st.s.pumpLitres >= 0f && Now >= st.s.pumpReadyAt && st.s.pumpLitres < PumpLitres)
                st.s.pumpLitres = -1f;   // a new day: full again
    }

    float PumpStock(Site st) => st.s.pumpLitres < 0f ? PumpLitres : st.s.pumpLitres;

    Site PumpNear(Vector3 p)
    {
        foreach (var st in sites)
            if (st.pump != null && !st.s.pumpDestroyed && (st.pump.transform.position - p).sqrMagnitude < PumpReach * PumpReach) return st;
        return null;
    }

    string PumpHint(Vector3 p)
    {
        var st = PumpNear(p);
        if (st == null) return null;
        if (st.Owner == TownOwner.Infested) return SovietUI.Rich.Bad("Колонка: рядом муравьи, заправка невозможна");
        float stock = PumpStock(st);
        if (stock < 1f) return SovietUI.Rich.Mute($"Колонка пуста до завтра (через {Mathf.CeilToInt((st.s.pumpReadyAt - Now) / 60f)} мин)");
        var fuel = Truck.Fuel;
        if (fuel != null && fuel.Amount >= fuel.Capacity - 0.5f) return SovietUI.Rich.Mute($"Колонка: {stock:0} л, бак полон");
        if (fuelingAt == st) return SovietUI.Rich.Hi("Заправка") + $": +{fuelingAdded:0} л, в колонке {stock:0} л (E — стоп)";
        return SovietUI.Rich.Hi("E") + $" — заправиться на колонке ({stock:0} л)";
    }

    const float PumpRate = 6f;      // L/s of the nozzle
    Site fuelingAt;
    float fuelingAdded;
    float fuelingSfx;

    bool TryPump(TruckEntity truck, Vector3 p)
    {
        var st = PumpNear(p);
        if (st == null || st.Owner == TownOwner.Infested || truck.Fuel == null) return false;
        if (fuelingAt == st) { StopFueling(); return true; }   // E again = stop
        if (PumpStock(st) < 1f) return true;
        if (truck.Fuel.Amount >= truck.Fuel.Capacity - 0.5f) return true;
        fuelingAt = st;
        fuelingAdded = 0f;
        fuelingSfx = 0f;
        return true;
    }

    void StopFueling()
    {
        if (fuelingAt != null && fuelingAdded >= 1f) Toast($"Заправлено {fuelingAdded:0} л, в колонке осталось {PumpStock(fuelingAt):0} л");
        fuelingAt = null;
    }

    // Every frame: the nozzle pours PumpRate L/s while the truck stands at the pump.
    void UpdateFueling(float dt)
    {
        if (fuelingAt == null) return;
        var truck = Truck;
        var st = fuelingAt;
        if (truck == null || !truck.IsAlive || truck.Fuel == null || st.pump == null || st.s.pumpDestroyed || st.Owner == TownOwner.Infested
            || truck.Speed > 3f || (st.pump.transform.position - truck.transform.position).sqrMagnitude > PumpReach * PumpReach)
        { StopFueling(); return; }
        float stock = PumpStock(st);
        float added = truck.Fuel.Add(Mathf.Min(stock, PumpRate * dt));
        fuelingAdded += added;
        st.s.pumpLitres = stock - added;
        if (st.s.pumpLitres < 1f) { st.s.pumpLitres = 0f; st.s.pumpReadyAt = Now + PumpRefill; }
        else if (st.s.pumpReadyAt <= Now) st.s.pumpReadyAt = Now + PumpRefill;
        fuelingSfx -= dt;
        if (fuelingSfx <= 0f) { fuelingSfx = 0.5f; Sfx.Play(Sfx.Id.Unload, st.pump.transform.position, 0.4f, 1.3f); }
        if (added <= 0.001f || st.s.pumpLitres < 1f) StopFueling();
    }

    // TownPump broke: boom, then a wreck in its place.
    public void PumpDestroyed(Site st, Vector3 point)
    {
        if (st.s.pumpDestroyed) return;
        st.s.pumpDestroyed = true;
        Vector3 pos = st.pump.transform.position;
        float yaw = st.pump.transform.eulerAngles.y;
        Destroy(st.pump.gameObject);
        var wreck = TownProps.PumpWreck(transform, pos, yaw);
        st.pump = wreck.AddComponent<TownPump>();
        st.pump.Init(this, st, 0f);
        Explode(pos + Vector3.up * 1f, PumpBlastRadius, PumpBlastDamage);
        if (st.Revealed) Toast($"Колонка в {st.Name} взорвалась");
    }

    // Fuel blast: ants, hills, props, buildings, a truck within reach.
    void Explode(Vector3 point, float radius, float damage)
    {
        var ants = game.ants;
        if (ants != null)
        {
            var hits = new System.Collections.Generic.List<AntManager.Ant>();
            ants.QueryRadius(point, radius, hits);
            AntManager.ExplosiveDamage = true;
            AntManager.BlastOrigin = point;
            AntManager.BlastPower = AntManager.BlastPowerFromRadius(radius);
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
            int owner = Truck != null ? Truck.Id : 0;
            foreach (var b in hits)
            {
                float k = Mathf.Lerp(1f, 0.35f, Vector3.Distance(b.position, point) / radius);
                WorldActions.ApplyDamage(b.id, damage * k, owner);
                Vector3 away = b.AimPoint - point;
                away.y = Mathf.Max(away.y, 0.5f);
                Blood.Hit(b.AimPoint, away, damage * k, !b.alive);
            }
            AntManager.ExplosiveDamage = false;
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        }
        if (game.anthills != null) game.anthills.SplashHills(point, radius, damage, Truck != null ? Truck.Id : 0);
        MapDestructibles.Blast(point, radius, 100f, 3f);
        PoiSystem.Blast(point, radius * 0.6f, 100f, 2f);
        MapGrass.Clear(point, radius);
        var truck = Truck;
        if (truck != null && truck.IsAlive)
        {
            float d = Vector3.Distance(truck.transform.position, point);
            if (d < radius * 0.8f) WorldActions.ApplyDamage(truck.Id, 70f * (1f - d / (radius * 0.8f)), 0);
        }
        Sfx.Play(Sfx.Id.ExplosionBig, point, 1.2f);
        for (int i = 0; i < 14; i++)
        {
            Vector3 v = Random.insideUnitSphere * 6f;
            v.y = Mathf.Abs(v.y) + 4f;
            NukeFx.SpawnPuff(point, v, 2f, 7f, 1.2f + Random.value, new Color(1f, 0.6f, 0.15f, 1f), new Color(0.12f, 0.1f, 0.09f, 0f), 2f, 2f);
        }
    }
}

// The pump's damage receiver (ProjectileSystem shots, PoiSystem blasts).
public class TownPump : MonoBehaviour
{
    TownSystem towns;
    TownSystem.Site site;
    float hp;

    public static TownPump Of(Collider c) => c == null ? null : c.GetComponentInParent<TownPump>();

    public void Init(TownSystem towns, TownSystem.Site site, float hp)
    {
        this.towns = towns;
        this.site = site;
        this.hp = hp;
    }

    public void Shot(float caliberMm) => Hurt(MapDestructibles.PropDamage(caliberMm));

    public void Hurt(float damage)
    {
        if (hp <= 0f || site.s.pumpDestroyed) return;
        hp -= damage;
        if (hp <= 0f) towns.PumpDestroyed(site, transform.position);
    }

    // PoiSystem.Blast: every pump within the blast.
    public static void Blast(Vector3 center, float radius, float damage)
    {
        var t = TownSystem.Instance;
        if (t == null) return;
        foreach (var st in t.Sites)
        {
            if (st.pump == null || st.s.pumpDestroyed) continue;
            if (Vector3.Distance(st.pump.transform.position, center) <= radius + 2f) st.pump.Hurt(damage);
        }
    }
}
