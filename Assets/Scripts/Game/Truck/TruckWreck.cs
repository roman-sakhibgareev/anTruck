using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

// Burnt-out copy of a dead truck (TRUCK_WRECKS.md). Built at death from the truck's own renderers (chassis model,
// guns, upgrades, dents), with burnt materials, crumpled/crushed body meshes, a lost wheel and sagging tyres.
// A heavy rigidbody on the scenery layer: shots and blasts wear down its hp, a fast ram smashes it outright.
// Saved (chassis id, pose, hp, seed); a loaded wreck is rebuilt from the bare chassis model (no guns/upgrades).
public class TruckWreck : MonoBehaviour
{
    public const int MaxWrecks = 8;
    public const float MaxHp = 400f;
    const float ArmorMm = 8f;                       // 7.62 mm: ~77 hits, 12.7 mm: 25, 30 mm: 5, 80 mm+: 1
    const float SmashSpeed = 45f / 3.6f;            // approach speed (m/s) at which a ram smashes it whatever the truck
    const float ChipSpeed = 4f;                     // below this a ram does nothing
    const float BurnTime = 35f, SmokeTime = 120f;   // fresh wrecks: flames, then smoke

    public static readonly List<TruckWreck> All = new List<TruckWreck>();

    public string ModelId { get; private set; }
    public int Seed { get; private set; }
    public float Hp { get; private set; } = MaxHp;

    Rigidbody body;
    Vector3 preVelocity;   // before this physics step: in the collision callback the solver has already shoved the wreck
    readonly List<Mesh> ownMeshes = new List<Mesh>();
    readonly List<(MeshFilter filter, MeshRenderer renderer)> parts = new List<(MeshFilter, MeshRenderer)>();
    ParticleSystem smoke, fire;
    float age;
    bool fresh;
    // Colliders of the dead truck standing in the same spot until it respawns.
    TruckEntity owner;
    Collider[] ownerColliders;

    // ---- spawning ----

    // Wreck of a truck that has just died (call before its renderers are hidden).
    public static TruckWreck SpawnFrom(TruckEntity truck)
    {
        var w = SpawnCopy(truck, truck != null ? truck.transform.position : Vector3.zero, truck != null ? truck.transform.rotation : Quaternion.identity);
        if (w == null) return null;
        if (truck.Body != null && !truck.Body.isKinematic)
        {
            w.body.linearVelocity = truck.Body.linearVelocity * 0.6f;
            w.body.angularVelocity = truck.Body.angularVelocity * 0.5f;
        }
        w.owner = truck;
        w.ownerColliders = truck.GetComponentsInChildren<Collider>(true);
        w.SetOwnerIgnore(true);
        return w;
    }

    // Burning wreck of 'truck' as it looks now, placed at pos/rot (also the debug menu's test wreck).
    public static TruckWreck SpawnCopy(TruckEntity truck, Vector3 pos, Quaternion rot)
    {
        if (truck == null || truck.Chassis == null) return null;
        var variant = CurrentVariant(truck.Chassis);
        var w = Create(truck.Chassis.Current, Environment.TickCount, pos, rot);
        w.Build(truck.transform, truck.GetComponentsInChildren<MeshRenderer>(false), variant, truck.hullCenter, truck.hullSize, true);
        var engine = truck.Chassis.Marker("EngineFx");
        w.StartFire(engine != null ? truck.transform.InverseTransformPoint(engine.position) : truck.hullCenter + new Vector3(0f, truck.hullSize.y * 0.3f, truck.hullSize.z * 0.35f));
        return w;
    }

    static TruckWreck FromSave(WreckSave s, TruckChassis chassis)
    {
        TruckChassis.Variant variant = null;
        foreach (var v in chassis.variants) if (v.id == s.modelId) variant = v;
        if (variant == null || variant.model == null) return null;
        var w = Create(s.modelId, s.seed, s.position, s.rotation);
        w.Hp = Mathf.Clamp(s.hp, 1f, MaxHp);
        w.Build(chassis.transform, variant.model.GetComponentsInChildren<MeshRenderer>(true), variant, variant.hullCenter, variant.hullSize, false);
        return w;
    }

    static TruckWreck Create(string modelId, int seed, Vector3 pos, Quaternion rot)
    {
        while (All.Count >= MaxWrecks) { var old = All[0]; All.RemoveAt(0); if (old != null) Destroy(old.gameObject); }
        var go = new GameObject("TruckWreck_" + (modelId ?? TruckSpecs.StartingTruck)) { layer = MapLayers.Scenery };
        go.transform.SetPositionAndRotation(pos, rot);
        var w = go.AddComponent<TruckWreck>();
        w.ModelId = modelId;
        w.Seed = seed;
        All.Add(w);
        return w;
    }

    static TruckChassis.Variant CurrentVariant(TruckChassis chassis)
    {
        foreach (var v in chassis.variants) if (v.id == chassis.Current) return v;
        return chassis.variants.Length > 0 ? chassis.variants[0] : null;
    }

    // ---- model ----

    void Build(Transform source, MeshRenderer[] renderers, TruckChassis.Variant variant, Vector3 hullCenter, Vector3 hullSize, bool live)
    {
        var rng = new Random(Seed);
        var visual = new GameObject("Model").transform;
        visual.SetParent(transform, false);
        visual.gameObject.layer = MapLayers.Scenery;

        // Wheels: the chassis' wheel transforms (and extra axles), plus anything named like a wheel.
        var wheelRoots = new List<Transform>();
        if (variant != null)
        {
            foreach (var t in variant.wheelMeshes) if (t != null) wheelRoots.Add(t);
            foreach (var e in variant.extras) if (e != null && e.mesh != null) wheelRoots.Add(e.mesh);
        }
        int lostWheel = wheelRoots.Count > 0 && rng.NextDouble() < 0.75 ? rng.Next(wheelRoots.Count) : -1;

        // Crush dents on the hull surface (truck-local space).
        int dentCount = 4 + rng.Next(4);
        var dents = new (Vector3 c, Vector3 d, float r, float depth)[dentCount];
        Vector3 h = hullSize * 0.5f;
        for (int i = 0; i < dentCount; i++)
        {
            Vector3 p = new Vector3(Rand(rng, -1f, 1f) * h.x, Rand(rng, -0.3f, 1f) * h.y, Rand(rng, -1f, 1f) * h.z);
            int face = rng.Next(5);   // push the point out onto a face: 0/1 sides, 2 front, 3 rear, 4 top
            if (face == 0) p.x = -h.x; else if (face == 1) p.x = h.x; else if (face == 2) p.z = h.z; else if (face == 3) p.z = -h.z; else p.y = h.y;
            p += hullCenter;
            dents[i] = (p, (hullCenter - p).normalized, Rand(rng, 0.8f, 1.6f), Rand(rng, 0.25f, 0.55f));
        }
        float roof = variant != null && variant.cabRoofHeight > 0.5f ? variant.cabRoofHeight : hullCenter.y + h.y;
        float roofSag = Rand(rng, 0.18f, 0.4f);
        // Gun barrels droop: one angle per pitch pivot, so the pieces of a gun stay together.
        var droop = new Dictionary<Transform, float>();

        Bounds box = new Bounds();
        bool any = false;
        float maxSize = Mathf.Max(hullSize.x, hullSize.y, hullSize.z) * 1.6f + 1f;
        Transform modelRoot = variant != null && variant.model != null ? variant.model.transform : null;

        foreach (var r in renderers)
        {
            if (r == null || !r.enabled) continue;
            if (!live && !ActiveUnder(r.transform, modelRoot)) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            if (IsGlow(r)) continue;
            Bounds wb = r.bounds;
            if (live && Mathf.Max(wb.size.x, wb.size.z) > maxSize) continue;   // range circles, ground decals

            int wheel = WheelIndex(r.transform, wheelRoots);
            if (wheel >= 0 && wheel == lostWheel) continue;
            bool chassisPart = modelRoot != null && r.transform.IsChildOf(modelRoot);
            // Small bits of the body (lamps, mirrors, handles) are often gone; guns and stands stay whole (nothing floats).
            bool small = wb.size.x * wb.size.y * wb.size.z < 0.12f;
            if (wheel < 0 && chassisPart && small && rng.NextDouble() < 0.3) continue;

            var go = new GameObject(r.name) { layer = MapLayers.Scenery };
            var t = go.transform;
            t.SetParent(visual, false);
            t.localPosition = source.InverseTransformPoint(r.transform.position);
            t.localRotation = Quaternion.Inverse(source.rotation) * r.transform.rotation;
            t.localScale = r.transform.lossyScale;

            Mesh mesh = mf.sharedMesh;
            if (wheel >= 0)
            {
                // Burst tyre: drops a little and leans out.
                Vector3 pivot = t.localPosition;
                float lean = Rand(rng, 4f, 12f) * (pivot.x >= 0f ? -1f : 1f);
                t.localRotation = Quaternion.AngleAxis(lean, Vector3.forward) * t.localRotation;
                t.localPosition = pivot + Vector3.down * Rand(rng, 0.03f, 0.1f);
            }
            else if (mesh.isReadable)
            {
                mesh = Crumple(mesh, t, rng, dents, chassisPart ? roof : float.MaxValue, roofSag, chassisPart ? 0.08f : 0.03f);
                ownMeshes.Add(mesh);
            }
            Transform pitch = PitchPivot(r.transform, source);
            if (pitch != null)
            {
                if (!droop.TryGetValue(pitch, out float angle)) droop[pitch] = angle = Rand(rng, 8f, 28f);
                Vector3 pivot = source.InverseTransformPoint(pitch.position);
                var q = Quaternion.AngleAxis(angle, Quaternion.Inverse(source.rotation) * pitch.right);
                t.localPosition = pivot + q * (t.localPosition - pivot);
                t.localRotation = q * t.localRotation;
            }
            var nf = go.AddComponent<MeshFilter>();
            nf.sharedMesh = mesh;
            var nr = go.AddComponent<MeshRenderer>();
            var mats = r.sharedMaterials;
            bool rust = rng.NextDouble() < 0.3;
            for (int i = 0; i < mats.Length; i++) mats[i] = Burnt(mats[i], rust);
            nr.sharedMaterials = mats;
            nr.shadowCastingMode = r.shadowCastingMode;
            parts.Add((nf, nr));

            // Bounds in wreck space.
            var mb = mesh.bounds;
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                Vector3 local = t.localPosition + t.localRotation * Vector3.Scale(t.localScale, corner);
                if (!any) { box = new Bounds(local, Vector3.zero); any = true; }
                else box.Encapsulate(local);
            }
        }
        if (!any) box = new Bounds(hullCenter, hullSize);

        // A lost wheel drops that corner: lean the model toward it.
        if (lostWheel >= 0)
        {
            Vector3 lw = source.InverseTransformPoint(wheelRoots[lostWheel].position);
            visual.localRotation = Quaternion.Euler(lw.z >= hullCenter.z ? 2.5f : -2.5f, 0f, lw.x >= 0f ? 3.5f : -3.5f);
        }

        // Solid box: a bit narrower than the model; the bottom sits 12 cm higher so the flat tyres sink into the dirt.
        var col = gameObject.AddComponent<BoxCollider>();
        Vector3 size = box.size;
        size.x *= 0.92f; size.z *= 0.95f;
        size.y = Mathf.Max(0.5f, size.y - 0.12f);
        col.center = box.center + Vector3.up * 0.06f;
        col.size = size;

        body = gameObject.AddComponent<Rigidbody>();
        body.mass = Mathf.Max(1500f, TruckSpecs.Get(ModelId ?? TruckSpecs.StartingTruck).massKg);
        body.linearDamping = 0.3f;
        body.angularDamping = 1.5f;
        body.centerOfMass = new Vector3(box.center.x, box.min.y + size.y * 0.35f, box.center.z);
        body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        body.interpolation = RigidbodyInterpolation.None;
    }

    // The weapon's pitch transform (<prefix>_Pitch) above 't', if any.
    static Transform PitchPivot(Transform t, Transform stop)
    {
        for (var c = t; c != null && c != stop; c = c.parent)
            if (c.name.EndsWith("_Pitch")) return c;
        return null;
    }

    static float Rand(Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static bool ActiveUnder(Transform t, Transform root)
    {
        if (root == null) return false;
        for (var c = t; c != null; c = c.parent)
        {
            if (c == root) return true;
            if (!c.gameObject.activeSelf) return false;
        }
        return false;
    }

    static int WheelIndex(Transform t, List<Transform> roots)
    {
        for (int i = 0; i < roots.Count; i++) if (t == roots[i] || t.IsChildOf(roots[i])) return i;
        string n = t.name.ToLowerInvariant();
        if (n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre")) return roots.Count + 1000;   // a wheel, never the lost one
        return -1;
    }

    // Lights, flares, glass glows and other see-through bits do not survive the fire.
    static bool IsGlow(Renderer r)
    {
        var m = r.sharedMaterial;
        return m == null || m.renderQueue >= 3000;
    }

    // Copy of 'src' with body-wide crumple noise, dents and a sagging roof. 't' places the mesh in wreck space.
    static Mesh Crumple(Mesh src, Transform t, Random rng, (Vector3 c, Vector3 d, float r, float depth)[] dents, float roof, float roofSag, float noise)
    {
        var mesh = UnityEngine.Object.Instantiate(src);
        mesh.name = src.name + " (wreck)";
        Matrix4x4 toWreck = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
        Matrix4x4 toMesh = toWreck.inverse;
        var v = mesh.vertices;
        float ox = Rand(rng, 0f, 100f), oz = Rand(rng, 0f, 100f);
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 p = toWreck.MultiplyPoint3x4(v[i]);
            Vector3 disp = new Vector3(
                Mathf.PerlinNoise(p.y * 3f + ox, p.z * 3f) - 0.5f,
                Mathf.PerlinNoise(p.x * 3f, p.z * 3f + oz) - 0.5f,
                Mathf.PerlinNoise(p.x * 3f + oz, p.y * 3f + ox) - 0.5f) * (2f * noise);
            foreach (var dn in dents)
            {
                float dist = Vector3.Distance(p, dn.c);
                if (dist >= dn.r) continue;
                float f = 1f - dist / dn.r;
                disp += dn.d * (dn.depth * f * f);
            }
            if (p.y > roof - 0.5f)
                disp.y -= Mathf.Clamp01((p.y - (roof - 0.5f)) / 0.5f) * roofSag * (0.6f + 0.8f * Mathf.PerlinNoise(p.x * 2f + ox, p.z * 2f));
            v[i] += toMesh.MultiplyVector(disp);
        }
        mesh.vertices = v;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // ---- burnt materials (shared per source material) ----

    static readonly Dictionary<(Material, bool), Material> burnt = new Dictionary<(Material, bool), Material>();
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), ColorId = Shader.PropertyToID("_Color"), EmissionId = Shader.PropertyToID("_EmissionColor");

    static Material Burnt(Material src, bool rust)
    {
        if (src == null) return null;
        if (burnt.TryGetValue((src, rust), out var m) && m != null) return m;
        m = new Material(src) { name = src.name + (rust ? " (rusted)" : " (burnt)") };
        if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, Char(m.GetColor(BaseColorId), rust));
        if (m.HasProperty(ColorId)) m.SetColor(ColorId, Char(m.GetColor(ColorId), rust));
        if (m.HasProperty(EmissionId)) m.SetColor(EmissionId, Color.black);
        m.DisableKeyword("_EMISSION");
        burnt[(src, rust)] = m;
        return m;
    }

    // Soot (or burnt-off paint gone to rust) with a trace of the paint, so the truck is still recognisable.
    static Color Char(Color c, bool rust)
    {
        float lum = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
        var tone = rust ? new Color(0.19f, 0.10f, 0.055f) + new Color(0.08f, 0.04f, 0.02f) * lum
                        : new Color(0.08f, 0.07f, 0.065f) + new Color(0.07f, 0.04f, 0.025f) * lum;
        return new Color(Mathf.Lerp(tone.r, c.r, 0.15f), Mathf.Lerp(tone.g, c.g, 0.15f), Mathf.Lerp(tone.b, c.b, 0.15f), c.a);
    }

    // ---- fire ----

    // 'local' = engine spot in truck space (the model is built in the same space).
    void StartFire(Vector3 local)
    {
        fresh = true;
        var fx = new GameObject("Fx").transform;
        fx.SetParent(transform.GetChild(0), false);
        fx.localPosition = local;
        smoke = TruckDamageFx.MakeSmoke(fx);
        fire = TruckDamageFx.MakeFire(fx);
        TruckDamageFx.SetRate(smoke, 28f);
        TruckDamageFx.SetRate(fire, 26f);
    }

    void Update()
    {
        if (owner != null && ownerColliders != null && !owner.Health.IsDead) { SetOwnerIgnore(false); owner = null; ownerColliders = null; }
        if (!fresh) return;
        age += Time.deltaTime;
        if (fire != null)
        {
            fire.transform.parent.rotation = Quaternion.identity;
            TruckDamageFx.SetRate(fire, age < BurnTime ? Mathf.Lerp(26f, 6f, age / BurnTime) : 0f);
            TruckDamageFx.SetRate(smoke, age < SmokeTime ? Mathf.Lerp(28f, 4f, age / SmokeTime) : 0f);
        }
        if (age > SmokeTime + 5f) { fresh = false; if (fire != null) Destroy(fire.transform.parent.gameObject); }
    }

    void FixedUpdate() { if (body != null) preVelocity = body.linearVelocity; }

    void SetOwnerIgnore(bool ignore)
    {
        var mine = GetComponent<Collider>();
        if (mine == null || ownerColliders == null) return;
        // Inactive colliders (other chassis variants) can't be paired, and lose the ignore anyway when switched off.
        foreach (var c in ownerColliders)
            if (c != null && c.enabled && c.gameObject.activeInHierarchy && !(c is WheelCollider)) Physics.IgnoreCollision(mine, c, ignore);
    }

    void OnDestroy()
    {
        All.Remove(this);
        // Thrown pieces may still show these meshes for a while.
        foreach (var m in ownMeshes) if (m != null) Destroy(m, 30f);
    }

    // ---- damage ----

    public static TruckWreck Of(Collider c) => c != null ? c.GetComponentInParent<TruckWreck>() : null;

    static float ArmorFactor(float caliberMm)
    {
        float ratio = caliberMm / ArmorMm;
        return ratio < 0.25f ? 0f : ratio < 1f ? ratio * ratio : 1f;
    }

    // A round hit it. Returns true when it fell apart.
    public bool Shot(float caliberMm, Vector3 dir) => Hurt(MapDestructibles.PropDamage(caliberMm) * ArmorFactor(caliberMm), dir);

    // Explosion near any wreck: damage falls off to half at the edge, and the blast shoves it.
    public static void Blast(Vector3 center, float radius, float caliberMm, float power)
    {
        float dmg = MapDestructibles.PropDamage(caliberMm) * power;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var w = All[i];
            if (w == null) continue;
            var col = w.GetComponent<Collider>();
            Vector3 closest = col != null ? col.ClosestPoint(center) : w.transform.position;
            float gap = Vector3.Distance(closest, center);
            if (gap > radius) continue;
            float k = 1f - Mathf.Clamp01(gap / radius) * 0.5f;
            Vector3 away = w.transform.position - center;
            if (w.Hurt(dmg * k * Mathf.Max(0.5f, ArmorFactor(caliberMm)), away)) continue;
            w.body.AddExplosionForce(dmg * k * 12f, center, radius * 1.5f, 0.6f, ForceMode.Impulse);
        }
    }

    // Truck contact. 'keep' = share of the truck's speed it keeps, 'damageScale' = share of the crash damage it takes.
    public bool Ram(Vector3 normal, Vector3 truckVelocity, float truckMass, out float keep, out float damageScale)
    {
        keep = 1f; damageScale = 1f;
        float approach = -Vector3.Dot(truckVelocity - preVelocity, normal);
        if (approach < ChipSpeed) return false;
        if (approach >= SmashSpeed)
        {
            Break(-normal);
            keep = 0.7f; damageScale = 0.35f;
            return true;
        }
        Hurt(truckMass * approach / 400f, -normal);
        return true;
    }

    bool Hurt(float dmg, Vector3 dir)
    {
        if (dmg <= 0f || Hp <= 0f) return false;
        Hp -= dmg;
        if (Hp > 0f) return false;
        Break(dir);
        return true;
    }

    // Falls apart: the biggest pieces fly off as debris, the rest is scrap and smoke.
    public void Break(Vector3 dir)
    {
        if (Hp < -1e5f) return;
        Hp = -1e6f;
        dir.y = 0f;
        Vector3 c = transform.TransformPoint(GetComponent<BoxCollider>().center);
        Sfx.Play(Sfx.Id.ExplosionSmall, c, 1f);
        ImpactFx.Puff(c, 2.2f, new Color(0.12f, 0.12f, 0.12f), 5, 2f, 2.5f, 4.5f);

        parts.Sort((a, b) => Volume(b.filter).CompareTo(Volume(a.filter)));
        int thrown = 0;
        foreach (var (filter, renderer) in parts)
        {
            if (thrown >= 7 || filter == null) break;
            var t = filter.transform;
            Vector3 away = (t.position - c); away.y = 0f;
            Vector3 fly = (away.normalized * 0.6f + dir.normalized * 0.5f + Vector3.up * 0.9f).normalized;
            GibPool.ThrowPiece(filter.sharedMesh, renderer.sharedMaterials, t.position, t.rotation, t.lossyScale, fly, 6f + thrown * 1.5f, 3f, 1f + thrown * 0.3f);
            thrown++;
        }
        var bc = GetComponent<BoxCollider>();
        var own = parts.Count > 0 && parts[0].renderer != null ? parts[0].renderer.sharedMaterials : null;
        DebrisSystem.Burst(DestructKind.Vehicle, transform.position, bc.size.x * 0.5f, bc.size.z * 0.5f, transform.eulerAngles.y, bc.size.y, dir, own, MapDestructibles.AnyMaterial());
        Destroy(gameObject);
    }

    static float Volume(MeshFilter f)
    {
        if (f == null || f.sharedMesh == null) return 0f;
        Vector3 s = Vector3.Scale(f.sharedMesh.bounds.size, f.transform.lossyScale);
        return s.x * s.y * s.z;
    }

    // ---- save ----

    public static WreckSave[] Capture()
    {
        var list = new List<WreckSave>();
        foreach (var w in All)
            if (w != null && w.Hp > 0f)
                list.Add(new WreckSave { modelId = w.ModelId, position = w.transform.position, rotation = w.transform.rotation, hp = w.Hp, seed = w.Seed });
        return list.ToArray();
    }

    // Clears the world's wrecks and rebuilds the saved ones (null = none) from the chassis models on 'chassis'.
    public static void ResetWorld(WreckSave[] saved, TruckChassis chassis)
    {
        foreach (var w in All.ToArray()) if (w != null) Destroy(w.gameObject);
        All.Clear();
        if (saved == null || chassis == null) return;
        foreach (var s in saved) if (s != null) FromSave(s, chassis);
    }
}
