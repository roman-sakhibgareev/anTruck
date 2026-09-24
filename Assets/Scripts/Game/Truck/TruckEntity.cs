using UnityEngine;

// A truck in the world. Hull is the simplified box the gameplay code uses for contacts
// (bugs biting / being crushed, the base gate): it covers cab, hood and bed of the model.
public class TruckEntity : MonoBehaviour
{
    public int Id { get; private set; }

    [Header("Hull (truck-local box)")]
    public Vector3 hullCenter = new Vector3(0f, 1.25f, -0.35f);
    public Vector3 hullSize = new Vector3(2f, 1.4f, 5.2f);

    void Awake()
    {
        if (Id == 0) Id = EntityIds.Next();
    }

    // Closest point of the hull box to 'point', in world space.
    public Vector3 ClosestHullPoint(Vector3 point)
    {
        Vector3 half = hullSize * 0.5f;
        Vector3 local = transform.InverseTransformPoint(point) - hullCenter;
        local = new Vector3(
            Mathf.Clamp(local.x, -half.x, half.x),
            Mathf.Clamp(local.y, -half.y, half.y),
            Mathf.Clamp(local.z, -half.z, half.z));
        return transform.TransformPoint(local + hullCenter);
    }

    // World-space axis-aligned bounds of the hull box.
    public Bounds HullBounds
    {
        get
        {
            Vector3 c = transform.TransformPoint(hullCenter);
            Vector3 half = hullSize * 0.5f;
            Vector3 r = transform.right * half.x, u = transform.up * half.y, f = transform.forward * half.z;
            Vector3 ext = new Vector3(
                Mathf.Abs(r.x) + Mathf.Abs(u.x) + Mathf.Abs(f.x),
                Mathf.Abs(r.y) + Mathf.Abs(u.y) + Mathf.Abs(f.y),
                Mathf.Abs(r.z) + Mathf.Abs(u.z) + Mathf.Abs(f.z));
            return new Bounds(c, ext * 2f);
        }
    }
}
