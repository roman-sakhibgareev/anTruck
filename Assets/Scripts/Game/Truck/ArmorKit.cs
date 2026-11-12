using System.Collections.Generic;
using UnityEngine;

// Procedural bolt-on armor plates (ARMOR_PLATES.md), shared by the truck kit (TruckArmor) and the trailer kits
// (TruckTrailers). A piece is one welded unit (plate + bolts + stiffeners / slits) that falls off as a whole.
// Placeholder geometry: boxes on one lit material, coloured with a property block (Blender kit requested).
public static class ArmorKit
{
    public class Piece
    {
        public GameObject go;
        public int tier;            // 1-based armor tier that adds it
        public Vector3 local;       // centre in the owner's space (truck root / trailer root)
        public Vector3 outward;     // owner-space direction it flies off to
        public bool attached = true;
    }

    // Palette: tier 1 is welded scrap, higher tiers factory plate.
    public static readonly Color Scrap = new Color(0.40f, 0.33f, 0.26f);
    public static readonly Color ScrapB = new Color(0.33f, 0.30f, 0.27f);
    public static readonly Color Olive = new Color(0.25f, 0.29f, 0.20f);
    public static readonly Color OliveDark = new Color(0.19f, 0.22f, 0.16f);
    public static readonly Color Steel = new Color(0.24f, 0.24f, 0.25f);
    public static readonly Color Bolt = new Color(0.52f, 0.50f, 0.45f);
    public static readonly Color Slit = new Color(0.03f, 0.03f, 0.03f);
    public static readonly Color Weld = new Color(0.16f, 0.15f, 0.14f);

    static Mesh cube;
    static Material material;
    static MaterialPropertyBlock block;

    static void Ensure()
    {
        if (cube == null)
        {
            var g = Ps1Style.Primitive(PrimitiveType.Cube);
            cube = g.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(g);
        }
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader != null ? shader : Shader.Find("Standard")) { name = "ArmorPlate" };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.25f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0.35f);
            Ps1Style.Born(material, true);
        }
        if (block == null) block = new MaterialPropertyBlock();
    }

    // Builds pieces under 'parent' from positions given in 'space' (the owner) coordinates.
    public class Builder
    {
        readonly Transform parent, space;
        public readonly List<Piece> pieces = new List<Piece>();
        Transform current;
        Color tint = Color.white;
        int seed;

        public Builder(Transform parent, Transform space)
        {
            Ensure();
            this.parent = parent;
            this.space = space;
        }

        // Starts a piece: its root at 'pos' (owner space) turned by 'rot'. Children are added in piece space.
        // Plates are drawn in the piece's XY plane with +Z = away from the vehicle.
        public void Begin(string name, int tier, Vector3 pos, Quaternion rot, Vector3 outward)
        {
            var go = new GameObject(name);
            var t = go.transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(space.TransformPoint(pos), space.rotation * rot);
            current = t;
            seed = name.GetHashCode() ^ (tier * 7919);
            // Every plate a little different (cut from different sheets).
            float k = 0.9f + Hash01(seed) * 0.2f;
            tint = new Color(k, k * (0.97f + Hash01(seed + 1) * 0.06f), k);
            pieces.Add(new Piece { go = go, tier = tier, local = pos, outward = outward.normalized });
        }

        public void Box(Vector3 pos, Vector3 size, Color c, Vector3 euler = default)
        {
            var go = new GameObject("b");
            var t = go.transform;
            t.SetParent(current, false);
            t.localPosition = pos;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = cube;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            block.Clear();
            block.SetColor("_BaseColor", c * tint);
            block.SetColor("_Color", c * tint);
            r.SetPropertyBlock(block);
        }

        // A plate w x h, 'thick' deep, its back face on the piece origin. Rows of bolts along the top and bottom edges.
        public void Plate(float w, float h, float thick, Color c, int boltsPerRow = 0, float zOff = 0f)
        {
            Box(new Vector3(0f, 0f, zOff + thick * 0.5f), new Vector3(w, h, thick), c);
            if (boltsPerRow <= 0) return;
            float step = boltsPerRow > 1 ? (w - 0.12f) / (boltsPerRow - 1) : 0f;
            for (int i = 0; i < boltsPerRow; i++)
            {
                float x = boltsPerRow > 1 ? -w * 0.5f + 0.06f + step * i : 0f;
                foreach (float y in new[] { h * 0.5f - 0.05f, -h * 0.5f + 0.05f })
                    Box(new Vector3(x, y, zOff + thick + 0.008f), new Vector3(0.035f, 0.035f, 0.02f), Bolt);
            }
        }

        // Welded patch sheet on top of a plate (scrap look).
        public void Patch(float x, float y, float w, float h, float zFace, Color c, float angle = 0f)
        {
            Box(new Vector3(x, y, zFace + 0.008f), new Vector3(w, h, 0.016f), c, new Vector3(0f, 0f, angle));
            Box(new Vector3(x, y - h * 0.5f, zFace + 0.012f), new Vector3(w, 0.018f, 0.018f), Weld, new Vector3(0f, 0f, angle));
        }

        // Blender kit model (Resources/Kit/<name>) as part of the current piece; false when the file is missing.
        public bool Model(string name, Vector3 scale) => KitModel.Spawn(name, current, Vector3.zero, Quaternion.identity, scale) != null;

        public float Rand(int i) => Hash01(seed + 31 * i);

        public void End() => current = null;
    }

    static float Hash01(int n)
    {
        unchecked
        {
            uint x = (uint)n * 2654435761u;
            x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
            return (x & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    // ---------- Breaking off ----------

    // How many of 'pieces' should still be attached at durability 'fraction' (0..1) out of those of tier <= maxTier.
    // Pieces closest to 'hitLocal' (owner space; null = any) go first.
    public static void Sync(List<Piece> pieces, int maxTier, float fraction, Vector3? hitLocal, Transform owner, Vector3 ownerVelocity, bool animate)
    {
        int total = 0, attached = 0;
        foreach (var p in pieces)
        {
            if (p.tier > maxTier) continue;
            total++;
            if (p.attached) attached++;
        }
        int want = fraction <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(fraction * total - 0.001f), 1, total);
        // Re-attach (new plates bought / preview) when more should be on than are.
        if (want > attached)
            foreach (var p in pieces)
                if (p.tier <= maxTier && !p.attached && want > attached) { p.attached = true; attached++; }
        while (attached > want)
        {
            Piece pick = null;
            float best = float.MaxValue;
            foreach (var p in pieces)
            {
                if (p.tier > maxTier || !p.attached) continue;
                // Nearest to the hit; without one the outermost (highest tier) first.
                float score = hitLocal.HasValue ? (p.local - hitLocal.Value).sqrMagnitude : -p.tier * 100f - p.local.sqrMagnitude;
                if (score < best) { best = score; pick = p; }
            }
            if (pick == null) break;
            pick.attached = false;
            attached--;
            if (animate && owner != null && pick.go != null) Drop(pick, owner, ownerVelocity);
        }
        foreach (var p in pieces)
            if (p.go != null && p.go.transform.parent != null) p.go.SetActive(p.attached && p.tier <= maxTier);
    }

    // Flies a copy of the piece off (the original stays hidden in the kit for a later rebuy).
    static void Drop(Piece p, Transform owner, Vector3 ownerVelocity)
    {
        var src = p.go;
        bool was = src.activeSelf;
        src.SetActive(true);
        var copy = Object.Instantiate(src, src.transform.position, src.transform.rotation);
        src.SetActive(was);
        copy.name = "ArmorDebris";
        // Property blocks (the plate colours) are not copied by Instantiate.
        var from = src.GetComponentsInChildren<Renderer>(true);
        var to = copy.GetComponentsInChildren<Renderer>(true);
        Ensure();
        for (int i = 0; i < from.Length && i < to.Length; i++)
        {
            from[i].GetPropertyBlock(block);
            to[i].SetPropertyBlock(block);
        }
        Vector3 dir = owner.TransformDirection(p.outward);
        var f = copy.AddComponent<FallingPlate>();
        f.velocity = ownerVelocity * 0.8f + dir * Random.Range(2.5f, 4f) + Vector3.up * Random.Range(2f, 3.5f);
        f.spin = Random.onUnitSphere * Random.Range(180f, 420f);
        ImpactFx.Hit(copy.transform.position, dir, dir, ImpactFx.Surface.Metal, 0.8f);
        Sfx.Play(Sfx.Id.Hit, copy.transform.position, 0.8f, 0.7f);
        FallingPlate.Register(f);
    }
}

// A plate that broke off: flies, lands, lies there for a while and sinks away. No physics body (cheap, never
// pushes the truck); a ray against the ground stops it, truck colliders are ignored.
public class FallingPlate : MonoBehaviour
{
    public Vector3 velocity, spin;
    bool landed;
    float age;
    const float LieTime = 14f, SinkTime = 1.5f;
    static readonly List<FallingPlate> live = new List<FallingPlate>();
    static readonly RaycastHit[] hits = new RaycastHit[8];
    const int MaxLive = 40;

    public static void Register(FallingPlate f)
    {
        live.Add(f);
        while (live.Count > MaxLive)
        {
            if (live[0] != null) Destroy(live[0].gameObject);
            live.RemoveAt(0);
        }
    }

    void OnDestroy() => live.Remove(this);

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        age += dt;
        if (!landed)
        {
            velocity += Physics.gravity * dt;
            Vector3 from = transform.position, step = velocity * dt;
            float len = step.magnitude;
            if (len > 1e-4f)
            {
                int n = Physics.RaycastNonAlloc(from, step / len, hits, len + 0.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float bestD = float.MaxValue; int best = -1;
                for (int i = 0; i < n; i++)
                {
                    if (hits[i].collider.GetComponentInParent<TruckEntity>() != null) continue;
                    if (hits[i].distance < bestD) { bestD = hits[i].distance; best = i; }
                }
                if (best >= 0)
                {
                    var h = hits[best];
                    if (h.normal.y > 0.5f || velocity.magnitude < 3f)
                    {
                        landed = true;
                        // Lies flat on its face or its back.
                        Vector3 face = transform.forward;
                        Vector3 target = Vector3.Dot(face, h.normal) >= 0f ? h.normal : -h.normal;
                        transform.rotation = Quaternion.FromToRotation(face, target) * transform.rotation;
                        transform.position = h.point + h.normal * 0.04f;
                        age = 0f;
                        Sfx.Play(Sfx.Id.Hit, h.point, 0.4f, 0.55f);
                        return;
                    }
                    velocity = Vector3.Reflect(velocity, h.normal) * 0.35f;
                }
                else transform.position = from + step;
            }
            transform.Rotate(spin * dt, Space.World);
            if (age > 8f) Destroy(gameObject);   // fell off the world
            return;
        }
        if (age > LieTime) transform.position += Vector3.down * (0.3f * dt / SinkTime);
        if (age > LieTime + SinkTime) Destroy(gameObject);
    }
}
