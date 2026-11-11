using System.Collections.Generic;
using UnityEngine;

// Ids are append-only (stored in the chunk data assets).
public enum DestructKind : byte { Fence = 0, Tree = 1, Barrel = 2, Crate = 3, Rock = 4, Pole = 5, Haystack = 6, House = 7, Shed = 8, Vehicle = 9, Bush = 10, Gate = 11, Junk = 12, Prop = 13, ConcreteWall = 14, DirtMound = 15 }

// Destroyable scenery (DESTRUCTIBLE_PROPS.md): a heavy fast truck, ammo hits (the bigger the caliber the better)
// and explosions break trees, fences, barrels, crates, poles, haystacks, sheds, houses, cars, bushes and rocks;
// a slower truck only shoves rocks, barrels, crates and cars (they become loose physics bodies).
// The map itself is baked into chunk meshes; DestructibleChunk removes a broken object's triangles from the
// render mesh and the Solid collider.
public static class MapDestructibles
{
    public struct KindParams
    {
        public float hp;
        public float armorMm;        // caliber that does full damage; below 25% of it a round does nothing
        public float pushMomentum;   // truck momentum (kg*m/s along the contact) that shoves it loose; 0 = cannot be shoved
        public float breakMomentum;  // truck momentum that smashes it outright
        public float ramDamage;      // share of the truck's impact damage that still applies when it breaks
        public float speedKeep;      // share of the truck's speed kept after smashing it
        public int pieces;
        public Vector3 pieceSize;
        public float pieceImpulse, pieceMass;
        public bool metal;
        public float fxStrength;
        public int bursts;           // dust / spark bursts spread over the object
        public float density;        // kg per m3 of its footprint box, for the loose body
        public bool soft;            // no collider: only swept by the truck's body or blasted
        public float ruin;           // size of the rubble left behind (0 = none)
    }

    static KindParams K(float hp, float armor, float push, float brk, float dmg, float keep, int pieces, Vector3 size, float impulse, float pmass, float fx,
        int bursts = 1, float density = 0f, bool metal = false, bool soft = false, float ruin = 0f)
        => new KindParams { hp = hp, armorMm = armor, pushMomentum = push, breakMomentum = brk, ramDamage = dmg, speedKeep = keep, pieces = pieces, pieceSize = size,
            pieceImpulse = impulse, pieceMass = pmass, fxStrength = fx, bursts = bursts, density = density, metal = metal, soft = soft, ruin = ruin };

    // Truck momentum references: GAZ-53 (3.2 t) at 9 m/s = 29k, ZIL-131 (6.1 t) at 12 m/s = 74k, KrAZ (11 t) at 18 m/s = 200k.
    static readonly KindParams[] table = Ease(new KindParams[]
    {
        /* Fence    */ K(25f,   5f,  0f,     8000f,   0.1f, 0.92f, 4,  new Vector3(0.7f, 0.1f, 0.08f),   3f, 0.6f, 0.4f),
        /* Tree     */ K(100f,  10f, 0f,     40000f,  0.8f, 0.55f, 6,  new Vector3(0.35f, 0.35f, 1.1f),  4f, 2f,   0.7f),
        /* Barrel   */ K(35f,   5f,  3000f,  12000f,  0.3f, 0.88f, 4,  new Vector3(0.3f, 0.3f, 0.3f),    4f, 1f,   0.6f, 1, 150f, true),
        /* Crate    */ K(30f,   5f,  3000f,  12000f,  0.3f, 0.88f, 5,  new Vector3(0.45f, 0.1f, 0.2f),   4f, 0.8f, 0.5f, 1, 120f),
        /* Rock     */ K(1200f, 50f, 15000f, 160000f, 1f,   0.3f,  8,  new Vector3(0.5f, 0.4f, 0.5f),    4f, 2f,   1f,   2, 1500f),
        /* Pole     */ K(60f,   8f,  0f,     30000f,  0.6f, 0.7f,  4,  new Vector3(0.15f, 0.15f, 1.6f),  4f, 1.5f, 0.6f),
        /* Haystack */ K(40f,   3f,  0f,     8000f,   0.1f, 0.9f,  5,  new Vector3(0.5f, 0.15f, 0.15f),  3f, 0.3f, 0.5f),
        /* House    */ K(1500f, 20f, 0f,     130000f, 1f,   0.35f, 14, new Vector3(0.8f, 0.2f, 0.4f),    5f, 3f,   1f,   4, 0f, false, false, 1f),
        /* Shed     */ K(200f,  7f,  0f,     35000f,  0.5f, 0.7f,  8,  new Vector3(0.6f, 0.15f, 0.3f),   4f, 2f,   0.9f, 2, 0f, false, false, 0.5f),
        /* Vehicle  */ K(250f,  8f,  8000f,  90000f,  0.7f, 0.5f,  6,  new Vector3(0.5f, 0.08f, 0.35f),  5f, 3f,   0.9f, 2, 120f, true),
        /* Bush     */ K(10f,   3f,  0f,     3000f,   0f,   0.97f, 3,  new Vector3(0.25f, 0.08f, 0.2f),  2f, 0.2f, 0.3f, 1, 0f, false, true),
        /* Gate     */ K(40f,   5f,  0f,     6000f,   0.1f, 0.95f, 4,  new Vector3(0.7f, 0.1f, 0.08f),   3f, 0.6f, 0.4f, 1, 0f, false, true),
        /* Junk     */ K(80f,   7f,  1500f,  7000f,   0.2f, 0.92f, 5,  new Vector3(0.4f, 0.1f, 0.3f),    4f, 1f,   0.6f, 1, 150f, true),
        /* Prop     */ K(40f,   5f,  0f,     4000f,   0.2f, 0.93f, 4,  new Vector3(0.3f, 0.08f, 0.2f),   3f, 0.6f, 0.4f),
        /* ConcreteWall */ K(300f, 12f, 0f,  55000f,  0.7f, 0.55f, 6,  new Vector3(0.6f, 0.4f, 0.15f),   4f, 2f,   0.9f, 2),
        /* DirtMound    */ K(400f, 8f,  0f,  45000f,  0.5f, 0.6f,  6,  new Vector3(0.5f, 0.4f, 0.5f),    3f, 1.5f, 0.8f, 2),
    });

    // Small props (fence, barrel, crate, haystack, bush, gate, junk, prop, pole) break 1.5x easier: less hp, lower
    // shove / smash momentum (2026-11-12).
    const float SmallEase = 1.5f;
    static KindParams[] Ease(KindParams[] t)
    {
        foreach (var k in new[] { DestructKind.Fence, DestructKind.Barrel, DestructKind.Crate, DestructKind.Haystack, DestructKind.Bush,
                                  DestructKind.Gate, DestructKind.Junk, DestructKind.Prop, DestructKind.Pole })
        {
            var p = t[(int)k];
            p.hp /= SmallEase; p.pushMomentum /= SmallEase; p.breakMomentum /= SmallEase;
            t[(int)k] = p;
        }
        return t;
    }

    public static KindParams Params(DestructKind k) => table[(int)k];

    const float DebrisRange = 140f;      // no debris pieces for breaks farther than this from the camera
    const int DebrisPerFrame = 60;
    const int RebuildsPerFrame = 2;

    static readonly Dictionary<long, DestructibleChunk> chunks = new Dictionary<long, DestructibleChunk>();
    static readonly List<DestructibleChunk> dirty = new List<DestructibleChunk>();
    static float mapHalf, chunkSize = 320f;
    static Mesh cube;
    static int debrisFrame, debrisThisFrame;
    static Updater updater;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { chunks.Clear(); dirty.Clear(); looseProps.Clear(); ruins.Clear(); ruinRoot = null; updater = null; cube = null; broken.Clear(); ruinKeys.Clear(); liveScene = ulong.MaxValue; }

    public static Mesh CubeMesh
    {
        get
        {
            if (cube == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            return cube;
        }
    }

    static long Key(int cx, int cz) => ((long)cx << 32) | (uint)cz;

    internal static void Register(DestructibleChunk c)
    {
        if (c.data == null) return;
        mapHalf = c.data.mapHalf; chunkSize = c.data.chunkSize;
        chunks[Key(c.data.cx, c.data.cz)] = c;
        // A chunk that appears after a load (or is re-enabled) gets the saved destroyed state.
        if (c.gameObject.scene.handle.GetRawData() == liveScene) ApplyPending(c);
    }

    internal static void Unregister(DestructibleChunk c)
    {
        if (c.data != null && chunks.TryGetValue(Key(c.data.cx, c.data.cz), out var cur) && cur == c) chunks.Remove(Key(c.data.cx, c.data.cz));
        dirty.Remove(c);
    }

    internal static void MarkDirty(DestructibleChunk c)
    {
        if (updater == null)
        {
            var go = new GameObject("MapDestructibles");
            Object.DontDestroyOnLoad(go);
            updater = go.AddComponent<Updater>();
        }
        dirty.Add(c);
    }

    // Caps the debris spawned in one frame and skips far-away breaks.
    internal static bool DebrisBudget(Vector3 pos, int pieces)
    {
        if (Time.frameCount != debrisFrame) { debrisFrame = Time.frameCount; debrisThisFrame = 0; }
        var cam = Camera.main;
        if (cam != null && (cam.transform.position - pos).sqrMagnitude > DebrisRange * DebrisRange) return false;
        if (debrisThisFrame + pieces > DebrisPerFrame) return false;
        debrisThisFrame += pieces;
        return true;
    }

    // Far-away break (no debris pieces past DebrisRange): one dust / smoke cloud sized to the object, so a
    // shelled or nuked village visibly falls apart from a distance. Capped per frame, nothing past FarDustRange.
    const float FarDustRange = 1800f;
    const int FarDustPerFrame = 12;
    static int farDustFrame, farDustThisFrame;

    internal static void FarDust(DestructKind kind, Vector3 center, float halfSize, float height)
    {
        var cam = Camera.main;
        if (cam == null || (cam.transform.position - center).sqrMagnitude > FarDustRange * FarDustRange) return;
        if (Time.frameCount != farDustFrame) { farDustFrame = Time.frameCount; farDustThisFrame = 0; }
        if (farDustThisFrame >= FarDustPerFrame) return;
        farDustThisFrame++;
        bool big = kind == DestructKind.House || kind == DestructKind.Shed || kind == DestructKind.Vehicle || kind == DestructKind.ConcreteWall || kind == DestructKind.DirtMound || kind == DestructKind.Rock;
        float size = Mathf.Clamp(Mathf.Max(halfSize, height * 0.5f) * (big ? 1.4f : 1f), 1.5f, 12f);
        Color dust = kind == DestructKind.Tree || kind == DestructKind.Bush ? new Color(0.42f, 0.46f, 0.3f)
            : kind == DestructKind.DirtMound ? new Color(0.45f, 0.36f, 0.26f) : new Color(0.62f, 0.58f, 0.52f);
        ImpactFx.Puff(center, size, dust, big ? 5 : 2, 1.5f, 2.5f, big ? 6f : 4f);
        if (Params(kind).metal || kind == DestructKind.Vehicle) ImpactFx.Puff(center + Vector3.up * height * 0.5f, size * 0.7f, new Color(0.14f, 0.13f, 0.12f), 3, 3f, 4f, 7f);
    }

    class Updater : MonoBehaviour
    {
        void LateUpdate()
        {
            int n = Mathf.Min(RebuildsPerFrame, dirty.Count);
            for (int i = 0; i < n; i++) dirty[i].Rebuild();
            if (n > 0) dirty.RemoveRange(0, n);
        }
    }

    // Visits the chunks within 'reach' (xz) of a point.
    static int ChunkRange(Vector3 p, float reach, out int x0, out int z0, out int z1)
    {
        x0 = Mathf.FloorToInt((p.x - reach + mapHalf) / chunkSize);
        int x1 = Mathf.FloorToInt((p.x + reach + mapHalf) / chunkSize);
        z0 = Mathf.FloorToInt((p.z - reach + mapHalf) / chunkSize);
        z1 = Mathf.FloorToInt((p.z + reach + mapHalf) / chunkSize);
        return x1;
    }

    // Ants have no physics: pushes a ground point out of the standing trees and reports the top of anything else under it
    // (ants walk over that; see DestructibleChunk.PushOut) in every live chunk it touches.
    public static bool PushOut(ref Vector3 pos, float radius, ref float top, Vector3 move, float side)
    {
        if (chunks.Count == 0) return false;
        bool moved = false;
        int x1 = ChunkRange(pos, radius + 4f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
            for (int cz = z0; cz <= z1; cz++)
                if (chunks.TryGetValue(Key(cx, cz), out var c)) moved |= c.PushOut(ref pos, radius, ref top, move, side);
        return moved;
    }

    // Closest live object within 'reach' metres of a point (its surface), or false.
    public static bool Find(Vector3 p, float reach, out DestructibleChunk chunk, out int index)
    {
        chunk = null; index = -1;
        if (chunks.Count == 0) return false;
        float best = reach;
        int x1 = ChunkRange(p, reach + 12f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            for (int i = 0; i < c.Count; i++)
            {
                if (!c.IsAlive(i)) continue;
                float gap = c.GapTo(i, p, 0.6f);
                if (gap < best) { best = gap; chunk = c; index = i; }
            }
        }
        return chunk != null;
    }

    // Damage one round of 'caliberMm' does to props: grows with the square of the caliber (12.7 mm = 16, 80 mm = 640).
    public static float PropDamage(float caliberMm) { float k = caliberMm / 10f; return k * k * 10f; }

    // Armour: rounds under a quarter of the kind's armour caliber bounce off, then it ramps up to full at the armour caliber.
    static float ArmorFactor(DestructKind kind, float caliberMm)
    {
        float ratio = caliberMm / Mathf.Max(0.1f, Params(kind).armorMm);
        return ratio < 0.25f ? 0f : ratio < 1f ? ratio * ratio : 1f;
    }

    // Ammo hit (point on the scenery collider). Returns true when something broke.
    public static bool Shot(Vector3 point, float caliberMm, Vector3 dir)
    {
        if (!Find(point, 0.7f, out var c, out int i)) return false;
        float f = ArmorFactor(c.Kind(i), caliberMm);
        return f > 0f && c.Hurt(i, PropDamage(caliberMm) * f, dir);
    }

    // Blast: every object whose surface is within 'radius', damage falling off with distance. A burst ignores
    // most of the armour (at least half damage); 'power' scales it (explosive filler, heavy shells).
    public static int Blast(Vector3 center, float radius, float caliberMm, float power)
    {
        if (chunks.Count == 0) return 0;
        int broke = 0;
        float baseDamage = PropDamage(caliberMm) * power;
        int x1 = ChunkRange(center, radius + 12f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            for (int i = 0; i < c.Count; i++)
            {
                if (!c.IsAlive(i)) continue;
                float gap = c.GapTo(i, center, radius);
                if (gap > radius) continue;
                Vector3 away = c.Center(i) - center;
                float k = 1f - Mathf.Clamp01(gap / radius) * 0.5f;
                float f = Mathf.Max(0.5f, ArmorFactor(c.Kind(i), caliberMm));
                if (c.Hurt(i, baseDamage * k * f, away)) broke++;
            }
        }
        return broke;
    }

    // Travelling shock front (mini-nuke): every object whose surface lies between innerR and outerR from the centre
    // takes damage that falls off towards maxR, ignoring armour. Called slice by slice while the ring grows, so
    // each object is hit once, as the front passes. peak = damage at the centre: trees (100 hp) fall almost to maxR,
    // sheds and fences earlier, houses (1500 hp) only close in.
    public static int Wave(Vector3 center, float innerR, float outerR, float maxR, float peak)
    {
        if (chunks.Count == 0 || outerR <= innerR) return 0;
        int broke = 0;
        int x1 = ChunkRange(center, outerR + 12f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            for (int i = 0; i < c.Count; i++)
            {
                if (!c.IsAlive(i)) continue;
                float gap = c.GapTo(i, center, maxR);
                if (gap < innerR || gap >= outerR) continue;
                float f = 1f - Mathf.Clamp01(gap / maxR);
                Vector3 away = c.Center(i) - center;
                if (c.Hurt(i, peak * f * Mathf.Sqrt(f), away)) broke++;
            }
        }
        return broke;
    }

    const float SmashSpeed = 20f / 3.6f;      // m/s along the contact normal
    const float SmallLength = 7f, SmallHeight = 3f;   // footprint side / height below which a prop counts as smaller than a truck

    static bool IsSmall(DestructibleChunk c, int i)
    {
        var kind = c.Kind(i);
        if (kind == DestructKind.Rock || kind == DestructKind.ConcreteWall || kind == DestructKind.DirtMound) return false;
        if (c.data.halfX == null || c.data.halfX.Length == 0) return false;
        return Mathf.Max(c.data.halfX[i], c.data.halfZ[i]) * 2f <= SmallLength && c.data.height[i] <= SmallHeight;
    }

    // Truck contact. Momentum along the contact normal decides: smashed (break), shoved loose (rocks, barrels,
    // crates, cars) or nothing (a normal collision). 'keep' = share of the truck's speed it keeps, 'damageScale' =
    // share of the impact damage that still applies. Returns false when nothing happened.
    // Dozer (DOZER.md): a front hit with a blade counts the truck's momentum x DozerMomentumMul (trees and walls break at a
    // moderate speed with the tank blade) and smashes small props from DozerSmashSpeed instead of 30 km/h.
    public static readonly float[] DozerMomentumMul = { 1f, 1.5f, 2.2f, 3f };
    public static readonly float[] DozerSmashSpeed = { SmashSpeed, 6f, 4f, 2f };

    public static bool Ram(Vector3 contact, Vector3 normal, Vector3 truckVelocity, float truckMass, out float keep, out float damageScale, int dozerTier = 0)
    {
        keep = 1f; damageScale = 1f;
        float approach = -Vector3.Dot(truckVelocity, normal);
        if (approach < 1.5f || !Find(contact - normal * 0.1f, 0.6f, out var c, out int i)) return false;
        var kp = Params(c.Kind(i));
        dozerTier = Mathf.Clamp(dozerTier, 0, 3);
        float momentum = truckMass * approach * DozerMomentumMul[dozerTier];
        if (momentum >= kp.breakMomentum)
        {
            c.Break(i, -normal);
            keep = kp.speedKeep; damageScale = kp.ramDamage;
            return true;
        }
        // Anything smaller than a truck (not a rock) is smashed at 30 km/h whatever the truck weighs.
        if (approach >= DozerSmashSpeed[dozerTier] && IsSmall(c, i))
        {
            c.Break(i, -normal);
            keep = kp.speedKeep; damageScale = kp.ramDamage;
            return true;
        }
        if (kp.pushMomentum > 0f && momentum >= kp.pushMomentum)
        {
            float loose = c.LooseMass(i);
            keep = truckMass / (truckMass + loose);          // inelastic shove
            Vector3 v = truckVelocity; v.y = 0f;
            c.Detach(i, v * keep, -normal);
            damageScale = 0.3f;
            return true;
        }
        return false;
    }

    // Blade probe: the dozer blade sticks out ahead of the hull, so props in front of it are smashed before the hull touches
    // them (same thresholds as Ram). 'tip' = middle of the blade's front edge. Returns true when something broke.
    public static bool DozerSweep(Vector3 tip, Vector3 forward, float halfWidth, Vector3 velocity, float truckMass, int tier, out float keep)
    {
        keep = 1f;
        tier = Mathf.Clamp(tier, 0, 3);
        float approach = Vector3.Dot(velocity, forward);
        if (tier <= 0 || approach < 1.5f) return false;
        bool any = false;
        for (int n = 0; n < 3; n++)
        {
            if (!Find(tip, halfWidth, out var c, out int i)) break;
            var kp = Params(c.Kind(i));
            bool smash = truckMass * approach * DozerMomentumMul[tier] >= kp.breakMomentum || (approach >= DozerSmashSpeed[tier] && IsSmall(c, i));
            if (!smash) break;
            c.Break(i, forward);
            keep = Mathf.Min(keep, kp.speedKeep);
            any = true;
        }
        return any;
    }

    // Objects without a collider (bushes, open gates, low props) are swept by the truck's body. Called a few times a second.
    public static int SweepSoft(Vector3 center, float reach, Vector3 velocity, float truckMass)
    {
        if (chunks.Count == 0 || velocity.sqrMagnitude < 2.5f * 2.5f) return 0;
        int broke = 0;
        float momentum = truckMass * velocity.magnitude;
        int x1 = ChunkRange(center, reach + 12f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            foreach (int i in c.Soft)
            {
                if (!c.IsAlive(i)) continue;
                if (momentum < Mathf.Min(Params(c.Kind(i)).breakMomentum, 8000f)) continue;
                if (c.GapTo(i, center, 0.5f) > reach) continue;
                c.Break(i, velocity.normalized);
                broke++;
            }
        }
        return broke;
    }

    // Bullet path vs the objects that have no collider (the scenery linecast cannot see them): first live one the
    // segment enters, with the distance to the entry point.
    public static bool SegmentHit(Vector3 from, Vector3 to, out float distance, out DestructibleChunk chunk, out int index)
    {
        distance = 0f; chunk = null; index = -1;
        if (chunks.Count == 0) return false;
        float best = float.MaxValue;
        Vector3 d = to - from; float len = d.magnitude;
        if (len < 1e-4f) return false;
        d /= len;
        Vector3 mid = (from + to) * 0.5f;
        int x1 = ChunkRange(mid, len * 0.5f + 14f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            foreach (int i in c.Soft)
            {
                if (!c.IsAlive(i)) continue;
                if (c.RayBox(i, from, d, len, out float t) && t < best) { best = t; chunk = c; index = i; }
            }
        }
        distance = best;
        return chunk != null;
    }

    // Ammo hit on a known record (an object without a collider).
    public static bool ShotRecord(DestructibleChunk c, int i, float caliberMm, Vector3 dir)
    {
        float f = ArmorFactor(c.Kind(i), caliberMm);
        return f > 0f && c.Hurt(i, PropDamage(caliberMm) * f, dir);
    }

    // ---- Saved destroyed state (DEBRIS_AND_RUINS.md): objects smashed by the player (not shoved loose ones) ----
    // Packed (cx << 48 | cz << 32 | index). Applied to a chunk when it registers in the live scene.
    static readonly HashSet<long> broken = new HashSet<long>();
    static readonly HashSet<long> ruinKeys = new HashSet<long>();
    static ulong liveScene = ulong.MaxValue;

    static long Pack(int cx, int cz, int i) => ((long)cx << 48) | ((long)cz << 32) | (uint)i;

    internal static void NoteBroken(int cx, int cz, int i) => broken.Add(Pack(cx, cz, i));

    // One ruin per object, even if the chunk re-registers.
    internal static bool ClaimRuin(int cx, int cz, int i) => ruinKeys.Add(Pack(cx, cz, i));

    public static int BrokenCount => broken.Count;

    public static long[] CaptureDestroyed()
    {
        var a = new long[broken.Count];
        broken.CopyTo(a);
        return a;
    }

    static void ApplyPending(DestructibleChunk c)
    {
        var list = new List<int>();
        long pre = Pack(c.data.cx, c.data.cz, 0);
        foreach (long k in broken) if ((k & ~0xffffffffL) == pre) list.Add((int)(k & 0xffffffffL));
        if (list.Count > 0) c.ApplyDestroyed(list);
    }

    // Start of a game: new game = everything intact, load = the saved list (null in old saves).
    public static void ResetWorld(long[] saved)
    {
        broken.Clear(); ruinKeys.Clear();
        foreach (var c in chunks.Values) c.Revive();
        dirty.Clear();
        foreach (var g in ruins) if (g != null) Object.Destroy(g);
        ruins.Clear();
        foreach (var g in looseProps) if (g != null) Object.Destroy(g);
        looseProps.Clear();
        DebrisSystem.Clear();
        liveScene = ulong.MaxValue;
        foreach (var c in chunks.Values) { liveScene = c.gameObject.scene.handle.GetRawData(); break; }
        if (saved != null)
        {
            foreach (long k in saved) broken.Add(k);
            foreach (var c in chunks.Values) ApplyPending(c);
        }
    }

    // ---- Test helpers (F1 debug) ----

    // Breaks the nearest live object of a kind within 'reach' of a point, pushed along 'dir'. Returns false when none is near.
    public static bool DebugBreakNearest(Vector3 p, float reach, int kind, Vector3 dir)
    {
        float best = reach;
        DestructibleChunk bc = null; int bi = -1;
        int x1 = ChunkRange(p, reach + 12f, out int x0, out int z0, out int z1);
        for (int cx = x0; cx <= x1; cx++)
        for (int cz = z0; cz <= z1; cz++)
        {
            if (!chunks.TryGetValue(Key(cx, cz), out var c)) continue;
            for (int i = 0; i < c.Count; i++)
            {
                if (!c.IsAlive(i) || (kind >= 0 && (int)c.Kind(i) != kind)) continue;
                float gap = c.GapTo(i, p, 4f);
                if (gap < best) { best = gap; bc = c; bi = i; }
            }
        }
        if (bc == null) return false;
        bc.Break(bi, dir);
        return true;
    }

    // Any scenery material (colour source for synthetic debris), or null when no chunk is loaded.
    public static Material AnyMaterial()
    {
        foreach (var c in chunks.Values) { var mr = c.GetComponent<MeshRenderer>(); if (mr != null && mr.sharedMaterial != null) return mr.sharedMaterial; }
        return null;
    }

    // Spawns a debris burst of a kind at a point without needing a real prop (uses 'template' for colours).
    public static void DebugBurst(DestructKind kind, Vector3 pos, Vector3 dir, Material template)
    {
        var kp = Params(kind);
        float half = kind == DestructKind.House ? 4f : kind == DestructKind.Shed ? 2f : kind == DestructKind.Vehicle ? 1.2f : kind == DestructKind.Rock ? 1.2f : 0.6f;
        float h = kind == DestructKind.House ? 4f : kind == DestructKind.Tree ? 5f : 1.2f;
        DebrisSystem.Burst(kind, pos, half, half, 0f, h, dir, null, template);
        if (kp.ruin > 0f && template != null)
            RegisterRuin(RuinBuilder.Build(pos, half, half, 0f, h, kp.ruin, new[] { template }));
    }

    static GameObject ruinRoot;
    static readonly List<GameObject> ruins = new List<GameObject>();
    const int MaxRuins = 300;

    internal static void RegisterRuin(GameObject go)
    {
        if (ruinRoot == null) ruinRoot = new GameObject("Ruins");
        go.transform.SetParent(ruinRoot.transform, true);
        ruins.RemoveAll(g => g == null);
        ruins.Add(go);
        while (ruins.Count > MaxRuins) { Object.Destroy(ruins[0]); ruins.RemoveAt(0); }
    }

    // Loose (shoved) props: capped, the oldest is removed first.
    const int MaxLoose = 24;
    static readonly List<GameObject> looseProps = new List<GameObject>();

    internal static void RegisterLoose(GameObject go)
    {
        looseProps.RemoveAll(g => g == null);
        looseProps.Add(go);
        while (looseProps.Count > MaxLoose) { Object.Destroy(looseProps[0]); looseProps.RemoveAt(0); }
    }
}
