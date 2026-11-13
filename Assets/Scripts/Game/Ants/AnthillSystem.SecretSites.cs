using UnityEngine;

// What the secret sites ask of the ants (Docs/Design/SECRET_SITES.md): broods hatching from popped eggs, and the hills that
// move in once half of a site's eggs are gone.
public partial class AnthillSystem
{
    // Egg kinds: 0 small, 1 big, 2 giga, 3 mega (SecretEgg.Kind). Every soldier of a brood is an elite (eliteBrood);
    // the broods roam free and go for the truck that popped the egg.
    public void SpawnEggBrood(Vector3 pos, int eggKind)
    {
        switch (eggKind)
        {
            case 0: Brood(pos, Random.Range(2, 4), 2, false, 0, 0); break;
            case 1: Brood(pos, Random.Range(4, 7), 0, false, 0, 1); break;
            case 2: Brood(pos, 1, 0, true, Random.value < 0.5f ? 0 : 1, 0); break;
            default:
                Brood(pos, 1, 0, true, 2, 0);                              // a horror ...
                Brood(pos + Vector3.right * 6f, 4, 0, false, 0, 1);        // ... and its escort
                break;
        }
    }

    // A wild larva in an empty POI (TownSystem.Larvae): ordinary ants that follow the current evolution stage (Evolution.Tier,
    // 0..4): the brood grows with the stage (1-3 ants at stage 0, up to 5-7 at stage 4), workers give way to soldiers, shield
    // ants join from stage 2 and a lone giant from stage 4. Brood() already stamps the stage on the raid (HP / damage / tint).
    // What a wild larva will hatch. Rolled when the larva is made (and again when the evolution stage moves on) so its size can show it.
    public struct WildBroodPlan
    {
        public int tier, soldiers, workers, shields;
        public bool giant;
        public bool Valid => soldiers + workers > 0 || giant;
        // Relative body mass of the brood: a worker is 1, a soldier 1.3, a shield ant 2.2, a lone giant 10.
        public float Weight => workers + (soldiers - shields) * 1.3f + shields * 2.2f + (giant ? 10f : 0f);
    }

    public static WildBroodPlan RollWildBrood()
    {
        int tier = Evolution.Tier;
        int n = Random.Range(1, 4) + tier;
        float soldierChance = Mathf.Min(0.6f + 0.1f * tier, 0.95f);
        int soldiers = 0;
        for (int i = 0; i < n; i++) if (Random.value < soldierChance) soldiers++;
        int shields = tier >= 2 ? Mathf.Min(soldiers, Random.Range(0, tier)) : 0;
        return new WildBroodPlan { tier = tier, soldiers = soldiers, workers = n - soldiers, shields = shields, giant = tier >= 4 && Random.value < 0.25f };
    }

    public void SpawnWildBrood(Vector3 pos, WildBroodPlan plan)
    {
        if (!plan.Valid) plan = RollWildBrood();
        Brood(pos, plan.soldiers, plan.workers, false, 0, plan.shields, false);
        if (plan.giant) Brood(pos + Vector3.right * 4f, 1, 0, true, Random.value < 0.5f ? 0 : 1, 0, false);
    }

    void Brood(Vector3 pos, int soldiers, int workers, bool giants, int giantKind, int shields, bool elite = true)
    {
        var r = CreateRaid(pos, soldiers, workers, 0);
        r.tier = Evolution.Tier;
        r.eliteBrood = elite;
        r.giants = giants;
        r.giantKind = giantKind;
        r.shields = shields;
        r.stand = !elite;
        r.waypoint = NextWaypoint(pos, true);
        // Go for the nearest truck at once.
        TruckEntity best = null;
        float bd = float.MaxValue;
        foreach (var t in TruckEntity.All)
        {
            if (t == null || !t.IsAlive || t.PlayerId == 0) continue;
            float d = FlatDistance(t.transform.position, pos);
            if (d < bd) { bd = d; best = t; }
        }
        // Any truck inside the raid leash (not just 120 m): a brood facing away would otherwise never notice it.
        if (best != null && bd < settings.raidLeashRadius * settings.combatSightMul)
        {
            r.aggro = true;
            r.targetTruckId = best.Id;
            Engage(r, r.position);
        }
    }

    // The site is open: the first hills go up inside / around it.
    public void ClaimSecretSite(Vector3 center, float radius, int hills)
    {
        int made = 0;
        for (int i = 0; i < 80 && made < hills; i++)
        {
            float a = Range(0f, Mathf.PI * 2f), d = Range(radius * 0.35f, radius * 1.25f);
            var p = center + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
            p.y = ants.GroundHeight(p);
            if (!IsValidAnthillSpot(p, 0f)) continue;
            CreateAnthill(p, 1, 0, -1f, false, -1, "secret-site");
            made++;
        }
    }
}
