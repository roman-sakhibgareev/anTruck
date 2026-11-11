using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// A town of anthills (up to townMaxHills hills around one centre).
public class AntColony
{
    public int id;
    public Vector3 center;
    public bool solo;                  // a single standing hill: never grows into a town
    // Refreshed every sim tick (UpdateColonies):
    public int hills;                  // living anthills (the hive not counted)
    public int sites;                  // young queens on their way here / building here
    public Anthill hive;               // its living abomination hive, or null
    public bool hiveBuilding;          // …or one under construction
    public int shields;                // towns between it and the player's base
    public float baseDistance;
    public bool hadHive;               // had a living hive last tick (to notice its loss)
    public float hiveLostAt = -1e9f;   // game time its hive was destroyed (rebuild cooldown; not saved)
    public bool Alive => hills > 0 || sites > 0 || hive != null || hiveBuilding;
}

// Towns and the front line. A game starts with initialColonies towns in random directions around
// the base (nearColonies of them close to the centre, the others anywhere out to the edge of the map). A young queen settles in her own town until it has townMaxHills hills; after that
// she founds a new town one frontStep closer to the base (or, with no room there, to the side).
// So the ants advance on the base in lines, and every town in front covers the ones behind it:
// a town is shielded by every town that is at least shieldMinGap closer to the base and within
// shieldWidth of the line from the base to it. A town covered by abominationShields towns, with
// abominationMinHills hills, spends its next young queen on an abomination hive behind itself:
// a huge hill whose soldiers are giants (Role_Giant) that leave in small raids.
public partial class AnthillSystem
{
    readonly List<AntColony> colonies = new List<AntColony>();

    public IReadOnlyList<AntColony> Colonies => colonies;
    public int HivesBuilt { get; private set; }
    // (the new hive)
    public event Action<Anthill> AbominationBuilt;

    public AntColony FindColony(int id)
    {
        if (id == 0) return null;
        for (int i = 0; i < colonies.Count; i++) if (colonies[i].id == id) return colonies[i];
        return null;
    }

    AntColony CreateColony(Vector3 center, int id = 0)
    {
        var c = new AntColony { id = id != 0 ? id : EntityIds.Next(), center = center };
        EntityIds.Reserve(c.id);
        colonies.Add(c);
        return c;
    }

    // The population values of an anthill: its level's, or the hive's.
    public AnthillSettings.AnthillLevel LevelOf(Anthill h) => LevelOf(h, h.level);
    AnthillSettings.AnthillLevel LevelOf(Anthill h, int level) => h.abomination ? settings.Hive(h.giantKind) : settings.GetLevel(level);

    // ---------- Start of a game ----------

    // Random bearings, stratified: the compass is cut into one sector per town (a random turn per
    // game, the order of the sectors shuffled), so the towns end up all around the base instead of
    // piling up in the far corners. nearColonies of them get a distance from colonyNearDistance
    // (close to the centre), the rest anywhere between colonyStartDistance and the edge of the map.
    // A sector that has no room (water, roads, other towns) is retried at a fresh bearing.
    void GenerateColonies(int seed)
    {
        var rng = new System.Random(seed);
        if (BandsOn)
        {
            GenerateBandStart(rng);
            return;
        }
        int total = settings.initialColonies;
        int near = Mathf.Clamp(settings.nearColonies, 0, total);
        var sectors = new List<float>();
        float turn = (float)rng.NextDouble() * 360f;
        for (int i = 0; i < total; i++) sectors.Add(turn + (i + (float)rng.NextDouble() * 0.8f) / total * 360f);
        for (int i = sectors.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (sectors[i], sectors[j]) = (sectors[j], sectors[i]);
        }
        for (int i = 0; i < total; i++)
        {
            bool isNear = i < near;
            int startBand = !isNear && BandsOn ? PickStartBand(rng) : -1;
            Vector3 best = default, firstHill = default;
            bool found = false;
            // Some far towns are founded in the map's abandoned villages.
            if (!isNear && i < near + settings.villageStartTowns && TryVillageStartTown(sectors[i], 360f / total, rng, out best, out firstHill))
                found = true;
            for (int k = 0; k < 90 && !found; k++)
            {
                // The first tries keep the sector, later ones may pick any bearing.
                float bearing = k < 30 ? sectors[i] + ((float)rng.NextDouble() - 0.5f) * 360f / total : (float)rng.NextDouble() * 360f;
                Vector3 dir = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward;
                float minD = isNear ? settings.colonyNearDistance.x : settings.colonyStartDistance;
                float maxD = isNear ? settings.colonyNearDistance.y : DistanceToMapEdge(dir) - 60f;
                if (maxD <= minD) continue;
                // Far towns: even per distance (the scattered single hills and the ring fill the rest).
                float t = (float)rng.NextDouble();
                var pos = BaseCenter + dir * Mathf.Lerp(minD, maxD, t);
                // Band model: a random radial offset from the band's centre line, never on the circle.
                if (startBand >= 0) pos = BaseCenter + dir * Mathf.Max(settings.colonyNearDistance.y, BandDistance(startBand, dir, rng));
                pos.y = 0f;
                if (!IsFreeSite(pos, settings.MaxDiameter * 0.5f, 0)) continue;
                float room = float.MaxValue;
                for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(pos, colonies[c].center));
                if (room < settings.colonySpacing) continue;
                best = pos;
                firstHill = pos;
                found = true;
            }
            if (!found)
            {
                Debug.LogWarning($"Starting ant town {i + 1} of {total} ({(isNear ? "near" : "far")}) found no room.");
                continue;
            }
            var colony = CreateColony(best);
            var range = isNear ? settings.nearColonyHills : settings.initialHillsPerColony;
            int hills = rng.Next(range.x, range.y + 1);
            for (int n = 0; n < hills; n++)
            {
                Vector3 spot = firstHill;
                if (n > 0 && !FindTownSpot(colony, out spot)) break;
                var h = CreateAnthill(spot, 1);
                h.colonyId = colony.id;
                SeedStartingHill(h, rng);
            }
        }
        GenerateScatteredHills(rng);
    }

    // Single standing hills all over the map, from scatterMinDistance (near the middle) out to the edge.
    // Evenly spread bearings (golden angle), each a one-hill 'solo' colony that never grows into a town.
    void GenerateScatteredHills(System.Random rng)
    {
        float turn = (float)rng.NextDouble() * 360f;
        for (int i = 0; i < settings.scatteredHills; i++)
        {
            for (int k = 0; k < 40; k++)
            {
                float bearing = turn + i * 137.508f + (k == 0 ? 0f : (float)rng.NextDouble() * 360f) + ((float)rng.NextDouble() - 0.5f) * 20f;
                Vector3 dir = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward;
                float minD = settings.scatterMinDistance, maxD = DistanceToMapEdge(dir) - 60f;
                if (maxD <= minD) continue;
                var pos = BaseCenter + dir * Mathf.Lerp(minD, maxD, (float)rng.NextDouble());
                pos.y = 0f;
                if (!IsFreeSite(pos, settings.MaxDiameter * 0.5f, 0)) continue;
                float room = float.MaxValue;
                for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(pos, colonies[c].center));
                if (room < settings.colonySpacing * 0.6f) continue;
                var colony = CreateColony(pos);
                colony.solo = true;
                var h = CreateAnthill(pos, 1);
                h.colonyId = colony.id;
                SeedStartingHill(h, rng);
                break;
            }
        }
    }

    // How far from the base a ray in dir (flat) leaves the playable map.
    float DistanceToMapEdge(Vector3 dir)
    {
        float tx = Mathf.Abs(dir.x) < 1e-4f ? float.MaxValue : ((dir.x > 0f ? mapMax.x : mapMin.x) - BaseCenter.x) / dir.x;
        float tz = Mathf.Abs(dir.z) < 1e-4f ? float.MaxValue : ((dir.z > 0f ? mapMax.y : mapMin.y) - BaseCenter.z) / dir.z;
        return Mathf.Min(tx, tz);
    }

    void SeedStartingHill(Anthill h, System.Random rng)
    {
        var level = settings.GetLevel(1);
        h.counts[(int)AntRoleType.Worker] = settings.ScaleWorkers(rng.Next(settings.startWorkers.x, settings.startWorkers.y + 1));
        h.counts[(int)AntRoleType.Soldier] = settings.StartSoldiers(rng);
        h.guardSoldiers = Mathf.Min(h.Soldiers, level.guardLimit);
        // Hills start at different stages so they don't all level up / give birth together.
        h.levelProgress = level.levelUpSupplies * (float)rng.NextDouble() * 0.4f;
        h.queenProgress = level.queenSupplies * (float)rng.NextDouble() * 0.4f;
        h.forageTimer = (float)rng.NextDouble() * settings.forageRest * 4f;
    }

    // ---------- Bookkeeping ----------

    void UpdateColonies()
    {
        for (int i = 0; i < colonies.Count; i++)
        {
            var c = colonies[i];
            c.hills = c.sites = 0;
            c.hive = null;
            c.hiveBuilding = false;
        }
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            var c = FindColony(h.colonyId) ?? AdoptHill(h);
            if (h.IsRuins) continue;
            // Mega hives are evolved hills: they still hold a place in their town.
            if (h.abomination) c.hive = h;
            c.hills++;
        }
        for (int i = 0; i < expeditions.Count; i++)
        {
            var c = FindColony(expeditions[i].colonyId);
            if (c == null) continue;
            if (expeditions[i].abomination) c.hiveBuilding = true;
            else c.sites++;
        }
        for (int i = 0; i < colonies.Count; i++)
        {
            var c = colonies[i];
            if (c.hive != null) c.hadHive = true;
            else if (c.hadHive && !c.hiveBuilding)
            {
                c.hadHive = false;
                c.hiveLostAt = GameTime;
            }
        }
        for (int i = colonies.Count - 1; i >= 0; i--)
            if (!colonies[i].Alive && !HasRuins(colonies[i])) colonies.RemoveAt(i);
        for (int i = 0; i < colonies.Count; i++)
        {
            colonies[i].baseDistance = FlatDistance(colonies[i].center, BaseCenter);
            colonies[i].shields = CountShields(colonies[i]);
        }
    }

    bool HasRuins(AntColony c)
    {
        for (int i = 0; i < anthills.Count; i++) if (anthills[i].colonyId == c.id) return true;
        return false;
    }

    // A hill without a town (old save, debug spawn): joins the town it stands in, or starts one.
    AntColony AdoptHill(Anthill h)
    {
        AntColony best = null;
        float bestDist = settings.townRadius * 1.3f;
        for (int i = 0; i < colonies.Count; i++)
        {
            float d = FlatDistance(h.position, colonies[i].center);
            if (d < bestDist)
            {
                bestDist = d;
                best = colonies[i];
            }
        }
        best ??= CreateColony(h.position);
        h.colonyId = best.id;
        return best;
    }

    // Towns with living hills between 'c' and the base (see the top).
    int CountShields(AntColony c)
    {
        Vector3 v = c.center - BaseCenter;
        v.y = 0f;
        float d = v.magnitude;
        if (d < 1f) return 0;
        Vector3 dir = v / d;
        int n = 0;
        for (int i = 0; i < colonies.Count; i++)
        {
            var s = colonies[i];
            if (s == c || s.hills == 0) continue;
            Vector3 w = s.center - BaseCenter;
            w.y = 0f;
            float along = Vector3.Dot(w, dir);
            if (along <= 0f || along > d - settings.shieldMinGap) continue;
            if ((w - dir * along).magnitude > settings.shieldWidth) continue;
            n++;
        }
        return n;
    }

    int HiveCount()
    {
        int n = 0;
        for (int i = 0; i < colonies.Count; i++) if (colonies[i].hive != null || colonies[i].hiveBuilding) n++;
        return n;
    }

    bool CanBuildHive(AntColony c) =>
        settings.legacyEdgeHives && c != null && c.hive == null && !c.hiveBuilding
        && c.hills >= settings.abominationMinHills && HiveCount() < HiveCap()
        && GameTime - c.hiveLostAt >= settings.hiveRebuildCooldown
        && GameTime - lastHiveStart >= settings.hiveBuildInterval
        && HiveProtected(c);

    // ---------- Hive progression (Docs/Design/GIANT_HIVE_PROGRESSION.md) ----------

    float lastHiveStart = -1e9f;

    // 0..1 from play time (hiveRampSeconds) plus up to +0.5 from the player's kills. Derived, never saved.
    public float HiveProgress => Mathf.Clamp01(GameTime / settings.HiveRamp + (BandsOn ? AngerKills * 0.5f : 0f));

    // Hives allowed at once: none before hiveFirstSeconds, then hiveCapStart growing to maxAbominations.
    public int HiveCap()
    {
        if (GameTime < settings.hiveFirstSeconds) return 0;
        int max = Mathf.Max(0, settings.maxAbominations);
        int start = Mathf.Clamp(settings.hiveCapStart, 0, max);
        // (the ramp counts from the first hive: cap = start at hiveFirstSeconds, max at hiveRampSeconds)
        float span = Mathf.Max(60f, settings.HiveRamp - settings.hiveFirstSeconds);
        float p = Mathf.Clamp01((GameTime - settings.hiveFirstSeconds) / span + (BandsOn ? AngerKills * 0.5f : 0f));
        return Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(start, max, p)), 0, max);
    }

    // Giant kind a new hive should get: tougher with progress and nearer to the base (jittered).
    int WantedHiveKind(Vector3 townPos)
    {
        int variants = settings.HiveVariants;
        if (variants <= 1) return 0;
        float far = BandsOn ? BandRadius(BandCount - 1) : 3000f;
        float nearness = 1f - Mathf.Clamp01((FlatDistance(townPos, BaseCenter) - settings.bandFirst) / Mathf.Max(100f, far - settings.bandFirst));
        float p = HiveProgress;
        float hard = (p * 0.5f + nearness * 0.5f) * (variants - 1);
        int kind = Mathf.Clamp(Mathf.RoundToInt(hard + Range(-0.5f, 0.5f)), 0, variants - 1);
        if (kind >= 2 && p < settings.HiveHorrorAt) kind = 1;
        if (kind >= 1 && p < settings.HiveTitanAt) kind = 0;
        return kind;
    }

    public int HiveCountOfKind(int kind)
    {
        int n = 0;
        for (int i = 0; i < anthills.Count; i++) if (anthills[i].abomination && !anthills[i].IsRuins && anthills[i].giantKind == kind) n++;
        return n;
    }

    public int GiantRaidCount()
    {
        int n = 0;
        for (int i = 0; i < raids.Count; i++) if (raids[i].giants && raids[i].Population > 0) n++;
        return n;
    }

    // ---------- Where young queens go ----------

    // Hive behind a covered town > a free place in her own town > a new town at the front.
    bool PlanExpedition(Anthill h, out Vector3 spot, out int colonyId, out bool hive)
    {
        hive = false;
        colonyId = 0;
        spot = default;
        var c = FindColony(h.colonyId);
        if (c != null && CanBuildHive(c) && FindHiveSpot(c, out spot))
        {
            hive = true;
            colonyId = c.id;
            lastHiveStart = GameTime;
            return true;
        }
        bool solo = c != null && c.solo;
        if (BandsOn) return PlanBandExpedition(h, c, solo, out spot, out colonyId);
        // A single hill's queen founds another single hill on the ring; towns grow as before.
        if (solo && settings.ringEnabled && FindRingSpot(h.position, out spot))
        {
            colonyId = CreateSoloColony(spot).id;
            return true;
        }
        if (!solo && c != null && c.hills + c.sites < settings.townMaxHills && FindTownSpot(c, out spot))
        {
            colonyId = c.id;
            return true;
        }
        // Full: help fill the young town in front first, so the front moves in whole towns.
        var front = c != null && !solo ? TownInFront(c) : null;
        if (front != null && FindTownSpot(front, out spot))
        {
            colonyId = front.id;
            return true;
        }
        Vector3 from = c != null ? c.center : h.position;
        // A full town sends its queen to the ring too.
        if (settings.ringEnabled && FindRingSpot(h.position, out spot))
        {
            colonyId = CreateSoloColony(spot).id;
            return true;
        }
        if (!solo && Range(0f, 1f) < settings.villageSettleChance && FindVillageFrontSpot(from, out spot, out Vector3 villageCenter))
        {
            colonyId = CreateColony(villageCenter).id;
            return true;
        }
        if (FindFrontSpot(from, out spot))
        {
            // The town exists from now on, so others keep their distance from it.
            colonyId = CreateColony(spot).id;
            return true;
        }
        return false;
    }

    AntColony CreateSoloColony(Vector3 center)
    {
        var c = CreateColony(center);
        c.solo = true;
        return c;
    }

    // The nearest unfinished town between 'c' and the base (or beside it), within reach of a step.
    AntColony TownInFront(AntColony c)
    {
        Vector3 v = c.center - BaseCenter;
        v.y = 0f;
        float d = v.magnitude;
        if (d < 1f) return null;
        Vector3 dir = v / d;
        AntColony best = null;
        float bestDist = settings.frontStep * 1.6f;
        for (int i = 0; i < colonies.Count; i++)
        {
            var s = colonies[i];
            if (s == c || s.solo || s.hills + s.sites >= settings.townMaxHills) continue;
            Vector3 w = s.center - BaseCenter;
            w.y = 0f;
            float along = Vector3.Dot(w, dir);
            if (along > d + settings.shieldMinGap * 0.5f) continue;
            float dist = FlatDistance(s.center, c.center);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = s;
            }
        }
        return best;
    }

    // A free spot in the town, as close to its centre as there is room (a crowded town
    // spreads a little wider).
    bool FindTownSpot(AntColony c, out Vector3 spot)
    {
        spot = default;
        float bestScore = float.MinValue;
        for (int i = 0; i < 60; i++)
        {
            Vector3 p = c.center + RandomOffset(settings.townRadius * (i < 40 ? 1f : 1.5f));
            if (FlatDistance(p, BaseCenter) < settings.expeditionMinBaseDistance) continue;
            if (NearestColony(p) != c) continue;
            if (!IsFreeSite(p, settings.MaxDiameter * 0.5f, c.id)) continue;
            float score = -FlatDistance(p, c.center);
            if (score > bestScore)
            {
                bestScore = score;
                spot = p;
            }
        }
        return bestScore > float.MinValue;
    }

    // Behind the town (the side away from the base), as far back as there is room.
    bool FindHiveSpot(AntColony c, out Vector3 spot)
    {
        spot = default;
        Vector3 back = c.center - BaseCenter;
        back.y = 0f;
        back = back.sqrMagnitude > 1f ? back.normalized : Vector3.forward;
        float radius = settings.Abomination.Diameter * 0.5f;
        float bestScore = float.MinValue;
        // The kind is chosen by progress / distance (WantedHiveKind); the variant is a hash of the spot,
        // so only spots of that variant score high (any spot still works when none fits).
        int want = WantedHiveKind(c.center);
        for (int i = 0; i < 80; i++)
        {
            // Mostly straight back; the map edge may push it to the sides.
            float spread = i < 50 ? 45f : 110f;
            Vector3 dir = Quaternion.Euler(0f, Range(-spread, spread), 0f) * back;
            // (the hive is far bigger than a hill: past the town's edge by its own radius)
            Vector3 p = c.center + dir * Range(settings.townRadius * 0.5f + radius * 0.5f, settings.townRadius * 1.6f + radius);
            if (!IsFreeSite(p, radius, c.id)) continue;
            float score = FlatDistance(p, BaseCenter) + (settings.HiveVariantAt(p) == want ? 100000f : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                spot = p;
            }
        }
        return bestScore > float.MinValue;
    }

    // A new town one frontStep closer to the base, at most frontSideways off the line from the
    // base to the old town; with no room there (or too close to the base already) — beside it.
    bool FindFrontSpot(Vector3 from, out Vector3 spot)
    {
        spot = default;
        Vector3 toBase = BaseCenter - from;
        toBase.y = 0f;
        if (toBase.sqrMagnitude < 1f) toBase = Vector3.forward;
        Vector3 u = toBase.normalized, side = Vector3.Cross(Vector3.up, u);
        float bestScore = float.MinValue;
        for (int i = 0; i < 60; i++)
        {
            bool forward = i < 36;
            Vector3 p = forward
                ? from + u * settings.frontStep * Range(0.8f, 1.2f) + side * Range(-settings.frontSideways, settings.frontSideways)
                : from + u * Range(-50f, 100f) + side * Range(settings.colonySpacing, settings.colonySpacing * 1.5f) * (Range(0f, 1f) < 0.5f ? -1f : 1f);
            if (FlatDistance(p, BaseCenter) < settings.expeditionMinBaseDistance) continue;
            float room = float.MaxValue;
            for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(p, colonies[c].center));
            if (room < settings.colonySpacing) continue;
            if (!IsFreeSite(p, settings.MaxDiameter * 0.5f, 0)) continue;
            float score = (forward ? 10000f : 0f) + Mathf.Min(room, 2000f);
            if (score > bestScore)
            {
                bestScore = score;
                spot = p;
            }
        }
        return bestScore > float.MinValue;
    }

    AntColony NearestColony(Vector3 pos)
    {
        AntColony best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < colonies.Count; i++)
        {
            float d = FlatDistance(pos, colonies[i].center);
            if (d < bestDist)
            {
                bestDist = d;
                best = colonies[i];
            }
        }
        return best;
    }

    // Room for a hill of 'radius' at its biggest: hills of the same town keep townGap from each
    // other, of other towns anthillMinSpacing; flat, free ground on the map.
    bool IsFreeSite(Vector3 pos, float radius, int colonyId)
    {
        // The whole dome on the map.
        if (pos.x - radius < mapMin.x || pos.x + radius > mapMax.x || pos.z - radius < mapMin.y || pos.z + radius > mapMax.y) return false;
        // A freshly cleared POI or an outpost (TOWNS.md).
        if (TownSystem.BlocksSettle(pos)) return false;
        if (RadiationZones.Contains(pos, radius)) return false;   // fresh nuke ground
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            float gap = colonyId != 0 && h.colonyId == colonyId ? settings.townGap : settings.anthillMinSpacing;
            if (FlatDistance(pos, h.position) < radius + (h.abomination ? h.radius : MaxRadius(false)) + gap) return false;
        }
        for (int i = 0; i < expeditions.Count; i++)
        {
            var e = expeditions[i];
            float gap = colonyId != 0 && e.colonyId == colonyId ? settings.townGap : settings.anthillMinSpacing;
            if (FlatDistance(pos, e.target) < radius + MaxRadius(e.abomination) + gap) return false;
        }
        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        if (terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) > settings.maxAnthillSlope) return false;
        return MapLayers.IsFreeGround(terrain, pos, radius + 4f);
    }

    float MaxRadius(bool hive) => (hive ? settings.Abomination.Diameter : settings.MaxDiameter) * 0.5f;

    // ---------- The hive ----------

    // Built: the escort's soldiers go back to the town (only giants guard the hive), the
    // workers stay; the young queen becomes the brood mother.
    void CompleteHive(Expedition e)
    {
        // Per-type cap: a full Horror/Titan type falls back to the next lighter one.
        int kind = settings.HiveVariantAt(e.target);
        while (kind > 0 && HiveCountOfKind(kind) >= settings.HiveKindMax(kind)) kind--;
        var h = CreateAnthill(e.target, 1, 0, -1f, true, kind, e.reason ?? "hive", e.parentId);
        h.colonyId = e.colonyId;
        h.queenYaw = e.queenYaw;
        h.counts[(int)AntRoleType.Worker] = e.Workers;
        e.counts[(int)AntRoleType.Worker] = 0;
        for (int i = e.ants.Count - 1; i >= 0; i--)
            if (e.ants[i].Role == AntRoleType.Worker) ants.AssignGroup(e.ants[i], h, e.ants[i].position - h.position);
        if (e.Soldiers > 0)
        {
            var r = CreateRaid(e.position + RandomOffset(e.radius + 6f), e.Soldiers, 0, e.parentId);
            e.counts[(int)AntRoleType.Soldier] = 0;
            MoveExcess(e, r);
            r.destination = TownHill(e.colonyId, e.position);
        }
        if (e.queenAnt != null) ants.Despawn(e.queenAnt);
        e.hasQueen = false;
        RemoveGroup(e);
        HivesBuilt++;
        AbominationBuilt?.Invoke(h);
    }

    // Nearest living ordinary hill of the town.
    Anthill TownHill(int colonyId, Vector3 pos)
    {
        Anthill best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.colonyId != colonyId || h.IsRuins || h.abomination) continue;
            float d = FlatDistance(pos, h.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }
        return best;
    }

    // The soldier role of a group in the abstract fights (giants hit and take much more).
    AntRole SoldierRole(AntGroup g) => g.giants ? ants.GiantRole(g.giantKind) ?? ants.Role(AntRoleType.Soldier) : ants.Role(AntRoleType.Soldier);

    // ---------- Debug ----------

    // Debug: the town nearest to 'pos' gets a finished hive behind it right away (no conditions).
    public Anthill DebugBuildHive(Vector3 pos)
    {
        UpdateColonies();
        var c = NearestColony(pos);
        if (c == null) return null;
        if (c.hive != null) return c.hive;
        if (!FindHiveSpot(c, out Vector3 spot))
        {
            Vector3 back = c.center - BaseCenter;
            back.y = 0f;
            spot = c.center + back.normalized * settings.townRadius;
        }
        var e = CreateExpedition(spot, spot, 0, settings.EscortSoldiers, settings.EscortWorkers, settings.GetLevel(1).health, 0, c.id, true);
        StartBuilding(e);
        CompleteHive(e);
        UpdateColonies();
        return c.hive;
    }

    public string ColonyReport()
    {
        var sb = new StringBuilder();
        sb.Append($"towns={colonies.Count} hives={HiveCount()} built={HivesBuilt}");
        var sorted = new List<AntColony>(colonies);
        sorted.Sort((a, b) => b.baseDistance.CompareTo(a.baseDistance));
        foreach (var c in sorted)
        {
            float bearing = Mathf.Atan2(c.center.x - BaseCenter.x, c.center.z - BaseCenter.z) * Mathf.Rad2Deg;
            sb.Append($"\n  #{c.id} {c.baseDistance:0} m @{bearing:0}°: hills {c.hills}+{c.sites} shields {c.shields}" + (VillageAt(c.center) >= 0 ? " VILLAGE" : "") +
                      (c.hive != null ? $" HIVE hp {c.hive.health:0} giants {c.hive.TotalSoldiers}" : c.hiveBuilding ? " hive building" : ""));
        }
        return sb.ToString();
    }
}
