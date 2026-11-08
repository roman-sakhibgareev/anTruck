using System.Collections.Generic;
using UnityEngine;

// Rubber mudflaps hanging behind the rear wheels (placeholder primitives, no Blender kit needed). Each flap is a
// pendulum on a hinge at its top edge: the wind pushes it back with speed, braking/accelerating and bumps swing it.
// Added to the truck by TruckEntity.Awake; rebuilt when the chassis changes.
public class TruckMudflaps : MonoBehaviour
{
    class Flap
    {
        public Transform hinge;
        public float angle, vel, seed;
    }

    TruckEntity truck;
    TruckChassis chassis;
    string builtChassis;
    readonly List<Flap> flaps = new List<Flap>();
    readonly List<GameObject> built = new List<GameObject>();
    Vector3 lastVelocity;
    static Material rubber;

    void Awake()
    {
        truck = GetComponent<TruckEntity>();
        chassis = GetComponent<TruckChassis>();
    }

    void LateUpdate()
    {
        if (truck == null) return;
        string id = chassis != null ? chassis.Current : null;
        if (id != builtChassis) { builtChassis = id; Rebuild(TruckSpecs.Get(id)); }
        float dt = Time.deltaTime;
        Vector3 v = truck.Velocity;
        if (float.IsNaN(v.x + v.y + v.z)) v = Vector3.zero;
        Vector3 accWorld = dt > 0f ? (v - lastVelocity) / dt : Vector3.zero;
        lastVelocity = v;
        if (flaps.Count == 0 || dt <= 0f) return;
        Vector3 acc = transform.InverseTransformDirection(accWorld);
        float speed = Vector3.Dot(v, transform.forward);
        // Positive angle = the flap's bottom swings backward (-z). Wind lifts it back, accelerating swings it back, braking forward.
        float rest = Mathf.Clamp(speed * 0.9f, -8f, 22f);
        float push = Mathf.Clamp(acc.z, -20f, 20f) * 2.2f;
        for (int i = 0; i < flaps.Count; i++)
        {
            var f = flaps[i];
            float noise = (Mathf.PerlinNoise(Time.time * 6f + f.seed, 0.3f) - 0.5f) * Mathf.Clamp(Mathf.Abs(speed), 0f, 25f) * 3f;
            float force = -120f * (f.angle - rest) - 9f * f.vel + (push + noise + acc.y * 1.5f) * 12f;
            f.vel += force * dt;
            f.angle = Mathf.Clamp(f.angle + f.vel * dt, -40f, 60f);
            f.hinge.localRotation = Quaternion.Euler(f.angle, 0f, 0f);
        }
    }

    void Rebuild(TruckSpec spec)
    {
        foreach (var go in built) if (go != null) Destroy(go);
        built.Clear();
        flaps.Clear();
        if (spec == null || spec.tracked || spec.secret) return;
        if (rubber == null)
        {
            rubber = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.07f, 0.07f, 0.07f) };
            rubber.SetFloat("_Smoothness", 0.1f);
        }
        float w = Mathf.Clamp(spec.halfWidth * 0.4f, 0.35f, 0.6f), h = 0.5f;
        float z = spec.rearAxleZ - 0.85f;                 // just behind the rear tyres
        float top = Mathf.Max(0.55f, spec.platformHeight - 0.45f);
        int seed = 0;
        foreach (float side in new[] { -1f, 1f })
        {
            var hinge = new GameObject("MudflapHinge").transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = new Vector3(side * (spec.halfWidth - 0.1f), top, z);
            var flap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            flap.name = "Mudflap";
            Destroy(flap.GetComponent<Collider>());
            flap.transform.SetParent(hinge, false);
            flap.transform.localPosition = new Vector3(0f, -h * 0.5f, 0f);
            flap.transform.localScale = new Vector3(w, h, 0.03f);
            var r = flap.GetComponent<Renderer>();
            r.sharedMaterial = rubber;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            built.Add(hinge.gameObject);
            flaps.Add(new Flap { hinge = hinge, seed = 13f * (++seed) });
        }
    }
}
