using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Tyre marks on the ground (dirt, grass, fields: pressed-in ruts - a dark groove with a tread pattern and lighter
// raised edges, shaded as relief; road: a faint, flat trace, hard ground does not deform). The ground itself is not
// displaced (a decal fakes the depth). Every mark is one flat quad laid on the terrain, kept as a matrix in 64 m map cells and drawn with GPU instancing —
// no GameObjects, no colliders, nothing per frame but the draw calls of the cells near the camera.
// Marks live LifetimeDays in-game days (GameManager.GameTime, the day-night clock) and fade out linearly over
// FadeDays (the whole lifetime by default). Inside a cell they are grouped in time slices (SliceDays wide): a slice is
// drawn with one alpha and dropped whole when it expires, so its arrays are really freed.
// Memory: 64 bytes per quad (about 8 quads per metre of four-wheel driving); when the total passes
// MaxQuads the cell farthest from the camera is forgotten as well.
// CarController calls AddSegment for each wheel pressed into soft ground; slipping wheels leave a
// darker, wider mark. The marks are saved with each slot (WorldMarks.cs).
public class TyreTracks : MonoBehaviour
{
    public static TyreTracks Instance { get; private set; }
    public static bool Enabled = true;

    public static int MaxQuads = 150000;
    public static int QuadCount => Instance != null ? Instance.total : 0;
    public static int CellCount => Instance != null ? Instance.cells.Count : 0;

    const float CellSize = 64f;
    const float DrawRadius = 170f;
    const float MinSegment = 0.55f;
    const float Lift = 0.05f;
    const int Batch = 1023;
    const int Kinds = 8;   // dirt / grass / field / road × normal / heavy

    public static float LifetimeDays = 2f;
    public static float FadeDays = 2f;      // = LifetimeDays: a mark fades steadily over its whole life
    const float SliceDays = 0.05f;      // 1 min of real time at the default 20 min day
    const float ExpireCheck = 1f;       // seconds between expiry sweeps

    // Quads laid within one SliceDays window, born at 'born' (in-game days).
    class Slice
    {
        public float born;
        public Matrix4x4[][] quads = new Matrix4x4[Kinds][];
        public int[] count = new int[Kinds];
        public int Total { get { int n = 0; foreach (int c in count) n += c; return n; } }
    }

    class Cell
    {
        public readonly List<Slice> slices = new List<Slice>();
        public Vector3 center;
        public int Total { get { int n = 0; foreach (var s in slices) n += s.Total; return n; } }
    }

    // In-game days since the start of this save (the same clock DayNightCycle derives the hour from).
    public static float Now
    {
        get
        {
            var game = GameManager.Instance;
            var cycle = DayNightCycle.Instance;
            float day = (cycle != null ? cycle.dayLengthMinutes : 20f) * 60f;
            return game != null ? game.GameTime / Mathf.Max(1f, day) : 0f;
        }
    }

    readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
    int total;
    float nextExpire;
    MaterialPropertyBlock fadeProps;
    readonly Color[] colors = new Color[Kinds];
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    Mesh quad;
    readonly Material[] materials = new Material[Kinds];
    Bounds bounds = new Bounds(Vector3.zero, new Vector3(40000f, 2000f, 40000f));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (Instance != null) return;
        var go = new GameObject("TyreTracks");
        DontDestroyOnLoad(go);
        go.AddComponent<TyreTracks>();
    }

    // Areas where no track is ever laid (the hangar floor). Marks already inside are purged on Register and after a load.
    static readonly List<Bounds> noTrack = new List<Bounds>();

    public static void RegisterNoTrackZone(Bounds b)
    {
        b.Expand(new Vector3(0.6f, 0f, 0.6f));
        noTrack.Add(b);
        if (Instance != null) Instance.Purge();
    }

    static bool InNoTrack(Vector3 p)
    {
        for (int i = 0; i < noTrack.Count; i++)
            if (noTrack[i].Contains(p)) return true;
        return false;
    }

    void Purge()
    {
        if (noTrack.Count == 0) return;
        var empty = new List<long>();
        foreach (var pair in cells)
        {
            var cell = pair.Value;
            foreach (var slice in cell.slices)
                for (int k = 0; k < Kinds; k++)
                {
                    var arr = slice.quads[k];
                    int n = slice.count[k], w = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (InNoTrack(arr[i].GetColumn(3))) { total--; continue; }
                        arr[w++] = arr[i];
                    }
                    slice.count[k] = w;
                }
            cell.slices.RemoveAll(sl => sl.Total == 0);
            if (cell.slices.Count == 0) empty.Add(pair.Key);
        }
        foreach (long key in empty) cells.Remove(key);
    }

    public static void Clear()
    {
        if (Instance == null) return;
        Instance.cells.Clear();
        Instance.total = 0;
    }

    void Awake()
    {
        Instance = this;
        quad = new Mesh { name = "TrackQuad" };
        quad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        quad.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quad.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 1f));

        // Multiply blend: a mark scales the lit ground under it (groove darker, raised edges a little lighter), so it
        // matches the ground by day, at night, in headlights. The colour is a per-channel tint of that darkening.
        var tex = MakeTexture(true);
        var dirt = new Color(1f, 0.94f, 0.86f);
        var grass = new Color(0.95f, 0.88f, 0.7f);    // pressed grass shows browner soil
        var field = new Color(1f, 0.93f, 0.82f);
        materials[0] = MakeMaterial(tex, dirt, 0.8f);
        materials[1] = MakeMaterial(tex, dirt, 1f);
        materials[2] = MakeMaterial(tex, grass, 0.8f);
        materials[3] = MakeMaterial(tex, grass, 1f);
        materials[4] = MakeMaterial(tex, field, 0.8f);
        materials[5] = MakeMaterial(tex, field, 1f);
        // Road: faint dust / rubber, a skid shows darker.
        var flat = MakeTexture(false);
        var road = new Color(1f, 1f, 1f);
        materials[6] = MakeMaterial(flat, road, 0.16f);
        materials[7] = MakeMaterial(flat, road, 0.5f);
        for (int k = 0; k < Kinds; k++)
            colors[k] = materials[k].HasProperty("_BaseColor") ? (Color)materials[k].GetVector("_BaseColor") : (Color)materials[k].GetVector("_Color");
        fadeProps = new MaterialPropertyBlock();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Multiply blend (src*dst + dst*(1-srcA)): with texture rgb = a*v/2 and colour = (2*s*tint, s) the result is
    // ground * (1 + a*s*(v*tint - 1)), v = the texture's light factor (below 1 darkens, above lightens).
    static Color BlendColor(Color tint, float strength)
        => new Color(2f * strength * tint.r, 2f * strength * tint.g, 2f * strength * tint.b, strength);

    static Material MakeMaterial(Texture2D tex, Color tint, float strength)
    {
        // Own multiply shader: URP Unlit fog lightens the ground to white in a multiply blend (heavy fog bug).
        // The asset keeps the shader and its instancing variants in a player build (Resources/Fx/TyreTrackMul.mat).
        var template = Resources.Load<Material>("Fx/TyreTrackMul");
        var shader = template != null ? template.shader : Shader.Find("Truck/TyreTrackMul");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var m = template != null && template.shader == shader ? new Material(template) { name = "TyreTrack" } : new Material(shader) { enableInstancing = true, name = "TyreTrack" };
        var color = BlendColor(tint, strength);
        // SetVector, not SetColor: SetColor converts to linear and would break the multiply maths (marks came out pitch black).
        if (m.HasProperty("_BaseColor")) m.SetVector("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetVector("_Color", color);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.DstColor);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha"))
            {
                m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.Zero);
                m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            }
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
        return m;
    }

    // Soft edges across, a tread pattern along, faded ends so consecutive pieces blend. 'relief': a dark groove between
    // two lighter raised edges (colour carries the shading); otherwise one flat dark strip.
    static Texture2D MakeTexture(bool relief)
    {
        const int w = 32, h = 64;
        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
            float across = Mathf.Clamp01(Mathf.Min(u, 1f - u) / 0.22f);
            across = across * across * (3f - 2f * across);
            float ends = Mathf.Clamp01(Mathf.Min(v, 1f - v) / 0.1f);
            float tread = (y / 4) % 2 == 0 ? 1f : 0.72f;
            if (x < 3 || x >= w - 3) tread = 1f;
            // Stored for the multiply blend: rgb = alpha * light factor / 2 (see BlendColor).
            if (!relief)
            {
                float a = across * ends * tread;
                const float rubber = 0.3f;   // a skid / dust trace on asphalt: the road under it at 30 %
                pixels[y * w + x] = new Color(a * rubber * 0.5f, a * rubber * 0.5f, a * rubber * 0.5f, a);
                continue;
            }
            float t = Mathf.Abs(u - 0.5f) * 2f;   // 0 centre, 1 outer edge
            float groove = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.35f) / 0.3f));
            float berm = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.45f) / 0.2f)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.75f) / 0.25f)));
            float depth = groove * ((y / 4) % 2 == 0 ? 1f : 0.65f);   // tread blocks press deeper than the gaps
            float shade = Mathf.Lerp(1f, 0.62f, depth);   // pressed soil / grass is only a little darker than its surroundings
            float light = Mathf.Lerp(1.12f, shade, Mathf.Clamp01(groove * 1.6f));   // raised edges catch a bit more light
            float alpha = Mathf.Clamp01(groove * 0.7f + berm * 0.45f) * ends;
            float c = alpha * light * 0.5f;
            pixels[y * w + x] = new Color(c, c, c, alpha);
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true) {   // linear: the values are blend factors, not colours
             wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    // A piece of track from 'from' to 'to' (both on the ground). Returns true when the piece was
    // used up (the caller moves its starting point), false when the wheel has not rolled far enough yet.
    public bool AddSegment(Vector3 from, Vector3 to, Vector3 normal, Surface surface, bool heavy, float widthMul = 1f)
    {
        if (!Enabled) return false;
        if (noTrack.Count > 0 && (InNoTrack(from) || InNoTrack(to))) return true;
        Vector3 d = Vector3.ProjectOnPlane(to - from, normal);
        float length = d.magnitude;
        if (length < MinSegment) return false;
        if (length > 4f) return true;   // teleport or a long hop: no track across it

        int kind = (surface == Surface.Dirt ? 0 : surface == Surface.Grass ? 1 : surface == Surface.Field ? 2 : 3) * 2 + (heavy ? 1 : 0);
        float width = (heavy ? 0.5f : surface == Surface.Road ? 0.34f : 0.4f) * widthMul;
        Vector3 mid = (from + to) * 0.5f + normal * Lift;
        var rot = Quaternion.LookRotation(d / length, normal);
        var m = Matrix4x4.TRS(mid, rot, new Vector3(width, 1f, length * 1.12f));

        Store(kind, m, mid, Now);
        return true;
    }

    void Store(int kind, Matrix4x4 m, Vector3 mid, float born)
    {
        int cx = Mathf.FloorToInt(mid.x / CellSize), cz = Mathf.FloorToInt(mid.z / CellSize);
        long key = Key(cx, cz);
        if (!cells.TryGetValue(key, out var cell))
        {
            if (total >= MaxQuads) EvictFarthest();
            cell = new Cell { center = new Vector3((cx + 0.5f) * CellSize, mid.y, (cz + 0.5f) * CellSize) };
            cells[key] = cell;
        }
        // New quads join the newest slice while it is young enough; slices stay in birth order.
        var list = cell.slices;
        var slice = list.Count > 0 ? list[list.Count - 1] : null;
        if (slice == null || born - slice.born >= SliceDays || born < slice.born)
        {
            slice = new Slice { born = born };
            list.Add(slice);
        }
        var arr = slice.quads[kind];
        int n = slice.count[kind];
        if (arr == null) slice.quads[kind] = arr = new Matrix4x4[64];
        else if (n == arr.Length) System.Array.Resize(ref slice.quads[kind], n * 2);
        slice.quads[kind][n] = m;
        slice.count[kind] = n + 1;
        total++;
    }

    // ---------- Saving (20 bytes a quad; WorldMarks wraps the stream in gzip) ----------
    // Format 2: -2, slice count, then per slice: born (in-game days), quad count, quads.
    // Format 1 (old saves): quad count, quads; loaded as born now, so they live a full lifetime.

    const int FormatAged = -2;

    public void Write(BinaryWriter w)
    {
        w.Write(FormatAged);
        int sliceCount = 0;
        foreach (var cell in cells.Values) sliceCount += cell.slices.Count;
        w.Write(sliceCount);
        foreach (var cell in cells.Values)
            foreach (var slice in cell.slices)
            {
                w.Write(slice.born);
                w.Write(slice.Total);
                WriteQuads(w, slice);
            }
    }

    static void WriteQuads(BinaryWriter w, Slice slice)
    {
        for (int k = 0; k < Kinds; k++)
            for (int i = 0; i < slice.count[k]; i++)
            {
                var m = slice.quads[k][i];
                Vector3 p = m.GetColumn(3);
                Quaternion r = m.rotation;
                Vector3 n = r * Vector3.up, f = r * Vector3.forward;
                w.Write((byte)k);
                w.Write(p.x); w.Write(p.y); w.Write(p.z);
                w.Write((sbyte)Mathf.RoundToInt(n.x * 127f));
                w.Write((sbyte)Mathf.RoundToInt(n.z * 127f));
                w.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f) / 360f * 65535f));
                w.Write((ushort)Mathf.Min(65535, Mathf.RoundToInt(m.GetColumn(2).magnitude * 100f)));
                w.Write((byte)Mathf.Min(255, Mathf.RoundToInt(m.GetColumn(0).magnitude * 100f)));
            }
    }

    public void Read(BinaryReader r)
    {
        int head = r.ReadInt32();
        if (head == FormatAged)
        {
            int slices = r.ReadInt32();
            for (int s = 0; s < slices; s++)
            {
                float born = r.ReadSingle();
                ReadQuads(r, r.ReadInt32(), born);
            }
        }
        else ReadQuads(r, head, Now);
        Purge();
        Expire();
    }

    // Every record is read so the stream stays aligned for what follows (blood); past MaxQuads they are dropped.
    void ReadQuads(BinaryReader r, int count, float born)
    {
        for (int q = 0; q < count; q++)
        {
            int kind = r.ReadByte();
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float nx = r.ReadSByte() / 127f, nz = r.ReadSByte() / 127f;
            float yaw = r.ReadUInt16() / 65535f * 360f * Mathf.Deg2Rad;
            float length = r.ReadUInt16() / 100f, width = r.ReadByte() / 100f;
            if (kind >= Kinds || total >= MaxQuads) continue;
            var normal = new Vector3(nx, Mathf.Sqrt(Mathf.Max(0.0001f, 1f - nx * nx - nz * nz)), nz).normalized;
            var h = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var f = Vector3.ProjectOnPlane(h, normal);
            if (f.sqrMagnitude < 1e-4f) continue;
            Store(kind, Matrix4x4.TRS(p, Quaternion.LookRotation(f.normalized, normal), new Vector3(width, 1f, length)), p, born);
        }
    }

    // Drops slices older than LifetimeDays (and the cells they leave empty).
    void Expire()
    {
        if (cells.Count == 0) return;
        float oldest = Now - LifetimeDays;
        List<long> empty = null;
        foreach (var pair in cells)
        {
            var list = pair.Value.slices;
            int drop = 0;
            while (drop < list.Count && list[drop].born <= oldest) total -= list[drop++].Total;
            if (drop == 0) continue;
            list.RemoveRange(0, drop);
            if (list.Count == 0) (empty ??= new List<long>()).Add(pair.Key);
        }
        if (empty != null) foreach (long key in empty) cells.Remove(key);
    }

    // Debug/testing: pretends every mark was laid 'days' earlier.
    public static void DebugAge(float days)
    {
        if (Instance == null) return;
        foreach (var cell in Instance.cells.Values)
            foreach (var slice in cell.slices) slice.born -= days;
        Instance.Expire();
    }

    void EvictFarthest()
    {
        var cam = Camera.main;
        Vector3 at = cam != null ? cam.transform.position : Vector3.zero;
        long worst = 0;
        float far = -1f;
        foreach (var pair in cells)
        {
            float d = (pair.Value.center - at).sqrMagnitude;
            if (d > far)
            {
                far = d;
                worst = pair.Key;
            }
        }
        if (far < 0f) return;
        total -= cells[worst].Total;
        cells.Remove(worst);
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextExpire)
        {
            nextExpire = Time.unscaledTime + ExpireCheck;
            Expire();
        }
        var cam = Camera.main;
        if (cam == null || quad == null || total == 0) return;
        Vector3 at = cam.transform.position;
        float now = Now;
        float reach = DrawRadius + CellSize * 0.75f;
        foreach (var cell in cells.Values)
        {
            Vector3 off = cell.center - at;
            off.y = 0f;
            if (off.sqrMagnitude > reach * reach) continue;
            foreach (var slice in cell.slices)
            {
                float fade = Mathf.Clamp01((LifetimeDays - (now - slice.born)) / Mathf.Max(0.001f, FadeDays));
                if (fade <= 0f) continue;
                for (int k = 0; k < Kinds; k++)
                {
                    int count = slice.count[k];
                    if (count == 0) continue;
                    var rp = new RenderParams(materials[k])
                    {
                        shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                        receiveShadows = false,
                        worldBounds = bounds,
                    };
                    if (fade < 1f)
                    {
                        // The block is copied when the draw is queued, so one is reused for every slice.
                        // Multiply blend: scaling rgb and alpha together fades the mark out (no night shading needed).
                        var c = colors[k] * fade;
                        fadeProps.SetVector(BaseColorId, c);
                        fadeProps.SetVector(ColorId, c);
                        rp.matProps = fadeProps;
                    }
                    for (int start = 0; start < count; start += Batch)
                        Graphics.RenderMeshInstanced(rp, quad, 0, slice.quads[k], Mathf.Min(Batch, count - start), start);
                }
            }
        }
    }
}
