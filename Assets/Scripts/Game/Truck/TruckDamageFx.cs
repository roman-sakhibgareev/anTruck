using UnityEngine;

// Visible truck damage (TRUCK_DAMAGE.md): smoke below 50% health, fire below 20%, scrap panels torn off
// a badly hit zone (placeholder for real detachable parts), sparks on crashes. Reads TruckDamage.
public class TruckDamageFx : MonoBehaviour
{
    [Range(0f, 1f)] public float smokeBelow = 0.5f;
    [Range(0f, 1f)] public float fireBelow = 0.2f;

    static Material smokeMat;
    static Mesh scrapMesh;

    TruckEntity truck;
    TruckDamage damage;
    TruckChassis chassis;
    TruckParts parts;
    Transform root;
    ParticleSystem smoke, fire;
    // [zone, 0] shed at half damage, [zone, 1] at full damage.
    readonly bool[,] shed = new bool[TruckDamage.ZoneCount, 2];

    void Start()
    {
        truck = GetComponent<TruckEntity>();
        damage = GetComponent<TruckDamage>();
        if (truck == null || damage == null) { enabled = false; return; }
        Build();
        damage.Hit += OnHit;
        damage.Repaired += OnRepaired;
    }

    void OnDestroy()
    {
        if (damage == null) return;
        damage.Hit -= OnHit;
        damage.Repaired -= OnRepaired;
    }

    void OnRepaired() { System.Array.Clear(shed, 0, shed.Length); }

    void Build()
    {
        root = new GameObject("DamageFx").transform;
        root.SetParent(transform, false);
        smoke = MakeSmoke(root);
        fire = MakeFire(root);
    }

    // Engine smoke / fire emitters (rate 0 until set); also used by burning wrecks (TruckWreck).
    public static ParticleSystem MakeSmoke(Transform parent)
    {
        EnsureMaterials();
        return MakeSystem(parent, "Smoke", smokeMat, 2.4f, 0.5f, 1.8f, new Gradient
        {
            colorKeys = new[] { new GradientColorKey(new Color(0.25f, 0.25f, 0.25f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) }
        }, 1.6f);
    }

    // Layered fire (FireFx): flame tongues + additive hot core + embers + black soot + a flickering light, all driven
    // by one emission rate through FireRig (SetRate below).
    public static ParticleSystem MakeFire(Transform parent)
    {
        var fire = FireLayer(parent, "Fire", FireFx.Flame, 160, new Vector2(0.55f, 0.9f), new Vector2(1.6f, 2.6f), new Vector2(0.5f, 0.9f), 18f, 0.3f);
        var col = fire.colorOverLifetime; col.enabled = true; col.color = FireFx.FlameGradient(0.95f);
        FireFx.Turbulence(fire, 0.8f, 1.2f);

        var glow = FireLayer(fire.transform, "Glow", FireFx.Glow, 100, new Vector2(0.3f, 0.5f), new Vector2(1f, 1.6f), new Vector2(0.35f, 0.6f), 10f, 0.18f);
        var gcol = glow.colorOverLifetime; gcol.enabled = true;
        gcol.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(new Color(1f, 0.9f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.15f), new GradientAlphaKey(0f, 1f) }
        };
        FireFx.Turbulence(glow, 0.5f, 1.5f);

        var embers = FireFx.NewSystem(fire.transform, "Embers", FireFx.Ember, 80, false);
        var em = embers.main;
        em.loop = true;
        em.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
        em.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4.5f);
        em.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        em.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.4f, 0.08f));
        em.gravityModifier = -0.12f;
        ConeUp(embers, 30f, 0.3f);
        var ecol = embers.colorOverLifetime; ecol.enabled = true;
        ecol.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.5f, 0.2f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) }
        };
        FireFx.Turbulence(embers, 1.4f, 1.8f);
        var er = embers.GetComponent<ParticleSystemRenderer>();
        er.renderMode = ParticleSystemRenderMode.Stretch;
        er.velocityScale = 0.04f;
        er.lengthScale = 1.5f;

        var soot = FireFx.NewSystem(fire.transform, "Soot", FireFx.Soot, 80, false);
        soot.transform.localPosition = new Vector3(0f, 0.7f, 0f);
        var sm = soot.main;
        sm.loop = true;
        sm.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
        sm.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 2.6f);
        sm.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
        sm.startColor = new Color(0.07f, 0.06f, 0.05f, 1f);
        ConeUp(soot, 14f, 0.25f);
        var scol = soot.colorOverLifetime; scol.enabled = true;
        scol.color = new Gradient
        {
            colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.6f, 0.6f, 0.6f), 1f) },
            alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.2f), new GradientAlphaKey(0f, 1f) }
        };
        var ssz = soot.sizeOverLifetime; ssz.enabled = true;
        ssz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
        FireFx.Turbulence(soot, 0.6f, 0.8f);

        var lampGo = new GameObject("FireLight");
        lampGo.transform.SetParent(fire.transform, false);
        var lamp = lampGo.AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.55f, 0.2f);
        lamp.range = 7f;
        lamp.shadows = LightShadows.None;
        lamp.renderMode = LightRenderMode.Auto;
        lamp.enabled = false;

        var rig = fire.gameObject.AddComponent<FireRig>();
        rig.links = new[] { fire, glow, embers, soot };
        rig.ratios = new[] { 1f, 0.7f, 0.3f, 0.35f };
        rig.lamp = lamp;
        foreach (var ps in rig.links) ps.Play();
        return fire;
    }

    static ParticleSystem FireLayer(Transform parent, string name, Material mat, int max, Vector2 life, Vector2 speed, Vector2 size, float angle, float radius)
    {
        var ps = FireFx.NewSystem(parent, name, mat, max, true);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.gravityModifier = -0.05f;
        ConeUp(ps, angle, radius);
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, FireFx.FlameSize());
        return ps;
    }

    static void ConeUp(ParticleSystem ps, float angle, float radius)
    {
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = angle;
        shape.radius = radius;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;
    }

    static void EnsureMaterials()
    {
        if (smokeMat != null) return;
        var tex = SoftTexture();
        var shader = Shader.Find("Sprites/Default");
        smokeMat = new Material(shader) { mainTexture = tex };
    }

    static ParticleSystem MakeSystem(Transform parent, string name, Material mat, float life, float startSize, float endSize, Gradient colour, float speed)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = life;
        main.startSpeed = speed;
        main.startSize = new ParticleSystem.MinMaxCurve(startSize, startSize * 1.4f);
        main.maxParticles = 120;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.2f;
        shape.rotation = new Vector3(-90f, 0f, 0f); // up
        var em = ps.emission;
        em.rateOverTime = 0f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = colour;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSize / endSize, 1f, 1f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    static Texture2D SoftTexture()
    {
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d)));
            }
        tex.Apply();
        return tex;
    }

    void Update()
    {
        if (truck == null) return;
        float max = Mathf.Max(1f, truck.Health.Max);
        float hp = truck.Health.Current / max;

        // Smoke and fire come out of the engine: the model's EngineFx marker (hood top over the block, or the grille
        // of a cab-over, TRUCK_UNDERSIDE.md); old models fall back to the worst zone.
        if (chassis == null) chassis = GetComponent<TruckChassis>();
        var engine = chassis != null ? chassis.Marker("EngineFx") : null;
        root.localPosition = engine != null ? transform.InverseTransformPoint(engine.position) : ZoneAnchor(WorstZone(), 0.35f);
        root.rotation = Quaternion.identity;
        SetRate(smoke, hp < smokeBelow ? Mathf.Lerp(6f, 28f, (smokeBelow - hp) / smokeBelow) : 0f);
        SetRate(fire, hp < fireBelow ? Mathf.Lerp(8f, 26f, (fireBelow - hp) / fireBelow) : 0f);
    }

    public static void SetRate(ParticleSystem ps, float rate)
    {
        if (ps.TryGetComponent(out FireRig rig)) { rig.SetRate(rate); return; }
        var em = ps.emission;
        em.rateOverTime = rate;
    }

    TruckDamage.Zone WorstZone()
    {
        var best = TruckDamage.Zone.Front;
        float v = -1f;
        for (int i = 0; i < TruckDamage.ZoneCount; i++)
        {
            float g = damage.Get((TruckDamage.Zone)i);
            if (g > v) { v = g; best = (TruckDamage.Zone)i; }
        }
        return best;
    }

    // Local point on the hull for a zone; 'up' lifts it relative to the hull's height.
    Vector3 ZoneAnchor(TruckDamage.Zone z, float up)
    {
        Vector3 c = truck.hullCenter, h = truck.hullSize * 0.5f;
        switch (z)
        {
            case TruckDamage.Zone.Front: return c + new Vector3(0f, h.y * up, h.z);
            case TruckDamage.Zone.Rear: return c + new Vector3(0f, h.y * up, -h.z);
            case TruckDamage.Zone.Left: return c + new Vector3(-h.x, h.y * up, 0f);
            case TruckDamage.Zone.Right: return c + new Vector3(h.x, h.y * up, 0f);
            default: return c + new Vector3(0f, h.y, 0f);
        }
    }

    void OnHit(TruckDamage.Zone z, Vector3 point, float dmg)
    {
        float level = damage.Get(z);
        for (int stage = 0; stage < 2; stage++)
        {
            float need = stage == 0 ? 0.5f : 1f;
            if (shed[(int)z, stage] || level < need || dmg < 2f) continue;
            shed[(int)z, stage] = true;
            Shed(z, stage, point);
        }
    }

    void Shed(TruckDamage.Zone z, int stage, Vector3 hitPoint)
    {
        // Real body parts (TruckParts) fall off instead of the placeholder boxes.
        if (parts == null) parts = GetComponent<TruckParts>();
        if (parts != null && parts.HasParts) return;
        Vector3 size;
        if (stage == 1) size = new Vector3(0.5f, 0.4f, 0.5f);
        else if (z == TruckDamage.Zone.Front || z == TruckDamage.Zone.Rear) size = new Vector3(1.8f, 0.2f, 0.35f);
        else if (z == TruckDamage.Zone.Roof) size = new Vector3(1.3f, 0.06f, 1.1f);
        else size = new Vector3(0.08f, 0.7f, 0.9f);

        Vector3 pos = transform.TransformPoint(ZoneAnchor(z, stage == 0 ? 0f : 0.2f));
        Vector3 away = (pos - transform.TransformPoint(truck.hullCenter));
        Vector3 dir = (away.normalized + Vector3.up * 0.5f + transform.forward * 0.2f);
        GibPool.ThrowPiece(ScrapMesh(), BodyMaterials(), pos, transform.rotation * Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(-15f, 15f), 0f),
            size, dir, 5f, 3f, stage == 0 ? 8f : 3f);
        ImpactFx.Hit(hitPoint, away.normalized, -away.normalized, ImpactFx.Surface.Metal, 0.8f);
        Sfx.Play(Sfx.Id.TruckHit, pos, 1f);
    }

    static Mesh ScrapMesh()
    {
        if (scrapMesh == null)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            scrapMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        return scrapMesh;
    }

    // The truck body's own material (largest active renderer), so scrap matches the paint.
    Material[] BodyMaterials()
    {
        MeshRenderer best = null;
        float size = 0f;
        foreach (var r in GetComponentsInChildren<MeshRenderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.GetComponent<ParticleSystem>() != null) continue;
            float s = r.bounds.size.sqrMagnitude;
            if (s > size) { size = s; best = r; }
        }
        return best != null ? new[] { best.sharedMaterial } : new[] { new Material(Shader.Find("Sprites/Default")) };
    }
}
