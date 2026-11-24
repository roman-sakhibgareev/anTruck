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

    public enum Style { Nuke, Heavy, Bomblet, Thermo }   // Thermo: thermobaric (fuel-air) Iskander Mk2, Heavy-like with a big pale fireball and a pressure ring

    const int MaxPuffs = 5200;
    const float Slow = 1.6f;                // the tactical nuke plays in slow motion relative to the other warheads
    const float ColumnTime = 11f;            // seconds the column / cap keep growing
    const float LingerTime = 140f;           // fire and smoke on the crater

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
        public Style style;
        // Shock front: grows to waveMax, damaging scenery slice by slice (MapDestructibles.Wave).
        public float waveMax, prevFront, waveTick, wavePeak;
        public HashSet<PoiBuilding> waveBuildings;
        // The blast reaches the camera at the speed of sound: flash first, then the thump and shake.
        public float camDist, arriveAt;
        public bool arrived;
        public Light light;
        public SpriteRenderer halo;
        public float haloAge = -1f;
    }
    const float SoundSpeed = 340f;

    static void Kill(Blast b)
    {
        if (b.ring != null) Destroy(b.ring.gameObject);
        if (b.halo != null) Destroy(b.halo.gameObject);
        if (b.light != null) Destroy(b.light.gameObject);
    }

    // Burning ground: flames and smoke on a disc, and a damage tick on ants and trucks standing in it.
    class Fire
    {
        public Vector3 center;
        public float radius, age, life, tick, emit;
        public int sourceId;
        public float pct;       // share of max HP burned per second (ants, hills)
    }
    readonly List<Fire> fires = new List<Fire>();
    readonly List<AntManager.Ant> fireHits = new List<AntManager.Ant>();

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

    // Exhaust of a flying missile between two frames: a hot, short-lived flame plus a fat smoke column that spreads,
    // greys and hangs in the air for ~20 s (so the whole arc stays drawn in the sky). lowAir (0..1) thickens the smoke
    // near the ground where the plume is densest.
    public static void TrailSegment(Vector3 a, Vector3 b, WarheadKind kind, float lowAir)
    {
        var fx = Get();
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return;
        Vector3 dir = d / len;
        float size = WarheadInfo.Base(kind) == WarheadKind.Iskander ? 0.75f : 1f;
        int n = Mathf.Clamp(Mathf.CeilToInt(len / 3.2f), 1, 24);
        for (int i = 0; i < n; i++)
        {
            Vector3 pos = a + d * ((i + Random.value) / n);
            Vector3 side = Random.insideUnitSphere;
            // fire: a bright jet along the first ~gap metres behind the nozzle, narrowing as it goes; smoke only starts after it
            float gap = 24f * size;
            float f = Random.value;
            Vector3 fpos = pos - dir * (f * gap);
            fx.Spawn(fpos, -dir * 14f, 9f * size * (1f - 0.55f * f), 2.5f, 0.28f, new Color(1f, 0.82f, 0.4f, 0.95f), new Color(1f, 0.3f, 0.05f, 0f), 2.5f, 0f, false);
            if (Random.value < 0.5f)
                fx.Spawn(fpos + side * 0.5f, -dir * 22f + side * 6f, 4f * size, 1f, 0.5f, new Color(1f, 0.55f, 0.15f, 0.8f), new Color(0.8f, 0.2f, 0.05f, 0f), 2f, 0f, false);
            // smoke: starts dense white-grey, grows wide, drifts with the wind, fades slowly
            float thick = 0.55f + 0.35f * lowAir;
            fx.Spawn(pos - dir * (gap + Random.value * 4f) + side * 0.6f, -dir * 5f + side * 3f, 5f * size, Random.Range(26f, 40f) * size, Random.Range(14f, 22f),
                new Color(0.93f, 0.92f, 0.9f, thick), new Color(0.58f, 0.58f, 0.6f, 0f), 0.5f, 0.35f, false);
            if (Random.value < 0.25f)   // sparks / burning flecks thrown out sideways
                fx.Spawn(pos, -dir * 10f + side * 12f, 1.4f, 0.4f, Random.Range(0.6f, 1.3f), new Color(1f, 0.9f, 0.5f, 1f), new Color(1f, 0.4f, 0.1f, 0f), 0.8f, -6f, false);
        }
    }

    // The cluster carrier opens: flash, expanding smoke ring and a scatter of sparks at 'at'.
    public static void Burst(Vector3 at, Vector3 target)
    {
        var fx = Get();
        fx.Spawn(at, Vector3.zero, 12f, 90f, 0.5f, new Color(1f, 0.95f, 0.7f, 1f), new Color(1f, 0.6f, 0.2f, 0f), 0f, 0f, false);
        for (int i = 0; i < 40; i++)
        {
            Vector3 v = Random.onUnitSphere * Random.Range(20f, 70f);
            fx.Spawn(at, v, 6f, 30f, Random.Range(1.5f, 3f), new Color(0.9f, 0.85f, 0.8f, 0.7f), new Color(0.5f, 0.5f, 0.5f, 0f), 1.2f, -2f, false);
        }
    }

    // Burning ground at a blast: lasts 'seconds', burns ants and trucks inside, leaves flames and smoke.
    public static void AddFire(Vector3 center, float radius, float seconds, int sourceId, float pctPerSecond = 0.02f)
    {
        var fx = Get();
        if (fx.fires.Count > 90) fx.fires.RemoveAt(0);
        fx.fires.Add(new Fire { center = center, radius = radius, life = seconds, sourceId = sourceId, pct = pctPerSecond });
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
    public static void Detonate(Vector3 center, float radius, Style style = Style.Nuke)
    {
        var fx = Get();
        var b = new Blast { center = center, radius = radius, style = style };
        fx.blasts.Add(b);
        fx.MakeScorch(center, style == Style.Bomblet ? radius * 0.8f : radius * (style == Style.Heavy || style == Style.Thermo ? 1.2f : 1f), style == Style.Bomblet);
        float power = style == Style.Nuke ? 1f : style == Style.Heavy ? 0.45f : style == Style.Thermo ? 0.6f : 0.12f;

        // Camera: flash and shake by distance to the viewer.
        var cam = Camera.main;
        if (cam != null)
        {
            float d = Vector3.Distance(cam.transform.position, center);
            float k = Mathf.Clamp01(1.4f - d / (style == Style.Nuke ? 1800f : style == Style.Heavy ? 900f : style == Style.Thermo ? 1100f : 350f)) * power;
            Vector3 dir = (center - cam.transform.position).normalized;
            float facing = Vector3.Dot(cam.transform.forward, dir);
            if (d < 450f) facing = 1f;
            float flash = k * Mathf.Clamp01(facing * 1.5f + 0.3f);
            fx.flashAlpha = Mathf.Max(fx.flashAlpha, Mathf.Clamp01(flash * 1.1f));
            b.shake = k;
            b.camDist = d;
            b.arriveAt = style == Style.Bomblet ? 0f : Mathf.Min(d, 1500f) / SoundSpeed;
            // Close blasts shake at once; far ones when the sound and pressure arrive (StepBlast).
            if (b.arriveAt < 0.15f) b.arrived = true;
            var game = GameManager.Instance;
            if (b.arrived && game != null && game.cameraFollow != null && k > 0f) game.cameraFollow.Shake(Mathf.Clamp01(k * 1.2f));
            else if (!b.arrived && style == Style.Nuke && game != null && game.cameraFollow != null && k > 0f) game.cameraFollow.Shake(Mathf.Clamp01(k * 0.3f));
        }
        else b.arrived = true;
        bool bomblet = style == Style.Bomblet;   // bomblets: random pitch and volume so 28 blasts do not stack into one tone
        Sfx.Play(Sfx.Id.Explosion, center, bomblet ? Random.Range(0.55f, 0.9f) : 1f,
            bomblet ? Random.Range(0.85f, 1.45f) : style == Style.Nuke ? 0.5f : style == Style.Heavy ? 0.7f : 1.1f);
        if (style != Style.Bomblet && b.arrived) Sfx.Play2D(Sfx.Id.Explosion, style == Style.Nuke ? 0.8f : 0.5f, style == Style.Nuke ? 0.4f : 0.6f);
    }

    public static void ClearAll()
    {
        if (instance == null) return;
        foreach (var p in instance.active) { p.sr.gameObject.SetActive(false); instance.pool.Push(p); }
        instance.active.Clear();
        foreach (var b in instance.blasts) Kill(b);
        instance.blasts.Clear();
        instance.fires.Clear();
        RadiationZones.Clear();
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
        RadiationZones.Step(dt);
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
                Kill(b);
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

        StepFires(dt);
        UpdateFlash();
    }

    // Burning ground: flames and smoke; every half second the ants and trucks inside catch fire.
    void StepFires(float dt)
    {
        for (int i = fires.Count - 1; i >= 0; i--)
        {
            var f = fires[i];
            f.age += dt;
            if (f.age >= f.life) { fires.RemoveAt(i); continue; }
            float fade = Mathf.Clamp01((f.life - f.age) / (f.life * 0.3f));    // weaker in the last 30 %
            float area = Mathf.PI * f.radius * f.radius;
            f.emit += dt * Mathf.Clamp(area * 0.0006f, 0.6f, 24f) * fade;
            float flame = 2.5f + f.radius * 0.05f;
            while (f.emit >= 1f)
            {
                f.emit -= 1f;
                Vector2 c = Random.insideUnitCircle * f.radius;
                Vector3 pos = f.center + new Vector3(c.x, 0.5f, c.y);
                var ants = AntManager.Instance;
                if (ants != null) pos.y = ants.GroundHeight(pos) + 0.6f;
                Spawn(pos, new Vector3(Random.Range(-1f, 1f), 3f, Random.Range(-1f, 1f)), flame, flame * 2.4f, Random.Range(0.9f, 1.7f),
                    new Color(1f, 0.62f, 0.15f, 0.95f), new Color(0.85f, 0.15f, 0.02f, 0f), 0.6f, 5f, false);
                if (Random.value < 0.4f)
                    Spawn(pos + Vector3.up * 2f, new Vector3(Random.Range(-2f, 2f), 5f, Random.Range(-2f, 2f)), flame * 1.6f, flame * 7f, Random.Range(5f, 9f),
                        new Color(0.2f, 0.19f, 0.18f, 0.55f), new Color(0.3f, 0.3f, 0.3f, 0f), 0.3f, 2.5f, false);
            }
            f.tick -= dt;
            if (f.tick > 0f) continue;
            f.tick = 0.5f;
            var antMgr = AntManager.Instance;
            if (antMgr != null)
            {
                fireHits.Clear();
                antMgr.QueryRadius(f.center, f.radius, fireHits);
                // Burning is a share of the victim's max HP per second (flames only for show on top).
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Fire;
                for (int k = 0; k < fireHits.Count; k++)
                {
                    var ant = fireHits[k];
                    if (!ant.alive) continue;
                    ant.manualLoot = true;   // nuke / Iskander / cluster kills never pull their orbs in
                    antMgr.ApplyBurn(ant, 3f, 0.05f, f.sourceId);
                    WorldActions.ApplyDamage(ant.id, ant.maxHealth * f.pct * 0.5f * fade, f.sourceId);
                }
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
            }
            if (AnthillSystem.Instance != null)
            {
                BiomassSystem.ManualDrops = true;
                AnthillSystem.Instance.BurnHillsPercent(f.center, f.radius, f.pct * 0.5f * fade, 2f, f.sourceId);
                BiomassSystem.ManualDrops = false;
            }
            foreach (var truck in TruckEntity.All)
            {
                if (truck == null || !truck.IsAlive || truck.Health == null) continue;
                Vector3 d = truck.transform.position - f.center;
                d.y = 0f;
                if (d.magnitude > f.radius) continue;
                WorldActions.ApplyDamage(truck.Id, truck.Health.Max * 0.006f * fade, 0);
            }
        }
    }

    void StepBlast(Blast b, float before, float dt)
    {
        float s = b.style == Style.Bomblet ? Mathf.Max(0.08f, b.radius / 160f) : Mathf.Clamp(b.radius / 160f, 0.4f, 3f);
        float t = b.age;
        if (!b.arrived && t >= b.arriveAt)
        {
            // The pressure wave and the sound reach the camera: heavy thump and a long rumble.
            b.arrived = true;
            var game = GameManager.Instance;
            if (game != null && game.cameraFollow != null && b.shake > 0f) game.cameraFollow.Shake(Mathf.Clamp01(b.shake * 1.5f));
            Sfx.Play2D(Sfx.Id.Explosion, 0.9f, b.style == Style.Nuke ? 0.35f : 0.55f);
            flashAlpha = Mathf.Max(flashAlpha, Mathf.Clamp01(b.shake * 0.25f));
        }
        float since = t - b.arriveAt;
        if (b.arrived && b.shake > 0f && since < 4f)
        {
            var game = GameManager.Instance;
            if (game != null && game.cameraFollow != null) game.cameraFollow.Shake(0.06f * b.shake * (1f - since / 4f));
        }

        if (!b.fireball)
        {
            b.fireball = true;
            bool nuke = b.style == Style.Nuke, heavy = (b.style == Style.Heavy || b.style == Style.Thermo);
            // Flash sprite and fireball.
            Spawn(b.center + Vector3.up * 40f * s, Vector3.zero, 60f * s, (nuke ? 520f : 420f) * s, nuke ? 1.5f : 0.7f, new Color(1f, 0.97f, 0.8f, 1f), new Color(1f, 0.85f, 0.4f, 0f), 0f, 0f, false);
            if (b.style == Style.Thermo)
            {
                // Thermobaric: a huge pale-orange dome that swells and cools, a white flash and a flat ground-hugging pressure ring.
                for (int i = 0; i < 26; i++)
                {
                    Vector3 v = Random.onUnitSphere; v.y = Mathf.Abs(v.y) * 0.6f;
                    Spawn(b.center + Vector3.up * 30f * s, v * Random.Range(30f, 85f) * s, 50f * s, 230f * s, Random.Range(2.2f, 3.6f),
                        new Color(1f, 0.9f, 0.6f, 0.9f), new Color(0.75f, 0.3f, 0.08f, 0f), 0.8f, 2f, false);
                }
                for (int i = 0; i < 36; i++)
                {
                    float ang = i / 36f * Mathf.PI * 2f;
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Spawn(b.center + radial * 6f + Vector3.up * 2f, radial * 120f * s, 26f * s, 70f * s, 1.6f, new Color(1f, 0.95f, 0.85f, 0.55f), new Color(0.9f, 0.7f, 0.5f, 0f), 0.3f, 0f, true);
                }
            }
            int balls = nuke ? 44 : heavy ? 30 : 8;
            for (int i = 0; i < balls; i++)
            {
                Vector3 v = Random.onUnitSphere;
                v.y = Mathf.Abs(v.y) * 0.8f + 0.1f;
                Spawn(b.center + Vector3.up * 20f * s + Random.insideUnitSphere * 10f * s, v * Random.Range(20f, 75f) * s, 35f * s, 170f * s, Random.Range(nuke ? 8f : 2.5f, nuke ? 13f : 4.5f),
                    new Color(1f, 0.75f, 0.25f, 0.95f), new Color(0.3f, 0.12f, 0.05f, 0f), 0.6f, 6f, false);
            }
            // Dirt and rock thrown up and out, falling back (negative rise = gravity), dark brown chunks.
            int dirt = nuke ? 90 : heavy ? 55 : 10;
            for (int i = 0; i < dirt; i++)
            {
                float ang = Random.value * Mathf.PI * 2f;
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 v = outward * Random.Range(25f, 120f) * s + Vector3.up * Random.Range(60f, 190f) * s;
                float sz = Random.Range(3f, 9f) * Mathf.Max(0.25f, s);
                Spawn(b.center + Vector3.up * 2f + outward * Random.Range(0f, 20f) * s, v, sz, sz * 1.3f, Random.Range(3f, 6f),
                    new Color(0.24f, 0.18f, 0.12f, 1f), new Color(0.2f, 0.16f, 0.12f, 0f), 0.05f, -120f * s - 25f, false);
            }
            if (nuke || heavy)
            {
                // Glowing embers thrown far and falling back, and the fireball's light on the whole scene.
                int embers = nuke ? 90 : 30;
                for (int i = 0; i < embers; i++)
                {
                    Vector3 v = Random.onUnitSphere;
                    v.y = Mathf.Abs(v.y) * 0.9f + 0.25f;
                    Spawn(b.center + Vector3.up * 15f * s, v * Random.Range(60f, 190f) * s, 4.5f * Mathf.Max(0.5f, s), 1.2f, Random.Range(3.5f, 7f),
                        new Color(1f, 0.92f, 0.6f, 1f), new Color(1f, 0.25f, 0.05f, 0f), 0.15f, -70f * s - 20f, false);
                }
                var lgo = new GameObject("NukeLight");
                lgo.transform.position = b.center + Vector3.up * 70f * s;
                b.light = lgo.AddComponent<Light>();
                b.light.type = LightType.Point;
                b.light.color = new Color(1f, 0.62f, 0.25f);
                b.light.range = (nuke ? 900f : 350f) * Mathf.Max(0.5f, s);
                b.light.intensity = nuke ? 14f : 6f;
                b.light.shadows = LightShadows.None;
                // Travelling shock front: knocks over trees and props well beyond the kill radius.
                b.waveMax = b.radius * (nuke ? 2.3f : 2f);
                b.wavePeak = nuke ? 2600f : 900f;
                b.prevFront = b.radius * 0.2f;
                if (nuke) b.waveBuildings = new HashSet<PoiBuilding>();
            }
            if (b.style != Style.Bomblet)
            {
                // Shock ring on the ground.
                var go = new GameObject("NukeRing");
                go.transform.position = b.center + Vector3.up * 1.2f;
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                b.ring = go.AddComponent<SpriteRenderer>();
                b.ring.sprite = RingSprite();
                b.ring.color = new Color(1f, 0.95f, 0.8f, 0.9f);
            }
        }

        // Light of the fireball: a hard flicker at first, then it dies down with the fire.
        if (b.light != null)
        {
            float fade = Mathf.Exp(-t / (b.style == Style.Nuke ? 5.5f : 1.6f));
            float baseI = b.style == Style.Nuke ? 14f : 6f;
            b.light.intensity = baseI * fade * (0.85f + 0.15f * Mathf.Sin(t * 37f)) + (t < ColumnTime + 20f ? 0.6f * Mathf.Exp(-t / 25f) : 0f);
            if (t > 70f) { Destroy(b.light.gameObject); b.light = null; }
        }

        // Ring: grows to the shock front radius with a dust wall on it; the front also breaks scenery as it passes.
        if (b.ring != null)
        {
            b.ringAge += dt;
            float ringTime = b.style == Style.Nuke ? 7.5f : 2.2f;
            float rt = b.ringAge / ringTime;
            float frontMax = b.waveMax > 0f ? b.waveMax : b.radius * 1.5f;
            if (rt >= 1f)
            {
                // Include the final rim even when a slow frame skips the last wave tick.
                if (b.waveBuildings != null) PoiSystem.Shockwave(b.center, frontMax, b.waveBuildings);
                Destroy(b.ring.gameObject); b.ring = null;
            }
            else
            {
                float front = Mathf.Lerp(10f, frontMax, 1f - (1f - rt) * (1f - rt));
                float diameter = front * 2f;
                b.ring.transform.localScale = new Vector3(diameter, diameter, 1f);
                b.ring.color = new Color(1f, 0.93f, 0.75f, 0.85f * (1f - rt));
                int dust = b.style == Style.Nuke ? 9 : 4;
                for (int k = 0; k < dust; k++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 pos = b.center + dir * front + Vector3.up * 3f;
                    Spawn(pos, dir * 16f * s + Vector3.up * Random.Range(4f, 14f), 24f * s, 95f * s, Random.Range(4f, 6f) * (b.style == Style.Nuke ? Slow : 1f),
                        new Color(0.62f, 0.5f, 0.38f, 0.6f), new Color(0.4f, 0.34f, 0.28f, 0f), 0.7f, 2.5f, false);
                }
                if (b.waveMax > 0f)
                {
                    b.waveTick += dt;
                    if (b.waveTick >= 0.05f)
                    {
                        b.waveTick = 0f;
                        MapDestructibles.Wave(b.center, b.prevFront, front, b.waveMax, b.wavePeak);
                        if (b.waveBuildings != null) PoiSystem.Shockwave(b.center, front, b.waveBuildings);
                        b.prevFront = front;
                    }
                }
            }
        }

        // Condensation halo (the white ring around the rising cap): a flat ring that spreads and thins out.
        if (b.style == Style.Nuke && b.halo == null && b.haloAge < 0f && t > 1.8f)
        {
            var hgo = new GameObject("NukeHalo");
            hgo.transform.position = b.center + Vector3.up * 330f * s;
            hgo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            b.halo = hgo.AddComponent<SpriteRenderer>();
            b.halo.sprite = RingSprite();
            b.haloAge = 0f;
        }
        if (b.halo != null)
        {
            b.haloAge += dt;
            float ht = b.haloAge / 10f;
            if (ht >= 1f) { Destroy(b.halo.gameObject); b.halo = null; }
            else
            {
                float d = Mathf.Lerp(120f, 900f, 1f - (1f - ht) * (1f - ht)) * s;
                b.halo.transform.localScale = new Vector3(d, d, 1f);
                b.halo.transform.position = b.center + Vector3.up * (330f + 150f * ht) * s;
                b.halo.color = new Color(0.95f, 0.95f, 1f, 0.55f * (1f - ht));
            }
        }

        if (b.style == Style.Nuke)
        {
            // Column and cap, built from layers so the cloud reads as a mushroom: ribbed stem with a dust foot,
            // a rolling toroidal cap (vortex ring), a pale condensation top, a glowing underside and a fiery core.
            if (t < ColumnTime)
            {
                float u = Mathf.Clamp01(t / ColumnTime);
                float head = 540f * s * (1f - Mathf.Exp(-t / (2.4f * Slow)));
                float capR = Mathf.Lerp(18f, 175f, Mathf.Sqrt(u)) * s;
                float hot = 1f - u;
                float tubeR = capR * 0.36f, ringR = capR * 0.82f;
                float capY = head * 0.93f;
                // Cap volume: puffs on a torus, rolling outwards on top and down on the outer edge.
                int tor = Mathf.Max(1, Mathf.RoundToInt(dt * 60f));
                for (int i = 0; i < tor; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f, phi = Random.value * Mathf.PI * 2f;
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    float rr = ringR + tubeR * Mathf.Cos(phi), yy = tubeR * 0.8f * Mathf.Sin(phi);
                    Vector3 roll = (radial * Mathf.Sin(phi) - Vector3.up * Mathf.Cos(phi)) * 13f * s;
                    float sh = Random.Range(0.75f, 1.2f);
                    float lit = Mathf.Clamp01(0.5f - Mathf.Sin(phi) * 0.5f) * hot;   // underside stays hot longest
                    Color c0 = Color.Lerp(new Color(0.42f * sh, 0.34f * sh, 0.29f * sh, 0.9f), new Color(1f, 0.55f, 0.18f, 0.95f), lit);
                    Spawn(b.center + Vector3.up * (capY + yy) + radial * rr, roll + Vector3.up * 3f, 30f * s, 105f * s, 17f * Slow * 0.8f,
                        c0, new Color(0.24f, 0.21f, 0.2f, 0f), 0.4f, 1.2f, false);
                }
                // Pale condensation cap on top.
                int top = Mathf.Max(1, Mathf.RoundToInt(dt * 16f));
                for (int i = 0; i < top; i++)
                {
                    float ang = Random.value * Mathf.PI * 2f;
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Spawn(b.center + Vector3.up * (head * 1.03f + Random.Range(0f, 12f) * s) + radial * capR * 0.8f * Mathf.Sqrt(Random.value), radial * 8f * s, 40f * s, 120f * s, 15f * Slow * 0.8f,
                        new Color(0.72f, 0.7f, 0.68f, 0.7f), new Color(0.6f, 0.6f, 0.62f, 0f), 0.4f, 0.8f, false);
                }
                // Fiery core inside the cap and stem.
                if (t < 6f * Slow)
                {
                    int core = Mathf.Max(1, Mathf.RoundToInt(dt * 24f * (1f - t / (6f * Slow))));
                    for (int i = 0; i < core; i++)
                    {
                        Vector2 c = Random.insideUnitCircle * capR * 0.5f;
                        Spawn(b.center + new Vector3(c.x, head * Random.Range(0.55f, 0.95f), c.y), Vector3.up * 6f * s, 34f * s, 80f * s, 3.2f * Slow,
                            new Color(1f, 0.62f, 0.2f, 0.85f), new Color(0.4f, 0.18f, 0.1f, 0f), 0.5f, 1f, false);
                    }
                }
                // Stem: ribbed (the radius swells and pinches along its height) and darker toward the top.
                int stem = Mathf.Max(1, Mathf.RoundToInt(dt * 34f));
                for (int i = 0; i < stem; i++)
                {
                    float y = Random.value * head * 0.92f;
                    float rib = 1f + 0.3f * Mathf.Sin(y / (38f * s) + t * 0.6f);
                    Vector2 c = Random.insideUnitCircle * (12f + 12f * y / Mathf.Max(1f, head)) * rib * s;
                    float sh = Random.Range(0.8f, 1.15f);
                    Spawn(b.center + new Vector3(c.x, y, c.y), new Vector3(-c.x, 0f, -c.y) * 0.2f + Vector3.up * 8f, 22f * s, 64f * s, 10f * Slow,
                        new Color(0.42f * sh, 0.33f * sh, 0.27f * sh, 0.85f), new Color(0.18f, 0.17f, 0.16f, 0f), 0.4f, 1f, false);
                }
                // Dust foot: the stem flares out where it meets the ground and billows outwards.
                if (u < 0.8f)
                {
                    int foot = Mathf.Max(1, Mathf.RoundToInt(dt * 16f));
                    for (int i = 0; i < foot; i++)
                    {
                        float ang = Random.value * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        Spawn(b.center + radial * Random.Range(15f, 50f) * s + Vector3.up * 6f, radial * 12f * s, 30f * s, 90f * s, 9f * Slow,
                            new Color(0.5f, 0.4f, 0.3f, 0.7f), new Color(0.35f, 0.3f, 0.26f, 0f), 0.6f, 1f, false);
                    }
                }
                // Hot glow in the stem for the first seconds.
                if (t < 3f * Slow && Random.value < dt * 30f)
                    Spawn(b.center + Vector3.up * Random.value * head * 0.6f, Vector3.up * 10f * s, 30f * s, 70f * s, 1.2f * Slow, new Color(1f, 0.7f, 0.25f, 0.8f), new Color(1f, 0.25f, 0.05f, 0f), 0.5f, 2f, false);
            }
        }
        else if ((b.style == Style.Heavy || b.style == Style.Thermo))
        {
            // A dark smoke column, lower and narrower than the mushroom, with a fiery base.
            const float heavyTime = 4.5f;
            if (t < heavyTime)
            {
                float head = 230f * s * (1f - Mathf.Exp(-t / 1.3f)) + 30f;
                int perFrame = Mathf.Max(1, Mathf.RoundToInt(dt * 34f));
                for (int i = 0; i < perFrame; i++)
                {
                    float y = Random.value * head;
                    Vector2 c = Random.insideUnitCircle * (10f + 18f * y / Mathf.Max(1f, head)) * Mathf.Max(0.6f, s);
                    float hot = (1f - y / head) * (1f - t / heavyTime);
                    Spawn(b.center + new Vector3(c.x, y, c.y), new Vector3(c.x * 0.3f, 8f, c.y * 0.3f), 20f * s + 8f, 70f * s + 24f, 8f,
                        Color.Lerp(new Color(0.16f, 0.15f, 0.14f, 0.9f), new Color(1f, 0.5f, 0.12f, 0.95f), hot), new Color(0.12f, 0.12f, 0.12f, 0f), 0.4f, 1.2f, false);
                }
            }
        }
        else
        {
            // Bomblet: a quick burst of dark smoke up a short column.
            if (t < 1.2f && Random.value < dt * 30f)
                Spawn(b.center + new Vector3(Random.Range(-2f, 2f), Random.value * 12f, Random.Range(-2f, 2f)), Vector3.up * 8f, 5f, 16f, 4f,
                    new Color(0.2f, 0.19f, 0.18f, 0.75f), new Color(0.3f, 0.3f, 0.3f, 0f), 0.4f, 1.5f, false);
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
    void MakeScorch(Vector3 center, float radius, bool coarse = false)
    {
        int rings = coarse ? 7 : 22, segs = coarse ? 20 : 48;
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
        while (craters.Count > 40) { if (craters[0] != null) Destroy(craters[0]); craters.RemoveAt(0); }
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
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 0.3f);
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
