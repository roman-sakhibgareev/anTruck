using UnityEngine;

public enum WeatherType { Clear, Cloudy, Rain, Storm, Fog }

// Weather. The type for each slot of game time is a pure function of the world seed and the slot
// number, so a loaded save reproduces the same weather with nothing stored. Cloud / rain / fog
// amounts glide toward the slot's targets. Rain is a camera-following particle system; storms add
// lightning flashes. Wet weather lowers tyre grip (GripMultiplier, read by DriveTuning.GripOf).
public class WeatherSystem : MonoBehaviour
{
    public static WeatherSystem Instance { get; private set; }

    [Tooltip("Game seconds each weather lasts before the next roll.")]
    public float slotSeconds = 240f;
    [Tooltip("Seconds a change takes to fade in.")]
    public float blendSeconds = 25f;
    [Tooltip("Grip left on a fully rain-soaked surface (1 = no effect).")]
    [Range(0.4f, 1f)] public float wetGrip = 0.78f;

    public WeatherType Current { get; private set; }
    public float Cloud { get; private set; }
    public float Rain { get; private set; }
    public float Fog { get; private set; }
    public float Flash { get; private set; }

    // Debug: forces a type until cleared.
    public WeatherType? forced;

    public static float GripMultiplier => Instance != null ? Mathf.Lerp(1f, Instance.wetGrip, Instance.Rain) : 1f;

    // Debug / scripted changes: jump straight to the target instead of fading.
    public void Snap() { snapped = false; }

    ParticleSystem rain;
    ParticleSystem.EmissionModule rainEmission;
    ParticleSystem.VelocityOverLifetimeModule rainVelocity;
    bool snapped;
    float lightningTimer = 8f;
    float flashClock = -1f;
    float lastGameTime;

    // Roll weights: clear, cloudy, rain, storm, fog.
    static readonly float[] Weights = { 40f, 25f, 20f, 7f, 8f };

    public static string Label(WeatherType t)
    {
        switch (t)
        {
            case WeatherType.Cloudy: return "Облачно";
            case WeatherType.Rain: return "Дождь";
            case WeatherType.Storm: return "Гроза";
            case WeatherType.Fog: return "Туман";
            default: return "Ясно";
        }
    }

    void Awake() { Instance = this; BuildRain(); }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public static WeatherType Roll(int seed, int slot)
    {
        if (slot <= 0) return WeatherType.Clear;
        var rng = new System.Random(unchecked(seed * 73856093 ^ slot * 19349663));
        double total = 0;
        foreach (float w in Weights) total += w;
        double r = rng.NextDouble() * total;
        for (int i = 0; i < Weights.Length; i++)
        {
            r -= Weights[i];
            if (r <= 0) return (WeatherType)i;
        }
        return WeatherType.Clear;
    }

    static void Targets(WeatherType t, out float cloud, out float rain, out float fog)
    {
        switch (t)
        {
            case WeatherType.Cloudy: cloud = 0.65f; rain = 0f; fog = 0f; break;
            case WeatherType.Rain: cloud = 0.85f; rain = 0.6f; fog = 0.1f; break;
            case WeatherType.Storm: cloud = 1f; rain = 1f; fog = 0.2f; break;
            case WeatherType.Fog: cloud = 0.45f; rain = 0f; fog = 1f; break;
            default: cloud = 0.05f; rain = 0f; fog = 0f; break;
        }
    }

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted)
        {
            Rain = 0f; Cloud = 0f; Fog = 0f; Flash = 0f;
            snapped = false;
            SetRainEmission(0f);
            return;
        }
        float dt = Time.deltaTime;
        int slot = Mathf.FloorToInt(game.GameTime / Mathf.Max(10f, slotSeconds));
        Current = forced ?? Roll(game.Seed, slot);
        Targets(Current, out float tc, out float tr, out float tf);

        // A jump in game time (load, new game) snaps instead of fading.
        if (!snapped || Mathf.Abs(game.GameTime - lastGameTime) > 5f) { Cloud = tc; Rain = tr; Fog = tf; snapped = true; }
        lastGameTime = game.GameTime;
        float step = dt / Mathf.Max(1f, blendSeconds);
        Cloud = Mathf.MoveTowards(Cloud, tc, step);
        Rain = Mathf.MoveTowards(Rain, tr, step);
        Fog = Mathf.MoveTowards(Fog, tf, step);

        UpdateLightning(dt);
        UpdateRain();
    }

    void UpdateLightning(float dt)
    {
        if (Current == WeatherType.Storm && Rain > 0.7f)
        {
            lightningTimer -= dt;
            if (lightningTimer <= 0f)
            {
                flashClock = 0f;
                lightningTimer = Random.Range(5f, 16f);
            }
        }
        if (flashClock >= 0f)
        {
            flashClock += dt;
            // Two quick pulses, then gone.
            float t = flashClock;
            Flash = t < 0.08f ? 1f : t < 0.16f ? 0.2f : t < 0.26f ? 0.8f : Mathf.Clamp01(1f - (t - 0.26f) / 0.35f) * 0.5f;
            if (t > 0.6f) { flashClock = -1f; Flash = 0f; }
        }
        else Flash = 0f;
    }

    void BuildRain()
    {
        var go = new GameObject("Rain");
        go.transform.SetParent(transform, false);
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 6000;
        main.startLifetime = 0.8f;
        main.startSpeed = 0f;
        main.startSize = 0.02f;
        main.startColor = new Color(0.78f, 0.84f, 0.95f, 0.55f);
        rainEmission = rain.emission;
        rainEmission.rateOverTime = 0f;
        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(44f, 1f, 44f);
        rainVelocity = rain.velocityOverLifetime;
        rainVelocity.enabled = true;
        rainVelocity.space = ParticleSystemSimulationSpace.World;
        rainVelocity.x = 3f;
        rainVelocity.y = -32f;
        rainVelocity.z = 1f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 1f;
        r.velocityScale = 0.012f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        rain.Play();
    }

    void SetRainEmission(float amount)
    {
        if (rain == null) return;
        rainEmission.rateOverTime = amount;
    }

    void UpdateRain()
    {
        var cam = Camera.main;
        if (rain == null || cam == null) return;
        rain.transform.position = cam.transform.position + Vector3.up * 14f;
        SetRainEmission(Rain * 3200f);
        rainVelocity.x = 2f + Rain * 4f;
    }
}
