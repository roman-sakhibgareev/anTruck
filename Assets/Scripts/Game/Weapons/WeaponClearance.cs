using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Geometry check of a weapon on a mount: turns the weapon through 360° (yawStep) and, for
// every heading, lowers the barrel from level down to the weapon's minElevation until its box
// touches the truck. The result is the per-heading depression limit (the barrel is lifted when
// it swings over the cab) plus a report: is the barrel clear everywhere at level aim, does the
// base clear the truck, and how big the ground dead zone next to the truck is.
// Everything is computed in truck-local space against the truck's box colliders.
public static class WeaponClearance
{
    public struct Obb
    {
        public Vector3 center;
        public Vector3 half;
        public Quaternion rotation;

        public Obb(Vector3 center, Vector3 half, Quaternion rotation)
        {
            this.center = center;
            this.half = half;
            this.rotation = rotation;
        }

        public Obb Transformed(Vector3 position, Quaternion rotation) =>
            new Obb(position + rotation * center, half, rotation * this.rotation);
    }

    public class Setup
    {
        public List<Obb> truckBoxes = new List<Obb>();   // truck-local
        public Obb hull;                                  // truck-local, for the dead zone
        public Vector3 mountPosition;                     // truck-local
        public Quaternion mountRotation = Quaternion.identity;
        public float spacerHeight;
        public float barrelAxisHeight;
        public Obb barrel;                                // pitch-pivot-local (barrel + receiver)
        public Obb weaponBase;                            // weapon-root-local (rotating base), fallback
        public Vector3[] baseProfile;                     // swept base: (bottom, top, radius) bands
        public float minElevation = -30f;
        public float cabRoofHeight;                       // truck-local Y of the cab roof
        public float margin = 0.12f;                      // gap kept to the truck (pods skimming the cab roof read as touching it)
    }

    public class Result
    {
        public float yawStep;
        public float[] minElevation;       // per heading (index * yawStep, 0 = truck forward)
        public bool barrelClearAtLevel;    // 360° at 0° elevation without touching the truck
        public bool baseClear;             // rotating base never touches the truck
        public float pivotHeight;          // barrel axis above the truck origin (ground)
        public bool readmeRuleOk;          // axis >= cab roof + 0.35 (README)
        public float deadZoneMax;          // metres beyond the hull where an ant can't be hit
        public float deadZoneFront, deadZoneSide, deadZoneRear;
        public float lowestLimitOverCab;   // shallowest depression limit (worst heading)

        // Conservative (highest) depression limit around a heading.
        public float MinElevationAt(float yaw)
        {
            if (minElevation == null || minElevation.Length == 0) return -90f;
            float f = Mathf.Repeat(yaw, 360f) / yawStep;
            int i = Mathf.FloorToInt(f) % minElevation.Length;
            int j = (i + 1) % minElevation.Length;
            return Mathf.Max(minElevation[i], minElevation[j]);
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append($"axis {pivotHeight:0.00} m, README rule {(readmeRuleOk ? "ok" : "FAIL")}, ");
            sb.Append($"360° level {(barrelClearAtLevel ? "clear" : "HITS TRUCK")}, base {(baseClear ? "clear" : "HITS TRUCK")}, ");
            sb.Append($"max depression over cab {lowestLimitOverCab:0.#}°, ");
            sb.Append($"dead zone front {deadZoneFront:0.0} / side {deadZoneSide:0.0} / rear {deadZoneRear:0.0} m");
            return sb.ToString();
        }
    }

    // Ant body the dead-zone estimate aims at (AntManager: 1.8 m cube, centre 0.9 m up).
    const float TargetHeight = 0.9f;
    const float TargetRadius = 0.9f;
    const float ProjectileRadius = 0.15f;

    public static Result Analyze(Setup s, float yawStep = 2.5f, float elevationStep = 0.5f)
    {
        int steps = Mathf.RoundToInt(360f / yawStep);
        var r = new Result { yawStep = yawStep, minElevation = new float[steps] };
        var boxes = new List<Obb>(s.truckBoxes.Count);
        foreach (var b in s.truckBoxes) boxes.Add(new Obb(b.center, b.half + Vector3.one * s.margin, b.rotation));

        Vector3 up = s.mountRotation * Vector3.up;
        Vector3 weaponRoot = s.mountPosition + up * s.spacerHeight;
        Vector3 pivot = weaponRoot + up * s.barrelAxisHeight;
        r.pivotHeight = pivot.y;
        r.readmeRuleOk = pivot.y >= s.cabRoofHeight + 0.35f - 0.001f;
        r.barrelClearAtLevel = true;
        r.baseClear = true;
        r.lowestLimitOverCab = s.minElevation;

        if (s.baseProfile != null && s.baseProfile.Length > 0)
            r.baseClear = !SweptBaseHits(s, boxes, weaponRoot);

        for (int i = 0; i < steps; i++)
        {
            float yaw = i * yawStep;
            Quaternion yawRot = s.mountRotation * Quaternion.Euler(0f, yaw, 0f);

            if ((s.baseProfile == null || s.baseProfile.Length == 0) && Hits(s.weaponBase.Transformed(weaponRoot, yawRot), boxes))
                r.baseClear = false;

            bool levelHit = HitsAt(s, boxes, pivot, yawRot, 0f);
            if (levelHit) r.barrelClearAtLevel = false;

            float limit;
            if (levelHit)
            {
                // Blocked at level: lowest clear elevation above it.
                limit = 0f;
                while (limit < 60f && HitsAt(s, boxes, pivot, yawRot, limit)) limit += elevationStep;
            }
            else
            {
                limit = 0f;
                while (limit - elevationStep >= s.minElevation && !HitsAt(s, boxes, pivot, yawRot, limit - elevationStep))
                    limit -= elevationStep;
            }
            r.minElevation[i] = limit;
            r.lowestLimitOverCab = Mathf.Max(r.lowestLimitOverCab, limit);
        }

        ComputeDeadZone(s, r, pivot);
        return r;
    }

    // The rotating base sweeps a stack of vertical cylinders; each is tested against every box
    // (taken as axis-aligned in the mount frame).
    static bool SweptBaseHits(Setup s, List<Obb> boxes, Vector3 weaponRoot)
    {
        Quaternion toMount = Quaternion.Inverse(s.mountRotation);
        foreach (var box in boxes)
        {
            Vector3 c = toMount * (box.center - weaponRoot);
            Quaternion rot = toMount * box.rotation;
            Vector3 ax = rot * new Vector3(box.half.x, 0f, 0f), ay = rot * new Vector3(0f, box.half.y, 0f), az = rot * new Vector3(0f, 0f, box.half.z);
            Vector3 ext = new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
            Vector3 min = c - ext, max = c + ext;
            float dx = Mathf.Max(min.x, Mathf.Min(0f, max.x));
            float dz = Mathf.Max(min.z, Mathf.Min(0f, max.z));
            float axisDistance = Mathf.Sqrt(dx * dx + dz * dz);
            foreach (var band in s.baseProfile)
                if (band.y > min.y && band.x < max.y && axisDistance < band.z) return true;
        }
        return false;
    }

    // Bands of 'step' metres: for each, the largest distance of a vertex from the yaw axis.
    public static Vector3[] SweptProfile(Mesh mesh, Matrix4x4 meshToRoot, float step = 0.1f)
    {
        var vertices = mesh.vertices;
        if (vertices.Length == 0) return new Vector3[0];
        float minY = float.MaxValue, maxY = float.MinValue;
        var points = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            points[i] = meshToRoot.MultiplyPoint3x4(vertices[i]);
            minY = Mathf.Min(minY, points[i].y);
            maxY = Mathf.Max(maxY, points[i].y);
        }
        int count = Mathf.Max(1, Mathf.CeilToInt((maxY - minY) / step));
        var radius = new float[count];
        foreach (var p in points)
        {
            int k = Mathf.Clamp(Mathf.FloorToInt((p.y - minY) / step), 0, count - 1);
            radius[k] = Mathf.Max(radius[k], new Vector2(p.x, p.z).magnitude);
        }
        var bands = new List<Vector3>();
        for (int k = 0; k < count; k++)
            if (radius[k] > 0f) bands.Add(new Vector3(minY + k * step, minY + (k + 1) * step, radius[k]));
        return bands.ToArray();
    }

    // Line of fire checked past the muzzle: a short launcher clears the cab with its body yet would still shoot into it.
    const float FireLaneLength = 10f;
    const float FireLaneHalf = 0.1f;

    static bool HitsAt(Setup s, List<Obb> boxes, Vector3 pivot, Quaternion yawRot, float elevation)
    {
        Quaternion rot = yawRot * Quaternion.Euler(-elevation, 0f, 0f);
        if (Hits(s.barrel.Transformed(pivot, rot), boxes)) return true;
        float front = s.barrel.center.z + s.barrel.half.z;
        var lane = new Obb(new Vector3(0f, 0f, front + FireLaneLength * 0.5f), new Vector3(FireLaneHalf, FireLaneHalf, FireLaneLength * 0.5f), Quaternion.identity);
        return Hits(lane.Transformed(pivot, rot), boxes);
    }

    static bool Hits(Obb obb, List<Obb> boxes)
    {
        for (int i = 0; i < boxes.Count; i++)
            if (Intersects(obb, boxes[i])) return true;
        return false;
    }

    // Per heading: how far beyond the hull the barrel, at its depression limit, still passes
    // above an ant standing on flat ground (the projectile flies from the pivot along the barrel).
    static void ComputeDeadZone(Setup s, Result r, Vector3 pivot)
    {
        float front = 0f, side = 0f, rear = 0f;
        for (int i = 0; i < r.minElevation.Length; i++)
        {
            float yaw = i * r.yawStep;
            float e = r.minElevation[i];
            float dead;
            float h = pivot.y - TargetHeight;
            float reach = TargetRadius + ProjectileRadius;
            if (e >= 0f) dead = float.PositiveInfinity;
            else
            {
                float rad = -e * Mathf.Deg2Rad;
                dead = Mathf.Max(0f, (h - reach / Mathf.Cos(rad)) / Mathf.Tan(rad));
            }

            Vector3 dir = s.mountRotation * Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            dir.y = 0f;
            dir.Normalize();
            float exit = HullExit(s.hull, new Vector3(pivot.x, s.hull.center.y, pivot.z), dir);
            float beyond = float.IsInfinity(dead) ? 99f : Mathf.Max(0f, dead - exit);

            float a = Mathf.Abs(Mathf.DeltaAngle(0f, yaw));
            if (a <= 30f) front = Mathf.Max(front, beyond);
            else if (a >= 150f) rear = Mathf.Max(rear, beyond);
            else side = Mathf.Max(side, beyond);
        }
        r.deadZoneFront = front;
        r.deadZoneSide = side;
        r.deadZoneRear = rear;
        r.deadZoneMax = Mathf.Max(front, Mathf.Max(side, rear));
    }

    // Distance from a point inside the (axis-aligned, truck-local) hull to its boundary along dir.
    static float HullExit(Obb hull, Vector3 from, Vector3 dir)
    {
        Vector3 min = hull.center - hull.half, max = hull.center + hull.half;
        float t = float.PositiveInfinity;
        for (int k = 0; k < 3; k += 2)
        {
            float d = dir[k];
            if (Mathf.Abs(d) < 1e-5f) continue;
            float bound = d > 0f ? max[k] : min[k];
            t = Mathf.Min(t, (bound - from[k]) / d);
        }
        return Mathf.Max(0f, t);
    }

    // Separating axis test for two oriented boxes.
    public static bool Intersects(Obb a, Obb b)
    {
        Vector3 a0 = a.rotation * Vector3.right, a1 = a.rotation * Vector3.up, a2 = a.rotation * Vector3.forward;
        Vector3 b0 = b.rotation * Vector3.right, b1 = b.rotation * Vector3.up, b2 = b.rotation * Vector3.forward;
        Vector3 t = b.center - a.center;
        var axesA = new[] { a0, a1, a2 };
        var axesB = new[] { b0, b1, b2 };

        bool Separated(Vector3 axis)
        {
            if (axis.sqrMagnitude < 1e-8f) return false;
            float ra = a.half.x * Mathf.Abs(Vector3.Dot(a0, axis)) + a.half.y * Mathf.Abs(Vector3.Dot(a1, axis)) + a.half.z * Mathf.Abs(Vector3.Dot(a2, axis));
            float rb = b.half.x * Mathf.Abs(Vector3.Dot(b0, axis)) + b.half.y * Mathf.Abs(Vector3.Dot(b1, axis)) + b.half.z * Mathf.Abs(Vector3.Dot(b2, axis));
            return Mathf.Abs(Vector3.Dot(t, axis)) > ra + rb;
        }

        for (int i = 0; i < 3; i++)
        {
            if (Separated(axesA[i]) || Separated(axesB[i])) return false;
        }
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                if (Separated(Vector3.Cross(axesA[i], axesB[j]))) return false;
        return true;
    }

    // ---------- Setup helpers ----------

    public static Obb BoxOf(BoxCollider box, Transform truck)
    {
        Transform t = box.transform;
        Vector3 center = truck.InverseTransformPoint(t.TransformPoint(box.center));
        Quaternion rot = Quaternion.Inverse(truck.rotation) * t.rotation;
        return new Obb(center, Vector3.Scale(box.size, t.lossyScale) * 0.5f, rot);
    }

    public static Obb MeshBox(Transform node)
    {
        var mf = node != null ? node.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null) return new Obb(Vector3.zero, Vector3.zero, Quaternion.identity);
        Bounds b = mf.sharedMesh.bounds;
        return new Obb(b.center, b.extents, Quaternion.identity);
    }
}
