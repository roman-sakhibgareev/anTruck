using UnityEngine;

// Walls, gate and headquarters of the player's base (sizes and health). The base itself is
// built at runtime by BaseDefense from these values around BaseController.innerHalfSize.
[CreateAssetMenu(menuName = "Truck Prototype/Base Defense Settings", fileName = "BaseDefenseSettings")]
public class BaseDefenseSettings : ScriptableObject
{
    [Header("Walls")]
    [Tooltip("Taller than a soldier ant (4.2 m).")]
    public float wallHeight = 6f;
    public float wallThickness = 1.2f;
    [Tooltip("Walls are split into segments of about this length, each with its own health.")]
    public float segmentLength = 5f;
    public float segmentHealth = 3000f;
    [Tooltip("A destroyed segment leaves rubble this high (no collision).")]
    public float rubbleHeight = 0.8f;
    [Tooltip("A damaged segment sinks down to this share of its height before it breaks.")]
    [Range(0.3f, 1f)] public float damagedMinHeight = 0.75f;

    [Header("Gate")]
    [Tooltip("Opening in the north wall: fits the truck with room to spare.")]
    public float gateWidth = 8f;
    [Tooltip("The gate is made of this many segments.")]
    public int gateSegments = 2;
    public float gateSegmentHealth = 4000f;
    [Tooltip("An open gate this far down (0..1) lets ants through.")]
    public float gatePassableOpen = 0.7f;

    [Header("Headquarters")]
    public Vector3 hqSize = new Vector3(10f, 7f, 10f);
    public float hqHealth = 8000f;

    [Header("Ants")]
    [Tooltip("An ant fits through a breach if it is wider than the ant's body (hit radius) plus this on each side.")]
    public float breachMargin = 0.5f;
}
