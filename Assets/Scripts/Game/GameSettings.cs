using UnityEngine;

// Player preferences (not part of the save): camera sensitivity, zoom speed, follow mode.
public static class GameSettings
{
    const string SensitivityKey = "cam.sensitivity";
    const string ZoomKey = "cam.zoomSpeed";
    const string FollowKey = "cam.follow";

    static bool loaded;
    static float sensitivity, zoomSpeed;
    static bool follow;

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        zoomSpeed = PlayerPrefs.GetFloat(ZoomKey, 1f);
        follow = PlayerPrefs.GetInt(FollowKey, 1) != 0;
    }

    // Multipliers on CameraFollow's base values; 1 = default.
    public static float MouseSensitivity
    {
        get { Load(); return sensitivity; }
        set { Load(); sensitivity = value; PlayerPrefs.SetFloat(SensitivityKey, value); PlayerPrefs.Save(); }
    }

    public static float ZoomSpeed
    {
        get { Load(); return zoomSpeed; }
        set { Load(); zoomSpeed = value; PlayerPrefs.SetFloat(ZoomKey, value); PlayerPrefs.Save(); }
    }

    // Size of the player-facing UI (HUD, menus), 1 = full size. Applied live to all UI canvases.
    public const float MinUiScale = 0.6f, MaxUiScale = 1.2f;
    public static float UiScale
    {
        get { return Mathf.Clamp(PlayerPrefs.GetFloat("ui.scale", 0.8f), MinUiScale, MaxUiScale); }
        set
        {
            PlayerPrefs.SetFloat("ui.scale", Mathf.Clamp(value, MinUiScale, MaxUiScale));
            PlayerPrefs.Save();
            UIFactory.ApplyUiScale();
        }
    }

    // Top-right stats panel: 0 hidden, 1 compact (default), 2 full. Cycled with I.
    public static int StatsPanel
    {
        get { return Mathf.Clamp(PlayerPrefs.GetInt("ui.stats", 1), 0, 2); }
        set { PlayerPrefs.SetInt("ui.stats", Mathf.Clamp(value, 0, 2)); PlayerPrefs.Save(); }
    }

    // Auto-targeting mode of the truck weapons (TargetMode: 0 closest, 1 highest HP, 2 lowest HP). Keys Ctrl+1 / Ctrl+2 / Ctrl+3.
    // Session-only (not in PlayerPrefs): every new game / load / respawn starts on Closest.
    static TargetMode targetMode = TargetMode.Closest;
    public static TargetMode TargetMode
    {
        get { return targetMode; }
        set { targetMode = value; }
    }

    // First-run audio levels (used until the player moves a slider).
    public const float DefaultEffectsVolume = 0.3f, DefaultEngineVolume = 0.3f, DefaultMusicVolume = 0.15f;

    // Volume of all sound except the truck engine (guns, impacts, ants, interface, weather), 0..1.
    // Migrates the old single "audio.volume" value when the new key was never saved.
    public static float EffectsVolume
    {
        get { return PlayerPrefs.GetFloat("audio.effects", PlayerPrefs.GetFloat("audio.volume", DefaultEffectsVolume)); }
        set { PlayerPrefs.SetFloat("audio.effects", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
    }

    // Background music volume, 0..1.
    public static float MusicVolume
    {
        get { return PlayerPrefs.GetFloat("audio.music", DefaultMusicVolume); }
        set { PlayerPrefs.SetFloat("audio.music", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
    }

    // Volume of the truck engine only, 0..1 (same migration from the old single value).
    public static float EngineVolume
    {
        get { return PlayerPrefs.GetFloat("audio.engine", PlayerPrefs.GetFloat("audio.volume", DefaultEngineVolume)); }
        set { PlayerPrefs.SetFloat("audio.engine", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
    }

    // Camera distance the player last zoomed to, per camera (0 = never set, use the camera's default).
    public static float OrbitDistance
    {
        get { return PlayerPrefs.GetFloat("cam.distanceOrbit", 0f); }
        set { PlayerPrefs.SetFloat("cam.distanceOrbit", value); }
    }

    public static float ManualDistance
    {
        // Key bumped when the aim camera moved onto the turret: the old remembered 3.5 m zoom no longer applies.
        get { return PlayerPrefs.GetFloat("cam.distanceManualTurret", -1f); }
        set { PlayerPrefs.SetFloat("cam.distanceManualTurret", value); }
    }

    // Separate sensitivity of the manual-fire (aim) camera; multiplier, 1 = default.
    public static float MouseSensitivityManual
    {
        get { return PlayerPrefs.GetFloat("cam.sensitivityManual", 1f); }
        set { PlayerPrefs.SetFloat("cam.sensitivityManual", value); PlayerPrefs.Save(); }
    }

    // Manual-fire camera: on = mouse up tilts the view down (like the orbit camera with its default);
    // off (default) = mouse up looks up, as in a shooter.
    public static bool InvertVerticalManual
    {
        get { return PlayerPrefs.GetInt("cam.invertYManual", 0) != 0; }
        set { PlayerPrefs.SetInt("cam.invertYManual", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // Flips the orbit camera's vertical mouse direction. On by default: mouse up raises the camera pitch
    // (looks down at the truck); off is the original behaviour (mouse up looks up).
    public static bool InvertVertical
    {
        get { return PlayerPrefs.GetInt("cam.invertY", 1) != 0; }
        set { PlayerPrefs.SetInt("cam.invertY", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // Camera swings back behind the truck after the player stops moving the mouse for a while.
    public static bool CameraFollow
    {
        get { Load(); return follow; }
        set { Load(); follow = value; PlayerPrefs.SetInt(FollowKey, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // ---------- Graphics (applied by GraphicsApplier; defaults reproduce the original look) ----------

    static bool GfxBool(string key, bool def) => PlayerPrefs.GetInt(key, def ? 1 : 0) != 0;
    static void SetGfxBool(string key, bool v) { PlayerPrefs.SetInt(key, v ? 1 : 0); PlayerPrefs.Save(); GraphicsApplier.Apply(); }
    static int GfxInt(string key, int def, int min, int max) => Mathf.Clamp(PlayerPrefs.GetInt(key, def), min, max);
    static void SetGfxInt(string key, int v, int min, int max) { PlayerPrefs.SetInt(key, Mathf.Clamp(v, min, max)); PlayerPrefs.Save(); GraphicsApplier.Apply(); }

    // Master switch: off = every graphics option below is ignored and the original look is used.
    public static bool GfxEnhanced { get => GfxBool("gfx.on", true); set => SetGfxBool("gfx.on", value); }

    // Shadow quality: 0 low (50 m, 2048 map = original), 1 medium (100 m), 2 high (150 m, 4096 map).
    public const int MaxShadowQuality = 2;
    public static int ShadowQuality { get => GfxInt("gfx.shadows", 0, 0, MaxShadowQuality); set => SetGfxInt("gfx.shadows", value, 0, MaxShadowQuality); }

    // Grass and small ground detail (terrain details): 0 off, 1 low, 2 medium, 3 high (default), 4 ultra.
    // Distance/density per tier in GraphicsApplier. Docs/Design/FOLIAGE.md.
    public const int MaxGrassQuality = 4;
    public static int GrassQuality { get => GfxInt("gfx.grass", 3, 0, MaxGrassQuality); set => SetGfxInt("gfx.grass", value, 0, MaxGrassQuality); }

    // Effects quality (skills, acid spit/puddles): 0 low (few particles, no lights/trails/steam), 1 high (default).
    public const int MaxFxQuality = 1;
    public static int FxQuality { get => GfxInt("gfx.fx", 1, 0, MaxFxQuality); set => SetGfxInt("gfx.fx", value, 0, MaxFxQuality); }

    // Anti-aliasing: 0 off, 1 SMAA, 2 TAA.
    public const int MaxAntiAliasing = 2;
    public static int AntiAliasing { get => GfxInt("gfx.aa", 0, 0, MaxAntiAliasing); set => SetGfxInt("gfx.aa", value, 0, MaxAntiAliasing); }

    // Render scale in tenths (5..10); STP upscaler on = the lower resolution is reconstructed instead of stretched.
    public static int RenderScaleTenths { get => GfxInt("gfx.scale", 10, 5, 10); set => SetGfxInt("gfx.scale", value, 5, 10); }
    public static bool UpscalerStp { get => GfxBool("gfx.stp", false); set => SetGfxBool("gfx.stp", value); }

    public static bool Ssao { get => GfxBool("gfx.ssao", true); set => SetGfxBool("gfx.ssao", value); }
    public static bool Bloom { get => GfxBool("gfx.bloom", true); set => SetGfxBool("gfx.bloom", value); }
    public static bool MotionBlur { get => GfxBool("gfx.motionblur", true); set => SetGfxBool("gfx.motionblur", value); }
    public static bool Vignette { get => GfxBool("gfx.vignette", true); set => SetGfxBool("gfx.vignette", value); }

    // PS1 look is permanent (Docs/Design/PS1_STYLE.md): the old 'gfx.ps1' / 'gfx.ps1.strength' prefs are simply ignored.

    // Floating damage numbers over hit ants / hills (Docs/Design/DAMAGE_NUMBERS.md).
    public static bool DamageNumbers
    {
        get => PlayerPrefs.GetInt("ui.damageNumbers", 1) != 0;
        set { PlayerPrefs.SetInt("ui.damageNumbers", value ? 1 : 0); PlayerPrefs.Save(); DamageNumbersFx.Enabled = value; }
    }

    // Health plates over giant ants (GiantHpPlates).
    public static bool GiantHpPlates
    {
        get => PlayerPrefs.GetInt("ui.giantHp", 1) != 0;
        set { PlayerPrefs.SetInt("ui.giantHp", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    // Kill streak block on the HUD (Docs/Design/KILL_STREAKS.md); the XP bonus works either way.
    public static bool KillStreakHud
    {
        get => PlayerPrefs.GetInt("ui.killStreak", 1) != 0;
        set { PlayerPrefs.SetInt("ui.killStreak", value ? 1 : 0); PlayerPrefs.Save(); KillStreak.HudEnabled = value; }
    }

    // Level-up auto-pick (LEVEL_UP_CARDS.md): bit 1 << CardCategory. An offer with a card of a ticked category is
    // taken without the panel (the best such card); 0 = always choose by hand.
    public static int CardAutoPickMask
    {
        get => PlayerPrefs.GetInt("cards.autoPick", 0) & 7;
        set { PlayerPrefs.SetInt("cards.autoPick", value & 7); PlayerPrefs.Save(); }
    }

    // Frame rate cap: 0 = 30, 1 = 60, 2 = unlimited (default). A cap turns vsync off so targetFrameRate applies.
    // Not under the graphics master switch.
    public const int MaxFpsLimit = 2;
    public static readonly string[] FpsLimitNames = { "30", "60", "Без огр." };
    public static int FpsLimit { get => GfxInt("gfx.fps", 2, 0, MaxFpsLimit); set => SetGfxInt("gfx.fps", value, 0, MaxFpsLimit); }

    public static void ApplyFpsLimit()
    {
        int l = FpsLimit;
        if (l < MaxFpsLimit) QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = l == 0 ? 30 : l == 1 ? 60 : -1;
    }

    // Weather fog / haze density multiplier in halves (0 = no weather fog, 2 = original, 4 = double).
    public static int FogHalves { get => GfxInt("gfx.fog", 2, 0, 4); set => SetGfxInt("gfx.fog", value, 0, 4); }
    public static float FogScale => GfxEnhanced ? FogHalves * 0.5f : 1f;

    // Daytime view distance in halves (2 = x1 original, 4 = x2 default, 6 = x3): scales only the clear-day fog end
    // (Ps1Atmosphere); night and bad weather keep their own closer limits. Master switch off = x1.
    // 7 = "гига" (x3 * 1.2), 8 = "супаШмупа" (x3 * 1.2 * 1.2); append-only, saved values 2..6 keep their meaning.
    public static int ViewDistHalves { get => GfxInt("gfx.viewdist", 4, 2, 8); set => SetGfxInt("gfx.viewdist", value, 2, 8); }
    public static float ViewDistScaleOf(int halves) => halves <= 6 ? halves * 0.5f : 3f * Mathf.Pow(1.2f, halves - 6);
    public static float ViewDistScale => GfxEnhanced ? ViewDistScaleOf(ViewDistHalves) : 1f;

    // Enemy view distance multiplier (1..10): how much farther than the original ants stay drawn
    // (the LOD "culled" screen-height threshold is divided by it). Master switch off = 1.
    public const int MinAntView = 1, MaxAntView = 13;
    public static int AntViewRaw { get => GfxInt("gfx.antview", 4, MinAntView, MaxAntView); set => SetGfxInt("gfx.antview", value, MinAntView, MaxAntView); }
    public static float AntViewScale => GfxEnhanced ? AntViewRaw : 1f;
}
