using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Current values of a weapon's stats (a truck applies its cards, a base tower might not).
public interface IWeaponStats
{
    float Damage { get; }
    float FireRate { get; }
    float Range { get; }
    float Spread { get; }        // full cone angle, degrees
    float TurnSpeed { get; }     // degrees per second
    float ReloadSpeed => 1f;     // magazine reload speed factor (cards)
    float MagazineFactor => 1f;  // magazine size factor (cards)
}

// Plain weapon values, for mounts without an upgrade system.
public class BaseWeaponStats : IWeaponStats
{
    readonly WeaponDefinition weapon;
    public BaseWeaponStats(WeaponDefinition weapon) => this.weapon = weapon;
    public float Damage => weapon.damage;
    public float FireRate => weapon.fireRate;
    public float Range => weapon.range;
    public float Spread => weapon.EffectiveSpread;
    public float TurnSpeed => weapon.TurnSpeed;
}

// One automatic weapon on a mount — the whole behaviour, used on trucks and base towers:
// picks a target ant (the nearest, or by TargetSelector), aims at its body centre, leads it, turns the
// yaw and pitch pivots at the weapon's turn speed within the elevation limits, fires real
// projectiles inside the spread cone once aimed, and with no target for idleReturnDelay
// slowly returns to the rest pose (barrel forward along the mount).
public class WeaponController : MonoBehaviour
{
    public WeaponDefinition weapon;
    public Transform yawPivot;
    public Transform pitchPivot;
    public Transform[] muzzles;
    // ZU-23: coaxial 7.62 PKTs (WeaponDefinition.coax*): own belt, own rate and own reload; they shoot whenever the barrel
    // is on a target (or the trigger is held), also while the main gun reloads.
    public Transform[] coaxMuzzles;
    WeaponDefinition coaxDef;
    float coaxAcc, coaxReloadUntil, coaxReloadStart, coaxRange;
    bool coaxWants;
    int lastSalvo = 1;
    int coaxLeft = -1, coaxNext;
    public bool HasCoax => weapon != null && weapon.coaxCount > 0 && coaxMuzzles != null && coaxMuzzles.Length > 0;
    // Per-barrel ammo for the HUD: x2 / x4 guns draw one shared magazine round-robin, so every barrel owns an equal share.
    public int BarrelCount => UnitMode ? Units : weapon != null && weapon.salvo && muzzles != null && muzzles.Length > 1 ? muzzles.Length : 1;
    public int BarrelLeft(int k)
    {
        if (UnitMode) { EnsureUnits(); return unitLeft[Mathf.Clamp(k, 0, Units - 1)]; }
        int n = BarrelCount; return magLeft / n + (k < magLeft % n ? 1 : 0);
    }
    public int BarrelSize => UnitMode ? UnitSize : Mathf.CeilToInt(MagazineSize / (float)BarrelCount);
    // Reload progress of one pod / launcher (rocket x2 / x4), -1 when it is not reloading.
    public float BarrelReload(int k)
    {
        if (!UnitMode) return ReloadProgress;
        EnsureUnits(); k = Mathf.Clamp(k, 0, Units - 1);
        return unitReloadEnd[k] >= 0f && Time.time < unitReloadEnd[k] ? 1f - (unitReloadEnd[k] - Time.time) / Mathf.Max(0.1f, unitReloadLen) : -1f;
    }

    // Rocket x2 / x4 (pods or launchers) work like the Maxim barrels: every unit has its own magazine and reload and they
    // fire one at a time, in turn with a little randomness. Muzzles / stubs are laid out unit after unit.
    int Units => weapon != null ? weapon.RocketUnits : 1;
    bool UnitMode => weapon != null && weapon.magazine > 0 && Units > 1 && muzzles != null && muzzles.Length >= Units && muzzles.Length % Units == 0;
    int UnitSize => Mathf.Max(1, Mathf.CeilToInt(MagazineSize / (float)Units));
    int[] unitLeft;
    float[] unitReloadEnd;
    float unitReloadLen = 1f;
    int lastUnit = -1, unitTurn;

    void EnsureUnits()
    {
        if (unitLeft != null && unitLeft.Length == Units) return;
        unitLeft = new int[Units]; unitReloadEnd = new float[Units];
        for (int u = 0; u < Units; u++) { unitLeft[u] = UnitSize; unitReloadEnd[u] = -1f; }
    }

    // Finished reloads: the unit is full again and its tubes show rockets.
    void RefillUnits()
    {
        EnsureUnits();
        for (int u = 0; u < Units; u++)
            if (unitReloadEnd[u] >= 0f && Time.time >= unitReloadEnd[u])
            {
                unitReloadEnd[u] = -1f; unitLeft[u] = UnitSize;
                ShowUnitStubs(u, 1f);
            }
        int sum = 0; for (int u = 0; u < Units; u++) sum += unitLeft[u];
        magLeft = sum;
    }

    void ShowUnitStubs(int u, float f)
    {
        if (rocketStubs == null) return;
        int per = muzzles.Length / Units;
        int shown = Mathf.FloorToInt(f * per + 0.001f);
        for (int i = 0; i < per; i++)
        {
            int idx = u * per + i;
            if (idx < rocketStubs.Length && rocketStubs[idx] != null) rocketStubs[idx].gameObject.SetActive(i < shown);
        }
    }

    void StartUnitReload(int u)
    {
        float reload = Mathf.Max(0.1f, weapon.reloadTime / Mathf.Max(0.1f, Stats.ReloadSpeed));
        unitReloadLen = reload;
        unitReloadEnd[u] = Time.time + reload;
    }

    // Ready unit to fire: next in turn, now and then another ready one (never the one that just shot); -1 when all are empty.
    int PickUnit()
    {
        RefillUnits();
        int n = Units, first = -1;
        for (int i = 0; i < n; i++)
        {
            int u = (unitTurn + i) % n;
            if (unitLeft[u] > 0 && unitReloadEnd[u] < 0f) { first = u; break; }
        }
        if (first < 0) return -1;
        if (rng.NextDouble() < 0.25)
        {
            int pick = rng.Next(n);
            if (pick != lastUnit && unitLeft[pick] > 0 && unitReloadEnd[pick] < 0f) first = pick;
        }
        unitTurn = (first + 1) % n;
        return first;
    }
    public int CoaxGuns => weapon != null ? Mathf.Max(1, Mathf.Min(weapon.coaxCount, coaxMuzzles != null ? coaxMuzzles.Length : 1)) : 1;
    public int CoaxLeftOf(int k) { int n = CoaxGuns, left = CoaxLeft; return left / n + (k < left % n ? 1 : 0); }
    public int CoaxSizeOf => Mathf.CeilToInt(CoaxSize / (float)CoaxGuns);
    public int CoaxLeft => coaxLeft < 0 ? (weapon != null ? weapon.coaxMagazine : 0) : coaxLeft;
    public int CoaxSize => weapon != null ? Mathf.Max(1, weapon.coaxMagazine) : 1;
    public float CoaxReloadProgress => coaxReloadUntil > 0f && Time.time < coaxReloadUntil ? (Time.time - coaxReloadStart) / Mathf.Max(0.01f, coaxReloadUntil - coaxReloadStart) : -1f;
    [Tooltip("Rocket stubs in the tubes (<prefix>_Rocket_N, same order as the muzzles): hidden when fired, shown again while reloading.")]
    public Transform[] rocketStubs;
    [Tooltip("Rotating barrel cluster (<prefix>_Spin), spun about its local Z while firing.")]
    public Transform spinNode;
    [Tooltip("Entity id of the owner (truck); its projectiles never hurt it.")]
    public int ownerId;
    [Tooltip("A truck's weapon: obeys the debug switch \"truck weapons don't shoot ants\" (towers don't).")]
    public bool truckWeapon;
    [Tooltip("Index of the truck mount (which weapons obey manual mode is chosen per mount in the pause menu).")]
    public int mountIndex;

    [Tooltip("Seconds between target searches while the weapon has no target (and for tower selectors).")]
    public float retargetInterval = 0.15f;
    [Tooltip("Truck weapons with a live target: seconds between 'is there a clearly better target' checks.")]
    public float recheckInterval = 0.45f;
    [Tooltip("A locked target is kept at least this long unless it dies / leaves range / is blocked.")]
    public float minLockTime = 0.6f;
    [Tooltip("Closest mode: switch only if the new ant is this fraction closer than the current one...")]
    public float switchCloserRatio = 0.25f;
    [Tooltip("...and at least this many metres closer.")]
    public float switchCloserMeters = 3f;
    [Tooltip("Fattest/weakest modes: switch only if the new ant's HP is this factor higher (fattest) / lower (weakest).")]
    public float switchHpFactor = 1.5f;
    [Tooltip("Truck weapons: while turning (any angle) keep firing whenever the barrel line passes through a live ant in range.")]
    public bool slewFireAtAnyAnt = true;
    [Tooltip("Counts as 'through the ant' within this many body radii of its centre (plus the weapon's spread at that distance).")]
    public float slewHitRadii = 1.2f;
    [Tooltip("Early fire: an ant target may be shot while the barrel is still this many body radii (at its distance) off the aim point...")]
    public float earlyFireBodyRadii = 2f;
    [Tooltip("...capped at this many degrees (close ants), never below the normal fire tolerance. Removes the fire gap while turning to a new ant.")]
    public float earlyFireMaxAngle = 10f;
    [Tooltip("After a kill (Closest mode): prefer an ant within this many degrees of where the barrel points...")]
    public float followUpCone = 25f;
    [Tooltip("...if it is at most this factor (+2 m) farther than the nearest ant.")]
    public float followUpRangeFactor = 1.6f;
    [Tooltip("Fires when the barrel is within max(this, spread/2) degrees of the aim point.")]
    public float aimTolerance = 3f;
    public float idleReturnDelay = 1.5f;
    [Tooltip("Return-to-rest speed as a fraction of the combat turn speed.")]
    public float idleReturnSpeedFactor = 0.35f;

    [Tooltip("Muzzle flash size factor (the truck's Damage cards grow it).")]
    public float flashScale = 1f;

    public IWeaponStats Stats { get; set; }
    // The one ammo kind a base tower fires (BASE_REWORK.md); trucks pick theirs from the belt.
    public AmmoType fixedAmmo = AmmoType.Standard;
    // Lowest allowed elevation for a yaw angle (from WeaponClearance), degrees.
    public Func<float, float> MinElevationAt { get; set; }

    // Current aim (mount frame): yaw 0 = forward, elevation > 0 = up.
    public float Yaw { get; private set; }
    public float Elevation { get; private set; }
    public bool HasTarget => antTarget != null || hillTarget != null;
    // Optional target choice (base towers: priorities). Gets the pivot, the range and the
    // "can this barrel reach it" test; null = the nearest reachable ant. With a selector the
    // target is re-chosen every retarget interval, so a higher priority ant takes over.
    public Func<Vector3, float, Func<AntManager.Ant, bool>, AntManager.Ant> TargetSelector { get; set; }
    public Vector3 AimPoint { get; private set; }
    public int ShotsFired { get; private set; }

    TruckLoadout loadout;
    bool loadoutLooked;
    [System.NonSerialized] public TruckWeapons ownerWeapons;   // set by TruckWeapons (trailer guns do not sit under the truck)
    AntManager.Ant antTarget;
    Anthill hillTarget;      // no ant in range: the truck weapons shoot at an anthill
    int antTargetId;
    int seenModeVersion;
    float retargetTimer;
    float lockTime;
    bool targetLost, followUp;
    float cooldown;
    float idleTime;
    float recoil;
    int nextMuzzle;
    int magLeft;
    float reloadStart = -1f, reloadLength;
    float lastShotTime = -10f, spinAngle, spinRate;
    Vector3 pitchRest;
    System.Random rng;

    void Awake()
    {
        if (pitchPivot != null) pitchRest = pitchPivot.localPosition;
    }

    public void Initialize(WeaponDefinition def, Transform yaw, Transform pitch, Transform[] muzzlePoints, int owner, int seed)
    {
        weapon = def;
        yawPivot = yaw;
        pitchPivot = pitch;
        muzzles = muzzlePoints;
        ownerId = owner;
        pitchRest = pitch.localPosition;
        rng = new System.Random(seed);
        if (Stats == null) Stats = new BaseWeaponStats(def);
        magLeft = MagazineSize;
    }

    float MinElevation(float yaw) => Mathf.Max(weapon.minElevation, MinElevationAt != null ? MinElevationAt(yaw) : weapon.minElevation);

    Vector3 PivotPosition => pitchPivot.position;
    Transform Mount => yawPivot.parent;

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || weapon == null) return;
        if (rng == null) rng = new System.Random(ownerId * 7919 + 1);

        var ants = AntManager.Instance;
        float range = Stats.Range;

        // Garage preview: the weapon on show must not pick targets or shoot.
        if (truckWeapon)
        {
            if (!loadoutLooked) { loadout = GetComponentInParent<TruckLoadout>(); loadoutLooked = true; }
            if (loadout != null && loadout.Previewing)
            {
                antTarget = null;
                hillTarget = null;
                return;
            }
        }

        // Manual aim (T) takes every truck weapon. The pause-menu "manual" switch only stops a mount from
        // auto-firing: with T off it holds fire, with T on it shoots like the rest.
        bool manualMount = truckWeapon && ownerWeapons != null && ownerWeapons.IsManualMountOf(mountIndex);
        if (manualMount && !TruckWeapons.ManualAim)
        {
            antTarget = null;
            hillTarget = null;
            return;
        }
        bool manual = truckWeapon && TruckWeapons.ManualAim;
        if (manual)
        {
            antTarget = null;
            hillTarget = null;
        }
        else
        {
            if (truckWeapon && seenModeVersion != TargetModes.Version)
            {
                seenModeVersion = TargetModes.Version;
                antTarget = null;
                retargetTimer = 0f;
            }
            ValidateTargets(range);
            // The target just died / left: search this frame instead of waiting out the retarget timer (no fire gap after a kill).
            if (targetLost) { targetLost = false; followUp = true; retargetTimer = 0f; }
            // Target switch (Tab): a truck weapon that can reach the chosen ant shoots it; others keep their own pick.
            if (truckWeapon && !Ignoring)
            {
                var forced = TargetSwitch.Current;
                if (forced != null && forced != antTarget && CanEngage(forced.AimPoint, range, BodyReach(forced)))
                {
                    SetTarget(forced);
                }
            }
        }
        retargetTimer -= dt;
        lockTime += dt;
        if (antTarget == null && retargetTimer > retargetInterval) retargetTimer = retargetInterval;
        if (!manual && retargetTimer <= 0f)
        {
            retargetTimer = retargetInterval;
            // Keep the current ant while it's valid (unless priorities decide).
            // Truck weapons re-pick every interval in every mode (closest too), so the lock follows the current nearest/fattest/weakest
            // ant instead of sticking to one until it dies. A Tab-forced target is kept.
            if (antTarget == null || TargetSelector != null) FindTarget(ants, range);
            else if (truckWeapon && lockTime >= minLockTime && !(TargetSwitch.Current != null && TargetSwitch.Current == antTarget)) RetargetIfClearlyBetter(ants, range);
            if (antTarget == null && hillTarget == null) FindHill(range);
            // With a target, re-check less often; without one, search at the short interval (no pause after a kill).
            if (antTarget != null && truckWeapon && TargetSelector == null) retargetTimer = recheckInterval;
        }

        float turn = Stats.TurnSpeed;
        // Sequential barrels shoot faster than the frame rate can carry (x2 / x4 of a fast gun): keep a short debt and
        // fire the missed shots in the same frame.
        cooldown = Mathf.Max(Sequential ? -0.05f : 0f, cooldown - dt);

        if (manual)
        {
            idleTime = 0f;
            // Manual shots are not limited by the auto-target range: they fly (and show impacts) out to ManualReach.
            float reach = Mathf.Max(range, ManualReach);
            Vector3 point = ManualAimPoint(reach);
            AimPoint = point;
            AngleTo(point, out float wantYaw, out float wantElevation);
            TurnTowards(wantYaw, wantElevation, turn, dt);

            // The trigger always fires, even while the barrel is still slewing: shots leave along the barrel's current direction.
            bool trigger = TriggerHeld || (truckWeapon && TruckWeapons.MountKeyHeld(mountIndex));
            coaxWants = trigger;
            coaxRange = reach;
            if (cooldown <= 0f && trigger)
            {
                Fire(reach);
                AfterShot();
                for (int extra = 0; Sequential && extra < 3 && cooldown <= 0f; extra++) { Fire(reach); AfterShot(); }
            }
        }
        else if (HasTarget)
        {
            idleTime = 0f;
            Vector3 point = antTarget != null ? LeadPoint() : HillPoint(hillTarget);
            AimPoint = point;
            AngleTo(point, out float wantYaw, out float wantElevation);
            TurnTowards(wantYaw, wantElevation, turn, dt);

            Vector3 toAim = point - PivotPosition;
            float error = Vector3.Angle(pitchPivot.forward, toAim);
            bool canFire = error <= (antTarget != null ? EarlyFireTolerance(point) : FireTolerance);
            // Turning (any angle): keep shooting while the barrel sweeps across other ants on the way.
            if (!canFire && (cooldown <= 0f || HasCoax) && truckWeapon && slewFireAtAnyAnt) canFire = BarrelOnAnyAnt(range);
            coaxWants = canFire;
            coaxRange = range;
            if (cooldown <= 0f && canFire)
            {
                Fire(range);
                AfterShot();
                for (int extra = 0; Sequential && extra < 3 && cooldown <= 0f; extra++) { Fire(range); AfterShot(); }
            }
        }
        else
        {
            // Nothing to shoot yet: face the nearest ant that is within the range plus PreAimMargin, so the barrel is ready when it closes in.
            AntManager.Ant look = !Ignoring && ants != null ? PreAimAnt(ants, range) : null;
            if (look != null)
            {
                idleTime = 0f;
                AngleTo(look.AimPoint, out float lookYaw, out float lookElevation);
                TurnTowards(lookYaw, lookElevation, turn, dt);
            }
            else
            {
                idleTime += dt;
                if (idleTime >= idleReturnDelay) TurnTowards(0f, 0f, turn * idleReturnSpeedFactor, dt);
            }
        }

        if (HasCoax) TickCoax(dt);
        coaxWants = false;
        UpdateRocketVisuals(dt);
        recoil = Mathf.MoveTowards(recoil, 0f, dt * 8f);
        pitchPivot.localPosition = pitchRest - pitchPivot.localRotation * Vector3.forward * (recoil * weapon.recoil);
    }

    const float ManualReach = 700f;
    const float PreAimMargin = 0.3f;     // weapons start turning to an ant at range x (1 + this)...
    const float PreAimMinExtra = 15f;    // ...but at least this many metres beyond range (short-range guns, slow traverse)

    AntManager.Ant preAim;
    int preAimId;
    float preAimTimer;

    AntManager.Ant PreAimAnt(AntManager ants, float range)
    {
        if (preAim != null && (!preAim.alive || preAim.id != preAimId)) preAim = null;
        preAimTimer -= Time.deltaTime;
        if (preAimTimer > 0f) return preAim;
        preAimTimer = 0.25f;
        float wide = range + Mathf.Max(range * PreAimMargin, PreAimMinExtra);
        preAim = ants.FindNearest(PivotPosition, wide, b => CanEngage(b.AimPoint, wide, BodyReach(b)));
        if (preAim != null) preAimId = preAim.id;
        return preAim;
    }

    // Rocket pods and other magazine weapons: rounds in the magazine, its size and the reload progress (0..1, -1 when not reloading).
    public bool HasMagazine => weapon != null && weapon.magazine > 0;
    public int MagazineLeft => magLeft;
    // Ammo capacity cards scale it (rounded, never below the base size).
    public int MagazineSize => weapon != null && weapon.magazine > 0
        ? Mathf.Max(weapon.magazine, Mathf.RoundToInt(weapon.magazine * (Stats != null ? Stats.MagazineFactor : 1f))) : 0;
    public float ReloadProgress
    {
        get
        {
            if (UnitMode)
            {
                // Whole weapon "reloading" = no unit can shoot: show the unit that finishes first.
                EnsureUnits();
                float best = -1f;
                for (int u = 0; u < Units; u++)
                {
                    if (unitLeft[u] > 0 && unitReloadEnd[u] < 0f) return -1f;
                    float p = BarrelReload(u);
                    if (p > best) best = p;
                }
                return best;
            }
            return reloadStart >= 0f && Time.time - reloadStart < reloadLength ? (Time.time - reloadStart) / reloadLength : -1f;
        }
    }

    // Early reload (R): refill a partly spent magazine, paying the usual reload pause. No-op if full or already reloading.
    public bool ReloadNow()
    {
        if (UnitMode)
        {
            RefillUnits();
            bool any = false;
            for (int u = 0; u < Units; u++)
                if (unitReloadEnd[u] < 0f && unitLeft[u] < UnitSize) { StartUnitReload(u); ShowUnitStubs(u, 0f); any = true; }
            return any;
        }
        if (weapon == null || weapon.magazine <= 0 || ReloadProgress >= 0f || magLeft >= MagazineSize) return false;
        magLeft = MagazineSize;
        float reload = weapon.reloadTime / Mathf.Max(0.1f, Stats.ReloadSpeed);
        cooldown = Mathf.Max(cooldown, 0f) + reload;
        reloadStart = Time.time;
        reloadLength = Mathf.Max(0.1f, reload);
        nextMuzzle = 0;
        return true;
    }

    // Next shot delay; an empty magazine (tubes) adds the reload pause.
    void AfterShot()
    {
        float gap = 1f / Mathf.Max(0.01f, Stats.FireRate);
        if (UnitMode)
        {
            if (lastUnit < 0)
            {
                // Nothing was ready: wait for the first unit to finish reloading.
                float soon = 0.5f;
                for (int u = 0; u < Units; u++) if (unitReloadEnd[u] >= 0f) soon = Mathf.Min(soon, Mathf.Max(0.02f, unitReloadEnd[u] - Time.time));
                cooldown = Mathf.Max(cooldown, 0f) + soon;
                return;
            }
            // Salvo launchers keep the rate of one volley (all units); pods already carry the x2 / x4 rate.
            if (weapon.salvo) gap /= Units;
            cooldown += gap * (0.7f + 0.6f * (float)rng.NextDouble());
            lastShotTime = Time.time;
            unitLeft[lastUnit] = Mathf.Max(0, unitLeft[lastUnit] - 1);
            if (unitLeft[lastUnit] == 0) { StartUnitReload(lastUnit); ShowUnitStubs(lastUnit, 0f); }
            int sum = 0; for (int u = 0; u < Units; u++) sum += unitLeft[u];
            magLeft = sum;
            return;
        }
        // Sequential barrels: each shot waits 1/n of the volley gap, jittered +-30% (the average stays the same).
        if (Sequential) gap = gap / muzzles.Length * (0.7f + 0.6f * (float)rng.NextDouble());
        cooldown += gap;
        lastShotTime = Time.time;
        if (weapon.magazine <= 0) return;
        magLeft = Mathf.Max(0, magLeft - lastSalvo);
        lastSalvo = 1;
        if (magLeft > 0) return;
        magLeft = MagazineSize;
        float reload = weapon.reloadTime / Mathf.Max(0.1f, Stats.ReloadSpeed);
        cooldown += reload;
        reloadStart = Time.time;
        reloadLength = Mathf.Max(0.1f, reload);
        nextMuzzle = 0;
    }

    // Tubes empty as rockets leave and refill one by one during the reload; the barrel cluster spins while firing.
    void UpdateRocketVisuals(float dt)
    {
        if (UnitMode)
        {
            RefillUnits();
            for (int u = 0; u < Units; u++)
                if (unitReloadEnd[u] >= 0f) ShowUnitStubs(u, BarrelReload(u));   // tubes refill one by one
        }
        else if (reloadStart >= 0f && rocketStubs != null && rocketStubs.Length > 0)
        {
            float f = Mathf.Clamp01((Time.time - reloadStart) / reloadLength);
            int shown = Mathf.FloorToInt(f * rocketStubs.Length + 0.001f);
            for (int i = 0; i < rocketStubs.Length; i++)
                if (rocketStubs[i] != null) rocketStubs[i].gameObject.SetActive(i < shown);
            if (f >= 1f) reloadStart = -1f;
        }
        if (spinNode != null && weapon.spinSpeed > 0f)
        {
            bool firing = Time.time - lastShotTime < 0.3f;
            spinRate = Mathf.MoveTowards(spinRate, firing ? weapon.spinSpeed : 0f, weapon.spinSpeed * 2f * dt);
            spinAngle = Mathf.Repeat(spinAngle + spinRate * dt, 360f);
            spinNode.localRotation = Quaternion.Euler(0f, 0f, spinAngle);
        }
    }

    bool Ignoring => truckWeapon && DebugOptions.TurretIgnoresAnts;

    public static bool TestManualSeeker;   // dev perf test: manual shots keep the free seeker
    public static bool TestTrigger;   // dev perf test (RocketStressTest): holds the manual trigger

    // Left mouse button, only while the mouse steers the camera (no menu / garage / pause under the cursor).
    static bool TriggerHeld
    {
        get
        {
            if (TestTrigger) return true;
            var mouse = Mouse.current;
            return mouse != null && mouse.leftButton.isPressed && Cursor.lockState == CursorLockMode.Locked;
        }
    }

    // Manual mode: the point under the crosshair (screen centre). An ant or anthill close to where
    // the ray meets the ground is aimed at (ants led); in the sky the barrel just follows the ray.
    Vector3 ManualAimPoint(float range)
    {
        var cam = Camera.main;
        if (cam == null) return PivotPosition + Mount.forward * range;
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        var ants = AntManager.Instance;
        float maxDist = range + Vector3.Distance(cam.transform.position, PivotPosition) + 10f;
        if (ants == null) return ray.origin + ray.direction * range;

        // March along the ray until it dips under the ground, then bisect.
        float lo = 0f, hi = -1f;
        for (float d = 0f; d <= maxDist; d += Mathf.Max(1f, d * 0.015f))
        {
            Vector3 p = ray.origin + ray.direction * d;
            if (p.y <= ants.GroundHeight(p)) { hi = d; break; }
            lo = d;
        }
        if (hi < 0f) return ray.origin + ray.direction * maxDist;
        for (int i = 0; i < 8; i++)
        {
            float mid = (lo + hi) * 0.5f;
            Vector3 p = ray.origin + ray.direction * mid;
            if (p.y <= ants.GroundHeight(p)) hi = mid; else lo = mid;
        }
        Vector3 ground = ray.origin + ray.direction * hi;

        var ant = ants.FindNearest(ground, 3f);
        if (ant != null)
        {
            Vector3 p = ant.AimPoint;
            float t = Vector3.Distance(PivotPosition, p) / Mathf.Max(1f, weapon.LeadSpeed);
            return p + ant.velocity * t;
        }
        var system = AnthillSystem.Instance;
        if (system != null)
            foreach (var h in system.Anthills)
            {
                if (h.IsRuins || h.removed || h.view == null) continue;
                Vector3 d = ground - h.position;
                d.y = 0f;
                if (d.magnitude <= h.radius) return HillPoint(h);
            }
        return ground;
    }

    void ValidateTargets(float range)
    {
        if (antTarget != null && (Ignoring || !antTarget.alive || antTarget.id != antTargetId || !CanEngage(antTarget.AimPoint, range, BodyReach(antTarget))))
        {
            antTarget = null;
            targetLost = true;
        }
        if (hillTarget != null && (Ignoring || antTarget != null || hillTarget.IsRuins || hillTarget.removed || !CanEngage(HillPoint(hillTarget), range)))
            hillTarget = null;
    }

    AntManager.Ant PickCandidate(AntManager ants, float range)
    {
        Func<AntManager.Ant, bool> reachable = b => CanEngage(b.AimPoint, range, BodyReach(b));
        if (TargetSelector != null) return TargetSelector(PivotPosition, range, reachable);
        if (truckWeapon && TargetModes.Current != TargetMode.Closest)
            return ants.FindByHealth(PivotPosition, range, reachable, TargetModes.Current == TargetMode.Fattest);
        return ants.FindNearest(PivotPosition, range, reachable);
    }

    void FindTarget(AntManager ants, float range)
    {
        if (Ignoring || ants == null) return;
        var ant = PickCandidate(ants, range);
        if (ant == null) return;
        // Right after a kill (Closest mode): take an ant the barrel already nearly points at, if it is not much farther.
        if (followUp && truckWeapon && TargetSelector == null && TargetModes.Current == TargetMode.Closest)
            ant = FollowUpCandidate(ants, range, ant) ?? ant;
        followUp = false;
        SetTarget(ant);
    }

    // Live ant within followUpCone of the barrel and within followUpRangeFactor x the nearest ant's distance; smallest turn wins.
    AntManager.Ant FollowUpCandidate(AntManager ants, float range, AntManager.Ant nearest)
    {
        Vector3 from = PivotPosition;
        Vector3 n = nearest.AimPoint - from;
        float limit = Mathf.Min(range, new Vector2(n.x, n.z).magnitude * followUpRangeFactor + 2f);
        Vector3 forward = pitchPivot.forward;
        AntManager.Ant best = null;
        float bestAngle = followUpCone;
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a.Hidden) continue;
            Vector3 d = a.AimPoint - from;
            if (d.x * d.x + d.z * d.z > limit * limit) continue;
            float angle = Vector3.Angle(forward, d);
            if (angle < bestAngle && CanEngage(a.AimPoint, range, BodyReach(a))) { best = a; bestAngle = angle; }
        }
        return best;
    }

    void SetTarget(AntManager.Ant ant)
    {
        if (ant == antTarget) return;
        antTarget = ant;
        antTargetId = ant.id;
        hillTarget = null;
        lockTime = 0f;
    }

    // Truck weapons keep their lock; they only switch when the new candidate is clearly better (hysteresis, Docs/Design/TARGET_MODES.md).
    void RetargetIfClearlyBetter(AntManager ants, float range)
    {
        if (Ignoring || ants == null || antTarget == null) return;
        var cand = PickCandidate(ants, range);
        if (cand == null || cand == antTarget) return;
        bool better;
        var mode = TargetModes.Current;
        if (mode == TargetMode.Closest)
        {
            float cur = Vector3.Distance(PivotPosition, antTarget.AimPoint);
            float neu = Vector3.Distance(PivotPosition, cand.AimPoint);
            float gain = cur - neu;
            better = gain >= cur * switchCloserRatio && gain >= switchCloserMeters;
        }
        else if (mode == TargetMode.Fattest) better = cand.health >= antTarget.health * switchHpFactor;
        else better = cand.health * switchHpFactor <= antTarget.health;
        if (better) SetTarget(cand);
    }

    // Nearest anthill whose dome can be hit (truck weapons only; ants come first).
    void FindHill(float range)
    {
        var system = AnthillSystem.Instance;
        if (!truckWeapon || Ignoring || system == null) return;
        float best = float.MaxValue;
        foreach (var h in system.Anthills)
        {
            if (h.IsRuins || h.removed || h.view == null) continue;
            Vector3 p = HillPoint(h);
            float d = (p - PivotPosition).sqrMagnitude;
            if (d < best && CanEngage(p, range)) { best = d; hillTarget = h; }
        }
    }

    // The point of the dome facing the weapon, at about half its height.
    Vector3 HillPoint(Anthill h)
    {
        Vector3 from = PivotPosition;
        Vector3 toward = new Vector3(from.x - h.position.x, 0f, from.z - h.position.z);
        toward = toward.sqrMagnitude > 0.01f ? toward.normalized : Vector3.forward;
        return h.position + toward * (h.radius * 0.55f) + Vector3.up * (h.view.Height * 0.45f);
    }

    // Truck weapons inside the hangar cannot target anything outside its walls (they would shoot through them).
    static readonly RaycastHit[] hangarRays = new RaycastHit[16];

    bool BlockedByHangar(Vector3 point)
    {
        if (!truckWeapon)
        {
            // Base turrets: no target whose line is cut by the hangar (the rounds would hit its roof and walls).
            var all = Hangar.All;
            Vector3 from = PivotPosition, seg = point - from;
            float len = seg.magnitude;
            if (len < 0.1f) return false;
            Vector3 dir = seg / len;
            for (int h = 0; h < all.Count; h++)
            {
                var b = all[h].OuterBounds;
                if (!b.IntersectRay(new Ray(from, dir), out float enter) || enter > len) continue;
                int n = Physics.RaycastNonAlloc(from, dir, hangarRays, len, ~0, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                    if (hangarRays[k].collider.GetComponentInParent<Hangar>() != null) return true;
            }
            return false;
        }
        var gm = GameManager.Instance;
        var hangar = gm != null && gm.baseController != null ? gm.baseController.hangar : null;
        return hangar != null && hangar.IsInside(PivotPosition) && !hangar.IsInside(point);
    }

    // Target switch: could this weapon engage the ant right now (range, elevation limits, hangar)?
    public bool CanTarget(AntManager.Ant ant, float rangeScale = 1f) => weapon != null && Stats != null && !Ignoring && CanEngage(ant.AimPoint, Stats.Range * rangeScale, BodyReach(ant));

    // Truck weapons cannot see through the base walls / a closed gate: no targets behind them unless
    // the line passes over the wall top (towers shoot from above, so they are not checked).
    bool BlockedByBaseWall(Vector3 point)
    {
        if (!truckWeapon) return false;
        var defense = BaseDefense.Instance;
        return defense != null && defense.LineBlocked(PivotPosition, point);
    }

    // Straight-flying rockets (unguided and homing) hit a hill that stands between the truck and the target, so no targets behind terrain.
    // Top-attack missiles arc over it. Samples the ground along the line every ~6 m.
    bool BlockedByTerrain(Vector3 point)
    {
        if (!weapon.rocket || weapon.guidance == WeaponDefinition.Guidance.TopAttack) return false;
        var ants = AntManager.Instance;
        if (ants == null) return false;
        Vector3 from = PivotPosition;
        float dist = Vector3.Distance(from, point);
        if (dist < 14f) return false;
        int steps = Mathf.Min(48, Mathf.CeilToInt(dist / 6f));
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps;
            if (dist * (1f - t) < 4f) break;   // the target stands on the ground
            Vector3 p = Vector3.Lerp(from, point, t);
            if (ants.GroundHeight(p) > p.y + 0.3f) return true;
        }
        return false;
    }

    // In range and inside the elevation limits (not in the dead zone next to the truck).
    // Giants are huge: the range counts to their body edge, not their centre (the gun used to wake only when the truck was under them).
    static float BodyReach(AntManager.Ant a) => a.role.IsGiant ? a.Radius : 0f;

    bool CanEngage(Vector3 point, float range, float bodyReach = 0f)
    {
        Vector3 d = point - PivotPosition;
        float reach = range + bodyReach;
        if (d.x * d.x + d.z * d.z > reach * reach) return false;
        if (BlockedByHangar(point)) return false;
        if (BlockedByBaseWall(point)) return false;
        if (BlockedByTerrain(point)) return false;
        AngleTo(point, out float yaw, out float elevation);
        return elevation >= MinElevation(yaw) - 1f && elevation <= weapon.maxElevation;
    }

    // Where to aim so a projectile meets the target (straight flight at projectileSpeed).
    Vector3 LeadPoint()
    {
        Vector3 origin = PivotPosition;
        Vector3 p = antTarget.AimPoint;
        Vector3 v = antTarget.velocity;
        float speed = Mathf.Max(1f, weapon.LeadSpeed);
        float flight = 0f;
        for (int i = 0; i < 3; i++)
        {
            flight = Vector3.Distance(origin, p) / speed;
            p = antTarget.AimPoint + v * flight;
        }
        if (weapon.rocket && weapon.guidance == WeaponDefinition.Guidance.None)
        {
            // Unguided rockets aim at the ground right under the ant (the blast gets it, a miss does not fly over), not at its body
            // (anthills are aimed by HillPoint and are not affected). Then they sink while coasting: aim a little high.
            var antMgr = AntManager.Instance;
            float ground = (antMgr != null ? antMgr.GroundHeight(p) : antTarget.position.y) + 0.1f;
            if (p.y > ground) p.y = ground;
            p.y += weapon.RocketDrop(flight);
        }
        return p;
    }

    // Yaw / elevation (mount frame, degrees) that point the barrel at 'point'.
    void AngleTo(Vector3 point, out float yaw, out float elevation)
    {
        Vector3 local = Mount.InverseTransformPoint(point);
        Vector3 pivot = Mount.InverseTransformPoint(PivotPosition);
        Vector3 d = local - new Vector3(0f, pivot.y, 0f);
        yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        elevation = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
    }

    void TurnTowards(float wantYaw, float wantElevation, float speed, float dt)
    {
        Yaw = Mathf.MoveTowardsAngle(Yaw, wantYaw, speed * dt);
        Yaw = Mathf.Repeat(Yaw + 180f, 360f) - 180f;
        float min = MinElevation(Yaw);
        wantElevation = Mathf.Clamp(wantElevation, min, weapon.maxElevation);
        Elevation = Mathf.MoveTowards(Elevation, wantElevation, speed * weapon.pitchSpeedFactor * dt);
        // Swinging over the cab lifts the barrel right away (the limit is a hard stop).
        Elevation = Mathf.Clamp(Elevation, min, weapon.maxElevation);
        yawPivot.localRotation = Quaternion.Euler(0f, Yaw, 0f);
        pitchPivot.localRotation = Quaternion.Euler(-Elevation, 0f, 0f);
    }

    // Rounds one trigger pull uses: every barrel of a salvo gun, else one.
    // x2 / x4 guns (not rocket volleys) fire one barrel at a time, in turn with a little randomness: the same damage per
    // second as the old all-barrels-at-once volley, but a rattle instead of a shotgun blast.
    bool Sequential => weapon.salvo && !weapon.rocket && muzzles != null && muzzles.Length > 1;
    int lastMuzzle = -1;

    int SalvoSize => Sequential || UnitMode ? 1 : weapon.salvo && muzzles.Length > 1 ? (weapon.magazine > 0 ? Mathf.Clamp(magLeft, 1, muzzles.Length) : muzzles.Length) : 1;

    void Fire(float range)
    {
        lastUnit = -1;
        var projectiles = ProjectileSystem.Instance;
        if (projectiles == null) return;
        int unitMuzzle = -1;
        if (UnitMode)
        {
            lastUnit = PickUnit();
            if (lastUnit < 0) return;   // every pod is reloading: AfterShot waits for the first one
            int per = muzzles.Length / Units;
            unitMuzzle = lastUnit * per + (UnitSize - unitLeft[lastUnit]) % per;
        }
        int pellets = Mathf.Max(1, weapon.pellets);
        // Truck weapons fire the kind picked for this mount (one round per trigger pull); towers always standard.
        AmmoType ammo = fixedAmmo;
        TruckStats cards = null;
        if (truckWeapon)
        {
            var truck = TruckEntity.Find(ownerId);
            if (truck != null && truck.Ammo != null) ammo = truck.Ammo.Resolve(mountIndex, weapon);
            if (truck != null) cards = truck.Stats;
        }
        float damage = Stats.Damage;
        Vector3 forward = pitchPivot.forward;
        int barrels = SalvoSize;
        lastSalvo = barrels;
        Transform muzzle = pitchPivot;
        for (int k = 0; k < barrels; k++)
        {
            int muzzleIndex = unitMuzzle >= 0 ? unitMuzzle : muzzles.Length > 0 ? (barrels > 1 ? k : nextMuzzle++ % muzzles.Length) : -1;
            if (Sequential && muzzleIndex >= 0 && rng.NextDouble() < 0.3)
            {
                // Now and then a barrel jumps the queue (never the one that just fired).
                int pick = rng.Next(muzzles.Length);
                if (pick != lastMuzzle) muzzleIndex = pick;
            }
            lastMuzzle = muzzleIndex;
            muzzle = muzzleIndex >= 0 ? muzzles[muzzleIndex] : pitchPivot;
            if (rocketStubs != null && muzzleIndex >= 0 && muzzleIndex < rocketStubs.Length && rocketStubs[muzzleIndex] != null)
                rocketStubs[muzzleIndex].gameObject.SetActive(false);
            // Level-up cards: every projectile rolls a crit on its own.
            for (int i = 0; i < pellets; i++)
            {
                float critMul = cards != null ? cards.RollCrit(rng) : 1f;
                bool crit = critMul > 1f;
                float shotDamage = damage * critMul;
                bool freePierce = weapon.piercingChance > 0f && rng.NextDouble() < weapon.piercingChance;
                projectiles.Fire(weapon, ownerId, muzzle.position, SpreadDirection(forward, Stats.Spread), shotDamage, range, ammo, crit, freePierce, antTarget, truckWeapon && TruckWeapons.ManualAim && !TestManualSeeker);
            }
            if (truckWeapon) EjectCasing(muzzle);   // one stream of brass per barrel
            if (k < barrels - 1) projectiles.MuzzleFlash(muzzle.position, forward, weapon.muzzleFlashSize * flashScale);
        }
        if (truckWeapon) ProjectileSystem.NoteShot(ownerId * 32 + mountIndex,muzzle.position, forward, range);
        projectiles.MuzzleFlash(muzzle.position, forward, weapon.muzzleFlashSize * flashScale);
        recoil = 1f;
        ShotsFired++;
        if (truckWeapon) GunFeel(muzzle, barrels);
        // Sound class: rockets, rotary / fast guns, then by caliber (recorded banks, see SFX_AND_LICENSES.md).
        float cal = weapon.CaliberMm;
        Sfx.Id sound;
        float pitch = 1f;
        // Pitch only nudges within a class (+-10%): a big pitch-up turns a gunshot into a pop.
        if (weapon.rocket) { sound = Sfx.Id.ShotRocket; pitch = Mathf.Clamp(1.1f - cal * 0.001f, 0.85f, 1.08f); }
        else if (weapon.fireRate >= 12f && cal < 40f) { sound = Sfx.Id.ShotAuto; pitch = Mathf.Clamp(1.1f - cal * 0.006f, 0.9f, 1.08f); }
        else if (cal >= 76f) { sound = Sfx.Id.ShotBig; pitch = Mathf.Clamp(1.1f - cal * 0.0015f, 0.85f, 1.02f); }
        else if (cal >= 20f || weapon.splashRadius > 0f) { sound = Sfx.Id.ShotCannon; pitch = Mathf.Clamp(1.12f - cal * 0.003f, 0.92f, 1.08f); }
        else { sound = Sfx.Id.ShotRifle; pitch = Mathf.Clamp(1.1f - weapon.damage * 0.008f, 0.92f, 1.08f); }
        float vol = truckWeapon ? 1f : 0.8f;
        if (barrels <= 1) Sfx.Play(sound, muzzle.position, vol, pitch);
        else
        {
            // Salvo (x2 / x4): one report per barrel, each a little off in pitch and delayed by nothing, so the volley sounds
            // thicker and louder than a single gun; the whole thing a touch deeper.
            float deeper = barrels >= 4 ? 0.9f : 0.95f;
            for (int k = 0; k < barrels; k++)
            {
                var mz = muzzles[Mathf.Min(k, muzzles.Length - 1)];
                float jitter = 1f + ((k * 37 % 7) - 3) * 0.012f;
                Sfx.Play(sound, mz.position, vol * (k == 0 ? 1f : 0.55f), pitch * deeper * jitter);
            }
        }
    }

    // Small feel extras for the player's own guns: brass ejection and a light camera kick that grows with caliber.
    void GunFeel(Transform muzzle, int barrels)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.localTruck == null || gm.localTruck.Id != ownerId) return;
        float cal = weapon.CaliberMm;
        if (gm.cameraFollow != null && cal >= 20f && Time.time >= nextKick)
        {
            nextKick = Time.time + 0.08f;
            gm.cameraFollow.Shake(Mathf.Clamp(cal * 0.0016f * (1f + 0.25f * (barrels - 1)), 0.02f, 0.14f));
        }
    }
    float nextKick;

    // Spent brass from one barrel (the local player's truck only). Barrels left / right of the mount's axis throw it
    // to their own side, so a x2 / x4 gun shows 2 / 4 streams; a single barrel ejects to the right.
    void EjectCasing(Transform muzzle)
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.localTruck == null || gm.localTruck.Id != ownerId || weapon.rocket) return;
        float lateral = Vector3.Dot(muzzle.position - pitchPivot.position, pitchPivot.right);
        Vector3 side = pitchPivot.right * (lateral < -0.05f ? -1f : 1f);
        ImpactFx.Casing(muzzle.position - pitchPivot.forward * 0.2f, side, weapon.CaliberMm, weapon.pellets > 1);
    }

    // Coaxial PKTs: own timer (coax rate x guns), own belt and reload, standard rounds, no splash.
    void TickCoax(float dt)
    {
        var projectiles = ProjectileSystem.Instance;
        if (projectiles == null) return;
        if (coaxDef == null)
        {
            coaxDef = Instantiate(weapon);
            coaxDef.damage = weapon.coaxDamage; coaxDef.pellets = 1; coaxDef.splashRadius = 0f; coaxDef.piercingChance = 0f; coaxDef.magazine = 0;
            coaxDef.caliberMm = 7.62f; coaxDef.spread = 4f * WeaponDefinition.SpreadScale; coaxDef.tracerWidth = 0.05f; coaxDef.tracerLength = 1.1f; coaxDef.muzzleFlashSize = 0.22f; coaxDef.coaxCount = 0;
            coaxLeft = Mathf.Max(1, weapon.coaxMagazine);
        }
        // Empty belt: reload (runs whether or not it is shooting), then a full belt again.
        if (coaxLeft <= 0)
        {
            if (coaxReloadUntil <= 0f) { coaxReloadStart = Time.time; coaxReloadUntil = Time.time + weapon.coaxReload; }
            if (Time.time < coaxReloadUntil) return;
            coaxLeft = Mathf.Max(1, weapon.coaxMagazine);
            coaxReloadUntil = 0f;
        }
        if (!coaxWants) { coaxAcc = Mathf.Min(coaxAcc, 1f); return; }
        TruckStats cards = null;
        if (truckWeapon) { var truck = TruckEntity.Find(ownerId); if (truck != null) cards = truck.Stats; }
        Vector3 forward = pitchPivot.forward;
        coaxAcc += weapon.coaxRate * weapon.coaxCount * dt;
        while (coaxAcc >= 1f && coaxLeft > 0)
        {
            coaxAcc -= 1f;
            coaxLeft--;
            var m = coaxMuzzles[coaxNext++ % coaxMuzzles.Length];
            float dmg = coaxDef.damage * (Stats.Damage / Mathf.Max(0.01f, weapon.damage));   // cards scale it like the main gun
            projectiles.Fire(coaxDef, ownerId, m.position, SpreadDirection(forward, coaxDef.spread), dmg * (cards != null ? cards.RollCrit(rng) : 1f), coaxRange, AmmoType.Standard, false, false, antTarget);
            projectiles.MuzzleFlash(m.position, forward, coaxDef.muzzleFlashSize * flashScale);
        }
        if (coaxLeft <= 0) coaxAcc = 0f;
    }

    // Does the barrel line pass through a live, engageable ant within range right now (slew fire)?
    bool BarrelOnAnyAnt(float range)
    {
        var ants = AntManager.Instance;
        if (ants == null) return false;
        Vector3 from = PivotPosition;
        Vector3 forward = pitchPivot.forward;
        float spreadTan = Mathf.Tan(Mathf.Min(Stats.Spread * 0.5f, 8f) * Mathf.Deg2Rad);
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            if (a.Hidden) continue;
            Vector3 d = a.AimPoint - from;
            if (d.x * d.x + d.z * d.z > range * range) continue;
            float along = Vector3.Dot(d, forward);
            if (along <= 0f) continue;
            float off = (d - forward * along).magnitude;
            if (off <= a.Radius * slewHitRadii + along * spreadTan && CanEngage(a.AimPoint, range, BodyReach(a))) return true;
        }
        return false;
    }

    // Ant targets: the cone widens to cover the ant's body at its distance (close ants = wide), so a gun turning onto a
    // near ant starts shooting before the exact lock. Far ants fall back to FireTolerance.
    float EarlyFireTolerance(Vector3 point)
    {
        float dist = Mathf.Max(1f, Vector3.Distance(PivotPosition, point));
        float body = Mathf.Atan(antTarget.Radius * earlyFireBodyRadii / dist) * Mathf.Rad2Deg;
        return Mathf.Max(FireTolerance, Mathf.Min(earlyFireMaxAngle, body));
    }

    // Wide shotgun cones must not make the turret fire while far off target: cap the gate.
    float FireTolerance => Mathf.Max(aimTolerance, Mathf.Min(Stats.Spread * 0.5f, 8f));

    // Uniform random direction inside a cone of full angle 'spread' around 'forward'.
    Vector3 SpreadDirection(Vector3 forward, float spread)
    {
        float half = Mathf.Max(0f, spread) * 0.5f * Mathf.Deg2Rad;
        if (half <= 0f) return forward;
        float cosTheta = 1f - (float)rng.NextDouble() * (1f - Mathf.Cos(half));
        float sinTheta = Mathf.Sqrt(Mathf.Max(0f, 1f - cosTheta * cosTheta));
        float phi = (float)rng.NextDouble() * Mathf.PI * 2f;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
        right.Normalize();
        Vector3 up = Vector3.Cross(forward, right);
        return (forward * cosTheta + (right * Mathf.Cos(phi) + up * Mathf.Sin(phi)) * sinTheta).normalized;
    }

    // Snap back to the rest pose (new weapon installed, truck respawned).
    public void ResetAim()
    {
        Yaw = 0f;
        Elevation = weapon != null ? Mathf.Max(0f, MinElevation(0f)) : 0f;   // never rest aimed into the cab
        antTarget = null;
        hillTarget = null;
        if (yawPivot != null) yawPivot.localRotation = Quaternion.identity;
        if (pitchPivot != null) pitchPivot.localRotation = Quaternion.Euler(-Elevation, 0f, 0f);
    }
}
