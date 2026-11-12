using UnityEngine;
using UnityEngine.Rendering;

// Time of day. The hour is derived from GameManager.GameTime (already saved), so loading a game
// restores it with no extra save data. Drives the scene's directional light (sun by day, moon by
// night), flat ambient, procedural skybox exposure, fog colour and the truck's headlights.
// Weather (WeatherSystem) feeds in the cloud / rain / fog amounts that dim and grey all of it.
public class DayNightCycle : MonoBehaviour
{
    public static DayNightCycle Instance { get; private set; }

    [Tooltip("Real minutes (at game speed 1) for one 24 h day.")]
    public float dayLengthMinutes = 20f;
    [Tooltip("Hour of day when a new game starts.")]
    public float startHour = 9f;
    [Tooltip("Clock hour of sunrise / sunset. 05:15-18:45 (sun up 13.5 h) gives dark (Night > 0.5) ~8 h vs ~16 h of light, i.e. day:night = 2:1; the 24 h cycle length is unchanged.")]
    public float sunriseHour = 5.25f;
    public float sunsetHour = 18.75f;
    [Tooltip("Debug: shifts the clock (hours). Not saved.")]
    public float debugOffsetHours;

    [Header("Look")]
    public float sunIntensityDay = 1.15f;
    public float moonIntensity = 0.28f;
    public Color moonColor = new Color(0.78f, 0.82f, 0.92f);   // near-neutral: a saturated blue moon made every night shadow blue
    public Color ambientDay = new Color(0.40f, 0.44f, 0.50f);
    public Color ambientNight = new Color(0.08f, 0.09f, 0.113f);   // neutral dark grey with a faint cool cast
    [Range(0f, 90f)] public float maxSunElevation = 68f;

    // Set by the Hangar: 0 outside, 1 when the sun is faded out for the interior.
    public float IndoorFade { get; set; }

    public float Hour { get; private set; }
    // Clock hour warped so the sun is on the horizon at sunrise/sunset: 06:00-18:00 on the sun's own path
    // (the symmetric 12 h arc) is stretched over sunriseHour..sunsetHour, the rest of the clock is the night arc.
    // Anything that derives the sun's elevation from the hour must use this, not Hour.
    public float SunHour { get; private set; }
    // 0 = full day, 1 = full night (smooth around dusk and dawn).
    public float Night { get; private set; }
    public bool IsNight => Night > 0.5f;

    public enum HeadlightMode { Auto, On, Off }
    // H cycles Auto -> On -> Off. Auto: on from dusk and in heavy rain.
    public HeadlightMode Headlights { get; set; }
    public static string HeadlightLabel(HeadlightMode m) => m == HeadlightMode.On ? "вкл" : m == HeadlightMode.Off ? "выкл" : "авто";

    Light sun;
    Quaternion origRotation;
    float origIntensity;
    Color origColor;
    LightShadows origShadows;
    float origShadowStrength = 1f;
    AmbientMode origAmbientMode;
    Color origAmbient;
    Material origSkybox, skybox;
    bool origFog;
    Color origFogColor;
    FogMode origFogMode;
    float origFogDensity;
    bool applied;

    // URP lights fall off with 1/d^2, so a reach of ~80 m takes an intensity in the hundreds
    // (the PS1 shader caps each light's contribution so nearby surfaces do not blow out).
    public const float HeadlightRange = 180f;
    public const float HeadlightIntensity = 1800f;

    // 0..1 brightness of the headlights (shared with the turret lamp).
    public float HeadlightFactor { get; private set; }

    Light[] headlights;
    Transform headlightsOwner;
    static readonly int Exposure = Shader.PropertyToID("_Exposure");
    static readonly int SkyTint = Shader.PropertyToID("_SkyTint");

    // AfterSceneLoad fires once per app run; loading a save / quitting to menu reloads the scene and
    // destroys the Environment object, so it is recreated on every scene load.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        Create();
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) => Create();

    static void Create()
    {
        if (Instance != null) return;
        if (Object.FindAnyObjectByType<GameManager>() == null) return;
        var go = new GameObject("Environment");
        go.AddComponent<DayNightCycle>();
        go.AddComponent<WeatherSystem>();
        go.AddComponent<AntEyeGlow>();
    }

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public static string Clock(float hour)
    {
        int h = Mathf.FloorToInt(hour) % 24;
        int m = Mathf.FloorToInt((hour - Mathf.Floor(hour)) * 60f);
        return $"{h:00}:{m:00}";
    }

    public void SetHour(float hour)
    {
        var game = GameManager.Instance;
        float baseHour = ComputeBaseHour(game != null ? game.GameTime : 0f);
        debugOffsetHours = Mathf.Repeat(hour - baseHour, 24f);
    }

    // Day number (1 = the first day) for a game time in seconds; the clock starts at startHour, days roll over at midnight.
    public static int DayAt(float gameTime)
    {
        var d = Instance;
        float len = d != null ? d.dayLengthMinutes : 20f, start = d != null ? d.startHour : 9f;
        return 1 + Mathf.FloorToInt((start + gameTime / Mathf.Max(1f, len * 60f) * 24f) / 24f);
    }

    float ComputeBaseHour(float gameTime)
    {
        return startHour + gameTime / Mathf.Max(1f, dayLengthMinutes * 60f) * 24f;
    }

    public float ToSunHour(float clockHour)
    {
        float rise = sunriseHour, set = Mathf.Max(rise + 1f, sunsetHour);
        float h = Mathf.Repeat(clockHour - rise, 24f);   // hours since sunrise
        float dayLen = set - rise;
        if (h < dayLen) return 6f + h / dayLen * 12f;
        return 18f + (h - dayLen) / (24f - dayLen) * 12f;
    }

    void LateUpdate()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted) { Restore(); return; }
        if (!FindSun()) return;
        if (!applied) Capture();

        Hour = Mathf.Repeat(ComputeBaseHour(game.GameTime) + debugOffsetHours, 24f);
        SunHour = ToSunHour(Hour);
        var weather = WeatherSystem.Instance;
        float cloud = weather != null ? weather.Cloud : 0f;
        float rain = weather != null ? weather.Rain : 0f;
        float flash = weather != null ? weather.Flash : 0f;

        // Sun path: east at 06:00, overhead at 12:00 (tilted to the south), west at 18:00.
        float a = (SunHour - 6f) / 24f * Mathf.PI * 2f;
        float elev = Mathf.Sin(a);
        Vector3 toSun = new Vector3(Mathf.Cos(a), elev * Mathf.Sin(maxSunElevation * Mathf.Deg2Rad), 0.35f).normalized;
        float day = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.34f, 0.30f, toSun.y));
        Night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.60f, -0.05f, toSun.y));
        // Twilight: the sun keeps lighting from just above the horizon until it is well below it.
        bool sunUp = toSun.y >= -0.30f;

        float dim = 1f - 0.30f * cloud - 0.04f * rain;   // overcast / rain stays readable by day
        // Entering the hangar must not change the colours: sun and ambient ignore IndoorFade (only the
        // sun's shadows go off inside, see below).
        const float indoor = 1f;
        Vector3 toLight = sunUp ? new Vector3(toSun.x, Mathf.Max(toSun.y, 0.06f), toSun.z).normalized : -toSun;
        sun.transform.rotation = Quaternion.LookRotation(-toLight, Vector3.up);
        float horizon = 1f - Mathf.Clamp01(toSun.y * 3f);
        Color sunCol = Color.Lerp(new Color(1f, 0.96f, 0.88f), new Color(1f, 0.52f, 0.28f), horizon * horizon);
        sunCol = Color.Lerp(sunCol, new Color(0.82f, 0.86f, 0.92f), cloud * 0.6f);
        if (sunUp)
        {
            sun.color = sunCol;
            sun.intensity = sunIntensityDay * day * dim * indoor * Ps1Style.SunMul;
        }
        else
        {
            sun.color = moonColor;
            float moonUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.60f, -toSun.y));
            sun.intensity = moonIntensity * moonUp * (1f - 0.5f * cloud) * indoor * Ps1Style.SunMul;
        }
        sun.intensity += flash * 1.5f * indoor;
        // no moon shadows: a faint light through a 1024 shadow map over 150 m only gives acne and banding
        // Inside the hangar the sun shadows fade out smoothly (strength), not in one step, and only for a camera in or at the hall.
        sun.shadows = (sun.intensity > 0.12f && sunUp && IndoorFade < 0.99f) ? origShadows : LightShadows.None;
        sun.shadowStrength = origShadowStrength * (1f - IndoorFade);

        // Ambient: dim at night and under cloud, warm at the horizon, lightning punches it up.
        // Sky glow outlasts direct sun: ambient and sky follow sqrt(day), so twilight stays readable.
        float glow = Mathf.Sqrt(day);
        Color amb = Color.Lerp(ambientNight, ambientDay, glow);
        amb = Color.Lerp(amb, amb * new Color(1.15f, 0.85f, 0.7f), horizon * day * 0.5f);
        amb *= 1f - 0.12f * cloud;
        amb += new Color(0.6f, 0.65f, 0.8f) * flash;
        amb *= Ps1Style.AmbMul;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = amb;

        if (skybox != null)
        {
            skybox.SetFloat(Exposure, Mathf.Lerp(0.06f, 1.25f, glow) * (1f - 0.3f * cloud) + flash * 0.6f);
            skybox.SetColor(SkyTint, Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.38f, 0.38f, 0.4f), cloud));
        }

        ApplyFog(day, cloud, rain, weather != null ? weather.Fog : 0f);
        UpdateHeadlights(game, rain);
    }

    void ApplyFog(float day, float cloud, float rain, float fog)
    {
        // Haze rises with cloud and rain; thick fog is its own weather. Clear days keep the scene's fog setting.
        float density = (fog * 0.03f + rain * 0.003f + cloud * 0.0006f) * GameSettings.FogScale;
        if (density < 0.0003f) { RenderSettings.fog = origFog; RenderSettings.fogColor = origFogColor; RenderSettings.fogMode = origFogMode; RenderSettings.fogDensity = origFogDensity; return; }
        Color dayFog = Color.Lerp(new Color(0.66f, 0.72f, 0.80f), new Color(0.55f, 0.57f, 0.60f), Mathf.Max(cloud, rain));
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = Color.Lerp(new Color(0.02f, 0.025f, 0.045f), dayFog, day);
        RenderSettings.fogDensity = density;
    }

    // Two spotlights on the local truck, on from dusk (earlier in storms).
    void UpdateHeadlights(GameManager game, float rain)
    {
        var truck = game.LocalTruck;
        if (truck == null) return;
        if (headlights == null || headlightsOwner != truck.transform || headlights[0] == null)
        {
            headlightsOwner = truck.transform;
            headlights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject(i == 0 ? "HeadlightL" : "HeadlightR");
                go.transform.SetParent(truck.transform, false);
                go.transform.localPosition = new Vector3(i == 0 ? -0.9f : 0.9f, 1.3f, 2.8f);
                go.transform.localRotation = Quaternion.Euler(4f, i == 0 ? -4f : 4f, 0f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = HeadlightRange;
                l.spotAngle = 80f;
                l.innerSpotAngle = 35f;
                l.color = new Color(1f, 0.93f, 0.78f);
                l.shadows = LightShadows.None;
                headlights[i] = l;
            }
        }
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.hKey.wasPressedThisFrame && !game.IsPaused)
        {
            Headlights = (HeadlightMode)(((int)Headlights + 1) % 3);
            Sfx.Play2D(Sfx.Id.Click);
        }
        float want = Headlights == HeadlightMode.On ? 1f : Headlights == HeadlightMode.Off ? 0f
            : Mathf.Clamp01(Night * 1.4f + rain * 0.25f);
        HeadlightFactor = Mathf.MoveTowards(HeadlightFactor, want, Time.deltaTime * 2f);
        // Sit on the current chassis' lenses (TruckLights finds them in the model), a little in front of the glass.
        var lamps = truck.GetComponent<TruckLights>();
        if (lamps != null && lamps.HasHeadlights)
            for (int i = 0; i < 2; i++) headlights[i].transform.localPosition = lamps.HeadlightPos(i) + Vector3.forward * 0.15f;
        foreach (var l in headlights)
        {
            l.intensity = Mathf.MoveTowards(l.intensity, want * HeadlightIntensity, Time.deltaTime * HeadlightIntensity * 2f);
            l.enabled = l.intensity > 0.02f;
        }
        if (lamps != null)
            for (int i = 0; i < 2; i++) if (lamps.HeadLost(i)) headlights[i].enabled = false;
    }

    bool FindSun()
    {
        if (sun != null) return true;
        sun = RenderSettings.sun;
        if (sun == null)
        {
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional && l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l;
        }
        return sun != null;
    }

    void Capture()
    {
        applied = true;
        origRotation = sun.transform.rotation;
        origIntensity = sun.intensity;
        origColor = sun.color;
        origShadows = sun.shadows;
        origShadowStrength = sun.shadowStrength;
        origAmbientMode = RenderSettings.ambientMode;
        origAmbient = RenderSettings.ambientLight;
        origFog = RenderSettings.fog;
        origFogColor = RenderSettings.fogColor;
        origFogMode = RenderSettings.fogMode;
        origFogDensity = RenderSettings.fogDensity;
        origSkybox = RenderSettings.skybox;
        if (origSkybox != null && origSkybox.HasProperty(Exposure))
        {
            skybox = new Material(origSkybox);
            RenderSettings.skybox = skybox;
        }
        RenderSettings.sun = sun;
        if (sunIntensityDay <= 0f) sunIntensityDay = origIntensity;
    }

    // Back at the main menu: hand the scene lighting back to its authored state.
    void Restore()
    {
        if (!applied) return;
        applied = false;
        if (sun != null)
        {
            sun.transform.rotation = origRotation;
            sun.intensity = origIntensity;
            sun.color = origColor;
            sun.shadows = origShadows;
            sun.shadowStrength = origShadowStrength;
        }
        RenderSettings.ambientMode = origAmbientMode;
        RenderSettings.ambientLight = origAmbient;
        RenderSettings.fog = origFog;
        RenderSettings.fogColor = origFogColor;
        RenderSettings.fogMode = origFogMode;
        RenderSettings.fogDensity = origFogDensity;
        if (origSkybox != null) RenderSettings.skybox = origSkybox;
        if (skybox != null) { Destroy(skybox); skybox = null; }
        if (headlights != null) foreach (var l in headlights) if (l != null) l.enabled = false;
        HeadlightFactor = 0f;
        Night = 0f;
    }
}
