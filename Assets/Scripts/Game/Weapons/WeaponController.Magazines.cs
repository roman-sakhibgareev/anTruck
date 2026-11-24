using System;
using UnityEngine;

// Magazine state and reloads; fractional capacity belongs to each individual magazine.
public partial class WeaponController
{
    // A cycle advances only when a magazine is filled, never when its size is queried.
    public struct CapacityCycle
    {
        double remainder;
        public int Capacity { get; private set; }

        public int Fill(int baseSize, float factor)
        {
            if (baseSize <= 0) return Capacity = 0;
            double exact = baseSize * Math.Round(Mathf.Max(1f, factor), 6);
            int whole = (int)Math.Floor(exact + 0.000001);
            remainder += Math.Max(0.0, exact - whole);
            int extra = (int)Math.Floor(remainder + 0.000001);
            remainder = Math.Max(0.0, remainder - extra);
            return Capacity = whole + extra;
        }
    }

    CapacityCycle magazineCycle;
    CapacityCycle[] unitCycles;
    int[] unitLeft;
    int lastUnit = -1, unitTurn;
    bool reloading;
    float CapacityFactor => Stats != null ? Stats.MagazineFactor : 1f;
    int Units => weapon != null ? weapon.FiringUnitCount : 1;
    bool UnitMode => HasMagazine && Units > 1;

    void InitializeMagazines()
    {
        magazineCycle = default;
        unitCycles = UnitMode ? new CapacityCycle[Units] : null;
        unitLeft = UnitMode ? new int[Units] : null;
        lastUnit = -1;
        unitTurn = 0;
        reloadStart = -1f;
        reloading = false;
        FillMagazines();
    }

    static int BaseUnitSize(int total, int count, int unit)
        => total / count + (unit < total % count ? 1 : 0);

    void FillMagazines()
    {
        magLeft = 0;
        if (UnitMode)
        {
            for (int u = 0; u < Units; u++)
            {
                unitLeft[u] = unitCycles[u].Fill(BaseUnitSize(weapon.magazine, Units, u), CapacityFactor);
                magLeft += unitLeft[u];
            }
        }
        else magLeft = magazineCycle.Fill(weapon.magazine, CapacityFactor);
        unitTurn = 0;
        nextMuzzle = 0;
        reloading = false;
        reloadStart = -1f;
        if (rocketStubs != null)
            foreach (var stub in rocketStubs) if (stub != null) stub.gameObject.SetActive(true);
    }

    // Each unit carries its own fractional capacity forward, but every unit refills together.
    public static string CapacityRange(WeaponDefinition def, float factor)
    {
        int count = def.FiringUnitCount;
        double exact = def.magazine / (double)count * Math.Round(Mathf.Max(1f, factor), 6);
        int low = (int)Math.Floor(exact + 0.000001);
        int high = exact - low > 0.000001 ? low + 1 : low;
        string range = low == high ? low.ToString() : $"{low}–{high}";
        return count > 1 ? $"{range} ×{count}" : range;
    }

    public int BarrelCount => Units;
    public int BarrelLeft(int k) => UnitMode ? unitLeft[Mathf.Clamp(k, 0, Units - 1)] : magLeft;
    public int BarrelSize => BarrelCapacity(0);
    public int BarrelCapacity(int k) => UnitMode ? unitCycles[Mathf.Clamp(k, 0, Units - 1)].Capacity : MagazineSize;
    public float BarrelReload(int k) => ReloadProgress;

    int PickUnit()
    {
        for (int i = 0; i < Units; i++)
        {
            int u = (unitTurn + i) % Units;
            if (unitLeft[u] <= 0) continue;
            unitTurn = (u + 1) % Units;
            return u;
        }
        return -1;
    }

    public bool HasMagazine => weapon != null && weapon.magazine > 0;
    public int MagazineLeft => magLeft;
    public int MagazineSize
    {
        get
        {
            if (!HasMagazine) return 0;
            if (!UnitMode) return magazineCycle.Capacity;
            int total = 0;
            for (int u = 0; u < Units; u++) total += unitCycles[u].Capacity;
            return total;
        }
    }
    public float ReloadProgress => reloading ? Mathf.Clamp01((Time.time - reloadStart) / reloadLength) : -1f;

    void StartSharedReload()
    {
        reloadLength = Mathf.Max(0.1f, weapon.reloadTime / Mathf.Max(0.1f, Stats.ReloadSpeed));
        // Preserve the fractional shot deadline. A complete cycle is capacity / total rate + reload.
        reloadStart = Time.time + cooldown;
        cooldown += reloadLength;
        reloading = true;
        if (rocketStubs != null)
            foreach (var stub in rocketStubs) if (stub != null) stub.gameObject.SetActive(false);
    }

    public bool ReloadNow()
    {
        if (!HasMagazine || reloading || magLeft >= MagazineSize) return false;
        cooldown = Mathf.Max(0f, cooldown);
        StartSharedReload();
        return true;
    }

    void AfterShot()
    {
        cooldown += 1f / Mathf.Max(0.01f, Stats.FireRate * Units);
        lastShotTime = Time.time;
        if (!HasMagazine) return;
        if (UnitMode) unitLeft[lastUnit] = Mathf.Max(0, unitLeft[lastUnit] - 1);
        magLeft = Mathf.Max(0, magLeft - 1);
        if (magLeft == 0) StartSharedReload();
    }

    // Carry every missed firing deadline through this frame, including a completed shared reload.
    void FireReady(float range)
    {
        if (ProjectileSystem.Instance == null) return;
        while (cooldown <= 0f)
        {
            if (reloading) FillMagazines();
            Fire(range);
            AfterShot();
        }
    }
}