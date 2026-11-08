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

    // A wild larva in an empty POI (TownSystem.Larvae): one to three ordinary ants, soldiers and workers mixed.
    public void SpawnWildBrood(Vector3 pos)
    {
        int n = Random.Range(1, 4), soldiers = 0;
        for (int i = 0; i < n; i++) if (Random.value < 0.6f) soldiers++;
        Brood(pos, soldiers, n - soldiers, false, 0, 0, false);
    }

    void Brood(Vector3 pos, int soldiers, int workers, bool giants, int giantKind, int shields, bool elite = true)
    {
        var r = CreateRaid(pos, soldiers, workers, 0);
        r.tier = Evolution.Tier;
        r.eliteBrood = elite;
        r.giants = giants;
        r.giantKind = giantKind;
        r.shields = shields;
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
        if (best != null && bd < 120f)
        {
            r.aggro = true;
            r.targetTruckId = best.Id;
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
            CreateAnthill(p, 1);
            made++;
        }
    }
}
