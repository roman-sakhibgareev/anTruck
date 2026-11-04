using UnityEngine;

// What the generated countryside (PrototypeSceneBuilder) puts on the map, as seen by gameplay code.
public static class MapLayers
{
    // Houses, trunks and other solid scenery live on this physics layer.
    public const int Scenery = 30;
    // Index of the road layer among the terrain layers.
    public const int RoadLayer = 2;

    // No road under 'pos' and no building / tree within 'radius' of it (anthill spots).
    public static bool IsFreeGround(Terrain terrain, Vector3 pos, float radius)
    {
        if (SecretSites.Blocks(pos, radius)) return false;   // ants keep off the closed secret sites
        var data = terrain.terrainData;
        if (data.alphamapLayers > RoadLayer)
        {
            Vector3 local = pos - terrain.transform.position;
            int x = Mathf.Clamp(Mathf.RoundToInt(local.x / data.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(local.z / data.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
            if (data.GetAlphamaps(x, z, 1, 1)[0, 0, RoadLayer] > 0.15f) return false;
        }
        // (the dirt heaps ants pile up around their hills do not count)
        int n = Physics.OverlapSphereNonAlloc(pos + Vector3.up * (radius + 1f), radius, overlap, 1 << Scenery, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (overlap[i].GetComponentInParent<AntMound>() == null) return false;
        return n < overlap.Length;
    }

    static readonly Collider[] overlap = new Collider[64];
}
