using System.Collections.Generic;
using UnityEngine;

// Debug drawing (F1 → "Показать наводку") for every mounted weapon: the mount point axes, the
// barrel line and spread cone out to the weapon's range, the lowest allowed barrel line at the
// current heading (cyan) and the line to the aim point (red) while there is a target.
public class WeaponDebugView : MonoBehaviour
{
    public Material lineMaterial;
    public int ringSegments = 24;

    static readonly Color Barrel = new Color(1f, 1f, 1f, 0.9f);
    static readonly Color Cone = new Color(1f, 0.85f, 0.2f, 0.9f);
    static readonly Color Limit = new Color(0.2f, 0.9f, 1f, 0.9f);
    static readonly Color Aim = new Color(1f, 0.25f, 0.2f, 0.9f);

    class Lines
    {
        public GameObject root;
        public LineRenderer barrel, ring, limit, aim, mountX, mountY, mountZ;
        public LineRenderer[] edges = new LineRenderer[4];
    }

    readonly Dictionary<WeaponController, Lines> views = new Dictionary<WeaponController, Lines>();
    readonly List<WeaponController> stale = new List<WeaponController>();
    readonly List<WeaponController> seen = new List<WeaponController>();
    Vector3[] ringPoints;

    void LateUpdate()
    {
        bool on = DebugOptions.ShowWeaponDebug;
        seen.Clear();
        if (on)
        {
            foreach (var truck in TruckEntity.All)
            {
                if (!truck.IsAlive || truck.Weapons == null) continue;
                for (int m = 0; m < truck.Weapons.MountCount; m++)
                {
                    var slot = truck.Weapons.GetSlot(m);
                    if (slot.controller == null) continue;
                    seen.Add(slot.controller);
                    Draw(slot.controller, truck.Weapons.mounts[m]);
                }
            }
        }

        stale.Clear();
        foreach (var pair in views)
            if (!seen.Contains(pair.Key)) stale.Add(pair.Key);
        foreach (var c in stale)
        {
            Destroy(views[c].root);
            views.Remove(c);
        }
    }

    void Draw(WeaponController c, Transform mount)
    {
        if (!views.TryGetValue(c, out var v))
        {
            v = Create();
            views[c] = v;
        }

        float range = c.Stats.Range;
        Vector3 pivot = c.pitchPivot.position;
        Vector3 forward = c.pitchPivot.forward;
        Vector3 muzzle = c.muzzles.Length > 0 ? c.muzzles[0].position : pivot;
        float half = c.Stats.Spread * 0.5f * Mathf.Deg2Rad;
        float radius = Mathf.Tan(half) * range;
        Vector3 end = muzzle + forward * range;
        Vector3 right = c.pitchPivot.right, up = c.pitchPivot.up;

        Set(v.barrel, muzzle, end);
        Vector3[] dirs = { right, -right, up, -up };
        for (int i = 0; i < 4; i++) Set(v.edges[i], muzzle, end + dirs[i] * radius);

        if (ringPoints == null || ringPoints.Length != ringSegments) ringPoints = new Vector3[ringSegments];
        for (int i = 0; i < ringSegments; i++)
        {
            float a = i * Mathf.PI * 2f / ringSegments;
            ringPoints[i] = end + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
        }
        v.ring.positionCount = ringSegments;
        v.ring.SetPositions(ringPoints);

        // Lowest barrel line allowed at the current heading.
        float minElevation = c.MinElevationAt != null ? Mathf.Max(c.weapon.minElevation, c.MinElevationAt(c.Yaw)) : c.weapon.minElevation;
        Vector3 limitDir = c.yawPivot.rotation * Quaternion.Euler(-minElevation, 0f, 0f) * Vector3.forward;
        Set(v.limit, pivot, pivot + limitDir * Mathf.Min(range, 12f));

        v.aim.enabled = c.HasTarget;
        if (c.HasTarget) Set(v.aim, pivot, c.AimPoint);

        Vector3 m = mount.position;
        Set(v.mountX, m, m + mount.right * 0.8f);
        Set(v.mountY, m, m + mount.up * 0.8f);
        Set(v.mountZ, m, m + mount.forward * 0.8f);
    }

    Lines Create()
    {
        var v = new Lines { root = new GameObject("WeaponDebug") };
        v.root.transform.SetParent(transform, false);
        v.barrel = Line(v.root, Barrel, 0.04f);
        for (int i = 0; i < 4; i++) v.edges[i] = Line(v.root, Cone, 0.03f);
        v.ring = Line(v.root, Cone, 0.03f);
        v.ring.loop = true;
        v.limit = Line(v.root, Limit, 0.05f);
        v.aim = Line(v.root, Aim, 0.04f);
        v.mountX = Line(v.root, Color.red, 0.06f);
        v.mountY = Line(v.root, Color.green, 0.06f);
        v.mountZ = Line(v.root, Color.blue, 0.06f);
        return v;
    }

    LineRenderer Line(GameObject parent, Color color, float width)
    {
        var go = new GameObject("Line", typeof(LineRenderer));
        go.transform.SetParent(parent.transform, false);
        var lr = go.GetComponent<LineRenderer>();
        lr.sharedMaterial = lineMaterial;
        lr.useWorldSpace = true;
        lr.widthMultiplier = width;
        lr.startColor = lr.endColor = color;
        lr.positionCount = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    static void Set(LineRenderer lr, Vector3 a, Vector3 b)
    {
        lr.positionCount = 2;
        lr.SetPosition(0, a);
        lr.SetPosition(1, b);
    }
}
