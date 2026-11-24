using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Dirt walls. The workers of a hill pile up heaps in a ring around its dome (moundGap away), as many
// slots as its level allows (settings.moundSlots), the slots facing the player's base first. The
// numbers live on the hill (moundMask: bit = slot built, moundProgress), so they are simulated and
// saved like everything else; the heaps become real objects (AntMound: model + collider) only when
// a truck is within moundViewRadius. A heap shot to pieces is rebuilt over time.
public partial class AnthillSystem
{
    static int Bits(int mask)
    {
        int n = 0;
        while (mask != 0) { n += mask & 1; mask >>= 1; }
        return n;
    }

    // Turn of the ring, fixed by the hill (so the slots stay put).
    static float MoundYaw(Anthill h) => (h.id * 47 % 360);

    static float SlotAngle(Anthill h, int slot, int slots) => MoundYaw(h) + 360f * slot / Mathf.Max(1, slots);

    static Vector3 AngleDir(float degrees) => Quaternion.Euler(0f, degrees, 0f) * Vector3.forward;

    float MoundRingRadius(Anthill h) => h.radius + settings.moundGap + settings.moundThickness * 0.5f;

    // Free slot facing the base the most (-1 = ring complete).
    int NextMoundSlot(Anthill h, int slots, int mask)
    {
        Vector3 toBase = BaseCenter - h.position;
        toBase.y = 0f;
        float baseAngle = Mathf.Atan2(toBase.x, toBase.z) * Mathf.Rad2Deg;
        int best = -1;
        float bestDelta = float.MaxValue;
        for (int i = 0; i < slots; i++)
        {
            if ((mask & (1 << i)) != 0) continue;
            float d = Mathf.Abs(Mathf.DeltaAngle(SlotAngle(h, i, slots), baseAngle));
            if (d < bestDelta)
            {
                bestDelta = d;
                best = i;
            }
        }
        return best;
    }

    // Every sim tick, per living hill: the workers at home add to the next heap; the real heaps follow the numbers.
    void UpdateMounds(Anthill h, float t)
    {
        if (h.abomination || h.IsRuins)
        {
            SyncMounds(h);
            return;
        }
        int slots = settings.MoundSlots(h.level);
        int full = slots >= 16 ? -1 : (1 << slots) - 1;
        h.moundMask &= full;
        bool peace = Time.time - h.lastHillHit > 10f && !h.aggro;
        if (h.hasQueen && peace && Bits(h.moundMask) < slots && h.Workers >= settings.moundMinWorkers)
        {
            h.moundProgress += Mathf.Min(h.Workers, 10) / 10f * t / Mathf.Max(1f, settings.moundBuildSeconds);
            if (h.moundProgress >= 1f)
            {
                h.moundProgress = 0f;
                int slot = NextMoundSlot(h, slots, h.moundMask);
                if (slot >= 0) h.moundMask |= 1 << slot;
            }
        }
        SyncMounds(h);
    }

    void SyncMounds(Anthill h)
    {
        int slots = settings.MoundSlots(h.level);
        if (slots == 0) { h.moundMask = 0; h.moundProgress = 0f; }
        bool near = !h.IsRuins && !h.abomination && slots > 0 && h.moundMask != 0
            && AntManager.DistanceToPlayers(h.position) < settings.moundViewRadius;
        if (!near || h.moundShownLevel != h.level)
        {
            for (int i = h.mounds.Count - 1; i >= 0; i--) if (h.mounds[i] != null) Destroy(h.mounds[i].gameObject);
            h.mounds.Clear();
            if (!near) return;
        }
        // Heaps finished while the others stand there grow out of the ground; a ring that comes into view is just there.
        bool fresh = h.moundShownLevel != h.level;
        bool established = h.mounds.Count > 0 && !fresh;
        h.moundShownLevel = h.level;
        for (int i = h.mounds.Count - 1; i >= 0; i--)
        {
            var m = h.mounds[i];
            if (m == null || (h.moundMask & (1 << m.slot)) == 0)
            {
                if (m != null) Destroy(m.gameObject);
                h.mounds.RemoveAt(i);
            }
        }
        for (int slot = 0; slot < slots; slot++)
        {
            if ((h.moundMask & (1 << slot)) == 0) continue;
            bool exists = false;
            for (int k = 0; k < h.mounds.Count; k++) if (h.mounds[k].slot == slot) { exists = true; break; }
            if (exists) continue;
            h.mounds.Add(CreateMound(h, slot, slots, established));
        }
    }

    AntMound CreateMound(Anthill h, int slot, int slots, bool rising)
    {
        Vector3 radial = AngleDir(SlotAngle(h, slot, slots));
        float ring = MoundRingRadius(h);
        float arc = 2f * Mathf.PI * ring / slots;
        // A little variety: length, height and sideways shift fixed by hill and slot.
        float j1 = Mathf.Abs(Mathf.Sin(slot * 7.31f + h.id * 1.7f)), j2 = Mathf.Abs(Mathf.Sin(slot * 3.17f + h.id * 0.9f));
        float length = arc * settings.moundArcShare * (0.85f + 0.3f * j1);
        float height = settings.moundHeight * (0.8f + 0.4f * j2);
        Vector3 pos = h.position + radial * ring;
        // Fit the heap to the ground: it lies along the ring (tangent), so sample both ends and the
        // sides, tilt it along the slope and sink it to the lowest point, so no end hangs in the air.
        Vector3 tangent = Vector3.Cross(Vector3.up, radial);
        float half = length * 0.5f, side = settings.moundThickness * 0.5f;
        float hA = ants.GroundHeight(pos - tangent * half), hB = ants.GroundHeight(pos + tangent * half);
        float hC = ants.GroundHeight(pos);
        float hIn = ants.GroundHeight(pos - radial * side), hOut = ants.GroundHeight(pos + radial * side);
        float roll = Mathf.Clamp(Mathf.Atan2(hB - hA, length) * Mathf.Rad2Deg, -35f, 35f);
        pos.y = Mathf.Min(Mathf.Min((hA + hB) * 0.5f, hC), Mathf.Min(hIn, hOut)) - 0.1f;
        Quaternion tilt = Quaternion.AngleAxis(-roll, radial);
        GameObject model = null;
        if (settings.moundModels != null && settings.moundModels.Length > 0)
            model = settings.moundModels[Mathf.Abs(slot + h.id) % settings.moundModels.Length];
        var mound = AntMound.Create(h, slot, pos, radial, length, settings.moundThickness, height, settings.moundHealth * Evolution.HpMult(h.tier), settings.moundColor, model, settings.moundWornModel, rising);
        mound.transform.rotation = tilt * mound.transform.rotation;
        return mound;
    }

    // A heap worn down: gone, a puff of dirt, the workers will pile it up again.
    public void OnMoundDestroyed(AntMound m)
    {
        var h = m.hill;
        h.moundMask &= ~(1 << m.slot);
        h.mounds.Remove(m);
        StructureViews.Burst(m.transform.position + Vector3.up, Mathf.Max(m.length * 0.4f, 2f), AntMound.DirtMaterial(settings.moundColor), 8);
        Destroy(m.gameObject);
    }

    // The ring is made bigger by a level-up: heaps keep their place by angle in the new ring.
    void RemapMounds(Anthill h, int oldLevel, int newLevel)
    {
        int oldSlots = settings.MoundSlots(oldLevel), newSlots = settings.MoundSlots(newLevel);
        if (h.moundMask == 0 || oldSlots == newSlots || newSlots == 0) return;
        int mask = 0;
        for (int i = 0; i < oldSlots; i++)
        {
            if ((h.moundMask & (1 << i)) == 0) continue;
            float angle = SlotAngle(h, i, oldSlots);
            int best = -1;
            float bestDelta = float.MaxValue;
            for (int k = 0; k < newSlots; k++)
            {
                if ((mask & (1 << k)) != 0) continue;
                float d = Mathf.Abs(Mathf.DeltaAngle(SlotAngle(h, k, newSlots), angle));
                if (d < bestDelta) { bestDelta = d; best = k; }
            }
            if (best >= 0) mask |= 1 << best;
        }
        h.moundMask = mask;
    }

    // Explosion: every real heap the blast reaches takes the damage.
    public void SplashMounds(Vector3 point, float radius, float damage)
    {
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.mounds.Count == 0 || FlatDistance(point, h.position) > h.radius + settings.moundGap + settings.moundThickness + radius + 10f) continue;
            for (int k = h.mounds.Count - 1; k >= 0; k--)
            {
                var m = h.mounds[k];
                if (m == null) continue;
                if (FlatDistance(point, m.transform.position) <= radius + m.length * 0.5f && Mathf.Abs(point.y - m.transform.position.y) < radius + m.height + 2f)
                    m.Damage(damage * 0.6f);
            }
        }
    }

    // Debug: finish the ring of a hill (or of all of them).
    public void DebugBuildMounds(Anthill only)
    {
        foreach (var h in anthills)
        {
            if ((only != null && h != only) || h.IsRuins || h.abomination) continue;
            int slots = settings.MoundSlots(h.level);
            h.moundMask = slots >= 16 ? -1 : (1 << slots) - 1;
        }
    }

    public string MoundReport()
    {
        var sb = new StringBuilder();
        int built = 0, total = 0, real = 0, hillsWith = 0;
        foreach (var h in anthills)
        {
            if (h.IsRuins || h.abomination) continue;
            built += Bits(h.moundMask);
            total += settings.MoundSlots(h.level);
            real += h.mounds.Count;
            if (h.moundMask != 0) hillsWith++;
        }
        sb.Append($"mounds built {built}/{total} on {hillsWith} hills, real objects {real}");
        return sb.ToString();
    }
}
