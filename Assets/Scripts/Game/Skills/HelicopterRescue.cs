using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class RescueState
{
    public int phase;
    public Vector3 pickup, delivery, helicopter, truckPosition;
    public Quaternion truckRotation = Quaternion.identity, heading = Quaternion.identity;
    public Vector3 truckVelocity, truckAngularVelocity;
    public float[] ropeLengths;
    public float flightSpeed;
    public float remaining = 300f, clearTime, standingTime, cruiseHeight;
}

// Mission state belongs to TruckState so an airborne truck survives saving and loading.
public sealed class HelicopterRescue : MonoBehaviour
{
    enum Phase { Inactive, Approach, Waiting, Lifting, Returning, Lowering, Departing }
    TruckEntity truck;
    RescueState Data => truck.State.rescue ?? (truck.State.rescue = new RescueState());
    public bool Active => truck != null && Data.phase != 0;
    public bool Attached => truck != null && Data.phase >= 3 && Data.phase <= 5;
    public float Remaining => Active && Data.phase <= 2 ? Data.remaining : 0f;
    public string Status => !Active ? "" : Data.phase == 1 ? "ПОДЛЁТ" : Data.phase == 2 ? (Enemies(Data.pickup) > 0 ? "ЗАЧИСТИТЕ ЗОНУ" : "К ТОЧКЕ ЭВАКУАЦИИ") : Data.phase == 3 ? "ПОДЪЁМ" : Data.phase == 4 ? "НА БАЗУ" : Data.phase == 5 ? "СПУСК" : "ВЫЛЕТ";
    GameObject view, marker;
    Transform mainRotor, tailRotor;
    readonly Transform[] slingSockets = new Transform[4];
    readonly LineRenderer[] ropes = new LineRenderer[4];
    readonly List<AntManager.Ant> enemies = new List<AntManager.Ant>();
    bool locked, oldKinematic, oldCar, oldWeapons, oldCollisions;
    Rigidbody slingAnchor;
    readonly ConfigurableJoint[] joints = new ConfigurableJoint[4];
    Material steel, beacon;
    AudioSource rotorAudio;
    AudioClip rotorClip;
    float markerPulse;
    float height => Mathf.Max(2f, truck.hullCenter.y + truck.hullSize.y * .5f);
    float hover => height * 2f;
    void Awake() { truck = GetComponent<TruckEntity>(); }
    void Start() { Restore(); }
    public void Restore() { Unlock(); if (Attached) { EnsureVisuals(); SetTruck(Data.truckPosition); Lock(); truck.Body.linearVelocity = Data.truckVelocity; truck.Body.angularVelocity = Data.truckAngularVelocity; } }
    public bool Dispatch()
    {
        if (Active || truck.State.convoyEscaping) return false;
        if (!FindPickup(out var pickup) || !FindDelivery(out var delivery))
        { GameManager.Instance?.ui?.ShowToast("Нет свободной площадки для эвакуации"); return false; }
        truck.State.rescue = new RescueState { phase = 1, pickup = pickup, delivery = delivery,
            helicopter = pickup + new Vector3(0, hover + 40f, -150f), cruiseHeight = RouteHeight(pickup, delivery) };
        return true;
    }
    int Enemies(Vector3 at)
    {
        var ants = AntManager.Instance;
        if (ants == null) return 0;
        enemies.Clear(); ants.QueryRadius(at, 30f, enemies);
        int n = 0; foreach (var ant in enemies) if (ant.alive) n++;
        return n;
    }
    bool FindPickup(out Vector3 best)
    {
        best = default; int score = int.MaxValue; bool found = false;
        for (int radius = 15; radius <= 60; radius += 5)
            for (int a = 0; a < 24; a++)
            {
                float angle = a * Mathf.PI / 12f;
                var p = truck.transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (!Site(p, out p)) continue;
                int s = Enemies(p) * 1000 + radius;
                if (s < score) { score = s; best = p; found = true; }
            }
        return found;
    }
    bool FindDelivery(out Vector3 best)
    {
        best = default; var b = GameManager.Instance?.baseController;
        if (b == null) return false;
        for (int r = 0; r < 60; r += 6)
            for (int a = 0; a < 24; a++)
            {
                float angle = a * Mathf.PI / 12f;
                var local = new Vector3(Mathf.Cos(angle) * r, 0, Mathf.Sin(angle) * r);
                if (Mathf.Abs(local.x) > b.innerHalfSize.x - 8 || Mathf.Abs(local.z) > b.innerHalfSize.y - 8) continue;
                var candidate = b.transform.TransformPoint(local);
                if (BaseSpace(candidate) && Site(candidate, out best)) return true;
            }
        return false;
    }
    bool BaseSpace(Vector3 p)
    {
        float margin = truck.hullSize.magnitude * .5f + 2f;
        foreach (var h in Hangar.All)
        {
            var b = h.OuterBounds; b.Expand(margin * 2f);
            if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return false;
        }
        if (BaseDefense.Instance != null) foreach (var s in BaseDefense.Instance.Structures)
            if (!s.inactive && s.FlatDistance(p) < margin) return false;
        return true;
    }
    bool Ground(Collider c) => c is TerrainCollider || (c.name == nameof(TestPolygon) && TestPolygon.Contains(c.bounds.center + Vector3.up * 2f));
    bool Site(Vector3 p, out Vector3 ground)
    {
        ground = p; float low = float.MaxValue, high = float.MinValue;
        float x = truck.hullSize.x * .5f + 2f, z = truck.hullSize.z * .5f + 2f;
        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
        {
            var ray = new Vector3(p.x + i * x, p.y + 120f, p.z + j * z);
            var hits = Physics.RaycastAll(ray, Vector3.down, 300f, ~0, QueryTriggerInteraction.Ignore);
            bool hit = false; RaycastHit chosen = default; float distance = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(truck.transform) || h.collider.GetComponentInParent<TruckEntity>() != null) continue;
                if (!Ground(h.collider)) continue;
                if (h.distance < distance) { chosen = h; distance = h.distance; hit = true; }
            }
            if (!hit || Vector3.Angle(chosen.normal, Vector3.up) > 5f) return false;
            low = Mathf.Min(low, chosen.point.y); high = Mathf.Max(high, chosen.point.y);
        }
        if (high - low > .4f) return false;
        ground.y = high;
        var overlaps = Physics.OverlapBox(ground + Vector3.up * (height + 20f), new Vector3(x, height + 19.8f, z), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        foreach (var c in overlaps)
        {
            if (c.transform.IsChildOf(truck.transform) || Ground(c)) continue;
            // Ants do not block the base destination; their safety radius is checked separately at pickup.
            if (c.GetComponentInParent<TruckEntity>() != null) return false;
            if (c.GetComponentInParent<HelicopterRescue>() != null) continue;
            if (c.gameObject.layer == LayerMask.NameToLayer("Ant")) continue;
            return false;
        }
        return true;
    }
    void Update()
    {
        if (!Active) return;
        if (!truck.IsAlive) { Cancel(); return; }
        EnsureVisuals();
        float dt = Time.deltaTime; var d = Data;
        var target = d.helicopter;
        switch ((Phase)d.phase)
        {
            case Phase.Approach:
                target = d.pickup + Vector3.up * (hover + 30f);
                if (Vector3.Distance(target, d.helicopter) < 1f) d.phase = 2;
                break;
            case Phase.Waiting:
                d.remaining -= dt;
                if (d.remaining <= 0) { d.phase = 6; break; }
                bool clear = Enemies(d.pickup) == 0;
                d.clearTime = clear ? d.clearTime + dt : 0;
                target = d.pickup + Vector3.up * (hover + (d.clearTime >= 3f ? 0f : 30f));
                bool ready = d.clearTime >= 3 && Vector3.Distance(target, d.helicopter) < .3f
                    && Vector3.Distance(truck.transform.position, d.pickup) < 2f && truck.Speed < .6f
                    && Vector3.Dot(truck.transform.up, Vector3.up) > .95f;
                d.standingTime = ready ? d.standingTime + dt : 0;
                if (d.standingTime >= 2) { d.phase = 3; d.truckRotation = Quaternion.Euler(0, truck.transform.eulerAngles.y, 0); Lock(); }
                break;
            case Phase.Lifting:
                target = new Vector3(d.pickup.x, Mathf.Max(d.cruiseHeight, d.pickup.y + hover + 45f), d.pickup.z);
                if (Vector3.Distance(target, d.helicopter) < 1f) d.phase = 4;
                break;
            case Phase.Returning:
                target = new Vector3(d.delivery.x, Mathf.Max(d.cruiseHeight, d.delivery.y + hover + 45f), d.delivery.z);
                target.y = Mathf.Max(target.y, GroundBelow(d.helicopter) + hover + 35f);
                if (Vector2.Distance(new Vector2(target.x, target.z), new Vector2(d.helicopter.x, d.helicopter.z)) < 1f) d.phase = 5;
                break;
            case Phase.Lowering:
                Vector3 site = d.delivery;
                if (!BaseSpace(d.delivery) || !Site(d.delivery, out site))
                {
                    if (FindDelivery(out var replacement)) { d.delivery = replacement; d.phase = 4; }
                    target = d.helicopter + Vector3.up * Mathf.Max(0, d.delivery.y + hover + 45f - d.helicopter.y);
                    break;
                }
                d.delivery = site; target = site + Vector3.up * hover;
                if (Vector3.Distance(target, d.helicopter) < .1f)
                { SetTruck(site + Vector3.up * .1f); Unlock(); d.phase = 6; }
                break;
            case Phase.Departing:
                target = d.delivery + new Vector3(0, 100f, 200f);
                if (Vector3.Distance(target, d.helicopter) < 2) { Cancel(); return; }
                break;
        }
        Vector3 direction = target - d.helicopter;
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (flat.sqrMagnitude > 1f) d.heading = Quaternion.RotateTowards(d.heading, Quaternion.LookRotation(flat), 45f * dt);
        float limit = d.phase == 4 || d.phase == 1 || d.phase == 6 ? 70f : 5f;
        // Turn the nose before translating horizontally; a transport helicopter must not strafe to base.
        bool turning = flat.sqrMagnitude > 1f && Vector3.Angle(d.heading * Vector3.forward, flat) > 8f;
        if (turning) limit = 0f;
        float braking = Mathf.Sqrt(Mathf.Max(0f, 16f * direction.magnitude));
        d.flightSpeed = Mathf.MoveTowards(d.flightSpeed, Mathf.Min(limit, braking), 8f * dt);
        var moveTarget = turning ? new Vector3(d.helicopter.x, target.y, d.helicopter.z) : target;
        d.helicopter = Vector3.MoveTowards(d.helicopter, moveTarget, d.flightSpeed * dt);
        view.transform.SetPositionAndRotation(d.helicopter, d.heading);
        if (Attached)
        {
            Lock(); d.truckPosition = truck.transform.position; d.truckRotation = truck.transform.rotation;
            d.truckVelocity = truck.Body.linearVelocity; d.truckAngularVelocity = truck.Body.angularVelocity;
        }
        marker.SetActive(d.phase <= 2); marker.transform.position = d.pickup + Vector3.up * .15f;
        if (rotorAudio != null) rotorAudio.volume = GameManager.Instance.IsPaused ? 0f : .7f * Sfx.MasterVolume;
        markerPulse += dt; marker.transform.localScale = Vector3.one * (1f + Mathf.Sin(markerPulse * 2f) * .025f);
        if (mainRotor != null) mainRotor.Rotate(Vector3.up, 1300f * dt, Space.World);
        if (tailRotor != null) tailRotor.Rotate(view.transform.right, 1800f * dt, Space.World);
        for (int i = 0; i < 4; i++)
        {
            float deployment = Attached ? 1f : d.phase == 2 ? Mathf.Clamp01(d.standingTime / 2f) : 0f;
            ropes[i].enabled = deployment > 0f;
            if (deployment <= 0f) continue;
            float sx = (i % 2 == 0 ? -1 : 1) * truck.hullSize.x * .4f;
            float sz = (i < 2 ? -1 : 1) * truck.hullSize.z * .35f;
            Vector3 anchor = RopeAnchor(i);
            Vector3 hook = truck.transform.TransformPoint(new Vector3(sx, height, sz));
            ropes[i].SetPosition(0, anchor);
            ropes[i].SetPosition(1, Vector3.Lerp(anchor, hook, deployment));
        }
    }
        float RouteHeight(Vector3 from, Vector3 to)
    {
        float top = Mathf.Max(from.y, to.y);
        // Sample the entire corridor before carrying the truck, including solid rooftops.
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / 10f));
        for (int i = 0; i <= steps; i++)
        {
            Vector3 at = Vector3.Lerp(from, to, (float)i / steps);
            foreach (var hit in Physics.SphereCastAll(new Vector3(at.x, 2000f, at.z), 5f, Vector3.down, 2500f, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(truck.transform)) top = Mathf.Max(top, hit.point.y);
        }
        return top + hover + 35f;
    }
    float GroundBelow(Vector3 p) => AntManager.Instance != null ? AntManager.Instance.GroundHeight(p) : p.y - 100f;
    void SetTruck(Vector3 p)
    {
        truck.transform.SetPositionAndRotation(p, Data.truckRotation);
        if (truck.Body != null) { truck.Body.position = p; truck.Body.rotation = Data.truckRotation; }
    }
    Vector3 RopeAnchor(int i) => slingSockets[i] != null ? slingSockets[i].position : view.transform.TransformPoint(new Vector3((i % 2 == 0 ? -1 : 1) * truck.hullSize.x * .4f, 0, (i < 2 ? -1 : 1) * truck.hullSize.z * .35f));
    void Lock()
    {
        if (locked) return;
        locked = true;
        EnsureVisuals();
        if (truck.Body != null)
        {
            oldKinematic = truck.Body.isKinematic; oldCollisions = truck.Body.detectCollisions;
            truck.Body.isKinematic = false; truck.Body.detectCollisions = false;
            for (int i = 0; i < 4; i++)
            {
                var joint = truck.gameObject.AddComponent<ConfigurableJoint>(); joints[i] = joint;
                joint.autoConfigureConnectedAnchor = false; joint.connectedBody = slingAnchor;
                float x = (i % 2 == 0 ? -1 : 1) * truck.hullSize.x * .4f;
                float z = (i < 2 ? -1 : 1) * truck.hullSize.z * .35f;
                joint.anchor = new Vector3(x, height, z); joint.connectedAnchor = view.transform.InverseTransformPoint(RopeAnchor(i));
                joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
                if (Data.ropeLengths == null || Data.ropeLengths.Length != 4) Data.ropeLengths = new float[4];
                if (Data.ropeLengths[i] <= 0f) Data.ropeLengths[i] = Mathf.Max(.5f, Vector3.Distance(truck.transform.TransformPoint(joint.anchor), RopeAnchor(i)));
                joint.linearLimit = new SoftJointLimit { limit = Data.ropeLengths[i] };
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = .15f; joint.projectionAngle = 5f;
                joint.enableCollision = false; joint.connectedMassScale = 0f;
            }
        }
        if (truck.Car != null) { oldCar = truck.Car.enabled; truck.Car.enabled = false; }
        if (truck.Weapons != null) { oldWeapons = truck.Weapons.enabled; truck.Weapons.enabled = false; }
    }
    void Unlock()
    {
        if (!locked) return;
        locked = false;
        for (int i = 0; i < joints.Length; i++) if (joints[i] != null) { Destroy(joints[i]); joints[i] = null; }
        if (truck.Body != null) truck.Body.detectCollisions = oldCollisions;
        if (truck.Body != null) { truck.Body.isKinematic = oldKinematic; if (!oldKinematic) { truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero; } }
        if (truck.Car != null) truck.Car.enabled = oldCar;
        if (truck.Weapons != null) truck.Weapons.enabled = oldWeapons;
    }
    void EnsureVisuals()
    {
        if (view != null) return;
        var model = Resources.Load<GameObject>("Rescue/Mi26");
        view = new GameObject("Mi-26 Rescue");
        if (model != null)
        {
            var imported = Instantiate(model, view.transform, false);
            // Preserve the FBX import basis; only the wrapper receives world heading and position.
            imported.transform.localPosition = Vector3.zero;
        }
        else
        {
            var placeholder = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            placeholder.transform.SetParent(view.transform, false);
            placeholder.transform.localScale = new Vector3(5, 4, 17); Destroy(placeholder.GetComponent<Collider>());
        }
        view.name = "Mi-26 Rescue";
        foreach (var c in view.GetComponentsInChildren<Collider>()) Destroy(c);
        foreach (var t in view.GetComponentsInChildren<Transform>())
        {
            if (t.name == "MainRotor") mainRotor = t; if (t.name == "TailRotor") tailRotor = t;
            for (int i = 0; i < 4; i++) if (t.name == "Sling_" + i) slingSockets[i] = t;
        }
        var anchorObject = new GameObject("Rescue sling physics anchor");
        slingAnchor = anchorObject.AddComponent<Rigidbody>(); slingAnchor.isKinematic = true;
        slingAnchor.position = Data.helicopter; slingAnchor.rotation = Data.heading;
        marker = new GameObject("Rescue pickup");
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        steel = new Material(shader); steel.color = new Color(.46f, .49f, .52f);
        beacon = new Material(shader); beacon.color = new Color(.95f, .65f, .15f);
        for (int ring = 0; ring < 2; ring++)
        {
            var go = new GameObject("Pickup guidance ring"); go.transform.SetParent(marker.transform, false);
            var line = go.AddComponent<LineRenderer>(); line.useWorldSpace = false; line.loop = true;
            line.sharedMaterial = beacon; line.widthMultiplier = ring == 0 ? .12f : .06f; line.positionCount = 96;
            float radius = ring == 0 ? 3.5f : 4.1f;
            for (int i = 0; i < 96; i++) { float a = i * Mathf.PI * 2f / 96; line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius)); }
        }
        for (int i = 0; i < 4; i++)
        {
            var go = new GameObject("Pickup approach chevron"); go.transform.SetParent(marker.transform, false);
            go.transform.localRotation = Quaternion.Euler(0, i * 90, 0);
            var line = go.AddComponent<LineRenderer>(); line.useWorldSpace = false; line.sharedMaterial = beacon; line.widthMultiplier = .15f; line.positionCount = 3;
            line.SetPosition(0,new Vector3(-.65f,0,5)); line.SetPosition(1,new Vector3(0,0,4.4f)); line.SetPosition(2,new Vector3(.65f,0,5));
        }
        rotorAudio = view.AddComponent<AudioSource>(); rotorClip = RotorSound(); rotorAudio.clip = rotorClip;
        rotorAudio.loop = true; rotorAudio.playOnAwake = false; rotorAudio.spatialBlend = 1f;
        rotorAudio.rolloffMode = AudioRolloffMode.Linear; rotorAudio.minDistance = 15f; rotorAudio.maxDistance = 250f;
        rotorAudio.volume = .7f * Sfx.MasterVolume; rotorAudio.Play();
        for (int i = 0; i < 4; i++)
        {
            var go = new GameObject("Sling rope"); go.transform.SetParent(view.transform);
            var line = go.AddComponent<LineRenderer>(); line.positionCount = 2; line.startWidth = line.endWidth = .045f;
            line.sharedMaterial = steel; ropes[i] = line;
        }
    }
    void FixedUpdate()
    {
        if (Active && slingAnchor != null) { slingAnchor.MovePosition(Data.helicopter); slingAnchor.MoveRotation(Data.heading); }
    }
    AudioClip RotorSound()
    {
        // A seamless synthesized turbine/rotor loop, following the project synthesized SFX approach.
        const int rate = 22050; var samples = new float[rate * 2]; var random = new System.Random(26);
        float noise = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            noise = noise * .88f + ((float)random.NextDouble() * 2f - 1f) * .12f;
            float pulse = Mathf.Pow(.5f + .5f * Mathf.Cos(2f * Mathf.PI * 18f * t), 4f);
            samples[i] = .23f * Mathf.Sin(2f * Mathf.PI * 54f * t) * (.3f + pulse) + noise * (.15f + pulse * .4f)
                + .04f * Mathf.Sin(2f * Mathf.PI * 310f * t);
        }
        var clip = AudioClip.Create("Mi26 rotor and turbine", samples.Length, 1, rate, false); clip.SetData(samples, 0); return clip;
    }
    public void Cancel() { Unlock(); if (truck != null) truck.State.rescue = null; ClearVisuals(); }
    void ClearVisuals() { if (view != null) Destroy(view); if (marker != null) Destroy(marker); if (slingAnchor != null) Destroy(slingAnchor.gameObject); if (steel != null) Destroy(steel); if (beacon != null) Destroy(beacon); if (rotorClip != null) Destroy(rotorClip); }
    void OnDisable() { Unlock(); ClearVisuals(); }
}




