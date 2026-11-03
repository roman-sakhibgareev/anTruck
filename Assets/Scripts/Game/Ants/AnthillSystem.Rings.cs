using System.Text;
using UnityEngine;

public enum BandRole { Raid, Expansion, Outer }

// Concentric ring bands around the base (Docs/Design/ANT_RINGS.md). One band every bandStep m from
// bandFirst outwards: the innermost is the RAID band (raids on the base, settlements near the
// player), the ones between are EXPANSION bands (cover the band outside them, later spread inwards)
// and the outermost is the OUTER band (the protected horror hives). A band wakes up (raids, steps
// inwards) when the ants' anger passes its threshold; anger grows with play time and the player's
// kills, so the middle of the map leaves the player alone at the start. Hills sit at a random
// radial offset from a band's centre line, never exactly on the circle.
// Replaces the single tightening ring of AnthillSystem.Encircle.cs while settings.bandsEnabled.
public partial class AnthillSystem
{
    float angerTime;               // 0..1 from play time (saved)
    float bandSpawnTimer;
    bool angerFromOldSave;
    int[] bandHills = new int[0], bandHives = new int[0], bandSites = new int[0], bandMaskCache = new int[0];

    static readonly string[] BandColours = { "красная", "оранжевая", "зелёная", "фиолетовая", "жёлтая", "розовая" };

    public bool BandsOn => settings != null && settings.bandsEnabled;

    public int BandCount
    {
        get
        {
            if (settings.bandCount > 0) return settings.bandCount;
            float half = Mathf.Min(mapMax.x - mapMin.x, mapMax.y - mapMin.y) * 0.5f;
            return Mathf.Max(2, Mathf.FloorToInt((half - settings.bandEdgeMargin - settings.bandFirst) / Mathf.Max(100f, settings.bandStep)) + 1);
        }
    }

    public float BandRadius(int b) => settings.bandFirst + b * settings.bandStep;
    public BandRole RoleOf(int b) => b <= 0 ? BandRole.Raid : b >= BandCount - 1 ? BandRole.Outer : BandRole.Expansion;
    public string BandName(int b) => b >= BandCount - 1 && b > 0 ? "синяя" : BandColours[Mathf.Clamp(b, 0, BandColours.Length - 1)];

    public int BandOf(Vector3 pos)
    {
        float d = FlatDistance(pos, BaseCenter);
        return Mathf.Clamp(Mathf.RoundToInt((d - settings.bandFirst) / Mathf.Max(100f, settings.bandStep)), 0, BandCount - 1);
    }

    public float AngerKills => Mathf.Clamp01(Evolution.Kills * Difficulty.AngerMul / Mathf.Max(1f, settings.angerKillsFull));
    public float Anger => Mathf.Clamp01(angerTime + AngerKills);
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
            angerTime = Mathf.Clamp01(GameTime * Difficulty.AngerMul / Mathf.Max(1f, settings.angerTimeFull));
            angerFromOldSave = false;
        }
        angerTime = Mathf.Min(1f, angerTime + t * Difficulty.AngerMul * DirectorSpreadMul / Mathf.Max(1f, settings.angerTimeFull));
        int n = BandCount;
        if (bandHills.Length != n)
        {
            bandHills = new int[n];
            bandHives = new int[n];
            bandSites = new int[n];
            bandMaskCache = new int[n];
        }
        for (int i = 0; i < n; i++) bandHills[i] = bandHives[i] = bandSites[i] = bandMaskCache[i] = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins) continue;
            int b = BandOf(h.position);
            if (h.abomination) bandHives[b]++;
            else
            {
                bandHills[b]++;
                bandMaskCache[b] |= 1 << SectorOf(h.position);
            }
        }
        for (int i = 0; i < expeditions.Count; i++)
            if (!expeditions[i].abomination) bandSites[BandOf(expeditions[i].target)]++;
        UpdateBandSpawns(t);
    }

    // Sectors of band b that hold a hill (built); 'pending' adds young queens on their way.
    int BandMask(int b, bool pending)
    {
        int mask = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination || BandOf(h.position) != b) continue;
            mask |= 1 << SectorOf(h.position);
        }
        if (pending)
            for (int i = 0; i < expeditions.Count; i++)
                if (!expeditions[i].abomination && BandOf(expeditions[i].target) == b) mask |= 1 << SectorOf(expeditions[i].target);
        return mask;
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

    // Where a young queen of 'c' (standing at h) settles next, band model: false = nowhere right now.
    bool PlanBandExpedition(Anthill h, AntColony c, bool solo, out Vector3 spot, out int colonyId)
    {
        spot = default;
        colonyId = 0;
        if (!solo && c != null && c.hills + c.sites < settings.townMaxHills && FindTownSpot(c, out spot))
        {
            colonyId = c.id;
            return true;
        }
        int b = BandOf(c != null ? c.center : h.position);
        var role = RoleOf(b);
        bool awake = BandAwake(b);
        // Full town: help the unfinished town in front (inwards) first, once its band is awake.
        if (!solo && awake && role != BandRole.Outer)
        {
            var front = TownInFront(c);
            if (front != null && FindTownSpot(front, out spot))
            {
                colonyId = front.id;
                return true;
            }
        }
        if (PlanBandSpot(h, b, role, awake, out spot))
        {
            colonyId = CreateSoloColony(spot).id;
            return true;
        }
        // Old fallbacks (village / one step closer): only for awake, non-outer towns.
        if (!solo && awake && role != BandRole.Outer)
        {
            Vector3 from = c != null ? c.center : h.position;
            if (Range(0f, 1f) < settings.villageSettleChance && FindVillageFrontSpot(from, out spot, out Vector3 villageCenter))
            {
                colonyId = CreateColony(villageCenter).id;
                return true;
            }
            if (FindFrontSpot(from, out spot))
            {
                colonyId = CreateColony(spot).id;
                return true;
            }
        }
        return false;
    }

    bool PlanBandSpot(Anthill h, int b, BandRole role, bool awake, out Vector3 spot)
    {
        spot = default;
        switch (role)
        {
            case BandRole.Outer:
                if (PlanCornerSpot(h, out spot)) return true;
                return FindBandSpot(h.position, b, -1, false, out spot);
            case BandRole.Raid:
                // Settlements near the player: anywhere between the siege distance and the band's outer edge.
                return FindBandSpot(h.position, 0, -1, true, out spot);
            default:
                // 1) cover the hills of the band outside (same sectors), 2) once awake and half full, step inwards, 3) fill the own band.
                int cover = BandMask(b + 1, false) & ~BandMask(b, true);
                if (cover != 0 && FindBandSpot(h.position, b, cover, false, out spot)) return true;
                if (awake && Bits(BandMask(b, false)) >= Mathf.CeilToInt(settings.ringSectors * settings.bandInwardCoverage)
                    && FindBandSpot(h.position, b - 1, -1, b - 1 == 0, out spot)) return true;
                return FindBandSpot(h.position, b, -1, false, out spot);
        }
    }

    // A free spot in an empty sector of band b (allowed = bit mask of sectors, -1 = any), nearest in bearing to 'from'.
    bool FindBandSpot(Vector3 from, int b, int allowed, bool nearBase, out Vector3 spot)
    {
        spot = default;
        int n = settings.ringSectors;
        int open = ~BandMask(b, true) & allowed;
        if (open == 0) return false;
        int fromSector = SectorOf(from);
        float radius = settings.MaxDiameter * 0.5f;
        float jit = settings.bandStep * settings.bandJitter;
        float best = float.MaxValue;
        for (int step = 0; step <= n / 2; step++)
        {
            for (int side = 0; side < (step == 0 || step * 2 == n ? 1 : 2); side++)
            {
                int sector = ((fromSector + (side == 0 ? step : -step)) % n + n) % n;
                if ((open & (1 << sector)) == 0) continue;
                for (int k = 0; k < 14; k++)
                {
                    Vector3 dir = SectorDir(sector, (float)rng.NextDouble());
                    float r = nearBase ? Range(settings.ringMin + 60f, BandRadius(b) + jit) : BandRadius(b) + Range(-jit, jit);
                    r = Mathf.Min(r, DistanceToMapEdge(dir) - 90f);
                    if (r < settings.expeditionMinBaseDistance) continue;
                    Vector3 p = BaseCenter + dir * r;
                    p.y = 0f;
                    if (FlatDistance(p, from) > settings.ringMaxTravel) continue;
                    float room = float.MaxValue;
                    for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(p, colonies[c].center));
                    if (room < settings.colonySpacing * 0.6f) continue;
                    if (!IsFreeSite(p, radius, 0)) continue;
                    float cost = FlatDistance(p, from);
                    if (cost < best)
                    {
                        best = cost;
                        spot = p;
                    }
                }
                if (best < float.MaxValue) return true;
            }
        }
        return false;
    }

    // Band gate for raids: only an awake band's hills send them (the ramp thins them out just after waking).
    // (hives are gated by the hive timeline instead: they exist only once the game is old enough)
    bool BandRaidAllowed(Anthill h) => h.abomination || BandAwake(BandOf(h.position));
    bool BandRaidRoll(Anthill h) => h.abomination || Range(0f, 1f) < BandRamp(BandOf(h.position));

    // ---------- Start of a game and the timeline ----------

    public int BandTarget(int b) => Mathf.RoundToInt((settings.bandHillsEnd != null && b < settings.bandHillsEnd.Length ? settings.bandHillsEnd[b] : 40) * Anger);

    // A sparse start: 1..3 hills in the red ring, a few small towns in each other band. The rest of the map fills in with the anger timeline.
    void GenerateBandStart(System.Random r)
    {
        float turn = (float)r.NextDouble() * 360f;
        int red = Mathf.Clamp(settings.startRedHills, 1, 3);
        for (int i = 0; i < red; i++)
            PlaceStart(0, turn + (i + (float)r.NextDouble() * 0.6f) / red * 360f, 1, r);
        for (int b = 1; b < BandCount; b++)
        {
            if (b == BandCount - 1 && CornersOn) { GenerateCornerStart(r); continue; }   // outer band starts in the corners
            int n = settings.startBandTowns != null && b < settings.startBandTowns.Length ? settings.startBandTowns[b] : 0;
            float bandTurn = (float)r.NextDouble() * 360f;
            for (int i = 0; i < n; i++)
                PlaceStart(b, bandTurn + (i + (float)r.NextDouble() * 0.6f) / n * 360f, r.Next(settings.startTownHills.x, settings.startTownHills.y + 1), r);
        }
    }

    bool PlaceStart(int band, float bearing, int hills, System.Random r)
    {
        for (int k = 0; k < 80; k++)
        {
            float bear = k < 30 ? bearing + ((float)r.NextDouble() - 0.5f) * 30f : (float)r.NextDouble() * 360f;
            Vector3 dir = Quaternion.Euler(0f, bear, 0f) * Vector3.forward;
            float d = band == 0
                ? Mathf.Lerp(settings.startRedDistance.x, settings.startRedDistance.y, (float)r.NextDouble())
                : BandDistance(band, dir, r);
            d = Mathf.Min(d, DistanceToMapEdge(dir) - 60f);
            var pos = BaseCenter + dir * d;
            pos.y = 0f;
            if (!IsFreeSite(pos, settings.MaxDiameter * 0.5f, 0)) continue;
            float room = float.MaxValue;
            for (int c = 0; c < colonies.Count; c++) room = Mathf.Min(room, FlatDistance(pos, colonies[c].center));
            if (room < settings.colonySpacing) continue;
            var colony = CreateColony(pos);
            colony.solo = hills <= 1;
            for (int n = 0; n < hills; n++)
            {
                Vector3 spot = pos;
                if (n > 0 && !FindTownSpot(colony, out spot)) break;
                var h = CreateAnthill(spot, 1);
                h.colonyId = colony.id;
                SeedStartingHill(h, r);
            }
            return true;
        }
        Debug.LogWarning($"Starting settlement in band {band} found no room.");
        return false;
    }

    // Timeline: a band below its target (anger x bandHillsEnd) gets a new hill beside one of its own, out of the player's sight.
    void UpdateBandSpawns(float t)
    {
        bandSpawnTimer += t;
        if (bandSpawnTimer < settings.bandSpawnInterval) return;
        bandSpawnTimer = 0f;
        if (anthills.Count + expeditions.Count >= settings.maxAnthills) return;
        bool cornersPending = CornerSpawnTick();   // corners first: the middle bands wait until every corner is held
        for (int b = 0; b < BandCount; b++)
        {
            if (cornersPending && b > 0) continue;
            if (bandHills[b] + bandSites[b] >= BandTarget(b)) continue;
            // A parent hill of the band (or, for an empty band, of the next one out) to grow beside.
            Anthill parent = null;
            int seen = 0;
            for (int i = 0; i < anthills.Count; i++)
            {
                var h = anthills[i];
                if (h.IsRuins || h.abomination) continue;
                int hb = BandOf(h.position);
                if (hb != b && !(bandHills[b] == 0 && hb == b + 1)) continue;
                if (Range(0f, ++seen) < 1f) parent = h;
            }
            if (parent == null) continue;
            var colony = FindColony(parent.colonyId);
            Vector3 spot;
            int colonyId;
            if (colony != null && !colony.solo && colony.hills + colony.sites < settings.townMaxHills && FindTownSpot(colony, out spot))
                colonyId = colony.id;
            else if (FindBandSpot(parent.position, b, -1, b == 0, out spot))
                colonyId = CreateSoloColony(spot).id;
            else continue;
            if (AntManager.DistanceToPlayers(spot) < settings.hunterMinPlayerDistance) continue;
            var nh = CreateAnthill(spot, 1);
            nh.colonyId = colonyId;
            SeedStartingHill(nh, rng);
        }
    }

    // ---------- Debug ----------

    public void DebugAddAnger(float amount) => angerTime = Mathf.Clamp01(angerTime + amount);
    public void DebugSetAnger(float value) => angerTime = Mathf.Clamp01(value - AngerKills);

    public string BandReport()
    {
        if (!BandsOn) return "bands off (legacy ring): " + EncircleReport();
        var sb = new StringBuilder();
        sb.Append($"anger {Anger:0.00} (time {angerTime:0.00} + kills {AngerKills:0.00}), {BandCount} bands, step {settings.bandStep:0} m\n  {CornerReport()}");
        int n = BandCount;
        for (int b = 0; b < n; b++)
        {
            int mask = BandMask(b, false);
            int live = 0, blocked = 0;
            foreach (var h in anthills)
            {
                if (h.IsRuins || BandOf(h.position) != b) continue;
                live++;
                if (!BandRaidAllowed(h)) blocked++;
            }
            sb.Append($"\n  band {b} {BandName(b)} [{RoleOf(b)}] r={BandRadius(b):0}: hills {live}/{BandTarget(b)} (hives {(b < bandHives.Length ? bandHives[b] : 0)}), queens on the way {(b < bandSites.Length ? bandSites[b] : 0)}, sectors {Bits(mask)}/{settings.ringSectors}, " +
                      $"wake {BandWake(b):0.00} {(BandAwake(b) ? $"AWAKE ramp {BandRamp(b):0.00}" : "asleep")}, raid-blocked {blocked}");
        }
        return sb.ToString();
    }
}
