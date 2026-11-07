using System.Collections.Generic;
using UnityEngine;

// Vertex dents on the truck body (TRUCK_DAMAGE.md): every hit pushes the nearby vertices of the body
// meshes inward with a falloff and a per-vertex cap. Visual only; colliders and driving are untouched.
// Works on per-truck mesh copies, so the shared FBX meshes stay clean; Repair() restores them.
public class TruckDent : MonoBehaviour
{
    [Tooltip("Dent radius (m) at full strength.")]
    public float radius = 0.9f;
    [Tooltip("Push per point of damage dealt (m).")]
    public float metersPerDamage = 0.035f;
    [Tooltip("Largest total push of one vertex (m).")]
    public float maxDent = 0.5f;
    [Tooltip("Random crumple on top of the smooth dent (share of the push).")]
    [Range(0f, 1f)] public float crumple = 0.35f;

    class Body
    {
        public MeshFilter filter;
        public Mesh original;
        public Mesh copy;
        public Vector3[] rest;
        public Vector3[] now;
        public bool[] hidden;   // vertices of torn-off parts (TruckParts): collapsed, never dented or mended
    }

    readonly List<Body> bodies = new List<Body>();
    TruckEntity truck;
    TruckDamage damage;

    void Start()
    {
        truck = GetComponent<TruckEntity>();
        damage = GetComponent<TruckDamage>();
        if (truck == null || damage == null) { enabled = false; return; }
        damage.Hit += OnHit;
        damage.Repaired += Repair;
        damage.Mending += Mend;
    }

    bool mendDirty;
    float nextMendApply;

    // Hangar repair: every vertex eases back towards its rest shape (keep = share of the dent left).
    void Mend(float keep)
    {
        foreach (var b in bodies)
            for (int i = 0; i < b.now.Length; i++)
            {
                if (b.hidden != null && b.hidden[i]) continue;
                b.now[i] = b.rest[i] + (b.now[i] - b.rest[i]) * keep;
            }
        mendDirty = bodies.Count > 0;
    }

    void Update()
    {
        if (!mendDirty || Time.time < nextMendApply) return;
        nextMendApply = Time.time + 0.1f;
        mendDirty = false;
        foreach (var b in bodies)
        {
            if (b.filter == null || b.copy == null) continue;
            b.copy.vertices = b.now;
            b.copy.RecalculateNormals();
            b.copy.RecalculateBounds();
        }
    }

    void OnDestroy()
    {
        if (damage != null) { damage.Hit -= OnHit; damage.Repaired -= Repair; damage.Mending -= Mend; }
        foreach (var b in bodies) if (b.copy != null) Destroy(b.copy);
    }

    static bool IsBodyPart(MeshFilter mf)
    {
        if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) return false;
        if (mf.GetComponentInParent<UpgradePiece>() != null) return false;
        string n = mf.name.ToLowerInvariant();
        if (n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre") || n.Contains("rim") || n.Contains("track")) return false;
        // Tank tracks (procedural units, tier 6 part or crawler chassis) never deform: they move and are built from many pieces.
        for (var t = mf.transform; t != null; t = t.parent)
        {
            if (t.name.StartsWith("TrackUnit") || t.name.StartsWith("TirePlaceholder")) return false;
            if (t.GetComponent<TruckEntity>() != null) break;
        }
        var mr = mf.GetComponent<MeshRenderer>();
        if (mr == null || !mr.enabled) return false;
        Vector3 s = mr.bounds.size;
        return Mathf.Max(s.x, s.y, s.z) > 0.6f;
    }

    // Finds the body meshes of the active chassis model (variants are switched, so look each time).
    public void Collect()
    {
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.gameObject.activeInHierarchy || !IsBodyPart(mf) || Find(mf) != null) continue;
            var b = new Body { filter = mf, original = mf.sharedMesh };
            b.copy = Instantiate(mf.sharedMesh);
            b.copy.name = mf.sharedMesh.name + " (dented)";
            b.copy.MarkDynamic();
            b.rest = b.copy.vertices;
            b.now = (Vector3[])b.rest.Clone();
            bodies.Add(b);
        }
    }

    // Undented vertex positions of a body mesh (mesh space), or null if the filter is not a dent body.
    public Vector3[] RestVertices(MeshFilter mf)
    {
        var b = Find(mf);
        return b != null ? b.rest : null;
    }

    public IEnumerable<MeshFilter> BodyFilters()
    {
        foreach (var b in bodies) if (b.filter != null) yield return b.filter;
    }

    // A torn-off part (TruckParts): its vertices collapse to 'centre' (mesh space) so the triangles vanish and stay gone.
    public void Hide(MeshFilter mf, IList<int> verts, Vector3 centre)
    {
        var b = Find(mf);
        if (b == null) return;
        if (b.hidden == null) b.hidden = new bool[b.now.Length];
        foreach (int i in verts) { b.hidden[i] = true; b.now[i] = centre; b.rest[i] = centre; }
        b.copy.vertices = b.now;
        b.copy.RecalculateNormals();
        b.copy.RecalculateBounds();
        mf.sharedMesh = b.copy;
    }

    Body Find(MeshFilter mf)
    {
        foreach (var b in bodies) if (b.filter == mf) return b;
        return null;
    }

    void OnHit(TruckDamage.Zone zone, Vector3 worldPoint, float dmg)
    {
        if (dmg < 1f) return;
        Collect();
        Vector3 hullCentre = transform.TransformPoint(truck.hullCenter);
        float push = Mathf.Min(dmg * metersPerDamage, maxDent);
        foreach (var b in bodies)
        {
            if (b.filter == null) continue;
            Transform tf = b.filter.transform;
            Vector3 localPoint = tf.InverseTransformPoint(worldPoint);
            // Dent direction: towards the middle of the truck, in this mesh's space.
            Vector3 inward = tf.InverseTransformDirection((hullCentre - worldPoint).normalized);
            float scale = Mathf.Max(0.0001f, tf.lossyScale.x);
            float r = radius / scale;
            float r2 = r * r;
            bool changed = false;
            for (int i = 0; i < b.now.Length; i++)
            {
                if (b.hidden != null && b.hidden[i]) continue;
                float d2 = (b.now[i] - localPoint).sqrMagnitude;
                if (d2 > r2) continue;
                float falloff = 1f - Mathf.Sqrt(d2) / r;
                falloff *= falloff;
                float noise = 1f + (Mathf.PerlinNoise(b.rest[i].x * 7f, b.rest[i].z * 7f + b.rest[i].y * 5f) - 0.5f) * 2f * crumple;
                Vector3 v = b.now[i] + inward * (push * falloff * noise / scale);
                // Cap the total displacement from the rest shape.
                Vector3 off = v - b.rest[i];
                float cap = maxDent / scale;
                if (off.sqrMagnitude > cap * cap) v = b.rest[i] + off.normalized * cap;
                b.now[i] = v;
                changed = true;
            }
            if (!changed) continue;
            b.copy.vertices = b.now;
            b.copy.RecalculateNormals();
            b.copy.RecalculateBounds();
            b.filter.sharedMesh = b.copy;
        }
    }

    void Repair()
    {
        mendDirty = false;
        foreach (var b in bodies)
        {
            if (b.filter != null) b.filter.sharedMesh = b.original;
            if (b.copy != null) Destroy(b.copy);
        }
        bodies.Clear();
    }
}
