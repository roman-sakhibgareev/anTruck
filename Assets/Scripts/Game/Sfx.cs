using UnityEngine;

// Simple sound effects, all synthesized at start (no audio assets): shots, hits, ant deaths,
// bites, explosions, pickups, UI clicks and the truck engine. Self-installing — call
// Sfx.Play(...) from anywhere; nothing happens when the audio is not available.
public class Sfx : MonoBehaviour
{
    public enum Id
    {
        Shot, ShotHeavy, Hit, AntDeath, QueenDeath, Squash, Bite, TruckHit, TruckDeath,
        Explosion, Pickup, LevelUp, Click, Evolve, AnthillDestroyed, Unload, Count,
    }

    const int SampleRate = 22050;
    const int Voices = 28;

    static Sfx instance;
    // Volume of everything but the engine (effects slider) and of the engine alone (engine slider).
    public static float MasterVolume = 1f;
    public static float EngineVolume = 1f;

    // Test readout of what the engine voice is doing (pitch / volume before the sliders).
    // Tests: set to a list to record one line per frame (gear, shift flag, rpm, pitch, volume).
    public static System.Collections.Generic.List<string> EngineLog;
    public static float EnginePitchNow => instance != null && instance.engine != null ? instance.engine.pitch : 0f;
    public static float EngineGainNow => instance != null ? instance.engineVolume : 0f;

    AudioClip[] clips;
    AudioSource[] voices;
    float[] lastPlayed;
    float[] minGap;
    float[] baseVolume;
    float[] maxDistance;
    AudioSource engine;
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

    // Interface sound (no position).
    public static void Play2D(Id id, float volume = 1f, float pitch = 1f)
    {
        if (instance != null) instance.PlayAt(id, Vector3.zero, volume, pitch, false);
    }

    void Awake()
    {
        clips = new AudioClip[(int)Id.Count];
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

        voices = new AudioSource[Voices];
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
        engine.clip = EngineClip();
        engine.loop = true;
        engine.spatialBlend = 0f;
        engine.volume = 0f;
        engine.playOnAwake = false;
        engine.Play();
    }

    // Engine pitch range at idle / redline, and how the shift cut sounds (see ENGINE_AUDIO.md).
    const float PitchIdle = 0.62f, PitchRedline = 1.75f;
    const float ShiftPitchDip = 0.07f, ShiftGainDip = 0.5f;

    void Update()
    {
        // Engine: pitch follows the gearbox revs (rise within a gear, fall at an upshift, rise at a downshift) with a
        // short throttle-cut dip during the shift; silent in menus, when paused or dead.
        var game = GameManager.Instance;
        float target = 0f, pitch = 0.7f, gain = 1f;
        if (game != null && game.IsStarted && !game.IsPaused && game.LocalTruck != null && game.LocalTruck.IsAlive)
        {
            var car = game.LocalTruck.Car;
            float rpm01;
            if (car != null)
            {
                var t = car.Tuning;
                rpm01 = Mathf.Clamp01((car.Rpm - t.idleRpm) / Mathf.Max(1f, car.RedlineRpm - t.idleRpm));
                // Louder under load: pedal down raises the volume a little.
                target = 0.1f + rpm01 * 0.08f + car.Throttle * 0.05f;
                // Shift cut: the dip is a half sine over the shift, so it follows the (tunable) shift time.
                float dip = car.Shifting ? Mathf.Sin(car.ShiftProgress * Mathf.PI) : 0f;
                gain = 1f - ShiftGainDip * dip;
                pitch = Mathf.Lerp(PitchIdle, PitchRedline, rpm01) * (1f - ShiftPitchDip * dip);
            }
            else
            {
                float speed = game.LocalTruck.Speed;
                target = 0.1f + Mathf.Clamp01(speed / 18f) * 0.12f;
                pitch = 0.7f + Mathf.Clamp01(speed / 20f) * 1.1f;
            }
        }
        engineVolume = Mathf.MoveTowards(engineVolume, target, Time.unscaledDeltaTime * 0.5f);
        engine.volume = engineVolume * gain * EngineVolume;
        // Quick follow so the revs fall / rise audibly at a shift (the old 4/s smoothing hid it).
        engine.pitch = Mathf.Lerp(engine.pitch, pitch, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        if (EngineLog != null && game != null && game.LocalTruck != null && game.LocalTruck.Car != null)
        {
            var c = game.LocalTruck.Car;
            EngineLog.Add($"{Time.time:0.00} g{c.Gear} {(c.Shifting ? "S" : "-")} rpm{c.Rpm:0} km/h{c.SpeedKmh:0.0} thr{c.Throttle:0.0} pitch{engine.pitch:0.000} vol{engine.volume:0.000}");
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
        AudioSource v = null;
        for (int k = 0; k < voices.Length; k++)
            if (!voices[k].isPlaying) { v = voices[k]; break; }
        if (v == null) return;

        lastPlayed[i] = now;
        v.transform.position = position;
        v.spatialBlend = spatial ? 1f : 0f;
        v.maxDistance = maxDistance[i];
        v.clip = clips[i];
        v.volume = Mathf.Clamp01(vol);
        v.pitch = pitch * (0.92f + (float)rng.NextDouble() * 0.16f);
        v.Play();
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
    AudioClip EngineClip()
    {
        const float length = 0.5f;
        int n = Mathf.RoundToInt(length * SampleRate);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float s = 0f;
            for (int h = 1; h <= 6; h++) s += Mathf.Sin(2f * Mathf.PI * 40f * h * t + h) / h;
            float pulse = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 20f * t);
            data[i] = s * pulse * 0.45f;
        }
        var clip = AudioClip.Create("Engine", n, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
