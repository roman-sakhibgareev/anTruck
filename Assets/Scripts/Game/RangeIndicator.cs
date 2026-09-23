using UnityEngine;

// Draws the turret's firing radius as a ring hugging the terrain around the truck.
[RequireComponent(typeof(LineRenderer))]
public class RangeIndicator : MonoBehaviour
{
    public Transform center;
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
        var bugs = BugManager.Instance;
        float range = stats.Range;
        Vector3 c = center.position;
        for (int i = 0; i < segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * range, 0f, Mathf.Sin(a) * range);
            p.y = (bugs != null ? bugs.GroundHeight(p) : 0f) + heightOffset;
            points[i] = p;
        }
        line.SetPositions(points);
    }
}
