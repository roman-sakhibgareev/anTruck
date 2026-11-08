using UnityEngine;

// Hidden trucks and towing. A truck is found when the local truck drives close (its cover sinks
// away), hooked with E to the rear hitch of the player's truck with a rigid A-frame tow bar, and
// delivered by towing it into the base. A delivered model is unlocked for good
// (BaseState.unlockedTrucks). The towed truck is not simulated: it is placed behind the tower
// every frame like a drawbar trailer (it pivots at the hitch and its rear axle follows), which is
// stable and cannot tear the player's truck around.
public class HiddenTruckSystem : MonoBehaviour
{
    // Prompt for the HUD (null = none); rewritten every frame.
    public static string Hint { get; private set; }

    public GameManager game;
    public BaseController baseController;
    [Tooltip("TowBar prefab per TruckSpecs.All index (the bar fits the towing truck).")]
    public GameObject[] towBars = new GameObject[0];
    [Tooltip("A truck this close (m) uncovers the hidden one.")]
    public float revealRadius = 12f;
    [Tooltip("Hitch to the towed truck's front eyes, m.")]
    public float hookRange = 8f;
    public float hintRange = 30f;
    [Tooltip("The player's truck this close (m) to the wild truck can climb into it (Q).")]
    public float boardRange = 11f;
    [Tooltip("Extra drag on the towing truck.")]
    public float towDamping = 0.2f;
    public float maxTrailerAngle = 75f;

    HiddenTruckSite[] sites = new HiddenTruckSite[0];
    HiddenTruckSite towed;
    GameObject bar;
    Vector3 axle, heading;
    float armLength, savedDamping;

    public bool IsTowing => towed != null;
    public HiddenTruckSite[] Sites => sites;

    TruckEntity Tower => game.LocalTruck;
    TruckSpec TowerSpec => TruckSpecs.Get(Tower.State.modelId);

    void Awake()
    {
        var originals = FindObjectsByType<HiddenTruckSite>(FindObjectsInactive.Include);
        var all = new System.Collections.Generic.List<HiddenTruckSite>(originals);
        // Extra spots in POIs: every truck type also stands in ExtraCopies more places (clones of its site, placed by HiddenTruckPlacer).
        foreach (var o in originals)
        {
            for (int c = 1; c <= ExtraCopies; c++)
            {
                var go = Instantiate(o.gameObject, o.transform.position, o.transform.rotation, o.transform.parent);
                go.name = o.name + "_x" + c;
                var site = go.GetComponent<HiddenTruckSite>();
                site.copy = c;
                all.Add(site);
            }
        }
        sites = all.ToArray();
        live = sites;
    }

    // Trucks the player climbed out of (SecretVehicle.LeaveBehind): parked copies that can be towed like a found truck.
    // Not saved; gone on new game / load. `live` = map sites + these, what the tow code looks at.
    readonly System.Collections.Generic.List<HiddenTruckSite> parked = new System.Collections.Generic.List<HiddenTruckSite>();
    HiddenTruckSite[] live = new HiddenTruckSite[0];

    public void AddParked(GameObject holder, string truckId, BoxCollider box, SecretVehicle vehicle)
    {
        var site = holder.AddComponent<HiddenTruckSite>();
        site.truckId = truckId;
        site.truck = holder.transform;
        site.truckBox = box;
        site.parkedVehicle = vehicle;
        site.Reveal();
        parked.Add(site);
        RebuildLive();
    }

    void RebuildLive()
    {
        parked.RemoveAll(p => p == null);
        var l = new System.Collections.Generic.List<HiddenTruckSite>(sites);
        l.AddRange(parked);
        live = l.ToArray();
    }

    public const int ExtraCopies = 0;       // 0 = one unique truck of each type on the map (2 extra POI copies were tried 2026-11-08 and removed)
    const int SpareBio = 400;               // reward for towing / boarding a truck type you already own

    // New game / loaded save: put every truck on its spot (saved ones where they were, the rest
    // rolled from the game's seed), then reset the phases like Refresh.
    public void Arrange(HiddenTruckSave[] saved)
    {
        HiddenTruckPlacer.Arrange(sites, saved, game);
        arranged = true;
        Refresh();
    }

    bool arranged;

    // Null before the first Arrange (the scene positions are not a game's spots).
    public HiddenTruckSave[] CaptureSpots() => arranged ? HiddenTruckPlacer.Capture(sites) : null;

    // After a new game / a loaded save: delivered trucks are gone, the rest are hidden again.
    public void Refresh()
    {
        Drop(false);
        foreach (var p in parked) if (p != null) Destroy(p.gameObject);
        parked.Clear();
        RebuildLive();
        foreach (var s in sites)
        {
            if (s.Unplaced) { s.SetDelivered(); continue; }
            // Extra copies are always back under cover on load (they "respawn"); only the scene's own site is gone once owned.
            if (s.copy == 0 && baseController.IsTruckUnlocked(s.truckId)) s.SetDelivered();
            else s.ResetToHidden();
        }
    }

    void Update()
    {
        Hint = null;
        if (game == null || !game.IsStarted || game.IsPaused) return;
        var tower = Tower;
        if (!tower.IsAlive)
        {
            if (towed != null) Drop(true);
            return;
        }

        if (parked.Count > 0 && parked.Exists(p => p == null)) RebuildLive();
        Vector3 tp = tower.transform.position;
        foreach (var s in live)
        {
            if (s.PhaseNow != HiddenTruckSite.Phase.Hidden) continue;
            if (Flat(s.transform.position - tp).magnitude > revealRadius) continue;
            s.Reveal();
            game.ui.ShowToast($"Под укрытием грузовик: {s.Spec.name}");
        }

        if (towed != null)
        {
            Hint = "<b>E</b> — отцепить    |    довези грузовик до базы";
            return;
        }
        Hint = FindHookHint(tower);
    }

    string FindHookHint(TruckEntity tower)
    {
        Vector3 pintle = HitchOf(tower, out _);
        HiddenTruckSite near = null;
        float best = hintRange;
        foreach (var s in live)
        {
            if (s.PhaseNow != HiddenTruckSite.Phase.Revealed) continue;
            float d = Flat(EyeWorld(s) - pintle).magnitude;
            if (d < best) { best = d; near = s; }
        }
        if (near == null) return null;
        string board = BoardableNear(tower) != null ? "    |    <b>Q</b> — сесть за руль" : "";
        if (best <= hookRange) return $"<b>E</b> — взять {near.Spec.name} на буксир" + board;
        return $"{near.Spec.name}: подъедь кормой к передку грузовика" + board;
    }

    // A revealed wild truck within boarding reach of the player's truck (null = none).
    HiddenTruckSite BoardableNear(TruckEntity tower)
    {
        HiddenTruckSite best = null;
        float bestD = boardRange;
        foreach (var s in live)
        {
            if (s.PhaseNow != HiddenTruckSite.Phase.Revealed || s.truck == null || s.parkedVehicle != null) continue;
            float d = Flat(s.truck.position - tower.transform.position).magnitude;
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    // Q: climb into the wild truck next to the player's truck. Like the secret vehicles: the chassis is unlocked for good,
    // the truck switches to it with a full tank, the old one stays parked where it was (E climbs back in). Towing is the
    // other way to get a truck (E). True = used.
    public bool HandleBoard(TruckEntity truck)
    {
        if (game == null || truck != game.LocalTruck || !truck.IsAlive || truck.Chassis == null || truck.Loadout.Previewing) return false;
        if (towed != null) { game.ui.ShowToast("Сначала отцепи буксируемый грузовик"); return true; }
        var site = BoardableNear(truck);
        if (site == null) return false;
        var spec = site.Spec;
        Vector3 at = site.truck.position;
        Quaternion rot = Quaternion.Euler(0f, site.truck.eulerAngles.y, 0f);
        if (!baseController.UnlockTruck(site.truckId)) game.biomass.Drop(at + Vector3.up * 1f, SpareBio);
        SecretVehicle.LeaveBehind(truck, at);
        site.SetDelivered();
        SecretVehicle.CurrentOrigin = site;
        truck.Chassis.Select(site.truckId);
        var body = truck.Body;
        if (body != null)
        {
            body.position = at + Vector3.up * 1.0f;
            body.rotation = rot;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            truck.transform.SetPositionAndRotation(body.position, body.rotation);
        }
        if (truck.Fuel != null) truck.Fuel.Fill();
        game.ui.ShowToast($"{spec.name}: ты за рулём, бак полный");
        Sfx.Play2D(Sfx.Id.Click);
        game.Save();
        return true;
    }

    // Where a towed truck hooks on: the last gun trailer's rear coupling when there is one, else the truck's own hitch.
    Vector3 HitchOf(TruckEntity tower, out Vector3 fwd)
    {
        var trailers = tower.GetComponent<TruckTrailers>();
        if (trailers != null && trailers.RearHook(out Vector3 pos, out fwd)) return pos;
        fwd = Flat(tower.transform.forward).normalized;
        return tower.transform.TransformPoint(TowerSpec.pintle);
    }

    Vector3 EyeWorld(HiddenTruckSite s) => s.truck.TransformPoint(s.Spec.eyeMid);

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // E: unhook when towing, otherwise hook the revealed truck in reach. True = the key was used.
    public bool HandleInteract(TruckEntity truck)
    {
        if (game == null || truck != game.LocalTruck) return false;
        if (towed != null)
        {
            Drop(true);
            return true;
        }
        Vector3 pintle = HitchOf(truck, out _);
        HiddenTruckSite best = null;
        float bestD = hookRange;
        foreach (var s in live)
        {
            if (s.PhaseNow != HiddenTruckSite.Phase.Revealed) continue;
            float d = Flat(EyeWorld(s) - pintle).magnitude;
            if (d < bestD) { bestD = d; best = s; }
        }
        if (best == null) return false;
        Hook(truck, best);
        return true;
    }

    void Hook(TruckEntity tower, HiddenTruckSite site)
    {
        var tspec = TowerSpec;
        var spec = site.Spec;
        towed = site;
        site.SetTowed(true);
        if (site.parkedVehicle != null) site.parkedVehicle.enabled = false;   // no boarding while hooked
        Vector3 pintle = HitchOf(tower, out heading);
        armLength = tspec.barLength + spec.eyeMid.z - spec.rearAxleZ;
        axle = pintle - heading * armLength;

        int index = TruckSpecs.IndexOf(tspec.id);
        var prefab = index < towBars.Length ? towBars[index] : null;
        if (prefab != null) bar = Instantiate(prefab);

        savedDamping = tower.Body.linearDamping;
        tower.Body.linearDamping = savedDamping + towDamping;
        PlaceTowed(tower, tspec, site);
        CollectWheels(site);
        game.ui.ShowToast($"{spec.name} на буксире — вези на базу");
        Sfx.Play2D(Sfx.Id.Click);
    }

    void Drop(bool toast)
    {
        if (towed == null) return;
        towed.SetTowed(false);
        if (towed.parkedVehicle != null) towed.parkedVehicle.enabled = true;
        towed = null;
        if (bar != null) Destroy(bar);
        bar = null;
        if (Tower != null && Tower.Body != null) Tower.Body.linearDamping = savedDamping;
        if (toast) game.ui.ShowToast("Грузовик отцеплен");
    }

    void LateUpdate()
    {
        if (towed == null) return;
        var tower = Tower;
        if (!tower.IsAlive) return;
        var tspec = TowerSpec;
        Vector3 pintle = HitchOf(tower, out Vector3 towerFwd);

        // Drawbar trailer: the heading points from the rear axle to the hitch, the axle then
        // trails at the arm length behind the hitch.
        Vector3 toHitch = Flat(pintle - axle);
        if (toHitch.sqrMagnitude > 0.01f) heading = toHitch.normalized;
        float angle = Mathf.Clamp(Vector3.SignedAngle(towerFwd, heading, Vector3.up), -maxTrailerAngle, maxTrailerAngle);
        heading = Quaternion.AngleAxis(angle, Vector3.up) * towerFwd;
        axle = Flat(pintle) - heading * armLength;
        PlaceTowed(tower, tspec, towed);
        SpinWheels();

        Vector3 center = towed.truck.position;
        if (baseController.IsInside(center)) Deliver();
    }

    // The towed truck is placed, not simulated: its wheels roll by the distance it travelled along its heading.
    struct RollingWheel { public Transform mesh; public Quaternion rest; public float radius; public Vector3 lastMark; public bool hasMark; }
    readonly System.Collections.Generic.List<RollingWheel> wheels = new System.Collections.Generic.List<RollingWheel>();
    Vector3 lastTowedPos;
    float rolled;   // metres

    void CollectWheels(HiddenTruckSite site)
    {
        wheels.Clear();
        rolled = 0f;
        lastTowedPos = site.truck.position;
        foreach (var t in site.truck.GetComponentsInChildren<Transform>())
        {
            if (!t.name.Contains("_Wheel_")) continue;
            var mf = t.GetComponent<MeshFilter>();
            float r = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.extents.y * Mathf.Abs(t.lossyScale.y) : 0.5f;
            wheels.Add(new RollingWheel { mesh = t, rest = t.localRotation, radius = Mathf.Max(0.1f, r) });
        }
    }

    void SpinWheels()
    {
        Vector3 pos = towed.truck.position;
        rolled += Vector3.Dot(pos - lastTowedPos, towed.truck.forward);
        lastTowedPos = pos;
        var tracks = TyreTracks.Instance;
        for (int i = 0; i < wheels.Count; i++)
        {
            var w = wheels[i];
            if (w.mesh == null) continue;
            w.mesh.localRotation = w.rest * Quaternion.AngleAxis(rolled / w.radius * Mathf.Rad2Deg, Vector3.right);
            if (tracks != null)
            {
                // The towed truck is not simulated, so its tyres leave ruts here: a segment under each wheel as it rolls.
                Vector3 wp = w.mesh.position;
                Vector3 ground = new Vector3(wp.x, GroundY(wp), wp.z);
                if (!w.hasMark) { w.lastMark = ground; w.hasMark = true; }
                else if (tracks.AddSegment(w.lastMark, ground, towed.truck.up, Surfaces.At(ground), false)) w.lastMark = ground;
                wheels[i] = w;
            }
        }
    }

    void PlaceTowed(TruckEntity tower, TruckSpec tspec, HiddenTruckSite site)
    {
        var spec = site.Spec;
        Vector3 pintle = HitchOf(tower, out _);
        Vector3 center = axle - heading * spec.rearAxleZ;
        float yRear = GroundY(axle);
        float yFront = GroundY(axle + heading * (spec.eyeMid.z - spec.rearAxleZ));
        float slope = (yFront - yRear) / Mathf.Max(0.1f, spec.eyeMid.z - spec.rearAxleZ);
        float yCenter = yRear + slope * -spec.rearAxleZ;
        Vector3 forward = new Vector3(heading.x, slope, heading.z).normalized;
        site.truck.SetPositionAndRotation(new Vector3(center.x, yCenter, center.z), Quaternion.LookRotation(forward, Vector3.up));

        if (bar != null)
        {
            Vector3 eye = site.truck.TransformPoint(spec.eyeMid);
            Vector3 along = eye - pintle;
            if (along.sqrMagnitude > 0.01f)
                bar.transform.SetPositionAndRotation(pintle, Quaternion.LookRotation(-along.normalized, Vector3.up));
        }
    }

    static float GroundY(Vector3 p)
    {
        var t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(p) + t.transform.position.y : p.y;
    }

    void Deliver()
    {
        var site = towed;
        Drop(false);
        if (site.parkedVehicle != null)
        {
            // Your own old truck: nothing new to unlock, it just stays at the base's edge as scenery.
            site.SetDelivered();
            game.ui.ShowToast($"{site.Spec.name} оставлен на базе");
            Sfx.Play2D(Sfx.Id.Unload);
            Destroy(site.gameObject);
            return;
        }
        site.SetDelivered();
        bool isNew = baseController.UnlockTruck(site.truckId);
        game.ui.ShowToast(isNew
            ? $"{site.Spec.name} доставлен на базу — теперь доступен в гараже!"
            : $"{site.Spec.name} доставлен на базу — запчасти: +{SpareBio} био");
        if (!isNew) game.biomass.Drop(site.truck.position + Vector3.up * 1f, SpareBio);
        Sfx.Play2D(Sfx.Id.Unload);
        game.Save();
    }
}
