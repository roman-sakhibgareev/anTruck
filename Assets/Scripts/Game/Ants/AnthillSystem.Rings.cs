using System.Text;
using UnityEngine;

public enum BandRole { Raid, Expansion, Outer }

// Map zones (Docs/Design/ANT_RINGS.md, "Edge first"). The map is cut into square zones by the distance to the
// nearest map edge: band 0 = centre (black, around the base), the last band = the edge frame (red). The ants fill
// the OUTERMOST zone first, then, once it is mostly full, the next one inwards, the centre last. The player's
// base starts with a single hill nearby; every other starting hill is on the map edge. Every hill is a single
// standing hill (no towns). Roles: centre = Raid, middle = Expansion, edge = Outer. A band wakes (raids) when
// the ants' anger passes its threshold; anger grows with play time and the player's kills.
// Replaces the single tightening ring of AnthillSystem.Encircle.cs while settings.bandsEnabled.
public partial class AnthillSystem
{
    float angerTime;               // raw anger from play time, >1 allowed (see Anger curve; saved)
    float bandSpawnTimer;
    bool angerFromOldSave;
    int[] bandHills = new int[0], bandHives = new int[0], bandSites = new int[0];

    static readonly string[] ZoneNames = { "чёрная (центр)", "синяя (середина)", "красная (край)" };

    public bool BandsOn => settings != null && settings.bandsEnabled;

    public int BandCount => 1 + (settings.zoneEdges != null ? settings.zoneEdges.Length : 0);

    public float BandRadius(int b) => settings.bandFirst + b * settings.bandStep;   // cosmetic: a typical distance from the base
    public BandRole RoleOf(int b) => b <= 0 ? BandRole.Raid : b >= BandCount - 1 ? BandRole.Outer : BandRole.Expansion;
    public string BandName(int b) => ZoneNames[Mathf.Clamp(b + (3 - BandCount), 0, 2)];

    float EdgeDistance(Vector3 p) => Mathf.Min(Mathf.Min(p.x - mapMin.x, mapMax.x - p.x), Mathf.Min(p.z - mapMin.y, mapMax.y - p.z));

    // Band of a position: the further from the map edge, the lower the band (0 = centre).
    public int BandOf(Vector3 pos)
    {
        float e = EdgeDistance(pos);
        int z = 0;
        for (int i = 0; i < settings.zoneEdges.Length; i++) if (e >= settings.zoneEdges[i]) z++;
        return BandCount - 1 - z;
    }

    public float AngerKills => Mathf.Clamp01(Evolution.Kills * Difficulty.AngerMul / Mathf.Max(1f, settings.angerKillsFull));
    // Hive anger: its own scale, from the giants the player has killed (not the ordinary kill anger). Speeds up giant laying.
    public float GiantAnger => GameManager.Instance == null ? 0f : Mathf.Clamp01(GameManager.Instance.Stats.giantsKilled * Difficulty.AngerMul / Mathf.Max(1f, settings.giantAngerFull));
    public float AngerKillsRaw => Evolution.Kills * Difficulty.AngerMul / Mathf.Max(1f, settings.angerKillsFull);   // not capped
    // Anger 0..AngerMax: raw (time + kills) grows 1:1 up to 100%, then each further 100% step needs one more raw unit than the last (2x slower, 3x, 4x ... up to 1000%).
    public const float AngerMax = 10f;
    // What anger above 100% does besides waking bands: per extra 100% the raid budget grows 40%, kills count 30% more
    // towards evolution, and hill queens lay 15% faster (so 1000% = x4.6 raids, x3.7 evolution, x2.4 laying).
    public const float AngerRaidBonus = 0.4f, AngerEvolveBonus = 0.3f, AngerLayBonus = 0.15f;
    public float AngerExtra => Mathf.Max(0f, Anger - 1f);
    public float Anger => AngerCurve(angerTime + AngerKillsRaw);
    static float AngerCurve(float raw)
    {
        if (raw <= 1f) return Mathf.Max(0f, raw);
        float n = Mathf.Floor((Mathf.Sqrt(8f * raw + 1f) - 1f) * 0.5f);   // whole 100% steps reached: cumulative raw is n(n+1)/2
        return Mathf.Min(AngerMax, n + (raw - n * (n + 1f) * 0.5f) / (n + 1f));
    }
    static float AngerCurveInverse(float a)
    {
        if (a <= 1f) return a;
        float n = Mathf.Floor(a);
        return n * (n + 1f) * 0.5f + (a - n) * (n + 1f);
    }
    public float AngerTime => angerTime;

    public float BandWake(int b) => b <= 0 ? 0f : Mathf.Min(0.95f, settings.bandWakeFirst + (b - 1) * settings.bandWakeStep);
    public bool BandAwake(int b) => b <= 0 || Anger > BandWake(b);
    float BandRamp(int b) => b <= 0 ? 1f : Mathf.Clamp01((Anger - BandWake(b)) / Mathf.Max(0.01f, settings.bandWakeRamp));

    void ResetBands()
    {
        angerTime = 0f;
        bandSpawnTimer = 0f;
        angerFromOldSave = false;
    }

    void UpdateBands(float t)
    {
        if (!BandsOn) return;
        if (angerFromOldSave)
        {
            angerTime = Mathf.Min(1f, GameTime * Difficulty.AngerMul / Mathf.Max(1f, settings.angerTimeFull));
            angerFromOldSave = false;
        }
        angerTime = Mathf.Min(AngerCurveInverse(AngerMax), angerTime + t * Difficulty.AngerMul * DirectorSpreadMul / Mathf.Max(1f, settings.angerTimeFull));
        int n = BandCount;
        if (bandHills.Length != n)
        {
            bandHills = new int[n];
            bandHives = new int[n];
            bandSites = new int[n];
        }
        for (int i = 0; i < n; i++) bandHills[i] = bandHives[i] = bandSites[i] = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins) continue;
            int b = BandOf(h.position);
            if (h.abomination) bandHives[b]++;
            else bandHills[b]++;
        }
        for (int i = 0; i < expeditions.Count; i++)
            if (!expeditions[i].abomination) bandSites[BandOf(expeditions[i].target)]++;
        UpdateBandSpawns(t);
    }

    // Hills of the band next inwards that stand within hiveCoverArc of the town's bearing.
    int CoverHills(AntColony c)
    {
        int b = BandOf(c.center);
        if (b <= 0) return 0;
        Vector3 v = c.center - BaseCenter;
        float bearing = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        int n = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination || BandOf(h.position) != b - 1) continue;
            Vector3 w = h.position - BaseCenter;
            float diff = Mathf.Abs(Mathf.DeltaAngle(bearing, Mathf.Atan2(w.x, w.z) * Mathf.Rad2Deg));
            if (diff <= settings.hiveCoverArc) n++;
        }
        return n;
    }

    // Hive rule: outer band + enough cover from the band inside it (or, with hiveOuterOnly off, the old shields rule).
    bool HiveProtected(AntColony c)
    {
        if (!BandsOn || !settings.hiveOuterOnly) return c.shields >= settings.abominationShields;
        int b = BandOf(c.center);
        var role = RoleOf(b);
        if (role == BandRole.Outer) return CoverHills(c) >= settings.hiveCoverHills;
        // Later in the game the expansion bands build hives too (tougher kinds, nearer the player); never the red band.
        // They need their own band awake and, instead of cover from further in, a fuller town.
        return role == BandRole.Expansion && settings.hiveInnerProgress > 0f && HiveProgress >= settings.hiveInnerProgress
            && BandAwake(b) && c.hills >= settings.abominationMinHills + 1;
    }

    // Band of a starting far town, by startBandWeights.
    int PickStartBand(System.Random r)
    {
        int n = BandCount;
        float sum = 0f;
        for (int b = 0; b < n; b++) sum += StartWeight(b);
        float roll = (float)r.NextDouble() * sum;
        for (int b = 0; b < n; b++)
        {
            roll -= StartWeight(b);
            if (roll <= 0f) return b;
        }
        return n - 1;
    }

    float StartWeight(int b) => settings.startBandWeights != null && b < settings.startBandWeights.Length ? Mathf.Max(0f, settings.startBandWeights[b]) : 1f;

    // A distance from the base for a hill of band b: the centre line +- the jitter, cut by the map edge.
    float BandDistance(int b, Vector3 dir, System.Random r)
    {
        float jit = settings.bandStep * settings.bandJitter;
        float d = BandRadius(b) + ((float)r.NextDouble() * 2f - 1f) * jit;
        return Mathf.Min(d, DistanceToMapEdge(dir) - 90f);
    }

    // Zones in fill order, STRICTLY outside-in: the outermost zone below its target comes first, and an inner zone is
    // offered only when every zone outside it is full (count) or saturated (no free spot found lately, zoneFullUntil).
    float[] zoneFullUntil = new float[0];

    bool ZoneSaturated(int b) => b < zoneFullUntil.Length && zoneFullUntil[b] > GameTime;

    void MarkZoneSaturated(int b)
    {
        if (zoneFullUntil.Length != BandCount) zoneFullUntil = new float[BandCount];
        zoneFullUntil[b] = GameTime + 90f;
    }

    int ZoneOrder(int[] order)
    {
        int n = 0;
        for (int b = BandCount - 1; b >= 0; b--)
        {
            if (bandHills[b] + bandSites[b] >= ZoneTarget(b)) continue;
            order[n++] = b;
            if (!ZoneSaturated(b)) break;
        }
        return n;
    }

    int ZoneTarget(int b) => settings.zoneHills != null && b < settings.zoneHills.Length ? settings.zoneHills[b] : 12;

    // Where a young queen standing at h settles next: the outermost zone that still needs hills and is within reach. false = nowhere.
    bool PlanBandExpedition(Anthill h, AntColony c, bool solo, out Vector3 spot, out int colonyId)
    {
        spot = default;
        colonyId = 0;
        var order = new int[BandCount];
        int n = ZoneOrder(order);
        for (int i = 0; i < n; i++)
        {
            if (!FindPoiSpot(h.position, order[i], settings.ringMaxTravel, out spot) && !FindZoneSpot(h.position, order[i], settings.ringMaxTravel, out spot)) continue;
            colonyId = CreateSoloColony(spot).id;
            return true;
        }
        return false;
    }

    // Open ground counts living hills and reserved expedition targets; POIs retain their separate infestation spacing.
    // A free spot in zone b that fills the biggest gap: the candidate farthest from every hill that still keeps zoneSpacing.
    // maxTravel limits the distance from 'from' (float.MaxValue = anywhere).
    bool FindZoneSpot(Vector3 from, int b, float maxTravel, out Vector3 spot)
    {
        spot = default;
        float radius = settings.MaxDiameter * 0.5f;
        float margin = 90f + radius;
        float best = float.MaxValue;
        for (int k = 0; k < 140; k++)
        {
            Vector3 p = new Vector3(Range(mapMin.x + margin, mapMax.x - margin), 0f, Range(mapMin.y + margin, mapMax.y - margin));
            if (BandOf(p) != b) continue;
            if (FlatDistance(p, BaseCenter) < (b == 0 ? settings.ringMin : settings.expeditionMinBaseDistance)) continue;
            if (maxTravel < float.MaxValue && FlatDistance(p, from) > maxTravel) continue;
            float nearest = float.MaxValue;
            for (int c = 0; c < anthills.Count; c++)
                if (!anthills[c].IsRuins) nearest = Mathf.Min(nearest, FlatDistance(p, anthills[c].position));
            for (int c = 0; c < expeditions.Count; c++)
                nearest = Mathf.Min(nearest, FlatDistance(p, expeditions[c].target));
            if (nearest < settings.zoneSpacing) continue;
            float score = -(nearest + Range(0f, 120f));   // the biggest gap first: holes in the zone are filled before anything else
            if (score >= best) continue;
            if (!IsFreeSite(p, radius, 0)) continue;
            if (AntManager.DistanceToPlayers(p) < settings.hunterMinPlayerDistance) continue;
            best = score;
            spot = p;
        }
        return best < float.MaxValue;
    }

    // Band gate for raids: only an awake band's hills send them (the ramp thins them out just after waking).
    // (hives are gated by the hive timeline instead: they exist only once the game is old enough)
    bool BandRaidAllowed(Anthill h) => h.abomination || BandAwake(BandOf(h.position));
    bool BandRaidRoll(Anthill h) => h.abomination || Range(0f, 1f) < BandRamp(BandOf(h.position));

    // ---------- Start of a game and the timeline ----------

    public int BandTarget(int b) => ZoneTarget(b);

    // A game starts with ONE hill near the base (to show the player how things work); every other start hill sits on the map edge.
    void GenerateBandStart(System.Random r)
    {
        float turn = (float)r.NextDouble() * 360f;
        int red = Mathf.Clamp(settings.startRedHills, 1, 3);
        for (int i = 0; i < red; i++) PlaceNearStart(turn + (i + (float)r.NextDouble() * 0.6f) / red * 360f, r);
        // Edge hills: evenly around the frame (corners and side middles), jittered along it.
        float lo = settings.startEdgeInset;
        Vector3 min = new Vector3(mapMin.x + lo, 0f, mapMin.y + lo), max = new Vector3(mapMax.x - lo, 0f, mapMax.y - lo);
        float w = max.x - min.x, hgt = max.z - min.z, perimeter = 2f * (w + hgt), step = perimeter / Mathf.Max(1, settings.startEdgeHills);
        float offset = (float)r.NextDouble() * step;
        for (int i = 0; i < settings.startEdgeHills; i++)
        {
            for (int k = 0; k < 20; k++)
            {
                float t = (offset + i * step + ((float)r.NextDouble() - 0.5f) * step * 0.5f + perimeter) % perimeter;
                Vector3 pos;
                if (t < w) pos = new Vector3(min.x + t, 0f, min.z);
                else if (t < w + hgt) pos = new Vector3(max.x, 0f, min.z + (t - w));
                else if (t < 2f * w + hgt) pos = new Vector3(max.x - (t - w - hgt), 0f, max.z);
                else pos = new Vector3(min.x, 0f, max.z - (t - 2f * w - hgt));
                // nudge inwards at random so the line is not a ruler
                Vector3 inward = new Vector3(BaseCenter.x - pos.x, 0f, BaseCenter.z - pos.z).normalized;
                pos += inward * ((float)r.NextDouble() * 250f);
                if (TryStartHill(pos, r, r.Next(settings.startEdgeLevels.x, settings.startEdgeLevels.y + 1))) break;
            }
        }
    }

    bool PlaceNearStart(float bearing, System.Random r)
    {
        for (int k = 0; k < 80; k++)
        {
            float bear = k < 30 ? bearing + ((float)r.NextDouble() - 0.5f) * 30f : (float)r.NextDouble() * 360f;
            Vector3 dir = Quaternion.Euler(0f, bear, 0f) * Vector3.forward;
            float d = Mathf.Lerp(settings.startRedDistance.x, settings.startRedDistance.y, (float)r.NextDouble());
            if (TryStartHill(BaseCenter + dir * Mathf.Min(d, DistanceToMapEdge(dir) - 60f), r)) return true;
        }
        Debug.LogWarning("Starting hill near the base found no room.");
        return false;
    }

    bool TryStartHill(Vector3 pos, System.Random r, int level = 1)
    {
        pos.y = 0f;
        if (!IsFreeSite(pos, settings.MaxDiameter * 0.5f, 0)) return false;
        for (int c = 0; c < colonies.Count; c++) if (FlatDistance(pos, colonies[c].center) < settings.colonySpacing) return false;
        var h = CreateAnthill(pos, level);
        h.colonyId = CreateSoloColony(pos).id;
        SeedMature(h, level, r);
        return true;
    }

    // A starting / timeline hill of a given level: populated to most of that level's caps (old hills are big and full).
    void SeedMature(Anthill h, int level, System.Random r)
    {
        SeedStartingHill(h, r);
        if (level <= 1) return;
        var lv = settings.GetLevel(level);
        h.counts[(int)AntRoleType.Worker] = Mathf.Max(h.counts[(int)AntRoleType.Worker], Mathf.RoundToInt(lv.workerCap * (0.6f + 0.3f * (float)r.NextDouble())));
        h.counts[(int)AntRoleType.Soldier] = Mathf.Max(h.counts[(int)AntRoleType.Soldier], Mathf.RoundToInt(lv.soldierCap * (0.6f + 0.3f * (float)r.NextDouble())));
        h.guardSoldiers = Mathf.Min(h.Soldiers, lv.guardLimit);
    }

    int ZoneLevel(int band, System.Random r)
    {
        var z = settings.zoneLevels != null && band < settings.zoneLevels.Length ? settings.zoneLevels[band] : new Vector2Int(1, 2);
        return Mathf.Clamp(r.Next(z.x, z.y + 1), 1, settings.MaxLevel);
    }

    // ---------- Points of interest: ants settle inside and on top of the buildings ----------

    // A building of a not yet crowded POI in band b (within maxTravel of 'from') to build a hill in. The hill goes to the
    // building's footprint; the building is wrecked when the hill appears (CreateAnthill).
    bool FindPoiSpot(Vector3 from, int b, float maxTravel, out Vector3 spot)
    {
        spot = default;
        var ts = TownSystem.Instance;
        if (ts == null || settings.poiPriority <= 0f || Range(0f, 1f) > settings.poiPriority) return false;
        int seen = 0;
        foreach (var st in ts.SiteList)
        {
            if (BandOf(st.center) != b) continue;
            if (TownSystem.BlocksSettle(st.center)) continue;
            if (FlatDistance(st.center, BaseCenter) < settings.ringMin) continue;
            if (maxTravel < float.MaxValue && FlatDistance(st.center, from) > maxTravel) continue;
            int pending = 0;
            for (int i = 0; i < expeditions.Count; i++) if (FlatDistance(expeditions[i].target, st.center) <= st.radius) pending++;
            if (st.hills + pending >= 1 + Mathf.FloorToInt(st.radius / Mathf.Max(20f, settings.poiHillArea))) continue;
            foreach (var pb in st.buildings)
            {
                if (pb == null || pb.Ruined) continue;
                Vector3 p = pb.transform.position;
                p.y = 0f;
                if (!PoiSpotFree(p)) continue;
                if (AntManager.DistanceToPlayers(p) < settings.hunterMinPlayerDistance) continue;
                if (Range(0f, ++seen) < 1f) spot = p;     // uniform pick over every candidate building
            }
        }
        return seen > 0;
    }

    // Hills keep their distance from each other, but scenery (the building itself) does not matter here.
    bool PoiSpotFree(Vector3 p)
    {
        float gap = settings.poiHillSpacing;
        for (int i = 0; i < anthills.Count; i++) if (FlatDistance(p, anthills[i].position) < gap + anthills[i].radius) return false;
        for (int i = 0; i < expeditions.Count; i++) if (FlatDistance(p, expeditions[i].target) < gap) return false;
        return true;
    }

    // Timeline: one new hill per tick in the outermost zone that still needs hills, growing from the existing front, out of the player's sight.
    // Hills are only ever built by ants: the nearest hill with spare ants sends a young queen with an escort to the spot
    // (a normal expedition, logged as exp_start why=timeline / hill_built). No parent in reach = no new hill this tick.
    void UpdateBandSpawns(float t)
    {
        bandSpawnTimer += t;
        if (bandSpawnTimer < settings.bandSpawnInterval) return;
        bandSpawnTimer = 0f;
        if (anthills.Count + expeditions.Count >= settings.maxAnthills) return;
        var order = new int[BandCount];
        int n = ZoneOrder(order);
        var rng2 = new System.Random(Random.Range(0, int.MaxValue));
        for (int i = 0; i < n; i++)
        {
            if (!FindPoiSpot(BaseCenter, order[i], float.MaxValue, out Vector3 spot) && !FindZoneSpot(BaseCenter, order[i], float.MaxValue, out spot)) { MarkZoneSaturated(order[i]); continue; }
            var parent = FindFoundingParent(spot, settings.ringMaxTravel);
            if (parent == null) continue;
            var e = CreateExpedition(parent.position + RandomOffset(parent.radius + 6f), spot, parent.id, settings.EscortSoldiers, settings.EscortWorkers,
                settings.GetLevel(1).health, 0, CreateSoloColony(spot).id, false, "timeline");
            parent.counts[(int)AntRoleType.Soldier] -= settings.EscortSoldiers;
            parent.counts[(int)AntRoleType.Worker] -= settings.EscortWorkers;
            MoveExcess(parent, e);
            return;
        }
    }

    // Nearest living ordinary hill with a queen that can spare an escort and is within maxDistance of the spot.
    Anthill FindFoundingParent(Vector3 spot, float maxDistance)
    {
        Anthill best = null;
        float bestDist = maxDistance;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.removed || h.abomination || !h.hasQueen || h.level < settings.expeditionMinLevel) continue;
            if (SpareSoldiers(h) < settings.EscortSoldiers || h.Workers < settings.EscortWorkers) continue;
            float d = FlatDistance(spot, h.position);
            if (d >= bestDist) continue;
            bestDist = d;
            best = h;
        }
        return best;
    }

    // ---------- Debug ----------

    public void DebugAddAnger(float amount) => DebugSetAnger(Anger + amount);
    public void DebugSetAnger(float value) => angerTime = Mathf.Max(0f, AngerCurveInverse(Mathf.Clamp(value, 0f, AngerMax)) - AngerKillsRaw);

    public string BandReport()
    {
        if (!BandsOn) return "bands off (legacy ring): " + EncircleReport();
        var sb = new StringBuilder();
        sb.Append($"anger {Anger:0.00} (time {angerTime:0.00} + kills {AngerKills:0.00}), {BandCount} zones, edge borders {string.Join("/", settings.zoneEdges)} m");
        int n = BandCount;
        for (int b = 0; b < n; b++)
        {
            int live = 0, blocked = 0;
            foreach (var h in anthills)
            {
                if (h.IsRuins || BandOf(h.position) != b) continue;
                live++;
                if (!BandRaidAllowed(h)) blocked++;
            }
            sb.Append($"\n  band {b} {BandName(b)} [{RoleOf(b)}]: hills {live}/{BandTarget(b)} (hives {(b < bandHives.Length ? bandHives[b] : 0)}), queens on the way {(b < bandSites.Length ? bandSites[b] : 0)}, " +
                      $"wake {BandWake(b):0.00} {(BandAwake(b) ? $"AWAKE ramp {BandRamp(b):0.00}" : "asleep")}, raid-blocked {blocked}");
        }
        return sb.ToString();
    }
}
