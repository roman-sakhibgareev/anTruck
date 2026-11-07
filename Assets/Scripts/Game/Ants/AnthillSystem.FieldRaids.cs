using UnityEngine;

// Field raids (Docs/Design/FIELD_RAIDS.md): raids only set off from hills near the base, so a truck that hunts far
// out met only guards and hunters. Now, while the truck is far from the base, a pack of soldiers from the nearest
// hill appears out of sight ahead of it and walks at it. The pack grows with play time and truck rating, counts
// against the director's attack budget and stops during relax phases. Standard / Very easy only.
public partial class AnthillSystem
{
    float fieldTimer = 60f;

    void UpdateFieldRaids(float t)
    {
        if (!settings.fieldRaids || !Difficulty.Directed || GraceActive) return;
        fieldTimer -= t;
        if (fieldTimer > 0f) return;
        fieldTimer = 5f;
        var truck = GameManager.Instance != null ? GameManager.Instance.LocalTruck : null;
        if (truck == null || truck.Health == null || !truck.Health.IsAlive || truck.IgnoredByAnts) return;
        Vector3 tp = truck.transform.position;
        if (FlatDistance(tp, BaseCenter) < settings.fieldMinBaseDistance || dirRelaxing) return;

        float k = Mathf.Clamp01(GameTime / Mathf.Max(1f, settings.fieldRampSeconds));
        int size = Mathf.RoundToInt(Mathf.Lerp(settings.fieldSize.x, settings.fieldSize.y, k) * (1f + settings.fieldRatingBonus * Mathf.Clamp01(dirRating)));
        size = Mathf.Min(size, Mathf.FloorToInt(BudgetRoom));
        if (size < 6) return;

        // Spot ahead of the truck (random side when it stands), on free ground, out of every truck's sight.
        Vector3 fwd = truck.Body != null ? truck.Body.linearVelocity : Vector3.zero;
        fwd.y = 0f;
        Vector3 spot = default;
        bool found = false;
        for (int i = 0; i < 12 && !found; i++)
        {
            Vector3 dir = fwd.sqrMagnitude > 9f ? Quaternion.Euler(0f, Range(-50f, 50f), 0f) * fwd.normalized : Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward;
            Vector3 p = tp + dir * Range(settings.fieldAmbushDistance.x, settings.fieldAmbushDistance.y);
            p.x = Mathf.Clamp(p.x, mapMin.x, mapMax.x);
            p.z = Mathf.Clamp(p.z, mapMin.y, mapMax.y);
            if (FlatDistance(p, BaseCenter) < settings.fieldMinBaseDistance * 0.6f) continue;
            if (!MapLayers.IsFreeGround(terrain, p, 6f)) continue;
            p.y = ants.GroundHeight(p);
            spot = p;
            found = true;
        }
        if (!found) return;

        // The nearest hill with soldiers to spare pays for the pack.
        Anthill src = null;
        float best = settings.fieldSourceRange;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination || h.giants || h.removed) continue;
            float d = FlatDistance(h.position, spot);
            if (d < best && SpareSoldiers(h) >= 6) { best = d; src = h; }
        }
        if (src == null) { fieldTimer = 20f; return; }
        size = Mathf.Min(size, SpareSoldiers(src));

        var r = CreateRaid(spot, size, 0, src.id);
        src.counts[(int)AntRoleType.Soldier] -= size;
        r.waypoint = new Vector3(tp.x, ants.GroundHeight(tp), tp.z);
        RaidsLaunched++;
        SessionLog.Event("field", "size", size, "x", Mathf.Round(spot.x), "z", Mathf.Round(spot.z), "src", src.id);
        fieldTimer = Mathf.Lerp(settings.fieldInterval.x, settings.fieldInterval.y, k) * Range(0.8f, 1.2f);
    }
}
