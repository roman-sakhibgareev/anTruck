using System;
using System.Collections.Generic;
using UnityEngine;

// Placeholder running gear under the active chassis until a Blender suspension kit arrives (Docs/Design/TRUCK_SUSPENSION.md,
// Docs/Blender/REQUESTS.md): a beam axle per wheel pair (with a differential on driven axles), leaf springs from body
// hangers to the axle (a balancer spring between the two axles of a rear tandem) and telescopic shock absorbers on
// single axles. Everything is rebuilt when the chassis changes and follows the wheel meshes every frame, so the springs
// flex and the shocks slide as the wheels move.
public class TruckSuspensionVisuals : MonoBehaviour
{
    CarController car;
    TruckChassis chassis;
    Transform root;
    Transform signatureMesh;
    readonly List<Seg> segs = new List<Seg>();
    static Mesh cube, cylinder, sphere, diffMesh;
    static Material steel, spring, rod;

    class Wheel
    {
        public Transform mesh;
        public float side;              // -1 left, +1 right
        public float x, z, modelY;      // truck-local rest numbers (modelY = authored height, the travel's top)
        public float r, halfWidth, gap;
        public float innerX;            // inner tyre face
        public float springX;           // leaf spring line
        public Vector3 Hub(Transform car) => car.InverseTransformPoint(mesh.position);
    }

    // One piece stretched between two truck-local points every frame.
    class Seg
    {
        public Transform tr;
        public bool round;
        public Func<Vector3> a, b;
        public float thick, width;
        public float length = -1f;     // > 0: fixed length from 'a' toward 'b' (telescopic parts)
        public Func<Vector3> down;      // leaf offset direction, optional
        public float drop;
    }

    void Awake()
    {
        car = GetComponent<CarController>();
        chassis = GetComponent<TruckChassis>();
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }

    void LateUpdate()
    {
        if (car == null) return;
        if (car.frontLeftMesh != signatureMesh)
        {
            signatureMesh = car.frontLeftMesh;
            Rebuild();
        }
        foreach (var s in segs) Place(s);
    }

    void Rebuild()
    {
        segs.Clear();
        if (root != null) Destroy(root.gameObject);
        root = null;
        if (car.frontLeftMesh == null || car.frontRightMesh == null) return;
        EnsureResources();
        root = new GameObject("SuspensionVisuals").transform;
        root.SetParent(transform, false);

        var front = new[] { Make(car.frontLeftMesh), Make(car.frontRightMesh) };
        var rears = new List<Wheel[]>();
        if (car.rearLeftMesh != null && car.rearRightMesh != null)
            rears.Add(new[] { Make(car.rearLeftMesh), Make(car.rearRightMesh) });
        else
        {
            var left = new List<Wheel>();
            var right = new List<Wheel>();
            foreach (var e in car.extraWheels)
            {
                if (e.mesh == null) continue;
                var w = Make(e.mesh);
                (w.side < 0f ? left : right).Add(w);
            }
            left.Sort((p, q) => q.z.CompareTo(p.z));
            right.Sort((p, q) => q.z.CompareTo(p.z));
            for (int i = 0; i < Mathf.Min(left.Count, right.Count); i++) rears.Add(new[] { left[i], right[i] });
        }

        var spec = TruckSpecs.Get(chassis != null ? chassis.Current : null);
        bool awd = spec != null && spec.allWheelDrive;
        ReadFrame();
        foreach (var w in front) PlaceSpringLine(w);
        foreach (var pair in rears) foreach (var w in pair) PlaceSpringLine(w);
        Axle(front, awd);
        foreach (var pair in rears) Axle(pair, true);
        TieRod(front);

        foreach (var w in front) SingleSpring(w, 0);
        if (rears.Count == 1)
            foreach (var w in rears[0]) SingleSpring(w, 1);
        else if (rears.Count >= 2)
            for (int side = 0; side < 2; side++) TandemSpring(rears[0][side], rears[1][side]);

        // Driveshafts from the gearbox / transfer case outputs (model markers) to the pinions, and the tandem's
        // inter-axle shaft; they follow the axles, so nothing is left hanging when the wheels move.
        if (rears.Count > 0 && driveRear.HasValue) Shaft(() => driveRear.Value, () => Nose(rears[0], 1f));
        if (rears.Count >= 2) Shaft(() => Nose(rears[0], -1f), () => Nose(rears[1], 1f));
        if (awd && driveFront.HasValue) Shaft(() => driveFront.Value, () => Nose(front, 1f));
    }

    // ---- frame markers (TRUCK_UNDERSIDE.md); without them the old free-standing layout is used ----
    bool hasFrame;
    float frameX, frameBottom, frameTop;
    Vector3? driveRear, driveFront, balancer;
    readonly float[] springFore = new float[2], springAft = new float[2];
    readonly bool[] hasSpring = new bool[2];

    Vector3? MarkerLocal(string suffix)
    {
        var t = chassis != null ? chassis.Marker(suffix) : null;
        return t != null ? transform.InverseTransformPoint(t.position) : (Vector3?)null;
    }

    void ReadFrame()
    {
        var fb = MarkerLocal("Gear_FrameBottom");
        var ft = MarkerLocal("Gear_FrameTop");
        hasFrame = fb.HasValue && ft.HasValue;
        if (hasFrame) { frameX = Mathf.Abs(fb.Value.x); frameBottom = fb.Value.y; frameTop = ft.Value.y; }
        driveRear = MarkerLocal("Gear_DriveRear");
        driveFront = MarkerLocal("Gear_DriveFront");
        balancer = MarkerLocal("Gear_Balancer");
        for (int k = 0; k < 2; k++)
        {
            var f = MarkerLocal("Gear_Spring" + k + "_Fore");
            var a = MarkerLocal("Gear_Spring" + k + "_Aft");
            hasSpring[k] = f.HasValue && a.HasValue;
            if (hasSpring[k]) { springFore[k] = f.Value.z; springAft[k] = a.Value.z; }
        }
    }

    // Springs sit right under the frame rails (as on the real trucks), not against the tyres.
    void PlaceSpringLine(Wheel w)
    {
        if (hasFrame) w.springX = w.side * frameX;
    }

    // Pinion nose of a driven axle: dir +1 = toward the middle of the truck (input), -1 = away (through-drive output).
    Vector3 Nose(Wheel[] pair, float dir)
    {
        Wheel l = pair[0], r = pair[1];
        var hl = l.Hub(transform); var hr = r.Hub(transform);
        Vector3 mid = (new Vector3(l.innerX, hl.y, hl.z) + new Vector3(r.innerX, hr.y, hr.z)) * 0.5f;
        float toMiddle = l.z > 0f ? -1f : 1f;
        return mid + new Vector3(0f, 0.02f, dir * toMiddle * l.r * 0.45f);
    }

    void Shaft(Func<Vector3> a, Func<Vector3> b)
    {
        Add(steel, true, a, b, 0.075f, 0.075f);
        // Universal-joint yokes at both ends.
        Add(steel, false, () => a() + (b() - a()).normalized * 0.001f, a, 0.09f, 0.09f, fixedScale: new Vector3(0.09f, 0.09f, 0.07f));
        Add(steel, false, () => b(), () => b() + (a() - b()).normalized * 0.001f, 0.09f, 0.09f, fixedScale: new Vector3(0.09f, 0.09f, 0.07f));
    }

    // Steering tie rod behind the front axle, between the knuckles.
    void TieRod(Wheel[] pair)
    {
        Wheel l = pair[0], r = pair[1];
        float back = l.r * 0.3f;
        Vector3 L() { var h = l.Hub(transform); return new Vector3(l.innerX + l.side * 0.02f, h.y - 0.04f, h.z - back); }
        Vector3 R() { var h = r.Hub(transform); return new Vector3(r.innerX + r.side * 0.02f, h.y - 0.04f, h.z - back); }
        Add(steel, true, L, R, 0.036f, 0.036f);
        // Steering arms from the knuckles to the rod ends.
        Add(steel, false, () => { var h = l.Hub(transform); return new Vector3(l.innerX, h.y, h.z); }, L, 0.03f, 0.05f);
        Add(steel, false, () => { var h = r.Hub(transform); return new Vector3(r.innerX, h.y, h.z); }, R, 0.03f, 0.05f);
    }

    Wheel Make(Transform mesh)
    {
        var mf = mesh.GetComponent<MeshFilter>();
        Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(0.3f, 0.9f, 0.9f));
        Vector3 local = transform.InverseTransformPoint(mesh.position);
        var w = new Wheel { mesh = mesh, side = local.x < 0f ? -1f : 1f, x = local.x, z = local.z };
        w.r = b.extents.y * mesh.lossyScale.y;
        w.halfWidth = b.extents.x * mesh.lossyScale.x;
        w.modelY = car.WheelRestY(mesh, out float y) ? y : local.y;
        w.gap = TruckChassis.RideGap(w.r);
        w.innerX = w.x - w.side * w.halfWidth * 0.9f;
        w.springX = w.innerX - w.side * 0.08f;
        return w;
    }

    float BeamRadius(Wheel w) => Mathf.Max(0.045f, w.r * 0.09f);

    // Axle tube between the inner tyre faces; driven axles get a differential pumpkin with its pinion nose to the middle.
    void Axle(Wheel[] pair, bool driven)
    {
        Wheel l = pair[0], r = pair[1];
        float br = BeamRadius(l);
        Vector3 L() { var h = l.Hub(transform); return new Vector3(l.innerX, h.y, h.z); }
        Vector3 R() { var h = r.Hub(transform); return new Vector3(r.innerX, h.y, h.z); }
        Add(steel, true, L, R, br * 2f, br * 2f);
        if (!driven) return;
        float k = l.r;
        float toMiddle = l.z > 0f ? -1f : 1f;
        Vector3 Mid() => (L() + R()) * 0.5f;
        var pumpkin = Piece(steel, diffMesh != null ? diffMesh : sphere);
        Add(pumpkin, false, () => Mid() + Vector3.left * 0.001f, () => Mid() + Vector3.right * 0.001f, k * 0.5f, k * 0.55f, fixedScale: new Vector3(k * 0.55f, k * 0.5f, k * 0.55f));
        Add(steel, true, Mid, () => Mid() + new Vector3(0f, 0.02f, toMiddle * k * 0.45f), k * 0.18f, k * 0.18f);
    }

    // Leaf spring of a single axle: two halves from the body hangers down to the axle clamp, and a shock absorber.
    void SingleSpring(Wheel w, int axleIndex)
    {
        float br = BeamRadius(w);
        float restTop = w.modelY - w.gap + br;
        Vector3 Clamp() { var h = w.Hub(transform); return new Vector3(w.springX, h.y + br, w.z); }
        Vector3 hf, hr;
        if (hasFrame && hasSpring[axleIndex])
        {
            // Hanger ends from the model: the spring length there is clear of steps, tanks and brackets. The eyes
            // hang a little under the rail (deeper on high frames) and a bracket ties each one into the rail.
            float eyeY = Mathf.Min(frameBottom - 0.07f, restTop + 0.2f);
            hf = new Vector3(w.springX, eyeY, springFore[axleIndex]);
            hr = new Vector3(w.springX, eyeY, springAft[axleIndex]);
        }
        else
        {
            float span = w.r * 1.6f;   // longer than the tyre, so the spring shows past it from the side
            hf = new Vector3(w.springX, restTop + 0.06f, w.z + span);
            hr = new Vector3(w.springX, restTop + 0.06f, w.z - span);
        }
        LeafHalf(w, Clamp, hf);
        LeafHalf(w, Clamp, hr);
        Bracket(hf, w.r);
        Bracket(hr, w.r);
        Add(steel, false, () => Clamp() + Vector3.down * 0.03f, () => Clamp() + Vector3.up * 0.05f, 0.08f, 0.13f);

        // Shock: the body end sits on the outer face of the frame rail and leans toward the middle of the truck;
        // the cylinder hangs from it, the rod rises from the axle.
        float toMiddle = w.z > 0f ? -1f : 1f;
        float sx = hasFrame ? w.side * (frameX + 0.06f) : w.springX - w.side * 0.09f;
        Vector3 top = hasFrame
            ? new Vector3(sx, (frameBottom + frameTop) * 0.5f, w.z + toMiddle * w.r * 0.45f)
            : new Vector3(sx, w.modelY + w.r * 0.55f, w.z + toMiddle * w.r * 0.55f);
        Vector3 Bottom() { var h = w.Hub(transform); return new Vector3(sx, h.y - w.r * 0.12f, w.z + toMiddle * w.r * 0.12f); }
        float restLen = Vector3.Distance(top, new Vector3(sx, w.modelY - w.gap - w.r * 0.12f, w.z + toMiddle * w.r * 0.12f));
        Add(steel, true, () => top, Bottom, 0.075f, 0.075f, length: restLen * 0.62f);
        Add(rod, true, Bottom, () => top, 0.032f, 0.032f, length: restLen * 0.6f);
        Add(steel, true, Bottom, () => Bottom() + Vector3.down * 0.001f, 0.06f, 0.06f, fixedScale: new Vector3(0.06f, 0.04f, 0.06f));
    }

    // Rear tandem: one balancer spring per side, pivoting on the body between the axles, its ends on the two axles.
    void TandemSpring(Wheel a, Wheel b)
    {
        float br = BeamRadius(a);
        float restTop = Mathf.Max(a.modelY, b.modelY) - a.gap + br;
        Vector3 pivot = hasFrame
            ? new Vector3(a.springX, Mathf.Min(frameBottom - 0.12f, restTop + 0.2f), balancer.HasValue ? balancer.Value.z : (a.z + b.z) * 0.5f)
            : new Vector3(a.springX, restTop + 0.1f, (a.z + b.z) * 0.5f);
        Vector3 TopA() { var h = a.Hub(transform); return new Vector3(a.springX, h.y + br, a.z); }
        Vector3 TopB() { var h = b.Hub(transform); return new Vector3(b.springX, h.y + br, b.z); }
        LeafHalf(a, TopA, pivot);
        LeafHalf(b, TopB, pivot);
        Add(steel, false, () => pivot + Vector3.down * 0.05f, () => pivot + Vector3.up * 0.08f, 0.1f, 0.16f);
        Bracket(pivot, a.r);
    }

    // Three leaves from the axle end toward the body end, each shorter and lower than the one above.
    void LeafHalf(Wheel w, Func<Vector3> axleEnd, Vector3 bodyEnd)
    {
        float t = Mathf.Max(0.016f, w.r * 0.035f);
        Vector3 Down()
        {
            Vector3 d = bodyEnd - axleEnd();
            Vector3 n = new Vector3(0f, d.z, -d.y).normalized;
            return n.y > 0f ? -n : n;
        }
        float[] lengths = { 1f, 0.72f, 0.45f };
        for (int i = 0; i < lengths.Length; i++)
        {
            float k = lengths[i];
            var s = Add(spring, false, axleEnd, () => Vector3.Lerp(axleEnd(), bodyEnd, k), t, 0.075f);
            s.down = Down;
            s.drop = t * i;
        }
    }

    // A short hanger plate from a body point up into the frame.
    void Bracket(Vector3 at, float r)
    {
        // Up into the rail when the frame is known, so the hanger never floats under it.
        Vector3 top = hasFrame ? new Vector3(at.x, frameBottom + 0.03f, at.z) : at + Vector3.up * (0.1f + r * 0.1f);
        Add(steel, false, () => at + Vector3.down * 0.03f, () => top, 0.04f, 0.09f);
    }

    Seg Add(Material mat, bool round, Func<Vector3> a, Func<Vector3> b, float thick, float width, float length = -1f, Vector3? fixedScale = null)
        => Add(Piece(mat, round ? cylinder : cube), round, a, b, thick, width, length, fixedScale);

    Seg Add(Transform piece, bool round, Func<Vector3> a, Func<Vector3> b, float thick, float width, float length = -1f, Vector3? fixedScale = null)
    {
        var s = new Seg { tr = piece, round = round, a = a, b = b, thick = thick, width = width, length = length };
        if (fixedScale.HasValue)
        {
            piece.localScale = fixedScale.Value;
            s.thick = -1f;   // marks "position only"
        }
        segs.Add(s);
        Place(s);
        return s;
    }

    Transform Piece(Material mat, Mesh mesh)
    {
        var go = new GameObject("s");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    static void Place(Seg s)
    {
        Vector3 a = s.a(), b = s.b();
        if (s.down != null) { Vector3 o = s.down() * s.drop; a += o; b += o; }
        Vector3 d = b - a;
        float dist = d.magnitude;
        if (dist < 1e-4f) d = Vector3.forward;
        Vector3 dir = d / Mathf.Max(1e-4f, dist);
        if (s.thick < 0f)
        {
            s.tr.localPosition = a;
            return;
        }
        float len = s.length > 0f ? s.length : dist;
        Vector3 mid = a + dir * (len * 0.5f);
        s.tr.localPosition = mid;
        if (s.round)
        {
            // Unity cylinder: 2 m tall along Y, 1 m across.
            s.tr.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
            s.tr.localScale = new Vector3(s.width, len * 0.5f, s.thick);
        }
        else
        {
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            s.tr.localRotation = Quaternion.LookRotation(dir, up);
            s.tr.localScale = new Vector3(s.width, s.thick, len);
        }
    }

    static void EnsureResources()
    {
        if (cube == null) cube = PrimitiveMesh(PrimitiveType.Cube);
        if (cylinder == null) cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
        if (sphere == null) sphere = PrimitiveMesh(PrimitiveType.Sphere);
        if (diffMesh == null) diffMesh = KitModel.BakedMesh("SU_Diff");   // Blender differential housing (REQUESTS row 33)
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (steel == null) steel = Mat(shader, new Color(0.11f, 0.11f, 0.1f), 0.25f, 0.5f);
        if (spring == null) spring = Mat(shader, new Color(0.07f, 0.07f, 0.065f), 0.3f, 0.6f);
        if (rod == null) rod = Mat(shader, new Color(0.62f, 0.63f, 0.65f), 0.75f, 0.9f);
    }

    static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var prim = Ps1Style.Primitive(type);
        var mesh = prim.GetComponent<MeshFilter>().sharedMesh;
        Destroy(prim);
        return mesh;
    }

    static Material Mat(Shader shader, Color color, float smooth, float metal)
    {
        var m = new Material(shader) { name = "SuspensionPlaceholder" };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return Ps1Style.Born(m, true);
    }
}
