using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A few small ants wandering over a UI panel (draws on top of its buttons). They scatter
// from the mouse cursor, so they react when you reach for a button, but slowly enough to be
// caught: clicking an ant squashes it into a splat whose goo drips down the screen for a few
// seconds, and a new ant wanders in later. Runs on unscaled time: the menus that use it are
// shown while the game is paused.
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

    class Drip
    {
        public RectTransform rect;
        public float length, maxLength, speed;
    }

    class Splat
    {
        public RectTransform root;
        public CanvasGroup group;
        public readonly List<Drip> drips = new List<Drip>();
        public float age;
    }

    // Clicks on an ant image are forwarded here.
    class AntClick : MonoBehaviour, IPointerClickHandler
    {
        public Action onClick;
        public void OnPointerClick(PointerEventData e) => onClick?.Invoke();
    }

    const float AvoidRadius = 80f;
    const float FleeBoost = 2.2f;
    const float Margin = 14f;
    const float SplatLife = 7f;
    const float SplatFade = 1.5f;
    const float RespawnDelay = 9f;

    readonly List<Ant> ants = new List<Ant>();
    readonly List<Splat> splats = new List<Splat>();
    readonly List<float> respawns = new List<float>();   // unscaled times at which an ant returns
    RectTransform area, gooLayer, antLayer;
    float antSize;
    bool placed;
    int splatCounter;

    // `target` is the panel the ants live on; the layers are added as its last children.
    public static CrawlingAnts Add(RectTransform target, int count, float sizePx = 40f)
    {
        var go = new GameObject("CrawlingAnts", typeof(RectTransform));
        go.transform.SetParent(target, false);
        var rt = (RectTransform)go.transform;
        Stretch(rt);
        var comp = go.AddComponent<CrawlingAnts>();
        comp.area = rt;
        comp.antSize = sizePx;
        comp.gooLayer = NewLayer("Goo", rt);
        comp.antLayer = NewLayer("Ants", rt);
        var rng = new System.Random(count * 7919 + target.name.GetHashCode());
        for (int i = 0; i < count; i++) comp.SpawnAnt(rng);
        return comp;
    }

    static RectTransform NewLayer(string name, RectTransform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        Stretch(rt);
        return rt;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    void SpawnAnt(System.Random rng)
    {
        var img = new GameObject("Ant", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        img.transform.SetParent(antLayer, false);
        img.sprite = SovietTextures.Ant(0);
        img.raycastTarget = true;
        img.rectTransform.sizeDelta = new Vector2(antSize, antSize);
        var ant = new Ant
        {
            image = img,
            heading = (float)(rng.NextDouble() * Mathf.PI * 2.0),
            speed = 28f + (float)rng.NextDouble() * 34f,
            phase = (float)rng.NextDouble() * 100f,
        };
        img.gameObject.AddComponent<AntClick>().onClick = () => Pop(ant);
        ants.Add(ant);
        if (placed) PlaceOnEdge(ant);
    }

    // New ants walk in from a random edge, heading inward.
    void PlaceOnEdge(Ant a)
    {
        Rect r = area.rect;
        switch (UnityEngine.Random.Range(0, 4))
        {
            case 0: a.position = new Vector2(r.xMin, UnityEngine.Random.Range(r.yMin, r.yMax)); break;
            case 1: a.position = new Vector2(r.xMax, UnityEngine.Random.Range(r.yMin, r.yMax)); break;
            case 2: a.position = new Vector2(UnityEngine.Random.Range(r.xMin, r.xMax), r.yMin); break;
            default: a.position = new Vector2(UnityEngine.Random.Range(r.xMin, r.xMax), r.yMax); break;
        }
        Vector2 to = r.center - a.position;
        a.heading = Mathf.Atan2(to.y, to.x);
    }

    void Pop(Ant ant)
    {
        if (!ants.Remove(ant)) return;
        Sfx.Play2D(Sfx.Id.Squash);
        MakeSplat(ant.position);
        Destroy(ant.image.gameObject);
        respawns.Add(Time.unscaledTime + RespawnDelay);
    }

    void MakeSplat(Vector2 at)
    {
        var splat = new Splat();
        var go = new GameObject("Splat", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(gooLayer, false);
        splat.root = (RectTransform)go.transform;
        splat.root.anchorMin = splat.root.anchorMax = new Vector2(0.5f, 0.5f);
        splat.root.anchoredPosition = at;
        splat.root.sizeDelta = Vector2.zero;
        splat.group = go.GetComponent<CanvasGroup>();
        splat.group.blocksRaycasts = false;
        splat.group.interactable = false;

        // Drips start inside the puddle and creep downward, slowing down as they go.
        int drips = UnityEngine.Random.Range(3, 6);
        for (int i = 0; i < drips; i++)
        {
            var d = UIFactory.Image("Drip", splat.root, Color.white);
            d.sprite = SovietTextures.Drip();
            d.type = Image.Type.Sliced;
            d.raycastTarget = false;
            var rt = d.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(-antSize * 0.45f, antSize * 0.45f), UnityEngine.Random.Range(-4f, 6f));
            float width = UnityEngine.Random.Range(4f, 8f);
            rt.sizeDelta = new Vector2(width, 14f);
            splat.drips.Add(new Drip
            {
                rect = rt,
                length = 14f,
                maxLength = UnityEngine.Random.Range(50f, 160f),
                speed = UnityEngine.Random.Range(18f, 45f),
            });
        }
        // Puddle drawn last: it covers where the drips begin.
        var puddle = UIFactory.Image("Puddle", splat.root, Color.white);
        puddle.sprite = SovietTextures.Splat(splatCounter++);
        puddle.raycastTarget = false;
        puddle.rectTransform.sizeDelta = new Vector2(antSize * 2.8f, antSize * 2.8f);
        puddle.rectTransform.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 360f));

        splat.root.localScale = Vector3.one * 0.35f;
        splats.Add(splat);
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
                a.position = new Vector2(UnityEngine.Random.Range(r.xMin + Margin, r.xMax - Margin), UnityEngine.Random.Range(r.yMin + Margin, r.yMax - Margin));
        }

        UpdateSplats(dt);

        for (int i = respawns.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime < respawns[i]) continue;
            respawns.RemoveAt(i);
            SpawnAnt(new System.Random(UnityEngine.Random.Range(0, int.MaxValue)));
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
                    a.heading = Mathf.MoveTowardsAngle(a.heading * Mathf.Rad2Deg, want, 420f * dt) * Mathf.Deg2Rad;
                    boost = FleeBoost;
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

    void UpdateSplats(float dt)
    {
        for (int i = splats.Count - 1; i >= 0; i--)
        {
            var s = splats[i];
            s.age += dt;

            // Pop-in with a little overshoot.
            float pop = Mathf.Clamp01(s.age / 0.14f);
            float scale = Mathf.Lerp(0.35f, 1f, pop) + Mathf.Sin(pop * Mathf.PI) * 0.18f;
            s.root.localScale = new Vector3(scale, scale, 1f);

            foreach (var d in s.drips)
            {
                if (d.length >= d.maxLength) continue;
                d.length = Mathf.Min(d.maxLength, d.length + d.speed * dt);
                d.speed *= Mathf.Max(0f, 1f - 0.28f * dt);       // creeping slower as the goo thins out
                d.rect.sizeDelta = new Vector2(d.rect.sizeDelta.x, d.length);
            }

            s.group.alpha = Mathf.Clamp01((SplatLife + SplatFade - s.age) / SplatFade);
            if (s.age >= SplatLife + SplatFade)
            {
                Destroy(s.root.gameObject);
                splats.RemoveAt(i);
            }
        }
    }
}
