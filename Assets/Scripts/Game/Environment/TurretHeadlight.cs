using UnityEngine;

// One lamp on the local truck's turret: a small housing on top of the rotating base (the weapon's
// yaw pivot) that turns with it and tilts with the barrel, plus a narrow shadowless spot light
// along the aim. Brightness follows the truck headlights (DayNightCycle.HeadlightFactor).
// Model: Resources/TurretLamp/TurretLamp (nose +Z in Unity, lens object "TL_Lens");
// without it a primitive cylinder stands in.
public class TurretHeadlight : MonoBehaviour
{
    // Weaker and narrower than the main lamps (450 @ 90 m): reach just past the 40 m weapon range.
    public const float Range = 150f;
    public const float Intensity = 1920f;

    Transform yaw, pitch, lamp;
    Light spot;
    Material lensMat;
    Color lensColor;
    TruckEntity owner;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");

    static GameObject prefab;
    static bool prefabLooked;

    public static void Attach(WeaponController controller)
    {
        if (controller == null || controller.yawPivot == null || controller.pitchPivot == null) return;
        var h = controller.gameObject.AddComponent<TurretHeadlight>();
        h.yaw = controller.yawPivot;
        h.pitch = controller.pitchPivot;
        h.Build();
    }

    void Build()
    {
        owner = GetComponentInParent<TruckEntity>();
        if (!prefabLooked) { prefab = Resources.Load<GameObject>("TurretLamp/TurretLamp"); prefabLooked = true; }

        // Sit on top of the weapon body, towards the rear, in the yaw frame.
        var rends = pitch.GetComponentsInChildren<Renderer>();
        Vector3 pos = new Vector3(0f, pitch.localPosition.y + 0.35f, 0f);
        if (rends.Length > 0)
        {
            Bounds b = new Bounds(yaw.InverseTransformPoint(rends[0].bounds.center), Vector3.zero);
            foreach (var r in rends)
            {
                var wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    b.Encapsulate(yaw.InverseTransformPoint(c));
                }
            }
            pos = new Vector3(0f, b.max.y, b.min.z + b.size.z * 0.2f);
        }

        if (prefab != null)
        {
            lamp = Instantiate(prefab, yaw, false).transform;
            lamp.name = "TurretLamp";
        }
        else
        {
            lamp = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            Destroy(lamp.GetComponent<Collider>());
            lamp.SetParent(yaw, false);
            lamp.name = "TurretLamp";
            lamp.localScale = new Vector3(0.15f, 0.08f, 0.15f);
        }
        lamp.localPosition = pos;
        foreach (var r in lamp.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (r.name.Contains("Lens"))
            {
                lensMat = r.material;
                lensColor = lensMat.HasProperty("_BaseColor") ? lensMat.GetColor("_BaseColor") : new Color(1f, 0.93f, 0.75f);
                lensMat.EnableKeyword("_EMISSION");
            }
        }

        var go = new GameObject("TurretSpot");
        go.transform.SetParent(lamp, false);
        go.transform.localPosition = new Vector3(0f, 0.15f, 0.12f);
        go.transform.localRotation = Quaternion.identity;
        spot = go.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.range = Range;
        spot.spotAngle = 70f;
        spot.innerSpotAngle = 28f;
        spot.color = new Color(1f, 0.93f, 0.78f);
        spot.shadows = LightShadows.None;
        spot.intensity = 0f;
        spot.enabled = false;
    }

    void LateUpdate()
    {
        if (lamp == null) return;
        // Follow the barrel's elevation (yaw comes with the parent).
        lamp.localRotation = Quaternion.Euler(pitch.localEulerAngles.x, 0f, 0f);

        var game = GameManager.Instance;
        bool mine = game != null && owner != null && game.LocalTruck == owner;
        float f = mine && DayNightCycle.Instance != null ? DayNightCycle.Instance.HeadlightFactor : 0f;
        spot.intensity = f * Intensity;
        spot.enabled = spot.intensity > 0.02f;
        if (lensMat != null) lensMat.SetColor(Emission, lensColor * (f * 2.5f));
    }

    void OnDestroy()
    {
        if (lamp != null) Destroy(lamp.gameObject);
        if (lensMat != null) Destroy(lensMat);
    }
}
