using UnityEngine;

// Real-time diesel truck engine, written straight into the audio buffer (OnAudioFilterRead). No clip: a clip would only be
// pitch-shifted, which sounds like a petrol whine. Per firing stroke it makes a low "thump" (sine burst around 50-70 Hz) plus a
// short filtered-noise "clatter" (diesel knock, loudest at idle), with random per-stroke amplitude so the idle is lumpy.
// Cylinder count, layout and size come from the real engine (TruckSpec / swap engine); a faint turbo hum under load. See ENGINE_AUDIO.md.
public class EngineSynth : MonoBehaviour
{
    // Written by the main thread (Sfx.Update), read by the audio thread.
    volatile float rpmTarget = 700f;
    volatile float loadTarget;
    volatile int cylinderCount = 4;
    volatile bool turbo;
    // Output gain, applied here: AudioSource.volume does NOT scale what OnAudioFilterRead writes (measured), so the
    // menu / pause silence and the Engine slider must be applied by the synth itself.
    volatile float gainTarget;

    public float FeelRpm { get; private set; }
    public float FireHz => CapFire(FeelRpm / 120f * cylinderCount);
    // true = the original (whiny at high rpm) voicing, for A/B by ear.
    public static bool Legacy;
    // Above ~55 Hz the strokes fuse into a buzz; compress the firing rate there instead of letting it climb to 170 Hz.
    static float CapFire(float hz) { return Legacy || hz < 55f ? hz : 55f + (hz - 55f) * 0.35f; }
    public float Clatter { get; private set; }
    // Tests: audio-thread callback count and the peak / mean square of what was written (no ears on the CLI).
    public volatile int Callbacks;
    public volatile float Peak, MeanSquare;

    // Audio thread state.
    System.Random rng = new System.Random(11);
    float rpm = 700f, gain, load, phase, thumpPhase, thumpEnv, thumpAmp, clatterEnv, clatterAmp, lp, turboPhase, drift, roar, master;
    int stroke;
    float interval = 1f;
    int sampleRate = 48000;

    // Petrol engines (GAZ / ZIL): almost no knock, a deeper and longer thump, and on a V8 the uneven cross-plane
    // "burble" at low revs. Diesels (Ural, KamAZ, KrAZ, the Mamont swap) keep the original voicing.
    volatile bool dieselVoice = true;
    // Engine layout (ENGINE_SPECS.md): litres per cylinder sets the thump pitch / length and the body weight; a V6
    // (YaMZ-236, 90 deg) fires unevenly (alternate 90 / 150 deg gaps) = its tractor-like gallop; a V8 has the
    // cross-plane burble (strong on the petrol ones, milder on the diesels); inline engines fire evenly.
    volatile float litresPerCylinder = 1f;
    volatile bool veeLayout = true;

    public void Set(float feelRpm, float loadValue, int cylinders, bool hasTurbo, float outputGain, bool diesel = true, float perCylinderL = 1f, bool vee = true)
    {
        litresPerCylinder = perCylinderL > 0f ? perCylinderL : 1f; veeLayout = vee;
        rpmTarget = feelRpm; loadTarget = loadValue; cylinderCount = cylinders; turbo = hasTurbo; gainTarget = outputGain;
        dieselVoice = diesel;
        FeelRpm = feelRpm;
        // Knock is strongest at low revs and without load, as on a real diesel.
        Clatter = Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(700f, 2100f, feelRpm)) * Mathf.Lerp(1f, 0.8f, loadValue) * (diesel ? 1f : 0.2f);
    }

    void Awake() { sampleRate = AudioSettings.outputSampleRate; }

    float Rand() { return (float)rng.NextDouble(); }

    void OnAudioFilterRead(float[] data, int channels)
    {
        float tgtRpm = rpmTarget, tgtLoad = loadTarget, tgtGain = gainTarget;
        int cyl = Mathf.Max(1, cylinderCount);
        bool hasTurbo = turbo;
        bool petrol = !dieselVoice;
        bool v = veeLayout;
        // Bigger cylinders: lower, longer thump and a heavier body (0.5 L -> x1.15 pitch, 1.9 L -> x0.86).
        float size = Mathf.Clamp(Mathf.Pow(0.9f / Mathf.Max(0.2f, litresPerCylinder), 0.22f), 0.82f, 1.16f);
        float body = Mathf.Clamp(Mathf.Sqrt(litresPerCylinder / 1.1f), 0.7f, 1.35f);
        bool unevenV6 = v && cyl == 6;
        float dt = 1f / sampleRate;
        float pk = 0f, sq = 0f;
        for (int i = 0; i < data.Length; i += channels)
        {
            // Smooth the controls per sample (about 15 ms): fast enough to hear a shift, slow enough to avoid clicks.
            rpm += (tgtRpm - rpm) * 0.0014f;
            load += (tgtLoad - load) * 0.0007f;
            gain += (tgtGain - gain) * 0.002f;
            bool soft = !Legacy;
            float rpm01 = Mathf.Clamp01((rpm - 700f) / (soft ? 1400f : 1900f));

            float fireHz = CapFire(rpm / 120f * cyl);
            phase += fireHz * dt;
            if (phase >= interval)
            {
                phase -= interval;
                stroke++;
                // 90 deg V6: the gaps alternate short / long (mean 1), steadier with revs as the strokes fuse.
                interval = unevenV6 ? 1f + (stroke % 2 == 0 ? -1f : 1f) * Mathf.Lerp(0.2f, 0.1f, rpm01) : 1f;
                // Lumpy: each stroke differs; the whole thing steadies with revs.
                float lump = Mathf.Lerp(0.45f, 0.12f, rpm01);
                float a = 1f - lump * Rand();
                if (stroke % cyl == 0) a *= Mathf.Lerp(0.55f, 0.9f, rpm01);   // the stroke that starts a new cycle is weaker
                // Cross-plane V8: two strokes of every eight bunch up with their neighbours -> the lumpy "burble".
                if (v && cyl == 8 && (stroke % 8 == 3 || stroke % 8 == 7)) a *= Mathf.Lerp(petrol ? 1.6f : 1.3f, 1.1f, rpm01);
                thumpAmp = a * (0.7f + 0.3f * load);
                thumpEnv = 1f;
                thumpPhase = 0f;
                clatterAmp = a * Mathf.Lerp(0.5f, 0.2f, rpm01) * Mathf.Lerp(1f, 0.8f, load) * (petrol ? 0.15f : 1f);
                clatterEnv = 1f;
            }
            // Thump: 48..72 Hz sine, decays in ~30 ms, slightly longer when the strokes are slower.
            float f0 = soft ? 46f + 14f * rpm01 : 48f + 24f * rpm01;
            if (petrol) f0 *= 0.85f;
            f0 *= size;
            thumpPhase += f0 * dt;
            float thump = Mathf.Sin(thumpPhase * 6.2831853f) * thumpEnv * thumpAmp;
            thumpEnv *= 1f - dt * Mathf.Lerp(34f, 60f, rpm01) * (petrol ? 0.7f : 1f) * size;
            // Clatter: white noise through a one-pole low-pass (~1.5 kHz), very short envelope.
            float noise = Rand() * 2f - 1f;
            lp += (noise - lp) * (soft ? Mathf.Lerp(0.14f, 0.05f, rpm01) : 0.18f);   // darker clatter at high rpm
            float clat = lp * clatterEnv * clatterAmp * (soft ? Mathf.Lerp(1f, 0.6f, rpm01) : 1f);
            clatterEnv *= 1f - dt * 260f;
            // Slow body rumble at half the firing rate.
            drift += fireHz * 0.5f * dt;
            if (drift > 1f) drift -= 1f;
            float rumble = Mathf.Sin(drift * 6.2831853f) * 0.12f * (0.5f + load) * body;
            float s = thump * 0.9f + clat * 0.55f + rumble;
            if (hasTurbo)
            {
                // Soft voicing: a low, quiet hum (the old 1.5..4 kHz sine was a pure whistle).
                turboPhase += (soft ? 600f + 500f * rpm01 : 1500f + 2500f * rpm01) * dt;
                if (turboPhase > 1f) turboPhase -= 1f;
                s += Mathf.Sin(turboPhase * 6.2831853f) * (soft ? 0.008f : 0.025f) * load * rpm01;
            }
            if (soft)
            {
                // Low roar that takes over from the pulses at high rpm (heavily low-passed noise, ~100 Hz), then a master
                // low-pass that closes with rpm (~2.5 kHz at idle, ~0.9 kHz at redline) so nothing above that can whine.
                roar += (noise - roar) * 0.012f;
                s += roar * rpm01 * (0.5f + load) * 1.6f;
                master += (s - master) * Mathf.Lerp(0.30f, 0.12f, rpm01);
                s = master;
            }
            s = s / (1f + Mathf.Abs(s)) * gain;   // soft clip, then the output gain
            for (int c = 0; c < channels; c++) data[i + c] = s;
            float abs = s < 0f ? -s : s;
            if (abs > pk) pk = abs;
            sq += s * s;
        }
        Callbacks++;
        Peak = pk;
        MeanSquare = sq / Mathf.Max(1, data.Length / channels);
    }
}
