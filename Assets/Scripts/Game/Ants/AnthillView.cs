using System.Collections.Generic;
using UnityEngine;

// Visual of one anthill: the Anthill_L<n> model of its level (Intact / Damaged / Ruins states
// and their dome colliders), the entrances new ants come out of, the queen's spot and — for
// a hill under construction — how far it has risen out of the ground.
public class AnthillView : MonoBehaviour
{
    GameObject model;
    Transform intact, damaged, ruins, collider, colliderRuins, queenSeat;
    readonly List<Transform> intactLods = new List<Transform>();
    readonly List<Transform> entrances = new List<Transform>();
    // Marker chain of every entrance (Hole = rim, HoleIn = hidden point inside, Ground = foot).
    readonly Dictionary<int, Transform> holes = new Dictionary<int, Transform>(), holesIn = new Dictionary<int, Transform>(), grounds = new Dictionary<int, Transform>();
    readonly List<int> entranceIds = new List<int>();
    float[] entranceReady = new float[0];
    int nextEntrance;
    float diameter, height;
    bool queenOnTop;
    float rise = 1f;
    AnthillState state;

    public float Diameter => diameter;
    public float Height => height;

    public static AnthillView Create(Transform parent, Vector3 position, float yaw)
    {
        var go = new GameObject("Anthill");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        return go.AddComponent<AnthillView>();
    }

    int tier;
    bool abomination;
    Transform extraExits;
    Transform spikes;

    // Mega evolution (AnthillSystem.Mega): the hill shakes and spits dust while it mutates, then the new
    // model pops out of the ground (scale 0.55 -> 1 with an overshoot).
    bool morphing;
    float morphT, morphDur, puffTimer;
    Vector3 morphBase;
    float popT = -1f, popDur = 1f;
    Vector3 popScale;

    public void BeginMorph(float seconds)
    {
        morphing = true;
        morphT = 0f;
        morphDur = Mathf.Max(0.5f, seconds);
        morphBase = transform.position;
    }

    // Ends the shaking (the view is back at its place); call before the model is swapped.
    public void EndMorph()
    {
        if (!morphing) return;
        morphing = false;
        transform.position = morphBase;
    }

    // Call right after SetLevel: the fresh model grows out of the ground.
    public void PlayPop(float seconds)
    {
        if (model == null) return;
        popT = 0f;
        popDur = Mathf.Max(0.3f, seconds);
        popScale = model.transform.localScale;
        model.transform.localScale = popScale * 0.55f;
    }

    // Construction site (queen's expedition): a dug crater rim, spoil heaps and soil pellets around the rising hill
    // (Resources/Anthill/AnthillSite_Dig, Blender), plus dust thrown up while the workers dig. Gone with the view.
    Transform site;
    float siteGrow, siteDustTimer;
    static GameObject sitePrefab;
    static bool sitePrefabLooked;

    public void ShowSite(Vector3 groundWorld)
    {
        if (site != null) return;
        if (!sitePrefabLooked) { sitePrefab = Resources.Load<GameObject>("Anthill/AnthillSite_Dig"); sitePrefabLooked = true; }
        if (sitePrefab == null) return;
        site = Instantiate(sitePrefab, transform, false).transform;
        site.name = "BuildSite";
        site.position = groundWorld + Vector3.down * 0.08f;
        site.localRotation = Quaternion.identity;
        siteGrow = 0f;
        ApplySiteScale();
        // Opening burst: the ground is broken up.
        ImpactFx.Puff(groundWorld, Mathf.Max(4f, diameter * 0.25f), new Color(0.45f, 0.35f, 0.28f, 0.8f), 6, 3f, 1.2f, 2.5f);
    }

    void ApplySiteScale()
    {
        if (site == null) return;
        // The rim grows in over the first part of the build, the footprint of the finished hill is its inner edge.
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(siteGrow));
        site.localScale = new Vector3(diameter * k, diameter * Mathf.Max(0.3f, k), diameter * k);
    }

    void UpdateSite()
    {
        if (site == null) return;
        if (siteGrow < 1f) { siteGrow = Mathf.Min(1f, siteGrow + Time.deltaTime * 0.6f); ApplySiteScale(); }
        if (rise >= 1f) return;
        siteDustTimer -= Time.deltaTime;
        if (siteDustTimer > 0f) return;
        siteDustTimer = Random.Range(0.35f, 0.8f);
        float a = Random.value * Mathf.PI * 2f;
        Vector3 p = site.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * diameter * Random.Range(0.45f, 0.7f);
        ImpactFx.Puff(p, Mathf.Max(2.5f, diameter * 0.08f), new Color(0.45f, 0.35f, 0.28f, 0.7f), 2, 2.5f, 0.9f, 1.8f);
    }

    void Update()
    {
        UpdateSite();
        if (morphing)
        {
            morphT += Time.deltaTime;
            float k = Mathf.Clamp01(morphT / morphDur);
            float amp = Mathf.Lerp(0.15f, 1.6f, k * k);
            transform.position = morphBase + new Vector3(Random.Range(-1f, 1f), Random.Range(-0.3f, 0.3f), Random.Range(-1f, 1f)) * amp;
            puffTimer -= Time.deltaTime;
            if (puffTimer <= 0f)
            {
                puffTimer = Mathf.Lerp(0.6f, 0.15f, k);
                float a = Random.value * Mathf.PI * 2f;
                Vector3 edge = morphBase + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * diameter * Random.Range(0.3f, 0.5f);
                ImpactFx.Puff(edge, Mathf.Max(6f, diameter * 0.08f), new Color(0.45f, 0.35f, 0.28f, 0.8f), 3, 4f, 1.5f, 3.5f);
            }
        }
        if (popT >= 0f && model != null)
        {
            popT += Time.deltaTime;
            float k = Mathf.Clamp01(popT / popDur);
            // ease-out with a small overshoot
            float c = 1.70158f, x = k - 1f;
            float e = 1f + (c + 1f) * x * x * x + c * x * x;
            model.transform.localScale = popScale * Mathf.LerpUnclamped(0.55f, 1f, e);
            if (k >= 1f) popT = -1f;
        }
    }

    // Abomination hive: its own model (H05_Abomination_*) as is; on a plain hill model (no hive
    // models yet) a sick, bruised colour and bony spikes all over the dome. Call before or after SetLevel.
    public void SetAbomination(bool on)
    {
        abomination = on;
        BuildSpikes();
        ApplyTint();
        ApplyState();
    }

    static readonly Color HiveTint = new Color(0.62f, 0.38f, 0.55f);
    // The hive models are built light (README: meant to be tinted): toned down to the map.
    static readonly Color HiveModelTint = new Color(0.72f, 0.66f, 0.68f);
    static readonly Color SpikeColor = new Color(0.22f, 0.07f, 0.1f);

    void BuildSpikes()
    {
        if (spikes != null) Destroy(spikes.gameObject);
        spikes = null;
        if (!abomination || model == null || OwnHiveModel) return;
        var source = VisualRenderer(model);
        spikes = new GameObject("HiveSpikes").transform;
        spikes.SetParent(model.transform, false);
        // The model is scaled: spikes are placed in its unscaled space.
        float s = model.transform.localScale.x;
        float r = diameter * 0.5f / s, h = height / s;
        var rng = new System.Random(Mathf.RoundToInt(transform.position.x * 13f + transform.position.z * 7f));
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", SpikeColor);
        for (int i = 0; i < 22; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float f = 0.25f + 0.65f * (float)rng.NextDouble();
            var pos = new Vector3(Mathf.Cos(a) * f * r, h * Mathf.Sqrt(1f - f * f) * 0.85f, Mathf.Sin(a) * f * r);
            Vector3 outward = new Vector3(pos.x, 0f, pos.z).normalized;
            float tilt = 20f + 45f * f;
            float length = h * (0.35f + 0.6f * (float)rng.NextDouble());
            float thick = length * 0.09f;
            var spike = Ps1Style.Primitive(PrimitiveType.Capsule);
            Destroy(spike.GetComponent<Collider>());
            spike.name = "Spike";
            spike.transform.SetParent(spikes, false);
            spike.transform.localRotation = Quaternion.AngleAxis(tilt, Vector3.Cross(Vector3.up, outward));
            spike.transform.localScale = new Vector3(thick, length * 0.5f, thick);
            spike.transform.localPosition = pos + spike.transform.localRotation * Vector3.up * length * 0.35f;
            var mr = spike.GetComponent<Renderer>();
            if (source != null) mr.sharedMaterial = source.sharedMaterial;
            mr.SetPropertyBlock(block);
        }
    }

    // The models carry 4-14 exits whatever their size: a 118 m hill with 14 holes looked silly. Big hills get extra
    // exits (about one per 4.5 m of diameter in total): a dark pit with a soil rim on the dome, plus the same marker
    // set the model's own exits have (Spawn / Hole / HoleIn / Ground) so ants walk out of them the same way.
    void AddExtraEntrances()
    {
        if (model == null || abomination) return;
        int extra = Mathf.RoundToInt(diameter / 4.5f) - entrances.Count;
        if (extra <= 0) return;
        float sc = Mathf.Max(0.01f, model.transform.localScale.x);
        float r = diameter * 0.5f / sc, h = height / sc;
        var rng = new System.Random(Mathf.RoundToInt(transform.position.x * 17f + transform.position.z * 5f));
        var col = collider != null ? collider.GetComponentInChildren<Collider>(true) : null;
        var source = VisualRenderer(model);
        var pitBlock = new MaterialPropertyBlock(); pitBlock.SetColor("_BaseColor", new Color(0.05f, 0.035f, 0.025f));
        var rimBlock = new MaterialPropertyBlock(); rimBlock.SetColor("_BaseColor", new Color(0.3f, 0.21f, 0.13f));
        var placed = new List<Vector3>();
        foreach (var e in entrances) placed.Add(model.transform.InverseTransformPoint(e.position));
        var root = new GameObject("ExtraExits").transform;
        root.SetParent(model.transform, false);
        extraExits = root;
        for (int n = 0; n < extra; n++)
        {
            Vector3 local = default, normal = Vector3.up;
            bool ok = false;
            for (int tries = 0; tries < 40 && !ok; tries++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float f = 0.3f + 0.58f * Mathf.Sqrt((float)rng.NextDouble());
                local = new Vector3(Mathf.Cos(a) * f * r, h * Mathf.Sqrt(1f - f * f) * 0.9f, Mathf.Sin(a) * f * r);
                normal = new Vector3(local.x / (r * r), local.y / (h * h), local.z / (r * r)).normalized;
                if (col != null)
                {
                    var ray = new Ray(model.transform.TransformPoint(new Vector3(local.x, h * 3f, local.z)), Vector3.down);
                    if (col.Raycast(ray, out var hit, h * 6f * sc)) { local = model.transform.InverseTransformPoint(hit.point); normal = model.transform.InverseTransformDirection(hit.normal).normalized; }
                }
                ok = true;
                foreach (var q in placed) if ((q - local).sqrMagnitude < (5f / sc) * (5f / sc)) { ok = false; break; }
            }
            if (!ok) continue;
            placed.Add(local);
            int id = 1000 + n;
            Vector3 outward = new Vector3(local.x, 0f, local.z).normalized;
            Transform Mark(string nm, Vector3 at, Vector3 fwd)
            {
                var t = new GameObject(nm).transform;
                t.SetParent(root, false);
                t.localPosition = at;
                if (fwd.sqrMagnitude > 1e-4f) t.localRotation = Quaternion.LookRotation(fwd);
                return t;
            }
            var spawn = Mark("Extra_Spawn_" + id, local + normal * 0.2f / sc, outward);
            holes[id] = Mark("Extra_Hole_" + id, local - normal * 0.4f / sc, outward);
            holesIn[id] = Mark("Extra_HoleIn_" + id, local - normal * 2.5f / sc, outward);
            grounds[id] = Mark("Extra_Ground_" + id, new Vector3(outward.x * (r + 4f / sc), 0f, outward.z * (r + 4f / sc)), outward);
            entrances.Add(spawn);
            entranceIds.Add(id);
            for (int k = 0; k < 2; k++)
            {
                var disc = Ps1Style.Primitive(PrimitiveType.Cylinder);
                Destroy(disc.GetComponent<Collider>());
                disc.name = k == 0 ? "ExitRim" : "ExitPit";
                disc.transform.SetParent(root, false);
                disc.transform.localRotation = Quaternion.FromToRotation(Vector3.up, normal);
                disc.transform.localPosition = local + normal * (k == 0 ? 0.05f : 0.12f) / sc;
                float d = (k == 0 ? 3.4f : 2.1f) / sc;
                disc.transform.localScale = new Vector3(d, 0.05f / sc, d);
                var mr = disc.GetComponent<Renderer>();
                if (source != null) mr.sharedMaterial = source.sharedMaterial;
                mr.SetPropertyBlock(k == 0 ? rimBlock : pitBlock);
            }
        }
    }

    // The pit surfaces of the hill models are single sided and their inner faces can point the wrong way: the hole looks
    // see-through. Hole materials get a shared double sided clone. Same for the thin card meshes (needles, twigs) and, on the
    // giants' hive models (ABx_Maw / Sac / Larva ... are open shells), every material.
    // First renderer that is not a collider-only mesh (those keep the importer's default glossy material).
    static Renderer VisualRenderer(GameObject model)
    {
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            if (!r.name.Contains("_Collider")) return r;
        return model.GetComponentInChildren<Renderer>(true);
    }

    static readonly Dictionary<Material, Material> holeFix = new Dictionary<Material, Material>();

    static bool ThinSurface(string n) => n.Contains("Hole") || n.Contains("Needles") || n.Contains("Twig") || n.Contains("Maw") || n.Contains("Sac") || n.Contains("Larva");

    void DoubleSideHoles()
    {
        bool hive = OwnHiveModel;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty("_Cull") || !(hive || ThinSurface(m.name))) continue;
                if (!holeFix.TryGetValue(m, out var fix) || fix == null)
                {
                    fix = new Material(m) { name = m.name + " (2-sided)" };
                    fix.SetFloat("_Cull", 0f);
                    holeFix[m] = fix;
                }
                mats[i] = fix;
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    bool OwnHiveModel => model != null && model.name.StartsWith("Abomination");

    // Evolution tier: the dome is tinted like the ants.
    public void SetTier(int newTier)
    {
        tier = newTier;
        ApplyTint();
    }

    void ApplyTint()
    {
        if (model == null) return;
        var block = new MaterialPropertyBlock();
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (spikes != null && r.transform.IsChildOf(spikes)) continue;
            if (tier <= 0 && !abomination) { r.SetPropertyBlock(null); continue; }
            r.GetPropertyBlock(block);
            Color baseColor = r.sharedMaterial != null && r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white;
            Color tint = Color.Lerp(Color.white, Evolution.Tint(tier), 0.6f);
            if (abomination) tint *= OwnHiveModel ? HiveModelTint : HiveTint;
            block.SetColor("_BaseColor", baseColor * tint);
            r.SetPropertyBlock(block);
        }
    }

    // New level: replace the model.
    public void SetLevel(AnthillSettings.AnthillLevel level)
    {
        if (model != null) Destroy(model);
        diameter = level.Diameter;
        height = level.Height;
        queenOnTop = level.queenOnTop;
        model = Instantiate(level.prefab, transform, false);
        model.name = level.prefab.name;
        model.transform.localScale = Vector3.one * level.Scale;
        intact = damaged = ruins = collider = colliderRuins = queenSeat = null;
        intactLods.Clear();
        entrances.Clear();
        entranceIds.Clear();
        holes.Clear();
        holesIn.Clear();
        grounds.Clear();
        foreach (Transform c in model.transform)
        {
            string n = c.name;
            int id = MarkerIndex(n);
            if (n.Contains("_HoleIn_")) { holesIn[id] = c; continue; }
            if (n.Contains("_Hole_")) { holes[id] = c; continue; }
            if (n.Contains("_Ground_")) { grounds[id] = c; continue; }
            if (n.EndsWith("_QueenSeat")) queenSeat = c;
            else if (n.Contains("_Intact_LOD"))
            {
                // Hive LOD2 has no soil body (loose triangles and spikes hanging in the air, parts under the ground): never shown.
                if (n.StartsWith("Abomination") && n.EndsWith("_LOD2")) c.gameObject.SetActive(false);
                else intactLods.Add(c);
            }
            else if (n.EndsWith("_Intact")) intact = c;
            else if (n.EndsWith("_Damaged")) damaged = c;
            else if (n.EndsWith("_Collider_Ruins")) colliderRuins = c;
            else if (n.EndsWith("_Collider")) collider = c;
            else if (n.EndsWith("_Ruins")) ruins = c;
            else if (n.Contains("_Spawn_")) { entrances.Add(c); entranceIds.Add(id); }
        }
        DropHiveLod2();
        AddExtraEntrances();
        entranceReady = new float[entrances.Count];
        DoubleSideHoles();
        spikes = null;
        BuildSpikes();
        BuildSoilDome(intact);
        BuildSoilDome(damaged);
        ApplyState();
        ApplyRise();
        ApplyTint();
    }

    // Abomination hive prefabs have a 3-level LODGroup; level 2 is broken, so keep two levels (LOD1 down to the cull height).
    void DropHiveLod2()
    {
        if (!OwnHiveModel) return;
        var lg = model.GetComponent<LODGroup>();
        if (lg == null) return;
        var lods = lg.GetLODs();
        if (lods.Length < 3) return;
        lods[1].screenRelativeTransitionHeight = lods[2].screenRelativeTransitionHeight;
        lg.SetLODs(new[] { lods[0], lods[1] });
        lg.RecalculateBounds();
    }

    // The L5+ placeholder models have almost no solid soil (only sticks and a little rubble), so the hill looked
    // see-through. Add a solid dome of the model's own soil material under the sticks (ANTHILL_LEVELS_AND_EVOLUTION.md).
    void BuildSoilDome(Transform state)
    {
        if (state == null || abomination || model == null || !model.name.StartsWith("Anthill_L")) return;
        if (!int.TryParse(model.name.Substring(9, 1), out int lvl) || lvl < 5) return;
        var rends = state.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0) return;
        Material soil = null;
        foreach (var r in rends)
            foreach (var m in r.sharedMaterials) if (soil == null && m != null && m.name.Contains("Soil")) soil = m;
        if (soil == null) soil = rends[0].sharedMaterial;
        var dome = Ps1Style.Primitive(PrimitiveType.Sphere);
        Destroy(dome.GetComponent<Collider>());
        dome.name = "SoilDome";
        dome.transform.SetParent(state, false);
        // The stick scatter of these models is far wider than the hill, so size from the level, not the mesh bounds.
        float rx = diameter * 0.5f * 0.92f, ry = Mathf.Max(height, 1f);
        var ls = state.lossyScale;
        dome.transform.position = transform.position;
        dome.transform.localScale = new Vector3(rx * 2f / ls.x, ry * 2f / ls.y, rx * 2f / ls.z);
        var dr = dome.GetComponent<Renderer>();
        dr.sharedMaterial = soil;
        dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
    }

    public void SetState(AnthillState newState)
    {
        if (state == newState && model != null) return;
        state = newState;
        ApplyState();
    }

    void ApplyState()
    {
        if (model == null) return;
        if (intact != null) intact.gameObject.SetActive(state == AnthillState.Intact);
        foreach (var l in intactLods) l.gameObject.SetActive(state == AnthillState.Intact);
        if (damaged != null) damaged.gameObject.SetActive(state == AnthillState.Damaged);
        if (ruins != null) ruins.gameObject.SetActive(state == AnthillState.Ruins);
        if (collider != null) collider.gameObject.SetActive(state != AnthillState.Ruins && rise >= 0.5f);
        if (colliderRuins != null) colliderRuins.gameObject.SetActive(state == AnthillState.Ruins);
        if (spikes != null) spikes.gameObject.SetActive(state != AnthillState.Ruins);
        if (extraExits != null) extraExits.gameObject.SetActive(state != AnthillState.Ruins);
    }

    // Construction: 0 = under the ground, 1 = built. Colliders only once it's up.
    public void SetRise(float fraction)
    {
        rise = Mathf.Clamp01(fraction);
        ApplyRise();
    }

    void ApplyRise()
    {
        if (model == null) return;
        model.transform.localPosition = Vector3.down * (height + 0.5f) * (1f - rise);
        // (half up is enough: a truck must not drive through a dome that is already standing there)
        if (collider != null)
        {
            bool on = rise >= 0.5f && state != AnthillState.Ruins;
            if (collider.gameObject.activeSelf != on)
            {
                collider.gameObject.SetActive(on);
                Physics.SyncTransforms();
            }
        }
    }

    // Round robin over the entrances, each at most once per 'interval' (game time).
    static int MarkerIndex(string name)
    {
        int k = name.LastIndexOf('_');
        return k >= 0 && int.TryParse(name.Substring(k + 1), out int v) ? v : 0;
    }

    // The way out of entrance i: from the hidden point inside the tunnel through the rim and
    // the spawn point on the slope down to the foot of the hill.
    Vector3[] EntrancePath(int i)
    {
        int id = entranceIds[i];
        var list = new List<Vector3>(4);
        if (holesIn.TryGetValue(id, out var a)) list.Add(a.position);
        if (holes.TryGetValue(id, out var b)) list.Add(b.position);
        list.Add(entrances[i].position);
        if (grounds.TryGetValue(id, out var c)) list.Add(c.position);
        return list.ToArray();
    }

    public bool TakeEntrance(float interval, out Vector3 position, out Vector3 heading) => TakeEntrance(interval, out position, out heading, out _);

    public bool TakeEntrance(float interval, out Vector3 position, out Vector3 heading, out Vector3[] path)
    {
        path = null;
        position = transform.position;
        heading = transform.forward;
        if (entrances.Count == 0 || rise < 1f) return false;
        float now = Time.time;
        for (int k = 0; k < entrances.Count; k++)
        {
            int i = (nextEntrance + k) % entrances.Count;
            if (entranceReady[i] > now) continue;
            entranceReady[i] = now + interval;
            nextEntrance = i + 1;
            position = entrances[i].position;
            heading = Vector3.ProjectOnPlane(entrances[i].forward, Vector3.up).normalized;
            path = EntrancePath(i);
            return true;
        }
        return false;
    }

    // The queen lies on top of a big hill, or alongside a small one (she is longer than it);
    // a hive has its own seat (QueenSeat marker).
    public bool QueenPose(float yaw, float queenWidth, out Vector3 position, out Vector3 heading)
    {
        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        if (queenSeat != null)
        {
            position = queenSeat.position;
            heading = dir;
        }
        else if (queenOnTop)
        {
            position = transform.position + Vector3.up * (height * 0.82f * rise);
            heading = dir;
        }
        else
        {
            position = transform.position + dir * (diameter * 0.5f + queenWidth * 0.45f);
            heading = Vector3.Cross(Vector3.up, dir);
        }
        return true;
    }

    public Material RuinsMaterial()
    {
        var r = ruins != null ? ruins.GetComponent<Renderer>() : null;
        return r != null ? r.sharedMaterial : null;
    }
}
