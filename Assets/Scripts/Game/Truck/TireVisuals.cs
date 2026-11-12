using System.Collections.Generic;
using UnityEngine;

// Placeholder look of the tire ladder until the Blender TIRE_T* shells arrive (Docs/Blender/TIRES_BRIEF.md):
// tread lugs around every wheel from tier 3, and a chain (cross links + side rings) at tier 5. Parented to
// the wheel pivots the CarController already spins, so it follows rotation and steering for free.
public class TireVisuals : MonoBehaviour
{
    CarController car;
    int tier;
    int signature;
    readonly List<GameObject> built = new List<GameObject>();
    static Material lugMaterial, chainMaterial;
    static Mesh cube;

    int requestedTier, forcedTier;
    float forcedWidth;
    bool forcedHideEndWheels;     // the model has its own sprocket / idler (BMP-2): the procedural end wheels would z-fight with them

    public void SetTier(int value)
    {
        requestedTier = value;
        tier = forcedTier > 0 ? forcedTier : requestedTier;
        signature = 0;
    }

    // Crawler chassis: tracks whatever tire is fitted (0 = no override); width 0 = from the wheel radius.
    public void ForceTier(int value, float trackWidth, bool hideEndWheels = false)
    {
        forcedHideEndWheels = hideEndWheels;
        forcedTier = value;
        forcedWidth = trackWidth;
        tier = forcedTier > 0 ? forcedTier : requestedTier;
        signature = 0;
    }

    void Awake() => car = GetComponent<CarController>();

    void LateUpdate()
    {
        if (car == null) return;
        int sig = tier;
        foreach (var w in Pivots()) sig = sig * 31 + (w.mesh != null ? w.mesh.GetHashCode() : 0);
        if (sig != signature)
        {
            signature = sig;
            Rebuild();
        }
        if (units.Count > 0) AnimateTracks();
    }

    struct Pivot
    {
        public Transform mesh;
        public float radius;
    }

    IEnumerable<Pivot> Pivots()
    {
        yield return new Pivot { mesh = car.frontLeftMesh, radius = car.frontLeft.radius * car.frontLeft.transform.lossyScale.y };
        yield return new Pivot { mesh = car.frontRightMesh, radius = car.frontRight.radius * car.frontRight.transform.lossyScale.y };
        yield return new Pivot { mesh = car.rearLeftMesh, radius = car.rearLeft.radius * car.rearLeft.transform.lossyScale.y };
        yield return new Pivot { mesh = car.rearRightMesh, radius = car.rearRight.radius * car.rearRight.transform.lossyScale.y };
        foreach (var extra in car.extraWheels)
            yield return new Pivot { mesh = extra.mesh, radius = car.rearLeft.radius * car.rearLeft.transform.lossyScale.y };
    }

    void Rebuild()
    {
        foreach (var go in built) if (go != null) Destroy(go);
        built.Clear();
        units.Clear();
        foreach (var r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
        if (tier >= 6)
        {
            BuildTracks();
            return;
        }
        if (tier < 3) return;
        EnsureResources();
        foreach (var p in Pivots())
        {
            if (p.mesh == null) continue;
            var root = new GameObject("TirePlaceholder_T" + tier).transform;
            root.SetParent(p.mesh, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            // Counter the pivot's scale so sizes below are metres.
            var s = p.mesh.lossyScale;
            root.localScale = new Vector3(1f / Mathf.Max(0.001f, s.x), 1f / Mathf.Max(0.001f, s.y), 1f / Mathf.Max(0.001f, s.z));
            built.Add(root.gameObject);
            float r = p.radius;
            float width = r * 0.7f;
            int lugs = tier == 3 ? 14 : tier == 4 ? 18 : 18;
            float lugSize = tier == 3 ? 0.14f : 0.2f;
            if (tier >= 3)
                for (int i = 0; i < lugs; i++)
                    Piece(root, lugMaterial, i * 360f / lugs, r, new Vector3(width, lugSize * r * 0.9f, lugSize * r * 1.2f));
            if (tier >= 5)
            {
                // Cross links over the tread, and a ring on each side.
                for (int i = 0; i < 24; i++)
                    Piece(root, chainMaterial, i * 15f, r * 1.04f, new Vector3(width * 1.1f, 0.03f * r, 0.12f * r));
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 24; i++)
                    {
                        var ring = Piece(root, chainMaterial, i * 15f + 7.5f, r * 1.0f, new Vector3(0.05f * r, 0.08f * r, 0.15f * r));
                        ring.localPosition += new Vector3(side * width * 0.52f, 0f, 0f);
                    }
            }
        }
    }

    // ---------- Tank tracks (tier 6, Docs/Design/TRACKED_WHEELS.md): procedural placeholder ----------
    // One loop per side in the car's local space, sized from the wheel colliders: a stadium path (bottom run on the
    // ground, an arc around the front idler, the top run, an arc around the rear sprocket) carries link boxes that
    // slide along it at the side's ground speed. Road wheels, sprocket, idler and a track guard are static pieces.
    class TrackUnit
    {
        public Transform root;
        public float x;             // local x of the unit centre (sign = side)
        public float zMin, zMax;    // axle line ends
        public float rc;            // belt centre radius
        public float length;        // loop length
        public float phase;         // metres travelled
        public Transform[] links;
        public float linkPitch;
        public Transform[] spun;    // road wheels, return rollers
        public WheelCollider[] cols;// the colliders on this side: the unit follows their real height
        public float lift;          // cleat depth: the belt sits this far above the wheel contact so the cleats touch, not sink
        public float y;
        public float[] spunRadius;
        // Suspension emulation: every road wheel (the first roadZ.Length of 'spun') probes the ground under it and rides
        // up / down by up to 'travel'; the belt's ground run is drawn through the wheels, the arcs blend into the top run.
        public float[] roadZ, roadOff;
        public float travel, rest;  // rest: ground height below the unit root on flat ground (wheel radius + lift)
    }

    readonly RaycastHit[] probeHits = new RaycastHit[8];

    readonly List<TrackUnit> units = new List<TrackUnit>();
    readonly List<Renderer> hidden = new List<Renderer>();
    Rigidbody body;
    static Material trackMaterial, trackWheelMaterial, guardMaterial;
    static Mesh cylinder;

    // Local position of a wheel collider's rest pose (suspension at its target) plus an extra-wheel offset.
    Vector3 RestPose(WheelCollider wc, Vector3 localOffset)
    {
        Vector3 world = wc.transform.TransformPoint(wc.center + Vector3.down * (wc.suspensionDistance * wc.suspensionSpring.targetPosition));
        return transform.InverseTransformPoint(world) + localOffset;
    }

    void BuildTracks()
    {
        EnsureResources();
        if (body == null) body = GetComponent<Rigidbody>();
        var pts = new List<Vector3>();
        float radius = 0f;
        var cols = new[] { car.frontLeft, car.frontRight, car.rearLeft, car.rearRight };
        foreach (var wc in cols)
        {
            if (wc == null) continue;
            pts.Add(RestPose(wc, Vector3.zero));
            radius = Mathf.Max(radius, wc.radius * wc.transform.lossyScale.y / Mathf.Max(0.001f, transform.lossyScale.y));
        }
        foreach (var extra in car.extraWheels)
        {
            var source = extra.source == 0 ? car.frontLeft : extra.source == 1 ? car.frontRight : extra.source == 2 ? car.rearLeft : car.rearRight;
            if (source != null) pts.Add(RestPose(source, extra.offset));
        }
        if (pts.Count == 0 || radius < 0.05f) return;
        // Hide every wheel (and tire placeholder) renderer.
        foreach (var pivot in Pivots())
        {
            if (pivot.mesh == null) continue;
            foreach (var r in pivot.mesh.GetComponentsInChildren<Renderer>(true))
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
        }
        for (int s = -1; s <= 1; s += 2)
        {
            float zMin = float.MaxValue, zMax = float.MinValue, xOut = 0f, ySum = 0f;
            int n = 0;
            foreach (var p in pts)
            {
                if (Mathf.Sign(p.x) != s) continue;
                zMin = Mathf.Min(zMin, p.z);
                zMax = Mathf.Max(zMax, p.z);
                xOut = Mathf.Max(xOut, Mathf.Abs(p.x));
                ySum += p.y;
                n++;
            }
            if (n == 0) continue;
            if (zMax - zMin < 1.2f)
            {
                float mid = (zMax + zMin) * 0.5f;
                zMin = mid - 0.6f;
                zMax = mid + 0.6f;
            }
            var sideCols = new List<WheelCollider>();
            foreach (var wc in cols)
                if (wc != null && Mathf.Sign(transform.InverseTransformPoint(wc.transform.position).x) == s) sideCols.Add(wc);
            BuildUnit(s, xOut, zMin, zMax, ySum / n, radius, sideCols.ToArray());
        }
    }

    void BuildUnit(int side, float xOut, float zMin, float zMax, float y, float r, WheelCollider[] sideCols)
    {
        float width = forcedWidth > 0f ? forcedWidth : Mathf.Clamp(r * 0.85f, 0.3f, 0.65f);
        float thick = Mathf.Max(0.05f, r * 0.14f);
        var u = new TrackUnit { x = side * (xOut + width * 0.15f), zMin = zMin, zMax = zMax, rc = r - thick * 0.5f, cols = sideCols, lift = thick * 0.85f + 0.06f, y = y };
        var root = new GameObject("TrackUnit_" + (side < 0 ? "L" : "R")).transform;
        root.SetParent(transform, false);
        root.localPosition = new Vector3(u.x, y + u.lift, 0f);
        root.localRotation = Quaternion.identity;
        u.root = root;
        built.Add(root.gameObject);

        float straight = zMax - zMin;
        u.length = 2f * straight + 2f * Mathf.PI * u.rc;
        int count = Mathf.Clamp(Mathf.RoundToInt(u.length / 0.22f), 24, 80);
        u.linkPitch = u.length / count;
        u.links = new Transform[count];
        for (int i = 0; i < count; i++)
        {
            var link = Box(root, trackMaterial, new Vector3(width, thick, u.linkPitch * 0.88f));
            // A cleat on every second link (child scale is relative to the link, so it is slim in link space).
            if ((i & 1) == 0)
            {
                var cleat = Box(link, trackMaterial, new Vector3(0.9f, 0.9f, 0.25f));
                cleat.localPosition = new Vector3(0f, -0.9f, 0f);
            }
            u.links[i] = link;
        }

        // Road wheels along the bottom run (the end ones are the sprocket and the idler), inside the loop.
        int roadCount = Mathf.Clamp(Mathf.RoundToInt(straight / (r * 1.5f)) + 1, 2, 7);
        var spun = new List<Transform>();
        var spunR = new List<float>();
        u.roadZ = new float[roadCount];
        u.roadOff = new float[roadCount];
        u.travel = Mathf.Clamp(r * 0.45f, 0.12f, 0.3f);
        u.rest = r + u.lift;
        for (int i = 0; i < roadCount; i++)
        {
            float z = Mathf.Lerp(zMin, zMax, i / (float)(roadCount - 1));
            u.roadZ[i] = z;
            float wr = (i == 0 || i == roadCount - 1) ? r * 0.88f : r * 0.78f;
            var road = Wheel(root, z, 0f, wr, width * 0.7f);
            if (forcedHideEndWheels && (i == 0 || i == roadCount - 1)) road.GetComponent<MeshRenderer>().enabled = false;
            spun.Add(road);
            spunR.Add(wr);
        }
        // Return rollers on the top run.
        for (int i = 1; i < roadCount - 1; i += 2)
        {
            float z = Mathf.Lerp(zMin, zMax, i / (float)(roadCount - 1));
            spun.Add(Wheel(root, z, u.rc - thick * 1.1f, r * 0.22f, width * 0.5f));
            spunR.Add(r * 0.22f);
        }
        u.spun = spun.ToArray();
        u.spunRadius = spunR.ToArray();
        // Track guard over the top run and an inner skirt, so the loop reads as one unit.
        var guard = Box(root, guardMaterial, new Vector3(width * 1.12f, thick * 0.7f, straight + r * 1.3f));
        guard.localPosition = new Vector3(0f, r + thick * 0.4f, (zMin + zMax) * 0.5f);
        var skirt = Box(root, guardMaterial, new Vector3(thick * 0.6f, r * 1.1f, straight + r * 1.6f));
        skirt.localPosition = new Vector3(-Mathf.Sign(side) * width * 0.5f, r * 0.45f, (zMin + zMax) * 0.5f);
        units.Add(u);
        PlaceLinks(u);
    }

    static Transform Box(Transform parent, Material material, Vector3 size)
    {
        var go = new GameObject("t");
        go.transform.SetParent(parent, false);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = cube;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    // A cylinder with its axis along the car's X.
    static Transform Wheel(Transform parent, float z, float yOff, float radius, float width)
    {
        var go = new GameObject("tw");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, yOff, z);
        go.transform.localScale = new Vector3(radius * 2f, width * 0.5f, radius * 2f);
        go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        go.AddComponent<MeshFilter>().sharedMesh = cylinder;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = trackWheelMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    // Position and heading on the stadium path at distance s (YZ plane of the unit root).
    static void PathAt(TrackUnit u, float s, out Vector3 pos, out Vector3 tangent)
    {
        float straight = u.zMax - u.zMin;
        float arc = Mathf.PI * u.rc;
        s = Mathf.Repeat(s, u.length);
        int last = u.roadOff != null ? u.roadOff.Length - 1 : -1;
        float offFront = last >= 0 ? u.roadOff[last] : 0f, offRear = last >= 0 ? u.roadOff[0] : 0f;
        if (s < straight)
        {
            // Ground run: through the road wheels' current heights.
            float z = u.zMin + s;
            float off = OffsetAt(u, z, out float slope);
            pos = new Vector3(0f, -u.rc + off, z);
            tangent = new Vector3(0f, slope, 1f).normalized;
        }
        else if (s < straight + arc)
        {
            // Front arc: carries the front wheel's offset at the bottom, none at the top run.
            float a = (s - straight) / u.rc;
            pos = new Vector3(0f, -u.rc * Mathf.Cos(a) + offFront * (1f - a / Mathf.PI), u.zMax + u.rc * Mathf.Sin(a));
            tangent = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
        }
        else if (s < 2f * straight + arc)
        {
            pos = new Vector3(0f, u.rc, u.zMax - (s - straight - arc));
            tangent = Vector3.back;
        }
        else
        {
            float a = (s - 2f * straight - arc) / u.rc;
            pos = new Vector3(0f, u.rc * Mathf.Cos(a) + offRear * (a / Mathf.PI), u.zMin - u.rc * Mathf.Sin(a));
            tangent = new Vector3(0f, -Mathf.Sin(a), -Mathf.Cos(a));
        }
    }

    // Height of the ground run at z: piecewise linear between the road wheels; 'slope' = dy/dz there.
    static float OffsetAt(TrackUnit u, float z, out float slope)
    {
        slope = 0f;
        if (u.roadZ == null || u.roadZ.Length == 0) return 0f;
        int n = u.roadZ.Length;
        if (z <= u.roadZ[0]) return u.roadOff[0];
        for (int i = 1; i < n; i++)
            if (z <= u.roadZ[i])
            {
                float dz = Mathf.Max(0.001f, u.roadZ[i] - u.roadZ[i - 1]);
                slope = (u.roadOff[i] - u.roadOff[i - 1]) / dz;
                return Mathf.Lerp(u.roadOff[i - 1], u.roadOff[i], (z - u.roadZ[i - 1]) / dz);
            }
        return u.roadOff[n - 1];
    }

    // Road wheel suspension: each wheel looks for the ground under it and rides up over bumps / drops into dips
    // within its travel, eased like a damped spring. In the air the wheels hang at full droop.
    void ProbeRoadWheels(TrackUnit u)
    {
        if (u.roadZ == null) return;
        float k = 1f - Mathf.Exp(-18f * Time.deltaTime);
        Vector3 down = -u.root.up;
        for (int i = 0; i < u.roadZ.Length; i++)
        {
            Vector3 from = u.root.TransformPoint(new Vector3(0f, u.travel, u.roadZ[i]));
            float reach = u.travel * 2f + u.rest;
            float target = -u.travel;
            int n = Physics.RaycastNonAlloc(from, down, probeHits, reach + 0.05f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int h = 0; h < n; h++)
            {
                var hit = probeHits[h];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) || hit.distance >= best) continue;
                best = hit.distance;
            }
            // Ground distance below the root = best - travel; at rest it is 'rest', so the offset is rest - that.
            if (best < float.MaxValue) target = Mathf.Clamp(u.rest - (best - u.travel), -u.travel, u.travel);
            u.roadOff[i] = Mathf.Lerp(u.roadOff[i], target, k);
            var w = u.spun[i];
            if (w != null)
            {
                var lp = w.localPosition;
                w.localPosition = new Vector3(lp.x, u.roadOff[i], lp.z);
            }
        }
    }

    static void PlaceLinks(TrackUnit u)
    {
        for (int i = 0; i < u.links.Length; i++)
        {
            PathAt(u, i * u.linkPitch + u.phase, out var pos, out var tan);
            u.links[i].localPosition = pos;
            u.links[i].localRotation = Quaternion.LookRotation(tan, Vector3.Cross(tan, Vector3.right));
        }
    }

    // Keeps the unit at the wheels' real height (suspension travel, load) so the belt never sinks into the ground.
    void FollowWheels(TrackUnit u)
    {
        if (u.cols == null || u.cols.Length == 0) return;
        float sum = 0f;
        foreach (var wc in u.cols)
        {
            wc.GetWorldPose(out Vector3 pos, out Quaternion rot);
            sum += transform.InverseTransformPoint(pos).y;
        }
        float target = sum / u.cols.Length;
        u.y = Mathf.Lerp(u.y, target, 1f - Mathf.Exp(-20f * Time.deltaTime));
        var lp = u.root.localPosition;
        u.root.localPosition = new Vector3(lp.x, u.y + u.lift, lp.z);
    }

    // Each side's belt runs at that side's ground speed (skid steer: yaw makes the outer side faster).
    void AnimateTracks()
    {
        if (body == null) body = GetComponent<Rigidbody>();
        if (body == null) return;
        float v = Vector3.Dot(body.linearVelocity, transform.forward);
        float yaw = Vector3.Dot(body.angularVelocity, transform.up);
        foreach (var u in units)
        {
            // The ground run moves BACKWARD relative to the hull when the side drives forward (the belt lays itself
            // on the ground and the hull rolls over it), so the phase falls with ground speed; the road wheels roll forward.
            u.phase -= (v - yaw * u.x) * Time.deltaTime;
            FollowWheels(u);
            ProbeRoadWheels(u);
            PlaceLinks(u);
            for (int i = 0; i < u.spun.Length; i++)
                if (u.spun[i] != null)
                    u.spun[i].localRotation = Quaternion.Euler(-u.phase / u.spunRadius[i] * Mathf.Rad2Deg, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f);
        }
    }

    // A box on the wheel circumference at 'angle' (axle along local X).
    static Transform Piece(Transform parent, Material material, float angle, float radius, Vector3 size)
    {
        var go = new GameObject("p");
        go.transform.SetParent(parent, false);
        float a = angle * Mathf.Deg2Rad;
        go.transform.localPosition = new Vector3(0f, Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
        go.transform.localRotation = Quaternion.Euler(90f - angle, 0f, 0f);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = cube;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static void EnsureResources()
    {
        if (cube == null)
        {
            var prim = Ps1Style.Primitive(PrimitiveType.Cube);
            cube = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
        }
        if (cylinder == null)
        {
            var prim = Ps1Style.Primitive(PrimitiveType.Cylinder);
            cylinder = prim.GetComponent<MeshFilter>().sharedMesh;
            Destroy(prim);
        }
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (trackMaterial == null) trackMaterial = Make(shader, new Color(0.13f, 0.13f, 0.12f), 0.15f, 0.3f);
        if (trackWheelMaterial == null) trackWheelMaterial = Make(shader, new Color(0.2f, 0.21f, 0.19f), 0.2f, 0.5f);
        if (guardMaterial == null) guardMaterial = Make(shader, new Color(0.28f, 0.31f, 0.2f), 0.1f, 0.2f);
        if (lugMaterial == null) lugMaterial = Make(shader, new Color(0.08f, 0.08f, 0.08f), 0.1f, 0f);
        if (chainMaterial == null) chainMaterial = Make(shader, new Color(0.55f, 0.55f, 0.58f), 0.6f, 0.8f);
    }

    static Material Make(Shader shader, Color color, float smooth, float metal)
    {
        var m = new Material(shader) { name = "TirePlaceholder" };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return Ps1Style.Born(m, true);
    }
}
