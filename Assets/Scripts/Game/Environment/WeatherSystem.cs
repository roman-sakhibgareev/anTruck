using UnityEngine;

// Append-only (saved as an int). Rain: LightRain / Rain (normal) / Storm (heavy, with lightning). Fog: LightFog / Fog (normal) / HeavyFog.
public enum WeatherType { Clear, Cloudy, Rain, Storm, Fog, LightRain, LightFog, HeavyFog }

// Weather. The type for each slot of game time is a pure function of the world seed and the slot
// number, so a loaded save reproduces the same weather with nothing stored. Cloud / rain / fog
// amounts glide toward the slot's targets. Rain is a camera-following particle system; storms add
// lightning flashes. Wet weather lowers tyre grip (GripMultiplier, read by DriveTuning.GripOf).
public class WeatherSystem : MonoBehaviour
{
    public static WeatherSystem Instance { get; private set; }

    [Tooltip("Game seconds each weather lasts before the next roll.")]
    public float slotSeconds = 180f;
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
    [System.NonSerialized] public WeatherType? forced;

    public static float GripMultiplier => Instance != null ? Mathf.Lerp(1f, Instance.wetGrip, Instance.Rain) : 1f;

    // Debug / scripted changes: jump straight to the target instead of fading.
    public void Snap() { snapped = false; }

    AudioSource rainSound, thunderSound;
    AudioClip[] thunderClips;
    float thunderDelay = -1f;

    ParticleSystem rain;
    ParticleSystem.EmissionModule rainEmission;
    ParticleSystem.VelocityOverLifetimeModule rainVelocity;
    bool snapped;
    float lightningTimer = 8f;
    float flashClock = -1f;
    float lastGameTime;

    // Roll weights by enum order: clear, cloudy, rain, storm, fog, light rain, light fog, heavy fog.
    static readonly float[] Weights = { 56.6f, 26f, 1.8f, 0.7f, 3f, 2.2f, 3f, 2f };

    // Rain and fog hold only this share of their slot, then the sky goes back to cloud.
    const float PrecipShare = 0.5f;

    public static string Label(WeatherType t)
    {
        switch (t)
        {
            case WeatherType.Cloudy: return "Облачно";
            case WeatherType.LightRain: return "Лёгкий дождь";
            case WeatherType.Rain: return "Дождь";
            case WeatherType.Storm: return "Сильный дождь";
            case WeatherType.LightFog: return "Лёгкий туман";
            case WeatherType.Fog: return "Туман";
            case WeatherType.HeavyFog: return "Густой туман";
            default: return "Ясно";
        }
    }

    void Awake() { Instance = this; BuildRain(); BuildSound(); }
    void OnDestroy() { if (Instance == this) Instance = null; }

    static bool IsWet(WeatherType t) { return t == WeatherType.Rain || t == WeatherType.Storm || t == WeatherType.LightRain; }

    // Wet weather never lasts two slots in a row: the second one is replaced by cloud.
    public static WeatherType Roll(int seed, int slot)
    {
        var t = RollRaw(seed, slot);
        if (IsWet(t) && IsWet(RollRaw(seed, slot - 1))) return WeatherType.Cloudy;
        return t;
    }

    static WeatherType RollRaw(int seed, int slot)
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
            case WeatherType.LightRain: cloud = 0.75f; rain = 0.25f; fog = 0.05f; break;
            case WeatherType.Rain: cloud = 0.85f; rain = 0.6f; fog = 0.1f; break;
            case WeatherType.Storm: cloud = 1f; rain = 1f; fog = 0.2f; break;
            case WeatherType.LightFog: cloud = 0.3f; rain = 0f; fog = 0.3f; break;
            case WeatherType.Fog: cloud = 0.45f; rain = 0f; fog = 0.6f; break;
            case WeatherType.HeavyFog: cloud = 0.45f; rain = 0f; fog = 1f; break;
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
            if (rainSound != null) rainSound.volume = 0f;
            return;
        }
        float dt = Time.deltaTime;
        int slot = Mathf.FloorToInt(game.GameTime / Mathf.Max(10f, slotSeconds));
        Current = forced ?? Roll(game.Seed, slot);
        // Rain and fog last half a slot (the forced debug weather is held as is).
        if (!forced.HasValue && Current != WeatherType.Clear && Current != WeatherType.Cloudy
            && game.GameTime / Mathf.Max(10f, slotSeconds) - slot >= PrecipShare) Current = WeatherType.Cloudy;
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
        UpdateSound(game, dt);
    }

    // Rain bed: looped filtered noise, louder with the rain, muffled indoors and mute while paused.
    void BuildSound()
    {
        // 16 s circular buffer: band-passed hiss + random droplet ticks + slow gusts. The filters run over two
        // periods of the circular signal and keep the second, so the loop seam is exactly continuous (no click, no dip).
        int rate = 22050, n = rate * 16;
        var rng = new System.Random(11);
        var src = new float[n];
        for (int i = 0; i < n; i++) src[i] = (float)(rng.NextDouble() * 2 - 1);
        // Droplets: short decaying noise bursts, wrapped around the buffer end.
        int drops = n / 70;
        for (int d = 0; d < drops; d++)
        {
            int p = rng.Next(n);
            float amp = 0.5f + (float)rng.NextDouble() * 1.8f;
            int len = 60 + rng.Next(160);
            for (int k = 0; k < len; k++)
                src[(p + k) % n] += ((float)(rng.NextDouble() * 2 - 1)) * amp * Mathf.Exp(-k / (len * 0.25f));
        }
        var data = new float[n];
        float lpA = 0f, lpB = 0f, lpC = 0f;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                float w = src[i];
                lpA += (w - lpA) * 0.45f;            // upper rolloff (~1.6 kHz at this rate, soft)
                lpB += (w - lpB) * 0.06f;            // low band to subtract (high-pass)
                lpC += (lpB - lpC) * 0.02f;          // faint low body
                if (pass == 1) data[i] = (lpA - lpB) * 0.55f + lpC * 0.35f;
            }
        // Slow gusts: two circular sines with whole cycles over the buffer.
        for (int i = 0; i < n; i++)
        {
            float ph = i / (float)n * Mathf.PI * 2f;
            data[i] *= 0.8f + 0.12f * Mathf.Sin(ph * 5f) + 0.08f * Mathf.Sin(ph * 13f + 1f);
        }
        var clip = AudioClip.Create("Rain", n, 1, rate, false);
        clip.SetData(data, 0);
        rainSound = gameObject.AddComponent<AudioSource>();
        rainSound.clip = clip; rainSound.loop = true; rainSound.spatialBlend = 0f; rainSound.volume = 0f;
        rainSound.playOnAwake = false;
        rainSound.Play();

        // Thunder: a few low rumbles of different length.
        thunderClips = new AudioClip[3];
        for (int c = 0; c < 3; c++)
        {
            float len = 2.2f + c * 0.9f;
            int tn = (int)(len * rate);
            var td = new float[tn];
            float l1 = 0f, l2 = 0f;
            for (int i = 0; i < tn; i++)
            {
                float t = i / (float)rate;
                float w = (float)(rng.NextDouble() * 2 - 1);
                l1 += (w - l1) * 0.02f; l2 += (l1 - l2) * 0.05f;
                float env = Mathf.Clamp01(t / 0.08f) * Mathf.Exp(-t * (1.6f - c * 0.3f)) * (0.7f + 0.3f * Mathf.Sin(t * 14f + c));
                td[i] = l2 * 9f * env;
            }
            thunderClips[c] = AudioClip.Create("Thunder" + c, tn, 1, rate, false);
            thunderClips[c].SetData(td, 0);
        }
        thunderSound = gameObject.AddComponent<AudioSource>();
        thunderSound.spatialBlend = 0f; thunderSound.playOnAwake = false;
    }

    void UpdateSound(GameManager game, float dt)
    {
        var cycle = DayNightCycle.Instance;
        float indoor = cycle != null ? Mathf.Lerp(1f, 0.3f, cycle.IndoorFade) : 1f;
        float target = game.IsPaused ? 0f : Mathf.Clamp01(Rain) * 0.5f * indoor * Sfx.MasterVolume;
        // Unscaled time: the game is frozen while paused (dt = 0), the rain must still go quiet and follow the slider.
        if (game.IsPaused) rainSound.volume = 0f;
        else rainSound.volume = Mathf.MoveTowards(rainSound.volume, target, Time.unscaledDeltaTime * 0.5f);
        if (thunderDelay >= 0f)
        {
            thunderDelay -= dt;
            if (thunderDelay < 0f && !game.IsPaused)
                thunderSound.PlayOneShot(thunderClips[Random.Range(0, thunderClips.Length)], 0.9f * indoor * Sfx.MasterVolume);
        }
    }

    void UpdateLightning(float dt)
    {
        if (Current == WeatherType.Storm && Rain > 0.7f)
        {
            lightningTimer -= dt;
            if (lightningTimer <= 0f)
            {
                flashClock = 0f;
                thunderDelay = Random.Range(0.3f, 2.5f);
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
