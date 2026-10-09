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

    // Master volume of the sound effects, 0..1.
    public static float MasterVolume
    {
        get { return PlayerPrefs.GetFloat("audio.volume", 1f); }
        set { PlayerPrefs.SetFloat("audio.volume", Mathf.Clamp01(value)); PlayerPrefs.Save(); }
    }

    // Camera distance the player last zoomed to, per camera (0 = never set, use the camera's default).
    public static float OrbitDistance
    {
        get { return PlayerPrefs.GetFloat("cam.distanceOrbit", 0f); }
        set { PlayerPrefs.SetFloat("cam.distanceOrbit", value); }
    }

    public static float ManualDistance
    {
        get { return PlayerPrefs.GetFloat("cam.distanceManual", 0f); }
        set { PlayerPrefs.SetFloat("cam.distanceManual", value); }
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
}
