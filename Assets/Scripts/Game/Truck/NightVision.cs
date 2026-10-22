using UnityEngine;
using UnityEngine.InputSystem;

// Night-vision goggles (NVG.md). Bought in the garage ("Оснащение", PartSlot.NightVision, level 1/2); key X toggles.
// Pushes the _Nvg_* shader globals every frame; the full-screen pass lives in Ps1PostFeature ("Ps1/Nvg").
public class NightVision : MonoBehaviour
{
    public static NightVision Instance { get; private set; }

    public const float FadeSeconds = 0.25f;

    public bool On { get; private set; }
    public int Level { get; private set; }          // 0 = none, 1 = green single tube, 2 = green-blue four tubes
    public static float Intensity { get; private set; }   // 0..1 fade, read by Ps1PostFeature (0 = pass skipped)

    TruckEntity owner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("NightVision");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NightVision>();
    }

    void Update()
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.LocalTruck : null;
        if (truck != owner) { owner = truck; On = false; }   // new game / load / other truck: always starts off

        Level = truck != null && truck.Loadout != null ? truck.Loadout.CommittedNvgLevel : 0;
        bool blocked = truck == null || !truck.IsAlive || truck.InGarage || (truck.Loadout != null && truck.Loadout.Previewing);
        if (Level == 0 || blocked) On = false;

        var kb = Keyboard.current;
        if (On == false && Level > 0 && !blocked && !game.IsPaused && kb != null && kb.xKey.wasPressedThisFrame)
        {
            On = true;
            Sfx.Play2D(Sfx.Id.Click);
        }
        else if (On && !game.IsPaused && kb != null && kb.xKey.wasPressedThisFrame)
        {
            On = false;
            Sfx.Play2D(Sfx.Id.Click);
        }

        Intensity = Mathf.MoveTowards(Intensity, On ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        if (Intensity <= 0f) return;
        var cycle = DayNightCycle.Instance;
        float night = cycle != null ? cycle.Night : 1f;
        bool quad = Level >= 2;
        Color tint = quad ? new Color(0.2f, 0.85f, 0.95f) : new Color(0.25f, 1f, 0.3f);
        Shader.SetGlobalVector("_Nvg_P", new Vector4(Intensity, Mathf.Lerp(3f, 24f, night), Time.time, quad ? 2f : 1f));
        Shader.SetGlobalColor("_Nvg_Tint", tint);
    }
}
