using UnityEngine;

// Night lighting of the base: a spotlight on each corner tower sweeping the ground outside the
// walls, a floodlight over the headquarters and one over the gate approach (6 real lights in
// all), plus lamp posts whose bulbs glow and whose "light pool" is a soft additive-looking quad
// on the ground (no real light, so URP's 4-lights-per-object limit and the PS1 shader's
// 4-light loop are not used up). Everything fades with DayNightCycle.Night and is switched off
// while the truck is far away. Built at runtime, no scene rebuild; placeholder primitives until
// Blender lamp models exist (Docs/Blender/REQUESTS.md).
public class BaseLights : MonoBehaviour
{
    public const float TowerSpotIntensity = 1000f;
    public const float FloodIntensity = 300f;
    const float ActiveDistance = 220f;
    static readonly Color Warm = new Color(1f, 0.82f, 0.55f);

    Light[] lights;
    float[] baseIntensity;
    Renderer[] pools;
    Renderer[] bulbs;
    Material bulbMat, poolMat;
    Texture2D poolTex;
    float glow;
    bool built;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int Color0 = Shader.PropertyToID("_Color");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Object.FindAnyObjectByType<BaseDefense>() == null) return;
        new GameObject("BaseLights").AddComponent<BaseLights>();
    }

    void Update()
    {
        var def = BaseDefense.Instance;
        var game = GameManager.Instance;
        var cycle = DayNightCycle.Instance;
        if (def == null || game == null || cycle == null || !game.IsStarted) { SetGlow(0f, true); return; }
        if (!built) { if (def.Towers == null || def.Towers.Towers.Count == 0) return; Build(def); }

        float want = Mathf.Clamp01((cycle.Night - 0.05f) * 2.5f);
        var truck = game.LocalTruck;
        bool near = truck == null || (truck.transform.position - def.transform.position).sqrMagnitude < ActiveDistance * ActiveDistance;
        if (!near) want = 0f;
        glow = Mathf.MoveTowards(glow, want, Time.deltaTime * 0.35f);
        SetGlow(glow, false);
    }

    void SetGlow(float g, bool force)
    {
        if (!built) return;
        if (!force && g <= 0.001f && !lights[0].enabled) return;
        for (int i = 0; i < lights.Length; i++)
        {
            lights[i].intensity = baseIntensity[i] * g;
            lights[i].enabled = g > 0.01f;
        }
        var bulb = Color.Lerp(new Color(0.12f, 0.12f, 0.13f), Warm * 2.2f, g);
        bulbMat.SetColor(BaseColor, bulb);
        bulbMat.SetColor(Color0, bulb);
        var pool = new Color(Warm.r, Warm.g, Warm.b, 0.34f * g);
        poolMat.SetColor(Color0, pool);
        poolMat.color = pool;
        foreach (var r in pools) r.enabled = g > 0.01f;
    }

    void Build(BaseDefense def)
    {
        built = true;
        transform.SetParent(def.transform, false);
        var litShader = Shader.Find("Universal Render Pipeline/Unlit");
        var poolShader = Shader.Find("Sprites/Default");
        bulbMat = new Material(litShader) { name = "LampBulb" };
        var poleMat = new Material(litShader) { name = "LampPole" };
        poleMat.SetColor(BaseColor, new Color(0.10f, 0.10f, 0.11f));
        poolTex = MakePoolTexture();
        poolMat = new Material(poolShader) { name = "LampPool", mainTexture = poolTex };

        var lightList = new System.Collections.Generic.List<Light>();
        var intens = new System.Collections.Generic.List<float>();
        var poolList = new System.Collections.Generic.List<Renderer>();
        var bulbList = new System.Collections.Generic.List<Renderer>();

        float halfX = def.InnerHalfX, halfZ = def.InnerHalfZ, t = def.settings.wallThickness;

        // Corner towers: a lamp head just above the gun, spot aimed outward and down.
        foreach (var tw in def.Towers.Towers)
        {
            Vector3 c = tw.structure.center;
            float oz = c.z - def.transform.position.z;
            Vector3 outward = new Vector3(Mathf.Sign(c.x - def.transform.position.x), 0f, Mathf.Abs(oz) < 0.5f ? 0f : Mathf.Sign(oz)).normalized;
            Vector3 head = c + Vector3.up * (def.settings.towerHeight + 2.4f) + outward * 0.8f;
            Bulb(head, 0.55f, bulbMat, poleMat, bulbList, c + Vector3.up * def.settings.towerHeight, head);
            var spot = MakeLight(LightType.Spot, head, Quaternion.LookRotation(Quaternion.AngleAxis(0f, Vector3.up) * (outward + Vector3.down * 0.55f)), 130f, TowerSpotIntensity, lightList, intens);
            spot.spotAngle = 115f;
            spot.innerSpotAngle = 60f;
        }

        // Floodlight over the garage.
        var hangar = def.baseController != null ? def.baseController.hangar : null;
        Vector3 hq = def.transform.position + Vector3.up * ((hangar != null ? hangar.outerSize.y + 3f : 10f) + 7f);
        MakeLight(LightType.Point, hq, Quaternion.identity, 55f, FloodIntensity, lightList, intens);
        Bulb(hq, 0.5f, bulbMat, poleMat, bulbList, hq - Vector3.up * 7f, hq);

        // Gate approaches (north and south): floodlight in front of the gate and two lamp posts beside it.
        float wc = halfZ + t * 0.5f;
        float gw = def.settings.gateWidth * 0.5f + 3.5f;
        foreach (float zs in new[] { 1f, -1f })
        {
            Vector3 gate = def.transform.TransformPoint(new Vector3(0f, 9f, zs * (wc + 12f)));
            MakeLight(LightType.Point, gate, Quaternion.identity, 55f, FloodIntensity, lightList, intens);
            foreach (float sx in new[] { -gw, gw }) Post(def.transform.TransformPoint(new Vector3(sx, 0f, zs * (wc + 5f))), poolList, bulbList, poleMat);
        }

        // Inner lamp posts (bulb + ground pool only): the yards north and south of the garage.
        float px = halfX * 0.6f;
        foreach (float sx in new[] { -px, px })
            foreach (float sz in new[] { -halfZ * 0.8f, -halfZ * 0.45f, halfZ * 0.45f, halfZ * 0.8f })
                Post(def.transform.TransformPoint(new Vector3(sx, 0f, sz)), poolList, bulbList, poleMat);

        lights = lightList.ToArray();
        baseIntensity = intens.ToArray();
        pools = poolList.ToArray();
        bulbs = bulbList.ToArray();
        SetGlow(0f, true);
    }

    Light MakeLight(LightType type, Vector3 pos, Quaternion rot, float range, float intensity,
        System.Collections.Generic.List<Light> list, System.Collections.Generic.List<float> intens)
    {
        var go = new GameObject(type == LightType.Spot ? "TowerSpot" : "Floodlight");
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(pos, rot);
        var l = go.AddComponent<Light>();
        l.type = type;
        l.range = range;
        l.color = Warm;
        l.shadows = LightShadows.None;
        l.intensity = 0f;
        l.enabled = false;
        list.Add(l);
        intens.Add(intensity);
        return l;
    }

    // Pole from 'from' up to 'to' with a bulb at 'to'.
    void Bulb(Vector3 at, float size, Material bulbMat, Material poleMat, System.Collections.Generic.List<Renderer> bulbList, Vector3 from, Vector3 to)
    {
        var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Prim(bulb, "Bulb", at, new Vector3(size, size * 0.7f, size), bulbMat);
        bulbList.Add(bulb.GetComponent<Renderer>());
        if ((to - from).sqrMagnitude > 0.5f)
        {
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Prim(pole, "Pole", (from + to) * 0.5f, new Vector3(0.14f, (to - from).magnitude * 0.5f, 0.14f), poleMat);
        }
    }

    void Post(Vector3 foot, System.Collections.Generic.List<Renderer> poolList, System.Collections.Generic.List<Renderer> bulbList, Material poleMat)
    {
        foot.y = GroundY(foot);
        Vector3 top = foot + Vector3.up * 7.5f;
        Bulb(top, 0.6f, bulbMat, poleMat, bulbList, foot, top);

        var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Prim(pool, "LightPool", foot + Vector3.up * 0.07f, new Vector3(18f, 18f, 1f), poolMat);
        pool.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var r = pool.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        poolList.Add(r);
    }

    void Prim(GameObject go, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(transform, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static float GroundY(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return p.y;
    }

    static Texture2D MakePoolTexture()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LampPoolTex" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f - 0.5f, n * 0.5f - 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply(false, true);
        return tex;
    }
}
