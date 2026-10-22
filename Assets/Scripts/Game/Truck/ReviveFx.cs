using UnityEngine;

// Feedback for a survived lethal hit ("Второе дыхание", GARAGE_EQUIPMENT.md): golden nova, a sound,
// a toast for the local truck and a pulsing bubble around the truck while it is invulnerable.
public class ReviveFx : MonoBehaviour
{
    static readonly Color Gold = new Color(1f, 0.82f, 0.3f, 0.85f);
    static Material bubbleMat;

    TruckEntity truck;
    Transform bubble;
    float until, length;

    public static void Play(TruckEntity truck, float seconds)
    {
        if (truck == null) return;
        Vector3 p = truck.transform.position;
        SkillFx.Nova(p, 12f, Gold, 0.9f);
        Sfx.Play(Sfx.Id.LevelUp, p);
        var game = GameManager.Instance;
        if (game != null && game.ui != null && truck == game.LocalTruck)
        {
            int left = truck.Health.ReviveCharges;
            game.ui.ShowToast(SovietUI.Rich.Hi("Второе дыхание!") + $" Грузовик уцелел, {seconds:0} с неуязвимости. Зарядов: {left}");
        }
        var fx = truck.GetComponent<ReviveFx>();
        if (fx == null) fx = truck.gameObject.AddComponent<ReviveFx>();
        fx.Begin(truck, seconds);
    }

    void Begin(TruckEntity t, float seconds)
    {
        truck = t;
        length = Mathf.Max(0.1f, seconds);
        until = Time.time + length;
        if (bubble == null)
        {
            if (bubbleMat == null) bubbleMat = new Material(Shader.Find("Sprites/Default"));
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ReviveBubble";
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.material = bubbleMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            bubble = go.transform;
        }
        bubble.gameObject.SetActive(true);
    }

    void LateUpdate()
    {
        if (bubble == null) return;
        bool on = truck != null && truck.IsAlive && Time.time < until;
        if (!on)
        {
            if (bubble.gameObject.activeSelf) bubble.gameObject.SetActive(false);
            return;
        }
        float left = (until - Time.time) / length;
        float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 12f);
        bubble.position = truck.transform.TransformPoint(truck.hullCenter);
        bubble.localScale = new Vector3(truck.hullSize.x + 1.6f, truck.hullSize.y + 1.6f, truck.hullSize.z + 1.6f) * pulse;
        var c = Gold;
        c.a = 0.12f + 0.18f * left;
        bubble.GetComponent<Renderer>().material.color = c;
    }

    void OnDestroy()
    {
        if (bubble != null) Destroy(bubble.gameObject);
    }
}
