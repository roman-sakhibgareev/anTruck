using UnityEngine;

// Draws the turret's firing radius as a ring hugging the terrain around the truck.
[RequireComponent(typeof(LineRenderer))]
public class RangeIndicator : MonoBehaviour
{
    public TruckWeapons weapons;
    public TruckStats stats;
    public int segments = 96;
    public float heightOffset = 0.3f;

    LineRenderer line;
    Vector3[] points;

    void Awake()
    {
        line = GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = true;
        points = new Vector3[segments];
        line.positionCount = segments;
    }

    void LateUpdate()
    {
        var ants = AntManager.Instance;
        // Widest weapon of the truck, from the mount that carries it.
        float range = 0f;
        Vector3 c = transform.position;
        bool any = false;
        for (int m = 0; m < weapons.MountCount; m++)
        {
            var slot = weapons.GetSlot(m);
            if (slot.weapon == null) continue;
            float r = stats.GetWeapon(slot.weapon, StatType.Range);
            if (!any || r > range) { range = r; c = weapons.mounts[m].position; any = true; }
        }
        if (!any) { range = stats.Range; c = weapons.mounts[0].position; }
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * range, 0f, Mathf.Sin(a) * range);
            p.y = (ants != null ? ants.GroundHeight(p) : 0f) + heightOffset;
            points[i] = p;
        }
        line.SetPositions(points);
    }
}
