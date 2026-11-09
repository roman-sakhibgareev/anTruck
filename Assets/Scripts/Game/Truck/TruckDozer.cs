using System.Collections.Generic;
using UnityEngine;

// Bulldozer ram upgrade (Docs/Design/DOZER.md): garage slot "Отвал" (PartSlot.Dozer), three tiers in catalog order:
// 1 steel ram bars, 2 simple dozer blade, 3 reinforced tank dozer blade. Ants hit by the front of the truck are rammed
// harder, from a lower speed, stunned longer and shoved aside; the truck takes less ram damage. Replaces the "Таран"
// level-up card (no longer offered). The blade has its own contact box in front of the hull (AntManager.HandleTruckContact).
// Models are procedural boxes fitted to each chassis (Blender kit requested).
public class TruckDozer : MonoBehaviour
{
    // Per tier (0 = none).
    public static readonly float[] DamageMul = { 1f, 1.6f, 2.5f, 4f };      // ram damage to the ant
    public static readonly float[] SelfMul = { 1f, 0.5f, 0.25f, 0.1f };      // ram damage to the truck (also hull rams and front prop smashes)
    public static readonly float[] MinSpeed = { 10f, 8f, 6f, 4f };           // m/s from which a front hit is a ram
    public static readonly float[] StunMul = { 1f, 1.2f, 1.4f, 1.7f };
    public static readonly float[] GiantFactor = { 0.25f, 0.35f, 0.5f, 0.7f }; // share of the ram damage giants take
    public static readonly float[] ShoveMul = { 0f, 0.3f, 0.6f, 0.9f };      // ant shove speed = truck speed x this
    public const float MaxShove = 14f;

    TruckEntity entity;
    Transform kitRoot;
    string kitChassis;
    List<ArmorKit.Piece> pieces = new List<ArmorKit.Piece>();
    readonly Vector3[] boxCenter = new Vector3[4], boxHalf = new Vector3[4];   // contact box per tier, truck-root space
    int shownTier = -1;
    bool dirty = true;
    readonly List<GameObject> hiddenCardPieces = new List<GameObject>();

    TruckLoadout Loadout => entity != null ? entity.Loadout : null;

    int TierOf(TruckPart part)
    {
        var lo = Loadout;
        if (part == null || lo == null || lo.catalog == null) return 0;
        return Mathf.Clamp(lo.catalog.ForSlot(PartSlot.Dozer).IndexOf(part), 0, 3);
    }

    // What the truck has fitted (a garage preview counts: the look and the test drive match).
    public int Tier => Loadout != null ? TierOf(Loadout.Get(PartSlot.Dozer)) : 0;

    void Awake() { entity = GetComponent<TruckEntity>(); }

    void Start()
    {
        if (entity.Loadout != null) entity.Loadout.Changed += MarkDirty;
        dirty = true;
    }

    void OnDestroy()
    {
        if (entity != null && entity.Loadout != null) entity.Loadout.Changed -= MarkDirty;
    }

    void MarkDirty() => dirty = true;

    // Nearest point of the blade's contact box (world). False without a blade.
    public bool ClosestPoint(Vector3 world, out Vector3 point)
    {
        point = world;
        int t = shownTier;
        if (t <= 0 || t > 3 || boxHalf[t] == Vector3.zero) return false;
        Vector3 l = transform.InverseTransformPoint(world) - boxCenter[t];
        Vector3 h = boxHalf[t];
        l.x = Mathf.Clamp(l.x, -h.x, h.x);
        l.y = Mathf.Clamp(l.y, -h.y, h.y);
        l.z = Mathf.Clamp(l.z, -h.z, h.z);
        point = transform.TransformPoint(l + boxCenter[t]);
        return true;
    }

    // Middle of the blade's front edge (world) and half its width; false without a blade.
    public bool Blade(out Vector3 tip, out float halfWidth)
    {
        tip = transform.position; halfWidth = 0f;
        int t = shownTier;
        if (t <= 0 || t > 3 || boxHalf[t] == Vector3.zero) return false;
        tip = transform.TransformPoint(boxCenter[t] + new Vector3(0f, 0f, boxHalf[t].z));
        halfWidth = boxHalf[t].x;
        return true;
    }

    void LateUpdate()
    {
        if (entity == null) return;
        if (dirty)
        {
            dirty = false;
            var lo = Loadout;
            if (lo == null || lo.catalog == null || entity.Chassis == null) return;
            string chassis = entity.Chassis.Current;
            if (string.IsNullOrEmpty(chassis)) return;
            if (chassis != kitChassis) Rebuild(chassis);
            int tier = Tier;
            foreach (var p in pieces) if (p.go != null) p.go.SetActive(p.tier == tier);
            shownTier = tier;
        }
        // The level-up card bumper pieces (ram bar, spikes) would sit inside the blade.
        if (Time.frameCount % 20 == 0) HideCardBumper(shownTier > 0);
    }

    void HideCardBumper(bool hide)
    {
        if (hide)
            foreach (var r in GetComponentsInChildren<Transform>(false))
                if (r.name.StartsWith("UP_Armor_BumperRam") || r.name.StartsWith("UP_Armor_Spikes"))
                {
                    r.gameObject.SetActive(false);
                    hiddenCardPieces.Add(r.gameObject);
                }
        if (!hide && hiddenCardPieces.Count > 0)
        {
            foreach (var g in hiddenCardPieces) if (g != null) g.SetActive(true);
            hiddenCardPieces.Clear();
        }
    }

    void Rebuild(string chassis)
    {
        if (kitRoot != null) Destroy(kitRoot.gameObject);
        pieces = new List<ArmorKit.Piece>();
        kitChassis = chassis;
        shownTier = -1;
        TruckChassis.Variant variant = null;
        foreach (var v in entity.Chassis.variants) if (v.id == chassis) variant = v;
        if (variant == null) return;
        kitRoot = new GameObject("DozerKit_" + chassis).transform;
        kitRoot.SetParent(transform, false);
        var b = new ArmorKit.Builder(kitRoot, transform);
        BuildKit(b, variant, transform, boxCenter, boxHalf);
        pieces = b.pieces;
        foreach (var p in pieces) p.go.SetActive(false);
    }

    // ---------- Models ----------

    static readonly Color Paint = new Color(0.20f, 0.23f, 0.15f);
    static readonly Color PaintDark = new Color(0.14f, 0.16f, 0.11f);
    static readonly Color Edge = new Color(0.42f, 0.41f, 0.38f);     // worn cutting edge
    static readonly Color Pipe = new Color(0.16f, 0.16f, 0.16f);
    static readonly Color Ram = new Color(0.55f, 0.53f, 0.48f);      // hydraulic rams

    // Builds the three tiers for a chassis (truck-root space) and fills the contact boxes. Public for edit-mode renders.
    public static void BuildKit(ArmorKit.Builder b, TruckChassis.Variant v, Transform root, Vector3[] center, Vector3[] half)
    {
        var spec = TruckSpecs.Get(v.id);
        var prof = BodyProfile.Of(v, root);
        Vector3 wheel = v.wheelMeshes[0] != null ? root.InverseTransformPoint(v.wheelMeshes[0].position) : new Vector3(spec.halfWidth * 0.8f, 0.45f, spec.zFront - 1f);
        float r = v.colliderRadius.Length > 0 ? v.colliderRadius[0] : 0.45f;
        float ground = wheel.y - r - TruckChassis.RideGap(r);
        float track = Mathf.Abs(wheel.x) + 0.17f;           // outer face of the front tyres
        float bodyHalf = spec.halfWidth;
        // Front of the body around bumper height (the bumper is part of the body mesh).
        float front = Mathf.Max(spec.zFront - 0.05f, prof.Z(-bodyHalf * 0.8f, bodyHalf * 0.8f, ground + 0.3f, ground + 1.3f, spec.zFront, 0.995f));
        // Room for the tier-4 armor glacis (TruckArmor) between the bumper and the blade.
        float z = front + 0.3f;
        float anchorZ = front - 0.25f;                       // where the arms go into the frame under the bumper
        float frameX = Mathf.Min(bodyHalf * 0.45f, 0.5f);

        // ---- Tier 1: steel ram bars ----
        {
            float w = Mathf.Max(bodyHalf * 1.7f, track * 1.7f), y0 = ground + 0.32f, y1 = ground + 1.15f, h = y1 - y0;
            b.Begin("DozerBars", 1, new Vector3(0f, (y0 + y1) * 0.5f, z), Quaternion.identity, Vector3.forward);
            bool bars = b.Model("DZ_Bars", new Vector3(w / 2.6f, h / 0.83f, 1f));
            if (!bars)
            {
                foreach (float k in new[] { -0.5f, 0f, 0.5f })
                    b.Box(new Vector3(0f, k * h * 0.9f, 0.04f), new Vector3(w, 0.085f, 0.085f), Pipe);
                for (int i = 0; i < 4; i++)
                {
                    float x = -w * 0.5f + 0.05f + (w - 0.1f) * i / 3f;
                    b.Box(new Vector3(x, 0f, 0.04f), new Vector3(0.08f, h, 0.08f), Pipe);
                }
            }
            // Pointed ram prongs at the bottom, struts back into the frame.
            foreach (int s in new[] { -1, 1 })
            {
                if (!bars) b.Box(new Vector3(s * w * 0.3f, -h * 0.5f + 0.02f, 0.18f), new Vector3(0.1f, 0.1f, 0.3f), Edge, new Vector3(0f, s * 12f, 0f));
                float reach = z + 0.04f - anchorZ;
                b.Box(new Vector3(s * frameX, -h * 0.25f, -reach * 0.5f + 0.04f), new Vector3(0.09f, 0.09f, reach), Pipe);
                b.Box(new Vector3(s * frameX, h * 0.18f, -reach * 0.45f + 0.04f), new Vector3(0.07f, 0.07f, reach * 1.05f), Pipe, new Vector3(18f, 0f, 0f));
            }
            b.End();
            center[1] = new Vector3(0f, (y0 + y1) * 0.5f, (front + z + 0.3f) * 0.5f);
            half[1] = new Vector3(w * 0.5f, h * 0.5f, (z + 0.3f - front) * 0.5f);
        }

        // ---- Tier 2: plain dozer blade ----
        {
            float w = track * 2f + 0.1f, y0 = ground + 0.16f, h = 0.85f, y1 = y0 + h;
            b.Begin("DozerBlade", 2, new Vector3(0f, y0, z + 0.1f), Quaternion.identity, Vector3.forward);
            if (!b.Model("DZ_Blade", new Vector3(w / 2.6f, 1f, 1f)))
            {
            Moldboard(b, w, h, 0.04f, Paint, PaintDark);
            b.Box(new Vector3(0f, 0.04f, 0.2f), new Vector3(w, 0.08f, 0.09f), Edge);                         // cutting edge
            for (int i = 0; i < 3; i++)                                                                      // back ribs
                b.Box(new Vector3((i - 1) * w * 0.33f, h * 0.5f, -0.07f), new Vector3(0.06f, h * 0.85f, 0.1f), PaintDark);
            }
            Arms(b, z + 0.1f, anchorZ, frameX, ground, y0, 0.11f, PaintDark, false);
            b.End();
            center[2] = new Vector3(0f, (y0 + y1) * 0.5f, (front + z + 0.35f) * 0.5f);
            half[2] = new Vector3(w * 0.5f, h * 0.5f, (z + 0.35f - front) * 0.5f);
        }

        // ---- Tier 3: reinforced tank dozer blade ----
        {
            float w = track * 2f + 0.4f, y0 = ground + 0.1f, h = 1.15f, y1 = y0 + h;
            b.Begin("DozerTank", 3, new Vector3(0f, y0, z + 0.12f), Quaternion.identity, Vector3.forward);
            bool tank = b.Model("DZ_Tank", new Vector3(w / 3f, 1f, 1f));
            if (!tank) {
            Moldboard(b, w, h, 0.06f, Paint, PaintDark);
            b.Box(new Vector3(0f, 0.05f, 0.24f), new Vector3(w, 0.1f, 0.12f), Edge);                         // heavy cutting edge
            int teeth = Mathf.RoundToInt(w / 0.32f);
            for (int i = 0; i < teeth; i++)                                                                  // ripper teeth
            {
                float x = -w * 0.5f + 0.16f + (w - 0.32f) * i / Mathf.Max(1, teeth - 1);
                b.Box(new Vector3(x, 0.02f, 0.33f), new Vector3(0.09f, 0.07f, 0.16f), Edge, new Vector3(12f, 0f, 0f));
            }
            // Bolted armour facing in three panels with bolt rows, and a top beam with spikes.
            for (int i = -1; i <= 1; i++)
            {
                // On the two middle strips only, so the concave profile still shows from the side.
                b.Box(new Vector3(i * w * 0.335f, h * 0.5f, 0.07f), new Vector3(w * 0.31f, h * 0.36f, 0.03f), PaintDark);
                for (int k = -2; k <= 2; k++)
                {
                    b.Box(new Vector3(i * w * 0.335f + k * w * 0.06f, h * 0.5f + h * 0.15f, 0.092f), new Vector3(0.035f, 0.035f, 0.02f), ArmorKit.Bolt);
                    b.Box(new Vector3(i * w * 0.335f + k * w * 0.06f, h * 0.5f - h * 0.15f, 0.092f), new Vector3(0.035f, 0.035f, 0.02f), ArmorKit.Bolt);
                }
            }
            b.Box(new Vector3(0f, h - 0.02f, 0.05f), new Vector3(w + 0.04f, 0.1f, 0.16f), PaintDark);
            int spikes = Mathf.RoundToInt(w / 0.45f);
            for (int i = 0; i < spikes; i++)
            {
                float x = -w * 0.5f + 0.2f + (w - 0.4f) * i / Mathf.Max(1, spikes - 1);
                b.Box(new Vector3(x, h + 0.04f, 0.14f), new Vector3(0.06f, 0.06f, 0.2f), Edge, new Vector3(-25f, 0f, 0f));
            }
            // Side wings angled forward, so ants slide off to the sides.
            foreach (int s in new[] { -1, 1 })
            {
                b.Box(new Vector3(s * (w * 0.5f + 0.1f), h * 0.5f, 0.1f), new Vector3(0.05f, h * 0.95f, 0.3f), PaintDark, new Vector3(0f, -s * 30f, 0f));
                b.Box(new Vector3(s * (w * 0.5f + 0.17f), 0.05f, 0.22f), new Vector3(0.06f, 0.1f, 0.12f), Edge, new Vector3(0f, -s * 30f, 0f));
            }
            for (int i = 0; i < 5; i++)                                                                      // back ribs
                b.Box(new Vector3((i - 2) * w * 0.22f, h * 0.5f, -0.08f), new Vector3(0.08f, h * 0.9f, 0.14f), PaintDark);
            b.Box(new Vector3(0f, h * 0.62f, -0.13f), new Vector3(w * 0.9f, 0.12f, 0.08f), PaintDark);      // cross beam
            }
            Arms(b, z + 0.12f, anchorZ, frameX, ground, y0, 0.16f, PaintDark, true);
            b.End();
            center[3] = new Vector3(0f, (y0 + y1) * 0.5f, (front + z + 0.5f) * 0.5f);
            half[3] = new Vector3(w * 0.5f + 0.2f, h * 0.5f, (z + 0.5f - front) * 0.5f);
        }
    }

    // Concave blade from four strips (bottom and top lean forward), origin at the bottom centre, +Z forward.
    static void Moldboard(ArmorKit.Builder b, float w, float h, float thick, Color c, Color c2)
    {
        float s = h / 4f;
        b.Box(new Vector3(0f, s * 0.5f, 0.12f), new Vector3(w, s * 1.05f, thick), c, new Vector3(-35f, 0f, 0f));
        b.Box(new Vector3(0f, s * 1.5f, 0.03f), new Vector3(w, s * 1.05f, thick), c, new Vector3(-8f, 0f, 0f));
        b.Box(new Vector3(0f, s * 2.5f, 0.03f), new Vector3(w, s * 1.05f, thick), c, new Vector3(10f, 0f, 0f));
        b.Box(new Vector3(0f, s * 3.5f, 0.11f), new Vector3(w, s * 1.05f, thick), c2, new Vector3(30f, 0f, 0f));
    }

    // Push arms from the blade back into the frame under the bumper, plus two lift rams. Piece origin = blade bottom.
    static void Arms(ArmorKit.Builder b, float bladeZ, float anchorZ, float frameX, float ground, float bladeY, float thick, Color c, bool heavy)
    {
        float frameY = ground + 0.5f - bladeY;          // frame rail height, piece space
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 a = new Vector3(s * frameX, 0.25f, -0.1f), e = new Vector3(s * frameX, frameY, anchorZ - bladeZ);
            Beam(b, a, e, thick, c);
            if (heavy) Beam(b, a + new Vector3(0f, 0.35f, 0f), e + new Vector3(0f, 0.08f, 0f), thick * 0.7f, c);   // second arm
            // Lift ram: from the frame horn up to the blade back.
            Vector3 r0 = new Vector3(s * (frameX + 0.12f), frameY + 0.35f, anchorZ - bladeZ + 0.1f), r1 = new Vector3(s * (frameX + 0.12f), 0.6f, -0.12f);
            Beam(b, r0, Vector3.Lerp(r0, r1, 0.55f), 0.09f, PaintDark);
            Beam(b, Vector3.Lerp(r0, r1, 0.5f), r1, 0.05f, Ram);
        }
        Beam(b, new Vector3(-frameX, frameY, anchorZ - bladeZ + 0.05f), new Vector3(frameX, frameY, anchorZ - bladeZ + 0.05f), thick, c);   // cross tube
    }

    static void Beam(ArmorKit.Builder b, Vector3 from, Vector3 to, float thick, Color c)
    {
        Vector3 d = to - from;
        if (d.sqrMagnitude < 1e-6f) return;
        b.Box((from + to) * 0.5f, new Vector3(thick, thick, d.magnitude), c, Quaternion.LookRotation(d).eulerAngles);
    }
}
