using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Procedural visuals of the command-center mini-nuke (Docs/Design/COMMAND_CENTER_NUKE.md): missile smoke trail,
// warning siren, flash, shockwave ring, mushroom cloud, scorched ground and lingering fire. Everything is billboard
// sprites (pooled) plus one ground mesh per crater, no assets. Created on first use.
public class NukeFx : MonoBehaviour
{
    static NukeFx instance;
    public static NukeFx Get()
    {
        if (instance == null) instance = new GameObject("NukeFx").AddComponent<NukeFx>();
        return instance;
    }

    const int MaxPuffs = 1100;
    const float ColumnTime = 7f;            // seconds the column / cap keep growing
    const float LingerTime = 90f;           // fire and smoke on the crater

    class Puff
    {
        public SpriteRenderer sr;
        public Vector3 vel;
        public float age, life, size0, size1, drag, rise;
        public Color c0, c1;
        public bool flat;
    }

    class Blast
    {
        public Vector3 center;
        public float radius, age, shake;
        public float ringAge;
        public SpriteRenderer ring;
        public bool fireball;
    }

    readonly List<Puff> active = new List<Puff>();
    readonly Stack<Puff> pool = new Stack<Puff>();
    readonly List<Blast> blasts = new List<Blast>();
    readonly List<GameObject> craters = new List<GameObject>();
    Sprite softSprite, ringSprite;
    Image flashImage;
    float flashAlpha;
    AudioSource siren;
    static AudioClip sirenClip;

    // ---------- Public API ----------

    // A puff of smoke / fire at a point (missile trail, debris). Colours are alpha-blended.
    public static void SpawnPuff(Vector3 pos, Vector3 vel, float size0, float size1, float life, Color c0, Color c1, float drag = 1f, float rise = 0f)
        => Get().Spawn(pos, vel, size0, size1, life, c0, c1, drag, rise, false);

    public static void Trail(Vector3 pos, Vector3 dir)
    {
        var fx = Get();
        Vector3 jitter = Random.insideUnitSphere * 0.8f;
        fx.Spawn(pos + jitter, -dir * 6f + Random.insideUnitSphere * 2f, 3.5f, 20f, 9f, new Color(0.9f, 0.9f, 0.9f, 0.7f), new Color(0.6f, 0.6f, 0.62f, 0f), 0.6f, 0.3f, false);
        fx.Spawn(pos, -dir * 10f, 7f, 2f, 0.3f, new Color(1f, 0.85f, 0.4f, 1f), new Color(1f, 0.3f, 0.05f, 0f), 2f, 0f, false);
    }

    // Warning siren at 'pos' for 'seconds': a recorded civil-defence siren (Resources/Sfx/nuke_siren, public domain,
    // see SFX_AND_LICENSES.md); falls back to a generated tone if the clip is missing. Fades out instead of a hard cut.
    public static void StartSiren(Vector3 pos, float seconds)
    {
        var fx = Get();
        if (fx.siren == null)
        {
            var go = new GameObject("NukeSiren");
            go.transform.SetParent(fx.transform, false);
            fx.siren = go.AddComponent<AudioSource>();
            fx.siren.loop = true;
            fx.siren.spatialBlend = 0.35f;
            fx.siren.minDistance = 60f;
            fx.siren.maxDistance = 1400f;
            fx.siren.rolloffMode = AudioRolloffMode.Linear;
            fx.siren.dopplerLevel = 0f;
        }
        if (sirenClip == null) sirenClip = Resources.Load<AudioClip>("Sfx/nuke_siren");
        if (sirenClip == null) sirenClip = MakeSirenClip();
        fx.siren.transform.position = pos;
        fx.siren.clip = sirenClip;
        fx.sirenFade = 1f;
        fx.sirenStopping = false;
        fx.siren.volume = SirenVolume * Sfx.MasterVolume;
        fx.siren.time = 0f;
        fx.siren.Play();
        fx.CancelInvoke(nameof(StopSiren));
        fx.Invoke(nameof(StopSiren), seconds);
    }

    const float SirenVolume = 0.8f, SirenFadeTime = 1.6f;
    float sirenFade;
    bool sirenStopping;

    // Stop now (detonation, cancelled flight): fades out over SirenFadeTime. ClearAll cuts it hard.
    public static void StopSirenNow()
    {
        if (instance == null || instance.siren == null) return;
        instance.CancelInvoke(nameof(StopSiren));
        instance.StopSiren();
    }

    void StopSiren()
    {
        if (siren != null && siren.isPlaying) sirenStopping = true;
    }

    void StepSiren(float dt)
    {
        if (siren == null || !siren.isPlaying) return;
        if (sirenStopping)
        {
            sirenFade = Mathf.MoveTowards(sirenFade, 0f, dt / SirenFadeTime);
            if (sirenFade <= 0f) { siren.Stop(); sirenStopping = false; }
        }
        siren.volume = SirenVolume * Sfx.MasterVolume * sirenFade;
    }

    // Detonation: flash, shock ring, mushroom, scorch. strength scale comes from the radius (160 m = 1).
    public static void Detonate(Vector3 center, float radius)
    {
        var fx = Get();
        var b = new Blast { center = center, radius = radius };
        fx.blasts.Add(b);
        fx.MakeScorch(center, radius);

        // Camera: flash and shake by distance to the viewer.
        var cam = Camera.main;
        if (cam != null)
        {
            float d = Vector3.Distance(cam.transform.position, center);
            float k = Mathf.Clamp01(1.4f - d / 1800f);
            Vector3 dir = (center - cam.transform.position).normalized;
            float facing = Vector3.Dot(cam.transform.forward, dir);
            if (d < 450f) facing = 1f;
            float flash = k * Mathf.Clamp01(facing * 1.5f + 0.3f);
            fx.flashAlpha = Mathf.Max(fx.flashAlpha, Mathf.Clamp01(flash * 1.1f));
            b.shake = k;
            var game = GameManager.Instance;
            if (game != null && game.cameraFollow != null && k > 0f) game.cameraFollow.Shake(Mathf.Clamp01(k * 1.2f));
        }
        Sfx.Play(Sfx.Id.Explosion, center, 1f, 0.5f);
        Sfx.Play2D(Sfx.Id.Explosion, 0.8f, 0.4f);
    }

    public static void ClearAll()
    {
        if (instance == null) return;
        foreach (var p in instance.active) { p.sr.gameObject.SetActive(false); instance.pool.Push(p); }
        instance.active.Clear();
        instance.blasts.Clear();
        foreach (var c in instance.craters) if (c != null) Destroy(c);
        instance.craters.Clear();
        instance.flashAlpha = 0f;
        if (instance.siren != null) instance.siren.Stop();
        instance.CancelInvoke(nameof(StopSiren));
    }

    // ---------- Frame ----------

    void Update()
    {
        float dt = Time.deltaTime;
        StepSiren(Time.unscaledDeltaTime);
        var cam = Camera.main;
        Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;

        for (int i = blasts.Count - 1; i >= 0; i--)
        {
            var b = blasts[i];
            float before = b.age;
            b.age += dt;
            StepBlast(b, before, dt);
            if (b.age > ColumnTime + LingerTime)
            {
                if (b.ring != null) Destroy(b.ring.gameObject);
                blasts.RemoveAt(i);
            }
        }

        for (int i = active.Count - 1; i >= 0; i--)
        {
            var p = active[i];
            p.age += dt;
            if (p.age >= p.life)
            {
                p.sr.gameObject.SetActive(false);
                pool.Push(p);
                active[i] = active[active.Count - 1];
                active.RemoveAt(i);
                continue;
            }
            float t = p.age / p.life;
            var tr = p.sr.transform;
            tr.position += p.vel * dt;
            p.vel *= Mathf.Exp(-p.drag * dt);
            p.vel.y += p.rise * dt;
            float size = Mathf.Lerp(p.size0, p.size1, Mathf.Sqrt(t));
            tr.localScale = new Vector3(size, size, 1f);
            if (!p.flat) tr.rotation = face;
            Color c = Color.Lerp(p.c0, p.c1, t);
            p.sr.color = c;
        }

        UpdateFlash();
    }

    void StepBlast(Blast b, float before, float dt)
    {
        float s = Mathf.Clamp(b.radius / 160f, 0.4f, 3f);
        float t = b.age;
        if (b.shake > 0f && t < 2.5f)
        {
            var game = GameManager.Instance;
            if (game != null && game.cameraFollow != null) game.cameraFollow.Shake(0.05f * b.shake * (1f - t / 2.5f));
        }

        // Flash sprite and fireball burst once.
        if (!b.fireball)
        {
            b.fireball = true;
            Spawn(b.center + Vector3.up * 40f * s, Vector3.zero, 60f * s, 520f * s, 0.9f, new Color(1f, 0.97f, 0.8f, 1f), new Color(1f, 0.85f, 0.4f, 0f), 0f, 0f, false);
            for (int i = 0; i < 34; i++)
            {
                Vector3 v = Random.onUnitSphere;
                v.y = Mathf.Abs(v.y) * 0.8f + 0.1f;
                Spawn(b.center + Vector3.up * 20f * s + Random.insideUnitSphere * 10f * s, v * Random.Range(20f, 75f) * s, 35f * s, 170f * s, Random.Range(5f, 8f),
                    new Color(1f, 0.75f, 0.25f, 0.95f), new Color(0.3f, 0.12f, 0.05f, 0f), 0.6f, 6f, false);
            }
            // Shock ring on the ground.
            var go = new GameObject("NukeRing");
            go.transform.position = b.center + Vector3.up * 1.2f;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            b.ring = go.AddComponent<SpriteRenderer>();
            b.ring.sprite = RingSprite();
            b.ring.color = new Color(1f, 0.95f, 0.8f, 0.9f);
        }

        // Ring: radius grows to 1.5 * blast radius in 3.2 s; dust skirt rides on it.
        if (b.ring != null)
        {
            b.ringAge += dt;
            float rt = b.ringAge / 3.2f;
            if (rt >= 1f) { Destroy(b.ring.gameObject); b.ring = null; }
            else
            {
                float diameter = Mathf.Lerp(20f, b.radius * 3f, 1f - (1f - rt) * (1f - rt));
                b.ring.transform.localScale = new Vector3(diameter, diameter, 1f);
                b.ring.color = new Color(1f, 0.93f, 0.75f, 0.85f * (1f - rt));
                for (int k = 0; k < 2; k++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 pos = b.center + dir * diameter * 0.5f + Vector3.up * 3f;
                    Spawn(pos, dir * 14f * s + Vector3.up * 3f, 20f * s, 70f * s, 4f, new Color(0.62f, 0.5f, 0.38f, 0.55f), new Color(0.4f, 0.34f, 0.28f, 0f), 0.7f, 2f, false);
                }
            }
        }

        // Column and cap.
        if (t < ColumnTime)
        {
            float head = 460f * s * (1f - Mathf.Exp(-t / 2.4f));
            float capR = Mathf.Lerp(18f, 130f, Mathf.Clamp01(t / ColumnTime)) * s;
            int perFrame = Mathf.Max(1, Mathf.RoundToInt(dt * 45f));
            for (int i = 0; i < perFrame; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float rr = capR * Mathf.Sqrt(Random.value);
                Vector3 pos = b.center + Vector3.up * (head + Random.Range(-12f, 12f) * s) + radial * rr;
                float hot = 1f - Mathf.Clamp01(t / ColumnTime);
                Spawn(pos, radial * 6f * s + Vector3.up * 4f, 38f * s, 125f * s, 13f,
                    Color.Lerp(new Color(0.33f, 0.26f, 0.22f, 0.9f), new Color(1f, 0.6f, 0.2f, 0.95f), hot), new Color(0.2f, 0.18f, 0.17f, 0f), 0.35f, 1.5f, false);
            }
            int stem = Mathf.Max(1, Mathf.RoundToInt(dt * 30f));
            for (int i = 0; i < stem; i++)
            {
                float y = Random.value * head * 0.92f;
                Vector2 c = Random.insideUnitCircle * (12f + 10f * y / Mathf.Max(1f, head)) * s;
                Spawn(b.center + new Vector3(c.x, y, c.y), new Vector3(-c.x, 0f, -c.y) * 0.2f + Vector3.up * 8f, 22f * s, 62f * s, 10f,
                    new Color(0.42f, 0.33f, 0.27f, 0.85f), new Color(0.18f, 0.17f, 0.16f, 0f), 0.4f, 1f, false);
            }
        }

        // Lingering fire and smoke on the crater.
        if (t > 2f && t < ColumnTime + LingerTime)
        {
            float fade = 1f - Mathf.Clamp01((t - 2f) / (ColumnTime + LingerTime - 2f));
            int n = Random.value < dt * 10f * fade ? 1 : 0;
            if (Random.value < dt * 4f * fade) n++;
            for (int i = 0; i < n; i++)
            {
                Vector2 c = Random.insideUnitCircle * b.radius * 0.55f;
                Vector3 pos = b.center + new Vector3(c.x, 0.5f, c.y);
                var ants = AntManager.Instance;
                if (ants != null) pos.y = ants.GroundHeight(pos) + 0.8f;
                if (Random.value < 0.5f)
                    Spawn(pos, Vector3.up * 3f, 5f * s, 11f * s, Random.Range(1f, 1.8f), new Color(1f, 0.6f, 0.15f, 0.9f), new Color(0.8f, 0.15f, 0.02f, 0f), 0.5f, 5f, false);
                Spawn(pos + Vector3.up, new Vector3(2f, 4f, 1f), 7f * s, 36f * s, Random.Range(6f, 10f), new Color(0.22f, 0.21f, 0.2f, 0.55f), new Color(0.3f, 0.3f, 0.3f, 0f), 0.3f, 2.5f, false);
            }
        }
    }

    // ---------- Pool ----------

    void Spawn(Vector3 pos, Vector3 vel, float size0, float size1, float life, Color c0, Color c1, float drag, float rise, bool flat)
    {
        if (active.Count >= MaxPuffs) return;
        Puff p;
        if (pool.Count > 0) p = pool.Pop();
        else
        {
            var go = new GameObject("Puff");
            go.transform.SetParent(transform, false);
            p = new Puff { sr = go.AddComponent<SpriteRenderer>() };
            p.sr.sprite = SoftSprite();
        }
        p.sr.gameObject.SetActive(true);
        p.sr.transform.position = pos;
        p.vel = vel;
        p.age = 0f;
        p.life = Mathf.Max(0.05f, life);
        p.size0 = size0; p.size1 = size1;
        p.c0 = c0; p.c1 = c1;
        p.drag = drag; p.rise = rise; p.flat = flat;
        p.sr.color = c0;
        active.Add(p);
    }

    Sprite SoftSprite()
    {
        if (softSprite != null) return softSprite;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "NukePuff" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float noise = Mathf.PerlinNoise(x * 0.17f, y * 0.17f);
            float a = Mathf.Clamp01(1f - r * (0.9f + 0.25f * noise));
            a = a * a * (3f - 2f * a);
            px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply();
        softSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return softSprite;
    }

    Sprite RingSprite()
    {
        if (ringSprite != null) return ringSprite;
        const int n = 256;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "NukeRing" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = r > 1f ? 0f : r > 0.86f ? 1f - (r - 0.86f) / 0.14f : Mathf.Clamp01((r - 0.6f) / 0.26f) * 0.35f;
            px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply();
        ringSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return ringSprite;
    }

    // ---------- Scorched ground ----------

    // A disc of burnt ground that follows the terrain (vertex-coloured, alpha falls off to the edge, ragged rim).
    void MakeScorch(Vector3 center, float radius)
    {
        const int rings = 22, segs = 48;
        var verts = new List<Vector3>();
        var cols = new List<Color32>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        var ants = AntManager.Instance;
        float seed = Random.value * 100f;
        verts.Add(center);
        cols.Add(new Color32(8, 6, 5, 235));
        uvs.Add(new Vector2(0.5f, 0.5f));
        for (int r = 1; r <= rings; r++)
        for (int s = 0; s < segs; s++)
        {
            float ang = s / (float)segs * Mathf.PI * 2f;
            float rim = 1f + 0.18f * (Mathf.PerlinNoise(seed + Mathf.Cos(ang) * 2f + 5f, seed + Mathf.Sin(ang) * 2f + 5f) - 0.5f) * 2f;
            float rad = r / (float)rings * radius * 1.05f * rim;
            Vector3 p = center + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
            p.y = (ants != null ? ants.GroundHeight(p) : center.y) + 0.35f;
            float k = r / (float)rings;
            float blotch = Mathf.PerlinNoise(seed + p.x * 0.06f, seed + p.z * 0.06f);
            float a = Mathf.Clamp01((1f - k * k) * (0.75f + 0.5f * blotch)) * 0.92f;
            verts.Add(p);
            cols.Add(new Color32(10, 8, 6, (byte)(a * 255f)));
            uvs.Add(new Vector2(0.5f, 0.5f));
        }
        for (int s = 0; s < segs; s++)
        {
            int a = 1 + s, b = 1 + (s + 1) % segs;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int r = 1; r < rings; r++)
        for (int s = 0; s < segs; s++)
        {
            int a = 1 + (r - 1) * segs + s, b = 1 + (r - 1) * segs + (s + 1) % segs;
            int c = 1 + r * segs + s, d = 1 + r * segs + (s + 1) % segs;
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(b); tris.Add(d); tris.Add(c);
        }
        var mesh = new Mesh { name = "NukeScorch", indexFormat = UnityEngine.Rendering.IndexFormat.UInt16 };
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        var go = new GameObject("NukeScorch");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "NukeScorch", mainTexture = Texture2D.whiteTexture };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        craters.Add(go);
        while (craters.Count > 4) { if (craters[0] != null) Destroy(craters[0]); craters.RemoveAt(0); }
    }

    // ---------- Screen flash ----------

    void UpdateFlash()
    {
        if (flashAlpha <= 0.001f)
        {
            if (flashImage != null && flashImage.gameObject.activeSelf) flashImage.gameObject.SetActive(false);
            return;
        }
        if (flashImage == null)
        {
            var canvasGo = new GameObject("NukeFlashCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4000;
            var imgGo = new GameObject("Flash", typeof(RectTransform));
            imgGo.transform.SetParent(canvasGo.transform, false);
            flashImage = imgGo.AddComponent<Image>();
            flashImage.raycastTarget = false;
            var rt = flashImage.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
        if (!flashImage.gameObject.activeSelf) flashImage.gameObject.SetActive(true);
        flashImage.color = new Color(1f, 0.97f, 0.88f, Mathf.Clamp01(flashAlpha));
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 0.45f);
    }

    // ---------- Siren clip ----------

    static AudioClip MakeSirenClip()
    {
        const int rate = 22050;
        const float length = 2.4f;
        int n = Mathf.RoundToInt(rate * length);
        var data = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float tri = 1f - Mathf.Abs(t * 2f - 1f);            // 0 -> 1 -> 0: seamless loop
            float freq = Mathf.Lerp(440f, 880f, tri);
            phase += freq / rate;
            float tone = Mathf.Sin(phase * Mathf.PI * 2f) + 0.35f * Mathf.Sin(phase * Mathf.PI * 4f);
            data[i] = tone * 0.45f;
        }
        var clip = AudioClip.Create("NukeSiren", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
