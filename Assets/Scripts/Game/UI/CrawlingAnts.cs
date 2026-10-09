using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A few small ants wandering over a UI panel (draws on top of its buttons). They scatter
// from the mouse cursor, so they react when you reach for a button. Runs on unscaled time:
// the menus that use it are shown while the game is paused.
public class CrawlingAnts : MonoBehaviour
{
    class Ant
    {
        public Image image;
        public Vector2 position;
        public float heading;       // radians, 0 = +X
        public float speed;
        public float phase;
        public float frameTimer;
        public int frame;
    }

    const float AvoidRadius = 120f;
    const float Margin = 14f;

    readonly List<Ant> ants = new List<Ant>();
    RectTransform area;
    bool placed;

    // `target` is the panel the ants live on; the container is added as its last child.
    public static CrawlingAnts Add(RectTransform target, int count, float sizePx = 40f)
    {
        var go = new GameObject("CrawlingAnts", typeof(RectTransform));
        go.transform.SetParent(target, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        var comp = go.AddComponent<CrawlingAnts>();
        comp.area = rt;
        var rng = new System.Random(count * 7919 + target.name.GetHashCode());
        for (int i = 0; i < count; i++)
        {
            var img = new GameObject("Ant", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(rt, false);
            img.sprite = SovietTextures.Ant(0);
            img.raycastTarget = false;
            img.rectTransform.sizeDelta = new Vector2(sizePx, sizePx);
            comp.ants.Add(new Ant
            {
                image = img,
                heading = (float)(rng.NextDouble() * Mathf.PI * 2.0),
                speed = 28f + (float)rng.NextDouble() * 34f,
                phase = (float)rng.NextDouble() * 100f,
            });
        }
        return comp;
    }

    void Update()
    {
        Rect r = area.rect;
        if (r.width < 2f || r.height < 2f) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (!placed)
        {
            placed = true;
            foreach (var a in ants)
                a.position = new Vector2(Random.Range(r.xMin + Margin, r.xMax - Margin), Random.Range(r.yMin + Margin, r.yMax - Margin));
        }

        Vector2 mouse = default;
        bool hasMouse = Mouse.current != null &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, Mouse.current.position.ReadValue(), null, out mouse);

        foreach (var a in ants)
        {
            // Lazy wandering, a little different for every ant.
            a.heading += (Mathf.PerlinNoise(Time.unscaledTime * 0.7f + a.phase, a.phase) - 0.5f) * 5f * dt;
            float boost = 1f;

            if (hasMouse)
            {
                Vector2 away = a.position - mouse;
                if (away.sqrMagnitude < AvoidRadius * AvoidRadius)
                {
                    float want = Mathf.Atan2(away.y, away.x) * Mathf.Rad2Deg;
                    a.heading = Mathf.MoveTowardsAngle(a.heading * Mathf.Rad2Deg, want, 540f * dt) * Mathf.Deg2Rad;
                    boost = 3.2f;
                }
            }

            // Keep inside the panel: turn back toward the middle near the edges.
            if (a.position.x < r.xMin + Margin || a.position.x > r.xMax - Margin || a.position.y < r.yMin + Margin || a.position.y > r.yMax - Margin)
            {
                Vector2 toCentre = r.center - a.position;
                float want = Mathf.Atan2(toCentre.y, toCentre.x) * Mathf.Rad2Deg;
                a.heading = Mathf.MoveTowardsAngle(a.heading * Mathf.Rad2Deg, want, 300f * dt) * Mathf.Deg2Rad;
            }

            a.position += new Vector2(Mathf.Cos(a.heading), Mathf.Sin(a.heading)) * (a.speed * boost * dt);
            a.position = new Vector2(Mathf.Clamp(a.position.x, r.xMin, r.xMax), Mathf.Clamp(a.position.y, r.yMin, r.yMax));

            a.frameTimer += dt * boost;
            if (a.frameTimer > 0.1f)
            {
                a.frameTimer = 0f;
                a.frame ^= 1;
                a.image.sprite = SovietTextures.Ant(a.frame);
            }
            a.image.rectTransform.anchoredPosition = a.position;
            a.image.rectTransform.localEulerAngles = new Vector3(0f, 0f, a.heading * Mathf.Rad2Deg - 90f);
        }
    }
}
