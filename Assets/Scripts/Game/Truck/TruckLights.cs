using System.Collections.Generic;
using UnityEngine;

// Working lamps on the player's truck (Docs/Design/TRUCK_LIGHTS.md):
// - headlight lenses (body submesh "T_Lens") glow with DayNightCycle.HeadlightFactor; the two headlight
//   spot lights (owned by DayNightCycle) are moved onto the lenses of the current chassis (HeadlightPos);
// - tail lamps (the rear "T_Red" boxes of the body) get a glowing overlay box: dim with the headlights,
//   bright while braking (service brake or handbrake); gun trailers' "Trailer_RedLamp" glows the same way;
// - reverse lamps (not modelled): a white box inboard of each tail lamp, lit while in reverse gear.
// At night the local truck also gets a small red point light (brake) and a white spot pointing back (reverse).
// Everything is found at runtime from the FBX materials, so every chassis works without per-truck numbers.
public class TruckLights : MonoBehaviour
{
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int LegacyColor = Shader.PropertyToID("_Color");

    static readonly Color HeadGlow = new Color(1f, 0.93f, 0.78f);
    static readonly Color TailGlow = new Color(1f, 0.06f, 0.03f);
    static readonly Color ReverseGlow = new Color(1f, 0.97f, 0.9f);
    static readonly Color ReverseBody = new Color(0.82f, 0.82f, 0.78f);
    static readonly Color AmberGlow = new Color(1f, 0.5f, 0.08f);

    // Marker lamp colour by position (no per-lamp material in the models): roof lamps and lamps well outboard of the
    // headlights (fender / corner turn signals) are amber, the rest (parking lamps next to the headlights) warm white.
    public const float AmberRoofAbove = 0.8f;   // m above the headlight centres
    public const float AmberOutboard = 0.18f;   // m further out than the headlight centres

    public const float TailDim = 0.25f;       // emission with the headlights on (low: brake must read clearly brighter)
    public const float TailBrake = 2.6f;      // emission while braking
    public const float ReverseBright = 2.4f;
    public const float LensBright = 2.5f;
    public const float MarkerBright = 1.6f;
    public const float BrakeLightIntensity = 3f, BrakeLightRange = 7f;
    public const float ReverseLightIntensity = 40f, ReverseLightRange = 26f;

    // One chassis model's lamps, built once and kept while the model lives.
    class Rig
    {
        public Renderer body;
        public int lensIndex = -1;
        public int redIndex = -1;                   // red submesh (front markers on some cabs glow through it)
        public Renderer amberMarkers, whiteMarkers; // T_Lamp copied into two glowing overlays, split by position
        public readonly List<Mesh> meshes = new List<Mesh>();
        public bool hasHead;
        public Vector3[] head = new Vector3[2];     // truck-local lens centres, L / R
        public Vector3 rear;                        // truck-local centre between the tail lamps
        public bool hasRear;
        public readonly List<Renderer> tails = new List<Renderer>();
        public readonly List<Renderer> reverses = new List<Renderer>();
    }

    readonly Dictionary<GameObject, Rig> rigs = new Dictionary<GameObject, Rig>();
    Rig rig;
    GameObject rigModel;

    TruckEntity entity;
    CarController car;
    MaterialPropertyBlock block;
    float brake, reverse, head;
    float lastLens = -1f, lastTail = -1f, lastReverse = -1f;
    Light brakeLight, reverseLight;

    readonly List<Renderer> trailerLampRenderers = new List<Renderer>();
    readonly List<int> trailerLampSlots = new List<int>();
    readonly List<Transform> trailerRoots = new List<Transform>();
    readonly List<(Renderer, int)> trailerAmber = new List<(Renderer, int)>();
    readonly List<Renderer> trailerReverses = new List<Renderer>();

    // Torn-off lamps (TruckParts): tail glow boxes near the point go dark, a lost headlight kills its beam.
    readonly bool[] headLost = new bool[2];
    readonly List<Renderer> tailsLost = new List<Renderer>();
    public bool HeadLost(int side) => headLost[Mathf.Clamp(side, 0, 1)];

    public void LampLost(Vector3 truckLocal, bool headlight)
    {
        if (rig == null) return;
        if (headlight)
        {
            if (rig.hasHead) headLost[truckLocal.x < (rig.head[0].x + rig.head[1].x) * 0.5f ? 0 : 1] = true;
            return;
        }
        for (int i = 0; i < rig.tails.Count; i++)
        {
            var r = rig.tails[i];
            if (r == null || !r.enabled) continue;
            if ((transform.InverseTransformPoint(r.bounds.center) - truckLocal).sqrMagnitude > 0.5f * 0.5f) continue;
            r.enabled = false;
            tailsLost.Add(r);
            // the reverse lamp of that side shares the broken rear lamp unit: it goes dark too
            if (i < rig.reverses.Count && rig.reverses[i] != null) { rig.reverses[i].enabled = false; tailsLost.Add(rig.reverses[i]); }
        }
    }

    public void ResetLost()
    {
        headLost[0] = headLost[1] = false;
        foreach (var r in tailsLost) if (r != null) r.enabled = true;
        tailsLost.Clear();
    }

    public bool HasHeadlights => rig != null && rig.hasHead;
    public Vector3 HeadlightPos(int side) => rig.head[Mathf.Clamp(side, 0, 1)];

    void Awake()
    {
        entity = GetComponent<TruckEntity>();
        car = GetComponent<CarController>();
        block = new MaterialPropertyBlock();
    }

    void LateUpdate()
    {
        if (entity == null || car == null) return;
        var model = CurrentModel();
        if (model != rigModel)
        {
            rigModel = model;
            rig = null;
            if (model != null && !rigs.TryGetValue(model, out rig)) { rig = Build(model); rigs[model] = rig; }
            lastLens = lastTail = lastReverse = -1f;
        }

        var game = GameManager.Instance;
        bool mine = game != null && game.LocalTruck == entity;
        bool alive = entity.Health == null || !entity.Health.IsDead;
        var day = DayNightCycle.Instance;
        float night = day != null ? day.Night : 0f;

        float headWant = mine && alive && day != null ? day.HeadlightFactor : 0f;
        bool braking = alive && car.inputEnabled && (car.Brake > 0.05f || car.Handbrake);
        bool reversing = alive && car.Gear < 0;
        float dt = Time.deltaTime;
        head = headWant;
        brake = Mathf.MoveTowards(brake, braking ? 1f : 0f, dt * 12f);       // filament lamps: quick but not instant
        reverse = Mathf.MoveTowards(reverse, reversing ? 1f : 0f, dt * 12f);

        float lens = head * LensBright;
        float tail = Mathf.Max(head * TailDim, brake * TailBrake);
        float rev = reverse * ReverseBright;

        if (rig != null)
        {
            if (!Mathf.Approximately(lens, lastLens) && rig.body != null)
            {
                SubGlow(rig.body, rig.lensIndex, HeadGlow * lens);
                // Side / roof / parking marker lamps and red front markers: on with the headlights, no brake reaction
                // (the rear red boxes sit under their own overlay boxes, so this does not touch the tail lamps).
                Glow(rig.amberMarkers, AmberGlow * (head * MarkerBright), null);
                Glow(rig.whiteMarkers, HeadGlow * (head * MarkerBright), null);
                SubGlow(rig.body, rig.redIndex, TailGlow * (head * TailDim * 2f));
            }
            if (!Mathf.Approximately(tail, lastTail)) foreach (var r in rig.tails) Glow(r, TailGlow * tail, null);
            if (!Mathf.Approximately(rev, lastReverse)) foreach (var r in rig.reverses) Glow(r, ReverseGlow * rev, ReverseBody);
        }
        TrailerLamps(tail, rev, head * MarkerBright,
            !Mathf.Approximately(tail, lastTail) || !Mathf.Approximately(rev, lastReverse) || !Mathf.Approximately(lens, lastLens));
        lastLens = lens; lastTail = tail; lastReverse = rev;

        RealLights(mine && night > 0.05f, night);
    }

    void SubGlow(Renderer r, int index, Color emission)
    {
        if (index < 0) return;
        r.GetPropertyBlock(block, index);
        block.SetColor(Emission, emission);
        r.SetPropertyBlock(block, index);
    }

    void Glow(Renderer r, Color emission, Color? baseColor)
    {
        if (r == null) return;
        block.Clear();
        if (baseColor.HasValue) { block.SetColor(BaseColor, baseColor.Value); block.SetColor(LegacyColor, baseColor.Value); }
        block.SetColor(Emission, emission);
        r.SetPropertyBlock(block);
    }

    GameObject CurrentModel()
    {
        var ch = entity.Chassis;
        if (ch == null) return null;
        foreach (var v in ch.variants)
            if (v.id == ch.Current) return v.model;
        return null;
    }

    // Finds the lenses and tail lamps in the body mesh (needs Read/Write on the FBX, which the truck models have).
    Rig Build(GameObject model)
    {
        var r = new Rig();
        foreach (var mr in model.GetComponentsInChildren<MeshRenderer>(true))
            if (mr.name.EndsWith("_Body")) { r.body = mr; break; }
        if (r.body == null) return r;
        var mf = r.body.GetComponent<MeshFilter>();
        var mesh = mf != null ? mf.sharedMesh : null;
        if (mesh == null || !mesh.isReadable) return r;

        var mats = r.body.sharedMaterials;
        int lens = -1, red = -1, lamp = -1;
        for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
        {
            if (mats[i] == null) continue;
            if (mats[i].name.StartsWith("T_Lens")) lens = i;
            else if (mats[i].name.StartsWith("T_Red")) red = i;
            else if (mats[i].name.StartsWith("T_Lamp")) lamp = i;
        }
        r.redIndex = red;
        var verts = mesh.vertices;
        Transform bt = r.body.transform, tt = transform;
        Vector3 ToTruck(Vector3 v) => tt.InverseTransformPoint(bt.TransformPoint(v));
        float midZ = tt.InverseTransformPoint(r.body.bounds.center).z;

        // Headlights: lens triangles, averaged per side.
        float frontSign = 1f;
        if (lens >= 0)
        {
            var sum = new Vector3[2]; var n = new int[2];
            foreach (int idx in mesh.GetTriangles(lens))
            {
                var p = ToTruck(verts[idx]);
                int s = p.x < 0f ? 0 : 1;
                sum[s] += p; n[s]++;
            }
            if (n[0] > 0 && n[1] > 0)
            {
                r.head[0] = sum[0] / n[0];
                r.head[1] = sum[1] / n[1];
                r.hasHead = true;
                r.lensIndex = lens;
                frontSign = Mathf.Sign((r.head[0].z + r.head[1].z) * 0.5f - midZ);
            }
        }

        // Marker lamps: every T_Lamp triangle is copied (pushed 4 mm out along its normal) into an amber or a white overlay.
        if (lamp >= 0)
        {
            float lensX = r.hasHead ? (Mathf.Abs(r.head[0].x) + Mathf.Abs(r.head[1].x)) * 0.5f : 0.8f;
            float lensY = r.hasHead ? (r.head[0].y + r.head[1].y) * 0.5f : 1.1f;
            float scale = Mathf.Max(1e-4f, (bt.lossyScale.x + bt.lossyScale.y + bt.lossyScale.z) / 3f);
            float lift = 0.004f / scale;
            var amber = new List<Vector3>(); var white = new List<Vector3>();
            var tris = mesh.GetTriangles(lamp);
            // Colour per lamp (connected piece), not per triangle, so a lamp near the threshold is not split in two.
            var island = Islands(tris, verts, out int islandCount);
            var islandSum = new Vector3[islandCount]; var islandN = new int[islandCount];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                islandSum[island[i / 3]] += ToTruck((verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f);
                islandN[island[i / 3]]++;
            }
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                int k = island[i / 3];
                var p = islandSum[k] / islandN[k];
                bool isAmber = p.y > lensY + AmberRoofAbove || Mathf.Abs(p.x) > lensX + AmberOutboard;
                Vector3 n = Vector3.Cross(b - a, c - a).normalized * lift;
                var list = isAmber ? amber : white;
                list.Add(a + n); list.Add(b + n); list.Add(c + n);
            }
            r.amberMarkers = Overlay(bt, "MarkerGlowAmber", amber, mats[lamp], r.meshes);
            r.whiteMarkers = Overlay(bt, "MarkerGlowWhite", white, mats[lamp], r.meshes);
        }

        // Tail lamps: rear red boxes, bounds per side in mesh space (the overlay box is a child of the body).
        if (red >= 0)
        {
            var b = new Bounds[2]; var has = new bool[2];
            var xMin = new float[] { float.MaxValue, float.MaxValue }; var xMax = new float[] { float.MinValue, float.MinValue };
            var centre = new Vector3[2]; var cn = new int[2];
            float rearMost0 = float.MinValue, rearMost1 = float.MinValue;
            List<(Mesh, Vector3[])> blockers = null;
            foreach (int idx in mesh.GetTriangles(red))
            {
                var v = verts[idx];
                var p = ToTruck(v);
                if ((p.z - midZ) * frontSign > 0f) continue;   // front marker lamps are red on some cabs
                int s = p.x < 0f ? 0 : 1;
                if (!has[s]) { b[s] = new Bounds(v, Vector3.zero); has[s] = true; } else b[s].Encapsulate(v);
                xMin[s] = Mathf.Min(xMin[s], p.x); xMax[s] = Mathf.Max(xMax[s], p.x);
                centre[s] += p; cn[s]++;
                float rearness = -p.z * frontSign;
                if (s == 0) rearMost0 = Mathf.Max(rearMost0, rearness); else rearMost1 = Mathf.Max(rearMost1, rearness);
            }
            float scale = Mathf.Max(1e-4f, (bt.lossyScale.x + bt.lossyScale.y + bt.lossyScale.z) / 3f);
            Vector3 pad = Vector3.one * (0.014f / scale);
            for (int s = 0; s < 2; s++)
            {
                if (!has[s]) continue;
                r.tails.Add(Box(bt, "TailLampGlow", b[s].center, b[s].size + pad, mats[red]));
                // Reverse lamp: same size, just inboard of the tail lamp.
                float width = xMax[s] - xMin[s];
                float inward = s == 0 ? 1f : -1f;
                Vector3 c = centre[s] / cn[s];
                float x = c.x + inward * (width + 0.05f);
                // The bumper or the tow gear (separate mesh) often sticks out further back there: sit the lamp just behind it.
                float tailBack = (s == 0 ? rearMost0 : rearMost1);
                if (blockers == null) blockers = Blockers(model, tt);
                float back = tailBack;
                foreach (var (m, tv) in blockers) back = Mathf.Max(back, RearMost(m, tv, x, c.y, width * 0.5f, 0.03f, frontSign, tailBack));
                float push = Mathf.Max(0f, (back - tailBack)) + 0.01f;
                Vector3 shift = bt.InverseTransformVector(tt.TransformVector(new Vector3(inward * (width + 0.05f), 0f, -frontSign * push)));
                r.reverses.Add(Box(bt, "ReverseLamp", b[s].center + shift, b[s].size + pad * 0.5f, mats[red]));
            }
            if (cn[0] > 0 && cn[1] > 0) { r.rear = (centre[0] / cn[0] + centre[1] / cn[1]) * 0.5f; r.hasRear = true; }
        }
        return r;
    }

    // Readable meshes of the chassis model (body, tow gear...) in truck space; wheels and our own lamp boxes skipped.
    static List<(Mesh, Vector3[])> Blockers(GameObject model, Transform truck)
    {
        var list = new List<(Mesh, Vector3[])>();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh;
            if (m == null || !m.isReadable || mf.name.Contains("Wheel") || mf.name == "TailLampGlow" || mf.name == "ReverseLamp" || mf.name.StartsWith("MarkerGlow")) continue;
            var v = m.vertices;
            var t = mf.transform;
            for (int i = 0; i < v.Length; i++) v[i] = truck.InverseTransformPoint(t.TransformPoint(v[i]));
            list.Add((m, v));
        }
        return list;
    }

    // How far back (along -front) the body reaches inside a small x/y window, truck space; 'fallback' if nothing is there.
    // Triangle bounds, not vertices: a bumper is one big box whose corners lie outside the window.
    static float RearMost(Mesh mesh, Vector3[] truckVerts, float x, float y, float halfX, float halfY, float frontSign, float fallback)
    {
        float best = fallback;
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            var tris = mesh.GetTriangles(sm);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = truckVerts[tris[i]], b = truckVerts[tris[i + 1]], c = truckVerts[tris[i + 2]];
                if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x - halfX || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x + halfX) continue;
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < y - halfY || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > y + halfY) continue;
                float r = Mathf.Max(-a.z * frontSign, Mathf.Max(-b.z * frontSign, -c.z * frontSign));
                if (r < fallback + 0.6f) best = Mathf.Max(best, r);   // ignore long parts reaching far back (tow bar, mudflap rods)
            }
        }
        return best;
    }

    // Connected pieces of a triangle list (vertices welded by position, 1 mm), one id per triangle.
    static int[] Islands(int[] tris, Vector3[] verts, out int count)
    {
        int triCount = tris.Length / 3;
        var parent = new int[triCount];
        for (int i = 0; i < triCount; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        var owner = new Dictionary<Vector3Int, int>();
        for (int t = 0; t < triCount; t++)
            for (int j = 0; j < 3; j++)
            {
                var v = verts[tris[t * 3 + j]];
                var key = new Vector3Int(Mathf.RoundToInt(v.x * 1000f), Mathf.RoundToInt(v.y * 1000f), Mathf.RoundToInt(v.z * 1000f));
                if (owner.TryGetValue(key, out int o)) parent[Find(t)] = Find(o); else owner[key] = t;
            }
        var ids = new Dictionary<int, int>();
        var result = new int[triCount];
        for (int t = 0; t < triCount; t++)
        {
            int r = Find(t);
            if (!ids.TryGetValue(r, out int id)) { id = ids.Count; ids[r] = id; }
            result[t] = id;
        }
        count = ids.Count;
        return result;
    }

    // A mesh made of loose triangles (3 vertices each), child of 'parent' in its mesh space; null when empty.
    static Renderer Overlay(Transform parent, string name, List<Vector3> verts, Material mat, List<Mesh> owned)
    {
        if (verts.Count == 0) return null;
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        var idx = new int[verts.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        mesh.SetTriangles(idx, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        owned.Add(mesh);
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mr;
    }

    static Renderer Box(Transform parent, string name, Vector3 localPos, Vector3 localSize, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.name = name;
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = localSize;
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mr;
    }

    // Gun trailers: red lamps (tail + side markers) like the truck's tail lamps, amber lamps (turn signals, side markers)
    // as markers with the headlights, and generated reverse lamps. Re-scanned when the trailer set changes.
    void TrailerLamps(float tail, float rev, float marker, bool changed)
    {
        var tr = entity.Trailers;
        int count = tr != null ? tr.Count : 0;
        bool same = count == trailerRoots.Count;
        for (int i = 0; same && i < count; i++) same = tr.RootOf(i) == trailerRoots[i];
        if (!same)
        {
            trailerRoots.Clear(); trailerLampRenderers.Clear(); trailerLampSlots.Clear(); trailerAmber.Clear(); trailerReverses.Clear();
            for (int i = 0; i < count; i++)
            {
                var root = tr.RootOf(i);
                trailerRoots.Add(root);
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name == "ReverseLamp") continue;
                    var mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        if (mats[m].name.StartsWith("Trailer_RedLamp")) { trailerLampRenderers.Add(r); trailerLampSlots.Add(m); }
                        else if (mats[m].name.StartsWith("Trailer_Amber")) trailerAmber.Add((r, m));
                    }
                }
                TrailerReverseLamps(tr, i, trailerReverses);
            }
            changed = true;
        }
        if (!changed) return;
        for (int i = 0; i < trailerLampRenderers.Count; i++)
            if (trailerLampRenderers[i] != null) SubGlow(trailerLampRenderers[i], trailerLampSlots[i], TailGlow * tail);
        foreach (var (r, m) in trailerAmber) if (r != null) SubGlow(r, m, AmberGlow * marker);
        foreach (var r in trailerReverses) Glow(r, ReverseGlow * rev, ReverseBody);
    }

    // Reverse lamps of one trailer: a white box inboard of each rear red lamp, past the amber turn signal next to it.
    // Needs Read/Write on the trailer FBX. Boxes are kept on the trailer body (found again by name on a rescan).
    static void TrailerReverseLamps(TruckTrailers tr, int index, List<Renderer> result)
    {
        var root = tr.RootOf(index);
        Transform hitch = tr.HitchOf(index), rearHitch = tr.RearHitchOf(index);
        if (root == null || hitch == null || rearHitch == null) return;
        Vector3 hl = root.InverseTransformPoint(hitch.position), rl = root.InverseTransformPoint(rearHitch.position);
        if (Mathf.Abs(hl.x) > 0.3f || Mathf.Abs(rl.x) > 0.3f || Mathf.Abs(hl.z - rl.z) < 0.5f) return;   // root not along the trailer
        float frontSign = Mathf.Sign(hl.z - rl.z);

        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr.name == "ReverseLamp") continue;
            var mf = mr.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null || !mesh.isReadable) continue;
            var mats = mr.sharedMaterials;
            int red = -1, amber = -1;
            for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            {
                if (mats[i] == null) continue;
                if (mats[i].name.StartsWith("Trailer_RedLamp")) red = i;
                else if (mats[i].name.StartsWith("Trailer_Amber")) amber = i;
            }
            if (red < 0) continue;
            bool built = false;
            foreach (Transform c in mr.transform)
                if (c.name == "ReverseLamp") { result.Add(c.GetComponent<Renderer>()); built = true; }
            if (built) continue;

            var verts = mesh.vertices;
            Transform bt = mr.transform;
            Vector3 ToRoot(Vector3 v) => root.InverseTransformPoint(bt.TransformPoint(v));
            var redTris = mesh.GetTriangles(red);
            float maxBack = float.MinValue;
            foreach (int idx in redTris) maxBack = Mathf.Max(maxBack, -ToRoot(verts[idx]).z * frontSign);
            const float RearBand = 0.06f;   // only lamps on the rear face, not the red side markers

            var b = new Bounds[2]; var has = new bool[2];
            var xMin = new[] { float.MaxValue, float.MaxValue }; var xMax = new[] { float.MinValue, float.MinValue };
            var inner = new[] { float.MaxValue, float.MaxValue };   // innermost |x| of any rear lamp on that side
            foreach (int idx in redTris)
            {
                var p = ToRoot(verts[idx]);
                if (-p.z * frontSign < maxBack - RearBand) continue;
                int s = p.x < 0f ? 0 : 1;
                if (!has[s]) { b[s] = new Bounds(verts[idx], Vector3.zero); has[s] = true; } else b[s].Encapsulate(verts[idx]);
                xMin[s] = Mathf.Min(xMin[s], p.x); xMax[s] = Mathf.Max(xMax[s], p.x);
                inner[s] = Mathf.Min(inner[s], Mathf.Abs(p.x));
            }
            if (amber >= 0)
                foreach (int idx in mesh.GetTriangles(amber))
                {
                    var p = ToRoot(verts[idx]);
                    if (-p.z * frontSign < maxBack - RearBand) continue;
                    int s = p.x < 0f ? 0 : 1;
                    inner[s] = Mathf.Min(inner[s], Mathf.Abs(p.x));
                }

            float scale = Mathf.Max(1e-4f, (bt.lossyScale.x + bt.lossyScale.y + bt.lossyScale.z) / 3f);
            Vector3 pad = Vector3.one * (0.007f / scale);
            for (int s = 0; s < 2; s++)
            {
                if (!has[s]) continue;
                float width = xMax[s] - xMin[s];
                float centreX = (xMin[s] + xMax[s]) * 0.5f;
                float targetAbs = inner[s] - 0.04f - width * 0.5f;
                if (targetAbs < width * 0.5f + 0.05f) continue;   // no room before the centre line
                float sideSign = s == 0 ? -1f : 1f;
                Vector3 shift = bt.InverseTransformVector(root.TransformVector(new Vector3(sideSign * targetAbs - centreX, 0f, 0f)));
                result.Add(Box(bt, "ReverseLamp", b[s].center + shift, b[s].size + pad, mats[red]));
            }
        }
    }

    // Real light sources only for the local truck at night (cheap otherwise).
    void RealLights(bool on, float night)
    {
        if (!on || rig == null || !rig.hasRear)
        {
            if (brakeLight != null) brakeLight.enabled = false;
            if (reverseLight != null) reverseLight.enabled = false;
            return;
        }
        if (brakeLight == null)
        {
            brakeLight = NewLight("BrakeLight", LightType.Point, new Color(1f, 0.1f, 0.05f), BrakeLightRange);
            reverseLight = NewLight("ReverseLight", LightType.Spot, new Color(1f, 0.96f, 0.88f), ReverseLightRange);
            reverseLight.spotAngle = 100f;
            reverseLight.innerSpotAngle = 50f;
        }
        // The tail of the whole train: the last trailer's rear hitch when one is attached, else the truck's tail lamps.
        Vector3 tail, back;
        if (!TrailerTail(out tail, out back))
        {
            float sign = -Mathf.Sign(rig.head[0].z - rig.rear.z);   // truck-local direction from the cab to the tail
            back = transform.TransformDirection(new Vector3(0f, 0f, sign));
            tail = transform.TransformPoint(rig.rear);
        }
        // Torn-off rear lamps: the real brake / reverse light follows the lamp that is left (none left = dark).
        float working = 1f;
        if (tailsLost.Count > 0 && !TrailerTail(out _, out _))
        {
            int ok = 0; Vector3 at = Vector3.zero;
            foreach (var t in rig.tails) if (t != null && t.enabled) { ok++; at = t.bounds.center; }
            working = rig.tails.Count > 0 ? ok / (float)rig.tails.Count : 1f;
            if (ok == 1) tail = at;
        }
        brakeLight.transform.position = tail + back * 0.4f;
        reverseLight.transform.SetPositionAndRotation(tail + back * 0.2f + Vector3.up * 0.1f,
            Quaternion.LookRotation(back) * Quaternion.Euler(14f, 0f, 0f));

        float k = Mathf.Clamp01(night * 1.5f);
        brakeLight.intensity = brake * BrakeLightIntensity * k * working;
        brakeLight.enabled = brakeLight.intensity > 0.02f;
        reverseLight.intensity = reverse * ReverseLightIntensity * k * working;
        reverseLight.enabled = reverseLight.intensity > 0.02f;
    }

    // World tail point and backward direction of the last attached trailer (rear hitch marker, lamp height above it).
    bool TrailerTail(out Vector3 tail, out Vector3 back)
    {
        tail = back = Vector3.zero;
        var tr = entity.Trailers;
        if (tr == null || tr.Count == 0) return false;
        int last = tr.Count - 1;
        var rear = tr.RearHitchOf(last);
        var front = tr.HitchOf(last);
        if (rear == null || front == null) return false;
        back = rear.position - front.position;
        if (back.sqrMagnitude < 0.01f) return false;
        back.Normalize();
        tail = rear.position + Vector3.up * 0.15f;
        return true;
    }

    Light NewLight(string name, LightType type, Color color, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var l = go.AddComponent<Light>();
        l.type = type;
        l.color = color;
        l.range = range;
        l.shadows = LightShadows.None;
        l.intensity = 0f;
        l.enabled = false;
        return l;
    }

    void OnDestroy()
    {
        if (brakeLight != null) Destroy(brakeLight.gameObject);
        if (reverseLight != null) Destroy(reverseLight.gameObject);
        foreach (var r in rigs.Values)
        {
            foreach (var t in r.tails) if (t != null) Destroy(t.gameObject);
            foreach (var t in r.reverses) if (t != null) Destroy(t.gameObject);
            if (r.amberMarkers != null) Destroy(r.amberMarkers.gameObject);
            if (r.whiteMarkers != null) Destroy(r.whiteMarkers.gameObject);
            foreach (var m in r.meshes) if (m != null) Destroy(m);
        }
    }
}
