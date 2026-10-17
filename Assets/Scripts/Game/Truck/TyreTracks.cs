using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Tyre marks on the ground (dirt, grass, fields: dark ruts; road: a faint, lighter trace) that stay for good. Every mark is one flat
// quad laid on the terrain, kept as a matrix in 64 m map cells and drawn with GPU instancing —
// no GameObjects, no colliders, nothing per frame but the draw calls of the cells near the camera.
// Memory is the only cost: 64 bytes per quad (about 8 quads per metre of four-wheel driving), and
// when the total passes MaxQuads the cell farthest from the camera is forgotten.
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

    class Cell
    {
        public Matrix4x4[][] quads = new Matrix4x4[Kinds][];
        public int[] count = new int[Kinds];
        public Vector3 center;
        public int Total { get { int n = 0; foreach (int c in count) n += c; return n; } }
    }

    readonly Dictionary<long, Cell> cells = new Dictionary<long, Cell>();
    int total;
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
            for (int k = 0; k < Kinds; k++)
            {
                var arr = cell.quads[k];
                int n = cell.count[k], w = 0;
                for (int i = 0; i < n; i++)
                {
                    if (InNoTrack(arr[i].GetColumn(3))) { total--; continue; }
                    arr[w++] = arr[i];
                }
                cell.count[k] = w;
            }
            if (cell.Total == 0) empty.Add(pair.Key);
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

        var tex = MakeTexture();
        var dirt = new Color(0.17f, 0.11f, 0.07f);
        var grass = new Color(0.2f, 0.2f, 0.09f);
        var field = new Color(0.3f, 0.22f, 0.07f);
        materials[0] = MakeMaterial(tex, dirt, 0.6f);
        materials[1] = MakeMaterial(tex, dirt, 0.9f);
        materials[2] = MakeMaterial(tex, grass, 0.5f);
        materials[3] = MakeMaterial(tex, grass, 0.8f);
        materials[4] = MakeMaterial(tex, field, 0.5f);
        materials[5] = MakeMaterial(tex, field, 0.8f);
        // Road: faint dust / rubber, a skid shows darker.
        var road = new Color(0.1f, 0.1f, 0.1f);
        materials[6] = MakeMaterial(tex, road, 0.16f);
        materials[7] = MakeMaterial(tex, road, 0.5f);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    static Material MakeMaterial(Texture2D tex, Color color, float alpha)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader) { enableInstancing = true, name = "TyreTrack" };
        color.a = alpha;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
        if (m.HasProperty("_Surface"))
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        }
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
        return m;
    }

    // Soft edges across, a tread pattern along, faded ends so consecutive pieces blend.
    static Texture2D MakeTexture()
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
            float a = across * ends * tread;
            pixels[y * w + x] = new Color(1f, 1f, 1f, a);
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

    // A piece of track from 'from' to 'to' (both on the ground). Returns true when the piece was
    // used up (the caller moves its starting point), false when the wheel has not rolled far enough yet.
    public bool AddSegment(Vector3 from, Vector3 to, Vector3 normal, Surface surface, bool heavy)
    {
        if (!Enabled) return false;
        if (noTrack.Count > 0 && (InNoTrack(from) || InNoTrack(to))) return true;
        Vector3 d = Vector3.ProjectOnPlane(to - from, normal);
        float length = d.magnitude;
        if (length < MinSegment) return false;
        if (length > 4f) return true;   // teleport or a long hop: no track across it

        int kind = (surface == Surface.Dirt ? 0 : surface == Surface.Grass ? 1 : surface == Surface.Field ? 2 : 3) * 2 + (heavy ? 1 : 0);
        float width = heavy ? 0.5f : surface == Surface.Road ? 0.34f : 0.4f;
        Vector3 mid = (from + to) * 0.5f + normal * Lift;
        var rot = Quaternion.LookRotation(d / length, normal);
        var m = Matrix4x4.TRS(mid, rot, new Vector3(width, 1f, length * 1.12f));

        Store(kind, m, mid);
        return true;
    }

    void Store(int kind, Matrix4x4 m, Vector3 mid)
    {
        int cx = Mathf.FloorToInt(mid.x / CellSize), cz = Mathf.FloorToInt(mid.z / CellSize);
        long key = Key(cx, cz);
        if (!cells.TryGetValue(key, out var cell))
        {
            if (total >= MaxQuads) EvictFarthest();
            cell = new Cell { center = new Vector3((cx + 0.5f) * CellSize, mid.y, (cz + 0.5f) * CellSize) };
            cells[key] = cell;
        }
        var arr = cell.quads[kind];
        int n = cell.count[kind];
        if (arr == null) cell.quads[kind] = arr = new Matrix4x4[64];
        else if (n == arr.Length) System.Array.Resize(ref cell.quads[kind], n * 2);
        cell.quads[kind][n] = m;
        cell.count[kind] = n + 1;
        total++;
    }

    // ---------- Saving (20 bytes a quad; WorldMarks wraps the stream in gzip) ----------

    public void Write(BinaryWriter w)
    {
        w.Write(total);
        foreach (var cell in cells.Values)
            for (int k = 0; k < Kinds; k++)
                for (int i = 0; i < cell.count[k]; i++)
                {
                    var m = cell.quads[k][i];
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
        int count = Mathf.Min(r.ReadInt32(), MaxQuads);
        for (int q = 0; q < count; q++)
        {
            int kind = r.ReadByte();
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            float nx = r.ReadSByte() / 127f, nz = r.ReadSByte() / 127f;
            float yaw = r.ReadUInt16() / 65535f * 360f * Mathf.Deg2Rad;
            float length = r.ReadUInt16() / 100f, width = r.ReadByte() / 100f;
            if (kind >= Kinds) continue;
            var normal = new Vector3(nx, Mathf.Sqrt(Mathf.Max(0.0001f, 1f - nx * nx - nz * nz)), nz).normalized;
            var h = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            var f = Vector3.ProjectOnPlane(h, normal);
            if (f.sqrMagnitude < 1e-4f) continue;
            Store(kind, Matrix4x4.TRS(p, Quaternion.LookRotation(f.normalized, normal), new Vector3(width, 1f, length)), p);
        }
        Purge();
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
        var cam = Camera.main;
        if (cam == null || quad == null || total == 0) return;
        Vector3 at = cam.transform.position;
        float reach = DrawRadius + CellSize * 0.75f;
        foreach (var cell in cells.Values)
        {
            Vector3 off = cell.center - at;
            off.y = 0f;
            if (off.sqrMagnitude > reach * reach) continue;
            for (int k = 0; k < Kinds; k++)
            {
                int count = cell.count[k];
                if (count == 0) continue;
                var rp = new RenderParams(materials[k])
                {
                    shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                    receiveShadows = false,
                    worldBounds = bounds,
                };
                for (int start = 0; start < count; start += Batch)
                    Graphics.RenderMeshInstanced(rp, quad, 0, cell.quads[k], Mathf.Min(Batch, count - start), start);
            }
        }
    }
}
