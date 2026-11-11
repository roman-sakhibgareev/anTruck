using UnityEngine;

// Sound effects: synthesized at start; gun shots (pre-rendered by Tools/Audio/gen_gunshots.py) and explosions (CC0 recordings) use banks when present: shots, hits, ant deaths,
// bites, explosions, pickups, UI clicks and the truck engine. Self-installing — call
// Sfx.Play(...) from anywhere; nothing happens when the audio is not available.
public class Sfx : MonoBehaviour
{
    public enum Id
    {
        Shot, ShotHeavy, Hit, AntDeath, QueenDeath, Squash, Bite, TruckHit, TruckDeath,
        Explosion, Pickup, LevelUp, Click, Evolve, AnthillDestroyed, Unload,
        // Recorded banks (Resources/Sfx, CC0, see SFX_AND_LICENSES.md); synthesized fallback when the files are missing.
        ShotRifle, ShotAuto, ShotCannon, ShotBig, ShotRocket, ExplosionSmall, ExplosionBig,
        DeathMid, DeathGiga, SplashSmall, SplashBig, Chatter, ChatterGiga, LaunchWhoosh, Count,
    }

    const int SampleRate = 22050;
    const int Voices = 40;

    static Sfx instance;
    // Volume of everything but the engine (effects slider) and of the engine alone (engine slider).
    public static float MasterVolume = GameSettings.DefaultEffectsVolume;
    public static float EngineVolume = GameSettings.DefaultEngineVolume;

    // Test readout of what the engine voice is doing (pitch / volume before the sliders).
    // Tests: set to a list to record one line per frame (gear, shift flag, rpm, pitch, volume).
    public static System.Collections.Generic.List<string> EngineLog;
    public static float EngineGainNow => instance != null ? instance.engineVolume : 0f;

    AudioClip[] clips;
    AudioClip[][] banks;
    float[] bankPitch;
    // Echo tails layered on a shot: played at most once per tailGap so automatic fire does not stack dozens of them.
    AudioClip[][] tails;
    float[] tailVolume, tailGap, lastTail;
    AudioSource[] voices;
    int[] voiceGen;     // bumped each time a voice starts a sound, so stale stop handles do nothing
    int lastVoice = -1; // voice used by the last main (non-tail) sound
    float[] lastPlayed;
    float[] minGap;
    float[] baseVolume;
    float[] maxDistance;
    AudioSource engine;
    EngineSynth synth;
    float engineVolume;
    System.Random rng = new System.Random(7);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (instance != null) return;
        var go = new GameObject("Sfx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Sfx>();
    }

    // 3D sound at a world position.
    public static void Play(Id id, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        if (instance != null) instance.PlayAt(id, position, volume, pitch, true);
    }

    // 3D sound that can be cut off later (ant chatter stops when the ant dies). Returns a handle or -1.
    public static int PlayStoppable(Id id, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        if (instance == null) return -1;
        instance.lastVoice = -1;
        instance.PlayAt(id, position, volume, pitch, true);
        int k = instance.lastVoice;
        return k < 0 ? -1 : (instance.voiceGen[k] << 8) | k;
    }

    // Stops a sound from PlayStoppable if that voice still plays it (not reused for another sound).
    public static void Stop(int handle)
    {
        if (handle < 0 || instance == null) return;
        int k = handle & 0xFF;
        if (k >= instance.voices.Length || instance.voiceGen[k] != handle >> 8) return;
        if (instance.voices[k].isPlaying) instance.voices[k].Stop();
    }

    // Interface sound (no position).
    public static void Play2D(Id id, float volume = 1f, float pitch = 1f)
    {
        if (instance != null) instance.PlayAt(id, Vector3.zero, volume, pitch, false);
    }

    void Awake()
    {
        clips = new AudioClip[(int)Id.Count];
        banks = new AudioClip[clips.Length][];
        bankPitch = new float[clips.Length];
        for (int i = 0; i < bankPitch.Length; i++) bankPitch[i] = 1f;
        tails = new AudioClip[clips.Length][];
        tailVolume = new float[clips.Length];
        tailGap = new float[clips.Length];
        lastTail = new float[clips.Length];
        lastPlayed = new float[clips.Length];
        minGap = new float[clips.Length];
        baseVolume = new float[clips.Length];
        maxDistance = new float[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            minGap[i] = 0.03f;
            baseVolume[i] = 0.6f;
            maxDistance[i] = 220f;
            lastPlayed[i] = -10f;
        }

        Make(Id.Shot, 0.14f, 0.45f, 0.045f, ShotSample(1f), maxDist: 260f);
        Make(Id.ShotHeavy, 0.4f, 0.7f, 0.08f, ShotSample(0.55f), maxDist: 340f);
        Make(Id.Hit, 0.09f, 0.35f, 0.03f, HitSample(), maxDist: 150f);
        Make(Id.AntDeath, 0.3f, 0.55f, 0.06f, SquelchSample(1f, 0.3f), maxDist: 200f);
        Make(Id.QueenDeath, 0.9f, 0.9f, 0.3f, SquelchSample(0.45f, 0.9f), maxDist: 380f);
        Make(Id.DeathMid, 0.3f, 0.55f, 0.05f, SquelchSample(0.8f, 0.3f), maxDist: 220f);
        Make(Id.DeathGiga, 0.9f, 0.9f, 0.15f, SquelchSample(0.45f, 0.9f), maxDist: 420f);
        Make(Id.SplashSmall, 0.2f, 0.6f, 0.06f, SquashSample(), maxDist: 180f);
        Make(Id.SplashBig, 0.3f, 0.8f, 0.1f, SquashSample(), maxDist: 260f);
        Make(Id.Chatter, 0.2f, 0.4f, 0.15f, BiteSample(), maxDist: 120f);
        Make(Id.ChatterGiga, 0.3f, 0.6f, 0.3f, BiteSample(), maxDist: 260f);
        Make(Id.Squash, 0.2f, 0.7f, 0.06f, SquashSample(), maxDist: 160f);
        Make(Id.Bite, 0.09f, 0.4f, 0.07f, BiteSample(), maxDist: 120f);
        Make(Id.TruckHit, 0.3f, 0.8f, 0.12f, ClangSample(), maxDist: 300f);
        Make(Id.TruckDeath, 1.4f, 1f, 0.5f, ExplosionSample(1.4f, 55f), maxDist: 500f);
        Make(Id.Explosion, 0.6f, 0.9f, 0.06f, ExplosionSample(0.6f, 70f), maxDist: 380f);
        Make(Id.Pickup, 0.12f, 0.35f, 0.04f, ChimeSample(new[] { 880f, 1320f }, 0.12f, 0.06f), maxDist: 120f);
        Make(Id.LevelUp, 0.7f, 0.7f, 0.3f, ChimeSample(new[] { 523f, 659f, 784f, 1046f }, 0.7f, 0.12f), maxDist: 1000f);
        Make(Id.Click, 0.05f, 0.5f, 0.02f, ChimeSample(new[] { 1000f }, 0.05f, 0f), maxDist: 1000f);
        Make(Id.Evolve, 1.2f, 0.9f, 1f, EvolveSample(), maxDist: 1000f);
        Make(Id.AnthillDestroyed, 1.2f, 1f, 0.4f, ExplosionSample(1.2f, 45f), maxDist: 600f);
        Make(Id.Unload, 0.35f, 0.6f, 0.2f, ChimeSample(new[] { 660f, 880f, 1100f }, 0.35f, 0.07f), maxDist: 1000f);

        Make(Id.ShotRifle, 0.14f, 0.45f, 0.045f, ShotSample(1.2f), maxDist: 260f);
        Make(Id.ShotAuto, 0.08f, 0.4f, 0.02f, ShotSample(2.2f), maxDist: 240f);
        Make(Id.ShotCannon, 0.4f, 0.7f, 0.08f, ShotSample(0.7f), maxDist: 340f);
        Make(Id.ShotBig, 0.6f, 0.9f, 0.1f, ShotSample(0.4f), maxDist: 420f);
        Make(Id.ShotRocket, 1.1f, 0.7f, 0.06f, RocketSample(), maxDist: 380f);
        Make(Id.LaunchWhoosh, 3.6f, 0.9f, 0.5f, LaunchWhooshSample(), maxDist: 900f);
        Make(Id.ExplosionSmall, 0.4f, 0.8f, 0.05f, ExplosionSample(0.4f, 90f), maxDist: 300f);
        Make(Id.ExplosionBig, 1.4f, 1f, 0.15f, ExplosionSample(1.4f, 50f), maxDist: 520f);

        // Recorded clips: file name prefix per bank. Missing files leave the synthesized clip in use.
        var all = Resources.LoadAll<AudioClip>("Sfx");
        // Gun shots: layered shot_* bodies (crack, blast, thump) from Tools/Audio/gen_gunshots.py, played at natural pitch
        // (pitching short bangs up is what made them sound like popcorn); tail_* is the outdoor echo, rate-limited.
        Bank(all, Id.Shot, 0.6f, 1f, "shot_rifle_");
        Bank(all, Id.ShotRifle, 0.6f, 1f, "shot_rifle_");
        Bank(all, Id.ShotAuto, 0.45f, 1f, "shot_auto_");
        Bank(all, Id.ShotHeavy, 0.8f, 1f, "shot_cannon_");
        Bank(all, Id.ShotCannon, 0.8f, 1f, "shot_cannon_");
        Bank(all, Id.ShotBig, 1f, 1f, "shot_big_");
        Bank(all, Id.ShotRocket, 0.75f, 1f, "shot_rocket_");
        Tail(all, Id.Shot, 0.35f, 0.3f, "tail_rifle_");
        Tail(all, Id.ShotRifle, 0.35f, 0.3f, "tail_rifle_");
        Tail(all, Id.ShotAuto, 0.3f, 0.22f, "tail_auto_");
        Tail(all, Id.ShotHeavy, 0.5f, 0.4f, "tail_cannon_");
        Tail(all, Id.ShotCannon, 0.5f, 0.4f, "tail_cannon_");
        Tail(all, Id.ShotBig, 0.7f, 0.6f, "tail_big_");
        Tail(all, Id.ShotRocket, 0.3f, 0.5f, "tail_cannon_");
        // Ant voices (user-supplied recordings): death by size, splash on ram / blast kills, idle chatter.
        Bank(all, Id.AntDeath, 0.7f, 1f, "death_small_");
        Bank(all, Id.DeathMid, 0.75f, 1f, "death_mid_");
        Bank(all, Id.DeathGiga, 1f, 1f, "death_giga_");
        Bank(all, Id.QueenDeath, 1f, 1f, "death_queen_");
        Bank(all, Id.SplashSmall, 0.7f, 1f, "splash_small_");
        Bank(all, Id.SplashBig, 0.9f, 1f, "splash_big_");
        Bank(all, Id.Chatter, 0.45f, 1f, "chat_");
        Bank(all, Id.ChatterGiga, 0.9f, 0.55f, "chat_");   // same voices pitched down: bass-heavy giants
        Bank(all, Id.ExplosionSmall, 0.8f, 1f, "boom_small_");
        Bank(all, Id.Explosion, 0.9f, 1f, "boom_mid_");
        Bank(all, Id.ExplosionBig, 1f, 0.7f, "boom_big_", "boom_mid_");   // mid bangs pitched down
        Bank(all, Id.AnthillDestroyed, 1f, 0.65f, "boom_big_", "boom_mid_");
        Bank(all, Id.TruckDeath, 1f, 0.65f, "boom_big_", "boom_mid_");

        voices = new AudioSource[Voices];
        voiceGen = new int[Voices];
        for (int i = 0; i < Voices; i++)
        {
            var s = new GameObject("Voice" + i).AddComponent<AudioSource>();
            s.transform.SetParent(transform, false);
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 25f;
            s.dopplerLevel = 0f;
            voices[i] = s;
        }

        engine = new GameObject("Engine").AddComponent<AudioSource>();
        engine.transform.SetParent(transform, false);
        // The sound is synthesized live by EngineSynth (OnAudioFilterRead); the clip is only a silent carrier that keeps the source running.
        engine.clip = AudioClip.Create("EngineCarrier", 1024, 1, SampleRate, false);
        engine.loop = true;
        synth = engine.gameObject.AddComponent<EngineSynth>();
        engine.spatialBlend = 0f;
        engine.volume = 0f;
        engine.playOnAwake = false;
        engine.Play();
    }

    // Diesel feel: idle ~700 rpm, redline ~2600 (the gearbox rpm is only rescaled), see ENGINE_AUDIO.md.
    const float FeelIdle = 700f, FeelRedline = 2100f;   // was 2600: the top of the range sounded like a mosquito
    const float ShiftRpmDip = 0.07f, ShiftGainDip = 0.5f;

    void Update()
    {
        // Engine: the synth rpm follows the gearbox revs (rise within a gear, fall at an upshift, rise at a downshift) with a
        // short throttle-cut dip during the shift; silent in menus, when paused or dead.
        var game = GameManager.Instance;
        float target = 0f, gain = 1f, feel = FeelIdle, load = 0f;
        int cyl = 4; bool turbo = false, diesel = true, vee = true; float perCyl = 1f;
        if (game != null && game.IsStarted && !game.IsPaused && game.LocalTruck != null && game.LocalTruck.IsAlive)
        {
            var car = game.LocalTruck.Car;
            if (car != null)
            {
                float rpm01 = Mathf.Clamp01((car.Rpm - car.IdleRpm) / Mathf.Max(1f, car.RedlineRpm - car.IdleRpm));
                load = car.Throttle;
                // Louder under load: the chug rises with the pedal.
                target = 0.16f + rpm01 * 0.06f + load * 0.1f;
                // Shift cut: the dip is a half sine over the shift, so it follows the (tunable) shift time.
                float dip = car.Shifting ? Mathf.Sin(car.ShiftProgress * Mathf.PI) : 0f;
                gain = 1f - ShiftGainDip * dip;
                // The real engine of the model (TruckSpec): cylinders, diesel or petrol, and how high it revs. The feel range
                // follows the real redline but stays under ~2600 (above that the synth turns into a mosquito, see ENGINE_AUDIO.md).
                var spec = car.Spec;
                cyl = spec.cylinders > 0 ? spec.cylinders : 6;
                diesel = spec.diesel;
                vee = spec.vee;
                float disp = spec.displacementL;
                turbo = spec.diesel && spec.powerHp >= 200f;   // KamAZ-740 / YaMZ-238 rigs: a faint turbo hum
                var upgrade = game.LocalTruck.Engine;
                if (upgrade != null)
                {
                    // ENGINE_UPGRADES.md: the Mamont swap is its own diesel V10 whatever the chassis had.
                    if (upgrade.Swapped) { cyl = Mathf.Max(1, upgrade.Cylinders(spec)); diesel = upgrade.Diesel(spec); vee = upgrade.Vee(spec); disp = upgrade.Displacement(spec); }
                    turbo |= upgrade.HasTurbo;
                }
                // Litres per cylinder (ENGINE_SPECS.md): 0.5 L (GAZ V8) .. 1.9 L (YaMZ diesels) -> deeper, longer strokes.
                if (disp > 0f) perCyl = disp / cyl;
                float feelTop = Mathf.Clamp(car.RedlineRpm * 0.85f, FeelRedline, 2600f);
                float feelIdle = diesel ? FeelIdle : 620f;
                feel = Mathf.Lerp(feelIdle, feelTop, rpm01) * (1f - ShiftRpmDip * dip);
            }
        }
        engineVolume = Mathf.MoveTowards(engineVolume, target, Time.unscaledDeltaTime * 0.5f);
        float outGain = engineVolume * gain * EngineVolume;
        engine.volume = 1f;   // the volume is applied inside the synth (see EngineSynth)
        engine.mute = outGain < 0.0005f;
        synth.Set(feel, load, cyl, turbo, outGain, diesel, perCyl, vee);
        if (EngineLog != null && game != null && game.LocalTruck != null && game.LocalTruck.Car != null)
        {
            var c = game.LocalTruck.Car;
            EngineLog.Add($"{Time.time:0.00} g{c.Gear} {(c.Shifting ? "S" : "-")} rpm{c.Rpm:0} km/h{c.SpeedKmh:0.0} thr{c.Throttle:0.0} feel{feel:0} fireHz{synth.FireHz:0.0} clat{synth.Clatter:0.00} cyl{cyl} cb{synth.Callbacks} peak{synth.Peak:0.000} rms{Mathf.Sqrt(synth.MeanSquare):0.000} vol{outGain:0.000}");
        }
    }

    void PlayAt(Id id, Vector3 position, float volume, float pitch, bool spatial)
    {
        int i = (int)id;
        if (clips == null || clips[i] == null) return;
        float now = Time.unscaledTime;
        if (now - lastPlayed[i] < minGap[i]) return;

        float vol = baseVolume[i] * volume * MasterVolume;
        if (spatial)
        {
            var cam = Camera.main;
            if (cam == null) return;
            float dist = Vector3.Distance(cam.transform.position, position);
            if (dist > maxDistance[i]) return;
        }
        var bank = banks[i];
        // Banks already hold distinct variants: keep the random detune small so shots keep their natural pitch.
        float p = bank != null ? pitch * bankPitch[i] * (0.97f + (float)rng.NextDouble() * 0.06f) : pitch * (0.92f + (float)rng.NextDouble() * 0.16f);
        if (!Voice(position, spatial, maxDistance[i], bank != null ? bank[rng.Next(bank.Length)] : clips[i], vol, p)) return;
        lastPlayed[i] = now;
        int main = lastVoice;

        var tail = tails[i];
        if (tail != null && now - lastTail[i] >= tailGap[i]
            && Voice(position, spatial, maxDistance[i] * 1.5f, tail[rng.Next(tail.Length)], vol * tailVolume[i], p))
            lastTail[i] = now;
        lastVoice = main;
    }

    bool Voice(Vector3 position, bool spatial, float maxDist, AudioClip clip, float volume, float pitch)
    {
        int free = -1;
        for (int k = 0; k < voices.Length; k++)
            if (!voices[k].isPlaying) { free = k; break; }
        if (free < 0) return false;
        var v = voices[free];
        voiceGen[free] = (voiceGen[free] + 1) & 0x7FFFFF;
        lastVoice = free;
        v.transform.position = position;
        v.spatialBlend = spatial ? 1f : 0f;
        v.maxDistance = maxDist;
        v.clip = clip;
        v.volume = Mathf.Clamp01(volume);
        v.pitch = pitch;
        v.Play();
        return true;
    }

    // ---------- Synthesis ----------

    delegate float Wave(float t, float duration);

    void Make(Id id, float duration, float volume, float gap, Wave wave, float maxDist)
    {
        int n = Mathf.CeilToInt(duration * SampleRate);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)SampleRate, duration), -1f, 1f);
        var clip = AudioClip.Create(id.ToString(), n, 1, SampleRate, false);
        clip.SetData(data, 0);
        clips[(int)id] = clip;
        baseVolume[(int)id] = volume;
        minGap[(int)id] = gap;
        maxDistance[(int)id] = maxDist;
    }

    void Bank(AudioClip[] all, Id id, float volume, float pitch, params string[] prefixes)
    {
        var list = new System.Collections.Generic.List<AudioClip>();
        foreach (var c in all)
            foreach (var p in prefixes)
                if (c.name.StartsWith(p)) { list.Add(c); break; }
        if (list.Count == 0) return;
        banks[(int)id] = list.ToArray();
        baseVolume[(int)id] = volume;
        bankPitch[(int)id] = pitch;
    }

    void Tail(AudioClip[] all, Id id, float volume, float gap, string prefix)
    {
        var list = new System.Collections.Generic.List<AudioClip>();
        foreach (var c in all)
            if (c.name.StartsWith(prefix)) list.Add(c);
        if (list.Count == 0) return;
        tails[(int)id] = list.ToArray();
        tailVolume[(int)id] = volume;
        tailGap[(int)id] = gap;
        lastTail[(int)id] = -10f;
    }

    float Noise() => (float)rng.NextDouble() * 2f - 1f;

    // One-pole low-pass state shared by the noise based waves (each wave has its own closure).
    Wave ShotSample(float pitch)
    {
        float low = 0f;
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * 28f * pitch);
            low += (Noise() - low) * Mathf.Lerp(0.6f, 0.12f, Mathf.Clamp01(t * 12f));
            float thump = Mathf.Sin(2f * Mathf.PI * (150f * pitch) * t * Mathf.Exp(-t * 6f)) * Mathf.Exp(-t * 35f);
            return (low * 1.6f * env + thump * 0.9f) * 0.9f;
        };
    }

    // Rocket launch: ignition thump, then a hissing motor roar that swells and fades.
    Wave RocketSample()
    {
        float low = 0f, band = 0f;
        return (t, d) =>
        {
            float swell = Mathf.Clamp01(t * 25f) * Mathf.Exp(-Mathf.Max(0f, t - 0.25f) * 2.6f);
            low += (Noise() - low) * Mathf.Lerp(0.55f, 0.18f, Mathf.Clamp01(t * 1.5f));
            band += (low - band) * 0.5f;
            float thump = Mathf.Sin(2f * Mathf.PI * 70f * t * Mathf.Exp(-t * 3f)) * Mathf.Exp(-t * 12f);
            return (band * 1.5f * swell + thump * 0.9f) * 0.8f;
        };
    }

    // Missile leaving the silo: rumbling roar that swells, then a hissing fade as it climbs away.
    Wave LaunchWhooshSample()
    {
        float low = 0f, band = 0f;
        return (t, d) =>
        {
            float swell = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.9f)) * Mathf.Exp(-Mathf.Max(0f, t - 1.2f) * 0.9f);
            low += (Noise() - low) * Mathf.Lerp(0.12f, 0.45f, Mathf.Clamp01(t / 2.5f));   // darker roar that brightens into a hiss
            band += (low - band) * 0.4f;
            float rumble = Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.35f * Mathf.Exp(-Mathf.Max(0f, t - 0.8f) * 1.2f);
            float edge = Mathf.Clamp01((d - t) / 0.4f);
            return (band * 2.2f + rumble) * swell * edge * 0.8f;
        };
    }

    Wave HitSample()
    {
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * 55f);
            return (Noise() * 0.5f + Mathf.Sin(2f * Mathf.PI * 190f * t * (1f - t * 4f))) * env;
        };
    }

    Wave SquelchSample(float pitch, float length)
    {
        float low = 0f;
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * (6f / length)) * Mathf.Clamp01(t * 200f);
            low += (Noise() - low) * 0.25f;
            float f = Mathf.Lerp(520f, 130f, Mathf.Clamp01(t / length)) * pitch;
            float wobble = Mathf.Sin(2f * Mathf.PI * 38f * t);
            return (low * 0.9f + Mathf.Sin(2f * Mathf.PI * f * t) * 0.5f * (0.6f + 0.4f * wobble)) * env;
        };
    }

    Wave SquashSample()
    {
        float low = 0f;
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * 22f);
            low += (Noise() - low) * 0.18f;
            return (low * 1.2f + Mathf.Sin(2f * Mathf.PI * 85f * t)) * env;
        };
    }

    Wave BiteSample()
    {
        float prev = 0f;
        return (t, d) =>
        {
            float n = Noise();
            float high = n - prev * 0.6f;
            prev = n;
            return high * Mathf.Exp(-t * 70f) * 0.8f;
        };
    }

    Wave ClangSample()
    {
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * 14f);
            float s = Mathf.Sin(2f * Mathf.PI * 420f * t) + 0.7f * Mathf.Sin(2f * Mathf.PI * 713f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 1137f * t);
            return (s * 0.35f + Noise() * Mathf.Exp(-t * 90f)) * env;
        };
    }

    Wave ExplosionSample(float length, float freq)
    {
        float low = 0f;
        return (t, d) =>
        {
            float env = Mathf.Exp(-t * (4.5f / length)) * Mathf.Clamp01(t * 400f);
            low += (Noise() - low) * Mathf.Lerp(0.5f, 0.04f, Mathf.Clamp01(t * 3f));
            return (low * 1.8f + Mathf.Sin(2f * Mathf.PI * freq * t * Mathf.Exp(-t * 1.5f)) * 1.2f) * env;
        };
    }

    Wave ChimeSample(float[] notes, float length, float step)
    {
        return (t, d) =>
        {
            float sum = 0f;
            for (int i = 0; i < notes.Length; i++)
            {
                float local = t - i * step;
                if (local < 0f) continue;
                sum += Mathf.Sin(2f * Mathf.PI * notes[i] * local) * Mathf.Exp(-local * (notes.Length > 1 ? 7f : 90f)) * Mathf.Clamp01(local * 600f);
            }
            return sum * 0.6f;
        };
    }

    Wave EvolveSample()
    {
        return (t, d) =>
        {
            float f = 90f + 260f * Mathf.Pow(t / d, 2f);
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d));
            float s = Mathf.Sin(2f * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * f * 2.01f * t) + 0.25f * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * 0.5f * t));
            return s * env * 0.5f;
        };
    }

    // Seamless loop: every component has a whole number of cycles in the clip.
}
